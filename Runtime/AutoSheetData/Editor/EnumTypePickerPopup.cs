using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

namespace Ared.Core.AutoSheetData.Editor
{
    internal class EnumTypePickerPopup : PopupWindowContent
    {
        private const int MaxVisibleResults = 200;

        private readonly string _currentFullName;
        private readonly Action<Type> _onSelected;

        private readonly List<Type> _projectEnums = new List<Type>();
        private readonly List<Type> _systemAndUnityEnums = new List<Type>();

        private string _search = string.Empty;
        private bool _includeUnityAndSystem;
        private Vector2 _scroll;
        private bool _focusSearch = true;
        private GUIStyle _itemButtonStyle;
        private GUIStyle _selectedItemButtonStyle;

        public EnumTypePickerPopup(string currentFullName, Action<Type> onSelected)
        {
            _currentFullName = currentFullName ?? string.Empty;
            _onSelected = onSelected;
            LoadEnumTypes();
        }

        public override Vector2 GetWindowSize() => new Vector2(400f, 380f);

        private void EnsureStyles()
        {
            if (_itemButtonStyle == null)
            {
                _itemButtonStyle = new GUIStyle(EditorStyles.miniButton)
                {
                    alignment = TextAnchor.MiddleLeft
                };
            }

            if (_selectedItemButtonStyle == null)
            {
                _selectedItemButtonStyle = new GUIStyle(_itemButtonStyle)
                {
                    fontStyle = FontStyle.Bold
                };
            }
        }

        public override void OnGUI(Rect rect)
        {
            EnsureStyles();
            EditorGUILayout.BeginVertical();
            EditorGUILayout.Space(4);

            // Search bar
            using (new EditorGUILayout.HorizontalScope())
            {
                GUI.SetNextControlName("AutoSheetEnumSearchField");
                _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
                if (!string.IsNullOrEmpty(_search) && GUILayout.Button("X", EditorStyles.toolbarButton, GUILayout.Width(22)))
                {
                    _search = string.Empty;
                    GUI.FocusControl(null);
                }
            }

            if (_focusSearch)
            {
                EditorGUI.FocusTextInControl("AutoSheetEnumSearchField");
                _focusSearch = false;
            }

            // Filter toggle
            using (new EditorGUILayout.HorizontalScope())
            {
                _includeUnityAndSystem = EditorGUILayout.ToggleLeft("Include Unity & System Enums", _includeUnityAndSystem, GUILayout.ExpandWidth(true));
            }

            EditorGUILayout.Space(2);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            if (!string.IsNullOrWhiteSpace(_currentFullName))
            {
                if (GUILayout.Button("(Clear Selection)", EditorStyles.miniButton))
                {
                    _onSelected?.Invoke(null);
                    editorWindow.Close();
                    EditorGUILayout.EndScrollView();
                    EditorGUILayout.EndVertical();
                    return;
                }
                EditorGUILayout.Space(2);
            }

            int shown = 0;
            int totalMatches = 0;

            DrawEnumList("Project & Package Enums", _projectEnums, ref shown, ref totalMatches);

            if (_includeUnityAndSystem)
            {
                EditorGUILayout.Space(6);
                DrawEnumList("Unity & System Enums", _systemAndUnityEnums, ref shown, ref totalMatches);
            }

            if (totalMatches == 0)
            {
                EditorGUILayout.HelpBox("No matching runtime enums found.", MessageType.Info);
            }
            else if (totalMatches > MaxVisibleResults)
            {
                EditorGUILayout.HelpBox($"Showing {MaxVisibleResults} of {totalMatches} matches. Type to narrow results.", MessageType.None);
            }

            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }

