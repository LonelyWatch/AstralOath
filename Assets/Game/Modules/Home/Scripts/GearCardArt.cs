using System;
using System.Collections.Generic;
using System.IO;
using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.Home
{
    // Compiled with the Home art. Never derive an icon from a grant's name or its rolled stats.
    public sealed class GearCardArt : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public string templateId, slot, setId, grade, textId;
            public int level;
            public Sprite sprite;
        }

        [Serializable]
        public struct Badge
        {
            public string setId;
            public Sprite sprite;
        }

        [SerializeField] private Badge[] badges = Array.Empty<Badge>();
        [SerializeField] private Entry[] entries = Array.Empty<Entry>();
        [NonSerialized] private Dictionary<string, Entry> templates;
        [NonSerialized] private Dictionary<(string slot, string key), Sprite> mailIcons;
        [NonSerialized] private Dictionary<(int, string, string, string), Entry> ordinary;

        public Sprite SetIcon(string id)
        {
            foreach (var badge in badges)
                if (badge.setId == id) return badge.sprite;
            return null;
        }

        public Sprite TemplateIcon(string templateId)
        {
            EnsureIndex();
            return !string.IsNullOrEmpty(templateId) && templates.TryGetValue(templateId, out var entry)
                ? entry.sprite : null;
        }

        // item（EquipmentInventoryItem）为待展示实例。返回 Sprite，指定图只在同部位登记中解析，未命中用原模板或掉落图。
        public Sprite Icon(EquipmentInventoryItem item)
        {
            if (item?.IsMailGear == true && !string.IsNullOrEmpty(item.displayIcon))
            {
                EnsureIndex();
                if (mailIcons == null)
                {
                    // 同一图在多个等级、套装及品质重复登记，只读取一次 Sprite 名称。
                    var seen = new HashSet<(string, Sprite)>();
                    mailIcons = new Dictionary<(string, string), Sprite>();
                    foreach (var row in entries)
                        if (seen.Add((row.slot, row.sprite)))
                            mailIcons.Add((row.slot, row.sprite.name), row.sprite);
                }
                // 内嵌子图直接使用登记键，独立 PNG 的精灵可能仍沿用迁移前的原名。
                if (mailIcons.TryGetValue((item.slot, item.displayIcon), out var chosen) ||
                    mailIcons.TryGetValue((item.slot, SourceAssetKey.Resolve(item.displayIcon)), out chosen))
                    return chosen;
            }
            return Lookup(item).sprite;
        }

        public string TextId(EquipmentInventoryItem item) => Lookup(item).textId;

        private Entry Lookup(EquipmentInventoryItem item)
        {
            if (item == null) return default;
            EnsureIndex();
            if (!string.IsNullOrEmpty(item.templateId) && templates.TryGetValue(item.templateId, out var entry))
            {
                if (entry.level == item.itemLevel && entry.slot == item.slot &&
                    entry.setId == item.setId && entry.grade == item.grade) return entry;
            }
            return ordinary.TryGetValue((item.itemLevel, item.setId, item.slot, item.grade), out var row) ? row : default;
        }

        private void EnsureIndex()
        {
            if (ordinary != null) return;
            var byTemplate = new Dictionary<string, Entry>(StringComparer.Ordinal);
            var byDrop = new Dictionary<(int, string, string, string), Entry>();
            foreach (var entry in entries)
            {
                if (!entry.sprite || entry.level <= 0 || string.IsNullOrEmpty(entry.slot) ||
                    string.IsNullOrEmpty(entry.grade) || string.IsNullOrEmpty(entry.setId))
                    throw new InvalidDataException("Incomplete equipment artwork entry.");
                if (!string.IsNullOrEmpty(entry.templateId))
                    byTemplate.Add(entry.templateId, entry);
                else
                    byDrop.Add((entry.level, entry.setId, entry.slot, entry.grade), entry);
            }
            templates = byTemplate;
            ordinary = byDrop;
            mailIcons = null;
        }

        // 无参数，返回 void。资源重新启用时放弃上一轮的模板、掉落和邮件选图索引。
        private void OnEnable() { templates = null; ordinary = null; mailIcons = null; }

#if UNITY_EDITOR
        public void SetBadges(Badge[] source) => badges = source ?? throw new ArgumentNullException(nameof(source));

        public void SetEntries(Entry[] source)
        {
            entries = source ?? throw new ArgumentNullException(nameof(source));
            templates = null;
            ordinary = null;
            EnsureIndex();
        }
#endif
    }
}
