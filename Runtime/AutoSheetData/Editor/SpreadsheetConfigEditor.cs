using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Ared.Core.AutoSheetData.Data;
using UnityEditor;
using UnityEngine;
using Ared.Core.Internal;
using Logger = Ared.Core.Internal.Logger;

namespace Ared.Core.AutoSheetData.Editor
{
    [CustomEditor(typeof(SpreadsheetConfig))]
    public class SpreadsheetConfigEditor : UnityEditor.Editor
    {
        private SpreadsheetConfig _config;
        private bool _isBusy;
        private string _status = "";
        private Vector2 _sheetsScroll;
        private string _urlInput = "";

        private readonly Dictionary<string, List<List<string>>> _cachedSheetRows =
            new Dictionary<string, List<List<string>>>(StringComparer.OrdinalIgnoreCase);

        private readonly Dictionary<SpreadsheetConfig.ColumnSetting, bool> _enumValuesExpanded =
            new Dictionary<SpreadsheetConfig.ColumnSetting, bool>();

        private GUIStyle _collapsedHeaderStyle;
        private GUIStyle _mutedMiniLabelStyle;

        public override void OnInspectorGUI()
        {
            _config = (SpreadsheetConfig)target;
            EnsureStyles();

            EditorGUILayout.Space();

            // Data Source Selection
            EditorGUILayout.LabelField("Data Source", EditorStyles.boldLabel);
            _config.source = (ESpreadsheetSourceType)EditorGUILayout.EnumPopup("Source Type", _config.source);

            EditorGUILayout.Space(10);

            if (_config.source == ESpreadsheetSourceType.GoogleSheets)
            {
                DrawGoogleSheetFields();
            }
            else if (_config.source == ESpreadsheetSourceType.Excel)
            {
                DrawLocalExcelFields();
            }

            EditorGUILayout.Space(20);

            DrawConfigFields();

            EditorGUILayout.Space();
            EditorGUI.BeginDisabledGroup(_isBusy);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Generate Data", GUILayout.MinWidth(0))) _ = GenerateTypesAsync();
                if (GUILayout.Button("Create Collections", GUILayout.MinWidth(0))) CreateCollectionsNow();
                if (GUILayout.Button("Sync", GUILayout.MinWidth(0))) _ = SyncNowAsync();
            }
            EditorGUI.EndDisabledGroup();

            if (!string.IsNullOrEmpty(_status))
            {
                EditorGUILayout.Space();
                EditorGUILayout.HelpBox(_status, MessageType.None);
            }

            EditorGUILayout.Space(16);

            // Sheets section header (responsive for narrow Inspectors)
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label($"Sheets ({_config.Sheets.Count})", EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
                GUILayout.FlexibleSpace();

                if (GUILayout.Button("+ Add Sheet", GUILayout.ExpandWidth(false)))
                    AddSheet();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginDisabledGroup(_config.Sheets.Count == 0);
                if (GUILayout.Button("Collapse All", EditorStyles.miniButtonLeft, GUILayout.MinWidth(0)))
                    SetAllSheetsExpanded(false);

                if (GUILayout.Button("Expand All", EditorStyles.miniButtonRight, GUILayout.MinWidth(0)))
                    SetAllSheetsExpanded(true);
                EditorGUI.EndDisabledGroup();

                if (_config.source == ESpreadsheetSourceType.Excel && !string.IsNullOrWhiteSpace(_config.excelFilePath))
                {
                    GUILayout.Space(4);
                    if (GUILayout.Button(new GUIContent("Load Excel Sheets", "Load all sheet tabs from the selected Excel file"),
                        EditorStyles.miniButton, GUILayout.MinWidth(0)))
                        LoadSheetsFromExcel();
                }
            }

            EditorGUILayout.Space(4);

            EditorGUILayout.BeginVertical(GUILayout.ExpandHeight(true));
            _sheetsScroll = EditorGUILayout.BeginScrollView(_sheetsScroll, GUILayout.ExpandHeight(true));
            for (int idx = 0; idx < _config.Sheets.Count; idx++)
            {
                var s = _config.Sheets[idx];
                if (s.columns == null)
                    s.columns = new List<SpreadsheetConfig.ColumnSetting>();
                bool isExpanded = GetSheetExpanded(idx);

                EditorGUILayout.BeginVertical("box");

                // Sheet header row
                using (new EditorGUILayout.HorizontalScope())
                {
                    var foldoutContent = new GUIContent(
                        isExpanded ? "▼" : "▶",
                        isExpanded ? "Minimize sheet" : "Maximize sheet");
                    if (GUILayout.Button(foldoutContent, EditorStyles.miniButton, GUILayout.Width(22)))
                    {
                        isExpanded = !isExpanded;
                        SetSheetExpanded(idx, isExpanded);
                    }

                    s.selected = EditorGUILayout.Toggle(s.selected, GUILayout.Width(16));

                    if (isExpanded)
                    {
                        EditorGUI.BeginChangeCheck();
                        s.sheetName = EditorGUILayout.TextField(s.sheetName, GUILayout.MinWidth(50), GUILayout.ExpandWidth(true));
                        if (EditorGUI.EndChangeCheck())
                        {
                            // Refresh generated names and expected asset path when sheet name changes
                            var (rowName, collName) = CodeGenerator.ComputeTypeNames(s.sheetName);
                            s.rowClassName = rowName;
                            s.collectionClassName = collName;
                            s.expectedAssetPath = BuildCollectionAssetPath(_config, s);
                        }
                    }
                    else
                    {
                        var displayName = string.IsNullOrWhiteSpace(s.sheetName) ? "(Unnamed Sheet)" : s.sheetName;
                        var summary = $"{displayName} ({s.columns.Count})";
                        var tooltip = $"{displayName} — {s.columns.Count} {(s.columns.Count == 1 ? "column" : "columns")} (click to expand)";
                        if (GUILayout.Button(new GUIContent(summary, tooltip), _collapsedHeaderStyle, GUILayout.MinWidth(40), GUILayout.ExpandWidth(true)))
                        {
                            isExpanded = true;
                            SetSheetExpanded(idx, true);
                        }
                    }

                    if (GUILayout.Button("Remove", EditorStyles.miniButton, GUILayout.Width(58)))
                    {
                        int oldCount = _config.Sheets.Count;
                        _config.Sheets.RemoveAt(idx);
                        RemoveSheetExpandedState(idx, oldCount);
                        idx--;
                        EditorUtility.SetDirty(_config);
                        EditorGUILayout.EndVertical();
                        continue;
                    }
                }

                if (isExpanded)
                {
                    DrawExpandedSheetBody(s);
                }

                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();

            // Do NOT call base.OnInspectorGUI() to avoid duplicate fields rendering

            if (GUI.changed)
                EditorUtility.SetDirty(_config);
        }

