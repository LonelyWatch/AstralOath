using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Home
{
    internal sealed partial class EquipmentInventoryBinder
    {
        internal static readonly string[] Slots = { "weapon", "helmet", "armor", "necklace", "ring", "boots" };
        private static readonly string[] AuthoredSlots = { "weapon", "helm", "armor", "neck", "ring", "boots" };
        internal const string Prefix = "home.gear.";
        private readonly BindingMap page, ui, bagPane;
        private readonly SingleSlotEquipmentBinder.Details slotDetails;
        private readonly Action<Image,string> heroPortrait;
        private readonly Dictionary<string,EquipmentItemCardBinder> itemCards = new Dictionary<string,EquipmentItemCardBinder>();
        private readonly SingleSlotEquipmentBinder.Information bagInformation;
        private readonly ILocaleService locale;
        private readonly EquipmentInventoryApi api;
        private readonly Func<CancellationToken, Task<EquipmentInventorySnapshot>> fetch;
        private readonly Func<CancellationToken, Task<EquipmentInventorySnapshot>> cachedRead;
        private readonly Func<HeroInventoryItem[]> heroes;
        private readonly Func<HeroInventoryItem> currentHero;
        private readonly Func<string,string> heroName;
        private readonly Func<HeroInventoryItem,BattleStats> baseStats;
        private readonly Func<string,(int attack,int health)> artifactStats;
        private readonly Action changed;
        private readonly WornSlot[] slots;
        private readonly WornSlot[] managerCurrent, managerPreview;
        private GameButton equipAll, removeAll;
        private readonly Dictionary<string,EquipmentInventoryItem[]> loadouts = new Dictionary<string,EquipmentInventoryItem[]>();
        private readonly List<GameObject> cards = new List<GameObject>(), targets = new List<GameObject>();
        private EquipmentInventorySnapshot snapshot;
        private EquipmentInventoryItem selected;
        private string filter, targetId, action, requestId;
        private EquipmentInventoryItem[] saleItems;
        internal Action<string> ShowNotice { get; set; }
        private long quotedVersion;
        private bool picker, busy, loadFailed;
        private UIPanelBase.Panels panels;
        private BindingMap transferPrompt;
        private BindingScope dialogScope;
        private bool? orderByLevelAscending;
        private EquipmentInventoryItem[] Items => snapshot?.items ?? Array.Empty<EquipmentInventoryItem>();
        private string L(string key) => locale.Resolve(Prefix + key);
        private string F(string key, params object[] args) => GameText.Format(locale, Prefix + key, args);
        private T Get<T>(string key) where T : Object => ui.Require<T>(key);
        private BindingMap Pane => picker ? ui : bagPane;

        private readonly Sprite gradeGold, gradeAwakened;

        internal EquipmentInventoryBinder(BindingMap page, ILocaleService locale, EquipmentInventoryApi api,
            Func<CancellationToken,Task<EquipmentInventorySnapshot>> fetch, Func<HeroInventoryItem[]> heroes,
            Func<HeroInventoryItem> currentHero, Func<string,string> heroName, Func<HeroInventoryItem,BattleStats> baseStats,
            Func<string,(int attack,int health)> artifactStats, Action<Image,string> heroPortrait, Action changed, Sprite gradeGold, Sprite gradeAwakened)
        {
            this.page = page;
            this.locale = locale;
            this.api = api;
            cachedRead = fetch;
            this.fetch = fetch ?? api.FetchAsync;
            this.heroes = heroes;
            this.currentHero = currentHero;
            this.heroName = heroName;
            this.baseStats = baseStats;
            this.artifactStats = artifactStats;
            this.heroPortrait = heroPortrait;
            this.changed = changed;
            this.gradeGold = gradeGold;
            this.gradeAwakened = gradeAwakened;
            ui = page.Require<BindingMap>("gearBrowser");
            slotDetails = new SingleSlotEquipmentBinder.Details(ui, locale, heroPortrait);
            bagPane = Get<BindingMap>("bagPane");
            bagInformation = new SingleSlotEquipmentBinder.Information(bagPane, ui);
            slots = AuthoredSlots.Select(key => new WornSlot(page.Require<BindingMap>("equipmentSlot_" + key))).ToArray();
            managerCurrent = Slots.Select(key => new WornSlot(Get<BindingMap>("manageCurrent_" + key))).ToArray();
            managerPreview = Slots.Select(key => new WornSlot(Get<BindingMap>("managePreview_" + key))).ToArray();
        }

        internal void ConfigureGearCards(GearCardArt catalog) => slotDetails.Cards = catalog;

        // scope（BindingScope）统一管理英雄快捷按钮、装备页监听和异步取消，返回 void。
        internal void Bind(BindingScope scope)
        {
            panels = new UIPanelBase.Panels(scope.Token);
            dialogScope = scope;
            void Listen(GameButton button, UnityAction handler)
            {
                button.onClick.AddListener(handler);
                scope.Add(() => { if (button) button.onClick.RemoveListener(handler); });
            }
            foreach (string slot in Slots)
            {
                Listen(page.Require<GameButton>("gearOpen_" + slot), () => Show(true,slot));
                Listen(Get<GameButton>("manageCurrentSelect_" + slot), () => Filter(slot));
                Listen(Get<GameButton>("managePreviewSelect_" + slot), () => Filter(slot));
            }
            foreach (var pane in new[] { ui, bagPane })
            {
                foreach (string slot in Slots) Listen(pane.Require<GameButton>("filter_" + slot), () => Filter(slot));
                Listen(pane.Require<GameButton>("apply"), () => Prepare("equip"));
                Listen(pane.Require<GameButton>("retry"), () => { if (!busy) _ = RetryAsync(scope.Token); });
            }
            Listen(bagPane.Require<GameButton>("filter_all"), () => Filter(null));
            Listen(bagPane.Require<GameButton>("delete"), () => Prepare("sell"));
            bagPane.Require<GameText>("wearer").gameObject.SetActive(false);
            Listen(bagPane.Require<GameButton>("remove"), () => Prepare("unequip"));
            Listen(Get<GameButton>("manageReset"), () => { if (!busy && requestId == null) { ResetDraft(); PaintDetail(); } });
            Listen(Get<GameButton>("manageSetFilter"), () => ToggleManagementSets(scope));
            Listen(Get<GameButton>("manageSort"), ToggleManagementSort);
            Listen(Get<GameButton>("manageCancel"), CloseDialog);
            Listen(Get<GameButton>("manageConfirm"), () => { if (!busy && targetId != null) _ = SubmitAsync(scope.Token); });
            Listen(page.Require<GameButton>("gearManage"), () => Show(true,null));
            var detail = page.Require<RectTransform>("rosterDetail");
            equipAll = detail.Find(NodeLabel.Path("roster_auto_equip")).GetComponent<BindingMap>().Require<GameButton>("button");
            removeAll = detail.Find(NodeLabel.Path("roster_remove_all")).GetComponent<BindingMap>().Require<GameButton>("button");
            equipAll.interactable = removeAll.interactable = false;
            Listen(equipAll, () => _ = QuickGearAsync(false, scope.Token));
            Listen(removeAll, () => _ = QuickGearAsync(true, scope.Token));
            Listen(bagPane.Require<GameButton>("sort"), CycleBagOrder);
            Get<GameButton>("close").FeedbackSound = GameUiFeedback.Sound.PageBack;
            Listen(Get<GameButton>("close"), () => Back());
            Listen(Get<GameButton>("shade"), () => Back());
            Listen(Get<GameButton>("cancel"), CloseDialog);
            Listen(Get<GameButton>("confirm"), () => { if (!busy && targetId != null) _ = SubmitAsync(scope.Token); });
            BindSingleSlot(scope);
            // 两个按钮共用深色底。缓存页的锁按钮可能还显示上一件装备的白底，取不随锁定状态变化的分享按钮。
            unlockedEquipmentPlate = bagPane.Require<GameButton>("share").GetComponent<Image>().sprite;
            BindEquipmentLock(scope, bagPane, () => selected);
            BindEquipmentLock(scope, singleView.Map.Require<BindingMap>("popupItem"), WornSlotItem);
            BindEquipmentEnhancement(scope);
            BindEquipmentReview(scope);
            BindManagementFilters(scope);
            BindLoadoutPanel(scope);
            EquipmentInfoStyle.BindInk(ui,scope);
            api.RemoteInventoryChanged += OnRemoteInventory;
            scope.Add(() =>
            {
                api.RemoteInventoryChanged -= OnRemoteInventory;
                if (transferPrompt) Object.Destroy(transferPrompt.gameObject);
                transferPrompt = null;
                bagCardScope?.Dispose();
                if (bagTools) Object.Destroy(bagTools.gameObject);
                if (emptySale) Object.Destroy(emptySale.gameObject);
                dialogScope = null;
                ReleaseQuote();
                plan = null;
                planKey = default;
                Array.Clear(planPins, 0, planPins.Length);
                Clear(cards);
                itemCards.Clear();
                Clear(targets);
                if (ui) ui.gameObject.SetActive(false);
                busy = false;
            });
        }

        private void OnRemoteInventory(EquipmentInventorySnapshot incoming)
        {
            if (snapshot != null && incoming.version <= snapshot.version) return;
            AcceptSnapshot(incoming);
            CloseEquipmentEnhancement();
            CloseEquipmentReview();
            loadFailed = false;
            changed();
            if (busy || !ui.gameObject.activeInHierarchy) return;
            bool staleQuote = panels.IsOpen(Get<GameObject>("dialog"));
            if (staleQuote) CloseDialog();
            if (staleQuote && Managing) ResetDraft();
            Refresh();
            if (staleQuote) SetEquipmentStatus(L("conflict"));
        }

        internal async Task LoadAsync(EquipmentInventorySnapshot initial, CancellationToken token)
        {
            try
            {
                var fresh = initial ?? await fetch(token);
                token.ThrowIfCancellationRequested();
                AcceptSnapshot(fresh);
                loadFailed = false;
                changed();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (token.IsCancellationRequested) return;
                loadFailed = true;
                Debug.LogWarning("Unable to load equipment inventory: " + error.GetType().Name);
            }
        }

        // token（CancellationToken）绑定当前页面。返回 Task，重试读取后恢复可用的快捷操作。
        private async Task RetryAsync(CancellationToken token)
        {
            busy = true;
            Pane.Require<GameButton>("retry").interactable = false;
            await LoadAsync(null,token);
            if (token.IsCancellationRequested) return;
            busy = false;
            Pane.Require<GameButton>("retry").interactable = true;
            PaintQuickActions();
            Refresh();
        }

        internal sealed class WornSlot
        {
            internal readonly EquipmentItemCardBinder Card;
            internal readonly GameObject Root;
            internal readonly Image Placeholder;

            internal WornSlot(BindingMap slot)
            {
                var card = slot.Require<BindingMap>("wornCard");
                Card = new EquipmentItemCardBinder(card);
                Root = card.gameObject;
                Placeholder = slot.Require<Image>("placeholder");
            }
        }

        internal void PaintWornSlots(WornSlot[] targets, string hero)
        {
            loadouts.TryGetValue(hero ?? string.Empty, out var worn);
            for (int i = 0; i < targets.Length; ++i)
                PaintWornSlot(targets[i], worn?[i]);
        }

        private void PaintWornSlot(WornSlot target, EquipmentInventoryItem item)
        {
            target.Placeholder.enabled = item == null && target.Placeholder.sprite;
            if (item == null)
                target.Card.Set(null, null, null, null, null, 0, 0, null);
            else
                target.Card.Set(Icon(item), GradeArt(item), SetArt(item), StatArt(item.mainStat), null,
                    item.itemLevel, item.enhanceLevel, StatValue(item.mainStat));
            target.Root.SetActive(item != null);
        }

        private void AcceptSnapshot(EquipmentInventorySnapshot fresh)
        {
            if (snapshot != null && snapshot.version > fresh.version) return;
            snapshot = fresh;
            loadouts.Clear();
            foreach (var item in fresh.items)
            {
                if (string.IsNullOrEmpty(item.equippedHeroId)) continue;
                int index = Array.IndexOf(Slots,item.slot);
                if (index < 0) continue;
                if (!loadouts.TryGetValue(item.equippedHeroId,out var slotsForHero))
                    loadouts.Add(item.equippedHeroId,slotsForHero = new EquipmentInventoryItem[Slots.Length]);
                slotsForHero[index] = item;
            }
        }

        internal EquipmentPiece[] Pieces(string hero) =>
            !string.IsNullOrEmpty(hero) && loadouts.TryGetValue(hero,out var loadout)
                ? loadout.Where(item => item != null).Select(item => item.ToPiece()).ToArray()
                : Array.Empty<EquipmentPiece>();

        // hero（string）为当前英雄实例编号。同步六个部位、套装和快捷按钮，返回 void。
        internal void PaintSlots(string hero)
        {
            PaintWornSlots(slots, hero);
            PaintRosterSets(hero);
            PaintQuickActions();
        }

        // 无参数、无返回值。仅在有空闲升级方案或确实有装备可卸下时启用对应按钮。
        private void PaintQuickActions()
        {
            var hero = currentHero();
            bool ready = !busy && !loadFailed && snapshot != null && !string.IsNullOrEmpty(hero?.instanceId);
            equipAll.interactable = ready && Recommend(hero, null).Length > 0;
            removeAll.interactable = ready && loadouts.ContainsKey(hero.instanceId);
        }

        // remove（bool）区分整套解除和配戴，token（CancellationToken）绑定英雄页生命周期。
        // 返回 Task，冻结点击时的英雄和库存版本，成功后用权威快照刷新当前正在查看的英雄。
        private async Task QuickGearAsync(bool remove, CancellationToken token)
        {
            if (busy || requestId != null || ui.gameObject.activeInHierarchy || token.IsCancellationRequested ||
                !(remove ? removeAll : equipAll).IsInteractable()) return;
            var hero = currentHero();
            if (loadFailed || snapshot == null || string.IsNullOrEmpty(hero?.instanceId)) return;
            var changes = remove ? null : Recommend(hero, null);
            if (remove ? !loadouts.ContainsKey(hero.instanceId) : changes.Length == 0) return;
            string id = Guid.NewGuid().ToString("N");
            long version = snapshot.version;
            busy = true;
            PaintQuickActions();
            try
            {
                var response = remove
                    ? await api.ChangeAsync("unequipAll", id, hero.instanceId, null, null, version, token)
                    : await api.ChangeLoadoutAsync(id, hero.instanceId, changes, version, token);
                token.ThrowIfCancellationRequested();
                AcceptSnapshot(response);
                GameUiFeedback.Play(page, remove ? GameUiFeedback.Sound.EquipRemove : EquipCue(changes[0].slot));
                changed();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (token.IsCancellationRequested) return;
                bool conflict = error is EquipmentRequestException reject && reject.Status == HttpStatusCode.Conflict;
                // 超时也可能已经落库，重新读取，不在客户端自行撤销或重放。
                await LoadAsync(null, token);
                if (!token.IsCancellationRequested) ShowNotice?.Invoke(L(conflict && !loadFailed ? "conflict" : "failed"));
            }
            finally
            {
                if (!token.IsCancellationRequested)
                {
                    busy = false;
                    PaintQuickActions();
                }
            }
        }

        // fromHero（bool）区分英雄换装与背包，slot（string）为初始部位，可为空。返回 void，打开对应页面并从首行展示。
        internal void Show(bool fromHero, string slot)
        {
            if (!CanBrowseEquipment) return;
            ResetDraft();
            ResetBagSale();
            loadoutPanel.ShowWallet(false);
            if (TryShowSingleSlot(fromHero,slot)) return;
            picker = fromHero;
            filter = fromHero ? "weapon" : slot;
            managementSet = null;
            ResetManagementFilters();
            managementSortByScore = false;
            selected = null;
            ui.gameObject.SetActive(true);
            Get<GameObject>("pickerSurface").SetActive(picker);
            loadoutPanel.ShowWallet(picker);
            bagPane.gameObject.SetActive(!picker);
            Get<GameButton>("shade").gameObject.SetActive(picker);
            Get<GameButton>("close").gameObject.SetActive(picker);
            CloseDialog();
            Refresh(resetBagScroll:true);
        }

        /// <summary>离开装备页时取消长按、清理勾选并关闭子窗口。无参数，返回 void。</summary>
        internal void Hide()
        {
            // 单件操作遭拒时只在本页保留原幂等号供重试，返回英雄页后不能拦截下一次操作。
            if (!busy) ReleaseQuote();
            ResetBagSale();
            bagCardScope?.Dispose();
            bagCardScope = null;
            loadoutPanel?.ShowWallet(false);
            ResetDraft();
            CloseEquipmentReview();
            CloseEquipmentEnhancement();
            ResetSingleSlot();
            ui.gameObject.SetActive(false);
        }
        internal bool Back()
        {
            if (CloseEquipmentReview()) return true;
            if (activeReforge != null) { activeReforge.Back(); return true; }
            if (CloseEquipmentEnhancement()) return true;
            if (!ui.gameObject.activeInHierarchy) return false;
            if (panels.IsOpen(Get<GameObject>("dialog"))) { if (!busy) CloseDialog(); return true; }
            if (organizingBag)
            {
                if (bagTools.Require<GameObject>("menu").activeSelf) SetSaleRules(false);
                else ToggleBagSale();
                return true;
            }
            if (CloseManagementFilter()) return true;
            if (BackSingleSlot()) return true;
            if (!picker) return false;
            Hide();
            return true;
        }

        // key（string）为筛选的装备部位，空值表示全部。返回 void，切换筛选时重新从首行浏览。
        private void Filter(string key) { if (CanBrowseEquipment) { filter = key; selected = null; Refresh(resetBagScroll:true); } }
        private Sprite Icon(EquipmentInventoryItem item) => slotDetails.Icon(item);
        private string ItemName(EquipmentInventoryItem item) => slotDetails.ItemName(item);
        private string ItemDescription(EquipmentInventoryItem item) => slotDetails.ItemDescription(item);

        internal static int ItemScore(EquipmentInventoryItem item) => EquipmentScoreCalculator.Calculate(item.ToPiece());

        private void PaintEquipmentScore(string key, EquipmentInventoryItem item)
        {
            new EquipmentStatRowBinder(Get<BindingMap>(key)).Set(locale.Resolve("home.hero_inventory.sort_equipment_score"),Num(ItemScore(item)));
        }
        private string SetName(string key) => slotDetails.SetName(key);
        private int SetCount(EquipmentInventoryItem item) => string.IsNullOrEmpty(item?.equippedHeroId) ? 0 :
            Items.Count(other => other.equippedHeroId == item.equippedHeroId && other.setId == item.setId);
        private string SetProgress(EquipmentInventoryItem item, bool emphasizeName = false) =>
            slotDetails.SetProgress(item, SetCount(item), emphasizeName);
        private void BindSlotArt(EquipmentItemCardBinder card, EquipmentInventoryItem item) => slotDetails.BindSlotArt(card, item);
        private static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);
        private static string Percent(int bp) => (bp / 100m).ToString("0.##",CultureInfo.InvariantCulture) + "%";
        internal static string StatValue(EquipmentStatValue s) =>
            s.kind.EndsWith("Pct",StringComparison.Ordinal) || s.kind.EndsWith("Bp",StringComparison.Ordinal) ? Percent(s.value) : Num(s.value);
        private Sprite GradeArt(EquipmentInventoryItem item) => slotDetails.GradeArt(item);
        private Sprite SetArt(EquipmentInventoryItem item) => slotDetails.SetArt(item);
        private Sprite StatArt(EquipmentStatValue stat) => slotDetails.StatArt(stat);

        private EquipmentItemCardBinder CreateCard(EquipmentInventoryItem item, GameObject source, RectTransform parent, Action click)
        {
            var row = Object.Instantiate(source,parent,false);
            row.name = global::AstralOath.Client.Core.NodeLabel.Format(item.instanceId);
            var card = new EquipmentItemCardBinder(row.GetComponent<BindingMap>());
            card.Set(Icon(item),GradeArt(item),SetArt(item),StatArt(item.mainStat),null,
                item.itemLevel,item.enhanceLevel,StatValue(item.mainStat));
            card.Select.onClick.AddListener(() => click());
            row.SetActive(true);
            card.BindWearer(item.equippedHeroId,heroPortrait);
            return card;
        }

        private static void Clear(List<GameObject> rows)
        {
            foreach (var row in rows) if (row) { row.SetActive(false); Object.Destroy(row); }
            rows.Clear();
        }

        // resetBagScroll（bool）指示打开页面或切换筛选时回到首行。返回 void，按最新库存重建卡片，同一背包的回执和推送保留原偏移。
        private void Refresh(bool resetBagScroll = false)
        {
            if (RefreshSingleSlot()) return;
            var scroll = Pane.Require<ScrollRect>("items");
            var content = scroll.content;
            float offset = picker || resetBagScroll ? 0f : Mathf.Max(0f, content.anchoredPosition.y);
            if (!picker)
            {
                bagPane.Require<GameText>("capacity").text = snapshot == null ? "" : Num(snapshot.used) + "/" + Num(snapshot.capacity);
                SetFilterActive("all",filter == null);
            }
            foreach (string key in Slots) SetFilterActive(key,filter == key);
            var filtered = Items.Where(row => filter == null || row.slot == filter);
            if (Managing) filtered = ManagementCandidates(filtered);
            if (!picker) filtered = OrderBagItems(filtered);
            var visible = filtered.ToArray();
            SetEquipmentReviewItems(visible);
            bagCardScope?.Dispose();
            bagCardScope = picker ? null : new BindingScope(dialogScope.Token);
            checkedMarks.Clear();
            if (organizingBag)
            {
                var eligible = new HashSet<string>(visible.Where(CanSell).Select(row => row.instanceId));
                bagChoices.RemoveAll(id => !eligible.Contains(id));
                var last = bagChoices.LastOrDefault();
                selected = last == null ? null : visible.FirstOrDefault(row => row.instanceId == last);
            }
            else if (Managing) RestoreDraft();
            else selected = visible.FirstOrDefault(row => row.instanceId == selected?.instanceId) ?? visible.FirstOrDefault();
            Clear(cards);
            itemCards.Clear();
            var caption = picker ? null : bagPane.Require<GameText>("capacity");
            foreach (var item in visible)
            {
                var card = CreateCard(item,Get<GameObject>("template"),content,() =>
                {
                    if (!CanBrowseEquipment || requestId != null) return;
                    var current = Items.FirstOrDefault(row => row.instanceId == item.instanceId);
                    if (organizingBag)
                    {
                        if (!CanSell(current)) return;
                        if (bagChoices.Remove(item.instanceId))
                        {
                            var last = bagChoices.LastOrDefault();
                            selected = last == null ? null : Items.FirstOrDefault(row => row.instanceId == last);
                        }
                        else
                        {
                            bagChoices.Add(item.instanceId);
                            selected = current;
                        }
                    }
                    else if (Managing) ChooseForSlot(current);
                    else selected = current;
                    PaintDetail();
                });
                if (picker) card.StyleManager(DisplayLocked(item) ? page.Require<Image>("artifactLockOn") : null);
                else
                {
                    card.StyleBag(caption);
                    if (DisplayLocked(item)) card.ShowProtection(page.Require<Image>("artifactLockOn"));
                    BindBagHold(card, item, bagCardScope);
                    if (organizingBag)
                    {
                        card.SetSelected(false);
                        if (!CanSell(item)) card.Select.gameObject.SetActive(false);
                    }
                }
                itemCards.Add(item.instanceId,card);
                cards.Add(card.Select.gameObject);
            }
            scroll.StopMovement();
            if (offset > 0f)
            {
                // 旧格子已失活，重算当前网格即可。按像素保留行位置，删除末行后最多退到新的底部。
                LayoutRebuilder.ForceRebuildLayoutImmediate(content);
                float limit = Mathf.Max(0f, content.rect.height - scroll.viewport.rect.height);
                content.anchoredPosition = new Vector2(content.anchoredPosition.x, Mathf.Min(offset, limit));
            }
            else scroll.verticalNormalizedPosition = 1f;
            PaintDetail();
        }

        private void SetFilterActive(string key,bool value)
        {
            var active = Pane.Require<Image>("active_" + key);
            if (picker) active.enabled = value;
            else active.gameObject.SetActive(value);
        }

        // 无参数，返回 void。刷新背包详情、装备可用操作及长说明的滚动状态。
        private void PaintDetail()
        {
            if (organizingBag) PaintBagSale();
            else foreach (var pair in itemCards) pair.Value.SetSelected(pair.Key == selected?.instanceId);
            Pane.Require<GameObject>("detail").SetActive(selected != null);
            Pane.Require<GameText>("status").text = loadFailed ? L("loadFailed") : itemCards.Count == 0 ? L("empty") : "";
            Pane.Require<GameButton>("retry").gameObject.SetActive(loadFailed);
            if (picker) { PaintManager(); return; }
            if (selected == null) return;
            slotDetails.PaintInformation(bagInformation, selected, SetCount(selected));
            EquipmentInfoStyle.PaintBag(ui,bagPane,selected.grade);
            EquipmentInfoStyle.FitMailCopy(bagPane,selected);
            if (organizingBag) return;
            PaintEquipmentLock(bagPane, selected);
            PaintUpgrade(bagPane.Require<GameButton>("enhance"),selected);
            Pane.Require<GameText>("applyLabel").text = L(!string.IsNullOrEmpty(selected.equippedHeroId) ? "singleChange" : "singleEquip");
            Pane.Require<GameButton>("remove").GetComponent<BindingMap>().Require<GameText>("label").text = L("singleRemove");
            Pane.Require<GameButton>("remove").interactable = !string.IsNullOrEmpty(selected.equippedHeroId);
        }

        private void SetEquipmentStatus(string message)
        {
            Pane.Require<GameText>("status").text = message;
            SetSingleSlotFeedback(message);
        }

        /// <summary>检查 item（背包装备）是否有有效报价并且可操作。返回 bool，只有未锁定、未穿戴且已同步的装备允许出售。</summary>
        private bool CanSell(EquipmentInventoryItem item) => !picker && !busy && !loadFailed && item != null &&
            !item.locked && string.IsNullOrEmpty(item.equippedHeroId) && item.saleGold > 0 && item.salePowder > 0 &&
            (item.salePowderKind == "ma_est1e" || item.salePowderKind == "ma_est1j");

        /// <summary>按 operation（穿戴、卸下或出售）冻结操作对象和库存版本。返回 void，仅展示选择与确认界面。</summary>
        private void Prepare(string operation)
        {
            if (busy || requestId != null || loadFailed || (operation == "sell" && !CanSell(selected))) return;
            if (organizingBag && operation != "sell") return;
            if (operation == "sell")
            {
                var ids = new HashSet<string>(bagChoices);
                var quote = organizingBag ? Items.Where(row => ids.Contains(row.instanceId)).ToArray() : new[] { selected };
                if (quote.Length == 0 || (organizingBag && quote.Length != ids.Count) || !quote.All(CanSell)) return;
                saleItems = quote;
            }
            if (Managing)
            {
                if (draftHero == null || currentHero()?.instanceId != draftHero) return;
                quotedGear = pendingGear.Where(item => item != null).ToArray();
                if (quotedGear.Length == 0) return;
            }
            else if (selected == null) return;
            action = operation;
            requestId = Guid.NewGuid().ToString("N");
            quotedVersion = snapshot.version;
            targetId = operation == "unequip" ? selected.equippedHeroId : picker ? currentHero()?.instanceId : null;
            if (transferPrompt) transferPrompt.gameObject.SetActive(false);
            loadoutPanel.SetQuoteShade(Get<GameObject>("dialog").GetComponent<Image>(), Managing);
            Get<GameObject>("managementQuote").SetActive(Managing);
            Get<GameObject>("ordinaryQuote").SetActive(!Managing);
            _ = panels.SetVisibleAsync(Get<GameObject>("dialog"), true);
            Clear(targets);
            if (operation == "sell")
            {
                Get<ScrollRect>("targets").gameObject.SetActive(false);
                Get<GameText>("summary").text = L("sellTitle");
                ShowTransferQuote(new List<string> { F("saleQuestion", saleItems.Length) });
                return;
            }
            if (targetId != null) { Quote(); return; }
            Get<GameText>("summary").text = L("selectHero");
            Get<GameText>("change").text = "";
            Get<GameButton>("confirm").interactable = false;
            var choices = Get<ScrollRect>("targets");
            choices.gameObject.SetActive(true);
            foreach (var hero in heroes().Where(h => h.instanceId != selected.equippedHeroId))
            {
                var row = Object.Instantiate(Get<GameObject>("targetTemplate"),choices.content,false);
                row.name = global::AstralOath.Client.Core.NodeLabel.Format(hero.instanceId);
                var map = row.GetComponent<BindingMap>();
                map.Require<GameText>("title").text = heroName(hero.instanceId) + "　Lv. " + hero.level;
                map.Require<GameButton>("select").onClick.AddListener(() => { targetId = hero.instanceId; Quote(); });
                targets.Add(row);
                row.SetActive(true);
            }
        }

        private void Quote()
        {
            Get<ScrollRect>("targets").gameObject.SetActive(false);
            Get<GameButton>("confirm").interactable = true;
            Get<GameButton>("manageConfirm").interactable = true;
            bool equip = action == "equip";
            if (!Managing)
                Get<GameText>("summary").text = F(equip ? "equipSummary" : "removeSummary",heroName(targetId),ItemName(selected));
            var changes = quotedGear ?? new[] { selected };
            var old = Items.Where(row => row.equippedHeroId == targetId).ToArray();
            var after = old.Where(row => !changes.Any(item => item.slot == row.slot)).ToList();
            var lines = new List<string>();
            int[] first = null, last = null;
            if (equip)
            {
                after.AddRange(changes);
                if (Managing && changes.Length > 1)
                {
                    int replaced = old.Count(row => changes.Any(item => item.slot == row.slot));
                    if (replaced > 0) lines.Add(F("manageReplaced",replaced));
                    var owners = changes.Select(item => item.equippedHeroId)
                        .Where(id => !string.IsNullOrEmpty(id)).Distinct().Select(heroName).ToArray();
                    if (owners.Length > 0) lines.Add(F("manageTransfers",string.Join("、",owners)));
                }
                else foreach (var item in changes)
                {
                    var prior = old.FirstOrDefault(row => row.slot == item.slot);
                    if (prior != null) lines.Add(F("replace",ItemName(prior)));
                    if (!string.IsNullOrEmpty(item.equippedHeroId)) lines.Add(F("transfer",heroName(item.equippedHeroId)));
                }
            }
            var plain = baseStats(heroes().FirstOrDefault(h => h.instanceId == targetId));
            if (plain != null)
            {
                var beforePieces = old.Select(i => i.ToPiece()).ToArray();
                var afterPieces = after.Select(i => i.ToPiece()).ToArray();
                var oldSets = EquipmentStatCalculator.ActiveSets(beforePieces);
                var newSets = EquipmentStatCalculator.ActiveSets(afterPieces);
                var setChanges = new List<string>();
                foreach (var key in oldSets.Keys.Union(newSets.Keys))
                {
                    oldSets.TryGetValue(key,out int before);
                    newSets.TryGetValue(key,out int next);
                    if (before != next) setChanges.Add(SetName(key) + "　×" + before + " → ×" + next);
                }
                if (Managing && setChanges.Count > 0) lines.Add(string.Join("　",setChanges));
                else lines.AddRange(setChanges);
                first = PanelValues(targetId,plain,beforePieces);
                last = PanelValues(targetId,plain,afterPieces);
                if (!Managing)
                    for (int i = 0; i < first.Length; ++i)
                        if (first[i] != last[i]) lines.Add(L(PanelKeys[i]) + "　" + PanelValue(i,first[i]) + " → " + PanelValue(i,last[i]));
            }
            Get<GameText>("change").text = lines.Count == 0 ? L("noStatChange") : string.Join("\n",lines);
            if (Managing)
            {
                PaintManagementQuote(first,last,lines);
            }
            else if (equip && !string.IsNullOrEmpty(selected.equippedHeroId))
            {
                ShowTransferQuote(lines);
            }
        }

        /// <summary>填充通用确认弹板。lines 为转移变化或出售收益的文本行，返回 void，确认时才提交。</summary>
        private void ShowTransferQuote(List<string> lines)
        {
            var dialog = Get<GameObject>("dialog");
            if (!transferPrompt)
            {
                // Clone the inventory's nested SourceConfirmation only when a transfer is requested.
                // The two inventories keep independent controls, callbacks and in-flight requests.
                transferPrompt = Object.Instantiate(page.Require<BindingMap>("artifactSaleConfirm"),dialog.transform,false);
                transferPrompt.Require<GameButton>("cancel").interactable = true;
                transferPrompt.Require<GameButton>("confirm").interactable = true;
                transferPrompt.Require<GameButton>("cancel").BindForWindow(dialogScope,CloseDialog);
                transferPrompt.Require<GameButton>("confirm").BindBack(dialogScope,() =>
                    busy || requestId == null || (action == "sell" ? saleItems == null : targetId == null)
                        ? Task.CompletedTask : SubmitAsync(dialogScope.Token));
                transferPrompt.Require<GameText>("cancelLabel").Bind(locale,dialogScope,Prefix+"cancel");
                transferPrompt.Require<GameText>("confirmLabel").Bind(locale,dialogScope,Prefix+"confirm");
                var title = transferPrompt.Require<GameText>("title");
                title.enableAutoSizing = true;
                title.fontSizeMin = 21;
                title.fontSizeMax = 35;
                var body = transferPrompt.Require<GameText>("body");
                body.enableAutoSizing = true;
                body.fontSizeMin = 16;
                body.fontSizeMax = 28;
            }
            Get<GameObject>("ordinaryQuote").SetActive(false);
            bool selling = action == "sell";
            ConfirmationLayout.Apply(transferPrompt, selling);
            dialog.GetComponent<Image>().color = new Color(0,0,0,.96f);
            var heading = transferPrompt.Require<GameText>("title");
            var message = transferPrompt.Require<GameText>("body");
            heading.fontSizeMax = selling ? 45 : 35;
            heading.margin = selling ? new Vector4(0,-14,0,14) : Vector4.zero;
            message.margin = selling ? new Vector4(0,-35,0,35) : Vector4.zero;
            if (selling) ((RectTransform)transferPrompt.transform).sizeDelta = new Vector2(0,678);
            if (selling && !saleRewards) BindSaleProceeds();
            if (saleRewards) saleRewards.gameObject.SetActive(selling);
            if (selling) ShowSaleProceeds();
            transferPrompt.Require<GameText>("title").text = Get<GameText>("summary").text;
            // Keep both the wearer note and all actual attribute changes, even on a narrow screen.
            int columns = lines.Count > 5 ? 2 : 1;
            var rows = new List<string>();
            for (int i = 0; i < lines.Count; i += columns)
                rows.Add(string.Join("　　　",lines.Skip(i).Take(columns)));
            transferPrompt.Require<GameText>("body").text = string.Join("\n",rows);
            transferPrompt.gameObject.SetActive(true);
        }

        // 无参数、无返回值。清除本次操作的实例与重试信息，不影响已提交的服务端结果。
        private void ReleaseQuote()
        {
            targetId = action = requestId = null;
            quotedGear = null;
            saleItems = null;
        }

        // 无参数、无返回值。关闭确认层并释放已经放弃或完成的报价。
        private void CloseDialog()
        {
            if (busy) return;
            _ = panels.SetVisibleAsync(Get<GameObject>("dialog"), false);
            Clear(targets);
            ReleaseQuote();
            if (saleRewards) saleRewards.Require<BindingMap>("tooltip").gameObject.SetActive(false);
        }

        /// <summary>提交冻结的操作并按权威回执刷新背包。token 绑定窗口生命周期，返回 Task 表示请求与界面更新完成。</summary>
        private async Task SubmitAsync(CancellationToken token)
        {
            var item = saleItems?[0] ?? selected;
            long proceeds = saleItems?.Sum(row => (long)row.saleGold) ?? 0;
            bool selling = action == "sell";
            var cue = action == "unequip" ? GameUiFeedback.Sound.EquipRemove : selling ? default : EquipCue(quotedGear?[0].slot ?? item.slot);
            busy = true;
            Get<GameButton>("confirm").interactable = false;
            Get<GameButton>("manageConfirm").interactable = false;
            try
            {
                var response = saleItems?.Length > 1
                    ? await api.ChangePiecesAsync("sellBatch",requestId,null,saleItems,quotedVersion,token)
                    : quotedGear != null
                    ? await api.ChangeLoadoutAsync(requestId,targetId,quotedGear,quotedVersion,token)
                    : await api.ChangeAsync(action,requestId,targetId,item.instanceId,item.slot,quotedVersion,token);
                var fresh = cachedRead == null ? response : await cachedRead(token);
                token.ThrowIfCancellationRequested();
                AcceptSnapshot(fresh);
                if (!selling) GameUiFeedback.Play(ui, cue);
                busy = false;
                CloseDialog();
                if (Managing) { ResetDraft(); filter = Slots[0]; }
                if (selling)
                {
                    ResetBagSale();
                    selected = null;
                    ShowNotice?.Invoke(F("saleSucceeded", proceeds.ToString("N0", CultureInfo.InvariantCulture)));
                }
                else OnSingleSlotApplied();
                if (ui.gameObject.activeSelf) Refresh();
                changed();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (token.IsCancellationRequested) return;
                if (error is EquipmentRequestException rejected && rejected.Status == HttpStatusCode.Conflict)
                {
                    busy = false;
                    CloseDialog();
                    if (Managing) ResetDraft();
                    await LoadAsync(null,token);
                    if (token.IsCancellationRequested) return;
                    Refresh();
                    if (!loadFailed) SetEquipmentStatus(L("conflict"));
                }
                else
                {
                    Get<GameText>("change").text = L("failed");
                    if (transferPrompt && transferPrompt.gameObject.activeInHierarchy)
                        transferPrompt.Require<GameText>("body").text = L("failed");
                    Get<GameText>("manageChange").text = L("failed");
                    SetSingleSlotFeedback(L("failed"));
                    Get<GameButton>("confirm").interactable = true;
                    Get<GameButton>("manageConfirm").interactable = true;
                }
            }
            finally { if (!token.IsCancellationRequested) busy = false; }
        }

        private static GameUiFeedback.Sound EquipCue(string slot) => slot switch
        {
            "weapon" => GameUiFeedback.Sound.EquipWeapon,
            "helmet" => GameUiFeedback.Sound.EquipHelmet,
            "armor" => GameUiFeedback.Sound.EquipArmor,
            "necklace" => GameUiFeedback.Sound.EquipNecklace,
            "ring" => GameUiFeedback.Sound.EquipRing,
            "boots" => GameUiFeedback.Sound.EquipBoots,
            _ => GameUiFeedback.Sound.Silent
        };
    }
}
