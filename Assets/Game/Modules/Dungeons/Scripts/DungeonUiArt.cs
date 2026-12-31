using System;
using UnityEngine;

namespace AstralOath.Client.Dungeons
{
    public sealed class DungeonUiArt : ScriptableObject
    {
        public const string Address = "dungeons/art";
        public const string EnemyAddress = "monster/ui";
        [Serializable] public sealed class Entry { public string id; public Sprite image, icon; public int grade; }
        public Entry[] categories = Array.Empty<Entry>();
        public Entry[] typeCards = Array.Empty<Entry>();
        public Entry[] stageBackdrops = Array.Empty<Entry>();
        public Entry[] materialIcons = Array.Empty<Entry>(), frames = Array.Empty<Entry>(), monsterFaces = Array.Empty<Entry>();
        public Entry[] levelElements = Array.Empty<Entry>();
        public Sprite background, menuBackground, rewardBackground, levelFrame;
        // Original formation.csb floor centres/size converted to the existing
        // centred 1920x1080 design domain. The following offsets/rail dimensions
        // are separately fitted to the original2348x1320 Ready frame.
        public Vector2[] readyFloorCenters = { new Vector2(-101.31f, -118.968f), new Vector2(-291.822f, -244.653f),
            new Vector2(-324.897f, -7.836f), new Vector2(-515.409f, -136.167f) };
        public Vector2 readyFloorSize = new Vector2(341.334f, 161.406f);
        public float readyFloorYOffset = -3.75f, readySquadTop = 108f, readySquadWidth = 225f;
        public Sprite Category(string id) => Array.Find(categories, e => e.id == id)?.image;
        public Sprite CategoryIcon(string id) => Array.Find(categories, e => e.id == id)?.icon;
        public Sprite TypeCard(string id) => Array.Find(typeCards,e=>e.id==id)?.image;
        // typeId 为 string 副本类型。返回 Sprite，仅在没有专属底图时为神器强化石借用已有的遗迹背景。
        public Sprite StageBackdrop(string typeId)
        {
            var image = Array.Find(stageBackdrops, e => e.id == typeId)?.image;
            return !image && typeId == "artifact_stone" ? Array.Find(stageBackdrops, e => e.id == "accessory")?.image : image;
        }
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
