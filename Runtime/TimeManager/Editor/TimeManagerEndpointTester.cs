#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Diagnostics;
using Ared.Core.Internal;
using Ared.Core.TimeManager.Core;
using Ared.Core.TimeManager.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

namespace Ared.Core.TimeManager.Editor
{
    /// <summary>
    /// Non-blocking Editor endpoint prober that tests every configured TimeManager endpoint
    /// in parallel using UnityWebRequest (works in both Edit Mode and Play Mode).
    /// </summary>
    public sealed class TimeManagerEndpointTester : IDisposable
    {
        private sealed class PendingProbe
        {
            public TimeEndpointSpec Spec;
            public UnityWebRequest Request;
            public UnityWebRequestAsyncOperation Operation;
            public Stopwatch Stopwatch;
            public bool Completed;
        }

        private readonly List<PendingProbe> _pending = new List<PendingProbe>();
        private readonly List<TimeEndpointProbeResult> _results = new List<TimeEndpointProbeResult>();
        private Action _onUpdated;
        private bool _isRunning;
        private bool _isSubscribed;

        public bool IsRunning => _isRunning;
        public IReadOnlyList<TimeEndpointProbeResult> Results => _results;

        public void StartProbe(AredCoreConfig config, Action onUpdated = null)
        {
            Cancel();
            _onUpdated = onUpdated;

            AredCoreConfig cfg = config != null ? config : AredCoreConfig.Instance;
            List<TimeEndpointSpec> chain = TimeManager.BuildEndpointChain(cfg);
            _results.Clear();

            if (chain.Count == 0)
            {
                _onUpdated?.Invoke();
                return;
            }

            int timeoutSeconds = Mathf.Max(1, Mathf.CeilToInt(cfg.TimeRequestTimeoutSeconds));

            for (int i = 0; i < chain.Count; i++)
            {
                TimeEndpointSpec spec = chain[i];
                _results.Add(new TimeEndpointProbeResult(
                    spec.Label,
                    spec.Url,
                    spec.Source,
                    false,
                    default,
                    0d,
                    false,
                    "Testing..."));

                UnityWebRequest request = UnityWebRequest.Get(spec.Url);
                request.timeout = timeoutSeconds;

                var sw = Stopwatch.StartNew();
                UnityWebRequestAsyncOperation op = request.SendWebRequest();

                _pending.Add(new PendingProbe
                {
                    Spec = spec,
                    Request = request,
                    Operation = op,
                    Stopwatch = sw,
                    Completed = false
                });
            }

            _isRunning = true;
            SubscribeUpdate();
            _onUpdated?.Invoke();
        }

        public void Cancel()
        {
            UnsubscribeUpdate();
            for (int i = 0; i < _pending.Count; i++)
            {
                if (_pending[i].Request != null)
                {
                    try
                    {
                        _pending[i].Request.Abort();
                        _pending[i].Request.Dispose();
                    }
                    catch
                    {
                        // Ignore dispose errors on already-terminated requests
                    }
                }
            }

            _pending.Clear();
            _isRunning = false;
        }

        public void Dispose()
        {
            Cancel();
            _onUpdated = null;
        }

        private void SubscribeUpdate()
        {
            if (_isSubscribed)
                return;

            EditorApplication.update += Tick;
            _isSubscribed = true;
        }

        private void UnsubscribeUpdate()
        {
            if (!_isSubscribed)
                return;

            EditorApplication.update -= Tick;
            _isSubscribed = false;
        }

        private void Tick()
        {
            bool anyChanged = false;
            bool anyRemaining = false;

            for (int i = 0; i < _pending.Count; i++)
            {
                PendingProbe probe = _pending[i];
                if (probe.Completed)
                    continue;

                if (probe.Operation == null || !probe.Operation.isDone)
                {
                    anyRemaining = true;
                    continue;
                }

                probe.Completed = true;
                probe.Stopwatch.Stop();
                double rttMs = probe.Stopwatch.Elapsed.TotalMilliseconds;
                anyChanged = true;

                try
                {
                    UnityWebRequest req = probe.Request;
                    long responseCode = req.responseCode;
#if UNITY_2020_1_OR_NEWER
                    bool httpSuccess = req.result == UnityWebRequest.Result.Success;
#else
                    bool httpSuccess = !req.isNetworkError && !req.isHttpError;
#endif
                    if (!httpSuccess)
                    {
                        string err = string.IsNullOrEmpty(req.error)
                            ? $"HTTP {responseCode}"
                            : $"{req.error} (HTTP {responseCode})";

                        _results[i] = new TimeEndpointProbeResult(
                            probe.Spec.Label,
                            probe.Spec.Url,
                            probe.Spec.Source,
                            false,
                            default,
                            rttMs,
                            false,
                            err);
                    }
                    else
                    {
                        string body = req.downloadHandler != null ? req.downloadHandler.text : string.Empty;
                        string dateHeader = req.GetResponseHeader("Date");

                        if (TimeResponseParser.TryParseResponse(
                                body,
                                dateHeader,
                                probe.Spec.IsTraceEndpoint,
                                out DateTime parsedUtc,
                                out bool usedDateHeader))
                        {
                            _results[i] = new TimeEndpointProbeResult(
                                probe.Spec.Label,
                                probe.Spec.Url,
                                usedDateHeader ? ETimeSource.HttpDateHeader : probe.Spec.Source,
                                true,
                                parsedUtc,
                                rttMs,
                                usedDateHeader,
                                string.Empty);
                        }
                        else
                        {
                            _results[i] = new TimeEndpointProbeResult(
                                probe.Spec.Label,
                                probe.Spec.Url,
                                probe.Spec.Source,
                                false,
                                default,
                                rttMs,
                                false,
                                $"Unparseable response (HTTP {responseCode})");
                        }
                    }
                }
                catch (Exception ex)
                {
                    _results[i] = new TimeEndpointProbeResult(
                        probe.Spec.Label,
                        probe.Spec.Url,
                        probe.Spec.Source,
                        false,
                        default,
                        rttMs,
                        false,
                        ex.Message);
                }
                finally
                {
                    if (probe.Request != null)
                    {
                        probe.Request.Dispose();
                        probe.Request = null;
                    }
                }
            }

            if (!anyRemaining)
            {
                _isRunning = false;
                _pending.Clear();
                UnsubscribeUpdate();
                anyChanged = true;
            }

            if (anyChanged)
            {
                _onUpdated?.Invoke();
            }
        }
    }
}
#endif
