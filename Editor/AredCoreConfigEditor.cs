#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using Ared.Core.Internal;
using Ared.Core.TimeManager.Data;
using Ared.Core.TimeManager.Editor;
using UnityEditor;
using UnityEngine;
using Logger = Ared.Core.Internal.Logger;

namespace Ared.Core.Editor
{
    [CustomEditor(typeof(AredCoreConfig))]
    public class AredCoreConfigEditor : UnityEditor.Editor
    {
        private SerializedProperty _enableEDM4UProp;
        private SerializedProperty _enableFacebookSDKProp;
        private SerializedProperty _enableGameAnalyticsProp;
        private SerializedProperty _enableVibrationProp;
        private SerializedProperty _enableDOTweenProp;

        private SerializedProperty _sendAnalyticsInEditorProp;
        private SerializedProperty _logAnalyticsInEditorProp;

        private SerializedProperty _enableTimeAutoSyncOnStartProp;
        private SerializedProperty _primaryTimeUrlProp;
        private SerializedProperty _fallbackTraceUrlProp;
        private SerializedProperty _enableSecondaryTraceFallbackProp;
        private SerializedProperty _secondaryTraceUrlProp;
        private SerializedProperty _timeRequestTimeoutSecondsProp;
        private SerializedProperty _timeAutoSyncOnResumeProp;
        private SerializedProperty _timeResumeSyncCooldownSecondsProp;
        private SerializedProperty _timePeriodicSyncIntervalSecondsProp;
        private SerializedProperty _timeTamperSkewThresholdSecondsProp;
        private SerializedProperty _timeEnableVerboseLoggingProp;

        private TimeManagerEndpointTester _timeEndpointTester;
        private GUIStyle _statusLabelStyle;

        private void OnEnable()
        {
            _enableEDM4UProp = serializedObject.FindProperty("enableEDM4U");
            _enableFacebookSDKProp = serializedObject.FindProperty("enableFacebookSDK");
            _enableGameAnalyticsProp = serializedObject.FindProperty("enableGameAnalytics");
            _enableVibrationProp = serializedObject.FindProperty("enableVibration");
            _enableDOTweenProp = serializedObject.FindProperty("enableDOTween");

            _sendAnalyticsInEditorProp = serializedObject.FindProperty("sendAnalyticsEventsInEditor");
            _logAnalyticsInEditorProp = serializedObject.FindProperty("logAnalyticsEventsInEditor");

            _enableTimeAutoSyncOnStartProp = serializedObject.FindProperty("enableTimeAutoSyncOnStart");
            _primaryTimeUrlProp = serializedObject.FindProperty("primaryTimeUrl");
            _fallbackTraceUrlProp = serializedObject.FindProperty("fallbackTraceUrl");
            _enableSecondaryTraceFallbackProp = serializedObject.FindProperty("enableSecondaryTraceFallback");
            _secondaryTraceUrlProp = serializedObject.FindProperty("secondaryTraceUrl");
            _timeRequestTimeoutSecondsProp = serializedObject.FindProperty("timeRequestTimeoutSeconds");
            _timeAutoSyncOnResumeProp = serializedObject.FindProperty("timeAutoSyncOnResume");
            _timeResumeSyncCooldownSecondsProp = serializedObject.FindProperty("timeResumeSyncCooldownSeconds");
            _timePeriodicSyncIntervalSecondsProp = serializedObject.FindProperty("timePeriodicSyncIntervalSeconds");
            _timeTamperSkewThresholdSecondsProp = serializedObject.FindProperty("timeTamperSkewThresholdSeconds");
            _timeEnableVerboseLoggingProp = serializedObject.FindProperty("timeEnableVerboseLogging");

            _timeEndpointTester = new TimeManagerEndpointTester();
        }

        private void OnDisable()
        {
            if (_timeEndpointTester != null)
            {
                _timeEndpointTester.Dispose();
                _timeEndpointTester = null;
            }
        }

