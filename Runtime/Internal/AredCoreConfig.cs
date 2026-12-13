using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Ared.Core.Internal
{
    [CreateAssetMenu(menuName = "AredCore/AredCore Config", fileName = "AredCoreConfig")]
    public class AredCoreConfig : ScriptableObject
    {
        public const string ResourceName = "AredCoreConfig";
        public const string DefaultFolderPath = "Assets/Resources";
        public const string DefaultAssetPath = DefaultFolderPath + "/" + ResourceName + ".asset";

        // Scripting define symbols used to exclude embedded external modules from compilation & builds
        public const string DisableEDM4UDefine = "ARED_DISABLE_EDM4U";
        public const string DisableFacebookSdkDefine = "ARED_DISABLE_FACEBOOK_SDK";
        public const string DisableGameAnalyticsDefine = "ARED_DISABLE_GAME_ANALYTICS";
        public const string DisableVibrationDefine = "ARED_DISABLE_VIBRATION";
        public const string DisableDOTweenDefine = "ARED_DISABLE_DOTWEEN";

        [Header("External Modules")]
        [Tooltip("Enable embedded Google External Dependency Manager (EDM4U). Disable if your project already includes EDM4U or if it causes conflicts.")]
        [SerializeField] private bool enableEDM4U = true;

        [Tooltip("Enable embedded Facebook SDK. Disable if your project already includes Facebook SDK or does not need it.")]
        [SerializeField] private bool enableFacebookSDK = true;

        [Tooltip("Enable embedded GameAnalytics SDK. Disable if your project already includes GameAnalytics SDK or does not need it.")]
        [SerializeField] private bool enableGameAnalytics = true;

        [Tooltip("Enable embedded Vibration module. Disable if your project already includes a Vibration plugin or does not need it.")]
        [SerializeField] private bool enableVibration = true;

        [Tooltip("Enable embedded DOTween module. Disable if your project already includes DOTween or DOTween Pro.")]
        [SerializeField] private bool enableDOTween = true;

        [Header("Analytics")]
        [Tooltip("When enabled, GameAnalytics SDK is initialized and receives real analytics events while running in the Unity Editor (useful for local testing). When disabled, events are diverted to Console logs in the Editor.")]
        [SerializeField] private bool sendAnalyticsEventsInEditor = false;

        [Tooltip("When 'Send Analytics Events In Editor' is enabled, also log sent events to the Unity Console for visibility while testing.")]
        [SerializeField] private bool logAnalyticsEventsInEditor = true;

        [Header("Time Manager")]
        [Tooltip("Automatically synchronize UTC time on application startup (BeforeSceneLoad).")]
        [SerializeField] private bool enableTimeAutoSyncOnStart = true;

        [Tooltip("Primary Cloudflare Worker URL returning UTC timestamp JSON. Leave empty to use fallback endpoints directly.")]
        [SerializeField] private string primaryTimeUrl = "";

        [Tooltip("Primary fallback Cloudflare trace URL used if the primary Worker endpoint fails.")]
        [SerializeField] private string fallbackTraceUrl = "https://www.cloudflare.com/cdn-cgi/trace";

        [Tooltip("If both the primary Worker and primary Cloudflare trace fail, also try the secondary trace URL (e.g. 1.1.1.1).")]
        [SerializeField] private bool enableSecondaryTraceFallback = true;

        [Tooltip("Secondary fallback Cloudflare trace URL.")]
        [SerializeField] private string secondaryTraceUrl = "https://1.1.1.1/cdn-cgi/trace";

        [Tooltip("Per-endpoint HTTP request timeout in seconds.")]
        [SerializeField] private float timeRequestTimeoutSeconds = 5f;

        [Tooltip("Automatically re-synchronize UTC time when the app resumes from background.")]
        [SerializeField] private bool timeAutoSyncOnResume = true;

        [Tooltip("Minimum background pause duration (seconds) before triggering an automatic resume re-sync.")]
        [SerializeField] private float timeResumeSyncCooldownSeconds = 5f;

        [Tooltip("Optional periodic background re-sync interval in seconds while active (0 = disabled).")]
        [SerializeField] private float timePeriodicSyncIntervalSeconds = 0f;

        [Tooltip("Allowed difference in seconds between trusted UTC and device clock before firing OnTimeTamperDetected.")]
        [SerializeField] private float timeTamperSkewThresholdSeconds = 120f;

        [Tooltip("Emit detailed TimeManager sync and failover diagnostic logs to the Console.")]
        [SerializeField] private bool timeEnableVerboseLogging = false;

        public bool EnableEDM4U
        {
            get => enableEDM4U;
            set => enableEDM4U = value;
        }

        public bool EnableFacebookSDK
        {
            get => enableFacebookSDK;
            set => enableFacebookSDK = value;
        }

        public bool EnableGameAnalytics
        {
            get => enableGameAnalytics;
            set => enableGameAnalytics = value;
        }

        public bool EnableVibration
        {
            get => enableVibration;
            set => enableVibration = value;
        }

        public bool EnableDOTween
        {
            get => enableDOTween;
            set => enableDOTween = value;
        }

        public bool SendAnalyticsEventsInEditor
        {
            get => sendAnalyticsEventsInEditor;
            set => sendAnalyticsEventsInEditor = value;
        }

        public bool LogAnalyticsEventsInEditor
        {
            get => logAnalyticsEventsInEditor;
            set => logAnalyticsEventsInEditor = value;
        }

        public bool EnableTimeAutoSyncOnStart
        {
            get => enableTimeAutoSyncOnStart;
            set => enableTimeAutoSyncOnStart = value;
        }

        public string PrimaryTimeUrl
        {
            get => primaryTimeUrl;
            set => primaryTimeUrl = value;
        }

        public string FallbackTraceUrl
        {
            get => fallbackTraceUrl;
            set => fallbackTraceUrl = value;
        }

        public bool EnableSecondaryTraceFallback
        {
            get => enableSecondaryTraceFallback;
            set => enableSecondaryTraceFallback = value;
        }

        public string SecondaryTraceUrl
        {
            get => secondaryTraceUrl;
            set => secondaryTraceUrl = value;
        }

        public float TimeRequestTimeoutSeconds
        {
            get => Mathf.Max(1f, timeRequestTimeoutSeconds);
            set => timeRequestTimeoutSeconds = Mathf.Max(1f, value);
        }

        public bool TimeAutoSyncOnResume
        {
            get => timeAutoSyncOnResume;
            set => timeAutoSyncOnResume = value;
        }

        public float TimeResumeSyncCooldownSeconds
        {
            get => Mathf.Max(0f, timeResumeSyncCooldownSeconds);
            set => timeResumeSyncCooldownSeconds = Mathf.Max(0f, value);
        }

        public float TimePeriodicSyncIntervalSeconds
        {
            get => Mathf.Max(0f, timePeriodicSyncIntervalSeconds);
            set => timePeriodicSyncIntervalSeconds = Mathf.Max(0f, value);
        }

        public float TimeTamperSkewThresholdSeconds
        {
            get => Mathf.Max(5f, timeTamperSkewThresholdSeconds);
            set => timeTamperSkewThresholdSeconds = Mathf.Max(5f, value);
        }

        public bool TimeEnableVerboseLogging
        {
            get => timeEnableVerboseLogging;
            set => timeEnableVerboseLogging = value;
        }

        private static AredCoreConfig _instance;

        /// <summary>
        /// Gets the active AredCoreConfig asset (loaded from Resources/AredCoreConfig,
        /// or located via AssetDatabase in the Unity Editor). Falls back to an in-memory
        /// default instance if no config asset has been created yet.
        /// </summary>
        public static AredCoreConfig Instance
        {
            get
            {
                if (_instance == null)
                {
                    _instance = LoadConfigAsset();
                    if (_instance == null)
                    {
                        _instance = CreateInstance<AredCoreConfig>();
                        _instance.hideFlags = HideFlags.HideAndDontSave;
                    }
                }
                return _instance;
            }
        }

        /// <summary>
        /// Clears the cached config instance so the next access reloads from disk/Resources.
        /// </summary>
        public static void Reload()
        {
            _instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _instance = null;
        }

        private static AredCoreConfig LoadConfigAsset()
        {
            var config = Resources.Load<AredCoreConfig>(ResourceName);
            if (config != null)
                return config;

#if UNITY_EDITOR
            var guids = AssetDatabase.FindAssets($"t:{typeof(AredCoreConfig).FullName}");
            if (guids != null && guids.Length > 0)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[0]);
                config = AssetDatabase.LoadAssetAtPath<AredCoreConfig>(path);
                if (config != null)
                    return config;
            }
#endif
            return null;
        }
    }
}
