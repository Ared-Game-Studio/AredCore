using System;
using System.Collections.Generic;
using UnityEngine;
#if !ARED_DISABLE_GAME_ANALYTICS
using GameAnalyticsSDK;
#endif
using Logger = Ared.Core.Internal.Logger;

namespace Ared.Core.Internal
{
#if !ARED_DISABLE_GAME_ANALYTICS
    public class GameAnalyticHandler : IGameAnalyticsATTListener
#else
    public class GameAnalyticHandler
#endif
    {
#if !ARED_DISABLE_GAME_ANALYTICS
        private static bool _isInitialized = false;
#if UNITY_EDITOR
        private static bool _isSdkInitialized = false;
#endif
#endif

        /// <summary>
        /// Indicates whether GameAnalytics events should be dispatched to the GameAnalytics SDK
        /// while running in the Unity Editor (defaults to false if no AredCoreConfig asset exists).
        /// </summary>
        public static bool SendEventsInEditor => AredCoreConfig.Instance.SendAnalyticsEventsInEditor;

#if !ARED_DISABLE_GAME_ANALYTICS
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            _isInitialized = false;
#if UNITY_EDITOR
            _isSdkInitialized = false;
#endif
        }
#endif

        public GameAnalyticHandler()
        {
#if ARED_DISABLE_GAME_ANALYTICS
            Logger.LogWarning("Embedded GameAnalytics SDK is disabled in AredCoreConfig. Skipping GameAnalytics initialization.", ELogOrigin.Analytics);
#elif UNITY_EDITOR
            if (SendEventsInEditor)
            {
                InitializeSdk();
                if (AredCoreConfig.Instance.LogAnalyticsEventsInEditor)
                {
                    LogAnalyticsEvent("System", "Initialize", "Editor mode - sending events to GameAnalytics SDK", sentToSdk: true);
                }
            }
            else
            {
                LogAnalyticsEvent("System", "Initialize", "Editor mode - events will be logged to console", sentToSdk: false);
                _isInitialized = true;
            }
#else
            InitializeSdk();
#endif
        }

#if !ARED_DISABLE_GAME_ANALYTICS
        private void InitializeSdk()
        {
            if (Application.platform == RuntimePlatform.IPhonePlayer)
            {
                GameAnalytics.RequestTrackingAuthorization(this);
            }
            else
            {
                GameAnalytics.Initialize();
            }

#if UNITY_EDITOR
            _isSdkInitialized = true;
#endif
            _isInitialized = true;
        }
#endif
        
        // Event Wrappers --------------------------------------------------------------------------------------
        
        public static void CustomEvent(string eventName)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            if (!PrepareEditorDispatch("Custom", eventName)) return;
#endif
            GameAnalytics.NewDesignEvent(eventName);
#endif
        }

        public static void CustomEvent(string eventName, float value)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            if (!PrepareEditorDispatch("Custom", eventName, $"Value: {value}")) return;
#endif
            GameAnalytics.NewDesignEvent(eventName, value);
#endif
        }

        public static void CustomEvent(string eventName, params (string paramName, IConvertible param)[] items)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            string parameters = string.Join(", ", Array.ConvertAll(items, item => $"{item.paramName}: {item.param}"));
            if (!PrepareEditorDispatch("Custom", eventName, $"Parameters: {parameters}")) return;
#endif
            Dictionary<string, object> eventParams = new Dictionary<string, object>();
            foreach ((string paramName, IConvertible param) item in items)
            {
                eventParams.Add(item.paramName, item.param);
            }
            GameAnalytics.NewDesignEvent(eventName, eventParams);
#endif
        }

        public static void StartTutorial(string tutorialKey, string step1 = null, string step2 = null)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            if (!PrepareEditorDispatch("Tutorial", $"Start: {tutorialKey}", $"{(step1 != null ? $", {step1}_" : "")} {(step2 != null ? $", {step2}" : "")}")) return;
#endif
            SendProgressionEvent(GAProgressionStatus.Start, tutorialKey, step1, step2, null);
#endif
        }

        public static void CompleteTutorial(string tutorialKey, string step1 = null, string step2 = null)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            if (!PrepareEditorDispatch("Tutorial", $"Complete: {tutorialKey}", $"{(step1 != null ? $", {step1}_" : "")} {(step2 != null ? $", {step2}" : "")}")) return;
#endif
            SendProgressionEvent(GAProgressionStatus.Complete, tutorialKey, step1, step2, null);
#endif
        }

        public static void StartLevel(string levelId, string step1 = null, string step2 = null, int? score = null)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            if (!PrepareEditorDispatch("Level", $"Start: {levelId}", $"{(step1 != null ? $", {step1}_" : "")} {(step2 != null ? $", {step2}" : "")} | Score: {score}")) return;
#endif
            SendProgressionEvent(GAProgressionStatus.Start, levelId, step1, step2, score);
