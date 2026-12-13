using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Ared.Core.Internal;
using Ared.Core.TimeManager.Core;
using Ared.Core.TimeManager.Data;
using UnityEngine;
using Logger = Ared.Core.Internal.Logger;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Ared.Core.TimeManager
{
    /// <summary>
    /// Auto-initialized, tamper-resistant UTC time service for Unity games without a dedicated server.
    /// Synchronizes UTC time from a primary Cloudflare Worker with automatic fallback to Cloudflare /cdn-cgi/trace
    /// (and HTTP Date header backup), then tracks time monotonically between syncs with RTT/2 compensation.
    /// </summary>
    public static class TimeManager
    {
        private const string PrefsHighWaterKey = "AredCore_TimeManager_LastTrustedUtcMs";
        private const string PrefsHighWaterTagKey = "AredCore_TimeManager_LastTrustedUtcTag";
        private const ulong HashSalt = 0x517CC1B727220A95UL;

#if UNITY_EDITOR
        private const string SessionOffsetTicksKey = "AredCore_TimeManager_DebugOffsetTicks";
        private const string SessionSimulateOfflineKey = "AredCore_TimeManager_DebugSimulateOffline";
        private const string SessionSimulateWorkerFailKey = "AredCore_TimeManager_DebugSimulateWorkerFail";
#endif

        private static readonly TimeClockEngine Engine = new TimeClockEngine();

        private static TimeManagerRunner _runner;
        private static TaskCompletionSource<TimeSyncResult> _inFlightSync;
        private static ETimeSyncState _baseState = ETimeSyncState.Unsynced;
        private static ETimeSource _lastSource = ETimeSource.None;
        private static string _lastEndpointUrl = string.Empty;
        private static double _lastRoundTripMs;
        private static bool _highWaterLoaded;
        private static bool _coldStartTamperChecked;
        private static bool _isQuitting;

#if !UNITY_EDITOR && DEVELOPMENT_BUILD
        private static TimeSpan _devDebugTimeOffset = TimeSpan.Zero;
        private static bool _devDebugSimulateOffline;
        private static bool _devDebugSimulatePrimaryWorkerFailure;
#endif

        // ------------------------------------------------------------------
        // Events
        // ------------------------------------------------------------------

        /// <summary>Raised whenever a network UTC synchronization succeeds.</summary>
        public static event Action<TimeSyncResult> OnTimeSynced;

        /// <summary>Raised whenever a network UTC synchronization fails across all configured endpoints.</summary>
        public static event Action<TimeSyncResult> OnSyncFailed;

        /// <summary>Raised when device clock skew, sudden clock jump, or backward clock movement is detected.</summary>
        public static event Action<TimeTamperInfo> OnTimeTamperDetected;

        // ------------------------------------------------------------------
        // State & Telemetry Properties
        // ------------------------------------------------------------------

        /// <summary>
        /// True when TimeManager holds a valid, network-verified monotonic UTC anchor.
        /// Use this (or <see cref="TryGetUtcNow"/>) before trusting time for IAP validation, daily tasks, or idle earnings.
        /// </summary>
        public static bool IsSynced => Engine.IsAnchorValid;

        /// <summary>True while a network sync request is currently in flight.</summary>
        public static bool IsSyncing => _inFlightSync != null && !_inFlightSync.Task.IsCompleted;

        /// <summary>Current synchronization lifecycle state.</summary>
        public static ETimeSyncState State
        {
            get
            {
                if (Engine.IsAnchorValid)
                    return ETimeSyncState.Synced;
                if (IsSyncing)
                    return ETimeSyncState.Syncing;
                return _baseState;
            }
        }

        /// <summary>Network source that produced the most recent verified UTC timestamp.</summary>
        public static ETimeSource LastSource => _lastSource;

        /// <summary>URL of the endpoint that produced the most recent verified UTC timestamp.</summary>
        public static string LastEndpointUrl => _lastEndpointUrl;

        /// <summary>Round-trip latency in milliseconds of the most recent successful sync.</summary>
        public static double LastRoundTripMs => _lastRoundTripMs;

        /// <summary>Verified UTC timestamp recorded at the most recent successful sync.</summary>
        public static DateTime? LastSyncedAtUtc => Engine.LastSyncedAtUtc;

        /// <summary>
        /// Difference between verified network UTC and local device UTC (<c>trustedUtc - deviceUtc</c>) at last sync.
        /// </summary>
        public static TimeSpan? DeviceClockOffset => Engine.DeviceClockOffset;

        /// <summary>
        /// Returns verified synced UTC time when available, or falls back to local <see cref="DateTime.UtcNow"/>
        /// (+ Editor debug offset when active). Use ONLY for non-critical UI where offline display is acceptable.
        /// </summary>
        public static DateTime UtcNowOrLocal
        {
            get
            {
                if (TryGetUtcNow(out DateTime syncedUtc))
                    return syncedUtc;

                DateTime localUtc = DateTime.UtcNow;
                TimeSpan offset = GetActiveDebugOffset();
                return offset == TimeSpan.Zero
                    ? localUtc
                    : DateTime.SpecifyKind(localUtc.Add(offset), DateTimeKind.Utc);
            }
        }

        // ------------------------------------------------------------------
        // Debug / Simulation Properties (Editor & Development Builds only)
        // ------------------------------------------------------------------

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// <summary>
        /// Simulated time offset added to UTC timestamps in Editor / Development builds for testing daily tasks and idle earnings.
        /// Persists across Play Mode restarts inside the Unity Editor session.
        /// </summary>
        public static TimeSpan DebugTimeOffset
        {
            get
            {
#if UNITY_EDITOR
                string raw = SessionState.GetString(SessionOffsetTicksKey, "0");
                return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks)
                    ? TimeSpan.FromTicks(ticks)
                    : TimeSpan.Zero;
#else
                return _devDebugTimeOffset;
#endif
            }
            set
            {
#if UNITY_EDITOR
                SessionState.SetString(SessionOffsetTicksKey, value.Ticks.ToString(CultureInfo.InvariantCulture));
#else
                _devDebugTimeOffset = value;
#endif
            }
        }

        /// <summary>
        /// When true in Editor / Development builds, all sync attempts immediately fail as offline.
        /// </summary>
        public static bool DebugSimulateOffline
        {
            get
            {
#if UNITY_EDITOR
                return SessionState.GetBool(SessionSimulateOfflineKey, false);
#else
                return _devDebugSimulateOffline;
#endif
            }
            set
            {
#if UNITY_EDITOR
                SessionState.SetBool(SessionSimulateOfflineKey, value);
#else
                _devDebugSimulateOffline = value;
#endif
            }
        }

        /// <summary>
        /// When true in Editor / Development builds, the primary Cloudflare Worker endpoint is forced to fail
        /// so the Cloudflare /cdn-cgi/trace fallback path can be tested directly.
        /// </summary>
        public static bool DebugSimulatePrimaryWorkerFailure
        {
            get
            {
#if UNITY_EDITOR
                return SessionState.GetBool(SessionSimulateWorkerFailKey, false);
#else
                return _devDebugSimulatePrimaryWorkerFailure;
#endif
            }
            set
            {
#if UNITY_EDITOR
                SessionState.SetBool(SessionSimulateWorkerFailKey, value);
#else
                _devDebugSimulatePrimaryWorkerFailure = value;
#endif
            }
        }

        /// <summary>Resets all Editor / Development simulation overrides back to default.</summary>
        public static void ResetDebugSimulation()
        {
            DebugTimeOffset = TimeSpan.Zero;
            DebugSimulateOffline = false;
            DebugSimulatePrimaryWorkerFailure = false;
        }

        /// <summary>
        /// Invalidates the current monotonic anchor in Editor / Development builds to test unsynced/stale handling.
        /// </summary>
        public static void DebugInvalidateAnchor()
        {
            Engine.InvalidateAnchor();
            _baseState = ETimeSyncState.Stale;
        }
#endif

        // ------------------------------------------------------------------
        // Strict Trusted UTC Accessors
        // ------------------------------------------------------------------

        /// <summary>
        /// Gets the current verified UTC time. Returns <c>false</c> if TimeManager is not synced or its anchor was invalidated.
        /// </summary>
        public static bool TryGetUtcNow(out DateTime utcNow)
        {
            return Engine.TryGetUtcNow(Time.realtimeSinceStartupAsDouble, GetActiveDebugOffset(), out utcNow);
        }

        /// <summary>
        /// Gets the current verified UTC time as Unix epoch seconds. Returns <c>false</c> if unsynced.
        /// </summary>
        public static bool TryGetUnixTimeSeconds(out long unixSeconds)
        {
            if (TryGetUtcNow(out DateTime utcNow))
            {
                unixSeconds = TimeUtility.ToUnixTimeSeconds(utcNow);
                return true;
            }

            unixSeconds = 0L;
            return false;
        }

        /// <summary>
        /// Gets the current verified UTC time as Unix epoch milliseconds. Returns <c>false</c> if unsynced.
        /// </summary>
        public static bool TryGetUnixTimeMilliseconds(out long unixMilliseconds)
        {
            if (TryGetUtcNow(out DateTime utcNow))
            {
                unixMilliseconds = TimeUtility.ToUnixTimeMilliseconds(utcNow);
                return true;
            }

            unixMilliseconds = 0L;
            return false;
        }

        // ------------------------------------------------------------------
        // Strict Game-Oriented UTC Helpers (Idle Earnings & Daily Tasks)
        // ------------------------------------------------------------------

        /// <summary>
        /// Computes elapsed time since <paramref name="pastUtc"/> using verified UTC time.
        /// Returns <c>false</c> if TimeManager is not synced. Clamps negative elapsed time to zero by default.
        /// </summary>
        public static bool TryGetElapsedSince(DateTime pastUtc, out TimeSpan elapsed, bool clampNegativeToZero = true)
        {
            if (TryGetUtcNow(out DateTime utcNow))
            {
                elapsed = TimeUtility.GetElapsed(pastUtc, utcNow, clampNegativeToZero);
                return true;
            }

            elapsed = TimeSpan.Zero;
            return false;
        }

        /// <summary>
        /// Computes elapsed time since a persisted Unix timestamp (seconds) using verified UTC time.
        /// </summary>
        public static bool TryGetElapsedSinceUnixSeconds(long pastUnixSeconds, out TimeSpan elapsed, bool clampNegativeToZero = true)
        {
            DateTime pastUtc = TimeUtility.FromUnixTimeSeconds(pastUnixSeconds);
            return TryGetElapsedSince(pastUtc, out elapsed, clampNegativeToZero);
        }

        /// <summary>
        /// Checks whether <paramref name="otherUtc"/> falls on the same UTC calendar day as the current verified UTC date.
        /// </summary>
        public static bool TryIsSameUtcDay(DateTime otherUtc, out bool isSameDay)
        {
            if (TryGetUtcNow(out DateTime utcNow))
            {
                isSameDay = TimeUtility.IsSameUtcDay(otherUtc, utcNow);
                return true;
            }

            isSameDay = false;
            return false;
        }

        /// <summary>
        /// Computes the number of whole UTC calendar days elapsed since <paramref name="pastUtc"/>.
        /// </summary>
        public static bool TryGetUtcDayDelta(DateTime pastUtc, out int dayDelta)
        {
            if (TryGetUtcNow(out DateTime utcNow))
            {
                dayDelta = TimeUtility.GetUtcDayDelta(pastUtc, utcNow);
                return true;
            }

            dayDelta = 0;
            return false;
        }

        /// <summary>
        /// Computes the remaining time until the next UTC midnight (00:00:00Z), useful for daily task reset countdowns.
        /// </summary>
        public static bool TryGetTimeUntilNextUtcMidnight(out TimeSpan remaining)
        {
            if (TryGetUtcNow(out DateTime utcNow))
            {
                remaining = TimeUtility.GetTimeUntilNextUtcMidnight(utcNow);
                return true;
            }

            remaining = TimeSpan.Zero;
            return false;
        }

        // ------------------------------------------------------------------
        // Synchronization APIs (Async/Await, Callback, Coroutine)
        // ------------------------------------------------------------------

        /// <summary>
        /// Synchronizes UTC time from the configured endpoint fallback chain.
        /// Concurrent calls automatically coalesce into a single in-flight network request.
        /// </summary>
        public static Task<TimeSyncResult> SyncAsync(CancellationToken cancellationToken = default)
        {
            if (cancellationToken.IsCancellationRequested)
                return Task.FromCanceled<TimeSyncResult>(cancellationToken);

            Task<TimeSyncResult> sharedTask = StartOrJoinSync();
            return cancellationToken.CanBeCanceled
                ? AwaitWithCancellation(sharedTask, cancellationToken)
                : sharedTask;
        }

        /// <summary>
        /// Returns verified UTC time immediately if already synced (and <paramref name="forceSync"/> is false);
        /// otherwise triggers a network sync and returns the resulting UTC time (or <c>null</c> on failure).
        /// </summary>
        public static async Task<DateTime?> GetUtcNowAsync(bool forceSync = false, CancellationToken cancellationToken = default)
        {
            if (!forceSync && TryGetUtcNow(out DateTime cachedUtc))
                return cachedUtc;

            TimeSyncResult result = await SyncAsync(cancellationToken);
            if (!result.Success)
                return null;

            return TryGetUtcNow(out DateTime syncedUtc) ? syncedUtc : result.UtcNow;
        }

        /// <summary>
        /// Triggers a UTC synchronization and invokes <paramref name="onCompleted"/> on Unity's main thread when finished.
        /// </summary>
        public static void Sync(Action<TimeSyncResult> onCompleted = null)
        {
            Task<TimeSyncResult> task = StartOrJoinSync();
            if (onCompleted == null)
                return;

            if (task.IsCompleted)
            {
                InvokeSafe(onCompleted, task.Result);
                return;
            }

            // Wait via runner coroutine to guarantee main-thread callback execution on all platforms including WebGL.
            TimeManagerRunner runner = EnsureRunner();
            if (runner != null)
            {
                runner.StartCoroutine(AwaitTaskForCallback(task, onCompleted));
            }
            else
            {
                InvokeSafe(onCompleted, TimeSyncResult.Failed("TimeManager runner is unavailable."));
            }
        }

        /// <summary>
        /// Coroutine-friendly synchronization entry point. Yields until sync completes and optionally invokes <paramref name="onCompleted"/>.
        /// </summary>
        public static IEnumerator SyncRoutine(Action<TimeSyncResult> onCompleted = null)
        {
            Task<TimeSyncResult> task = StartOrJoinSync();
            while (!task.IsCompleted)
                yield return null;

            if (onCompleted != null)
                InvokeSafe(onCompleted, task.Result);
        }

        // ------------------------------------------------------------------
        // Endpoint Chain Builder (Shared with Editor Endpoint Tester)
        // ------------------------------------------------------------------

        /// <summary>
        /// Builds the ordered endpoint fallback chain from <see cref="AredCoreConfig"/>.
        /// </summary>
        public static List<TimeEndpointSpec> BuildEndpointChain(AredCoreConfig config = null)
        {
            AredCoreConfig cfg = config != null ? config : AredCoreConfig.Instance;
            var chain = new List<TimeEndpointSpec>(3);

            if (!string.IsNullOrWhiteSpace(cfg.PrimaryTimeUrl))
            {
                chain.Add(new TimeEndpointSpec(
                    "Primary Worker",
                    cfg.PrimaryTimeUrl.Trim(),
                    ETimeSource.PrimaryWorker,
                    isTraceEndpoint: false,
                    isPrimaryWorker: true));
            }

            if (!string.IsNullOrWhiteSpace(cfg.FallbackTraceUrl))
            {
                chain.Add(new TimeEndpointSpec(
                    "Cloudflare Trace",
                    cfg.FallbackTraceUrl.Trim(),
                    ETimeSource.CloudflareTrace,
                    isTraceEndpoint: true,
                    isPrimaryWorker: false));
            }

            if (cfg.EnableSecondaryTraceFallback && !string.IsNullOrWhiteSpace(cfg.SecondaryTraceUrl))
            {
                chain.Add(new TimeEndpointSpec(
                    "Secondary Cloudflare Trace",
                    cfg.SecondaryTraceUrl.Trim(),
                    ETimeSource.CloudflareSecondaryTrace,
                    isTraceEndpoint: true,
                    isPrimaryWorker: false));
            }

            return chain;
        }

        // ------------------------------------------------------------------
        // Unity Bootstrap & Internal Runner Hooks
        // ------------------------------------------------------------------

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Engine.Reset();
            _runner = null;
            _inFlightSync = null;
            _baseState = ETimeSyncState.Unsynced;
            _lastSource = ETimeSource.None;
            _lastEndpointUrl = string.Empty;
            _lastRoundTripMs = 0d;
            _highWaterLoaded = false;
            _coldStartTamperChecked = false;
            _isQuitting = false;
            OnTimeSynced = null;
            OnSyncFailed = null;
            OnTimeTamperDetected = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoBootstrap()
        {
            _isQuitting = false;
            EnsureHighWaterLoadedAndChecked();
            EnsureRunner();

            if (AredCoreConfig.Instance.EnableTimeAutoSyncOnStart)
            {
                Sync();
            }
        }

        internal static void HandleApplicationPause(bool pauseStatus)
        {
            AredCoreConfig config = AredCoreConfig.Instance;
            double realtime = Time.realtimeSinceStartupAsDouble;
            DateTime deviceUtc = DateTime.UtcNow;

            if (pauseStatus)
            {
                Engine.OnPaused(realtime, deviceUtc);
                PersistHighWaterMark();
                return;
            }

            Engine.OnResumed(
                realtime,
                deviceUtc,
                config.TimeResumeSyncCooldownSeconds,
                TimeClockEngine.DefaultMaxPauseDriftSeconds,
                out bool anchorInvalidated,
                out bool shouldAutoResync);

            if (anchorInvalidated)
            {
                _baseState = ETimeSyncState.Stale;
                LogVerbose("Detected pause drift or OS sleep freeze; invalidated UTC anchor until re-sync completes.");
            }

            if (config.TimeAutoSyncOnResume && (anchorInvalidated || shouldAutoResync))
            {
                LogVerbose("App resumed from background; triggering automatic UTC re-sync.");
                Sync();
            }
        }

        internal static void HandleApplicationQuit()
        {
            _isQuitting = true;
            PersistHighWaterMark();
        }

        internal static void HandlePeriodicClockCheck()
        {
            if (!Engine.IsAnchorValid)
                return;

            AredCoreConfig config = AredCoreConfig.Instance;
            if (Engine.CheckInSessionClockJump(
                    Time.realtimeSinceStartupAsDouble,
                    DateTime.UtcNow,
                    config.TimeTamperSkewThresholdSeconds,
                    out TimeTamperInfo tamperInfo))
            {
                Logger.LogWarning($"Device clock jump detected: {tamperInfo}", ELogOrigin.TimeManager);
                InvokeTamperDetected(tamperInfo);
            }
        }

        internal static void HandleSyncSuccess(
            DateTime serverUtc,
            ETimeSource source,
            string endpointUrl,
            double roundTripMs)
        {
            AredCoreConfig config = AredCoreConfig.Instance;
            Engine.ApplySync(
                serverUtc,
                roundTripMs,
                Time.realtimeSinceStartupAsDouble,
                DateTime.UtcNow,
                config.TimeTamperSkewThresholdSeconds,
                out DateTime compensatedUtc,
                out TimeSpan deviceOffset,
                out TimeTamperInfo? tamperInfo);

            _baseState = ETimeSyncState.Synced;
            _lastSource = source;
            _lastEndpointUrl = endpointUrl ?? string.Empty;
            _lastRoundTripMs = roundTripMs;

            PersistHighWaterMark();

            DateTime effectiveUtc = TryGetUtcNow(out DateTime currentUtc) ? currentUtc : compensatedUtc;
            TimeSyncResult result = TimeSyncResult.Succeeded(
                effectiveUtc,
                source,
                endpointUrl,
                roundTripMs,
                deviceOffset);

            LogVerbose($"UTC sync succeeded: {result}");

            CompleteInFlightSync(result);
            InvokeTimeSynced(result);

            if (tamperInfo.HasValue)
            {
                Logger.LogWarning($"Device clock skew detected: {tamperInfo.Value}", ELogOrigin.TimeManager);
                InvokeTamperDetected(tamperInfo.Value);
            }
        }

        internal static void HandleSyncFailure(string error, bool invalidateAnchorForDebugOffline = false)
        {
            if (invalidateAnchorForDebugOffline)
                Engine.InvalidateAnchor();

            if (!Engine.IsAnchorValid)
                _baseState = ETimeSyncState.Failed;

            TimeSyncResult result = TimeSyncResult.Failed(error);
            Logger.LogWarning($"UTC sync failed: {result.Error}", ELogOrigin.TimeManager);

            CompleteInFlightSync(result);
            InvokeSyncFailed(result);
        }

        internal static void HandleRunnerDestroyed(TimeManagerRunner runner)
        {
            if (_runner == runner)
                _runner = null;

            if (_inFlightSync != null && !_inFlightSync.Task.IsCompleted)
            {
                CompleteInFlightSync(TimeSyncResult.Failed("TimeManager runner was destroyed before sync completed."));
            }
        }

        internal static bool IsDebugOfflineEnabled()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return DebugSimulateOffline;
#else
            return false;
#endif
        }

        internal static bool IsDebugPrimaryWorkerFailureEnabled()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return DebugSimulatePrimaryWorkerFailure;
