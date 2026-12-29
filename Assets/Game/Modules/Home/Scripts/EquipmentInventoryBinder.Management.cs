using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    internal sealed partial class EquipmentInventoryBinder
    {
        private static readonly string[] PanelKeys =
        {
            "attack", "defense", "health", "speed", "critChanceBp", "critDamageBp", "effectivenessBp", "resistanceBp"
        };
        private bool Managing => picker && slotName == null;
        // The active card drives the detail panel. The six choices outlive filters and the confirmation.
        private readonly EquipmentInventoryItem[] pendingGear = new EquipmentInventoryItem[Slots.Length];
        private EquipmentInventoryItem[] quotedGear;
        private string draftHero;
        private LoadoutPanel loadoutPanel;

        private void BindLoadoutPanel(BindingScope scope)
        {
            loadoutPanel = new LoadoutPanel(ui,page.Require<RectTransform>("rosterHeaderComposition"),scope,singleView.Map.Require<GameButton>("candidateEnhance"),
                PanelKeys,L("combatPower"),L("manageRecommend"),L("enhance"),
                page.Require<BindingMap>("growth").Require<Image>("dualAttackArt").sprite,
                locale.Resolve("home.hero_inventory.stat.dualAttack"));
            Get<GameText>("managePrompt").Bind(locale,scope,Prefix + "manageSelect");
            loadoutPanel.Enhance.BindForWindow(scope, () =>
            {
                if (requestId == null && CanUpgrade(selected))
                    OpenEquipmentEnhancement(selected);
            });
            loadoutPanel.Recommend.BindForWindow(scope,RecommendFreeGear);
            scope.Add(() => loadoutPanel = null);
        }

        internal Func<string, HomeHeroArt.Hero> RecommendationProfile { get; set; }
        private (EquipmentInventorySnapshot inventory, string hero, string template, int level, int stars,
            int awakenings, int attack, int health) planKey;
        private readonly EquipmentInventoryItem[] planPins = new EquipmentInventoryItem[Slots.Length];
        private EquipmentInventoryItem[] plan;

        // hero（HeroInventoryItem）是当前英雄，pins 是按部位排列的手选装备数组，可为空。
        // 返回建议替换的空闲装备数组。相同库存、英雄、神器和手选条件复用同一结果，切换筛选时不重复搜索。
        private EquipmentInventoryItem[] Recommend(HeroInventoryItem hero, EquipmentInventoryItem[] pins)
        {
            if (loadFailed || snapshot == null || string.IsNullOrEmpty(hero?.instanceId))
                return Array.Empty<EquipmentInventoryItem>();
            var artifact = artifactStats(hero.instanceId);
            var key = (snapshot, hero.instanceId, hero.templateId, hero.level, hero.stars,
                hero.awakenings, artifact.attack, artifact.health);
            bool reuse = plan != null && planKey == key;
            for (int i = 0; reuse && i < Slots.Length; i++) reuse = planPins[i] == pins?[i];
            if (reuse) return plan;
            loadouts.TryGetValue(hero.instanceId, out var worn);
            plan = GearAdvisor.Recommend(baseStats(hero), RecommendationProfile?.Invoke(hero.templateId),
                artifact.attack, artifact.health, Items, worn, pins);
            planKey = key;
            for (int i = 0; i < Slots.Length; i++) planPins[i] = pins?[i];
            return plan;
        }

        // 无参数、无返回值。只填充管理页草稿，保留手选部位，等待玩家确认后才会实装。
        private void RecommendFreeGear()
        {
            if (busy || requestId != null || !Managing) return;
            var hero = currentHero();
            var proposed = Recommend(hero, pendingGear);
            if (proposed.Length == 0) return;
            foreach (var item in proposed) pendingGear[Array.IndexOf(Slots, item.slot)] = item;
            draftHero = hero.instanceId;
            RestoreDraft();
            PaintDetail();
        }

        private void ResetDraft()
        {
            Array.Clear(pendingGear, 0, pendingGear.Length);
            selected = null;
            draftHero = null;
        }

        private void ChooseForSlot(EquipmentInventoryItem item)
        {
            if (item == null || requestId != null) return;
            string hero = currentHero()?.instanceId;
            if (hero == null) return;
            if (hero != draftHero) ResetDraft();
            draftHero = hero;
            int index = Array.IndexOf(Slots, item.slot);
            if (index < 0) return;
            // Choosing the worn piece or tapping a selected card reverts just this slot.
            selected = pendingGear[index] = item.equippedHeroId == hero ||
                pendingGear[index]?.instanceId == item.instanceId ? null : item;
        }

        private void RestoreDraft()
        {
            if (draftHero != currentHero()?.instanceId) ResetDraft();
            for (int i = 0; i < pendingGear.Length; i++)
            {
                var previous = pendingGear[i];
                if (previous == null) continue;
                pendingGear[i] = Items.FirstOrDefault(item => item.instanceId == previous.instanceId &&
                    item.slot == Slots[i] && item.equippedHeroId == previous.equippedHeroId);
            }
            selected = pendingGear.FirstOrDefault(item => item != null && item.slot == filter);
        }

        private EquipmentInventoryItem[] ProposedGear(EquipmentInventoryItem[] current)
        {
            var preview = (EquipmentInventoryItem[])current.Clone();
            for (int i=0; i<preview.Length; i++)
                if (pendingGear[i] != null) preview[i] = pendingGear[i];
            return preview;
        }

        private string managementSet;
        private GameButton setBackdrop;
        private RosterSetChoices setChoices;
        private bool managementSortByScore;
        private static string PanelValue(int index, int value) => index < 4 ? Num(value) :
            (value / 100m).ToString("0.0#",System.Globalization.CultureInfo.InvariantCulture) + "%";

        // source 与 copy（RectTransform）分别为套装菜单的原节点与副本。返回 void，保留外部布局驱动的几何信息。
        private static void CopySetMenuLayout(RectTransform source, RectTransform copy)
        {
            // Instantiate 会丢失上层 RosterPanelLayout 驱动的矩形。滚动区内的行仍由副本自己的布局计算。
            copy.anchorMin = source.anchorMin;
            copy.anchorMax = source.anchorMax;
            copy.sizeDelta = source.sizeDelta;
            copy.anchoredPosition = source.anchoredPosition;
            if (source.TryGetComponent<ScrollRect>(out _)) return;
            for (int i = 0; i < source.childCount; ++i)
                if (source.GetChild(i) is RectTransform child && copy.GetChild(i) is RectTransform target)
                    CopySetMenuLayout(child, target);
        }

        // owner（BindingScope）管理选择列表与事件寿命。返回 void，切换当前装备管理页的套装菜单。
        private void ToggleManagementSets(BindingScope owner)
        {
            if (busy || CloseManagementFilter()) return;
            if (!setBackdrop)
            {
                // Clone the scrollable two-column selector, leaving the roster's selection untouched.
                var parent = Get<GameObject>("manageStatMenu").transform.parent;
                setBackdrop = UnityEngine.Object.Instantiate(Get<GameButton>("manageStatBackdrop"), parent, false);
                setBackdrop.gameObject.SetActive(false);
                setBackdrop.KeepBrightnessOnPress = true;
                setBackdrop.onClick.AddListener(() => CloseManagementFilter());
                owner.Add(() =>
                {
                    if (setBackdrop) UnityEngine.Object.Destroy(setBackdrop.gameObject);
                    setBackdrop = null;
                    setChoices = null;
                });
                var filters = page.Require<BindingMap>("rosterTools").Require<GameObject>("filters").GetComponent<BindingMap>();
                // 直接进装备管理时英雄筛选面板尚未激活。先让原布局计算弹窗和视口，再复制独立列表。
                filters.Require<RectTransform>("panel").GetComponent<RosterPanelLayout>().SetLayoutHorizontal();
                var source = filters.Require<GameObject>("sets");
                var list = UnityEngine.Object.Instantiate(source, setBackdrop.transform, false);
                var rect = (RectTransform)list.transform;
                CopySetMenuLayout((RectTransform)source.transform, rect);
                rect.anchorMin = rect.anchorMax = new Vector2(.91f, .455f);
                rect.pivot = new Vector2(1, .5f);
                rect.anchoredPosition = Vector2.zero;
                if (list.TryGetComponent<CanvasGroup>(out var group))
                {
                    group.alpha = 1;
                    group.interactable = group.blocksRaycasts = true;
                }
                list.SetActive(true);
                setChoices = new RosterSetChoices(list, owner, locale, EquipmentSets.Ids, slotDetails.SetArt, set =>
                {
                    if (busy) return;
                    managementSet = set;
                    CloseManagementFilter();
                    Refresh();
                });
            }
            setChoices.Draw(id => id == managementSet);
            _ = panels.SetVisibleAsync(setBackdrop.gameObject, true);
        }

        private void ToggleManagementSort()
        {
            if (busy) return;
            managementSortByScore = !managementSortByScore;
            Refresh();
        }

        // candidates（IEnumerable<EquipmentInventoryItem>）为当前部位候选。返回同类型的筛选结果，装备等级相同时优先高分装备。
        private IEnumerable<EquipmentInventoryItem> ManagementCandidates(IEnumerable<EquipmentInventoryItem> candidates)
        {
            var set = managementSet;
            Get<GameText>("manageSetFilterLabel").text = set == null ? L("manageAllSets") : SetName(set);
            var symbol = Get<Image>("manageSetFilterSymbol");
            symbol.sprite = set == null ? Get<Image>("manageFilterAllArt").sprite : slotDetails.SetArt(set);
            symbol.enabled = symbol.sprite;
            Get<GameText>("manageSortLabel").text = managementSortByScore ? L("manageScoreSort") : L("sortItemLevel");
            if (set != null) candidates = candidates.Where(item => item.setId == set);
            var ordered = managementSortByScore
                ? candidates.OrderByDescending(ItemScore).ThenByDescending(item => item.itemLevel)
                : candidates.OrderByDescending(item => item.itemLevel).ThenByDescending(ItemScore);
            return FilterManagementCandidates(ordered.ThenByDescending(item => item.enhanceLevel).ThenBy(item => item.instanceId, StringComparer.Ordinal));
        }

        private void PaintManagementQuote(int[] before, int[] after, List<string> notes)
        {
            Get<GameText>("manageSummary").text = quotedGear.Length == 1 ? L("manageChangeSummary") :
                F("manageBatch",quotedGear.Length,string.Join("、",quotedGear.Select(item => L(item.slot))));
            Get<GameText>("manageQuoteBeforeTitle").text = L("combatPower");
            Get<GameText>("manageQuoteAfterTitle").text = L("combatPower");
            bool known = TryCombatPowerQuote(targetId,before, after, out int current, out int proposed);
            Get<GameText>("manageQuoteBefore").text = known ? CombatPowerNumber(current) : "—";
            Get<GameText>("manageQuoteAfter").text = known ? CombatPowerNumber(proposed) : "—";
            int delta = proposed - current;
            var change = Get<GameText>("manageQuoteDelta");
            change.text = known ? CombatPowerNumber(Math.Abs(delta)) : "—";
            var color = delta < 0 ? new Color32(56,148,240,255) : new Color32(255,120,0,255);
            change.color = known && delta != 0 ? color : Color.white;
            var direction = Get<Image>("manageQuoteDirection");
            direction.enabled = known;
            direction.color = color;
            var arrow = Get<Image>("manageQuoteDeltaArrow");
            arrow.enabled = known && delta != 0;
            arrow.color = color;
            arrow.rectTransform.localEulerAngles = new Vector3(0,0,delta < 0 ? 180f : 0f);
            Get<GameText>("manageChange").text = string.Join("\n",notes);
        }

        private int[] PanelValues(string hero, BattleStats plain, EquipmentPiece[] pieces)
        {
            var artifact = artifactStats(hero);
            var owner = heroes().FirstOrDefault(x=>x.instanceId==hero);
            var focus = owner?.imprintSelf==true
                ? OwnedHeroStats.Focus(RecommendationProfile?.Invoke(owner.templateId),true,owner.imprintRank) : null;
            var values = OwnedHeroStats.Equipped(plain,pieces,artifact.attack,artifact.health,focus);
            return new[] { values.Attack, values.Defense, values.MaxHealth,
                values.Speed, values.CritChanceBp, values.CritDamageBp, values.EffectivenessBp, values.EffectResistanceBp };
        }

        // The loadout shows permanent gear stats. Battle-only ally and artifact procs are excluded.
        private static int DualChance(EquipmentPiece[] gear)
        {
            var sets = EquipmentStatCalculator.ActiveSets(gear);
            return BattleSkillResolver.DefaultRandomDualChanceBp + (sets.TryGetValue("unity",out int count) ? count * 800 : 0);
        }

        private void PaintPower(string heroId,int[] before,int[] after)
        {
            var panel = loadoutPanel;
            bool known = TryCombatPowerQuote(heroId,before,after,out int current,out int proposed);
            panel.Current.text = known ? CombatPowerNumber(current) : "—";
            panel.Proposed.text = known ? CombatPowerNumber(proposed) : "—";
            int delta = proposed - current;
            panel.Difference.text = delta == 0 ? "" : CombatPowerNumber(Math.Abs(delta));
            panel.Direction.enabled = known;
            panel.Direction.color = panel.Difference.color = PaintArrow(panel.PowerArrow,delta);
        }

        private static Color32 PaintArrow(Image arrow,int delta)
        {
            var tint = delta < 0 ? new Color32(56,148,240,255) : new Color32(255,149,41,255);
            arrow.enabled = delta != 0;
            arrow.color = tint;
            arrow.rectTransform.localEulerAngles = new Vector3(0,0,delta < 0 ? 180f : 0f);
            return tint;
        }

        // 无参数、无返回值。按当前英雄和手选方案刷新管理页与推荐按钮。
        private void PaintManager()
        {
            var hero = currentHero();
            bool choosing = pendingGear.Any(item => item != null);
            loadoutPanel.Element.sprite = page.Require<Image>("detailElement").sprite;
            loadoutPanel.Element.enabled = loadoutPanel.Element.sprite;
            loadoutPanel.Role.sprite = page.Require<Image>("detailRole").sprite;
            loadoutPanel.Role.enabled = loadoutPanel.Role.sprite;
            loadoutPanel.Part.sprite = Get<GameButton>("filter_" + filter).transform.Find("Slot").GetComponent<Image>().sprite;
            PaintUpgrade(loadoutPanel.Enhance,selected);
            loadoutPanel.Enhance.interactable = CanUpgrade(selected) && !loadFailed;
            loadoutPanel.Recommend.interactable = Recommend(hero, pendingGear).Length > 0;
            var apply = Get<GameButton>("apply");
            apply.interactable = choosing && hero?.instanceId == draftHero && !loadFailed;
            apply.targetGraphic.color = apply.interactable ? Color.white : new Color(.46f,.46f,.46f,1f);
            Get<GameText>("applyLabel").color = apply.interactable ? Color.white : new Color32(139,150,159,255);
            var reset = Get<GameButton>("manageReset");
            reset.interactable = choosing;
            ((Image)reset.targetGraphic).sprite = Get<Image>(choosing ? "manageFilterWhiteArt" : "manageFilterBlackArt").sprite;
            Get<Image>("manageResetIcon").color = choosing ? Color.black : new Color32(255,255,255,76);
            Get<GameObject>("manageCurrentGroup").SetActive(selected == null);
            Get<GameText>("managePrompt").gameObject.SetActive(!choosing);
            Get<GameText>("manageHeroName").text = hero == null ? "" : heroName(hero.instanceId);
            for (int i = 0; i < 6; i++)
                HeroGradeStars.Paint(Get<Image>("manageHeroStar" + i), i, hero?.stars ?? 0, hero?.awakenings ?? 0, gradeGold, gradeAwakened);
            var portrait = Get<Image>("manageHeroIcon");
            heroPortrait(portrait,hero?.instanceId);
            if (hero == null) return;

            var current = loadouts.TryGetValue(hero.instanceId,out var worn) ? worn : new EquipmentInventoryItem[Slots.Length];
            var preview = ProposedGear(current);
            var plain = baseStats(hero);
            var currentPieces = current.Where(item => item != null).Select(item => item.ToPiece()).ToArray();
            var previewPieces = preview.Where(item => item != null).Select(item => item.ToPiece()).ToArray();
            var original = plain == null ? null : PanelValues(hero.instanceId,plain,currentPieces);
            var proposed = plain == null ? null : PanelValues(hero.instanceId,plain,previewPieces);
            PaintPower(hero.instanceId,original,proposed);
            int currentDual = DualChance(currentPieces), nextDual = DualChance(previewPieces);
            loadoutPanel.CurrentDual.text = PanelValue(8,currentDual);
            loadoutPanel.ProposedDual.transform.parent.gameObject.SetActive(choosing);
            loadoutPanel.ProposedDual.text = PanelValue(8,nextDual);
            int change = choosing ? nextDual - currentDual : 0;
            loadoutPanel.DualDelta.text = change == 0 ? "" : PanelValue(8,Math.Abs(change));
            loadoutPanel.DualDelta.color = PaintArrow(loadoutPanel.DualArrow,change);
            PaintLoadout("manageCurrent",current,currentPieces,original,null);
            PaintLoadout("managePreview",preview,previewPieces,proposed,original,choosing);
            if (selected == null) return;

            BindSlotArt(new EquipmentItemCardBinder(Get<BindingMap>("manageThumbnail")),selected);
            Get<Image>("manageDetailPlate").sprite = Get<Image>("manageDetail_" + selected.grade).sprite;
            Get<Image>("manageMainStatIcon").sprite = StatArt(selected.mainStat);
            Get<Image>("manageMainStatIcon").enabled = true;
            Get<GameText>("name").text = ItemName(selected);
            Get<GameText>("manageDescription").text = ItemDescription(selected);
            PaintEquipmentScore("manageScore",selected);
            Get<GameText>("quality").text = L(selected.grade) + L(selected.slot);
            Get<GameText>("quality").color = EquipmentInfoStyle.Grade(selected.grade);
            loadoutPanel.FitCaption(ui);
            Get<GameText>("wearer").text = string.IsNullOrEmpty(selected.equippedHeroId) ? L("manageUnworn") : F("owner",heroName(selected.equippedHeroId));
            int proposedSetCount = preview.Count(item => item?.setId == selected.setId);
            Get<GameText>("manageSet").text = slotDetails.SetProgress(selected, proposedSetCount);
            var effect = Get<GameText>("manageSetEffect");
            effect.enableAutoSizing = true;
            effect.fontSizeMax = 25;
            effect.fontSizeMin = 14;
            effect.text = L(selected.setId + "SetEffect");
            var setIcon = Get<Image>("manageSetIcon");
            setIcon.sprite = SetArt(selected);
            setIcon.enabled = setIcon.sprite;
            for (int i = 0; i < 5; ++i)
            {
                var row = Get<BindingMap>("manageItemStat"+i);
                var stat = i == 0 ? selected.mainStat : selected.substats.ElementAtOrDefault(i-1);
                row.gameObject.SetActive(stat != null);
                if (stat != null) new EquipmentStatRowBinder(row).Set(L(stat.kind),StatValue(stat));
            }
        }

        private void PaintLoadout(string group, EquipmentInventoryItem[] gear, EquipmentPiece[] pieces, int[] values, int[] baseline, bool showValues = true)
        {
            var targets = group == "managePreview" ? managerPreview : managerCurrent;
            for (int i = 0; i < targets.Length; ++i)
            {
                // The editor authors these slots before the Canvas has a measurable width.
                // Activate width-driven layout only after the page is on its runtime Canvas.
                Get<BindingMap>(group + "_" + Slots[i]).GetComponent<AspectRatioFitter>().enabled = true;
                PaintWornSlot(targets[i], gear[i]);
                bool unchanged = group == "managePreview" && pendingGear[i] == null;
                targets[i].Root.GetComponent<CanvasGroup>().alpha = unchanged ? (gear[i] == null ? .65f : .45f) : 1f;
            }
            for (int i = 0; i < PanelKeys.Length; ++i)
            {
                var map = Get<BindingMap>(group + "_" + PanelKeys[i]);
                map.gameObject.SetActive(values != null && showValues);
                if (group == "managePreview")
                {
                    var change = Get<GameText>("manageDelta_" + PanelKeys[i]);
                    change.gameObject.SetActive(showValues);
                    int delta = values == null || baseline == null ? 0 : values[i]-baseline[i];
                    change.text = delta == 0 ? "" : PanelValue(i,Math.Abs(delta));
                    change.color = PaintArrow(loadoutPanel.StatArrows[i],showValues ? delta : 0);
                }
                if (values != null) new EquipmentStatRowBinder(map).Set(L(PanelKeys[i]),PanelValue(i,values[i]));
            }
            var sets = EquipmentStatCalculator.ActiveSets(pieces);
            Get<GameText>(group + "Set").text = values == null ? "" : sets.Count == 0 ?
                locale.Resolve("home.hero_inventory.roster_no_set") :
                string.Join("  ",sets.Select(pair => F("setCount",SetName(pair.Key),pair.Value)));
        }
    }
}
