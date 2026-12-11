using System;
using UnityEngine;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonUiArt : ScriptableObject
    {
        public const string Address = "dungeons/art";
        [Serializable] public sealed class Entry { public string id; public Sprite image, icon; public int grade; }
        public Entry[] categories = Array.Empty<Entry>();
        public Entry[] typeCards = Array.Empty<Entry>();
        public Entry[] stageBackdrops = Array.Empty<Entry>();
        public Entry[] materialIcons = Array.Empty<Entry>(), frames = Array.Empty<Entry>(), monsterFaces = Array.Empty<Entry>();
        public Entry[] levelElements = Array.Empty<Entry>();
        public Sprite background, menuBackground, rewardBackground, levelFrame;
        public Sprite Category(string id) => Array.Find(categories, e => e.id == id)?.image;
        public Sprite CategoryIcon(string id) => Array.Find(categories, e => e.id == id)?.icon;
        public Sprite TypeCard(string id) => Array.Find(typeCards,e=>e.id==id)?.image;
        public Sprite StageBackdrop(string typeId) => Array.Find(stageBackdrops,e=>e.id==typeId)?.image;
        public Sprite Material(string id) => Array.Find(materialIcons, e => e.id == id)?.image;
        public Sprite Frame(string id) => Array.Find(frames, e => e.id == id)?.image;
        public Sprite FrameForItem(string id)
        {
            var item = Array.Find(materialIcons, entry => entry.id == id);
            return item != null && item.grade > 0 ? Frame("quality" + item.grade) : null;
        }
        public Sprite MonsterFace(string id) => Array.Find(monsterFaces, e => e.id == id)?.image;
        public Sprite LevelElement(string id) => Array.Find(levelElements, e => string.Equals(e.id, id, StringComparison.OrdinalIgnoreCase))?.image;
    }
}
