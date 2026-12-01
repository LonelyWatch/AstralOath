using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace AstralOath.Client.Core
{
    /// <summary>GameObject labels and Transform paths only; never BindingMap keys or resource identities.</summary>
    public static class NodeLabel
    {
        [Serializable]
        private sealed class Entry
        {
            public string Name;
            public string Source;
        }

        [Serializable]
        private sealed class Table
        {
            public Entry[] Entries;
            public string[] Preserved;
        }

        private sealed class LabelMap
        {
            private readonly Dictionary<string, string> forward;
            private readonly Dictionary<string, string> reverse;
            private readonly HashSet<string> preserved;

            public LabelMap(Dictionary<string, string> forward, Dictionary<string, string> reverse, HashSet<string> preserved)
            {
                this.forward = forward;
                this.reverse = reverse;
                this.preserved = preserved;
            }

            public string Format(string raw)
            {
                if (raw != null && forward.TryGetValue(raw, out var exact)) return exact;
                if (raw != null && preserved.Contains(raw)) return raw;
                SplitSuffix(raw ?? string.Empty, out var name, out var suffix);
                if (preserved.Contains(name)) return name + suffix;
                return (forward.TryGetValue(name, out var mapped) ? mapped : Fallback(name)) + suffix;
            }

            public string Original(string canonical)
            {
                if (string.IsNullOrEmpty(canonical)) return canonical;
                if (reverse.TryGetValue(canonical, out var exact)) return exact;
                SplitSuffix(canonical, out var name, out var suffix);
                return reverse.TryGetValue(name, out var original) ? original + suffix : canonical;
            }
        }

        private static readonly Dictionary<string, string> Short = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "Equipment", "Equip" }, { "Information", "Info" }, { "Description", "Desc" }, { "Configuration", "Config" },
            { "Character", "Char" }, { "Background", "Bg" }, { "Foreground", "Fg" }, { "Experience", "Exp" },
            { "Notification", "Notice" }, { "Enhancement", "Enhance" }, { "Promotion", "Promote" }, { "Awakening", "Awaken" },
            { "Illustration", "Art" }, { "Inventory", "Bag" }, { "Animation", "Anim" }, { "Resource", "Res" },
            { "Material", "Mat" }, { "Controller", "Ctrl" }, { "Definition", "Def" }, { "Attribute", "Attr" },
            { "Quantity", "Qty" }, { "Statistics", "Stats" }, { "Horizontal", "Horiz" }, { "Vertical", "Vert" },
            { "Management", "Manage" }, { "Selected", "Select" }, { "Selection", "Select" }, { "Collection", "Collect" }
        };
        private static LabelMap labels;

        public static string Format(string raw) => GetMap().Format(raw);

        public static string Path(string slashPath)
        {
            if (string.IsNullOrEmpty(slashPath)) return slashPath;
            string[] segments = slashPath.Split('/');
            var map = GetMap();
            for (int i = 0; i < segments.Length; i++) if (segments[i].Length != 0) segments[i] = map.Format(segments[i]);
            return string.Join("/", segments);
        }

        public static string Original(string canonical) => GetMap().Original(canonical);

        private static LabelMap GetMap()
        {
            if (labels == null)
            {
                var asset = Resources.Load<TextAsset>("NodeLabels");
                try { labels = Parse(asset ? asset.text : null); }
                finally { if (asset) Resources.UnloadAsset(asset); }
            }
            return labels;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => labels = null;

        private static LabelMap Parse(string json)
        {
            var forward = new Dictionary<string, string>(StringComparer.Ordinal);
            var reverse = new Dictionary<string, string>(StringComparer.Ordinal);
            var preserved = new HashSet<string>(StringComparer.Ordinal);
            if (json == null) return new LabelMap(forward, reverse, preserved);
            Table table;
            try { table = JsonUtility.FromJson<Table>(json); }
            catch (ArgumentException error) { throw new FormatException("NodeLabels must contain an Entries array.", error); }
            if (table?.Entries == null) throw new FormatException("NodeLabels must contain an Entries array.");
            var canonical = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in table.Entries)
            {
                if (entry == null || !Canonical(entry.Name) || string.IsNullOrEmpty(entry.Source)) throw new FormatException("NodeLabels requires a valid PascalCase Name <=20 and a non-empty Source.");
                if (canonical.ContainsKey(entry.Name) || forward.ContainsKey(entry.Source)) throw new FormatException("NodeLabels contains a duplicate or ambiguous mapping.");
                canonical.Add(entry.Name, entry.Source);
                forward.Add(entry.Source, entry.Name);
                reverse.Add(entry.Name, entry.Source);
            }
            foreach (var source in forward)
                if (reverse.ContainsKey(source.Key) && source.Value != source.Key) throw new FormatException("NodeLabels cannot chain a canonical Name into a different Source mapping.");
            foreach (string name in table.Preserved ?? Array.Empty<string>())
            {
                if (string.IsNullOrEmpty(name) || !preserved.Add(name)) throw new FormatException("NodeLabels Preserved must contain unique non-empty exact exceptions.");
                if ((canonical.TryGetValue(name, out var original) && original != name) || (forward.TryGetValue(name, out var mapped) && mapped != name)) throw new FormatException("NodeLabels Preserved conflicts with a renamed label.");
            }
            return new LabelMap(forward, reverse, preserved);
        }

        private static void SplitSuffix(string raw, out string name, out string suffix)
        {
            var match = Regex.Match(raw, @"(?:[ \t]*\((?:Clone|Instance)\))+\z", RegexOptions.CultureInvariant);
            suffix = match.Success ? match.Value : string.Empty;
            name = suffix.Length == 0 ? raw : raw.Substring(0, raw.Length - suffix.Length);
        }

        // Keep this pure fallback in sync with Tools/Naming/Names.mjs formatNodeLabel.
        private static string Fallback(string raw)
        {
            if (Canonical(raw)) return raw;
            string compact = Regex.Replace(raw, "[^A-Za-z0-9]", string.Empty, RegexOptions.CultureInvariant);
            if (compact.Length == 0 || Digits(compact) || Regex.IsMatch(compact, "^[A-Fa-f0-9]{32}$", RegexOptions.CultureInvariant)) return HashedNode(raw, compact);
            string ascii = Regex.Replace(raw, @"[^\x00-\x7f]", " ", RegexOptions.CultureInvariant);
            ascii = Regex.Replace(ascii, "([a-z0-9])([A-Z])", "$1 $2", RegexOptions.CultureInvariant);
            ascii = Regex.Replace(ascii, "([A-Z])([A-Z][a-z])", "$1 $2", RegexOptions.CultureInvariant);
            var words = new List<string>();
            foreach (Match part in Regex.Matches(ascii, "[A-Za-z]+|[0-9]+", RegexOptions.CultureInvariant))
                words.Add(Digits(part.Value) ? part.Value : char.ToUpperInvariant(part.Value[0]) + part.Value.Substring(1));
            if (words.Count == 0) return HashedNode(raw, compact);
            if (words[0][0] >= '0' && words[0][0] <= '9') words.Insert(0, "N");
            string full = string.Concat(words);
            if (full.Length <= 20) return full;
            int digits = 0, alpha = 0;
            for (int i = 0; i < words.Count; i++)
            {
                if (Digits(words[i])) { digits += words[i].Length; continue; }
                if (Short.TryGetValue(words[i], out var shorter)) words[i] = shorter;
                alpha += words[i].Length;
            }
            if (digits > 12) return HashedNode(raw, compact);
            int budget = 16 - digits;
            while (alpha > budget)
            {
                bool reduced = false;
                for (int i = words.Count - 1; i >= 0 && alpha > budget; i--)
                    if (!Digits(words[i]) && words[i].Length > 1)
                    {
                        words[i] = words[i].Substring(0, words[i].Length - 1);
                        alpha--; reduced = true;
                    }
                if (!reduced) return HashedNode(raw, compact);
            }
            return string.Concat(words) + Digest(raw, 4);
        }

        private static string HashedNode(string raw, string compact) => "Node" + compact.Substring(0, Math.Min(8, compact.Length)) + Digest(raw, 8);

        private static string Digest(string raw, int length)
        {
            using (var sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                var text = new StringBuilder(length);
                for (int i = 0; text.Length < length; i++) text.Append(bytes[i].ToString("X2"));
                return text.ToString(0, length);
            }
        }

        private static bool Digits(string value)
        {
            if (value.Length == 0) return false;
            foreach (char character in value) if (character < '0' || character > '9') return false;
            return true;
        }

        private static bool Canonical(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 20 || value[0] < 'A' || value[0] > 'Z') return false;
            foreach (char character in value)
                if (!(character >= 'A' && character <= 'Z') && !(character >= 'a' && character <= 'z') && !(character >= '0' && character <= '9')) return false;
            return true;
        }
    }
}
