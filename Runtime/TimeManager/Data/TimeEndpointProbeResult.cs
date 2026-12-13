using System;

namespace Ared.Core.TimeManager.Data
{
    /// <summary>
    /// Diagnostic result for probing a single configured time endpoint.
    /// </summary>
    public readonly struct TimeEndpointProbeResult
    {
        public string Label { get; }
        public string Url { get; }
        public ETimeSource Source { get; }
        public bool Success { get; }
        public DateTime UtcTime { get; }
        public double RoundTripMilliseconds { get; }
        public bool UsedDateHeaderFallback { get; }
        public string Error { get; }

        public TimeEndpointProbeResult(
            string label,
            string url,
            ETimeSource source,
            bool success,
            DateTime utcTime,
            double roundTripMilliseconds,
            bool usedDateHeaderFallback,
            string error)
        {
            Label = label ?? string.Empty;
            Url = url ?? string.Empty;
            Source = source;
            Success = success;
            UtcTime = success ? DateTime.SpecifyKind(utcTime, DateTimeKind.Utc) : default;
            RoundTripMilliseconds = roundTripMilliseconds;
            UsedDateHeaderFallback = usedDateHeaderFallback;
            Error = error ?? string.Empty;
        }
    }
}
