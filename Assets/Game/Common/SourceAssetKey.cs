using System;
using System.Collections.Generic;
using UnityEngine;

namespace AstralOath.Client.Common
{
    /// <summary>Original content identity, independent of an imported asset's display name.</summary>
    public static class SourceAssetKey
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
        }

        private static Dictionary<string, string> names;

        public static string Of(UnityEngine.Object asset) => asset ? Resolve(asset.name) : string.Empty;

        public static string Resolve(string name)
        {
            if (string.IsNullOrEmpty(name)) return name;
            EnsureNames();
            return names.TryGetValue(name, out var source) ? source : name;
        }

        /// <summary>Physical Resources label for an original basename; never use it as a business ID.</summary>
        public static string LabelFor(string source)
        {
            if (string.IsNullOrEmpty(source)) return source;
            EnsureNames();
            if (names.ContainsKey(source)) return source;
            foreach (var pair in names)
                if (pair.Value == source) return pair.Key;
            return source;
        }

        private static void EnsureNames()
        {
            if (names == null)
            {
                var asset = Resources.Load<TextAsset>("SourceKeys");
                try { names = Parse(asset ? asset.text : null); }
                finally { if (asset) Resources.UnloadAsset(asset); }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => names = null;

        private static Dictionary<string, string> Parse(string json)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            if (json == null) return result; // A missing optional table preserves pre-migration names.
            Table table;
            try { table = JsonUtility.FromJson<Table>(json); }
            catch (ArgumentException error) { throw new FormatException("SourceKeys must contain an Entries array.", error); }
            if (table?.Entries == null) throw new FormatException("SourceKeys must contain an Entries array.");
            var unique = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in table.Entries)
            {
                if (entry == null || !Canonical(entry.Name)) throw new FormatException("SourceKeys Name must be a PascalCase basename of at most 20 characters.");
                if (string.IsNullOrWhiteSpace(entry.Source) || entry.Source.IndexOfAny(new[] { '/', '\\', ':', '\r', '\n', '\0' }) >= 0)
                    throw new FormatException("SourceKeys Source must be a non-empty original basename, not a path.");
                if (!unique.Add(entry.Name)) throw new FormatException("Duplicate or case-ambiguous SourceKeys Name: " + entry.Name);
                result.Add(entry.Name, entry.Source);
            }
            return result;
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
