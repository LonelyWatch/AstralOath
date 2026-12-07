using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Scripting;

namespace AstralOath.Client.Summon
{
    public sealed class SummonSkillCatalog
    {
        public const string Address = "summon/skill-catalog";

        [Serializable, Preserve]
        public sealed class Entry
        {
            public string heroId, graphId, address, definitionPath, loopPath, audioPath;
        }

        [Serializable, Preserve]
        private sealed class Document { public Entry[] entries; }

        private readonly Dictionary<string, Entry> byHero;
        public IReadOnlyList<Entry> Entries { get; }

        private SummonSkillCatalog(Entry[] entries)
        {
            Entries = entries;
            byHero = entries.ToDictionary(row => row.heroId, StringComparer.Ordinal);
        }

        public Entry Find(string heroId) => byHero.TryGetValue(heroId, out var entry) ? entry : null;

        public static SummonSkillCatalog Parse(TextAsset asset)
        {
            var entries = asset ? JsonUtility.FromJson<Document>(asset.text)?.entries : null;
            if (entries == null || entries.Any(row => row == null || new[]
                { row.heroId, row.graphId, row.address, row.definitionPath, row.loopPath }.Any(string.IsNullOrWhiteSpace)) ||
                entries.Select(row => row.heroId).Distinct(StringComparer.Ordinal).Count() != entries.Length ||
                entries.Select(row => row.address).Distinct(StringComparer.Ordinal).Count() != entries.Length ||
                entries.Select(row => row.loopPath).Distinct(StringComparer.Ordinal).Count() != entries.Length ||
                entries.Select(row => row.definitionPath).Distinct(StringComparer.Ordinal).Count() != entries.Length)
                throw new InvalidDataException("The summon skill catalog contains missing or duplicate entries.");
            return new SummonSkillCatalog(entries);
        }
    }
}
