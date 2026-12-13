using System;
using UnityEngine;
using NaughtyAttributes;

namespace Ared.Core.LocalNotification.Data
{
    [Serializable]
    public struct NotificationData
    {
        [Header("Content")]
        public string title;
        [ResizableTextArea] public string text;
        public bool isRtl;

        [BoxGroup("Timing")]
        public ENotificationScheduleType scheduleType;

        // Relative delay settings (used when scheduleType == ENotificationScheduleType.RelativeDelay)
        [BoxGroup("Timing")]
        public float time;
        [BoxGroup("Timing")]
        public ENotificationTimingMeasure timingMeasure;

        // Exact time settings (used when scheduleType == ENotificationScheduleType.ExactTime)
        [BoxGroup("Timing"), Range(0, 23)]
        public int exactHour;
        [BoxGroup("Timing"), Range(0, 59)]
        public int exactMinute;
        [BoxGroup("Timing"), Min(0)]
        public int exactDayOffset;

        /// <summary>
        /// Calculates the next fire time for this notification relative to <paramref name="now"/>.
        /// </summary>
        public DateTime CalculateFireTime(DateTime now, bool isTestMode = false)
        {
            if (scheduleType == ENotificationScheduleType.ExactTime)
            {
                int hour = Mathf.Clamp(exactHour, 0, 23);
                int minute = Mathf.Clamp(exactMinute, 0, 59);
                int dayOffset = Math.Max(0, exactDayOffset);

                var target = new DateTime(now.Year, now.Month, now.Day, hour, minute, 0, now.Kind)
                    .AddDays(dayOffset);

                if (dayOffset == 0 && target <= now)
                {
                    target = target.AddDays(1);
                }

                return target;
            }

            if (isTestMode)
            {
                return now.AddSeconds(time);
            }

            return timingMeasure switch
            {
                ENotificationTimingMeasure.Seconds => now.AddSeconds(time),
                ENotificationTimingMeasure.Minutes => now.AddMinutes(time),
                ENotificationTimingMeasure.Hours => now.AddHours(time),
                _ => now.AddMinutes(time)
            };
        }
    }
}