#else
            return false;
#endif
        }

        internal static void LogVerbose(string message)
        {
            if (AredCoreConfig.Instance.TimeEnableVerboseLogging)
            {
                Logger.Log(message, ELogOrigin.TimeManager);
            }
        }

        // ------------------------------------------------------------------
        // Private Helpers
        // ------------------------------------------------------------------

        private static Task<TimeSyncResult> StartOrJoinSync()
        {
            EnsureHighWaterLoadedAndChecked();

            if (_inFlightSync != null && !_inFlightSync.Task.IsCompleted)
                return _inFlightSync.Task;

            if (_isQuitting)
                return Task.FromResult(TimeSyncResult.Failed("Application is quitting."));

            if (!Application.isPlaying)
                return Task.FromResult(TimeSyncResult.Failed("TimeManager.SyncAsync is only supported in Play Mode. Use TimeManagerEndpointTester in Edit Mode."));

            TimeManagerRunner runner = EnsureRunner();
            if (runner == null)
                return Task.FromResult(TimeSyncResult.Failed("Failed to create TimeManagerRunner."));

            var tcs = new TaskCompletionSource<TimeSyncResult>();
            _inFlightSync = tcs;

            if (!Engine.IsAnchorValid)
                _baseState = ETimeSyncState.Syncing;

            runner.BeginSync();
            return tcs.Task;
        }

        private static void CompleteInFlightSync(TimeSyncResult result)
        {
            TaskCompletionSource<TimeSyncResult> tcs = _inFlightSync;
            _inFlightSync = null;
            tcs?.TrySetResult(result);
        }

        private static TimeManagerRunner EnsureRunner()
        {
            if (_isQuitting || !Application.isPlaying)
                return null;

            if (_runner != null)
                return _runner;

            var go = new GameObject("[AredCore_TimeManager]");
            go.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(go);
            _runner = go.AddComponent<TimeManagerRunner>();
            return _runner;
        }

        private static TimeSpan GetActiveDebugOffset()
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return DebugTimeOffset;
#else
            return TimeSpan.Zero;