        private void DrawExpandedSheetBody(SpreadsheetConfig.SheetSelection s)
        {
            // Paths preview (word-wrapped so long paths never force horizontal overflow)
            GUILayout.Label($"Generated: {GetGeneratedDir(_config, s)}", _mutedMiniLabelStyle, GUILayout.MinWidth(0));
            GUILayout.Label($"Collection: {GetCollectionsDir(_config, s)}", _mutedMiniLabelStyle, GUILayout.MinWidth(0));

            bool canLoad = CanLoadSheet(s);

            EditorGUILayout.Space(2);

            // Quick actions row (responsive for narrow Inspectors)
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginDisabledGroup(_isBusy || !canLoad);
                if (GUILayout.Button(new GUIContent("Load/Refresh Columns", "Fetch headers and auto-detect column types"), GUILayout.MinWidth(0)))
                    _ = LoadColumnsAsync(s);
                EditorGUI.EndDisabledGroup();

                if (GUILayout.Button("+ Column", GUILayout.Width(76)))
                    AddColumnManually(s);
            }

            EditorGUILayout.LabelField($"Columns ({s.columns.Count})", EditorStyles.miniBoldLabel);

            // Columns list
            if (s.columns.Count > 0)
            {
                int prevIndent = EditorGUI.indentLevel;
                EditorGUI.indentLevel = 0;

                for (int i = 0; i < s.columns.Count; i++)
                {
                    var col = s.columns[i];
                    if (col.enumValues == null)
                        col.enumValues = new List<string>();

                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(6);
                        EditorGUI.BeginChangeCheck();
                        col.columnName = EditorGUILayout.TextField(col.columnName, GUILayout.MinWidth(50), GUILayout.ExpandWidth(true));
                        if (EditorGUI.EndChangeCheck() && col.type == EColumnType.Enum &&
                            col.enumMode == EEnumSourceMode.GenerateNew &&
                            string.IsNullOrWhiteSpace(col.generatedEnumName))
                        {
                            col.generatedEnumName = SchemaUtils.BuildDefaultEnumName(s.sheetName, col.columnName);
                        }

                        EditorGUI.BeginChangeCheck();
                        col.type = (EColumnType)EditorGUILayout.EnumPopup(col.type, GUILayout.Width(72));
                        if (EditorGUI.EndChangeCheck() && col.type == EColumnType.Enum)
                        {
                            OnColumnSwitchedToEnum(s, col, canLoad);
                        }

                        if (GUILayout.Button("X", EditorStyles.miniButton, GUILayout.Width(22)))
                        {
                            s.columns.RemoveAt(i);
                            EditorUtility.SetDirty(_config);
                            i--;
                            continue;
                        }
                    }

                    if (col.type == EColumnType.Enum)
                    {
                        DrawEnumColumnSettings(s, col, canLoad);
                    }

                    // Draw a horizontal separator between columns
                    if (i < s.columns.Count - 1)
                        DrawSeparator();
                }

                EditorGUI.indentLevel = prevIndent;

