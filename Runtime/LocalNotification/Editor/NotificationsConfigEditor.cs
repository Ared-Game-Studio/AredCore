using System;
using Ared.Core.LocalNotification.Data;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using BindingExtensions = UnityEditor.UIElements.BindingExtensions;

#if UNITY_2022_2_OR_NEWER
using UIntField = UnityEngine.UIElements.IntegerField;
using UFloatField = UnityEngine.UIElements.FloatField;
using UEnumField = UnityEngine.UIElements.EnumField;
#else
using UIntField = UnityEditor.UIElements.IntegerField;
using UFloatField = UnityEditor.UIElements.FloatField;
using UEnumField = UnityEditor.UIElements.EnumField;
#endif

namespace Ared.Core.LocalNotification.Editor
{
    [CustomEditor(typeof(NotificationsConfig))]
    public class NotificationsConfigEditor : UnityEditor.Editor
    {
        private VisualElement _root;
        private VisualElement _notificationsListContainer;
        private Label _notificationsHeaderLabel;
        private Button _collapseAllBtn;
        private Button _expandAllBtn;

        private bool _hasUnicodeFont;
        private FontDefinition _unicodeFontDef;

        private void OnEnable()
        {
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
        }

        private void OnUndoRedo()
        {
            if (_root == null || target == null) return;
            serializedObject.Update();
            RebuildNotificationsList();
        }

        public override VisualElement CreateInspectorGUI()
        {
            _hasUnicodeFont = NotificationEditorFontUtility.TryGetUnicodeEmojiFontDefinition(out _unicodeFontDef);

            _root = new VisualElement();
            _root.style.paddingTop = 4;
            _root.style.paddingBottom = 8;

            serializedObject.Update();

            // Enable Notifications toggle
            var enableProp = FindBackingProperty(nameof(NotificationsConfig.EnableNotifications));
            if (enableProp != null)
            {
                var enableToggle = new Toggle("Enable Notifications");
                enableToggle.style.marginBottom = 8;
                BindingExtensions.BindProperty(enableToggle, enableProp);
                _root.Add(enableToggle);
            }

            // Notifications Header Row
            var headerRow = new VisualElement();
            headerRow.style.flexDirection = FlexDirection.Row;
            headerRow.style.alignItems = Align.Center;
            headerRow.style.marginTop = 4;
            headerRow.style.marginBottom = 4;

            _notificationsHeaderLabel = new Label("Notifications");
            _notificationsHeaderLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            _notificationsHeaderLabel.style.flexGrow = 1;
            headerRow.Add(_notificationsHeaderLabel);

            var addButton = new Button(AddNotification) { text = "+ Add Notification" };
            addButton.style.height = 22;
            headerRow.Add(addButton);

            _root.Add(headerRow);

            // Collapse / Expand All toolbar
            var toolbarRow = new VisualElement();
            toolbarRow.style.flexDirection = FlexDirection.Row;
            toolbarRow.style.marginBottom = 6;

            _collapseAllBtn = new Button(() => SetAllExpanded(false)) { text = "Collapse All" };
            _collapseAllBtn.style.flexGrow = 1;
            _collapseAllBtn.style.height = 20;
            toolbarRow.Add(_collapseAllBtn);

            _expandAllBtn = new Button(() => SetAllExpanded(true)) { text = "Expand All" };
            _expandAllBtn.style.flexGrow = 1;
            _expandAllBtn.style.height = 20;
            toolbarRow.Add(_expandAllBtn);

            _root.Add(toolbarRow);

            // Dynamic list of notification cards
            _notificationsListContainer = new VisualElement();
            _root.Add(_notificationsListContainer);
            RebuildNotificationsList();

            // Separator
            var separator = new VisualElement();
            separator.style.height = 1;
            separator.style.marginTop = 12;
            separator.style.marginBottom = 10;
            separator.style.backgroundColor = EditorGUIUtility.isProSkin
                ? new Color(0.15f, 0.15f, 0.15f, 1f)
                : new Color(0.65f, 0.65f, 0.65f, 1f);
            _root.Add(separator);

            // Icons & Android Settings section
            DrawSettingsSection(_root);

            return _root;
        }

