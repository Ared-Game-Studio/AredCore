#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using Ared.Core.Internal;
using Ared.Core.TimeManager.Data;
using UnityEditor;
using UnityEngine;

namespace Ared.Core.TimeManager.Editor
{
    /// <summary>
    /// Unity Editor diagnostic and simulation window for TimeManager.
    /// Accessible via Ared/TimeManager/Debug Window.
    /// </summary>
    public sealed class TimeManagerDebugWindow : EditorWindow
    {
        private const int MaxLogEntries = 40;

        private readonly TimeManagerEndpointTester _tester = new TimeManagerEndpointTester();
        private readonly List<string> _eventLog = new List<string>();

        private Vector2 _scrollPos;
        private Vector2 _logScrollPos;
        private int _customOffsetDays;
        private int _customOffsetHours;
        private int _customOffsetMinutes;
        private double _lastRepaintTime;

        private GUIStyle _badgeStyle;
        private GUIStyle _monoStyle;

        [MenuItem("Ared/TimeManager/Debug Window")]
        public static void OpenWindow()
        {
            var window = GetWindow<TimeManagerDebugWindow>("TimeManager Debug");
            window.minSize = new Vector2(460f, 520f);
            window.Show();
        }

        private void OnEnable()
        {
            TimeManager.OnTimeSynced += HandleTimeSynced;
            TimeManager.OnSyncFailed += HandleSyncFailed;
            TimeManager.OnTimeTamperDetected += HandleTamperDetected;
            EditorApplication.update += HandleEditorUpdate;
        }

        private void OnDisable()
        {
            TimeManager.OnTimeSynced -= HandleTimeSynced;
            TimeManager.OnSyncFailed -= HandleSyncFailed;
            TimeManager.OnTimeTamperDetected -= HandleTamperDetected;
            EditorApplication.update -= HandleEditorUpdate;
            _tester.Dispose();
        }