                // Convenience "+ Add Column" button at bottom of column list
                EditorGUILayout.Space(4);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(6);
                    if (GUILayout.Button("+ Add Column", EditorStyles.miniButton, GUILayout.Width(100)))
                        AddColumnManually(s);
                    GUILayout.FlexibleSpace();
                }
            }
        }

        private void DrawEnumColumnSettings(
            SpreadsheetConfig.SheetSelection sheet,
            SpreadsheetConfig.ColumnSetting col,
            bool canLoad)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(10);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    int prevIndent = EditorGUI.indentLevel;
                    float prevLabelWidth = EditorGUIUtility.labelWidth;
                    EditorGUI.indentLevel = 0;
                    EditorGUIUtility.labelWidth = Mathf.Min(prevLabelWidth, 92f);

                    try
                    {
                        EditorGUI.BeginChangeCheck();
                        col.enumMode = (EEnumSourceMode)EditorGUILayout.EnumPopup("Enum Mode", col.enumMode, GUILayout.MinWidth(0));
                        if (EditorGUI.EndChangeCheck())
                        {
                            if (col.enumMode == EEnumSourceMode.GenerateNew)
                            {
                                if (string.IsNullOrWhiteSpace(col.generatedEnumName))
                                    col.generatedEnumName = SchemaUtils.BuildDefaultEnumName(sheet.sheetName, col.columnName);

                                if (col.enumValues.Count == 0)
                                    TryPopulateEnumValuesFromCacheOrFetch(sheet, col, canLoad);
                            }
                        }

                        if (col.enumMode == EEnumSourceMode.GenerateNew)
                        {
                            DrawGenerateNewEnumSettings(sheet, col, canLoad);
                        }
                        else
                        {
                            DrawUseExistingEnumSettings(col);
                        }
                    }
                    finally
                    {
                        EditorGUIUtility.labelWidth = prevLabelWidth;
                        EditorGUI.indentLevel = prevIndent;
                    }
                }
            }
        }

        private void DrawGenerateNewEnumSettings(
            SpreadsheetConfig.SheetSelection sheet,
            SpreadsheetConfig.ColumnSetting col,
            bool canLoad)
        {
            if (string.IsNullOrWhiteSpace(col.generatedEnumName))
                col.generatedEnumName = SchemaUtils.BuildDefaultEnumName(sheet.sheetName, col.columnName);

            col.generatedEnumName = EditorGUILayout.TextField("Enum Name", col.generatedEnumName, GUILayout.MinWidth(0));

            var sanitizedEnumName = SchemaUtils.SanitizeEnumTypeName(col.generatedEnumName);
            if (!string.Equals(sanitizedEnumName, col.generatedEnumName, StringComparison.Ordinal))
            {
                GUILayout.Label($"C# Enum Type: {sanitizedEnumName}", _mutedMiniLabelStyle, GUILayout.MinWidth(0));
            }

            _enumValuesExpanded.TryGetValue(col, out bool showValuesEditor);

            showValuesEditor = EditorGUILayout.Foldout(
                showValuesEditor,
                $"Distinct Values ({col.enumValues.Count})",
                true);
            _enumValuesExpanded[col] = showValuesEditor;

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginDisabledGroup(_isBusy || !canLoad);
                if (GUILayout.Button("Detect Values", EditorStyles.miniButton, GUILayout.MinWidth(0)))
                    _ = DetectEnumValuesForColumnAsync(sheet, col);
                EditorGUI.EndDisabledGroup();

                if (GUILayout.Button("+ Value", EditorStyles.miniButton, GUILayout.Width(60)))
                {
                    col.enumValues.Add("NewValue");
                    _enumValuesExpanded[col] = true;
                    showValuesEditor = true;
                    EditorUtility.SetDirty(_config);
                }
            }

            if (col.enumValues.Count == 0)
            {
                GUILayout.Label(
                    "No values detected yet. Click 'Detect Values' or 'Load/Refresh Columns' (also auto-detected on Generate Data).",
                    _mutedMiniLabelStyle, GUILayout.MinWidth(0));
            }
            else if (!showValuesEditor)
            {
                var members = SchemaUtils.BuildUniqueEnumMembers(col.enumValues);
                var preview = members.Count <= 10
                    ? string.Join(", ", members)
                    : $"{string.Join(", ", members.Take(10))}, ... (+{members.Count - 10} more)";
                GUILayout.Label($"Members: {preview}", _mutedMiniLabelStyle, GUILayout.MinWidth(0));
            }
            else
            {
                EditorGUILayout.Space(2);
                for (int v = 0; v < col.enumValues.Count; v++)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        col.enumValues[v] = EditorGUILayout.TextField(col.enumValues[v], GUILayout.MinWidth(40), GUILayout.ExpandWidth(true));

                        var sanitizedMember = SchemaUtils.SanitizeEnumMemberName(col.enumValues[v]);
                        if (!string.Equals(sanitizedMember, col.enumValues[v], StringComparison.Ordinal))
                        {
                            GUILayout.Label($"→ {sanitizedMember}", _mutedMiniLabelStyle, GUILayout.MaxWidth(95));
                        }

                        if (GUILayout.Button("-", EditorStyles.miniButton, GUILayout.Width(22)))
                        {
                            col.enumValues.RemoveAt(v);
                            EditorUtility.SetDirty(_config);
                            v--;
                        }
                    }
                }
            }
        }

        private void DrawUseExistingEnumSettings(SpreadsheetConfig.ColumnSetting col)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                col.existingEnumTypeName = EditorGUILayout.TextField("Existing Enum", col.existingEnumTypeName, GUILayout.MinWidth(40), GUILayout.ExpandWidth(true));

                var selectContent = new GUIContent("Select...", "Pick an existing runtime C# enum");
                var btnRect = GUILayoutUtility.GetRect(selectContent, EditorStyles.miniButton, GUILayout.Width(60));
                if (GUI.Button(btnRect, selectContent, EditorStyles.miniButton))
                {
                    var capturedCol = col;
                    PopupWindow.Show(btnRect, new EnumTypePickerPopup(capturedCol.existingEnumTypeName, selectedType =>
                    {
                        capturedCol.existingEnumTypeName = selectedType != null ? selectedType.FullName : string.Empty;
                        EditorUtility.SetDirty(_config);
                        Repaint();
                    }));
                }
            }

            if (string.IsNullOrWhiteSpace(col.existingEnumTypeName))
            {
                EditorGUILayout.HelpBox("Select or enter an existing C# enum type to map this column to.", MessageType.Warning);
            }
            else
            {
                var resolved = SchemaUtils.ResolveEnumType(col.existingEnumTypeName);
                if (resolved == null)
                {
                    EditorGUILayout.HelpBox(
                        $"Enum type '{col.existingEnumTypeName}' was not found in loaded assemblies.",
                        MessageType.Error);
                }
                else
                {
                    var names = Enum.GetNames(resolved);
                    var preview = names.Length <= 10
                        ? string.Join(", ", names)
                        : $"{string.Join(", ", names.Take(10))}, ... (+{names.Length - 10} more)";
                    GUILayout.Label($"Members ({names.Length}): {preview}", _mutedMiniLabelStyle, GUILayout.MinWidth(0));
                }
            }
        }

        private void OnColumnSwitchedToEnum(
            SpreadsheetConfig.SheetSelection sheet,
            SpreadsheetConfig.ColumnSetting col,
            bool canLoad)
        {
            if (col.enumValues == null)
                col.enumValues = new List<string>();

            if (string.IsNullOrWhiteSpace(col.generatedEnumName))
                col.generatedEnumName = SchemaUtils.BuildDefaultEnumName(sheet.sheetName, col.columnName);

            if (col.enumMode == EEnumSourceMode.GenerateNew && col.enumValues.Count == 0)
            {
                TryPopulateEnumValuesFromCacheOrFetch(sheet, col, canLoad);
            }

            EditorUtility.SetDirty(_config);
        }

        private void TryPopulateEnumValuesFromCacheOrFetch(
            SpreadsheetConfig.SheetSelection sheet,
            SpreadsheetConfig.ColumnSetting col,
            bool canLoad)
        {
            if (!string.IsNullOrWhiteSpace(sheet.sheetName) &&
                _cachedSheetRows.TryGetValue(sheet.sheetName, out var cachedRows) &&
                TryExtractDistinctColumnValues(cachedRows, col.columnName, out var distinctValues))
            {
                col.enumValues = distinctValues;
                EditorUtility.SetDirty(_config);
                return;
            }

            if (!_isBusy && canLoad)
            {
                _ = DetectEnumValuesForColumnAsync(sheet, col);
            }
        }

        private void AddColumnManually(SpreadsheetConfig.SheetSelection sheet)
        {
            const string baseName = "NewColumn";
            var candidate = baseName;
            int suffix = 2;
            while (sheet.columns.Any(c => string.Equals(c.columnName, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                candidate = $"{baseName}{suffix++}";
            }

            sheet.columns.Add(new SpreadsheetConfig.ColumnSetting
            {
                columnName = candidate,
                type = EColumnType.String
            });

            EditorUtility.SetDirty(_config);
        }

        private bool CanLoadSheet(SpreadsheetConfig.SheetSelection s)
        {
            return !string.IsNullOrWhiteSpace(s.sheetName) &&
                   ((_config.source == ESpreadsheetSourceType.GoogleSheets && !string.IsNullOrWhiteSpace(_config.spreadsheetId)) ||
                    (_config.source == ESpreadsheetSourceType.Excel && !string.IsNullOrWhiteSpace(_config.excelFilePath)));
        }

        private void EnsureStyles()
        {
            if (_collapsedHeaderStyle == null)
            {
                _collapsedHeaderStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(4, 4, 2, 2)
                };
            }

            if (_mutedMiniLabelStyle == null)
            {
                _mutedMiniLabelStyle = new GUIStyle(EditorStyles.wordWrappedMiniLabel)
                {
                    normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.7f, 0.7f, 0.7f) : new Color(0.35f, 0.35f, 0.35f) }
                };
            }
        }

        private string GetConfigFoldoutPrefix()
        {
            var path = AssetDatabase.GetAssetPath(_config);
            var guid = !string.IsNullOrEmpty(path) ? AssetDatabase.AssetPathToGUID(path) : string.Empty;
            var id = !string.IsNullOrEmpty(guid) ? guid : _config.GetInstanceID().ToString();
            return $"AutoSheetData_SheetExpanded_{id}_";
        }

        private bool GetSheetExpanded(int index)
        {
            return SessionState.GetBool(GetConfigFoldoutPrefix() + index, true);
        }

        private void SetSheetExpanded(int index, bool expanded)
        {
            SessionState.SetBool(GetConfigFoldoutPrefix() + index, expanded);
        }

        private void SetAllSheetsExpanded(bool expanded)
        {
            for (int i = 0; i < _config.Sheets.Count; i++)
            {
                SetSheetExpanded(i, expanded);
            }
            Repaint();
        }

        private void RemoveSheetExpandedState(int removedIndex, int oldCount)
        {
            var prefix = GetConfigFoldoutPrefix();
            for (int i = removedIndex; i < oldCount - 1; i++)
            {
                bool nextState = SessionState.GetBool(prefix + (i + 1), true);
                SessionState.SetBool(prefix + i, nextState);
            }
            if (oldCount > 0)
            {
                SessionState.EraseBool(prefix + (oldCount - 1));
            }
        }

        private void DrawGoogleSheetFields()
        {
            EditorGUILayout.LabelField("Google Sheet Config", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                _urlInput = EditorGUILayout.TextField("Public URL", _urlInput, GUILayout.MinWidth(40), GUILayout.ExpandWidth(true));
                if (GUILayout.Button("Parse", GUILayout.Width(58)))
                {
                    if (TryExtractSpreadsheetIdFromUrl(_urlInput, out var id))
                    {
                        _config.spreadsheetId = id;
                        EditorUtility.SetDirty(_config);
                        _status = "Parsed Spreadsheet ID.";
                    }
                    else
                    {
                        _status = "Failed to parse Spreadsheet ID from URL.";
                        LogWarning("[AutoSheetData] Could not parse Spreadsheet ID from provided URL.");
                    }
                }
            }
            _config.spreadsheetId = EditorGUILayout.TextField("Spreadsheet ID", _config.spreadsheetId, GUILayout.MinWidth(40));
        }

        private void DrawLocalExcelFields()
        {
            EditorGUILayout.LabelField("Excel Config", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("Excel File");
                if (GUILayout.Button(
                    string.IsNullOrEmpty(_config.excelFilePath) ? "Select File..." : _config.excelFilePath,
                    EditorStyles.objectField,
                    GUILayout.MinWidth(0),
                    GUILayout.ExpandWidth(true)))
                {
                    string path = EditorUtility.OpenFilePanel("Select Excel File", Application.dataPath, "xlsx,xls");
                    if (!string.IsNullOrEmpty(path))
                    {
                        // Convert to relative path if possible
                        string projectRoot = Path.GetFullPath(Application.dataPath).Replace("\\", "/").Replace("/Assets", "");
                        if (path.StartsWith(projectRoot))
                        {
                            path = path.Substring(projectRoot.Length + 1);
                        }
                        _config.excelFilePath = path;
                        EditorUtility.SetDirty(_config);
                    }
                }
            }
        }

        private void LoadSheetsFromExcel()
        {
            if (string.IsNullOrEmpty(_config.excelFilePath))
            {
                ShowError("No Excel file selected.");
                return;
            }

            try
            {
                string assetPath = _config.excelFilePath;
                var fullPath = Path.GetFullPath(assetPath);
                var sheetNames = LocalExcelReader.GetSheetNames(fullPath);

                foreach (var sheetName in sheetNames)
                {
                    // Check if sheet already exists
                    if (_config.Sheets.Any(s => s.sheetName.Equals(sheetName, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    var newSheet = new SpreadsheetConfig.SheetSelection
                    {
                        sheetName = sheetName,
                        selected = true
                    };
                    var (rowName, collName) = CodeGenerator.ComputeTypeNames(newSheet.sheetName);
                    newSheet.rowClassName = rowName;
                    newSheet.collectionClassName = collName;
                    newSheet.expectedAssetPath = BuildCollectionAssetPath(_config, newSheet);
                    _config.Sheets.Add(newSheet);
                    SetSheetExpanded(_config.Sheets.Count - 1, true);
                }

                EditorUtility.SetDirty(_config);
                _status = $"Loaded {sheetNames.Count} sheet(s) from Excel file.";
                Log($"[AutoSheetData] Loaded sheets from Excel: {string.Join(", ", sheetNames)}");
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load sheets from Excel: {ex.Message}");
            }
        }

        private void DrawConfigFields()
        {
            _config.generatedNamespace = EditorGUILayout.TextField("Namespace", _config.generatedNamespace);
            _config.autoCreateCollections = EditorGUILayout.Toggle("Auto Create Collections", _config.autoCreateCollections);
        }

        private void AddSheet()
        {
            int sheetNumber = 1;
            string defaultName = $"Sheet{sheetNumber}";
            while (_config.Sheets.Any(existing =>
                       string.Equals(existing.sheetName, defaultName, StringComparison.OrdinalIgnoreCase)))
            {
                sheetNumber++;
                defaultName = $"Sheet{sheetNumber}";
            }

            var s = new SpreadsheetConfig.SheetSelection
            {
                sheetName = defaultName,
                selected = true
            };
            var (rowName, collName) = CodeGenerator.ComputeTypeNames(s.sheetName);
            s.rowClassName = rowName;
            s.collectionClassName = collName;
            s.expectedAssetPath = BuildCollectionAssetPath(_config, s);
            _config.Sheets.Add(s);
            SetSheetExpanded(_config.Sheets.Count - 1, true);
            EditorUtility.SetDirty(_config);
        }

        private async Task<List<List<string>>> FetchSheetRowsAsync(SpreadsheetConfig.SheetSelection sheet)
        {
            List<List<string>> rows;
            if (_config.source == ESpreadsheetSourceType.GoogleSheets)
            {
                rows = await PublicSheetsClient.FetchValuesCsvByNameAsync(_config.spreadsheetId, sheet.sheetName);
            }
            else
            {
                var excelPath = _config.excelFilePath;
                var sheetName = sheet.sheetName;
                rows = await Task.Run(() =>
                {
                    var fullPath = Path.GetFullPath(excelPath);
                    return LocalExcelReader.ReadSheet(fullPath, sheetName);
                });
            }

            if (!string.IsNullOrWhiteSpace(sheet.sheetName))
                _cachedSheetRows[sheet.sheetName] = rows;

            return rows;
        }

        private static bool TryExtractDistinctColumnValues(
            List<List<string>> rows,
            string columnName,
            out List<string> distinctValues)
        {
            distinctValues = new List<string>();
            if (rows == null || rows.Count == 0 || string.IsNullOrWhiteSpace(columnName))
                return false;

            var headers = rows[0];
            var headerToIndex = BuildHeaderIndexMap(headers);
            if (!TryResolveHeaderIndex(headerToIndex, columnName, out int colIdx))
                return false;

            var dataRows = rows.Skip(1);
            var cells = dataRows.Select(r => colIdx < r.Count ? r[colIdx] : null);
            distinctValues = SchemaUtils.ExtractDistinctValues(cells);
            return true;
        }

        private async Task DetectEnumValuesForColumnAsync(
            SpreadsheetConfig.SheetSelection sheet,
            SpreadsheetConfig.ColumnSetting col)
        {
            try
            {
                _isBusy = true;
                _status = $"Detecting distinct enum values for '{sheet.sheetName}.{col.columnName}'...";
                Repaint();

                var rows = await FetchSheetRowsAsync(sheet);
                if (!TryExtractDistinctColumnValues(rows, col.columnName, out var distinctValues))
                {
                    _status = $"Column '{col.columnName}' was not found in sheet '{sheet.sheetName}'.";
                    LogWarning($"[AutoSheetData] Column '{col.columnName}' not found in sheet '{sheet.sheetName}' while detecting enum values.");
                    return;
                }

                col.enumValues = distinctValues;
                EditorUtility.SetDirty(_config);
                AssetDatabase.SaveAssets();

                _status = $"Detected {distinctValues.Count} distinct value(s) for '{col.columnName}'.";
                Log($"[AutoSheetData] Detected {distinctValues.Count} distinct enum value(s) for '{sheet.sheetName}.{col.columnName}'.");
            }
            catch (Exception ex)
            {
                ShowError($"Failed to detect enum values for '{col.columnName}': {ex.Message}");
            }
            finally
            {
                _isBusy = false;
                Repaint();
            }
        }

        private async Task LoadColumnsAsync(SpreadsheetConfig.SheetSelection sheet)
        {
            try
            {
                _isBusy = true;
                _status = $"Loading columns for '{sheet.sheetName}'...";
                Repaint();

                await LoadColumnsInternalAsync(sheet);

                _status = $"Columns loaded for '{sheet.sheetName}' (types auto-detected across all rows).";
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load columns for '{sheet.sheetName}': " + ex.Message);
            }
            finally
            {
                _isBusy = false;
                Repaint();
            }
        }

        private async Task LoadColumnsInternalAsync(SpreadsheetConfig.SheetSelection sheet)
        {
            var rows = await FetchSheetRowsAsync(sheet);
            var headers = rows.Count > 0 ? rows[0] : new List<string>();
            var dataRows = rows.Count > 1 ? rows.Skip(1).ToList() : new List<List<string>>();

            if (sheet.columns == null)
                sheet.columns = new List<SpreadsheetConfig.ColumnSetting>();

            // Safely map existing column settings by name (preserving enum configuration)
            var existing = new Dictionary<string, SpreadsheetConfig.ColumnSetting>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in sheet.columns)
            {
                if (!string.IsNullOrEmpty(c.columnName) && !existing.ContainsKey(c.columnName))
                    existing[c.columnName] = c;
            }

            var newList = new List<SpreadsheetConfig.ColumnSetting>();
            for (int h = 0; h < headers.Count; h++)
            {
                var header = headers[h];
                if (string.IsNullOrEmpty(header)) continue;

                // Inspect ALL non-empty cells in this column so float values in later rows aren't misdetected as int
                var columnCells = dataRows.Select(row => h < row.Count ? row[h] : null).ToList();
                var detectedType = SchemaUtils.DetectColumnType(columnCells);

                if (existing.TryGetValue(header, out var col))
                {
                    if (col.type == EColumnType.Enum)
                    {
                        // Preserve user's Enum configuration and refresh detected values when in GenerateNew mode
                        if (col.enumMode == EEnumSourceMode.GenerateNew)
                        {
                            col.enumValues = SchemaUtils.ExtractDistinctValues(columnCells);
                            if (string.IsNullOrWhiteSpace(col.generatedEnumName))
                                col.generatedEnumName = SchemaUtils.BuildDefaultEnumName(sheet.sheetName, header);
                        }
                    }
                    else
                    {
                        col.type = detectedType;
                    }
                    newList.Add(col);
                }
                else
                {
                    newList.Add(new SpreadsheetConfig.ColumnSetting
                    {
                        columnName = header,
                        type = detectedType
                    });
                }
            }
            sheet.columns = newList;

            EditorUtility.SetDirty(_config);
            AssetDatabase.SaveAssets();
            Log($"[AutoSheetData] Loaded {sheet.columns.Count} columns for '{sheet.sheetName}'. Types auto-detected across all non-empty rows per column.");
        }

        private async Task GenerateTypesAsync()
        {
            var selected = _config.Sheets.Where(s => s.selected).ToList();
            if (!selected.Any())
                selected = _config.Sheets.ToList();

            if (!selected.Any())
            {
                ShowError("No sheets defined. Add a sheet first.");
                return;
            }

            try
            {
                _isBusy = true;
                _status = "Generating code from sheets...";
                Repaint();

                int generatedSheetCount = 0;
                var generatedEnumsAcrossSheets = new Dictionary<string, string>(StringComparer.Ordinal);

                foreach (var s in selected)
                {
                    // Ensure names are computed
                    if (string.IsNullOrWhiteSpace(s.rowClassName) || string.IsNullOrWhiteSpace(s.collectionClassName))
                    {
                        var (rowName, collName) = CodeGenerator.ComputeTypeNames(s.sheetName);
                        s.rowClassName = rowName;
                        s.collectionClassName = collName;
                    }

                    // If no columns configured, try to load headers and auto-detect types
                    if (s.columns == null || s.columns.Count == 0)
                        await LoadColumnsInternalAsync(s);

                    if (s.columns == null || s.columns.Count == 0)
                    {
                        LogWarning($"[AutoSheetData] No columns found for sheet {s.sheetName}. Skipping generation.");
                        continue;
                    }

                    // Validate UseExisting enum columns before emitting code
                    bool hasInvalidExistingEnum = false;
                    foreach (var col in s.columns)
                    {
                        if (col.type == EColumnType.Enum && col.enumMode == EEnumSourceMode.UseExisting)
                        {
                            var resolved = SchemaUtils.ResolveEnumType(col.existingEnumTypeName);
                            if (resolved == null)
                            {
                                ShowError($"Sheet '{s.sheetName}', column '{col.columnName}': Existing enum '{col.existingEnumTypeName}' could not be resolved. Please select a valid C# enum.");
                                hasInvalidExistingEnum = true;
                            }
                        }
                    }

                    if (hasInvalidExistingEnum)
                        continue;

                    // Auto-detect values for any GenerateNew enum columns that don't have values yet
                    List<List<string>> fetchedRows = null;
                    foreach (var col in s.columns)
                    {
                        if (col.type != EColumnType.Enum || col.enumMode != EEnumSourceMode.GenerateNew)
                            continue;

                        if (string.IsNullOrWhiteSpace(col.generatedEnumName))
                            col.generatedEnumName = SchemaUtils.BuildDefaultEnumName(s.sheetName, col.columnName);

                        if (col.enumValues == null)
                            col.enumValues = new List<string>();

                        if (col.enumValues.Count == 0 && CanLoadSheet(s))
                        {
                            fetchedRows ??= await FetchSheetRowsAsync(s);
                            if (TryExtractDistinctColumnValues(fetchedRows, col.columnName, out var distinctValues))
                            {
                                col.enumValues = distinctValues;
                            }
                        }
                    }

                    var generatedDir = GetGeneratedDir(_config, s);
                    CodeGenerator.EnsureFolder(generatedDir);

                    // Collect & write generated enums (merging values if two columns in the same sheet share an enum name)
                    var enumsToGenerate = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                    foreach (var col in s.columns)
                    {
                        if (col.type != EColumnType.Enum || col.enumMode != EEnumSourceMode.GenerateNew)
                            continue;

                        var enumTypeName = SchemaUtils.SanitizeEnumTypeName(col.generatedEnumName);
                        if (!enumsToGenerate.TryGetValue(enumTypeName, out var mergedValues))
                        {
                            mergedValues = new List<string>();
                            enumsToGenerate[enumTypeName] = mergedValues;
                        }

                        if (col.enumValues != null)
                            mergedValues.AddRange(col.enumValues);
                    }

                    foreach (var kvp in enumsToGenerate)
                    {
                        if (generatedEnumsAcrossSheets.TryGetValue(kvp.Key, out var existingSheet))
                        {
                            LogWarning($"[AutoSheetData] Enum '{kvp.Key}' was already generated by sheet '{existingSheet}'. Skipping duplicate file in '{s.sheetName}' — use a unique enum name or switch to 'Use Existing' mode.");
                            continue;
                        }

                        generatedEnumsAcrossSheets[kvp.Key] = s.sheetName;
                        var enumCode = CodeGenerator.BuildEnumCode(_config.generatedNamespace, kvp.Key, kvp.Value);
                        CodeGenerator.WriteCodeFile(generatedDir, $"{kvp.Key}.cs", enumCode);
                        Log($"[AutoSheetData] Generated enum: {generatedDir}/{kvp.Key}.cs");
                    }

                    var cols = CodeGenerator.BuildColumnsFromConfig(s.sheetName, _config.generatedNamespace, s.columns);
                    var schemaHash = SchemaUtils.ComputeSchemaHash(s.columns);

                    var rowCode = CodeGenerator.BuildRowClassCode(_config.generatedNamespace, s.rowClassName, cols);
                    CodeGenerator.WriteCodeFile(generatedDir, $"{s.rowClassName}.cs", rowCode);

                    var collCode = CodeGenerator.BuildCollectionClassCode(_config.generatedNamespace, s.collectionClassName, s.rowClassName);
                    CodeGenerator.WriteCodeFile(generatedDir, $"{s.collectionClassName}.cs", collCode);

                    s.lastSchemaHash = schemaHash;
                    s.expectedAssetPath = BuildCollectionAssetPath(_config, s);
                    generatedSheetCount++;

                    Log($"[AutoSheetData] Generated: {generatedDir}/{s.rowClassName}.cs, {generatedDir}/{s.collectionClassName}.cs");
                }

                EditorUtility.SetDirty(_config);
                AssetDatabase.SaveAssets();
                if (generatedSheetCount > 0)
                {
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                    _status = "Code generated. Unity is compiling scripts. Use 'Create Collections' then 'Sync'.";
                    Log("[AutoSheetData] Code generation complete.");
                }
            }
            catch (Exception ex)
            {
                ShowError("Code generation failed: " + ex.Message);
            }
            finally
            {
                _isBusy = false;
                Repaint();
            }
        }

        private void CreateCollectionsNow()
        {
            try
            {
                var selected = _config.Sheets.Where(s => s.selected).ToList();
                if (!selected.Any()) selected = _config.Sheets.ToList();

                if (!selected.Any())
                {
                    ShowError("No sheets defined. Add a sheet first.");
                    return;
                }

                foreach (var s in selected)
                {
                    var collType = ResolveType($"{_config.generatedNamespace}.{s.collectionClassName}");
                    if (collType == null)
                    {
                        LogWarning($"[AutoSheetData] Collection type not compiled yet: {s.collectionClassName}");
                        continue;
                    }

                    var collectionsDir = GetCollectionsDir(_config, s);
                    CodeGenerator.EnsureFolder(collectionsDir);

                    if (string.IsNullOrEmpty(s.expectedAssetPath))
                        s.expectedAssetPath = $"{collectionsDir}/{s.collectionClassName}.asset";

                    var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(s.expectedAssetPath);
                    if (asset == null)
                    {
                        var instance = ScriptableObject.CreateInstance(collType);
                        AssetDatabase.CreateAsset(instance, s.expectedAssetPath);
                        Log($"[AutoSheetData] Created collection asset: {s.expectedAssetPath}");
                    }
                }

                AssetDatabase.SaveAssets();
                _status = "Collections created (if missing).";
                EditorUtility.SetDirty(_config);
            }
            catch (Exception ex)
            {
                ShowError("Failed to create collections: " + ex.Message);
            }
        }

        private async Task SyncNowAsync()
        {
            try
            {
                _isBusy = true;
                _status = "Syncing data...";
                Repaint();

                var selected = _config.Sheets.Where(s => s.selected).ToList();
                if (!selected.Any()) selected = _config.Sheets.ToList();

                if (!selected.Any())
                {
                    ShowError("No sheets defined. Add a sheet first.");
                    return;
                }

                foreach (var s in selected)
                {
                    var rowType = ResolveType($"{_config.generatedNamespace}.{s.rowClassName}");
                    var collType = ResolveType($"{_config.generatedNamespace}.{s.collectionClassName}");
                    if (rowType == null || collType == null)
                    {
                        LogWarning($"[AutoSheetData] Types not compiled for sheet {s.sheetName}. Generate Data first.");
                        continue;
                    }

                    var collectionsDir = GetCollectionsDir(_config, s);
                    CodeGenerator.EnsureFolder(collectionsDir);

                    if (string.IsNullOrEmpty(s.expectedAssetPath))
                        s.expectedAssetPath = $"{collectionsDir}/{s.collectionClassName}.asset";

                    var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(s.expectedAssetPath);
                    if (asset == null)
                    {
                        var instance = ScriptableObject.CreateInstance(collType);
                        AssetDatabase.CreateAsset(instance, s.expectedAssetPath);
                        asset = instance;
                    }

                    // Fetch rows and headers based on data source
                    var rows = await FetchSheetRowsAsync(s);
                    if (rows.Count == 0)
                    {
                        LogWarning($"[AutoSheetData] No data in sheet '{s.sheetName}'.");
                        continue;
                    }
                    var headers = rows[0];
                    var dataRows = rows.Skip(1).ToList();

                    var headerToIndex = BuildHeaderIndexMap(headers);

                    // Ensure configured columns exist
                    if (s.columns == null || s.columns.Count == 0)
                        await LoadColumnsInternalAsync(s);
                    if (s.columns == null || s.columns.Count == 0)
                    {
                        LogWarning($"[AutoSheetData] No configured columns for {s.sheetName}. Skipping.");
                        continue;
                    }

                    // Fill collection.Items
                    var itemsField = collType.GetProperty("Items", BindingFlags.Public | BindingFlags.Instance);
                    var listInstance = itemsField.GetValue(asset) as System.Collections.IList;
                    listInstance.Clear();

                    // Prepare mapping from configured columns to row fields (matching CodeGenerator's unique field names)
                    var rawColNames = s.columns.Select((c, idx) => string.IsNullOrWhiteSpace(c.columnName) ? $"Col{idx + 1}" : c.columnName).ToList();
                    var uniqueFieldNames = SchemaUtils.MakeUnique(rawColNames.Select(SchemaUtils.SanitizeFieldName));

                    var fieldMap = new List<(FieldInfo field, int csvIndex, SpreadsheetConfig.ColumnSetting colSetting)>();
                    for (int i = 0; i < s.columns.Count; i++)
                    {
                        var c = s.columns[i];
                        var fieldName = uniqueFieldNames[i];
                        var fi = rowType.GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
                        if (fi == null)
                        {
                            LogWarning($"[AutoSheetData] Field '{fieldName}' not found in {rowType.Name} (from column '{c.columnName}'). Click 'Generate Data' if you recently added this column.");
                            continue;
                        }
                        if (!TryResolveHeaderIndex(headerToIndex, c.columnName, out var colIdx))
                        {
                            LogWarning($"[AutoSheetData] Column '{c.columnName}' not found in sheet '{s.sheetName}'.");
                            continue;
                        }

                        if (!IsFieldCompatibleWithColumn(fi.FieldType, c.type))
                        {
                            LogWarning($"[AutoSheetData] Field '{fieldName}' in {rowType.Name} has compiled type '{fi.FieldType.Name}', which does not match configured type '{c.type}'. Click 'Generate Data' first.");
                            continue;
                        }

                        fieldMap.Add((fi, colIdx, c));
                    }

                    foreach (var rowVals in dataRows)
                    {
                        var rowObj = Activator.CreateInstance(rowType);
                        foreach (var map in fieldMap)
                        {
                            var raw = map.csvIndex < rowVals.Count ? rowVals[map.csvIndex] : "";
                            object val;
                            if (map.colSetting.type == EColumnType.Enum)
                            {
                                if (!SchemaUtils.TryConvertEnumValue(raw, map.field.FieldType, out val) &&
                                    !string.IsNullOrWhiteSpace(raw))
                                {
                                    LogWarning($"[AutoSheetData] Could not map value '{raw}' to enum '{map.field.FieldType.Name}' for column '{map.colSetting.columnName}' in sheet '{s.sheetName}'. Using default value '{val}'.");
                                }
                            }
                            else
                            {
                                val = SchemaUtils.ConvertValue(raw, map.colSetting.type);
                            }
                            map.field.SetValue(rowObj, val);
                        }
                        listInstance.Add(rowObj);
                    }

                    EditorUtility.SetDirty(asset);
                    Log($"[AutoSheetData] Synced {listInstance.Count} rows for '{s.sheetName}'.");
                }

                AssetDatabase.SaveAssets();
                _status = "Sync complete.";
            }
            catch (Exception ex)
            {
                ShowError("Sync failed: " + ex.Message);
            }
            finally
            {
                _isBusy = false;
                Repaint();
            }
        }

        private static bool IsFieldCompatibleWithColumn(Type fieldType, EColumnType columnType)
        {
            return columnType switch
            {
                EColumnType.Int => fieldType == typeof(int),
                EColumnType.Float => fieldType == typeof(float),
                EColumnType.String => fieldType == typeof(string),
                EColumnType.Enum => fieldType.IsEnum,
                _ => false
            };
        }

        private static Dictionary<string, int> BuildHeaderIndexMap(List<string> headers)
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (headers == null) return map;

            for (int i = 0; i < headers.Count; i++)
            {
                if (!string.IsNullOrEmpty(headers[i]) && !map.ContainsKey(headers[i]))
                    map[headers[i]] = i;
            }
            return map;
        }

        private static bool TryResolveHeaderIndex(Dictionary<string, int> headerToIndex, string columnName, out int index)
        {
            index = -1;
            if (headerToIndex == null || string.IsNullOrEmpty(columnName))
                return false;

            if (headerToIndex.TryGetValue(columnName, out index))
                return true;

            var trimmed = columnName.Trim();
            if (headerToIndex.TryGetValue(trimmed, out index))
                return true;

            foreach (var kvp in headerToIndex)
            {
                if (string.Equals(kvp.Key.Trim(), trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    index = kvp.Value;
                    return true;
                }
            }

            return false;
        }

        // Path helpers (per-sheet under config directory)
        private static string GetConfigDir(SpreadsheetConfig cfg)
        {
            var assetPath = AssetDatabase.GetAssetPath(cfg);
            var dir = Path.GetDirectoryName(assetPath).Replace("\\", "/");
            return dir.StartsWith("Assets/") || dir == "Assets" ? dir : "Assets";
        }

        private static string SanitizeFolder(string name)
        {
            // Reuse class-name sanitizer as a safe folder name
            return SchemaUtils.SanitizeClassName(name);
        }

        private static string GetSheetBaseDir(SpreadsheetConfig cfg, SpreadsheetConfig.SheetSelection s)
        {
            var baseDir = GetConfigDir(cfg);
            var sheetFolder = SanitizeFolder(s.sheetName);
            return $"{baseDir}/{sheetFolder}";
        }

        private static string GetGeneratedDir(SpreadsheetConfig cfg, SpreadsheetConfig.SheetSelection s)
            => $"{GetSheetBaseDir(cfg, s)}/Generated";

        private static string GetCollectionsDir(SpreadsheetConfig cfg, SpreadsheetConfig.SheetSelection s)
            => $"{GetSheetBaseDir(cfg, s)}";

        private static string BuildCollectionAssetPath(SpreadsheetConfig cfg, SpreadsheetConfig.SheetSelection s)
            => $"{GetCollectionsDir(cfg, s)}/{s.collectionClassName}.asset";

        private static Type ResolveType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullName);
                if (t != null) return t;
            }
            return null;
        }

        private bool TryExtractSpreadsheetIdFromUrl(string url, out string id)
        {
            id = null;
            if (string.IsNullOrWhiteSpace(url)) return false;

            // Extract ID from .../spreadsheets/d/{ID}/...
            var m = Regex.Match(url, @"docs\.google\.com\/spreadsheets\/d\/([a-zA-Z0-9-_]+)", RegexOptions.IgnoreCase);
            if (m.Success && m.Groups.Count > 1)
            {
                id = m.Groups[1].Value;
            }

            return !string.IsNullOrEmpty(id);
        }

        private static void DrawSeparator(float thickness = 1f, float padding = 6f)
        {
            var rect = EditorGUILayout.GetControlRect(GUILayout.Height(thickness + padding));
            rect.height = thickness;
            rect.y += padding * 0.5f;
            rect.xMin += 12f; // slight indent inside the box
            rect.xMax -= 6f;

            var color = EditorGUIUtility.isProSkin
                ? new Color(0.22f, 0.22f, 0.22f, 1f)
                : new Color(0.65f, 0.65f, 0.65f, 1f);

            EditorGUI.DrawRect(rect, color);
        }

        // Logging wrappers:

        private void ShowError(string msg)
        {
            _status = msg;
            Logger.LogError(msg, ELogOrigin.AutoSheetData);
        }

        private static void Log(string message) => Logger.Log(message, ELogOrigin.AutoSheetData);
        private static void LogWarning(string message) => Logger.LogWarning(message, ELogOrigin.AutoSheetData);
        private static void LogError(string message) => Logger.LogError(message, ELogOrigin.AutoSheetData);
    }
}