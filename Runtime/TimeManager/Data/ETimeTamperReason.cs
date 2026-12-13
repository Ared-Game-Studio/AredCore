namespace Ared.Core.TimeManager.Data
{
    /// <summary>
    /// Reason a potential device-clock manipulation or large skew event was raised.
    /// </summary>
    public enum ETimeTamperReason
    {
        /// <summary>Device UTC clock differs from verified network UTC time beyond the configured skew threshold.</summary>
        DeviceClockSkew = 0,

        /// <summary>Device UTC clock shifted abruptly relative to monotonic uptime while the app was running.</summary>
        DeviceClockJumped = 1,

        /// <summary>Device UTC clock is earlier than the last persisted trusted UTC timestamp.</summary>
        ClockMovedBeforeLastTrustedTime = 2,
    }
}
