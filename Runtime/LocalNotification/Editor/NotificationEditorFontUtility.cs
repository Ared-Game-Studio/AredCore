using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;

namespace Ared.Core.LocalNotification.Editor
{
    /// <summary>
    /// Builds a runtime-cached TextCore SDF FontAsset from OS system fonts with Persian/Arabic
    /// and Emoji fallback fonts so UI Toolkit fields in Unity Editor can display both RTL text and emojis.
    /// </summary>
    internal static class NotificationEditorFontUtility
    {
        private static bool _initialized;
        private static FontAsset _primaryFontAsset;
        private static FontDefinition _cachedFontDefinition;

        private static readonly string[] PrimaryFontFileCandidates =
        {
            "tahoma.ttf",
            "segoeui.ttf",
            "arial.ttf",
            "GeezaPro.ttc",
            "SFArabic.ttf",
            "NotoSansArabic-Regular.ttf",
            "DejaVuSans.ttf"
        };

        private static readonly string[] EmojiFallbackFileCandidates =
        {
            "seguiemj.ttf",
            "seguisym.ttf",
            "NotoEmoji-Regular.ttf",
            "Symbola.ttf",
            "Apple Symbols.ttf"
        };

        internal static bool TryGetUnicodeEmojiFontDefinition(out FontDefinition fontDefinition)
        {
            if (!_initialized)
            {
                _initialized = true;
                BuildFontAssets();
            }

            if (_primaryFontAsset != null)
            {
                fontDefinition = _cachedFontDefinition;
                return true;
            }

            fontDefinition = default;
            return false;
        }

        private static void BuildFontAssets()
        {
            try
            {
                string[] osFontPaths = Font.GetPathsToOSFonts();
                if (osFontPaths == null || osFontPaths.Length == 0)
                    return;

                var pathByFileName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var path in osFontPaths)
                {
                    if (string.IsNullOrEmpty(path)) continue;
                    var fileName = Path.GetFileName(path);
                    if (!string.IsNullOrEmpty(fileName) && !pathByFileName.ContainsKey(fileName))
                        pathByFileName[fileName] = path;
                }

                // 1. Primary font with full Latin + Persian/Arabic Presentation Forms
                string primaryPath = FindFirstMatchingPath(pathByFileName, PrimaryFontFileCandidates);
                if (!string.IsNullOrEmpty(primaryPath))
                {
                    _primaryFontAsset = CreateDynamicSdfFontAsset(primaryPath, "NotificationPrimaryOSFont");
                }

                // Fallback to Unity OS font name lookup if direct path didn't match
                if (_primaryFontAsset == null)
                {
                    var osFont = Font.CreateDynamicFontFromOSFont(new[] { "Tahoma", "Segoe UI", "Arial", "Geeza Pro", "DejaVu Sans" }, 16);
                    if (osFont != null)
                    {
                        osFont.hideFlags = HideFlags.HideAndDontSave;
                        _primaryFontAsset = FontAsset.CreateFontAsset(osFont, 48, 5, GlyphRenderMode.SDFAA, 1024, 1024);
                        if (_primaryFontAsset != null)
                            _primaryFontAsset.hideFlags = HideFlags.HideAndDontSave;
                    }
                }

                if (_primaryFontAsset == null)
                    return;

                if (_primaryFontAsset.fallbackFontAssetTable == null)
                    _primaryFontAsset.fallbackFontAssetTable = new List<FontAsset>();

                // 2. Attach OS Emoji / Symbol fallback FontAssets (e.g. Segoe UI Emoji & Segoe UI Symbol on Windows)
                foreach (var candidate in EmojiFallbackFileCandidates)
                {
                    if (!pathByFileName.TryGetValue(candidate, out var fallbackPath))
                        continue;

                    var fallbackAsset = CreateDynamicSdfFontAsset(fallbackPath, $"NotificationFallback_{Path.GetFileNameWithoutExtension(candidate)}");
                    if (fallbackAsset != null)
                        _primaryFontAsset.fallbackFontAssetTable.Add(fallbackAsset);
                }

                _cachedFontDefinition = FontDefinition.FromSDFFont(_primaryFontAsset);
            }
            catch
            {
                _primaryFontAsset = null;
            }
        }

        private static string FindFirstMatchingPath(Dictionary<string, string> pathByFileName, string[] candidates)
        {
            foreach (var candidate in candidates)
            {
                if (pathByFileName.TryGetValue(candidate, out var path) && File.Exists(path))
                    return path;
            }
            return null;
        }

        private static FontAsset CreateDynamicSdfFontAsset(string fontPath, string assetName)
        {
            try
            {
                var font = new Font(fontPath);
                font.hideFlags = HideFlags.HideAndDontSave;

                var asset = FontAsset.CreateFontAsset(font, 48, 5, GlyphRenderMode.SDFAA, 1024, 1024);
                if (asset != null)
                {
                    asset.name = assetName;
                    asset.hideFlags = HideFlags.HideAndDontSave;
                }
                return asset;
            }
            catch
            {
                return null;
            }
        }
    }
}
