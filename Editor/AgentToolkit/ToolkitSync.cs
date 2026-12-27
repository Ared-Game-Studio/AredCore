// Shared with AgentToolkit's command-line synchronizer. No Unity dependencies.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Ared.Core.Editor.AgentToolkit
{
    internal sealed class ToolkitBundle
    {
        public const string LOCK = ".agents/ared-toolkit.lock";
        private const int MAX_BYTES = 32 * 1024 * 1024;
        private const int MAX_FILES = 4096;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex Allowed = new Regex(
            @"\A(?:AGENTS\.md|skills-lock\.json|\.agents/THIRD-PARTY-NOTICES\.md|\.github/copilot-instructions\.md|" +
            @"\.github/instructions/[\w-]+\.instructions\.md|\.(?:agents|github)/skills/[\w-]+/(?:[\w-][\w.-]*/)*[\w-][\w.-]*)\z");

        public readonly string Version;
        public readonly SortedDictionary<string, string> Hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _content = new Dictionary<string, string>();
        private readonly HashSet<string> _names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public ToolkitBundle(string version)
        {
            if (!Regex.IsMatch(version, @"\Av(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)\z") ||
                !System.Version.TryParse(version.Substring(1), out _))
                throw new InvalidDataException("Expected a release version like v1.0.0.");
            Version = version;
        }

        public static string Hash(string text)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(text.Replace("\r\n", "\n"))))
                    .Replace("-", "").ToLowerInvariant();
        }

        private void AddHash(string path, string hash)
        {
            if (path.Length > 240 || !Allowed.IsMatch(path) || path.Contains("./") || path.EndsWith(".") ||
                !Regex.IsMatch(hash, @"\A[0-9a-f]{64}\z") || !_names.Add(path) || Hashes.Count >= MAX_FILES)
                throw new InvalidDataException($"Invalid or duplicate toolkit entry: {path}");
            Hashes.Add(path, hash);
        }

        public void Add(string path, string text)
        {
            AddHash(path, Hash(text));
            _content.Add(path, text.Replace("\r\n", "\n"));
        }

        public string Manifest()
        {
            var result = new StringBuilder(Version).Append('\n');
            foreach (var entry in Hashes)
                result.Append(entry.Value).Append("  ").Append(entry.Key).Append('\n');
            return result.ToString();
        }

        public static ToolkitBundle Parse(string text)
        {
            using (var reader = new StringReader(text))
            {
                var bundle = new ToolkitBundle(reader.ReadLine() ?? "");
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length < 67 || line.Substring(64, 2) != "  ")
                        throw new InvalidDataException("Malformed Agent Toolkit lock file.");
                    bundle.AddHash(line.Substring(66), line.Substring(0, 64));
                }
                foreach (string path in new[] { "AGENTS.md", ".github/copilot-instructions.md", "skills-lock.json" })
                    if (!bundle.Hashes.ContainsKey(path))
                        throw new InvalidDataException($"Missing required toolkit entry: {path}");
                return bundle;
            }
        }

        public string Content(string path) => path == LOCK ? Manifest() : _content[path];

        public static ToolkitBundle Read(string archive)
        {
            using (var file = File.OpenRead(archive))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
            {
                long remaining = MAX_BYTES;
                string ReadText(ZipArchiveEntry entry)
                {
                    if (entry.Length > remaining)
                        throw new InvalidDataException("Toolkit exceeds the size limit.");
                    remaining -= entry.Length;
                    using (var stream = entry.Open())
                    using (var data = new MemoryStream())
                    {
                        var buffer = new byte[8192];
                        int read;
                        while ((read = stream.Read(buffer, 0, buffer.Length)) != 0)
                        {
                            if (data.Length + read > entry.Length)
                                throw new InvalidDataException($"Oversized entry: {entry.FullName}");
                            data.Write(buffer, 0, read);
                        }
                        if (data.Length != entry.Length)
                            throw new InvalidDataException($"Invalid length: {entry.FullName}");
                        return Utf8.GetString(data.ToArray());
                    }
                }

                var manifest = zip.GetEntry(LOCK) ?? throw new InvalidDataException("Missing Agent Toolkit lock file.");
                var bundle = Parse(ReadText(manifest));
                if (zip.Entries.Count != bundle.Hashes.Count + 1)
                    throw new InvalidDataException("Unexpected files in the toolkit ZIP.");
                foreach (var item in bundle.Hashes)
                {
                    var entry = zip.GetEntry(item.Key) ?? throw new InvalidDataException($"Missing {item.Key}");
                    string text = ReadText(entry);
                    if (Hash(text) != item.Value)
                        throw new InvalidDataException($"Checksum mismatch: {item.Key}");
                    bundle._content.Add(item.Key, text);
                }
                return bundle;
            }
        }
    }

    internal sealed class ToolkitSync
    {
        private readonly string _root;
        private readonly string _state;
        private readonly ToolkitBundle _incoming;
        private readonly Dictionary<string, string> _before = new Dictionary<string, string>();
        public readonly List<string> Changes = new List<string>();
        public readonly List<string> Conflicts = new List<string>();
        public readonly string Installed;
        public int FileCount { get; }
        public bool CanApply => _incoming != null && Changes.Count > 0 && Conflicts.Count == 0;

        public ToolkitSync(string root, ToolkitBundle incoming = null)
        {
            _root = Path.GetFullPath(root);
            _incoming = incoming;
            _state = Read(ToolkitBundle.LOCK);
            var previous = _state == null ? null : ToolkitBundle.Parse(_state);
            Installed = previous?.Version;
            var target = incoming ?? previous;
            if (target == null)
                return;
            FileCount = target.Hashes.Count;
            if (incoming != null && previous != null &&
                new Version(incoming.Version.Substring(1)) < new Version(previous.Version.Substring(1)))
                throw new InvalidDataException($"Cannot downgrade {Installed} to {incoming.Version}.");

            var paths = new SortedSet<string>(target.Hashes.Keys, StringComparer.Ordinal);
            if (previous != null)
                paths.UnionWith(previous.Hashes.Keys);
            foreach (string path in paths)
            {
                string current = Fingerprint(path);
                target.Hashes.TryGetValue(path, out string next);
                if (current == next)
                    continue;
                if (incoming == null || (current != null &&
                    (previous == null || !previous.Hashes.TryGetValue(path, out string last) || last != current)))
                {
                    Conflicts.Add(path);
                    continue;
                }
                _before.Add(path, current);
                Changes.Add((current == null ? "Add" : next == null ? "Remove" : "Update") + "  " + path);
            }
            if (incoming != null && _state?.Replace("\r\n", "\n") != incoming.Manifest())
                Changes.Add((previous == null ? "Add" : "Update") + "  " + ToolkitBundle.LOCK);
        }

        private string Resolve(string path)
        {
            string full = _root;
            foreach (string part in path.Split('/'))
            {
                full = Path.Combine(full, part);
                try
                {
                    if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException($"Refusing to follow a link: {full}");
                }
                catch (FileNotFoundException) { /* New managed path. */ }
                catch (DirectoryNotFoundException) { /* New managed directory. */ }
            }
            if (Directory.Exists(full))
                throw new InvalidDataException($"Expected a file at {full}");
            return full;
        }

        private string Read(string path)
        {
            string full = Resolve(path);
            return File.Exists(full) ? new UTF8Encoding(false, true).GetString(File.ReadAllBytes(full)) : null;
        }

        private string Fingerprint(string path)
        {
            string text = Read(path);
            return text == null ? null : ToolkitBundle.Hash(text);
        }

        public void Apply()
        {
            if (!CanApply)
                throw new InvalidOperationException("Resolve conflicts and preview changes before synchronizing.");
            var fresh = new ToolkitSync(_root, _incoming);
            if (fresh.Conflicts.Count != 0 || fresh._state != _state || fresh.Changes.Count != Changes.Count)
                throw new IOException("The project changed since preview. Check again.");
            for (int i = 0; i < Changes.Count; i++)
                if (Changes[i] != fresh.Changes[i])
                    throw new IOException("The project changed since preview. Check again.");
            foreach (var entry in _before)
            {
                if (Fingerprint(entry.Key) != entry.Value)
                    throw new IOException($"Changed since preview: {entry.Key}");
                if (_incoming.Hashes.ContainsKey(entry.Key))
                    Write(entry.Key, entry.Value != null);
                else
                    File.Delete(Resolve(entry.Key));
            }
            // Publish the lock last so an interrupted install can be retried.
            if (Read(ToolkitBundle.LOCK) != _state)
                throw new IOException("The toolkit lock changed while synchronizing.");
            if (_state?.Replace("\r\n", "\n") != _incoming.Manifest())
                Write(ToolkitBundle.LOCK, Installed != null);
        }

        private void Write(string path, bool replace)
        {
            string full = Resolve(path);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            string temp = full + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, _incoming.Content(path), new UTF8Encoding(false));
                if (replace)
                    File.Replace(temp, full, null);
                else
                    File.Move(temp, full);
            }
            finally
            {
                File.Delete(temp);
            }
        }
    }
}
