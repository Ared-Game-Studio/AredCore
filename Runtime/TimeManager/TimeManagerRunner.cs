using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using Ared.Core.Internal;
using Ared.Core.TimeManager.Core;
using Ared.Core.TimeManager.Data;
using UnityEngine;
using UnityEngine.Networking;

namespace Ared.Core.TimeManager
{
    /// <summary>
    /// Internal hidden DontDestroyOnLoad MonoBehaviour responsible for driving UnityWebRequest coroutines,
    /// application pause/resume hooks, periodic sync timers, and in-session clock jump monitoring.
    /// </summary>
    internal sealed class TimeManagerRunner : MonoBehaviour
    {
        private const float ClockJumpCheckIntervalSeconds = 2f;

        private bool _isRunningSync;
        private int _syncRunId;
        private double _nextPeriodicSyncRealtime;
        private double _nextClockJumpCheckRealtime;

        internal void BeginSync()
        {
            if (_isRunningSync)
                return;

            _isRunningSync = true;
            int runId = ++_syncRunId;
            StartCoroutine(SyncChainCoroutine(runId));
        }

        private void Awake()
        {
            _nextClockJumpCheckRealtime = Time.realtimeSinceStartupAsDouble + ClockJumpCheckIntervalSeconds;
            ScheduleNextPeriodicSync();
        }

        private void Update()
        {
            double nowRealtime = Time.realtimeSinceStartupAsDouble;

            if (nowRealtime >= _nextClockJumpCheckRealtime)
            {
                _nextClockJumpCheckRealtime = nowRealtime + ClockJumpCheckIntervalSeconds;
                TimeManager.HandlePeriodicClockCheck();
            }

            float periodicInterval = AredCoreConfig.Instance.TimePeriodicSyncIntervalSeconds;
            if (periodicInterval > 0f)
            {
                if (_nextPeriodicSyncRealtime <= 0d)
                {
                    _nextPeriodicSyncRealtime = nowRealtime + periodicInterval;
                }
                else if (nowRealtime >= _nextPeriodicSyncRealtime && !TimeManager.IsSyncing)
                {
                    _nextPeriodicSyncRealtime = nowRealtime + periodicInterval;
                    TimeManager.LogVerbose("Triggering scheduled periodic UTC re-sync.");
                    TimeManager.Sync();
                }
            }
            else
            {
                _nextPeriodicSyncRealtime = 0d;
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            TimeManager.HandleApplicationPause(pauseStatus);
        }

        private void OnApplicationQuit()
        {
            TimeManager.HandleApplicationQuit();
        }

        private void OnDestroy()
        {
            TimeManager.HandleRunnerDestroyed(this);
        }

        private void ScheduleNextPeriodicSync()
        {
            float periodicInterval = AredCoreConfig.Instance.TimePeriodicSyncIntervalSeconds;
            _nextPeriodicSyncRealtime = periodicInterval > 0f
                ? Time.realtimeSinceStartupAsDouble + periodicInterval
                : 0d;
        }

        private IEnumerator SyncChainCoroutine(int runId)
        {
            try
            {
                if (TimeManager.IsDebugOfflineEnabled())
                {
                    MarkSyncComplete(runId);
                    TimeManager.HandleSyncFailure(
                        "Simulated offline mode is enabled in TimeManager debug settings.",
                        invalidateAnchorForDebugOffline: true);
                    yield break;
                }

                AredCoreConfig config = AredCoreConfig.Instance;
                List<TimeEndpointSpec> endpoints = TimeManager.BuildEndpointChain(config);
                if (endpoints.Count == 0)
                {
                    MarkSyncComplete(runId);
                    TimeManager.HandleSyncFailure("No time endpoints are configured in AredCoreConfig.");
                    yield break;
                }

                int timeoutSeconds = Mathf.Max(1, Mathf.CeilToInt(config.TimeRequestTimeoutSeconds));
                var errorSummary = new StringBuilder();

                for (int i = 0; i < endpoints.Count; i++)
                {
                    TimeEndpointSpec endpoint = endpoints[i];

                    if (endpoint.IsPrimaryWorker && TimeManager.IsDebugPrimaryWorkerFailureEnabled())
                    {
                        AppendError(errorSummary, endpoint.Label, "Simulated primary worker failure");
                        TimeManager.LogVerbose($"Skipping {endpoint.Label} ({endpoint.Url}): simulated failure active.");
                        continue;
                    }

                    TimeManager.LogVerbose($"Attempting UTC sync from {endpoint.Label}: {endpoint.Url}");

                    double startRealtime = Time.realtimeSinceStartupAsDouble;
                    string responseBody = null;
                    string dateHeader = null;
                    string requestError = null;
                    long responseCode = 0L;
                    bool httpSuccess = false;

                    using (UnityWebRequest request = UnityWebRequest.Get(endpoint.Url))
                    {
                        request.timeout = timeoutSeconds;
                        yield return request.SendWebRequest();

                        responseCode = request.responseCode;
#if UNITY_2020_1_OR_NEWER
                        httpSuccess = request.result == UnityWebRequest.Result.Success;
#else
                        httpSuccess = !request.isNetworkError && !request.isHttpError;
#endif
                        if (httpSuccess)
                        {
                            responseBody = request.downloadHandler != null ? request.downloadHandler.text : string.Empty;
                            dateHeader = request.GetResponseHeader("Date");
                        }
                        else
                        {
                            requestError = string.IsNullOrEmpty(request.error)
                                ? $"HTTP {responseCode}"
                                : $"{request.error} (HTTP {responseCode})";
                        }
                    }

                    double rttMs = Math.Max(0d, (Time.realtimeSinceStartupAsDouble - startRealtime) * 1000d);

                    if (!httpSuccess)
                    {
                        AppendError(errorSummary, endpoint.Label, requestError);
                        TimeManager.LogVerbose($"{endpoint.Label} failed after {rttMs:F0}ms: {requestError}");
                        continue;
                    }

                    if (TimeResponseParser.TryParseResponse(
                            responseBody,
                            dateHeader,
                            endpoint.IsTraceEndpoint,
                            out DateTime parsedUtc,
                            out bool usedDateHeaderFallback))
                    {
                        ETimeSource resolvedSource = usedDateHeaderFallback
                            ? ETimeSource.HttpDateHeader
                            : endpoint.Source;

                        ScheduleNextPeriodicSync();
                        MarkSyncComplete(runId);
                        TimeManager.HandleSyncSuccess(parsedUtc, resolvedSource, endpoint.Url, rttMs);
                        yield break;
                    }

                    AppendError(errorSummary, endpoint.Label, $"Unparseable response (HTTP {responseCode})");
                    TimeManager.LogVerbose($"{endpoint.Label} returned an unparseable payload.");
                }

                string networkHint = Application.internetReachability == NetworkReachability.NotReachable
                    ? " (device reports no internet reachability)"
                    : string.Empty;

                MarkSyncComplete(runId);
                TimeManager.HandleSyncFailure($"All configured time endpoints failed{networkHint}: {errorSummary}");
            }
            finally
            {
                MarkSyncComplete(runId);
            }
        }

        private void MarkSyncComplete(int runId)
        {
            if (_syncRunId == runId)
                _isRunningSync = false;
        }

        private static void AppendError(StringBuilder sb, string label, string detail)
        {
            if (sb.Length > 0)
                sb.Append(" | ");
            sb.Append(label).Append(": ").Append(detail);
        }
    }
}
