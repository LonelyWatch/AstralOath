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

        // Use an independent clone of the embedded SingleSlotEquipment; the live inventory keeps its own selection.
        public static void ShowPreview(BindingMap instance, BindingMap browser, ILocaleService locale,
            EquipmentInventoryItem item, GearCardArt catalog = null)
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
            details.PaintPopup(view, item, 0);
            view.Popup.SetActive(true);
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

            internal void PaintPopup(SingleSlotEquipment view, EquipmentInventoryItem item, int count)
            {
                view.Map.Require<Image>("popupPlate").sprite = view.Map.Require<Image>("popup_" + item.grade).sprite;
                PaintSlotColumn(view, "popupItem", item, count);
                EquipmentInfoStyle.LayoutPopup(view.Map, browser);
            }

            private string L(string key) => locale.Resolve(EquipmentInventoryBinder.Prefix + key);
            private string F(string key, params object[] args) => GameText.Format(locale, EquipmentInventoryBinder.Prefix + key, args);
            internal Sprite Icon(EquipmentInventoryItem item) => ResolveIcon(browser, Cards, item);

            private string ItemText(EquipmentInventoryItem item, string field)
            {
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
                var map = view.Map.Require<BindingMap>(key);
                map.Require<GameObject>("empty").SetActive(item == null);
                map.Require<GameObject>("detail").SetActive(item != null);
                if (item == null) return;
                BindSlotArt(new EquipmentItemCardBinder(map.Require<BindingMap>("card")),item);
                var grade = map.Require<GameText>("grade");
                grade.text = L(item.grade) + L(item.slot);
                grade.color = EquipmentInfoStyle.Grade(item.grade);
                map.Require<GameText>("name").text = ItemName(item);
                map.Require<GameText>("description").text = ItemDescription(item);
                if (key != "popupItem")
                {
                    var image=map.Require<Image>("mainIcon");
                    image.sprite = StatArt(item.mainStat);
                    image.enabled = image.sprite;
                }
                new EquipmentStatRowBinder(map.Require<BindingMap>("main")).Set(L(item.mainStat.kind),EquipmentInventoryBinder.StatValue(item.mainStat));
                for (int i=0; i<4; ++i)
                {
                    var row = map.Require<BindingMap>("sub"+i);
                    bool hasStat = i < item.substats.Length;
                    row.gameObject.SetActive(hasStat);
                    if (hasStat) new EquipmentStatRowBinder(row).Set(L(item.substats[i].kind),EquipmentInventoryBinder.StatValue(item.substats[i]));
                }
                new EquipmentStatRowBinder(map.Require<BindingMap>("score")).Set(
                    locale.Resolve("home.hero_inventory.sort_equipment_score"), EquipmentInventoryBinder.ItemScore(item).ToString(System.Globalization.CultureInfo.InvariantCulture));
                var emblem = map.Require<Image>("setIcon");
                emblem.sprite = SetArt(item);
                emblem.enabled = emblem.sprite;
                map.Require<GameText>("set").text = SetProgress(item, setCount, emphasizeName: true);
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
                view.Map.Require<GameText>("capacity").text = snapshot == null ? "" : candidates.Length + " / " + snapshot.capacity;
                foreach (var item in candidates)
                {
                    var row = Object.Instantiate(view.Row, view.Candidates.content, false);
                    instances.Add(row);
                    row.name = global::AstralOath.Client.Core.NodeLabel.Format(item.instanceId);
                    var map = row.GetComponent<BindingMap>();
                    bindCard(new EquipmentItemCardBinder(map.Require<BindingMap>("card")), item);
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
