using System;
using UnityEngine;

namespace AstralOath.Client.Home
{
    // The same icon keys travel from the calendar to mail attachments and inventory.
    public sealed class RookieRewardArt : ScriptableObject
    {
        public const string Address = "home/rookie-rewards";
        [Serializable]
        public sealed class Entry
        {
            public string key;
            public Sprite icon;
        }
        public Entry[] items;
        public Sprite[] quality;
        public AudioClip[] cues;
        public Sprite Icon(string key) => Array.Find(items, i => i.key == key)?.icon;
        public Sprite Background(RookieReward item)
        {
            if (item.icon == "icon_ma_m8021" || item.icon == "icon_ma_m8031") return null;
            return quality[Mathf.Clamp(item.rarity, 1, quality.Length) - 1];
        }
    }
}
