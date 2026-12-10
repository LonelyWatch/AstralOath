using System;
using System.IO;
using UnityEngine;

namespace AstralOath.Client.CharacterPresentation
{
    public sealed class CharacterThumbGroup : ScriptableObject
    {
        [Serializable] public sealed class Entry { public string id; public Sprite sprite; }
        public Entry[] heroes;

        internal Sprite Find(string id)
        {
            Sprite value = null;
            foreach (var entry in heroes ?? Array.Empty<Entry>())
            {
                if (entry == null || entry.id != id) continue;
                if (value || !entry.sprite) throw new InvalidDataException("Invalid thumbnail for " + id);
                value = entry.sprite;
            }
            return value ? value : throw new InvalidDataException("Missing thumbnail for " + id);
        }
    }
}