        private void DrawSettingsSection(VisualElement parent)
        {
            var iconsHeader = new Label("Icons");
            iconsHeader.style.unityFontStyleAndWeight = FontStyle.Bold;
            iconsHeader.style.marginBottom = 4;
            parent.Add(iconsHeader);

            AddBoundTextField(parent, "Small Icon ID", nameof(NotificationsConfig.SmallIconID));
            AddBoundTextField(parent, "Large Icon ID", nameof(NotificationsConfig.LargeIconID));

            var androidHeader = new Label("Android Channel Settings");
            androidHeader.style.unityFontStyleAndWeight = FontStyle.Bold;
            androidHeader.style.marginTop = 10;
            androidHeader.style.marginBottom = 4;
            parent.Add(androidHeader);

            AddBoundTextField(parent, "Channel ID", nameof(NotificationsConfig.AndroidChannelId));
            AddBoundTextField(parent, "Channel Name", nameof(NotificationsConfig.AndroidChannelName));
            AddBoundTextField(parent, "Channel Description", nameof(NotificationsConfig.AndroidChannelDescription));
        }

        private void AddBoundTextField(VisualElement parent, string label, string propertyName)
        {
            var prop = FindBackingProperty(propertyName);
            if (prop == null) return;

            var field = new TextField(label);
            field.style.marginBottom = 2;
            BindingExtensions.BindProperty(field, prop);
            parent.Add(field);
        }

        private void RebuildNotificationsList()
        {
            if (_notificationsListContainer == null) return;

            serializedObject.Update();
            _notificationsListContainer.Clear();

            var listProp = FindBackingProperty(nameof(NotificationsConfig.Notifications));
            int count = listProp != null ? listProp.arraySize : 0;

            if (_notificationsHeaderLabel != null)
                _notificationsHeaderLabel.text = $"Notifications ({count})";

            _collapseAllBtn?.SetEnabled(count > 0);
            _expandAllBtn?.SetEnabled(count > 0);

            if (listProp == null || count == 0)
            {
                var emptyBox = new HelpBox("No notifications defined yet. Click '+ Add Notification' to create one.", HelpBoxMessageType.Info);
                _notificationsListContainer.Add(emptyBox);
                return;
            }

            for (int i = 0; i < count; i++)
            {
                var elemProp = listProp.GetArrayElementAtIndex(i);
                var card = BuildNotificationCard(elemProp, i, count);
                _notificationsListContainer.Add(card);
            }
        }