#endif
        }

        private static void EnsureHighWaterLoadedAndChecked()
        {
            if (!_highWaterLoaded)
            {
                _highWaterLoaded = true;
                if (TryLoadPersistedHighWaterUtcMs(out long persistedMs))
                {
                    Engine.SetPersistedHighWaterUtcMs(persistedMs);
                }
            }

            if (!_coldStartTamperChecked)
            {
                _coldStartTamperChecked = true;
                double tolerance = AredCoreConfig.Instance.TimeTamperSkewThresholdSeconds;
                if (Engine.CheckColdStartBackwardTamper(DateTime.UtcNow, tolerance, out TimeTamperInfo tamperInfo))
                {
                    Logger.LogWarning($"Cold-start backward clock anomaly detected: {tamperInfo}", ELogOrigin.TimeManager);
                    InvokeTamperDetected(tamperInfo);
                }
            }
        }

        private static bool TryLoadPersistedHighWaterUtcMs(out long utcMs)
        {
            utcMs = 0L;
            try
            {
                string raw = PlayerPrefs.GetString(PrefsHighWaterKey, string.Empty);
                string tag = PlayerPrefs.GetString(PrefsHighWaterTagKey, string.Empty);
                if (string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(tag))
                    return false;

                if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedMs))
                    return false;

                string expectedTag = ComputeIntegrityTag(parsedMs);
                if (!string.Equals(tag, expectedTag, StringComparison.Ordinal))
                    return false;

                DateTime candidate = TimeUtility.FromUnixTimeMilliseconds(parsedMs);
                if (!TimeResponseParser.IsInValidRange(candidate))
                    return false;

                utcMs = parsedMs;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void PersistHighWaterMark()
        {
            long highWaterMs = Engine.HighWaterUtcMs;
            if (highWaterMs <= 0L)
                return;

            try
            {
                PlayerPrefs.SetString(PrefsHighWaterKey, highWaterMs.ToString(CultureInfo.InvariantCulture));
                PlayerPrefs.SetString(PrefsHighWaterTagKey, ComputeIntegrityTag(highWaterMs));
                PlayerPrefs.Save();
            }
            catch
            {
                // Ignore storage write failures on restricted platforms
            }
        }

        private static string ComputeIntegrityTag(long value)
        {
            ulong x = (ulong)value ^ HashSalt;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            x = x ^ (x >> 31);
            return x.ToString("X16", CultureInfo.InvariantCulture);
        }

        private static async Task<TimeSyncResult> AwaitWithCancellation(
            Task<TimeSyncResult> sharedTask,
            CancellationToken cancellationToken)
        {
            var cancelTcs = new TaskCompletionSource<bool>();
            using (cancellationToken.Register(() => cancelTcs.TrySetResult(true)))
            {
                Task completed = await Task.WhenAny(sharedTask, cancelTcs.Task);
                if (completed == cancelTcs.Task)
                    throw new OperationCanceledException(cancellationToken);

                return await sharedTask;
            }
        }

        private static IEnumerator AwaitTaskForCallback(Task<TimeSyncResult> task, Action<TimeSyncResult> onCompleted)
        {
            while (!task.IsCompleted)
                yield return null;

            if (task.Status == TaskStatus.RanToCompletion)
                InvokeSafe(onCompleted, task.Result);
            else
                InvokeSafe(onCompleted, TimeSyncResult.Failed("Time synchronization was canceled or faulted."));
        }

        private static void InvokeTimeSynced(TimeSyncResult result)
        {
            Action<TimeSyncResult> handler = OnTimeSynced;
            if (handler != null)
                InvokeSafe(handler, result);
        }

        private static void InvokeSyncFailed(TimeSyncResult result)
        {
            Action<TimeSyncResult> handler = OnSyncFailed;
            if (handler != null)
                InvokeSafe(handler, result);
        }

        private static void InvokeTamperDetected(TimeTamperInfo info)
        {
            Action<TimeTamperInfo> handler = OnTimeTamperDetected;
            if (handler != null)
            {
                try
                {
                    handler.Invoke(info);
                }
                catch (Exception ex)
                {
                    Logger.LogError($"Exception in OnTimeTamperDetected listener: {ex}", ELogOrigin.TimeManager);
                }
            }
        }

        private static void InvokeSafe(Action<TimeSyncResult> callback, TimeSyncResult result)
        {
            try
            {
                callback.Invoke(result);
            }
            catch (Exception ex)
            {
                Logger.LogError($"Exception in TimeManager sync callback: {ex}", ELogOrigin.TimeManager);
            }
        }
    }
}
