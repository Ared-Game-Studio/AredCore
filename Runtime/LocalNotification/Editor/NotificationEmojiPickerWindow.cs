using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Ared.Core.LocalNotification.Editor
{
    /// <summary>
    /// Searchable UI Toolkit dropdown window for inserting Unicode emojis into notification fields.
    /// Uses the OS Emoji fallback FontAsset so emojis render directly in the picker.
    /// </summary>
    internal class NotificationEmojiPickerWindow : EditorWindow
    {
        private readonly struct EmojiEntry
        {
            public readonly string Emoji;
            public readonly string Keywords;

            public EmojiEntry(string emoji, string keywords)
            {
                Emoji = emoji;
                Keywords = keywords;
            }
        }

        private static readonly (string Category, EmojiEntry[] Items)[] Categories =
        {
            ("Rewards & Gifts", new[]
            {
                new EmojiEntry("🎁", "gift present reward box"),
                new EmojiEntry("💎", "gem diamond jewel crystal"),
                new EmojiEntry("🪙", "coin gold money currency"),
                new EmojiEntry("💰", "money bag gold treasure"),
                new EmojiEntry("🏆", "trophy cup winner prize"),
                new EmojiEntry("👑", "crown king queen vip"),
                new EmojiEntry("⭐", "star rating favorite"),
                new EmojiEntry("🌟", "glowing star sparkle"),
                new EmojiEntry("✨", "sparkles magic shine"),
                new EmojiEntry("🎉", "party popper celebrate"),
                new EmojiEntry("🎊", "confetti ball celebrate"),
                new EmojiEntry("🎀", "ribbon bow gift"),
                new EmojiEntry("🔑", "key unlock chest"),
                new EmojiEntry("🍀", "clover luck lucky"),
            }),
            ("Gaming & Action", new[]
            {
                new EmojiEntry("🎮", "game controller play"),
                new EmojiEntry("🔥", "fire hot streak flame"),
                new EmojiEntry("⚡", "lightning energy bolt power"),
                new EmojiEntry("💥", "boom explosion collision"),
                new EmojiEntry("🚀", "rocket launch boost"),
                new EmojiEntry("🎯", "target bullseye mission goal"),
                new EmojiEntry("⚔️", "swords battle fight pvp"),
                new EmojiEntry("🛡️", "shield defense armor"),
                new EmojiEntry("🎲", "dice luck board game"),
                new EmojiEntry("🧩", "puzzle piece level"),
                new EmojiEntry("🏅", "medal rank achievement"),
                new EmojiEntry("🥇", "first place gold medal"),
                new EmojiEntry("🎪", "event circus festival"),
                new EmojiEntry("🗺️", "map quest adventure"),
            }),
            ("Time & Alerts", new[]
            {
                new EmojiEntry("⏰", "alarm clock time reminder"),
                new EmojiEntry("⏳", "hourglass timer waiting"),
                new EmojiEntry("🔔", "bell notification alert"),
                new EmojiEntry("📣", "megaphone announcement news"),
                new EmojiEntry("📅", "calendar daily day"),
                new EmojiEntry("☀️", "sun morning day"),
                new EmojiEntry("🌙", "moon night evening"),
                new EmojiEntry("❗", "exclamation alert important"),
                new EmojiEntry("🆕", "new badge update"),
                new EmojiEntry("🆓", "free bonus"),
                new EmojiEntry("⚡", "energy full refilled"),
                new EmojiEntry("🔋", "battery energy charged"),
            }),
            ("Faces & Social", new[]
            {
                new EmojiEntry("😊", "smile happy friendly"),
                new EmojiEntry("😎", "cool sunglasses awesome"),
                new EmojiEntry("🤩", "star struck excited"),
                new EmojiEntry("🥳", "party face celebrate"),
                new EmojiEntry("😍", "heart eyes love"),
                new EmojiEntry("😉", "wink playful"),
                new EmojiEntry("🤗", "hug welcome miss you"),
                new EmojiEntry("😢", "cry sad miss you"),
                new EmojiEntry("😱", "shocked urgent surprise"),
                new EmojiEntry("🙌", "hands celebrate hooray"),
                new EmojiEntry("👏", "clap congrats well done"),
                new EmojiEntry("💪", "muscle strong power"),
                new EmojiEntry("👋", "wave hello hi"),
                new EmojiEntry("❤️", "heart love life"),
            }),
        };

        private Action<string> _onSelected;
        private TextField _searchField;
        private ScrollView _scrollView;
        private bool _hasFontDef;
        private FontDefinition _fontDef;

        public static void Show(Rect buttonScreenRect, Action<string> onSelected)
        {
            var window = CreateInstance<NotificationEmojiPickerWindow>();
            window._onSelected = onSelected;
            window._hasFontDef = NotificationEditorFontUtility.TryGetUnicodeEmojiFontDefinition(out window._fontDef);
            window.BuildUI();
            window.ShowAsDropDown(buttonScreenRect, new Vector2(300f, 320f));
        }

        private void BuildUI()
        {
            var root = rootVisualElement;
            root.Clear();
            root.style.paddingLeft = 8;
            root.style.paddingRight = 8;
            root.style.paddingTop = 8;
            root.style.paddingBottom = 8;
            root.style.backgroundColor = EditorGUIUtility.isProSkin
                ? new Color(0.22f, 0.22f, 0.22f, 1f)
                : new Color(0.86f, 0.86f, 0.86f, 1f);

            var borderColor = EditorGUIUtility.isProSkin
                ? new Color(0.12f, 0.12f, 0.12f, 1f)
                : new Color(0.55f, 0.55f, 0.55f, 1f);
            root.style.borderTopWidth = 1;
            root.style.borderBottomWidth = 1;
            root.style.borderLeftWidth = 1;
            root.style.borderRightWidth = 1;
            root.style.borderTopColor = borderColor;
            root.style.borderBottomColor = borderColor;
            root.style.borderLeftColor = borderColor;
            root.style.borderRightColor = borderColor;

            // Search bar
            var searchRow = new VisualElement();
            searchRow.style.flexDirection = FlexDirection.Row;
            searchRow.style.marginBottom = 6;

            _searchField = new TextField();
            _searchField.style.flexGrow = 1;
            _searchField.tooltip = "Filter emojis by keyword (e.g. gift, fire, clock, star)";
            _searchField.RegisterValueChangedCallback(evt => RebuildGrid(evt.newValue));
            searchRow.Add(_searchField);

            var pasteBtn = new Button(() =>
            {
                var clip = GUIUtility.systemCopyBuffer;
                if (!string.IsNullOrEmpty(clip))
                {
                    _onSelected?.Invoke(clip);
                    Close();
                }
            })
            {
                text = "Paste",
                tooltip = "Insert emoji or text directly from your clipboard"
            };
            pasteBtn.style.width = 50;
            pasteBtn.style.marginLeft = 4;
            searchRow.Add(pasteBtn);

            root.Add(searchRow);

            var hint = new Label("Click an emoji to insert (or press Win+. / Cmd+Ctrl+Space):");
            hint.style.fontSize = 10;
            hint.style.opacity = 0.75f;
            hint.style.marginBottom = 6;
            hint.style.whiteSpace = WhiteSpace.Normal;
            root.Add(hint);

            _scrollView = new ScrollView(ScrollViewMode.Vertical);
            _scrollView.style.flexGrow = 1;
            root.Add(_scrollView);

            RebuildGrid(string.Empty);

            root.schedule.Execute(() => _searchField?.Focus());
        }

        private void RebuildGrid(string query)
        {
            _scrollView.Clear();
            string trimmed = query?.Trim() ?? string.Empty;
            bool hasQuery = !string.IsNullOrEmpty(trimmed);
            int totalMatches = 0;

            foreach (var (category, items) in Categories)
            {
                var matching = new List<EmojiEntry>();
                foreach (var entry in items)
                {
                    if (!hasQuery ||
                        entry.Keywords.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        entry.Emoji.IndexOf(trimmed, StringComparison.Ordinal) >= 0 ||
                        category.IndexOf(trimmed, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        matching.Add(entry);
                    }
                }

                if (matching.Count == 0)
                    continue;

                totalMatches += matching.Count;

                var catLabel = new Label(category);
                catLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
                catLabel.style.fontSize = 11;
                catLabel.style.marginTop = 4;
                catLabel.style.marginBottom = 3;
                _scrollView.Add(catLabel);

                var grid = new VisualElement();
                grid.style.flexDirection = FlexDirection.Row;
                grid.style.flexWrap = Wrap.Wrap;
                grid.style.marginBottom = 4;

                foreach (var entry in matching)
                {
                    var captured = entry.Emoji;
                    var btn = new Button(() =>
                    {
                        _onSelected?.Invoke(captured);
                        Close();
                    })
                    {
                        text = entry.Emoji,
                        tooltip = $"{entry.Emoji} ({entry.Keywords})"
                    };
                    btn.style.width = 34;
                    btn.style.height = 30;
                    btn.style.fontSize = 16;
                    btn.style.marginRight = 2;
                    btn.style.marginBottom = 2;
                    btn.style.paddingLeft = 0;
                    btn.style.paddingRight = 0;
                    btn.style.paddingTop = 0;
                    btn.style.paddingBottom = 0;
                    btn.style.unityTextAlign = TextAnchor.MiddleCenter;

                    if (_hasFontDef)
                        btn.style.unityFontDefinition = _fontDef;

                    grid.Add(btn);
                }

                _scrollView.Add(grid);
            }

            if (totalMatches == 0)
            {
                var empty = new Label("No matching emojis. You can also paste any emoji from clipboard.");
                empty.style.whiteSpace = WhiteSpace.Normal;
                empty.style.opacity = 0.7f;
                empty.style.marginTop = 8;
                _scrollView.Add(empty);
            }
        }
    }
}