        private VisualElement BuildNotificationCard(SerializedProperty elemProp, int index, int totalCount)
        {
            var titleProp = elemProp.FindPropertyRelative(nameof(NotificationData.title));
            var textProp = elemProp.FindPropertyRelative(nameof(NotificationData.text));
            var isRtlProp = elemProp.FindPropertyRelative(nameof(NotificationData.isRtl));
            var scheduleTypeProp = elemProp.FindPropertyRelative(nameof(NotificationData.scheduleType));
            var timeProp = elemProp.FindPropertyRelative(nameof(NotificationData.time));
            var measureProp = elemProp.FindPropertyRelative(nameof(NotificationData.timingMeasure));
            var exactHourProp = elemProp.FindPropertyRelative(nameof(NotificationData.exactHour));
            var exactMinuteProp = elemProp.FindPropertyRelative(nameof(NotificationData.exactMinute));
            var exactDayOffsetProp = elemProp.FindPropertyRelative(nameof(NotificationData.exactDayOffset));

            bool isExpanded = GetItemExpanded(index);

            var card = new VisualElement();
            card.style.marginBottom = 6;
            card.style.paddingLeft = 6;
            card.style.paddingRight = 6;
            card.style.paddingTop = 5;
            card.style.paddingBottom = 5;
            card.style.borderTopLeftRadius = 4;
            card.style.borderTopRightRadius = 4;
            card.style.borderBottomLeftRadius = 4;
            card.style.borderBottomRightRadius = 4;
            card.style.borderTopWidth = 1;
            card.style.borderBottomWidth = 1;
            card.style.borderLeftWidth = 1;
            card.style.borderRightWidth = 1;

            var cardBg = EditorGUIUtility.isProSkin
                ? new Color(0.25f, 0.25f, 0.25f, 1f)
                : new Color(0.84f, 0.84f, 0.84f, 1f);
            var cardBorder = EditorGUIUtility.isProSkin
                ? new Color(0.14f, 0.14f, 0.14f, 1f)
                : new Color(0.62f, 0.62f, 0.62f, 1f);

            card.style.backgroundColor = cardBg;
            card.style.borderTopColor = cardBorder;
            card.style.borderBottomColor = cardBorder;
            card.style.borderLeftColor = cardBorder;
            card.style.borderRightColor = cardBorder;

            // --- Card Header Row ---
            var headerRow = new VisualElement();
            headerRow.style.flexDirection = FlexDirection.Row;
            headerRow.style.alignItems = Align.Center;

            var bodyContainer = new VisualElement();
            bodyContainer.style.marginTop = 6;
            bodyContainer.style.display = isExpanded ? DisplayStyle.Flex : DisplayStyle.None;

            var foldBtn = new Button { text = isExpanded ? "▼" : "▶", tooltip = "Minimize / Maximize notification" };
            foldBtn.style.width = 22;
            foldBtn.style.height = 20;
            foldBtn.style.marginRight = 4;
            foldBtn.style.paddingLeft = 0;
            foldBtn.style.paddingRight = 0;

            var summaryBtn = new Button();
            summaryBtn.style.flexGrow = 1;
            summaryBtn.style.flexShrink = 1;
            summaryBtn.style.minWidth = 40;
            summaryBtn.style.height = 20;
            summaryBtn.style.unityTextAlign = TextAnchor.MiddleLeft;
            summaryBtn.style.unityFontStyleAndWeight = FontStyle.Bold;
            summaryBtn.style.backgroundColor = Color.clear;
            summaryBtn.style.borderTopWidth = 0;
            summaryBtn.style.borderBottomWidth = 0;
            summaryBtn.style.borderLeftWidth = 0;
            summaryBtn.style.borderRightWidth = 0;
            summaryBtn.style.overflow = Overflow.Hidden;
            summaryBtn.style.textOverflow = TextOverflow.Ellipsis;
            if (_hasUnicodeFont)
                summaryBtn.style.unityFontDefinition = _unicodeFontDef;

            void ToggleExpand()
            {
                isExpanded = !isExpanded;
                SetItemExpanded(index, isExpanded);
                foldBtn.text = isExpanded ? "▼" : "▶";
                bodyContainer.style.display = isExpanded ? DisplayStyle.Flex : DisplayStyle.None;
            }

            foldBtn.clicked += ToggleExpand;
            summaryBtn.clicked += ToggleExpand;

            headerRow.Add(foldBtn);
            headerRow.Add(summaryBtn);

            // Move Up / Down / Delete controls
            var upBtn = new Button(() => MoveNotification(index, index - 1)) { text = "↑", tooltip = "Move Up" };
            StyleCompactHeaderButton(upBtn, 20);
            upBtn.SetEnabled(index > 0);
            headerRow.Add(upBtn);

            var downBtn = new Button(() => MoveNotification(index, index + 1)) { text = "↓", tooltip = "Move Down" };
            StyleCompactHeaderButton(downBtn, 20);
            downBtn.SetEnabled(index < totalCount - 1);
            headerRow.Add(downBtn);

            var delBtn = new Button(() => RemoveNotification(index)) { text = "✕", tooltip = "Remove Notification" };
            StyleCompactHeaderButton(delBtn, 22);
            headerRow.Add(delBtn);

            card.Add(headerRow);

            // --- Card Body: Content Section ---
            var contentToolbar = new VisualElement();
            contentToolbar.style.flexDirection = FlexDirection.Row;
            contentToolbar.style.alignItems = Align.Center;
            contentToolbar.style.marginBottom = 4;

            var contentLabel = new Label("Content");
            contentLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            contentLabel.style.fontSize = 11;
            contentLabel.style.flexGrow = 1;
            contentToolbar.Add(contentLabel);

            // Track which text field was last active (Title or Text) so Emoji / Paste targets it cleanly
            TextField activeField = null;
            int lastCursorIndex = -1;
            int lastSelectIndex = -1;

            // RTL toggle button
            var rtlToggle = new Toggle("RTL")
            {
                tooltip = "Toggle Right-to-Left layout (e.g. Persian/Arabic) and live shaped RTL preview"
            };
            rtlToggle.style.marginRight = 6;
            rtlToggle.Q<Label>().style.minWidth = 24;
            BindingExtensions.BindProperty(rtlToggle, isRtlProp);
            contentToolbar.Add(rtlToggle);

            // Emoji picker button
            Button emojiBtn = null;
            emojiBtn = new Button(() =>
            {
                var targetField = activeField;
                if (targetField == null) return;
                var screenRect = GetScreenRectForElement(emojiBtn);
                NotificationEmojiPickerWindow.Show(screenRect, emoji =>
                {
                    InsertAtCursor(targetField, emoji, ref lastCursorIndex, ref lastSelectIndex);
                });
            })
            {
                text = "😀 Emoji",
                tooltip = "Open Emoji Picker and insert into the active Title/Text field"
            };
            emojiBtn.style.height = 20;
            emojiBtn.style.marginRight = 3;
            if (_hasUnicodeFont)
                emojiBtn.style.unityFontDefinition = _unicodeFontDef;
            contentToolbar.Add(emojiBtn);

            // Lossless clipboard Paste button
            var pasteBtn = new Button(() =>
            {
                var targetField = activeField;
                if (targetField == null) return;
                var clip = GUIUtility.systemCopyBuffer;
                if (!string.IsNullOrEmpty(clip))
                {
                    InsertAtCursor(targetField, clip, ref lastCursorIndex, ref lastSelectIndex);
                }
            })
            {
                text = "Paste",
                tooltip = "Paste clipboard text/emojis directly into the active field"
            };
            pasteBtn.style.height = 20;
            contentToolbar.Add(pasteBtn);

            bodyContainer.Add(contentToolbar);

            // Title Field
            var titleLabel = new Label("Title");
            titleLabel.style.fontSize = 11;
            titleLabel.style.marginBottom = 2;
            bodyContainer.Add(titleLabel);

            var titleField = new TextField();
            titleField.style.marginBottom = 6;
            ApplyUnicodeFont(titleField);
            BindingExtensions.BindProperty(titleField, titleProp);
            bodyContainer.Add(titleField);

            // Text Field (Multiline, wraps cleanly, supports full UTF-16 emojis & RTL alignment)
            var textLabel = new Label("Text");
            textLabel.style.fontSize = 11;
            textLabel.style.marginBottom = 2;
            bodyContainer.Add(textLabel);

            var textField = new TextField { multiline = true };
            textField.style.minHeight = 58;
            textField.style.marginBottom = 4;
            ApplyUnicodeFont(textField);
            var textInput = textField.Q(TextInputBaseField<string>.textInputUssName);
            if (textInput != null)
            {
                textInput.style.whiteSpace = WhiteSpace.Normal;
                textInput.style.minHeight = 54;
                textInput.style.paddingTop = 4;
                textInput.style.paddingBottom = 4;
            }
            BindingExtensions.BindProperty(textField, textProp);
            bodyContainer.Add(textField);

            // Default active target is the Text field
            activeField = textField;

            void TrackCursor(TextField tf)
            {
                tf.RegisterCallback<FocusInEvent>(_ =>
                {
                    activeField = tf;
                    lastCursorIndex = tf.cursorIndex;
                    lastSelectIndex = tf.selectIndex;
                });
                tf.RegisterCallback<FocusOutEvent>(_ =>
                {
                    activeField = tf;
                    lastCursorIndex = tf.cursorIndex;
                    lastSelectIndex = tf.selectIndex;
                });
                tf.RegisterCallback<KeyUpEvent>(_ =>
                {
                    activeField = tf;
                    lastCursorIndex = tf.cursorIndex;
                    lastSelectIndex = tf.selectIndex;
                });
                tf.RegisterCallback<PointerUpEvent>(_ =>
                {
                    activeField = tf;
                    lastCursorIndex = tf.cursorIndex;
                    lastSelectIndex = tf.selectIndex;
                });
            }

            TrackCursor(titleField);
            TrackCursor(textField);

            // Live RTL Shaped Preview Box (shown whenever RTL is toggled ON)
            var rtlPreviewBox = new VisualElement();
            rtlPreviewBox.style.marginTop = 2;
            rtlPreviewBox.style.marginBottom = 6;
            rtlPreviewBox.style.paddingLeft = 8;
            rtlPreviewBox.style.paddingRight = 8;
            rtlPreviewBox.style.paddingTop = 5;
            rtlPreviewBox.style.paddingBottom = 6;
            rtlPreviewBox.style.borderTopLeftRadius = 4;
            rtlPreviewBox.style.borderTopRightRadius = 4;
            rtlPreviewBox.style.borderBottomLeftRadius = 4;
            rtlPreviewBox.style.borderBottomRightRadius = 4;
            rtlPreviewBox.style.borderTopWidth = 1;
            rtlPreviewBox.style.borderBottomWidth = 1;
            rtlPreviewBox.style.borderLeftWidth = 1;
            rtlPreviewBox.style.borderRightWidth = 1;
            rtlPreviewBox.style.backgroundColor = EditorGUIUtility.isProSkin
                ? new Color(0.18f, 0.18f, 0.18f, 1f)
                : new Color(0.92f, 0.92f, 0.92f, 1f);
            rtlPreviewBox.style.borderTopColor = cardBorder;
            rtlPreviewBox.style.borderBottomColor = cardBorder;
            rtlPreviewBox.style.borderLeftColor = cardBorder;
            rtlPreviewBox.style.borderRightColor = cardBorder;

            var previewTag = new Label("RTL Visual Preview");
            previewTag.style.fontSize = 10;
            previewTag.style.opacity = 0.65f;
            previewTag.style.marginBottom = 3;
            rtlPreviewBox.Add(previewTag);

            var previewTitleLabel = new Label();
            previewTitleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            previewTitleLabel.style.unityTextAlign = TextAnchor.UpperRight;
            previewTitleLabel.style.whiteSpace = WhiteSpace.Normal;
            previewTitleLabel.style.fontSize = 12;
            previewTitleLabel.style.marginBottom = 2;
            if (_hasUnicodeFont)
                previewTitleLabel.style.unityFontDefinition = _unicodeFontDef;
            rtlPreviewBox.Add(previewTitleLabel);

            var previewTextLabel = new Label();
            previewTextLabel.style.unityTextAlign = TextAnchor.UpperRight;
            previewTextLabel.style.whiteSpace = WhiteSpace.Normal;
            previewTextLabel.style.fontSize = 12;
            if (_hasUnicodeFont)
                previewTextLabel.style.unityFontDefinition = _unicodeFontDef;
            rtlPreviewBox.Add(previewTextLabel);

            bodyContainer.Add(rtlPreviewBox);

            // --- Card Body: Timing Section ---
            var timingHeader = new Label("Timing");
            timingHeader.style.unityFontStyleAndWeight = FontStyle.Bold;
            timingHeader.style.fontSize = 11;
            timingHeader.style.marginTop = 4;
            timingHeader.style.marginBottom = 4;
            bodyContainer.Add(timingHeader);

            var scheduleTypeField = new UEnumField("Schedule Mode", ENotificationScheduleType.RelativeDelay);
            scheduleTypeField.style.marginBottom = 4;
            BindingExtensions.BindProperty(scheduleTypeField, scheduleTypeProp);
            bodyContainer.Add(scheduleTypeField);

            // Relative Delay Container
            var relativeContainer = new VisualElement();
            relativeContainer.style.flexDirection = FlexDirection.Row;
            relativeContainer.style.alignItems = Align.Center;
            relativeContainer.style.marginBottom = 2;

            var timeField = new UFloatField("Delay");
            timeField.style.flexGrow = 1;
            timeField.style.minWidth = 80;
            timeField.Q<Label>().style.minWidth = 55;
            BindingExtensions.BindProperty(timeField, timeProp);
            relativeContainer.Add(timeField);

            var measureField = new UEnumField(ENotificationTimingMeasure.Minutes);
            measureField.style.width = 90;
            measureField.style.marginLeft = 4;
            BindingExtensions.BindProperty(measureField, measureProp);
            relativeContainer.Add(measureField);

            bodyContainer.Add(relativeContainer);

            // Exact Time Container
            var exactContainer = new VisualElement();
            exactContainer.style.marginBottom = 2;

            var clockRow = new VisualElement();
            clockRow.style.flexDirection = FlexDirection.Row;
            clockRow.style.alignItems = Align.Center;
            clockRow.style.marginBottom = 4;

            var clockLabel = new Label("Exact Time (24h)");
            clockLabel.style.minWidth = 96;
            clockRow.Add(clockLabel);

            var hourField = new UIntField { tooltip = "Hour (0 - 23)" };
            hourField.style.width = 44;
            BindingExtensions.BindProperty(hourField, exactHourProp);
            clockRow.Add(hourField);

            var colonLabel = new Label(":");
            colonLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            colonLabel.style.marginLeft = 3;
            colonLabel.style.marginRight = 3;
            clockRow.Add(colonLabel);

            var minuteField = new UIntField { tooltip = "Minute (0 - 59)" };
            minuteField.style.width = 44;
            BindingExtensions.BindProperty(minuteField, exactMinuteProp);
            clockRow.Add(minuteField);

            var readableClockLabel = new Label();
            readableClockLabel.style.marginLeft = 8;
            readableClockLabel.style.fontSize = 11;
            readableClockLabel.style.opacity = 0.8f;
            readableClockLabel.style.flexShrink = 1;
            clockRow.Add(readableClockLabel);

            exactContainer.Add(clockRow);

            var dayOffsetField = new UIntField("Day Offset")
            {
                tooltip = "0 = Next occurrence (today if upcoming, otherwise tomorrow). 1 = Tomorrow at this time. N = N days from today."
            };
            dayOffsetField.Q<Label>().style.minWidth = 96;
            dayOffsetField.style.marginBottom = 3;
            BindingExtensions.BindProperty(dayOffsetField, exactDayOffsetProp);
            exactContainer.Add(dayOffsetField);

            var exactSummaryLabel = new Label();
            exactSummaryLabel.style.fontSize = 10;
            exactSummaryLabel.style.opacity = 0.72f;
            exactSummaryLabel.style.whiteSpace = WhiteSpace.Normal;
            exactContainer.Add(exactSummaryLabel);

            bodyContainer.Add(exactContainer);
            card.Add(bodyContainer);

            // Initialize values immediately before binding so frame-0 rendering is accurate
            rtlToggle.SetValueWithoutNotify(isRtlProp.boolValue);
            titleField.SetValueWithoutNotify(titleProp.stringValue ?? string.Empty);
            textField.SetValueWithoutNotify(textProp.stringValue ?? string.Empty);
            scheduleTypeField.SetValueWithoutNotify((ENotificationScheduleType)scheduleTypeProp.enumValueIndex);
            timeField.SetValueWithoutNotify(timeProp.floatValue);
            measureField.SetValueWithoutNotify((ENotificationTimingMeasure)measureProp.enumValueIndex);
            hourField.SetValueWithoutNotify(Mathf.Clamp(exactHourProp.intValue, 0, 23));
            minuteField.SetValueWithoutNotify(Mathf.Clamp(exactMinuteProp.intValue, 0, 59));
            dayOffsetField.SetValueWithoutNotify(Math.Max(0, exactDayOffsetProp.intValue));

            // --- Live UI Sync Callbacks ---
            void RefreshRtlUI(bool rtl, string rawTitle, string rawText)
            {
                SetTextFieldAlignment(titleField, rtl ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
                SetTextFieldAlignment(textField, rtl ? TextAnchor.UpperRight : TextAnchor.UpperLeft);

                rtlPreviewBox.style.display = rtl ? DisplayStyle.Flex : DisplayStyle.None;
                if (rtl)
                {
                    bool hasTitle = !string.IsNullOrEmpty(rawTitle);
                    bool hasText = !string.IsNullOrEmpty(rawText);

                    previewTitleLabel.style.display = hasTitle ? DisplayStyle.Flex : DisplayStyle.None;
                    previewTitleLabel.text = hasTitle ? RtlTextShaper.ShapeForVisualPreview(rawTitle) : string.Empty;

                    if (hasText)
                    {
                        previewTextLabel.style.opacity = 1f;
                        previewTextLabel.text = RtlTextShaper.ShapeForVisualPreview(rawText);
                    }
                    else
                    {
                        previewTextLabel.style.opacity = 0.55f;
                        previewTextLabel.text = "Type or paste RTL text above to preview.";
                    }
                }
            }

            void RefreshTimingAndHeader()
            {
                var mode = scheduleTypeField.value is ENotificationScheduleType m
                    ? m
                    : ENotificationScheduleType.RelativeDelay;
                bool isExact = mode == ENotificationScheduleType.ExactTime;

                relativeContainer.style.display = isExact ? DisplayStyle.None : DisplayStyle.Flex;
                exactContainer.style.display = isExact ? DisplayStyle.Flex : DisplayStyle.None;

                int clampedHour = Mathf.Clamp(hourField.value, 0, 23);
                int clampedMinute = Mathf.Clamp(minuteField.value, 0, 59);
                int clampedDayOffset = Math.Max(0, dayOffsetField.value);

                var formatted12h = Format12HourClock(clampedHour, clampedMinute);
                var formatted24h = $"{clampedHour:00}:{clampedMinute:00}";
                readableClockLabel.text = $"({formatted12h})";

                exactSummaryLabel.text = clampedDayOffset == 0
                    ? $"Fires at next {formatted24h} ({formatted12h}) — today if upcoming, otherwise tomorrow."
                    : clampedDayOffset == 1
                        ? $"Fires tomorrow at {formatted24h} ({formatted12h})."
                        : $"Fires {clampedDayOffset} days from today at {formatted24h} ({formatted12h}).";

                string rawTitle = titleField.value;
                string titleDisplay = string.IsNullOrWhiteSpace(rawTitle)
                    ? "Untitled"
                    : (rtlToggle.value ? RtlTextShaper.ShapeForVisualPreview(rawTitle) : rawTitle);

                string scheduleSummary;
                if (isExact)
                {
                    scheduleSummary = clampedDayOffset == 0
                        ? $"Exact {formatted24h} ({formatted12h})"
                        : $"+{clampedDayOffset}d @ {formatted24h}";
                }
                else
                {
                    var measure = measureField.value is ENotificationTimingMeasure tm
                        ? tm
                        : ENotificationTimingMeasure.Minutes;
                    scheduleSummary = $"After {timeField.value:0.##} {measure}";
                }

                summaryBtn.text = $"#{index + 1}  {titleDisplay} — {scheduleSummary}";
            }

            // Clamp numeric fields cleanly on edit
            hourField.RegisterValueChangedCallback(evt =>
            {
                int clamped = Mathf.Clamp(evt.newValue, 0, 23);
                if (clamped != evt.newValue)
                    hourField.value = clamped;
                RefreshTimingAndHeader();
            });

            minuteField.RegisterValueChangedCallback(evt =>
            {
                int clamped = Mathf.Clamp(evt.newValue, 0, 59);
                if (clamped != evt.newValue)
                    minuteField.value = clamped;
                RefreshTimingAndHeader();
            });

            dayOffsetField.RegisterValueChangedCallback(evt =>
            {
                int clamped = Math.Max(0, evt.newValue);
                if (clamped != evt.newValue)
                    dayOffsetField.value = clamped;
                RefreshTimingAndHeader();
            });

            timeField.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue < 0f)
                    timeField.value = 0f;
                RefreshTimingAndHeader();
            });

