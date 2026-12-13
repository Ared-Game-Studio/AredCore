using System;

namespace Ared.Core.TimeManager.Data
{
    /// <summary>
    /// Diagnostic payload emitted when device clock tampering or large clock skew is detected.
    /// </summary>
    public readonly struct TimeTamperInfo
    {
        public ETimeTamperReason Reason { get; }
        public TimeSpan Offset { get; }
        public DateTime TrustedUtc { get; }
        public DateTime DeviceUtc { get; }

        public TimeTamperInfo(
            ETimeTamperReason reason,
            TimeSpan offset,
            DateTime trustedUtc,
            DateTime deviceUtc)
        {
            Reason = reason;
            Offset = offset;
            TrustedUtc = DateTime.SpecifyKind(trustedUtc, DateTimeKind.Utc);
            DeviceUtc = DateTime.SpecifyKind(deviceUtc, DateTimeKind.Utc);
        }

        public override string ToString()
        {
            return $"[{Reason}] Offset={Offset.TotalSeconds:+0.0;-0.0;0.0}s TrustedUtc={TrustedUtc:O} DeviceUtc={DeviceUtc:O}";
        }
    }
}
