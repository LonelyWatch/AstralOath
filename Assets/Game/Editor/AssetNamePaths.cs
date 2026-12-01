using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace AstralOath.Editor
{
    /// <summary>Editor-only physical path mapping; stable virtual addresses use Original.</summary>
    public static class AssetNamePaths
    {
        [Serializable]
        private sealed class Move
        {
            public string From;
            public string To;
        }

        [Serializable]
        private sealed class Table
        {
            public Move[] PathMoves;
        }

        private sealed class PathMap
        {
            private readonly Dictionary<string, string> forward;
            private readonly Dictionary<string, string> reverse;

            public PathMap(Dictionary<string, string> forward, Dictionary<string, string> reverse)
            {
                this.forward = forward;
                this.reverse = reverse;
            }

            public string Resolve(string value) => Translate(value, forward, reverse);
            public string Original(string value) => Translate(value, reverse, forward);

            private static string Translate(string value, Dictionary<string, string> from, Dictionary<string, string> to)
            {
                if (string.IsNullOrEmpty(value)) return value;
                value = ProjectPath(value);
                if (to.ContainsKey(value)) return value; // Already in the requested namespace.
                if (from.TryGetValue(value, out var exact)) return exact;
                if (!Prefix(from, value, out var source, out var target)) return value;
                if (Prefix(to, value, out var canonical, out _) && canonical.Length >= source.Length) return value;
                return target + value.Substring(source.Length);
            }

            private static bool Prefix(Dictionary<string, string> map, string value, out string source, out string target)
            {
                for (int separator = value.LastIndexOf('/'); separator > 0; separator = value.LastIndexOf('/', separator - 1))
                {
                    string candidate = value.Substring(0, separator);
                    if (map.TryGetValue(candidate, out target)) { source = candidate; return true; }
                }
                source = target = null;
                return false;
            }
        }

        private static string cachedFile;
        private static DateTime cachedWriteUtc;
        private static long cachedLength;
        private static PathMap cachedMap;

        public static string Resolve(string originalProjectPath)
        {
            var map = ReadMap(ConfigPath());
            return map.Resolve(map.Original(originalProjectPath));
        }

        public static string Original(string actualProjectPath)
        {
            var map = ReadMap(ConfigPath());
            return map.Original(map.Resolve(actualProjectPath));
        }

        public static string ResolveNative(string value) => NativePath(value, false);
        public static string OriginalNative(string value) => NativePath(value, true);

        internal static bool Owns(string value) => TryProjectPath(value, out _, out _);

        internal static string ResolveAsset(string value)
        {
            if (!TryProjectPath(value, out string relative, out _)) return value;
            return TranslateOwned(relative, false);
        }

        private static string NativePath(string value, bool original)
        {
            if (!TryProjectPath(value, out string relative, out bool absolute)) return value;
            string translated = TranslateOwned(relative, original);
            return absolute ? Path.GetFullPath(Path.Combine(Directory.GetParent(Application.dataPath).FullName, translated)) : translated;
        }

        private static string TranslateOwned(string value, bool original)
        {
            var map = ReadMap(ConfigPath());
            string Translate(string path) => original ? map.Original(map.Resolve(path)) : map.Resolve(map.Original(path));
            // Unity sidecars follow their owner even when the manifest only lists the asset move.
            if (value.EndsWith(".meta", StringComparison.Ordinal))
            {
                string owner = value.Substring(0, value.Length - 5);
                string mappedOwner = Translate(owner);
                if (mappedOwner != owner) return mappedOwner + ".meta";
            }
            return Translate(value);
        }

        private static bool TryProjectPath(string value, out string relative, out bool absolute)
        {
            relative = null;
            absolute = false;
            if (string.IsNullOrEmpty(value)) return false;
            string root = Path.GetFullPath(Directory.GetParent(Application.dataPath).FullName);
            absolute = Path.IsPathRooted(value);
            string full = Path.GetFullPath(absolute ? value : Path.Combine(root, value));
            string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var comparison = Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!full.StartsWith(prefix, comparison)) return false;
            relative = full.Substring(prefix.Length).Replace('\\', '/');
            foreach (string excluded in new[] { "Assets/ThirdParty", "Assets/TextMesh Pro", "Tools/Mcp/Server" })
                if (relative.Equals(excluded, StringComparison.OrdinalIgnoreCase) || relative.StartsWith(excluded + "/", StringComparison.OrdinalIgnoreCase))
                    return false;
            foreach (string owned in new[] { "Assets", "Config", "Server", "Shared", "Tools", "Tests", "docs" })
                if (relative.Equals(owned, StringComparison.OrdinalIgnoreCase) || relative.StartsWith(owned + "/", StringComparison.OrdinalIgnoreCase))
                    return true;
            return relative == "AGENTS.md";
        }

        private static string ConfigPath() => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Config", "NameMap.json").Replace('\\', '/');

        private static PathMap ReadMap(string file)
        {
            var info = new FileInfo(file);
            if (!info.Exists)
            {
                if (cachedFile != info.FullName || cachedLength != -1 || cachedMap == null) cachedMap = Parse(null);
                cachedFile = info.FullName;
                cachedWriteUtc = default;
                cachedLength = -1;
                return cachedMap;
            }
            if (cachedMap != null && cachedFile == info.FullName && cachedWriteUtc == info.LastWriteTimeUtc && cachedLength == info.Length) return cachedMap;
            var parsed = Parse(File.ReadAllText(info.FullName));
            cachedFile = info.FullName;
            cachedWriteUtc = info.LastWriteTimeUtc;
            cachedLength = info.Length;
            cachedMap = parsed;
            return parsed;
        }

        private static void Reset()
        {
            cachedFile = null;
            cachedWriteUtc = default;
            cachedLength = 0;
            cachedMap = null;
        }

        private static PathMap Parse(string json)
        {
            var forward = new Dictionary<string, string>(StringComparer.Ordinal);
            var reverse = new Dictionary<string, string>(StringComparer.Ordinal);
            if (json == null) return new PathMap(forward, reverse);
            Table table;
            try { table = JsonUtility.FromJson<Table>(json); }
            catch (ArgumentException error) { throw new FormatException("NameMap must contain a PathMoves array.", error); }
            if (table?.PathMoves == null) throw new FormatException("NameMap must contain a PathMoves array.");
            var uniqueFrom = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var uniqueTo = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var move in table.PathMoves)
            {
                if (move == null) throw new FormatException("NameMap PathMoves cannot contain null rows.");
                string from = ProjectPath(move.From);
                string to = ProjectPath(move.To);
                if (!uniqueFrom.Add(from)) throw new FormatException("Duplicate or case-ambiguous NameMap From: " + from);
                if (!uniqueTo.Add(to)) throw new FormatException("Duplicate or case-ambiguous NameMap To: " + to);
                forward.Add(from, to);
                reverse.Add(to, from);
            }
            foreach (var move in forward)
                if (!string.Equals(move.Key, move.Value, StringComparison.Ordinal) && forward.ContainsKey(move.Value))
                    throw new FormatException("NameMap cannot chain one move's To to another move's From; provide final paths.");
            return new PathMap(forward, reverse);
        }

        private static string ProjectPath(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new FormatException("NameMap paths must be non-empty project-relative paths.");
            value = value.Replace('\\', '/').TrimEnd('/');
            if (value.StartsWith("/", StringComparison.Ordinal) || value.IndexOfAny(new[] { ':', '\0', '\r', '\n' }) >= 0)
                throw new FormatException("NameMap paths must remain project-relative.");
            foreach (string part in value.Split('/'))
                if (part.Length == 0 || part == "." || part == "..") throw new FormatException("NameMap paths cannot contain empty or traversal segments.");
            return value;
        }
    }
}