        private void DrawEnumList(string sectionTitle, List<Type> enums, ref int shown, ref int totalMatches)
        {
            var query = _search?.Trim() ?? string.Empty;
            bool hasQuery = !string.IsNullOrEmpty(query);
            bool headerDrawn = false;

            for (int i = 0; i < enums.Count; i++)
            {
                var t = enums[i];
                if (hasQuery)
                {
                    bool nameMatch = t.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    bool fullMatch = t.FullName != null && t.FullName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!nameMatch && !fullMatch)
                        continue;
                }

                totalMatches++;
                if (shown >= MaxVisibleResults)
                    continue;

                if (!headerDrawn)
                {
                    EditorGUILayout.LabelField(sectionTitle, EditorStyles.boldLabel);
                    headerDrawn = true;
                }

                shown++;

                bool isCurrent = string.Equals(t.FullName, _currentFullName, StringComparison.Ordinal) ||
                                 (t.FullName != null && string.Equals(t.FullName.Replace('+', '.'), _currentFullName, StringComparison.Ordinal));

                var displayNs = string.IsNullOrEmpty(t.Namespace) ? "global" : t.Namespace;
                var label = new GUIContent(
                    isCurrent ? $"● {t.Name}  ({displayNs})" : $"{t.Name}  ({displayNs})",
                    t.FullName);

                var style = isCurrent ? _selectedItemButtonStyle : _itemButtonStyle;

                if (GUILayout.Button(label, style))
                {
                    _onSelected?.Invoke(t);
                    editorWindow.Close();
                }
            }
        }

        private void LoadEnumTypes()
        {
            var playerAssemblyNames = new HashSet<string>(
                CompilationPipeline.GetAssemblies(AssembliesType.Player).Select(a => a.name),
                StringComparer.OrdinalIgnoreCase);

            var editorOnlyAssemblyNames = new HashSet<string>(
                CompilationPipeline.GetAssemblies(AssembliesType.Editor).Select(a => a.name),
                StringComparer.OrdinalIgnoreCase);
            editorOnlyAssemblyNames.ExceptWith(playerAssemblyNames);

            var allEnums = TypeCache.GetTypesDerivedFrom<Enum>();
            foreach (var t in allEnums)
            {
                if (!IsPubliclyAccessible(t)) continue;
                if (t.IsGenericType || t.ContainsGenericParameters) continue;
                if (t.Name.StartsWith("<", StringComparison.Ordinal)) continue;

                var asmName = t.Assembly.GetName().Name ?? string.Empty;
                if (IsEditorAssembly(asmName, editorOnlyAssemblyNames))
                    continue;

                if (playerAssemblyNames.Contains(asmName))
                {
                    _projectEnums.Add(t);
                }
                else
                {
                    _systemAndUnityEnums.Add(t);
                }
            }

            Comparison<Type> comparer = (a, b) =>
            {
                int cmp = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                return cmp != 0 ? cmp : string.Compare(a.FullName, b.FullName, StringComparison.OrdinalIgnoreCase);
            };

            _projectEnums.Sort(comparer);
            _systemAndUnityEnums.Sort(comparer);
        }

        private static bool IsEditorAssembly(string asmName, HashSet<string> editorOnlyAssemblyNames)
        {
            if (string.IsNullOrEmpty(asmName)) return false;
            if (editorOnlyAssemblyNames.Contains(asmName)) return true;
            if (asmName.StartsWith("UnityEditor", StringComparison.OrdinalIgnoreCase)) return true;
            if (asmName.Equals("Assembly-CSharp-Editor", StringComparison.OrdinalIgnoreCase)) return true;
            if (asmName.Equals("Assembly-CSharp-Editor-firstpass", StringComparison.OrdinalIgnoreCase)) return true;
            if (asmName.EndsWith(".Editor", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static bool IsPubliclyAccessible(Type type)
        {
            if (type == null) return false;
            if (type.IsPublic) return true;
            if (!type.IsNestedPublic) return false;

            var cur = type.DeclaringType;
            while (cur != null)
            {
                if (cur.IsNested)
                {
                    if (!cur.IsNestedPublic) return false;
                }
                else
                {
                    return cur.IsPublic;
                }
                cur = cur.DeclaringType;
            }
            return false;
        }
    }
}
