#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using Ared.Core.Internal;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using Logger = Ared.Core.Internal.Logger;

namespace Ared.Core.Editor
{
    /// <summary>
    /// Synchronizes AredCoreConfig's external module toggles with Unity's Scripting Define Symbols
    /// and registers build inclusion delegates for native plugins inside Runtime/External.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class AredCoreExternalModulesController : IActiveBuildTargetChanged
    {
        private static readonly (string FolderSegment, string DisableDefine)[] ManagedExternalModules =
        {
            ("/Runtime/External/EDM4U/", AredCoreConfig.DisableEDM4UDefine),
            ("/Runtime/External/FacebookSDK/", AredCoreConfig.DisableFacebookSdkDefine),
            ("/Runtime/External/GameAnalytics/", AredCoreConfig.DisableGameAnalyticsDefine),
            ("/Runtime/External/Vibration/", AredCoreConfig.DisableVibrationDefine),
            ("/Runtime/External/DOTween/", AredCoreConfig.DisableDOTweenDefine),
        };

        private static readonly BuildTargetGroup[] StandardTargetGroups =
        {
            BuildTargetGroup.Standalone,
            BuildTargetGroup.Android,
            BuildTargetGroup.iOS,
            BuildTargetGroup.WebGL,
        };

        public int callbackOrder => 0;

        static AredCoreExternalModulesController()
        {
            EditorApplication.delayCall += RegisterNativePluginBuildFilters;
        }

        public void OnActiveBuildTargetChanged(BuildTarget previousTarget, BuildTarget newTarget)
        {
            var config = AredCoreConfigEditor.FindExistingConfigAsset();
            if (config == null)
                return;

            var newGroup = BuildPipeline.GetBuildTargetGroup(newTarget);
            if (newGroup != BuildTargetGroup.Unknown)
            {
                ApplyDefinesToGroup(newGroup, config);
            }
        }

        internal static bool IsModuleCurrentlyCompiled(string disableDefine)
        {
            var activeGroup = GetActiveBuildTargetGroup();
            var defines = ParseDefines(GetDefinesForGroup(activeGroup));
            return !defines.Contains(disableDefine);
        }

        internal static bool HasPendingDefineChanges(AredCoreConfig config)
        {
            if (config == null)
                return false;

            return config.EnableEDM4U != IsModuleCurrentlyCompiled(AredCoreConfig.DisableEDM4UDefine) ||
                   config.EnableFacebookSDK != IsModuleCurrentlyCompiled(AredCoreConfig.DisableFacebookSdkDefine) ||
                   config.EnableGameAnalytics != IsModuleCurrentlyCompiled(AredCoreConfig.DisableGameAnalyticsDefine) ||
                   config.EnableVibration != IsModuleCurrentlyCompiled(AredCoreConfig.DisableVibrationDefine) ||
                   config.EnableDOTween != IsModuleCurrentlyCompiled(AredCoreConfig.DisableDOTweenDefine);
        }

        internal static void SyncConfigFromCurrentDefines(AredCoreConfig config)
        {
            if (config == null)
                return;

            config.EnableEDM4U = IsModuleCurrentlyCompiled(AredCoreConfig.DisableEDM4UDefine);
            config.EnableFacebookSDK = IsModuleCurrentlyCompiled(AredCoreConfig.DisableFacebookSdkDefine);
            config.EnableGameAnalytics = IsModuleCurrentlyCompiled(AredCoreConfig.DisableGameAnalyticsDefine);
            config.EnableVibration = IsModuleCurrentlyCompiled(AredCoreConfig.DisableVibrationDefine);
            config.EnableDOTween = IsModuleCurrentlyCompiled(AredCoreConfig.DisableDOTweenDefine);
            EditorUtility.SetDirty(config);
        }

        internal static void ApplyConfigDefines(AredCoreConfig config)
        {
            if (config == null)
                return;

            var groups = new HashSet<BuildTargetGroup>(StandardTargetGroups);
            var activeGroup = GetActiveBuildTargetGroup();
            if (activeGroup != BuildTargetGroup.Unknown)
                groups.Add(activeGroup);

            bool anyChanged = false;
            foreach (var group in groups)
            {
                if (ApplyDefinesToGroup(group, config))
                    anyChanged = true;
            }

            RegisterNativePluginBuildFilters();
            AredCoreConfig.Reload();

            if (anyChanged)
            {
                Logger.Log("Updated AredCore external module Scripting Define Symbols. Unity is recompiling...", ELogOrigin.System);
            }
        }

        internal static string ComputeUpdatedDefines(
            string existingDefines,
            bool enableEDM4U,
            bool enableFacebookSDK,
            bool enableGameAnalytics,
            bool enableVibration,
            bool enableDOTween = true)
        {
            var list = ParseDefinesOrdered(existingDefines);

            SetDefineState(list, AredCoreConfig.DisableEDM4UDefine, shouldBePresent: !enableEDM4U);
            SetDefineState(list, AredCoreConfig.DisableFacebookSdkDefine, shouldBePresent: !enableFacebookSDK);
            SetDefineState(list, AredCoreConfig.DisableGameAnalyticsDefine, shouldBePresent: !enableGameAnalytics);
            SetDefineState(list, AredCoreConfig.DisableVibrationDefine, shouldBePresent: !enableVibration);
            SetDefineState(list, AredCoreConfig.DisableDOTweenDefine, shouldBePresent: !enableDOTween);

            return string.Join(";", list);
        }

        private static bool ApplyDefinesToGroup(BuildTargetGroup group, AredCoreConfig config)
        {
            if (group == BuildTargetGroup.Unknown)
                return false;

            string current = GetDefinesForGroup(group);
            string updated = ComputeUpdatedDefines(
                current,
                config.EnableEDM4U,
                config.EnableFacebookSDK,
                config.EnableGameAnalytics,
                config.EnableVibration,
                config.EnableDOTween);

            if (string.Equals(current, updated, StringComparison.Ordinal))
                return false;

            SetDefinesForGroup(group, updated);
            return true;
        }

        private static void RegisterNativePluginBuildFilters()
        {
            try
            {
                var allPlugins = PluginImporter.GetAllImporters();
                if (allPlugins == null)
                    return;

                foreach (var importer in allPlugins)
                {
                    if (importer == null)
                        continue;

                    var assetPath = importer.assetPath;
                    if (string.IsNullOrEmpty(assetPath))
                        continue;

                    var normalized = assetPath.Replace('\\', '/');
                    foreach (var (folderSegment, disableDefine) in ManagedExternalModules)
                    {
                        if (normalized.IndexOf(folderSegment, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            string capturedDefine = disableDefine;
                            importer.SetIncludeInBuildDelegate(_ => IsModuleCurrentlyCompiled(capturedDefine));
                            break;
                        }
                    }
                }
            }
            catch
            {
                // Ignore if AssetDatabase / PluginImporters are unavailable during early domain init
            }
        }

        private static BuildTargetGroup GetActiveBuildTargetGroup()
        {
            var group = EditorUserBuildSettings.selectedBuildTargetGroup;
            if (group != BuildTargetGroup.Unknown)
                return group;

            return BuildPipeline.GetBuildTargetGroup(EditorUserBuildSettings.activeBuildTarget);
        }

        private static string GetDefinesForGroup(BuildTargetGroup group)
        {
#if UNITY_2021_2_OR_NEWER
            return PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.FromBuildTargetGroup(group)) ?? string.Empty;
#else
            return PlayerSettings.GetScriptingDefineSymbolsForGroup(group) ?? string.Empty;
#endif
        }

        private static void SetDefinesForGroup(BuildTargetGroup group, string defines)
        {
#if UNITY_2021_2_OR_NEWER
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.FromBuildTargetGroup(group), defines);
#else
            PlayerSettings.SetScriptingDefineSymbolsForGroup(group, defines);
#endif
        }

        private static HashSet<string> ParseDefines(string raw)
        {
            return new HashSet<string>(ParseDefinesOrdered(raw), StringComparer.Ordinal);
        }

        private static List<string> ParseDefinesOrdered(string raw)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(raw))
                return result;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var part in raw.Split(';'))
            {
                var trimmed = part.Trim();
                if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed))
                    result.Add(trimmed);
            }
            return result;
        }

        private static void SetDefineState(List<string> defines, string symbol, bool shouldBePresent)
        {
            bool exists = defines.Any(d => string.Equals(d, symbol, StringComparison.Ordinal));
            if (shouldBePresent && !exists)
            {
                defines.Add(symbol);
            }
            else if (!shouldBePresent && exists)
            {
                defines.RemoveAll(d => string.Equals(d, symbol, StringComparison.Ordinal));
            }
        }
    }
}
#endif
