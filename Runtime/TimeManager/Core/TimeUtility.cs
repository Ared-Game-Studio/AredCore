using System;

namespace Ared.Core.TimeManager.Core
{
    /// <summary>
    /// Pure C# UTC time conversion and gameplay helper calculations (daily tasks, idle earnings, Unix timestamps).
    /// </summary>
    public static class TimeUtility
    {
        public static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>
        /// Normalizes a DateTime into DateTimeKind.Utc. Local timestamps are converted via ToUniversalTime();
        /// Unspecified timestamps are treated as UTC without applying local timezone offset.
        /// </summary>
        public static DateTime EnsureUtc(DateTime dateTime)
        {
            switch (dateTime.Kind)
            {
                case DateTimeKind.Utc:
                    return dateTime;
                case DateTimeKind.Local:
                    return dateTime.ToUniversalTime();
                default:
                    return DateTime.SpecifyKind(dateTime, DateTimeKind.Utc);
            }
        }

        public static long ToUnixTimeSeconds(DateTime utcDateTime)
        {
            DateTime utc = EnsureUtc(utcDateTime);
            return new DateTimeOffset(utc).ToUnixTimeSeconds();
        }

        public static long ToUnixTimeMilliseconds(DateTime utcDateTime)
        {
            DateTime utc = EnsureUtc(utcDateTime);
            return new DateTimeOffset(utc).ToUnixTimeMilliseconds();
        }

        public static DateTime FromUnixTimeSeconds(long unixSeconds)
        {
            return DateTimeOffset.FromUnixTimeSeconds(unixSeconds).UtcDateTime;
        }

        public static DateTime FromUnixTimeMilliseconds(long unixMilliseconds)
        {
            return DateTimeOffset.FromUnixTimeMilliseconds(unixMilliseconds).UtcDateTime;
        }

        /// <summary>
        /// Returns elapsed duration between a past UTC timestamp and current UTC time.
        /// Clamps negative values to TimeSpan.Zero by default for safe idle-earnings calculations.
        /// </summary>
        public static TimeSpan GetElapsed(DateTime pastUtc, DateTime currentUtc, bool clampNegativeToZero = true)
        {
            TimeSpan delta = EnsureUtc(currentUtc) - EnsureUtc(pastUtc);
            if (clampNegativeToZero && delta < TimeSpan.Zero)
                return TimeSpan.Zero;
            return delta;
        }

        /// <summary>
        /// Returns true if both timestamps fall on the same UTC calendar date (YYYY-MM-DD).
        /// </summary>
        public static bool IsSameUtcDay(DateTime aUtc, DateTime bUtc)
        {
            DateTime a = EnsureUtc(aUtc);
            DateTime b = EnsureUtc(bUtc);
            return a.Year == b.Year && a.Month == b.Month && a.Day == b.Day;
        }

        /// <summary>
        /// Returns the number of whole UTC calendar days elapsed from pastUtc's date to currentUtc's date.
        /// Positive when currentUtc is on a later UTC calendar day; 0 on the same day; negative if pastUtc is in the future.
        /// </summary>
        public static int GetUtcDayDelta(DateTime pastUtc, DateTime currentUtc)
        {
            DateTime pastDate = EnsureUtc(pastUtc).Date;
            DateTime currentDate = EnsureUtc(currentUtc).Date;
            return (int)(currentDate - pastDate).TotalDays;
        }

        /// <summary>
        /// Returns the next upcoming UTC midnight (00:00:00Z of the following calendar day).
        /// </summary>
        public static DateTime GetNextUtcMidnight(DateTime currentUtc)
        {
            DateTime utc = EnsureUtc(currentUtc);
            return new DateTime(utc.Year, utc.Month, utc.Day, 0, 0, 0, DateTimeKind.Utc).AddDays(1);
        }

        /// <summary>
        /// Returns the remaining TimeSpan until the next UTC midnight (daily reset countdown).
        /// </summary>
        public static TimeSpan GetTimeUntilNextUtcMidnight(DateTime currentUtc)
        {
            DateTime utc = EnsureUtc(currentUtc);
            return GetNextUtcMidnight(utc) - utc;
        }
    }
}