            measureField.RegisterValueChangedCallback(_ => RefreshTimingAndHeader());
            scheduleTypeField.RegisterValueChangedCallback(_ => RefreshTimingAndHeader());

            rtlToggle.RegisterValueChangedCallback(evt =>
            {
                RefreshRtlUI(evt.newValue, titleField.value, textField.value);
                RefreshTimingAndHeader();
            });

            titleField.RegisterValueChangedCallback(evt =>
            {
                RefreshRtlUI(rtlToggle.value, evt.newValue, textField.value);
                RefreshTimingAndHeader();
            });

            textField.RegisterValueChangedCallback(evt =>
            {
                RefreshRtlUI(rtlToggle.value, titleField.value, evt.newValue);
            });

            // Initial state sync
            RefreshRtlUI(rtlToggle.value, titleField.value, textField.value);
            RefreshTimingAndHeader();

            return card;
        }

        private void ApplyUnicodeFont(TextField field)
        {
            if (!_hasUnicodeFont || field == null) return;
            field.style.unityFontDefinition = _unicodeFontDef;
            var input = field.Q(TextInputBaseField<string>.textInputUssName);
            if (input != null)
                input.style.unityFontDefinition = _unicodeFontDef;
        }

        private static void SetTextFieldAlignment(TextField field, TextAnchor alignment)
        {
            if (field == null) return;
            var input = field.Q(TextInputBaseField<string>.textInputUssName);
            if (input != null)
                input.style.unityTextAlign = alignment;
        }

        private static void InsertAtCursor(TextField field, string textToInsert, ref int cursorIndex, ref int selectIndex)
        {
            if (field == null || string.IsNullOrEmpty(textToInsert))
                return;

            string current = field.value ?? string.Empty;
            int start;
            int end;

            if (cursorIndex >= 0 && selectIndex >= 0)
            {
                start = Mathf.Clamp(Math.Min(cursorIndex, selectIndex), 0, current.Length);
                end = Mathf.Clamp(Math.Max(cursorIndex, selectIndex), 0, current.Length);
            }
            else
            {
                start = current.Length;
                end = current.Length;
            }

            // Never split a UTF-16 surrogate pair
            if (start > 0 && start < current.Length && char.IsLowSurrogate(current[start]))
                start++;
            if (end > 0 && end < current.Length && char.IsLowSurrogate(current[end]))
                end++;

            string updated = current.Substring(0, start) + textToInsert + current.Substring(end);
            int newCursor = start + textToInsert.Length;

            field.value = updated;
            cursorIndex = newCursor;
            selectIndex = newCursor;

            field.Focus();
            field.SelectRange(newCursor, newCursor);
        }

        private static Rect GetScreenRectForElement(VisualElement element)
        {
            var host = EditorWindow.focusedWindow;
            if (host != null && element != null)
            {
                var worldBound = element.worldBound;
                return new Rect(
                    host.position.x + worldBound.x,
                    host.position.y + worldBound.y + 22f,
                    Mathf.Max(worldBound.width, 60f),
                    Mathf.Max(worldBound.height, 20f));
            }
            return new Rect(200f, 200f, 100f, 20f);
        }

        private static void StyleCompactHeaderButton(Button btn, float width)
        {
            btn.style.width = width;
            btn.style.height = 20;
            btn.style.marginLeft = 2;
            btn.style.paddingLeft = 0;
            btn.style.paddingRight = 0;
        }

        private static string Format12HourClock(int hour24, int minute)
        {
            string period = hour24 >= 12 ? "PM" : "AM";
            int hour12 = hour24 % 12;
            if (hour12 == 0) hour12 = 12;
            return $"{hour12}:{minute:00} {period}";
        }

        private void AddNotification()
        {
            serializedObject.Update();
            var listProp = FindBackingProperty(nameof(NotificationsConfig.Notifications));
            if (listProp == null) return;

            int newIdx = listProp.arraySize;
            listProp.InsertArrayElementAtIndex(newIdx);
            var elem = listProp.GetArrayElementAtIndex(newIdx);

            // Reset to clean defaults instead of duplicating previous element
            elem.FindPropertyRelative(nameof(NotificationData.title)).stringValue = string.Empty;
            elem.FindPropertyRelative(nameof(NotificationData.text)).stringValue = string.Empty;
            elem.FindPropertyRelative(nameof(NotificationData.isRtl)).boolValue = false;
            elem.FindPropertyRelative(nameof(NotificationData.scheduleType)).enumValueIndex = (int)ENotificationScheduleType.RelativeDelay;
            elem.FindPropertyRelative(nameof(NotificationData.time)).floatValue = 1f;
            elem.FindPropertyRelative(nameof(NotificationData.timingMeasure)).enumValueIndex = (int)ENotificationTimingMeasure.Hours;
            elem.FindPropertyRelative(nameof(NotificationData.exactHour)).intValue = 16;
            elem.FindPropertyRelative(nameof(NotificationData.exactMinute)).intValue = 0;
            elem.FindPropertyRelative(nameof(NotificationData.exactDayOffset)).intValue = 0;

            serializedObject.ApplyModifiedProperties();
            SetItemExpanded(newIdx, true);
            RebuildNotificationsList();
        }

        private void RemoveNotification(int index)
        {
            serializedObject.Update();
            var listProp = FindBackingProperty(nameof(NotificationsConfig.Notifications));
            if (listProp == null || index < 0 || index >= listProp.arraySize) return;

            int oldCount = listProp.arraySize;
            listProp.DeleteArrayElementAtIndex(index);
            serializedObject.ApplyModifiedProperties();

            ShiftExpandedStatesOnRemove(index, oldCount);
            RebuildNotificationsList();
        }

        private void MoveNotification(int fromIndex, int toIndex)
        {
            serializedObject.Update();
            var listProp = FindBackingProperty(nameof(NotificationsConfig.Notifications));
            if (listProp == null) return;
            if (fromIndex < 0 || toIndex < 0 || fromIndex >= listProp.arraySize || toIndex >= listProp.arraySize) return;

            bool fromExpanded = GetItemExpanded(fromIndex);
            bool toExpanded = GetItemExpanded(toIndex);

            listProp.MoveArrayElement(fromIndex, toIndex);
            serializedObject.ApplyModifiedProperties();

            SetItemExpanded(fromIndex, toExpanded);
            SetItemExpanded(toIndex, fromExpanded);
            RebuildNotificationsList();
        }

        private SerializedProperty FindBackingProperty(string propertyName)
        {
            return serializedObject.FindProperty($"<{propertyName}>k__BackingField")
                   ?? serializedObject.FindProperty(propertyName);
        }

        private string GetFoldoutKeyPrefix()
        {
            var path = AssetDatabase.GetAssetPath(target);
            var guid = !string.IsNullOrEmpty(path) ? AssetDatabase.AssetPathToGUID(path) : string.Empty;
            var id = !string.IsNullOrEmpty(guid) ? guid : target.GetInstanceID().ToString();
            return $"AredLocalNotif_Expanded_{id}_";
        }

        private bool GetItemExpanded(int index)
        {
            return SessionState.GetBool(GetFoldoutKeyPrefix() + index, true);
        }

        private void SetItemExpanded(int index, bool expanded)
        {
            SessionState.SetBool(GetFoldoutKeyPrefix() + index, expanded);
        }

        private void SetAllExpanded(bool expanded)
        {
            var listProp = FindBackingProperty(nameof(NotificationsConfig.Notifications));
            int count = listProp != null ? listProp.arraySize : 0;
            for (int i = 0; i < count; i++)
                SetItemExpanded(i, expanded);
            RebuildNotificationsList();
        }

        private void ShiftExpandedStatesOnRemove(int removedIndex, int oldCount)
        {
            var prefix = GetFoldoutKeyPrefix();
            for (int i = removedIndex; i < oldCount - 1; i++)
            {
                bool next = SessionState.GetBool(prefix + (i + 1), true);
                SessionState.SetBool(prefix + i, next);
            }
            if (oldCount > 0)
                SessionState.EraseBool(prefix + (oldCount - 1));
        }
    }
}
