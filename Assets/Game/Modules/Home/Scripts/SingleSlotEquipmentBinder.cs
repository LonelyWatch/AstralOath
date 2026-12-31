using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Home
{
    public sealed class SingleSlotEquipmentBinder
    {
        private readonly SingleSlotEquipment view;
        private readonly Action<EquipmentItemCardBinder, EquipmentInventoryItem> bindCard;
        private readonly Func<EquipmentInventoryItem, string> itemName;
        private readonly Func<EquipmentStatValue, Sprite> statArt;
        private readonly Func<EquipmentStatValue, string> statValue;
        private readonly List<GameObject> instances = new List<GameObject>();
        private readonly Dictionary<string, Image> outlines = new Dictionary<string, Image>();
        private long listVersion = -1;
        private string listedHero, listedSlot;

        internal SingleSlotEquipmentBinder(SingleSlotEquipment view,
            Action<EquipmentItemCardBinder, EquipmentInventoryItem> bindCard,
            Func<EquipmentInventoryItem, string> itemName, Func<EquipmentStatValue, Sprite> statArt,
            Func<EquipmentStatValue, string> statValue)
        {
            this.view = view;
            this.bindCard = bindCard;
            this.itemName = itemName;
            this.statArt = statArt;
            this.statValue = statValue;
        }

        public static string ResolveSetName(ILocaleService locale, string key) =>
            EquipmentSets.Contains(key) ? locale.Resolve(EquipmentInventoryBinder.Prefix + key + "Set") : key;

        public static Sprite ResolveSetIcon(BindingMap browser, GearCardArt catalog, string key)
        {
            if (catalog) return catalog.SetIcon(key);
            return key is "speed" or "critical" ? browser.Require<Image>("set_" + key).sprite : null;
        }

        public static Sprite ResolveIcon(BindingMap browser, GearCardArt catalog, EquipmentInventoryItem item)
        {
            if (catalog) return catalog.Icon(item);
            // Only inventory prefabs without a catalog use the old embedded slot bindings.
            if (item == null) return null;
            string key = item.templateId is "training_speed_weapon" or "training_critical_weapon" ? item.templateId : item.slot;
            if (string.IsNullOrEmpty(key) || (key == item.slot && !EquipmentInventoryBinder.Slots.Contains(key))) return null;
            return browser.Require<Image>("icon_" + key).sprite;
        }

        public const float PreviewWidth = 313f; // 720-high design canvas

        // instance 为只读副本，browser 提供装备样式，locale 提供文案，item 为当前装备，catalog 提供卡图。
        // comparisonSetCount 非空时以对比模式呈现套装件数并省略简介。返回 void，不改动背包原面板。
        public static void ShowPreview(BindingMap instance, BindingMap browser, ILocaleService locale,
            EquipmentInventoryItem item, GearCardArt catalog = null, int? comparisonSetCount = null)
        {
            var view = new SingleSlotEquipment(instance);
            var details = new Details(browser, locale, null) { Cards = catalog };
            view.Comparison.SetActive(false);
            instance.Require<GameText>("feedback").gameObject.SetActive(false);
            foreach (string key in new[] { "retry", "popupRemove", "change", "popupEnhance" })
                instance.Require<GameButton>(key).gameObject.SetActive(false);
            // Keep the authored shade. The click-to-close caption belongs to the interactive inventory only.
            foreach (Transform child in view.Popup.transform)
                if (child.TryGetComponent<GameText>(out var caption)) caption.gameObject.SetActive(false);
            var column = instance.Require<BindingMap>("popupItem");
            foreach (string key in new[] { "share", "lock", "delete", "extract", "keep", "setInfo" })
                column.Require<GameButton>(key).gameObject.SetActive(false);
            details.PaintPopup(view, item, comparisonSetCount ?? 0, readOnly: true, comparison: comparisonSetCount.HasValue);
            var body = (RectTransform)column.transform.parent;
            body.ForceUpdateRectTransforms();
            float scale = PreviewWidth * 1.5f / body.rect.width;
            body.localScale = new Vector3(scale, scale, 1f);
            // 换装时背包的详情层会淡出。只恢复预览副本，外层继续决定长按穿透或短按关闭。
            if (view.Popup.TryGetComponent<CanvasGroup>(out var popup))
            {
                popup.alpha = 1f;
                popup.interactable = true;
            }
            view.Popup.SetActive(true);
        }

        // The bag stores its rows on the browser. Worn items, candidate items and
        // reward previews store them on the column itself. Bind both layouts once.
        internal sealed class Information
        {
            internal readonly BindingMap Column;
            internal readonly GameText Grade;
            internal readonly EquipmentItemCardBinder Card;
            internal readonly EquipmentStatRowBinder Main, Score;
            internal readonly (GameObject Root, EquipmentStatRowBinder Row)[] Subs;

            internal Information(BindingMap column, BindingMap bagRows = null)
            {
                Column = column;
                bool bag = bagRows != null;
                var rows = bagRows ?? column;
                Grade = column.Require<GameText>(bag ? "quality" : "grade");
                Card = new EquipmentItemCardBinder(column.Require<BindingMap>(bag ? "thumbnail" : "card"));
                Main = new EquipmentStatRowBinder(rows.Require<BindingMap>(bag ? "bagMain" : "main"));
                Score = new EquipmentStatRowBinder(rows.Require<BindingMap>(bag ? "bagScore" : "score"));
                Subs = new (GameObject, EquipmentStatRowBinder)[4];
                for (int i = 0; i < Subs.Length; ++i)
                {
                    var sub = rows.Require<BindingMap>((bag ? "bagSub" : "sub") + i);
                    Subs[i] = (sub.gameObject, new EquipmentStatRowBinder(sub));
                }
            }
        }

        internal sealed class Details
        {
            private readonly BindingMap browser;
            private readonly ILocaleService locale;
            private readonly Action<Image,string> heroPortrait;
            internal GearCardArt Cards { get; set; }

            internal Details(BindingMap browser, ILocaleService locale, Action<Image,string> heroPortrait)
            {
                this.browser = browser;
                this.locale = locale;
                this.heroPortrait = heroPortrait;
            }

            // view（SingleSlotEquipment）为详情面板，item（EquipmentInventoryItem）为装备，count（int）为套装件数。
            // readOnly、comparison（bool）表示预览和重铸对比。返回 void，排版后按需适配自定义装备文案。
            internal void PaintPopup(SingleSlotEquipment view, EquipmentInventoryItem item, int count, bool readOnly = false, bool comparison = false)
            {
                view.Map.Require<Image>("popupPlate").sprite = view.Map.Require<Image>("popup_" + item.grade).sprite;
                PaintSlotColumn(view, "popupItem", item, count);
                var effect = readOnly && EquipmentSets.Contains(item.setId) ? L(item.setId + "SetEffect") : "";
                // A template has no wearer or set progress. Keep the source stat glyph
                // and use the full height available to the read-only information panel.
                bool template=readOnly && string.IsNullOrEmpty(item.instanceId);
                if(template)view.Map.Require<BindingMap>("popupItem").Require<GameText>("set").text=SetName(item.setId);
                EquipmentInfoStyle.LayoutPopup(view.Map, browser, readOnly, effect, readOnly ? StatArt(item.mainStat) : null, comparison);
                EquipmentInfoStyle.FitMailCopy(view.Map.Require<BindingMap>("popupItem"),item,readOnly);
            }

            private string L(string key) => locale.Resolve(EquipmentInventoryBinder.Prefix + key);
            private string F(string key, params object[] args) => GameText.Format(locale, EquipmentInventoryBinder.Prefix + key, args);
            internal Sprite Icon(EquipmentInventoryItem item) => ResolveIcon(browser, Cards, item);

            // item（EquipmentInventoryItem）为装备实例，field（string）为名称或描述键。
            // 返回 string，优先使用邮件分别指定的纯文本，未指定的字段继续查找本地文案。
            private string ItemText(EquipmentInventoryItem item, string field)
            {
                if (item.IsMailGear)
                {
                    var text = field == "name" ? item.displayName : item.displayDescription;
                    if (!string.IsNullOrWhiteSpace(text)) return text;
                }
                string id = Cards ? Cards.TextId(item) : null;
                if (string.IsNullOrEmpty(id)) return null;
                return OptionalMessage("item." + id + "." + field);
            }

            private string OptionalMessage(string suffix)
            {
                string key = EquipmentInventoryBinder.Prefix + suffix;
                try
                {
                    string value = locale.Resolve(key);
                    return value == key || string.IsNullOrWhiteSpace(value) ? null : value;
                }
                catch (KeyNotFoundException) { return null; }
            }

            internal string ItemName(EquipmentInventoryItem item)
            {
                var name = ItemText(item, "name");
                if (name != null) return name;
                if (item.templateId?.StartsWith("training_", StringComparison.Ordinal) == true) return F("title", L(item.slot));
                if (item.templateId?.StartsWith("gm_forge_", StringComparison.Ordinal) == true) return F("forgeTitle", L(item.slot));
                return SetName(item.setId) + L(item.slot);
            }

            internal string ItemDescription(EquipmentInventoryItem item)
            {
                var description = ItemText(item, "description");
                if (description != null) return description;
                // Older training pieces use per-template messages without a catalog text ID.
                var legacy = string.IsNullOrEmpty(item.templateId) ? null : OptionalMessage("description." + item.templateId);
                return legacy ?? F("description.unknown", SetName(item.setId), L(item.slot));
            }

            internal string SetName(string key) => ResolveSetName(locale, key);
            internal string SetProgress(EquipmentInventoryItem item, int count, bool emphasizeName = false)
            {
                string name = SetName(item.setId);
                if (emphasizeName) name = "<b><noparse>" + name + "</noparse></b>";
                int required = EquipmentSets.Pieces(item.setId);
                string progress = "(" + count + "/" + required + ")";
                if (emphasizeName && count >= required) progress = "<color=#9BEF87>" + progress + "</color>";
                return name + " " + progress;
            }
            internal Sprite GradeArt(EquipmentInventoryItem item) => browser.Require<Image>("grade_" + item.grade).sprite;
            internal Sprite SetArt(string id) => ResolveSetIcon(browser, Cards, id);
            internal Sprite SetArt(EquipmentInventoryItem item) => SetArt(item.setId);
            internal Sprite StatArt(EquipmentStatValue stat) => browser.Require<Image>("stat_" + stat.kind.Replace("Pct",string.Empty)).sprite;

            internal void BindSlotArt(EquipmentItemCardBinder card, EquipmentInventoryItem item)
            {
                card.Set(Icon(item), GradeArt(item), SetArt(item), null, null, item.itemLevel, item.enhanceLevel, null);
                if (heroPortrait != null) card.BindWearer(item.equippedHeroId,heroPortrait);
            }

            internal void PaintSlotColumn(SingleSlotEquipment view, string key, EquipmentInventoryItem item, int setCount)
            {
                if (key == "current") view.StyleComparison(browser);
                var map = view.Map.Require<BindingMap>(key);
                map.Require<GameObject>("empty").SetActive(item == null);
                map.Require<GameObject>("detail").SetActive(item != null);
                if (item == null) return;
                PaintInformation(new Information(map), item, setCount);
                if (key != "popupItem")
                {
                    var image=map.Require<Image>("mainIcon");
                    image.sprite = StatArt(item.mainStat);
                    image.enabled = image.sprite;
                }
            }

            // info（Information）为详情列，item（EquipmentInventoryItem）为当前装备，setCount（int）为佩戴者的同套件数。
            // 返回 void，刷新装备详情，在首次布局前也正确解析套装名和激活件数的样式。
            internal void PaintInformation(Information info, EquipmentInventoryItem item, int setCount)
            {
                var map = info.Column;
                BindSlotArt(info.Card, item);
                info.Grade.text = L(item.grade) + L(item.slot);
                info.Grade.color = EquipmentInfoStyle.Grade(item.grade);
                map.Require<GameText>("name").text = ItemName(item);
                map.Require<GameText>("description").text = ItemDescription(item);
                info.Main.Set(L(item.mainStat.kind), EquipmentInventoryBinder.StatValue(item.mainStat));
                for (int i = 0; i < info.Subs.Length; ++i)
                {
                    var stat = item.substats?.ElementAtOrDefault(i);
                    info.Subs[i].Root.SetActive(stat != null);
                    if (stat != null) info.Subs[i].Row.Set(L(stat.kind), EquipmentInventoryBinder.StatValue(stat));
                }
                info.Score.Set(
                    locale.Resolve("home.hero_inventory.sort_equipment_score"), EquipmentInventoryBinder.ItemScore(item).ToString(System.Globalization.CultureInfo.InvariantCulture));
                var emblem = map.Require<Image>("setIcon");
                emblem.sprite = SetArt(item);
                emblem.enabled = emblem.sprite;
                var set = map.Require<GameText>("set");
                set.richText = true;
                set.text = SetProgress(item, setCount, emphasizeName: true);
            }
        }

        internal void ShowList(EquipmentInventorySnapshot snapshot, string slot, string hero, string selectedId,
            Action<string> choose)
        {
            if (listVersion != (snapshot?.version ?? 0) || listedHero != hero || listedSlot != slot)
            {
                bool sameSlot = listedHero == hero && listedSlot == slot;
                float position = sameSlot ? view.Candidates.verticalNormalizedPosition : 1;
                ClearList();
                listedHero = hero;
                listedSlot = slot;
                listVersion = snapshot?.version ?? 0;
                var candidates = (snapshot?.items ?? Array.Empty<EquipmentInventoryItem>())
                    .Where(item => item.slot == slot && item.equippedHeroId != hero)
                    .OrderByDescending(item => item.enhanceLevel).ThenByDescending(item => item.itemLevel)
                    .ThenBy(item => item.instanceId, StringComparer.Ordinal).ToArray();
                view.Map.Require<GameText>("capacity").text = snapshot == null ? "" : snapshot.used + "/" + snapshot.capacity;
                foreach (var item in candidates)
                {
                    var row = Object.Instantiate(view.Row, view.Candidates.content, false);
                    instances.Add(row);
                    row.name = global::AstralOath.Client.Core.NodeLabel.Format(item.instanceId);
                    var map = row.GetComponent<BindingMap>();
                    var card = new EquipmentItemCardBinder(map.Require<BindingMap>("card"));
                    card.Select.KeepBrightnessWhenDisabled = true;
                    bindCard(card, item);
                    var icon = map.Require<Image>("statIcon");
                    icon.sprite = statArt(item.mainStat);
                    icon.enabled = icon.sprite;
                    map.Require<GameText>("stat").text = statValue(item.mainStat);
                    map.Require<GameText>("name").text = itemName(item);
                    map.Require<GameButton>("select").onClick.AddListener(() => choose(item.instanceId));
                    outlines.Add(item.instanceId, map.Require<Image>("highlight"));
                    row.SetActive(true);
                }
                LayoutRebuilder.ForceRebuildLayoutImmediate(view.Candidates.content);
                view.Candidates.verticalNormalizedPosition = position;
            }
            foreach (var line in outlines) line.Value.enabled = line.Key == selectedId;
        }

        internal void ClearList()
        {
            foreach (var row in instances)
            {
                if (!row) continue;
                row.SetActive(false);
                Object.Destroy(row);
            }
            instances.Clear();
            outlines.Clear();
            listVersion = -1;
            listedHero = listedSlot = null;
        }
    }
}