        private void HandleEditorUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - _lastRepaintTime >= 0.25d)
            {
                _lastRepaintTime = now;
                if (Application.isPlaying || _tester.IsRunning)
                    Repaint();
            }
        }

        private void HandleTimeSynced(TimeSyncResult result)
        {
            AddLog($"[{DateTime.UtcNow:HH:mm:ss}Z] SYNCED: {result}");
            Repaint();
        }

        private void HandleSyncFailed(TimeSyncResult result)
        {
            AddLog($"[{DateTime.UtcNow:HH:mm:ss}Z] FAILED: {result.Error}");
            Repaint();
        }

        private void HandleTamperDetected(TimeTamperInfo info)
        {
            AddLog($"[{DateTime.UtcNow:HH:mm:ss}Z] TAMPER: {info}");
            Repaint();
        }

        private void AddLog(string line)
        {
            _eventLog.Insert(0, line);
            if (_eventLog.Count > MaxLogEntries)
                _eventLog.RemoveAt(_eventLog.Count - 1);
        }

        private void EnsureStyles()
        {
            if (_badgeStyle == null)
            {
                _badgeStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    padding = new RectOffset(8, 8, 2, 2)
                };
            }

            if (_monoStyle == null)
            {
                _monoStyle = new GUIStyle(EditorStyles.label)
                {
                    wordWrap = true,
                    richText = false
                };
            }
        }

        private void OnGUI()
        {
            EnsureStyles();

            using (var scroll = new EditorGUILayout.ScrollViewScope(_scrollPos))
            {
                _scrollPos = scroll.scrollPosition;

                DrawHeaderToolbar();
                EditorGUILayout.Space(8);

                DrawRuntimeStatusSection();
                EditorGUILayout.Space(10);

                DrawSimulationSection();
                EditorGUILayout.Space(10);

                DrawEndpointProbeSection();
                EditorGUILayout.Space(10);

                DrawEventLogSection();
            }
        }

        private void DrawHeaderToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label("AredCore TimeManager", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();

                if (GUILayout.Button("Open AredCore Config", EditorStyles.toolbarButton))
                {
                    SettingsService.OpenProjectSettings("Project/AredCore");
                }
            }
        }

        private void DrawRuntimeStatusSection()
        {
            EditorGUILayout.LabelField("Runtime Status", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (!Application.isPlaying)
                {
                    EditorGUILayout.HelpBox(
                        "Enter Play Mode to view live synced UTC time and test runtime synchronization. " +
                        "Simulation toggles below persist into Play Mode, and Endpoint Probing works in Edit Mode.",
                        MessageType.Info);
                    return;
                }

                ETimeSyncState state = TimeManager.State;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Sync State", GUILayout.Width(140));
                    Color prevColor = GUI.color;
                    GUI.color = GetStateColor(state);
                    GUILayout.Label(
                        TimeManager.IsSyncing && state == ETimeSyncState.Synced ? "Synced (Refreshing...)" : state.ToString(),
                        _badgeStyle,
                        GUILayout.ExpandWidth(false));
                    GUI.color = prevColor;
                    GUILayout.FlexibleSpace();
                }

                bool hasSynced = TimeManager.TryGetUtcNow(out DateTime syncedUtc);
                EditorGUILayout.LabelField("Synced UTC", hasSynced ? $"{syncedUtc:yyyy-MM-dd HH:mm:ss.fff}Z" : "(Not synced)");
                EditorGUILayout.LabelField("Local Device UTC", $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss.fff}Z");

                if (hasSynced && TimeManager.TryGetTimeUntilNextUtcMidnight(out TimeSpan toMidnight))
                {
                    EditorGUILayout.LabelField("Next UTC Midnight", $"{(int)toMidnight.TotalHours:D2}h {toMidnight.Minutes:D2}m {toMidnight.Seconds:D2}s");
                }

                EditorGUILayout.LabelField("Active Source", TimeManager.LastSource.ToString());
                EditorGUILayout.LabelField("Endpoint URL", string.IsNullOrEmpty(TimeManager.LastEndpointUrl) ? "-" : TimeManager.LastEndpointUrl);
                EditorGUILayout.LabelField("Last RTT", TimeManager.LastRoundTripMs > 0d ? $"{TimeManager.LastRoundTripMs:F1} ms" : "-");
                EditorGUILayout.LabelField(
                    "Device Clock Offset",
                    TimeManager.DeviceClockOffset.HasValue
                        ? $"{TimeManager.DeviceClockOffset.Value.TotalSeconds:+0.00;-0.00;0.00} s"
                        : "-");
                EditorGUILayout.LabelField(
                    "Last Synced At",
                    TimeManager.LastSyncedAtUtc.HasValue
                        ? $"{TimeManager.LastSyncedAtUtc.Value:yyyy-MM-dd HH:mm:ss}Z"
                        : "-");

                EditorGUILayout.Space(6);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginDisabledGroup(TimeManager.IsSyncing);
                    if (GUILayout.Button("Force Sync Now", GUILayout.Height(24)))
                    {
                        TimeManager.Sync();
                    }
                    EditorGUI.EndDisabledGroup();

                    if (GUILayout.Button("Invalidate Anchor", GUILayout.Width(130), GUILayout.Height(24)))
                    {
                        TimeManager.DebugInvalidateAnchor();
                        AddLog($"[{DateTime.UtcNow:HH:mm:ss}Z] Anchor invalidated manually.");
                    }
                }
            }
        }

        private void DrawSimulationSection()
        {
            EditorGUILayout.LabelField("Editor Debug Simulation (Editor / Development Builds Only)", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                bool simOffline = EditorGUILayout.ToggleLeft(
                    new GUIContent(
                        "Simulate Offline Mode",
                        "Forces all sync attempts to fail immediately and invalidates the anchor on sync."),
                    TimeManager.DebugSimulateOffline);
                if (simOffline != TimeManager.DebugSimulateOffline)
                {
                    TimeManager.DebugSimulateOffline = simOffline;
                }

                bool simWorkerFail = EditorGUILayout.ToggleLeft(
                    new GUIContent(
                        "Simulate Primary Worker Failure",
                        "Forces the primary Cloudflare Worker endpoint to fail so /cdn-cgi/trace fallback is exercised."),
                    TimeManager.DebugSimulatePrimaryWorkerFailure);
                if (simWorkerFail != TimeManager.DebugSimulatePrimaryWorkerFailure)
                {
                    TimeManager.DebugSimulatePrimaryWorkerFailure = simWorkerFail;
                }

                EditorGUILayout.Space(6);

                TimeSpan currentOffset = TimeManager.DebugTimeOffset;
                EditorGUILayout.LabelField(
                    "Active Time Offset",
                    currentOffset == TimeSpan.Zero ? "None (Real UTC)" : FormatTimeSpan(currentOffset));

                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("-1d")) AddOffset(TimeSpan.FromDays(-1));
                    if (GUILayout.Button("-1h")) AddOffset(TimeSpan.FromHours(-1));
                    if (GUILayout.Button("+10m")) AddOffset(TimeSpan.FromMinutes(10));
                    if (GUILayout.Button("+1h")) AddOffset(TimeSpan.FromHours(1));
                    if (GUILayout.Button("+6h")) AddOffset(TimeSpan.FromHours(6));
                    if (GUILayout.Button("+1d")) AddOffset(TimeSpan.FromDays(1));
                    if (GUILayout.Button("+7d")) AddOffset(TimeSpan.FromDays(7));
                }

                EditorGUILayout.Space(4);
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUIUtility.labelWidth = 44f;
                    _customOffsetDays = EditorGUILayout.IntField("Days", _customOffsetDays);
                    _customOffsetHours = EditorGUILayout.IntField("Hrs", _customOffsetHours);
                    _customOffsetMinutes = EditorGUILayout.IntField("Min", _customOffsetMinutes);
                    EditorGUIUtility.labelWidth = 0f;

                    if (GUILayout.Button("Apply", GUILayout.Width(58)))
                    {
                        AddOffset(new TimeSpan(_customOffsetDays, _customOffsetHours, _customOffsetMinutes, 0));
                    }
                }

                EditorGUILayout.Space(6);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Reset Offset"))
                    {
                        TimeManager.DebugTimeOffset = TimeSpan.Zero;
                    }

                    if (GUILayout.Button("Reset All Simulation"))
                    {
                        TimeManager.ResetDebugSimulation();
                        _customOffsetDays = 0;
                        _customOffsetHours = 0;
                        _customOffsetMinutes = 0;
                    }
                }
            }
        }

        private void DrawEndpointProbeSection()
        {
            EditorGUILayout.LabelField("Endpoint Connectivity Probe (Works in Edit & Play Mode)", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginDisabledGroup(_tester.IsRunning);
                    if (GUILayout.Button(_tester.IsRunning ? "Probing Endpoints..." : "Test All Endpoints", GUILayout.Height(24)))
                    {
                        _tester.StartProbe(AredCoreConfig.Instance, Repaint);
                    }
                    EditorGUI.EndDisabledGroup();

                    if (_tester.IsRunning && GUILayout.Button("Cancel", GUILayout.Width(70), GUILayout.Height(24)))
                    {
                        _tester.Cancel();
                        Repaint();
                    }
                }

                IReadOnlyList<TimeEndpointProbeResult> results = _tester.Results;
                if (results.Count > 0)
                {
                    EditorGUILayout.Space(4);
                    for (int i = 0; i < results.Count; i++)
                    {
                        DrawProbeRow(results[i]);
                    }
                }
            }
        }

        private void DrawProbeRow(TimeEndpointProbeResult r)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(r.Label, EditorStyles.boldLabel);
                    GUILayout.FlexibleSpace();

                    Color prev = GUI.color;
                    if (r.Success)
                        GUI.color = new Color(0.5f, 0.95f, 0.55f);
                    else if (r.Error == "Testing...")
                        GUI.color = new Color(1f, 0.85f, 0.35f);
                    else
                        GUI.color = new Color(1f, 0.45f, 0.45f);

                    string status = r.Success
                        ? $"OK ({r.RoundTripMilliseconds:F0} ms)"
                        : (r.Error == "Testing..." ? "Testing..." : "Failed");

                    GUILayout.Label(status, EditorStyles.boldLabel);
                    GUI.color = prev;
                }

                EditorGUILayout.LabelField(r.Url, EditorStyles.miniLabel);

                if (r.Success)
                {
                    string extra = r.UsedDateHeaderFallback ? " (via HTTP Date header)" : string.Empty;
                    EditorGUILayout.LabelField($"UTC: {r.UtcTime:yyyy-MM-dd HH:mm:ss.fff}Z{extra}", EditorStyles.miniLabel);
                }
                else if (!string.IsNullOrEmpty(r.Error) && r.Error != "Testing...")
                {
                    EditorGUILayout.LabelField($"Error: {r.Error}", EditorStyles.miniLabel);
                }
            }
        }

        private void DrawEventLogSection()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField($"Session Event Log ({_eventLog.Count})", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Clear", GUILayout.Width(60)))
                {
                    _eventLog.Clear();
                }
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (_eventLog.Count == 0)
                {
                    EditorGUILayout.LabelField("No sync or tamper events recorded yet.", EditorStyles.miniLabel);
                    return;
                }

                using (var scroll = new EditorGUILayout.ScrollViewScope(_logScrollPos, GUILayout.Height(130)))
                {
                    _logScrollPos = scroll.scrollPosition;
                    for (int i = 0; i < _eventLog.Count; i++)
                    {
                        EditorGUILayout.LabelField(_eventLog[i], _monoStyle);
                    }
                }
            }
        }

        private static void AddOffset(TimeSpan delta)
        {
            TimeManager.DebugTimeOffset += delta;
        }

        private static string FormatTimeSpan(TimeSpan span)
        {
            string sign = span < TimeSpan.Zero ? "-" : "+";
            TimeSpan abs = span.Duration();
            return $"{sign}{(int)abs.TotalDays}d {abs.Hours:D2}h {abs.Minutes:D2}m {abs.Seconds:D2}s";
        }

        private static Color GetStateColor(ETimeSyncState state)
        {
            switch (state)
            {
                case ETimeSyncState.Synced:
                    return new Color(0.5f, 0.95f, 0.55f);
                case ETimeSyncState.Syncing:
                    return new Color(1f, 0.85f, 0.35f);
                case ETimeSyncState.Stale:
                    return new Color(1f, 0.65f, 0.3f);
                case ETimeSyncState.Failed:
                    return new Color(1f, 0.45f, 0.45f);
                default:
                    return new Color(0.75f, 0.75f, 0.75f);
            }
        }
    }
}
#endif
