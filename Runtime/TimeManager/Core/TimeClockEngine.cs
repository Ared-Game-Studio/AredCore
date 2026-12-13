using System;
using Ared.Core.TimeManager.Data;

namespace Ared.Core.TimeManager.Core
{
    /// <summary>
    /// Pure C# monotonic timekeeping and anti-tamper state machine.
    /// Anchors verified network UTC timestamps to monotonic uptime (realtimeSinceStartup)
    /// with RTT/2 compensation, pause/resume drift detection, and device clock tamper detection.
    /// </summary>
    public sealed class TimeClockEngine
    {
        public const double MaxCompensatedRttMs = 30_000d;
        public const double DefaultMaxPauseDriftSeconds = 2.0d;

        private DateTime _anchorUtc;
        private double _anchorRealtimeSeconds;
        private bool _isAnchorValid;

        private DateTime? _lastSyncedAtUtc;
        private TimeSpan? _deviceClockOffset;
        private double _lastDeviceOffsetBaselineSeconds;
        private long _highWaterUtcMs;

        private bool _isPaused;
        private double _pauseRealtimeSeconds;
        private DateTime _pauseDeviceUtc;

        public bool IsAnchorValid => _isAnchorValid;
        public DateTime? LastSyncedAtUtc => _lastSyncedAtUtc;
        public TimeSpan? DeviceClockOffset => _deviceClockOffset;
        public long HighWaterUtcMs => _highWaterUtcMs;

        public void Reset()
        {
            _anchorUtc = default;
            _anchorRealtimeSeconds = 0d;
            _isAnchorValid = false;
            _lastSyncedAtUtc = null;
            _deviceClockOffset = null;
            _lastDeviceOffsetBaselineSeconds = 0d;
            _highWaterUtcMs = 0L;
            _isPaused = false;
            _pauseRealtimeSeconds = 0d;
            _pauseDeviceUtc = default;
        }

        /// <summary>
        /// Seeds the high-water trusted UTC mark loaded from persistent storage.
        /// </summary>
        public void SetPersistedHighWaterUtcMs(long utcMs)
        {
            if (utcMs > _highWaterUtcMs)
                _highWaterUtcMs = utcMs;
        }

        /// <summary>
        /// Applies a newly fetched network UTC timestamp with half-RTT latency compensation.
        /// </summary>
        public void ApplySync(
            DateTime serverUtc,
            double roundTripMilliseconds,
            double currentRealtimeSeconds,
            DateTime currentDeviceUtc,
            double tamperSkewThresholdSeconds,
            out DateTime compensatedUtc,
            out TimeSpan deviceClockOffset,
            out TimeTamperInfo? tamperInfo)
        {
            DateTime normalizedServerUtc = TimeUtility.EnsureUtc(serverUtc);
            DateTime normalizedDeviceUtc = TimeUtility.EnsureUtc(currentDeviceUtc);

            double clampedRtt = roundTripMilliseconds < 0d
                ? 0d
                : (roundTripMilliseconds > MaxCompensatedRttMs ? MaxCompensatedRttMs : roundTripMilliseconds);

            compensatedUtc = normalizedServerUtc.AddMilliseconds(clampedRtt * 0.5d);

            _anchorUtc = compensatedUtc;
            _anchorRealtimeSeconds = currentRealtimeSeconds;
            _isAnchorValid = true;
            _lastSyncedAtUtc = compensatedUtc;

            long compensatedMs = TimeUtility.ToUnixTimeMilliseconds(compensatedUtc);
            if (compensatedMs > _highWaterUtcMs)
                _highWaterUtcMs = compensatedMs;

            deviceClockOffset = compensatedUtc - normalizedDeviceUtc;
            _deviceClockOffset = deviceClockOffset;
            _lastDeviceOffsetBaselineSeconds = deviceClockOffset.TotalSeconds;

            double threshold = tamperSkewThresholdSeconds > 0d ? tamperSkewThresholdSeconds : 120d;
            if (Math.Abs(deviceClockOffset.TotalSeconds) >= threshold)
            {
                tamperInfo = new TimeTamperInfo(
                    ETimeTamperReason.DeviceClockSkew,
                    deviceClockOffset,
                    compensatedUtc,
                    normalizedDeviceUtc);
            }
            else
            {
                tamperInfo = null;
            }
        }

        /// <summary>
        /// Computes current trusted UTC time from the monotonic anchor.
        /// Returns false if no valid anchor exists (unsynced or invalidated after sleep/drift).
        /// </summary>
        public bool TryGetUtcNow(double currentRealtimeSeconds, TimeSpan debugOffset, out DateTime utcNow)
        {
            if (!_isAnchorValid)
            {
                utcNow = default;
                return false;
            }

            double elapsed = currentRealtimeSeconds - _anchorRealtimeSeconds;
            if (elapsed < 0d)
                elapsed = 0d;

            DateTime trustedNow = _anchorUtc.AddSeconds(elapsed);

            // Never let Editor debug time offsets pollute the persistent trusted high-water mark.
            if (debugOffset == TimeSpan.Zero)
            {
                long trustedMs = TimeUtility.ToUnixTimeMilliseconds(trustedNow);
                if (trustedMs > _highWaterUtcMs)
                    _highWaterUtcMs = trustedMs;
            }

            utcNow = DateTime.SpecifyKind(trustedNow.Add(debugOffset), DateTimeKind.Utc);
            return true;
        }

