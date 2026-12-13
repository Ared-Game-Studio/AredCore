using System;
using System.Collections;
using UnityEngine;
using System.Linq;
using Ared.Core.Internal;
using NaughtyAttributes;
using Ared.Core.LocalNotification.Data;
#if UNITY_ANDROID
using Unity.Notifications.Android;
#endif
#if UNITY_IOS
using Unity.Notifications.iOS;
#endif
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Ared.Core.LocalNotification
{
    public class NotificationHandler : MonoBehaviour, ILogOrigin
    {
        [Header("Data")] 
        [SerializeField] private NotificationsConfig notificationsData;
        [Space, Header("Debugging")] 
        [InfoBox("If true, relative delay 'Time' in definitions is treated as Seconds (exact-time notifications still use their configured clock time).")] [SerializeField]
        private bool isTestMode;


        public ILogOrigin Logger => this;
        public ELogOrigin LogOrigin => ELogOrigin.LocalNotification;
        


        private void Awake()
        {
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
            if (notificationsData == null)
            {
                Logger.LogError("Notifications Config is not assigned.");
                return;
            }
            
            InitializeAndroid();
            InitializeIOS();

            CancelAllNotifications();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus)
            {
                CancelAllNotifications();
            }
            else
            {
                ScheduleAllNotifications();
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus)
            {
                ScheduleAllNotifications();
            }
            else
            {
                CancelAllNotifications();
            }
        }

        private void OnApplicationQuit()
        {
            ScheduleAllNotifications();
        }

        //*************************** Android ***************************//

        private void InitializeAndroid()
        {
#if UNITY_ANDROID
            var channel = new AndroidNotificationChannel()
            {
                Id = notificationsData.AndroidChannelId,
                Name = notificationsData.AndroidChannelName,
                Importance = Importance.Default,
                Description = notificationsData.AndroidChannelDescription,
            };
            AndroidNotificationCenter.RegisterNotificationChannel(channel);

            // Request permission for Android 13+
            StartCoroutine(RequestNotificationPermission());
#endif
        }

        private IEnumerator RequestNotificationPermission()
        {
#if UNITY_ANDROID
            var request = new PermissionRequest();
            if (request.Status == PermissionStatus.RequestPending)
                yield return request;
            Debug.Log("Permission result: " + request.Status);
#else
        yield return null;
#endif
        }

        //***************************** iOS *****************************//

        private void InitializeIOS()
        {
#if UNITY_IOS
        StartCoroutine(RequestAuthorization());
#endif
        }
        
        private IEnumerator RequestAuthorization()
        {
#if UNITY_IOS
            var authorizationOption = AuthorizationOption.Alert | AuthorizationOption.Badge;
            using (var req = new AuthorizationRequest(authorizationOption, true))
            {
                while (!req.IsFinished)
                {
                    yield return null;
                };

                string res = "\n RequestAuthorization:";
                res += "\n finished: " + req.IsFinished;
                res += "\n granted :  " + req.Granted;
                res += "\n error:  " + req.Error;
                res += "\n deviceToken:  " + req.DeviceToken;
                Debug.Log(res);
            }
#else
            yield return null;
#endif
        }

        //************************** Scheduling **************************//

        private void ScheduleAllNotifications()
        {
#if UNITY_EDITOR
            return;
#endif
            
            if (notificationsData == null) return;
            
            if (!notificationsData.EnableNotifications) return;

            CancelAllNotifications();

            if (notificationsData.Notifications == null || notificationsData.Notifications.Length == 0)
                return;

            var filteredNotifications = notificationsData.Notifications
                .GroupBy(n => n.scheduleType == ENotificationScheduleType.ExactTime
                    ? (n.scheduleType, 0f, default(ENotificationTimingMeasure), Math.Max(0, n.exactDayOffset), Mathf.Clamp(n.exactHour, 0, 23), Mathf.Clamp(n.exactMinute, 0, 59))
                    : (n.scheduleType, n.time, n.timingMeasure, 0, 0, 0))
                .Select(g => g.ElementAt(UnityEngine.Random.Range(0, g.Count())))
                .ToList();

            foreach (NotificationData notifData in filteredNotifications)
            {
                ScheduleNotification(notifData, notificationsData);
            }

            Logger.Log($"[NotificationHandler] Scheduled {filteredNotifications.Count} notifications (Test Mode: {isTestMode})");
        }

        private void ScheduleNotification(NotificationData notifData, NotificationsConfig allData)
        {
            DateTime now = DateTime.Now;
            DateTime fireTime = notifData.CalculateFireTime(now, isTestMode);

#if UNITY_ANDROID
            var notification = new AndroidNotification();

            notification.Title = notifData.title;
            notification.Text = notifData.text;
            notification.FireTime = fireTime;
            if (!string.IsNullOrEmpty(allData.SmallIconID))
                notification.SmallIcon = allData.SmallIconID;
            if (!string.IsNullOrEmpty(allData.LargeIconID))
                notification.LargeIcon = allData.LargeIconID;

            var id = AndroidNotificationCenter.SendNotification(notification, allData.AndroidChannelId);
            Logger.Log($"[NotificationHandler] Scheduled Android notification ID: {id} - FireTime: {fireTime} ({notifData.scheduleType})");
#endif

#if UNITY_IOS
            iOSNotificationTrigger trigger;
            if (notifData.scheduleType == ENotificationScheduleType.ExactTime)
            {
                trigger = new iOSNotificationCalendarTrigger()
                {
                    Year = fireTime.Year,
                    Month = fireTime.Month,
                    Day = fireTime.Day,
                    Hour = fireTime.Hour,
                    Minute = fireTime.Minute,
                    Second = 0,
                    Repeats = false
                };
            }
            else
            {
                TimeSpan timeInterval = fireTime - now;
                if (timeInterval < TimeSpan.FromSeconds(1))
                    timeInterval = TimeSpan.FromSeconds(1);

                trigger = new iOSNotificationTimeIntervalTrigger()
                {
                    TimeInterval = timeInterval,
                    Repeats = false
                };
            }

            var iosNotification = new iOSNotification()
            {
                Identifier = Guid.NewGuid().ToString(),
                Title = notifData.title,
                Body = notifData.text,
                ShowInForeground = true,
                ForegroundPresentationOption = (PresentationOption.Alert | PresentationOption.Sound),
                CategoryIdentifier = "category_a",
                ThreadIdentifier = "thread1",
                Trigger = trigger,
            };

            iOSNotificationCenter.ScheduleNotification(iosNotification);
            Logger.Log($"[NotificationHandler] Scheduled iOS notification - FireTime: {fireTime} ({notifData.scheduleType})");
#endif
        }

        private void CancelAllNotifications()
        {
#if UNITY_ANDROID
            AndroidNotificationCenter.CancelAllNotifications();
#endif
#if UNITY_IOS
        iOSNotificationCenter.RemoveAllScheduledNotifications();
        iOSNotificationCenter.RemoveAllDeliveredNotifications();
#endif
        }
        
        
        
        
#if UNITY_EDITOR
        [MenuItem("Ared/LocalNotification/Create Notification Handler")]
        private static void CreateNotificationHandler()
        {
            GameObject go = new GameObject("_NotificationHandler_");
            var handler = go.AddComponent<NotificationHandler>();
            
            //set config asset if exists
            NotificationsConfig config = AssetDatabase.LoadAssetAtPath<NotificationsConfig>(NotificationsConfig.ConfigDefaultPath);
            if (config != null)
            {
                handler.notificationsData = config;
                EditorUtility.SetDirty(go);
            }
            
            Undo.RegisterCreatedObjectUndo(go, "Create Notification Handler");
            Selection.activeObject = go;
        }
#endif
    }
}