#endif
        }

        public static void LevelCompleted(string levelId, string step1 = null, string step2 = null, int? score = null)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            if (!PrepareEditorDispatch("Level", $"Complete: {levelId}", $"{(step1 != null ? $", {step1}_" : "")} {(step2 != null ? $", {step2}" : "")} | Score: {score}")) return;
#endif
            SendProgressionEvent(GAProgressionStatus.Complete, levelId, step1, step2, score);
#endif
        }

        public static void LevelFailed(string levelId, string step1 = null, string step2 = null, int? score = null)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            if (!PrepareEditorDispatch("Level", $"Failed: {levelId}", $"{(step1 != null ? $", {step1}_" : "")} {(step2 != null ? $", {step2}" : "")} | Score: {score}")) return;
#endif
            SendProgressionEvent(GAProgressionStatus.Fail, levelId, step1, step2, score);
#endif
        }

        public static void EarnCurrency(string currencyType, int count, string earnType, string itemId)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            if (!PrepareEditorDispatch("Resource", $"Earn: {currencyType}", $"Count: {count}, EarnType: {earnType}, ItemId: {itemId}")) return;
#endif
            GameAnalytics.NewResourceEvent(GAResourceFlowType.Source, currencyType, count, earnType, itemId);
#endif
        }

        public static void SpendCurrency(string currencyType, int count, string spendType, string itemId)
        {
#if !ARED_DISABLE_GAME_ANALYTICS
            if (!_isInitialized) return;
#if UNITY_EDITOR
            if (!PrepareEditorDispatch("Resource", $"Spend: {currencyType}", $"Count: {count}, SpendType: {spendType}, ItemId: {itemId}")) return;
#endif
            GameAnalytics.NewResourceEvent(GAResourceFlowType.Sink, currencyType, count, spendType, itemId);
#endif
        }

#if !ARED_DISABLE_GAME_ANALYTICS
        private static void SendProgressionEvent(GAProgressionStatus status, string key, string step1, string step2, int? score)
        {
            if (step1 != null && step2 != null)
            {
                if (score.HasValue)
                    GameAnalytics.NewProgressionEvent(status, key, step1, step2, score.Value);
                else
                    GameAnalytics.NewProgressionEvent(status, key, step1, step2);
            }
            else if (step1 != null)
            {
                if (score.HasValue)
                    GameAnalytics.NewProgressionEvent(status, key, step1, score.Value);
                else
                    GameAnalytics.NewProgressionEvent(status, key, step1);
            }
            else
            {
                if (score.HasValue)
                    GameAnalytics.NewProgressionEvent(status, key, score.Value);
                else
                    GameAnalytics.NewProgressionEvent(status, key);
            }
        }
        
        // Callbacks --------------------------------------------------------------------------------------------
        
        public void GameAnalyticsATTListenerNotDetermined()
        {
            GameAnalytics.Initialize();
#if UNITY_EDITOR
            _isSdkInitialized = true;
#endif
        }

        public void GameAnalyticsATTListenerRestricted()
        {
            GameAnalytics.Initialize();
#if UNITY_EDITOR
            _isSdkInitialized = true;
#endif
        }

        public void GameAnalyticsATTListenerDenied()
        {
            GameAnalytics.Initialize();
#if UNITY_EDITOR
            _isSdkInitialized = true;
#endif
        }

        public void GameAnalyticsATTListenerAuthorized()
        {
            GameAnalytics.Initialize();
#if UNITY_EDITOR
            _isSdkInitialized = true;
#endif
        }
        
        // Editor Dispatch & Log Wrappers -----------------------------------------------------------------------
#if UNITY_EDITOR
        private static bool PrepareEditorDispatch(string eventType, string eventName, string details = null)
        {
            if (SendEventsInEditor)
            {
                if (!_isSdkInitialized)
                {
                    GameAnalytics.Initialize();
                    _isSdkInitialized = true;
                }

                if (AredCoreConfig.Instance.LogAnalyticsEventsInEditor)
                {
                    LogAnalyticsEvent(eventType, eventName, details, sentToSdk: true);
                }

                return true;
            }

            LogAnalyticsEvent(eventType, eventName, details, sentToSdk: false);
            return false;
        }

        // ReSharper disable Unity.PerformanceAnalysis
        private static void LogAnalyticsEvent(string eventType, string eventName, string details = null, bool sentToSdk = false)
        {
            string colorHex = "#9b59b6"; // Purple
            string modeTag = sentToSdk ? " (Sent to SDK)" : "";

            string message = $"<color={colorHex}>[GameAnalytics]{modeTag}</color> <b>{eventType}</b>: {eventName}";
            if (!string.IsNullOrEmpty(details))
            {
                message += $" | {details}";
            }

            Logger.Log(message, ELogOrigin.Analytics);
        }
#endif
#endif
    }
}