        public override void OnInspectorGUI()
        {
            var config = (AredCoreConfig)target;
            serializedObject.Update();

            EditorGUILayout.LabelField("AredCore General Settings", EditorStyles.boldLabel);
            EditorGUILayout.Space(6);

            DrawExternalModulesSection(config);

            EditorGUILayout.Space(12);

            DrawAnalyticsSection();

            EditorGUILayout.Space(12);

            DrawTimeManagerSection(config);

            if (serializedObject.ApplyModifiedProperties())
            {
                AredCoreConfig.Reload();
            }
        }

        private void DrawExternalModulesSection(AredCoreConfig config)
        {
            EditorGUILayout.LabelField("External Modules", EditorStyles.boldLabel);

            EditorGUILayout.Space(4);

            DrawModuleToggleRow(
                _enableEDM4UProp,
                "External Dependency Manager (EDM4U)",
                "Enable embedded Google External Dependency Manager (EDM4U).",
                AredCoreConfig.DisableEDM4UDefine);

            DrawModuleToggleRow(
                _enableFacebookSDKProp,
                "Facebook SDK",
                "Enable embedded Facebook SDK.",
                AredCoreConfig.DisableFacebookSdkDefine);

            DrawModuleToggleRow(
                _enableGameAnalyticsProp,
                "GameAnalytics SDK",
                "Enable embedded GameAnalytics SDK.",
                AredCoreConfig.DisableGameAnalyticsDefine);

            DrawModuleToggleRow(
                _enableVibrationProp,
                "Vibration",
                "Enable embedded Vibration module.",
                AredCoreConfig.DisableVibrationDefine);

            DrawModuleToggleRow(
                _enableDOTweenProp,
                "DOTween",
                "Enable embedded DOTween module. Disable if your project already includes DOTween or DOTween Pro.",
                AredCoreConfig.DisableDOTweenDefine);

            if (serializedObject.hasModifiedProperties)
            {
                serializedObject.ApplyModifiedProperties();
                serializedObject.Update();
            }

            if (AredCoreExternalModulesController.HasPendingDefineChanges(config))
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.HelpBox(
                    "External module changes require updating Scripting Define Symbols and recompiling scripts.",
                    MessageType.Warning);

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Apply Module Changes", GUILayout.Height(24)))
                    {
                        AredCoreExternalModulesController.ApplyConfigDefines(config);
                        AssetDatabase.SaveAssets();
                    }

                    if (GUILayout.Button("Revert", GUILayout.Width(70), GUILayout.Height(24)))
                    {
                        AredCoreExternalModulesController.SyncConfigFromCurrentDefines(config);
                        serializedObject.Update();
                    }
                }
            }
        }

        private void DrawModuleToggleRow(SerializedProperty prop, string label, string tooltip, string disableDefine)
        {
            if (prop == null)
                return;

            if (_statusLabelStyle == null)
            {
                _statusLabelStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    alignment = TextAnchor.MiddleRight
                };
            }

            bool isCompiled = AredCoreExternalModulesController.IsModuleCurrentlyCompiled(disableDefine);
            bool desired = prop.boolValue;

            using (new EditorGUILayout.HorizontalScope())
            {
                bool nextValue = EditorGUILayout.ToggleLeft(
                    new GUIContent(label, tooltip),
                    desired,
                    GUILayout.MinWidth(120),
                    GUILayout.ExpandWidth(true));
                if (nextValue != desired)
                {
                    prop.boolValue = nextValue;
                    desired = nextValue;
                }

                string statusText = desired != isCompiled
                    ? (desired ? "Pending Enable" : "Pending Disable")
                    : (isCompiled ? "Compiled" : "Excluded");

                var prevColor = GUI.color;
                if (desired != isCompiled)
                    GUI.color = new Color(1f, 0.85f, 0.35f);
                else if (isCompiled)
                    GUI.color = new Color(0.55f, 0.9f, 0.55f);
                else
                    GUI.color = new Color(0.75f, 0.75f, 0.75f);

                GUILayout.Label(statusText, _statusLabelStyle, GUILayout.Width(96));
                GUI.color = prevColor;
            }
        }

        private void DrawAnalyticsSection()
        {
            EditorGUILayout.LabelField("Analytics", EditorStyles.boldLabel);

            bool isGameAnalyticsCompiled = AredCoreExternalModulesController.IsModuleCurrentlyCompiled(
                AredCoreConfig.DisableGameAnalyticsDefine);

            if (!isGameAnalyticsCompiled)
            {
                EditorGUILayout.HelpBox(
                    "Embedded GameAnalytics SDK is currently excluded from compilation.",
                    MessageType.Info);
            }

            EditorGUI.BeginDisabledGroup(!isGameAnalyticsCompiled);
            if (_sendAnalyticsInEditorProp != null)
            {
                bool sendInEditor = EditorGUILayout.ToggleLeft(
                    new GUIContent(
                        "Send Analytics Events In Editor",
                        "When enabled, GameAnalytics SDK is initialized and receives real analytics events while running in the Unity Editor."),
                    _sendAnalyticsInEditorProp.boolValue);
                if (sendInEditor != _sendAnalyticsInEditorProp.boolValue)
                    _sendAnalyticsInEditorProp.boolValue = sendInEditor;

                if (_sendAnalyticsInEditorProp.boolValue)
                {
                    if (_logAnalyticsInEditorProp != null)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            GUILayout.Space(16);
                            bool logInEditor = EditorGUILayout.ToggleLeft(
                                new GUIContent(
                                    "Also Log Events In Console",
                                    "Also log dispatched events to the Unity Console for visibility while testing."),
                                _logAnalyticsInEditorProp.boolValue);
                            if (logInEditor != _logAnalyticsInEditorProp.boolValue)
                                _logAnalyticsInEditorProp.boolValue = logInEditor;
                        }
                    }

                    EditorGUILayout.HelpBox(
                        "GameAnalytics SDK will be initialized and receive real events while running in the Unity Editor.",
                        MessageType.Info);
                }
                else
                {
                    EditorGUILayout.HelpBox(
                        "GameAnalytics events are diverted to Unity Console logs while running in the Unity Editor.",
                        MessageType.None);
                }
            }
            EditorGUI.EndDisabledGroup();
        }

        private void DrawTimeManagerSection(AredCoreConfig config)
        {
            EditorGUILayout.LabelField("Time Manager (UTC Sync)", EditorStyles.boldLabel);
            EditorGUILayout.Space(4);

            if (_enableTimeAutoSyncOnStartProp != null)
            {
                EditorGUILayout.PropertyField(
                    _enableTimeAutoSyncOnStartProp,
                    new GUIContent(
                        "Auto Sync On Startup",
                        "Automatically fetch verified UTC time on application launch (BeforeSceneLoad)."));
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Endpoints (Failover Order)", EditorStyles.miniBoldLabel);

            if (_primaryTimeUrlProp != null)
            {
                EditorGUILayout.PropertyField(
                    _primaryTimeUrlProp,
                    new GUIContent(
                        "Primary Worker URL",
                        "Primary Cloudflare Worker URL returning UTC JSON. Leave empty to use fallback endpoints directly."));
            }

            if (_fallbackTraceUrlProp != null)
            {
                EditorGUILayout.PropertyField(
                    _fallbackTraceUrlProp,
                    new GUIContent(
                        "Fallback Trace URL",
                        "Cloudflare trace URL used automatically if the primary Worker fails."));
            }

            if (_enableSecondaryTraceFallbackProp != null)
            {
                EditorGUILayout.PropertyField(
                    _enableSecondaryTraceFallbackProp,
                    new GUIContent(
                        "Enable Secondary Trace Fallback",
                        "Also attempt the secondary Cloudflare trace URL if both primary Worker and main trace fail."));

                if (_enableSecondaryTraceFallbackProp.boolValue && _secondaryTraceUrlProp != null)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(
                        _secondaryTraceUrlProp,
                        new GUIContent(
                            "Secondary Trace URL",
                            "Secondary Cloudflare trace fallback endpoint (e.g. https://1.1.1.1/cdn-cgi/trace)."));
                    EditorGUI.indentLevel--;
                }
            }

            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("Sync Policy & Anti-Tamper", EditorStyles.miniBoldLabel);

            if (_timeRequestTimeoutSecondsProp != null)
            {
                EditorGUILayout.PropertyField(
                    _timeRequestTimeoutSecondsProp,
                    new GUIContent(
                        "Request Timeout (s)",
                        "Per-endpoint HTTP timeout in seconds."));
                if (_timeRequestTimeoutSecondsProp.floatValue < 1f)
                    _timeRequestTimeoutSecondsProp.floatValue = 1f;
            }

            if (_timeAutoSyncOnResumeProp != null)
            {
                EditorGUILayout.PropertyField(
                    _timeAutoSyncOnResumeProp,
                    new GUIContent(
                        "Auto Re-Sync On Resume",
                        "Automatically re-sync UTC time when returning from background pause."));

                if (_timeAutoSyncOnResumeProp.boolValue && _timeResumeSyncCooldownSecondsProp != null)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(
                        _timeResumeSyncCooldownSecondsProp,
                        new GUIContent(
                            "Resume Cooldown (s)",
                            "Minimum background duration in seconds before triggering an automatic resume re-sync."));
                    if (_timeResumeSyncCooldownSecondsProp.floatValue < 0f)
                        _timeResumeSyncCooldownSecondsProp.floatValue = 0f;
                    EditorGUI.indentLevel--;
                }
            }

            if (_timePeriodicSyncIntervalSecondsProp != null)
            {
                EditorGUILayout.PropertyField(
                    _timePeriodicSyncIntervalSecondsProp,
                    new GUIContent(
                        "Periodic Sync Interval (s)",
                        "Optional periodic background re-sync interval in seconds while active (0 = disabled)."));
                if (_timePeriodicSyncIntervalSecondsProp.floatValue < 0f)
                    _timePeriodicSyncIntervalSecondsProp.floatValue = 0f;
            }

            if (_timeTamperSkewThresholdSecondsProp != null)
            {
                EditorGUILayout.PropertyField(
                    _timeTamperSkewThresholdSecondsProp,
                    new GUIContent(
                        "Tamper Skew Threshold (s)",
                        "Difference in seconds between verified UTC and device clock before firing OnTimeTamperDetected."));
                if (_timeTamperSkewThresholdSecondsProp.floatValue < 5f)
                    _timeTamperSkewThresholdSecondsProp.floatValue = 5f;
            }

            if (_timeEnableVerboseLoggingProp != null)
            {
                EditorGUILayout.PropertyField(
                    _timeEnableVerboseLoggingProp,
                    new GUIContent(
                        "Verbose Logging",
                        "Log detailed TimeManager endpoint attempts, failovers, and sync results."));
            }

            EditorGUILayout.Space(6);

            bool isTesting = _timeEndpointTester != null && _timeEndpointTester.IsRunning;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginDisabledGroup(isTesting);
                if (GUILayout.Button(isTesting ? "Testing Endpoints..." : "Test Endpoints", GUILayout.Height(24)))
                {
                    serializedObject.ApplyModifiedProperties();
                    AredCoreConfig.Reload();
                    _timeEndpointTester?.StartProbe(config, () =>
                    {
                        Repaint();
                        SettingsService.NotifySettingsProviderChanged();
                    });
                }
                EditorGUI.EndDisabledGroup();

                if (GUILayout.Button("Open Debug Window", GUILayout.Width(150), GUILayout.Height(24)))
                {
                    TimeManagerDebugWindow.OpenWindow();
                }
            }

            if (_timeEndpointTester != null && _timeEndpointTester.Results.Count > 0)
            {
                EditorGUILayout.Space(4);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    IReadOnlyList<TimeEndpointProbeResult> results = _timeEndpointTester.Results;
                    for (int i = 0; i < results.Count; i++)
                    {
                        TimeEndpointProbeResult r = results[i];
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            EditorGUILayout.LabelField(r.Label, EditorStyles.miniBoldLabel, GUILayout.Width(160));
                            Color prev = GUI.color;
                            if (r.Success)
                                GUI.color = new Color(0.5f, 0.95f, 0.55f);
                            else if (r.Error == "Testing...")
                                GUI.color = new Color(1f, 0.85f, 0.35f);
                            else
                                GUI.color = new Color(1f, 0.45f, 0.45f);

                            string status = r.Success
                                ? $"OK  {r.UtcTime:yyyy-MM-dd HH:mm:ss}Z ({r.RoundTripMilliseconds:F0} ms)"
                                : r.Error;
                            EditorGUILayout.LabelField(status, EditorStyles.miniLabel);
                            GUI.color = prev;
                        }
                    }
                }
            }
        }

        [MenuItem("Ared/Settings/Open AredCore Config", false, 2000)]
        public static void OpenOrCreateConfig()
        {
            var config = FindOrCreateConfigAsset();
            if (config != null)
            {
                Selection.activeObject = config;
                EditorGUIUtility.PingObject(config);
            }
        }

        internal static AredCoreConfig FindExistingConfigAsset()
        {
            var config = Resources.Load<AredCoreConfig>(AredCoreConfig.ResourceName);
            if (config != null)
                return config;

            var guids = AssetDatabase.FindAssets($"t:{typeof(AredCoreConfig).FullName}");
            if (guids != null && guids.Length > 0)
            {
                var path = AssetDatabase.GUIDToAssetPath(guids[0]);
                return AssetDatabase.LoadAssetAtPath<AredCoreConfig>(path);
            }

            return null;
        }

        internal static AredCoreConfig FindOrCreateConfigAsset()
        {
            var existing = FindExistingConfigAsset();
            if (existing != null)
                return existing;

            if (!AssetDatabase.IsValidFolder(AredCoreConfig.DefaultFolderPath))
            {
                Directory.CreateDirectory(AredCoreConfig.DefaultFolderPath);
                AssetDatabase.Refresh();
            }

            var config = ScriptableObject.CreateInstance<AredCoreConfig>();
            AredCoreExternalModulesController.SyncConfigFromCurrentDefines(config);
            AssetDatabase.CreateAsset(config, AredCoreConfig.DefaultAssetPath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            AredCoreConfig.Reload();
            Logger.Log($"Created AredCoreConfig at: {AredCoreConfig.DefaultAssetPath}", ELogOrigin.System);
            return config;
        }
    }

    internal static class AredCoreSettingsProvider
    {
        [SettingsProvider]
        public static SettingsProvider CreateSettingsProvider()
        {
            UnityEditor.Editor cachedEditor = null;

            return new SettingsProvider("Project/AredCore", SettingsScope.Project)
            {
                label = "AredCore",
                keywords = new HashSet<string>(new[]
                {
                    "Ared", "AredCore", "Analytics", "GameAnalytics", "Facebook", "EDM4U",
                    "Vibration", "DOTween", "External", "Modules", "Editor", "Config",
                    "Time", "TimeManager", "UTC", "Cloudflare", "Worker", "Trace"
                }),
                deactivateHandler = () =>
                {
                    if (cachedEditor != null)
                    {
                        Object.DestroyImmediate(cachedEditor);
                        cachedEditor = null;
                    }
                },
                guiHandler = _ =>
                {
                    EditorGUILayout.Space(8);
                    var config = AredCoreConfigEditor.FindExistingConfigAsset();

                    if (config == null)
                    {
                        if (cachedEditor != null)
                        {
                            Object.DestroyImmediate(cachedEditor);
                            cachedEditor = null;
                        }

                        EditorGUILayout.HelpBox(
                            $"No AredCoreConfig asset found. Create one at '{AredCoreConfig.DefaultAssetPath}' to customize AredCore general settings.",
                            MessageType.Info);

                        EditorGUILayout.Space(4);
                        if (GUILayout.Button("Create AredCore Config", GUILayout.Width(180)))
                        {
                            config = AredCoreConfigEditor.FindOrCreateConfigAsset();
                        }
                        return;
                    }

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("Config Asset", AssetDatabase.GetAssetPath(config));
                        if (GUILayout.Button("Ping", GUILayout.Width(60)))
                        {
                            EditorGUIUtility.PingObject(config);
                        }
                    }

                    EditorGUILayout.Space(6);
                    if (cachedEditor == null || cachedEditor.target != config)
                    {
                        if (cachedEditor != null)
                            Object.DestroyImmediate(cachedEditor);
                        cachedEditor = UnityEditor.Editor.CreateEditor(config);
                    }

                    if (cachedEditor != null)
                    {
                        cachedEditor.OnInspectorGUI();
                    }
                }
            };
        }
    }
}
#endif
