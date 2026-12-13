# TimeManager

`TimeManager` (`Ared.Core.TimeManager`) is an auto-initialized UTC time service for Unity games that do not have a dedicated backend server. It is designed for **IAP validation**, **daily tasks**, **login streaks**, and **idle earnings**.

---

## Overview

- **Zero Scene Setup**: Automatically initializes at `BeforeSceneLoad` using a hidden persistent runner and synchronizes UTC time on launch.
- **Configurable Failover Chain**: Queries your configured primary time endpoint first and automatically fails over to fallback endpoints if the primary is unavailable.
- **Monotonic Local Timekeeping**: Advances synced UTC time monotonically between syncs with network latency compensation, independent of local device clock changes while running.
- **Strict Trust Model**:
  - `TryGetUtcNow(out DateTime utcNow)` and all gameplay helpers return `false` unless backed by a verified network sync.
  - `UtcNowOrLocal` is explicitly separate for non-critical UI displays where local device fallback is acceptable.
- **Clock Anomaly Events**: Raises `TimeManager.OnTimeTamperDetected` when large clock skew or sudden clock anomalies are detected.

---

## Configuration

Open **Edit → Project Settings → AredCore** (or **Ared → Settings → Open AredCore Config**) and scroll to **Time Manager (UTC Sync)**:

| Setting | Description |
|---|---|
| **Auto Sync On Startup** | Automatically syncs UTC time on launch (`BeforeSceneLoad`). |
| **Primary Worker URL** | Primary HTTPS time endpoint URL (expects JSON with `unixMs` / `unixSeconds` / `iso`, plain Unix timestamp, or ISO-8601 string). |
| **Fallback Trace URL** | Primary fallback endpoint used if the primary URL fails. |
| **Enable Secondary Trace Fallback** | Enables an optional secondary fallback endpoint. |
| **Request Timeout (s)** | Per-endpoint HTTP request timeout in seconds. |
| **Auto Re-Sync On Resume** | Automatically re-syncs UTC time when returning from background pause. |
| **Resume Cooldown (s)** | Minimum background duration before an automatic resume re-sync is triggered. |
| **Periodic Sync Interval (s)** | Optional periodic background refresh interval (`0` = disabled). |
| **Tamper Skew Threshold (s)** | Threshold in seconds for raising `OnTimeTamperDetected`. |
| **Verbose Logging** | Emits detailed sync and failover diagnostic logs to the Console. |

---

## C# Usage Examples

### 1. Synchronous UTC Time (No `async`/`await` Required)

Because `TimeManager` automatically syncs on launch and advances monotonically locally, reading UTC time during gameplay is synchronous and instant:

```csharp
using System;
using Ared.Core.TimeManager;
using UnityEngine;

public class OfferController : MonoBehaviour
{
    public bool IsTimedOfferActive(DateTime offerExpiresUtc)
    {
        // Strict: returns true only when backed by a verified network sync
        if (!TimeManager.TryGetUtcNow(out DateTime utcNow))
        {
            Debug.LogWarning("TimeManager is not synced yet.");
            return false;
        }

        return utcNow < offerExpiresUtc;
    }

    public void LogTimestamps()
    {
        if (TimeManager.TryGetUnixTimeSeconds(out long unixSeconds))
            Debug.Log($"Verified Unix Time: {unixSeconds}");

        // For non-critical UI only (falls back to DateTime.UtcNow if offline)
        DateTime displayUtc = TimeManager.UtcNowOrLocal;
        Debug.Log($"Display UTC: {displayUtc:HH:mm:ss}Z");
    }
}
```

### 2. Daily Tasks & Reset Countdown

```csharp
using System;
using Ared.Core.TimeManager;
using UnityEngine;

public class DailyTaskController : MonoBehaviour
{
    public bool CanClaimDailyReward(DateTime lastClaimUtc)
    {
        if (!TimeManager.TryIsSameUtcDay(lastClaimUtc, out bool isSameDay))
            return false; // Require network-verified UTC before granting reward

        return !isSameDay;
    }

    public string GetResetCountdownText()
    {
        if (!TimeManager.TryGetTimeUntilNextUtcMidnight(out TimeSpan remaining))
            return "Syncing...";

        return $"{(int)remaining.TotalHours:D2}:{remaining.Minutes:D2}:{remaining.Seconds:D2}";
    }
}
```