        /// <summary>
        /// Invalidates the active monotonic anchor until a fresh network sync completes.
        /// </summary>
        public void InvalidateAnchor()
        {
            _isAnchorValid = false;
        }

        /// <summary>
        /// Records uptime and device UTC when the application enters background/pause.
        /// </summary>
        public void OnPaused(double currentRealtimeSeconds, DateTime currentDeviceUtc)
        {
            _isPaused = true;
            _pauseRealtimeSeconds = currentRealtimeSeconds;
            _pauseDeviceUtc = TimeUtility.EnsureUtc(currentDeviceUtc);
        }

        /// <summary>
        /// Evaluates background pause duration and compares monotonic realtime delta against device UTC delta.
        /// Invalidates the anchor if they diverge beyond maxAllowedDriftSeconds (e.g. OS deep-sleep halted
        /// realtimeSinceStartup or the user changed their device clock while paused).
        /// </summary>
        public void OnResumed(
            double currentRealtimeSeconds,
            DateTime currentDeviceUtc,
            double resumeCooldownSeconds,
            double maxAllowedDriftSeconds,
            out bool anchorInvalidated,
            out bool shouldAutoResync)
        {
            anchorInvalidated = false;
            shouldAutoResync = false;

            if (!_isPaused)
                return;

            _isPaused = false;

            double realtimeDelta = currentRealtimeSeconds - _pauseRealtimeSeconds;
            double deviceDelta = (TimeUtility.EnsureUtc(currentDeviceUtc) - _pauseDeviceUtc).TotalSeconds;
            double drift = Math.Abs(deviceDelta - realtimeDelta);
            double allowedDrift = maxAllowedDriftSeconds > 0d ? maxAllowedDriftSeconds : DefaultMaxPauseDriftSeconds;

            if (_isAnchorValid && (drift > allowedDrift || realtimeDelta < -0.5d))
            {
                _isAnchorValid = false;
                anchorInvalidated = true;
                shouldAutoResync = true;
                return;
            }

            double effectivePauseDuration = Math.Max(realtimeDelta, deviceDelta);
            double cooldown = resumeCooldownSeconds < 0d ? 0d : resumeCooldownSeconds;
            shouldAutoResync = effectivePauseDuration >= cooldown;
        }

        /// <summary>
        /// Checks whether the device OS clock jumped abruptly relative to the monotonic anchor while active.
        /// </summary>
        public bool CheckInSessionClockJump(
            double currentRealtimeSeconds,
            DateTime currentDeviceUtc,
            double jumpThresholdSeconds,
            out TimeTamperInfo tamperInfo)
        {
            tamperInfo = default;
            if (!_isAnchorValid)
                return false;

            double elapsed = currentRealtimeSeconds - _anchorRealtimeSeconds;
            if (elapsed < 0d)
                elapsed = 0d;

            DateTime trustedNow = _anchorUtc.AddSeconds(elapsed);
            DateTime normalizedDeviceUtc = TimeUtility.EnsureUtc(currentDeviceUtc);

            double currentDiffSeconds = (trustedNow - normalizedDeviceUtc).TotalSeconds;
            double jumpDeltaSeconds = currentDiffSeconds - _lastDeviceOffsetBaselineSeconds;
            double threshold = jumpThresholdSeconds > 0d ? jumpThresholdSeconds : 120d;

            if (Math.Abs(jumpDeltaSeconds) >= threshold)
            {
                _lastDeviceOffsetBaselineSeconds = currentDiffSeconds;
                _deviceClockOffset = TimeSpan.FromSeconds(currentDiffSeconds);
                tamperInfo = new TimeTamperInfo(
                    ETimeTamperReason.DeviceClockJumped,
                    TimeSpan.FromSeconds(jumpDeltaSeconds),
                    trustedNow,
                    normalizedDeviceUtc);
                return true;
            }

            return false;
        }

        /// <summary>
        /// Checks on startup (before first sync) whether the device clock was moved behind the last persisted trusted UTC time.
        /// </summary>
        public bool CheckColdStartBackwardTamper(
            DateTime currentDeviceUtc,
            double toleranceSeconds,
            out TimeTamperInfo tamperInfo)
        {
            tamperInfo = default;
            if (_highWaterUtcMs <= 0L)
                return false;

            DateTime lastTrusted = TimeUtility.FromUnixTimeMilliseconds(_highWaterUtcMs);
            DateTime normalizedDeviceUtc = TimeUtility.EnsureUtc(currentDeviceUtc);
            TimeSpan backwardDiff = lastTrusted - normalizedDeviceUtc;
            double tolerance = toleranceSeconds > 0d ? toleranceSeconds : 120d;

            if (backwardDiff.TotalSeconds > tolerance)
            {
                tamperInfo = new TimeTamperInfo(
                    ETimeTamperReason.ClockMovedBeforeLastTrustedTime,
                    backwardDiff,
                    lastTrusted,
                    normalizedDeviceUtc);
                return true;
            }

            return false;
        }
    }
}
