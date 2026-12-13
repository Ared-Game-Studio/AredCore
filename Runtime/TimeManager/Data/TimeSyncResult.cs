using System;

namespace Ared.Core.TimeManager.Data
{
    /// <summary>
    /// Outcome of a TimeManager synchronization attempt.
    /// </summary>
    public readonly struct TimeSyncResult
    {
        public bool Success { get; }
        public DateTime UtcNow { get; }
        public ETimeSource Source { get; }
        public string EndpointUrl { get; }
        public double RoundTripMilliseconds { get; }
        public TimeSpan DeviceClockOffset { get; }
        public string Error { get; }

        public TimeSyncResult(
            bool success,
            DateTime utcNow,
            ETimeSource source,
            string endpointUrl,
            double roundTripMilliseconds,
            TimeSpan deviceClockOffset,
            string error)
        {
            Success = success;
            UtcNow = utcNow;
            Source = source;
            EndpointUrl = endpointUrl ?? string.Empty;
            RoundTripMilliseconds = roundTripMilliseconds;
            DeviceClockOffset = deviceClockOffset;
            Error = error ?? string.Empty;
        }

        public static TimeSyncResult Succeeded(
            DateTime utcNow,
            ETimeSource source,
            string endpointUrl,
            double roundTripMilliseconds,
            TimeSpan deviceClockOffset)
        {
            return new TimeSyncResult(
                true,
                DateTime.SpecifyKind(utcNow, DateTimeKind.Utc),
                source,
                endpointUrl,
                roundTripMilliseconds,
                deviceClockOffset,
                string.Empty);
        }

        public static TimeSyncResult Failed(string error)
        {
            return new TimeSyncResult(
                false,
                default,
                ETimeSource.None,
                string.Empty,
                0d,
                TimeSpan.Zero,
                string.IsNullOrEmpty(error) ? "Time synchronization failed." : error);
        }

        public override string ToString()
        {
            return Success
                ? $"[Success] {UtcNow:O} via {Source} ({EndpointUrl}) RTT={RoundTripMilliseconds:F0}ms Offset={DeviceClockOffset.TotalSeconds:+0.0;-0.0;0.0}s"
                : $"[Failed] {Error}";
        }
    }
}
