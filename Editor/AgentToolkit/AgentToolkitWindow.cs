using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;
using PackageInfo = UnityEditor.PackageManager.PackageInfo;

namespace Ared.Core.Editor.AgentToolkit
{
    public sealed class AgentToolkitWindow : EditorWindow
    {
        private const string MENU = "Ared/Agent Toolkit/";
        private const string REPO = "Ared-Game-Studio/AgentToolkit";
        private const int DOWNLOAD_TIMEOUT_MS = 90000;
        private ToolkitSync _plan;
        private ToolkitBundle _release;
        private Vector2 _scroll;
        private bool _busy;
        private string _error;
        private string _root;

        [InitializeOnLoadMethod]
        private static void NotifyOnCoreUpdate()
        {
            if (Application.isBatchMode)
                return;
            EditorApplication.delayCall += () =>
            {
                var package = PackageInfo.FindForAssembly(typeof(AgentToolkitWindow).Assembly);
                if (package == null)
                    return;
                string key = "Ared.AgentToolkit.Core." + Application.dataPath;
                string revision = package.version + ":" + package.resolvedPath;
                if (EditorPrefs.GetString(key) == revision)
                    return;
                EditorPrefs.SetString(key, revision);
                Debug.Log("AredCore installed or updated. Check studio guidelines and skills in Ared > Agent Toolkit > Open Dashboard.");
            };
        }

        [MenuItem(MENU + "Open Dashboard")]
        private static void ShowDashboard() => Open();

        private static AgentToolkitWindow Open()
        {
            var window = GetWindow<AgentToolkitWindow>("Agent Toolkit");
            window.minSize = new Vector2(480, 320);
            window.Show();
            return window;
        }

        [MenuItem(MENU + "Check for Updates")]
        [MenuItem(MENU + "Install Guidelines and Skills")]
        [MenuItem(MENU + "Synchronize")]
        private static void PreviewLatest() => Open().Download();

        [MenuItem(MENU + "Validate Installation")]
        private static void ValidateInstallation() => Open().Inspect();

        private void OnEnable()
        {
            _root = Directory.GetParent(Application.dataPath).FullName;
            Inspect();
        }

        private void Inspect(string archive = null)
        {
            _error = null;
            _plan = null;
            _release = null;
            try
            {
                if (archive != null)
                    _release = ToolkitBundle.Read(archive);
                _plan = new ToolkitSync(_root, _release);
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException ||
                                      e is UnauthorizedAccessException || e is ArgumentException)
            {
                _error = e.Message;
            }
            Repaint();
        }

        private async void Download()
        {
            if (_busy)
                return;
            _busy = true;
            _plan = null;
            _error = null;
            string archive = Path.Combine(Path.GetTempPath(), $"ared-{Guid.NewGuid():N}.zip");
            try
            {
                await Task.Run(() => DownloadLatest(archive));
                if (this != null)
                    Inspect(archive);
            }
            catch (Exception e) when (e is Win32Exception || e is IOException || e is UnauthorizedAccessException)
            {
                _error = $"{e.Message}\nCheck GitHub CLI (gh) access to {REPO}, or open the release ZIP manually.";
            }
            finally
            {
                _busy = false;
                if (this != null)
                    Repaint();
                File.Delete(archive);
            }
        }

        private static void DownloadLatest(string path)
        {
            var start = new ProcessStartInfo("gh",
                $"release download --repo github.com/{REPO} --pattern agent-toolkit.zip --output \"{path}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                WorkingDirectory = Path.GetTempPath()
            };
            start.EnvironmentVariables["GH_PROMPT_DISABLED"] = "1";
            using (var process = Process.Start(start))
            {
                var errors = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(DOWNLOAD_TIMEOUT_MS))
                {
                    process.Kill();
                    process.WaitForExit();
                    throw new IOException("GitHub download timed out.");
                }
                if (process.ExitCode != 0)
                    throw new IOException(errors.GetAwaiter().GetResult().Trim());
            }
        }

        private void OnGUI()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Studio guidelines and skills", EditorStyles.boldLabel);
            if (_busy)
            {
                EditorGUILayout.HelpBox("Checking the latest private GitHub release...", MessageType.Info);
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Check for Updates"))
                    Download();
                if (GUILayout.Button("Open Release ZIP"))
                {
                    string path = EditorUtility.OpenFilePanel("Select a trusted agent-toolkit.zip", "", "zip");
                    if (!string.IsNullOrEmpty(path))
                        Inspect(path);
                }
                if (GUILayout.Button("Validate Installation"))
                    Inspect();
                if (GUILayout.Button("Releases", GUILayout.Width(80)))
                    Application.OpenURL($"https://github.com/{REPO}/releases/latest");
            }
            if (_error != null)
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            if (_plan == null)
                return;

            EditorGUILayout.LabelField("Installed", _plan.Installed ?? "Not installed");
            if (_release != null)
                EditorGUILayout.LabelField("Selected release", $"{_release.Version}  /  {_plan.FileCount} files");
            bool conflict = _plan.Conflicts.Count > 0;
            string status = conflict ? "Local differences detected. Review the listed files before syncing. No changes applied."
                : _plan.CanApply ? $"{_plan.Changes.Count} changes. Review before applying; commit the files and lock together."
                : _plan.Installed == null ? "Check for updates or open the ZIP from a trusted studio release to begin."
                : $"{_plan.FileCount} files verified against {(_release == null ? "the installed lock" : "the selected release")}.";
            EditorGUILayout.HelpBox(status, conflict ? MessageType.Warning : MessageType.Info);
            using (var scroll = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = scroll.scrollPosition;
                foreach (var path in _plan.Conflicts)
                    EditorGUILayout.LabelField("Conflict  " + path, EditorStyles.wordWrappedLabel);
                foreach (var change in _plan.Changes)
                    EditorGUILayout.LabelField(change, EditorStyles.wordWrappedLabel);
            }
            using (new EditorGUI.DisabledScope(!_plan.CanApply))
            {
                if (GUILayout.Button(_plan.Installed == null ? "Install Guidelines and Skills" : "Synchronize", GUILayout.Height(28)))
                {
                    try
                    {
                        _plan.Apply();
                        Inspect();
                    }
                    catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException)
                    {
                        _error = $"{e.Message}\nReview the working tree and preview again before retrying.";
                        _plan = null;
                    }
                }
            }
        }
    }
}
