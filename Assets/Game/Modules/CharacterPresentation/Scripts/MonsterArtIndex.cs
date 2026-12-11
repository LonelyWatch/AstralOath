using System;
using UnityEngine;

namespace AstralOath.Client.CharacterPresentation
{
    public sealed class MonsterArtIndex : ScriptableObject
    {
        public const string Address="monster/art";
        public TextAsset catalog;
        public TextAsset texts;
        public TextAsset[] banks=Array.Empty<TextAsset>();
        public string[] bankAddresses=Array.Empty<string>();
        public MonsterArt[] entries=Array.Empty<MonsterArt>();
        public TextAsset[] graphs=Array.Empty<TextAsset>();
        public MonsterSourceAsset[] assets=Array.Empty<MonsterSourceAsset>();
        public MonsterArt Find(string id)
        {
            foreach(var entry in entries)if(entry && string.Equals(entry.id,id,StringComparison.Ordinal))return entry;
            throw new ArgumentException("Missing original monster presentation.",nameof(id));
        }
    }
}