### 3. Idle Earnings

```csharp
using System;
using Ared.Core.TimeManager;

public class IdleEarningsCalculator
{
    public double CalculateOfflineGold(long lastLogoutUnixSeconds, double goldPerMinute)
    {
        if (!TimeManager.TryGetElapsedSinceUnixSeconds(lastLogoutUnixSeconds, out TimeSpan elapsed))
            return 0d; // Wait until TimeManager is synced

        // Cap idle payout to e.g. 8 hours
        double minutes = Math.Min(elapsed.TotalMinutes, 8d * 60d);
        return minutes * goldPerMinute;
    }
}
```

### 4. Manual Sync via Callback, Coroutine & Events (No `async`/`await`)

```csharp
using System.Collections;
using Ared.Core.TimeManager;
using Ared.Core.TimeManager.Data;
using UnityEngine;

public class TimeSyncDemo : MonoBehaviour
{
    private void OnEnable()
    {
        TimeManager.OnTimeSynced += OnSynced;
        TimeManager.OnSyncFailed += OnFailed;
        TimeManager.OnTimeTamperDetected += OnTamper;
    }

    private void OnDisable()
    {
        TimeManager.OnTimeSynced -= OnSynced;
        TimeManager.OnSyncFailed -= OnFailed;
        TimeManager.OnTimeTamperDetected -= OnTamper;
    }

    // Callback style
    public void RefreshWithCallback()
    {
        TimeManager.Sync(result =>
        {
            Debug.Log(result.Success ? $"Synced: {result.UtcNow:O}" : $"Failed: {result.Error}");
        });
    }

    // Coroutine style
    public IEnumerator RefreshWithCoroutine()
    {
        yield return TimeManager.SyncRoutine(result =>
        {
            Debug.Log($"Coroutine sync result: {result}");
        });
    }

    private void OnSynced(TimeSyncResult result) => Debug.Log($"UTC Ready via {result.Source}");
    private void OnFailed(TimeSyncResult result) => Debug.LogWarning($"Offline: {result.Error}");
    private void OnTamper(TimeTamperInfo info) => Debug.LogWarning($"Clock anomaly: {info}");
}
```

### 5. Optional `async`/`await` (Ensure Synced Before Reading)

```csharp
using System;
using Ared.Core.TimeManager;
using UnityEngine;

public class PurchaseValidator : MonoBehaviour
{
    public async void ValidateTimedOffer(DateTime offerExpiresUtc)
    {
        // Uses cached monotonic UTC if synced; otherwise syncs over the network first.
        DateTime? utcNow = await TimeManager.GetUtcNowAsync();
        if (!utcNow.HasValue)
        {
            Debug.LogWarning("Cannot validate offer while offline.");
            return;
        }

        bool isOfferActive = utcNow.Value < offerExpiresUtc;
        Debug.Log($"Offer active: {isOfferActive} (Source: {TimeManager.LastSource})");
    }
}
```

---

## Editor Debug Window & Simulation

Open **Ared → TimeManager → Debug Window** to:
- Inspect live synced UTC time, local device UTC time, clock offset, active source, and RTT.
- Click **Test All Endpoints** (works in Edit Mode & Play Mode) to verify connectivity to your configured endpoints.
- Toggle **Simulate Primary Worker Failure** to verify automatic failover.
- Toggle **Simulate Offline Mode** (persists across Play Mode starts in the current Editor session) to test cold-start offline UI handling.
- Apply **Time Offsets** (`-1d`, `-1h`, `+10m`, `+1h`, `+6h`, `+1d`, `+7d`, or custom) to test daily resets and idle earnings without altering your OS clock.

> All `Debug*` simulation APIs are compiled strictly under `#if UNITY_EDITOR || DEVELOPMENT_BUILD` and are stripped from Release builds.
