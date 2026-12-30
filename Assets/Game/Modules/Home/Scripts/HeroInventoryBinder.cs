using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed partial class HeroInventoryBinder
    {
        private const string TextPrefix = "home.hero_inventory.";
        private enum Tab { Heroes, Equipment, Artifacts, Materials, Tools }

        private readonly HeroInventory view;
        private readonly ILocaleService locale;
        private readonly Func<CancellationToken, Task<HeroInventorySnapshot>> fetch;
        private readonly Func<Task> goHome;
        private readonly Dictionary<string, HomeHeroArt.Hero> artwork;
        private readonly HomeHeroArt heroArt;
        private readonly Sprite star, awakenedStar;
        private readonly float rosterBottomOutset;
        private readonly HomeHeroArt.GrowthCircle growthCircle;
        private readonly HomeHeroArt.PromotionStar promotionStar;
        private readonly HomeHeroArt.Constellations constellations;
        private readonly ArtifactInventoryBinder artifacts;
        private readonly EquipmentInventoryBinder equipment;
        private readonly HeroInventoryApi growthApi;
        private readonly List<Card> bagCards = new List<Card>(), rosterCards = new List<Card>();
        private List<Card> cards => roster ? rosterCards : bagCards;

        private BindingScope screen;
        private UIPanelBase.Panels panels;
        private HeroInventorySnapshot snapshot;
        private HeroInventoryItem[] visible = Array.Empty<HeroInventoryItem>();
        private HeroInventoryItem selected;
        private FocusedRosterScroll focusedRoster;
        private Vector2 compactViewport;
        private Vector2 expandedViewport;
        private RectTransform rosterStage;
        private float RosterCardStageHeight => Mathf.Min(rosterStage.rect.height, rosterStage.rect.width * (10f / 16f));
        private ScrollRect Scroll { get; set; }
        private bool roster, expanded, loading, failed;
        private int loadingRead;
        private Tab tab;
        private ListEntrance listEntrance;
        private int tabRevision;
        private string classFilter;
        private HeroRosterPortrait portrait;
        private readonly CharacterUiArt characterArt;
        private HeroArtImages images;

        // view、art、characterArt 和 locale 提供英雄页、图鉴、角色美术及文案，fetch、goHome 负责读取和退出。
        // 可选的神器、装备和养成接口由窗口注入，推荐读取同份 HomeHeroArt.Hero 职业及技能。构造方法无返回值。
        public HeroInventoryBinder(HeroInventory view, HomeHeroArt art, CharacterUiArt characterArt, ILocaleService locale,
            Func<CancellationToken, Task<HeroInventorySnapshot>> fetch, Func<Task> goHome,
            ArtifactArtCatalog artifactArt = null, ArtifactInventoryApi artifactApi = null,
            Func<CancellationToken, Task<ArtifactInventorySnapshot>> fetchArtifacts = null,
            EquipmentInventoryApi equipmentApi = null, Func<CancellationToken,Task<EquipmentInventorySnapshot>> readEquipment = null,
            HeroInventoryApi growthApi = null)
        {
            this.view = view;
            this.locale = locale;
            this.fetch = fetch;
            this.goHome = goHome;
            this.growthApi = growthApi;
            this.characterArt = characterArt ?? throw new ArgumentNullException(nameof(characterArt));
            heroArt = art;
            artwork = art.heroes.ToDictionary(item => item.id, StringComparer.Ordinal);
            star = art.star;
            awakenedStar = art.awakenedStar;
            var rosterShadow=view.RosterRow.GetComponent<GameButton>().targetGraphic.GetComponent<Shadow>();
            rosterBottomOutset=rosterShadow&&rosterShadow.enabled?Mathf.Max(0,-rosterShadow.effectDistance.y):0;
            growthCircle=art.growthCircle;
            promotionStar=art.promotionStar;
            constellations=art.constellations;
            if (artifactArt != null && artifactApi != null)
                artifacts = new ArtifactInventoryBinder(view.Artifacts, artifactApi, artifactArt, locale,
                    () => selected, ClassForTemplate, HeroNameForInstance, OnArtifactsChanged, fetchArtifacts, EquipmentWearerPortrait,
                    id => snapshot?.heroes?.FirstOrDefault(hero => hero.instanceId == id))
                    { ShowNotice = notice => actionToast.Show(notice, screen) };
            if (equipmentApi != null)
            {
                equipment = new EquipmentInventoryBinder(view.Root.GetComponent<BindingMap>(),locale,equipmentApi,readEquipment,
                    () => snapshot?.heroes ?? Array.Empty<HeroInventoryItem>(), () => selected, EquipmentHeroName,
                    BaseStats, id => artifacts?.EquippedStats(id) ?? (0,0), EquipmentWearerPortrait, OnArtifactsChanged, star, awakenedStar)
                    {
                        ShowNotice = notice => actionToast.Show(notice, screen),
                        RecommendationProfile = id => artwork.TryGetValue(id, out var profile) ? profile : null
                    };
                equipment.ConfigureGearCards(art.gearCards);
                if (artifacts != null)
                    equipment.ConfigureCombatPower(id => artifacts.EquippedProgress(id));
            }
        }

        public Task OpenAsync(bool roster, BindingScope scope) => OpenAsync(roster, scope, null, null);

        // 打开英雄或背包页。roster（bool）选择英雄页，scope（BindingScope）约束页面生命周期，
        // initialHeroes（HeroInventorySnapshot）、initialArtifacts（ArtifactInventorySnapshot）和
        // initialEquipment（EquipmentInventorySnapshot）为可选的初始清单。返回 Task 表示首次装载完成。
        public async Task OpenAsync(bool roster, BindingScope scope, HeroInventorySnapshot initialHeroes,
            ArtifactInventorySnapshot initialArtifacts, EquipmentInventorySnapshot initialEquipment = null)
        {
            screen = scope;
            images = new HeroArtImages(characterArt,scope);
            panels = new UIPanelBase.Panels(scope.Token);
            this.roster = roster;
            expanded = false;
            tab = Tab.Heroes;
            classFilter = "all";
            view.Show();
            view.FitEquipmentLayout();
            Canvas.willRenderCanvases += view.FitEquipmentLayout;
            scope.Add(() => Canvas.willRenderCanvases -= view.FitEquipmentLayout);
            if (roster) GameUiFeedback.Play(view.Back, GameUiFeedback.Sound.HeroPageOpen);
            view.FitInventoryLayout(roster);
            Scroll = roster ? view.RosterScroll : view.BagScroll;
            if (roster) BindRosterPresentation(scope);
            else BindWornFilters(scope);
            scope.Add(() =>
            {
                foreach (var card in bagCards.Concat(rosterCards))
                {
                    if (!card.Root) continue;
                    card.ClearArt();
                    card.Root.gameObject.SetActive(false);
                    UnityEngine.Object.Destroy(card.Root.gameObject);
                }
                bagCards.Clear();
                rosterCards.Clear();
                if (view.Root) view.Hide();
                screen = null;
            });

            view.Title.Bind(locale, scope, TextPrefix + (roster ? "heroes" : "bag"));
            view.TabHeroesLabel.Bind(locale, scope, TextPrefix + "heroes");
            view.TabEquipmentLabel.Bind(locale, scope, TextPrefix + "equipment");
            view.TabArtifactsLabel.Bind(locale, scope, TextPrefix + "artifacts");
            view.SearchHint.Bind(locale, scope, TextPrefix + "roster_search_input_hint");
            BindRosterTools(scope);
            view.BagCaption("EquipmentSort").Bind(locale, scope, TextPrefix + "sort_equipment_score");
            view.BagCaption("ArtifactSort").Bind(locale, scope, TextPrefix + "sort_upgrade");
            view.BagCaption("EquipmentEmpty").Bind(locale, scope, TextPrefix + "empty_equipment");
            view.BagCaption("ArtifactEmpty").Bind(locale, scope, TextPrefix + "empty_artifacts");
            view.BagCaption("EquipmentOrganize").Bind(locale, scope, TextPrefix + "manage");
            view.BagCaption("ArtifactOrganize").Bind(locale, scope, TextPrefix + "organize");
            view.RetryLabel.Bind(locale, scope, TextPrefix + "retry");
            var search = view.Search;
            search.SetTextWithoutNotify("");
            PaintRosterSearchCaption();
            search.onValueChanged.AddListener(OnSearch);
            scope.Add(() => { if (search) search.onValueChanged.RemoveListener(OnSearch); });
            var scroll = Scroll;
            scroll.onValueChanged.AddListener(OnScroll);
            scope.Add(() => { if (scroll) scroll.onValueChanged.RemoveListener(OnScroll); });

            view.Bag.SetActive(!roster);
            view.Roster.SetActive(roster);
            BindHeroGrowth(scope);
            if (roster) BindSpecialty(scope);
            BindHeroActions(scope);
            view.Back.FeedbackSound = GameUiFeedback.Sound.PageBack;
            view.Back.BindBack(scope, NavigateBack);
            view.Expand.BindBack(scope, ToggleExpanded);
            view.Retry.Bind(scope, ReloadAsync);
            view.TabHeroes.BindBack(scope, () => SelectTab(Tab.Heroes, scope.Token));
            view.TabEquipment.BindBack(scope, () => SelectTab(Tab.Equipment, scope.Token));
            view.TabArtifacts.BindBack(scope, () => SelectTab(Tab.Artifacts, scope.Token));
            BindGrowthBag(scope);
            listEntrance = new ListEntrance(scope);
            foreach (string name in HeroInventory.ClassNames)
                view.ClassFilter(name).BindBack(scope, () => SelectClass(name));
            SetExpanded(false);
            artifacts?.Bind(scope);
            equipment?.Bind(scope);
            // 只允许首次打开的英雄页触发首次进场。无参数，返回 Task 表示英雄读取结束。
            async Task LoadHeroes()
            {
                int revision = tabRevision;
                await ReloadAsync(scope.Token,initialHeroes);
                if (!roster && revision == tabRevision && tab == Tab.Heroes && !scope.Token.IsCancellationRequested)
                    listEntrance.Play(view.BagScroll.viewport, Vector2.left * (((RectTransform)view.Root.transform).rect.height * .09f), .18f, .45f);
            }
            await Task.WhenAll(LoadHeroes(),
                artifacts?.PreloadAsync(scope.Token,initialArtifacts) ?? Task.CompletedTask,
                equipment?.LoadAsync(initialEquipment,scope.Token) ?? Task.CompletedTask);
        }

        // The page curtain fades the whole roster once the first portrait is ready.
        public Task InitialPortrait => portraitReady;

        private int Columns => roster && expanded ? 4 : 1;
        // Video64.509s fitting, not serialized source fields. Keep a fixed card design
        // and scale the four-column group uniformly when less than1800 units are available.
        private const float ExpandedGridWidth=1800f,ExpandedColumnPitch=450f,ExpandedRowPitch=142.5f,ExpandedCardScale=1.34f;
        private float ExpandedGridFit => Mathf.Min(1f,Mathf.Max(0f,Scroll.content.rect.width)/ExpandedGridWidth);
        private float GridRowHeight => roster ? ExpandedRowPitch*ExpandedGridFit : 217.5f;

        private void ResizeGridContent()
        {
            float height=Mathf.CeilToInt((float)visible.Length/Columns)*GridRowHeight;
            if(roster&&visible.Length>0)
                height+=Mathf.Max(0,(FocusedRosterScroll.CardSize.y+rosterBottomOutset)*ExpandedCardScale*ExpandedGridFit-GridRowHeight);
            var size=new Vector2(0,height);
            if(Scroll.content.sizeDelta!=size) Scroll.content.sizeDelta=size;
        }

        private Task NavigateBack()
        {
            if (switchingForm || acting || ticketWindow != null) return Task.CompletedTask;
            if (transferOpen) return LeaveTransfer();
            if (potionPicker && potionPicker.gameObject.activeSelf) return ClosePotionPicker();
            if (GrowthOverlayVisible) return CloseGrowth();
            if (equipment?.Back() == true || artifacts?.Back() == true || CloseRosterTools() || CloseWornFilters()) return Task.CompletedTask;
            if (expanded) return ToggleExpanded();
            return ReturnToWornBag() ? Task.CompletedTask : goHome();
        }

        private Task ReloadAsync(CancellationToken token) => ReloadAsync(token, null);

        // 读取名册，token 为 CancellationToken 当前页生命周期，initial 为 HeroInventorySnapshot 首次库存，返回 Task 等待名册刷新。
        private async Task ReloadAsync(CancellationToken token, HeroInventorySnapshot initial)
        {
            int read=++loadingRead;
            if (initial != null)
            {
                snapshot = initial;
                failed = loading = false;
                Refresh(resetScroll: true);
                return;
            }
            snapshot = null;
            selected = null;
            failed = false;
            loading = true;
            Refresh(resetScroll: true);
            try
            {
                var fresh = await fetch(token);
                token.ThrowIfCancellationRequested();
                if(read!=loadingRead)return;
                snapshot = fresh;
                token.ThrowIfCancellationRequested();
                failed = snapshot == null;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception error)
            {
                if(read!=loadingRead)return;
                // The error body may contain service diagnostics. Only present a localized status.
                Debug.LogWarning("Unable to load hero inventory: " + error.GetType().Name);
                failed = true;
            }
            loading = false;
            if (!token.IsCancellationRequested)
                Refresh(resetScroll: true);
        }

        // 切换背包分类。next（Tab）为目标分类，token（CancellationToken）随页面取消，返回 Task 表示当前分类已刷新。
        private async Task SelectTab(Tab next, CancellationToken token)
        {
            if (tab == next) return;
            int revision = ++tabRevision;
            listEntrance.Stop();
            tab = next;
            classFilter = "all";
            if (next != Tab.Artifacts) artifacts?.HideTab();
            if (next != Tab.Equipment) equipment?.Hide();
            Refresh(resetScroll: true);
            // 分类切换直接替换内容，保留背包首次打开时的进场效果。
            Task refresh = next == Tab.Artifacts && artifacts != null ? artifacts.ShowTabAsync(token) : Task.CompletedTask;
            if (next == Tab.Equipment) equipment?.Show(false,null);
            if (next == Tab.Materials || next == Tab.Tools) await LoadGrowthBag(token);
            if (token.IsCancellationRequested || tabRevision != revision) return;
            await refresh;
            if (!token.IsCancellationRequested && tabRevision == revision) RefreshBagTopBar();
        }

        private string ClassForTemplate(string templateId) =>
            artwork.TryGetValue(templateId, out var item) ? item.heroClass : "";

        private string HeroNameForInstance(string instanceId)
        {
            var item = snapshot?.heroes?.FirstOrDefault(hero => hero.instanceId == instanceId);
            return item == null ? locale.Resolve(TextPrefix + "unknown_hero") : Name(item);
        }

        private void EquipmentWearerPortrait(Image image,string instanceId)
        {
            var hero = snapshot?.heroes?.FirstOrDefault(item => item.instanceId == instanceId);
            images.Thumb(image,hero?.templateId);
        }

        private string EquipmentHeroName(string instanceId)
        {
            var all = snapshot?.heroes ?? Array.Empty<HeroInventoryItem>();
            var hero = all.FirstOrDefault(h => h.instanceId == instanceId);
            if (hero == null) return HeroNameForInstance(instanceId);
            var same = all.Where(h => h.templateId == hero.templateId).OrderBy(h => h.instanceId,StringComparer.Ordinal).ToArray();
            return same.Length > 1 ? Name(hero) + " #" + (Array.IndexOf(same,hero) + 1) : Name(hero);
        }

        private void OnArtifactsChanged()
        {
            RefreshBagTopBar();
            if (!roster && tab == Tab.Heroes && snapshot != null)
            {
                Refresh(resetScroll: false);
                return;
            }
            SetDetail();
            ShowCards();
        }

        private Task SelectClass(string next)
        {
            classFilter = next;
            Refresh(resetScroll: true);
            return Task.CompletedTask;
        }

        private Task ToggleExpanded()
        {
            CloseRosterTools();
            SetExpanded(!expanded);
            Refresh(resetScroll: true, revealSelected: !expanded);
            return Task.CompletedTask;
        }

        private void SetExpanded(bool enabled)
        {
            expanded = enabled;
            if (roster)
            {
                focusedRoster.enabled = !enabled;
                if (enabled) Scroll.viewport.offsetMin = Vector2.zero;
            }
            view.RosterDetail.gameObject.SetActive(!expanded);
            view.RosterShading.gameObject.SetActive(!expanded);
            view.Root.GetComponent<BindingMap>().Require<RectTransform>("rosterComposition").GetComponent<RosterPageLayout>().SetExpanded(expanded);
            view.RosterCollapsedFooter.gameObject.SetActive(!expanded);
            view.RosterExpandedHint.SetActive(expanded);
            view.RosterExpandIcon.SetActive(!expanded);
            view.RosterCollapseIcon.SetActive(expanded);
            view.ExpandLabel.text = locale.Resolve(TextPrefix + (expanded ? "collapse" : "expand"));
        }

        private void OnSearch(string _)
        {
            PaintRosterSearchCaption();
            Refresh(resetScroll: true, revealSelected: true);
        }
        private void OnScroll(Vector2 _) => UpdateCards(scrolling: true);
        private void OnRosterResized()
        {
            if (!roster || !view.Root || !Scroll || !Scroll.viewport) return;
            view.FitInventoryLayout(true);
            if (expanded)
            {
                if (expandedViewport == Scroll.viewport.rect.size) return;
                ShowCards();
            }
            else if (compactViewport != Scroll.viewport.rect.size) ShowCards();
        }
        private void SelectFocusedInstance(int index)
        {
            if (!transferOpen && roster && index >= 0 && index < visible.Length && selected != visible[index]) Select(visible[index]);
        }
        private void Select(HeroInventoryItem hero)
        {
            if (transferOpen){ToggleTransfer(hero);return;}
            if (switchingForm || acting || rosterWindows.IsOverlayOpen(SpecialtyOverlay)) return;
            int previousIndex=Array.IndexOf(visible,selected);
            int nextIndex=Array.IndexOf(visible,hero);
            selected = hero;
            preferredRosterId = hero.instanceId;
            if (expanded)
            {
                SetExpanded(false);
                Refresh(resetScroll: true, revealSelected: true);
                return;
            }
            focusedRoster.Focus(nextIndex);
            if(previousIndex>=0 && nextIndex>=0 && previousIndex!=nextIndex)
                portrait.BeginRosterSlide(nextIndex.CompareTo(previousIndex));
            SetDetail();
            ShowCards();
        }

        // 更新名册，resetScroll、revealSelected 为 bool，分别表示复位滚动和定位选中英雄，返回 void。
        private void Refresh(bool resetScroll, bool revealSelected = false)
        {
            bool heroes = roster || tab == Tab.Heroes;
            string query = roster ? view.Search.text.Trim() : "";
            var owned = heroes ? snapshot?.heroes ?? Array.Empty<HeroInventoryItem>() : Array.Empty<HeroInventoryItem>();
            visible = roster ? ArrangeRoster(owned, query).ToArray() : WornHeroes(owned).ToArray();
            string preferred = roster ? preferredRosterId ?? selected?.instanceId : selected?.instanceId;
            selected = visible.FirstOrDefault(item => item.instanceId == preferred) ?? visible.FirstOrDefault();
            if (roster && preferredRosterId == null) preferredRosterId = selected?.instanceId;
            view.Title.text = roster && selected != null ? Name(selected) : locale.Resolve(TextPrefix + (roster ? "heroes" : "bag"));
            if(roster)AccountHeader.FitHelp(formHeader,view.Title);
            var capacity = roster ? view.RosterCapacity : view.Capacity;
            capacity.gameObject.SetActive(heroes && snapshot != null && !transferOpen);
            if (heroes && snapshot != null)
                capacity.text = GameText.Format(locale, TextPrefix + "capacity", snapshot.used, snapshot.capacity);

            view.TabHeroes.interactable = tab != Tab.Heroes;
            view.TabEquipment.interactable = tab != Tab.Equipment;
            view.TabArtifacts.interactable = tab != Tab.Artifacts;
            view.TabSelection("heroes").gameObject.SetActive(tab == Tab.Heroes);
            view.TabSelection("equipment").gameObject.SetActive(tab == Tab.Equipment);
            view.TabSelection("artifacts").gameObject.SetActive(tab == Tab.Artifacts);
            PaintGrowthTabVisibility();
            view.BagFilter.SetActive(!roster && heroes);
            foreach (string name in HeroInventory.ClassNames)
                view.ClassSelection(name).gameObject.SetActive(name == classFilter);
            view.BagScroll.gameObject.SetActive(!roster && heroes);
            if (!roster) view.SetEquipmentBackdrop(tab == Tab.Equipment);
            view.EmptyEquipment.SetActive(!roster && tab == Tab.Equipment && equipment == null);
            view.EmptyArtifacts.SetActive(!roster && tab == Tab.Artifacts);
            string status = !heroes ? null
                : loading ? null : failed ? "load_failed" : visible.Length == 0 ? "empty_heroes" : null;
            view.Status.gameObject.SetActive(status != null);
            if (status != null) view.Status.text = locale.Resolve(status == "empty_heroes" && roster && owned.Length > 0
                ? "arena.draft.filter.empty" : TextPrefix + status);
            view.Retry.gameObject.SetActive(heroes && failed);
            bool compact = roster && !expanded;
            if (compact)
                focusedRoster.LayoutCards(visible.Length, RosterCardStageHeight);
            else
                ResizeGridContent();
            if (resetScroll)
            {
                Scroll.StopMovement();
                if (compact) focusedRoster.Focus(revealSelected ? Array.IndexOf(visible, selected) : 0);
                else Scroll.content.anchoredPosition = Vector2.zero;
            }
            SetDetail();
            ShowCards();
        }

        // Keep the same card for each overlapping hero in both roster layouts.
        // Only rows entering the window should acquire a new portrait.
        private int firstSlot, orderedFocus = -1;
        private Card CardAt(int index) => cards[(firstSlot + index) % cards.Count];

        private void ShowCards() => UpdateCards(scrolling: false);

        private void UpdateCards(bool scrolling)
        {
            int columns = Columns;
            bool compact = roster && !expanded;
            if(roster&&expanded) ResizeGridContent();
            float height = compact ? focusedRoster.LayoutCards(visible.Length, RosterCardStageHeight) : GridRowHeight;
            float gridFit=roster&&!compact?ExpandedGridFit:1;
            if (compact) compactViewport = Scroll.viewport.rect.size;
            else if (roster) expandedViewport=Scroll.viewport.rect.size;
            if (height <= 0f) return;
            float scrollRows = Scroll.content.anchoredPosition.y / height;
            int focus = compact ? focusedRoster.Nearest : -1;
            int firstRow = compact ? Mathf.Max(0, focus - 2)
                : Mathf.Max(0, Mathf.FloorToInt(scrollRows) - (roster ? 1 : 0));
            int viewRows = Mathf.CeilToInt(Mathf.Max(Scroll.viewport.rect.height, 1080f) / height) + 2;
            int first = firstRow * columns;
            int count = Mathf.Clamp(visible.Length - first, 0, viewRows * columns);
            // A wearer can open directly at the end. Growing the pool on every row back
            // would change the modulus and move the overlapping heroes to other cards.
            // Reserve one inactive portrait above the two visible predecessors for a reverse drag.
            int poolSize = roster ? Mathf.Min(visible.Length, viewRows * columns + (compact ? 1 : 0)) : count;
            while (cards.Count < poolSize)
            {
                var card = new Card(UnityEngine.Object.Instantiate(roster ? view.RosterRow : view.BagRow, Scroll.content, false), roster);
                card.Images = images;
                if (roster) card.Button.onClick.AddListener(() => Select(card.Item));
                else BindWornRow(card);
                cards.Add(card);
            }
            firstSlot = roster ? first : 0;
            int selectedIndex = Array.IndexOf(visible, selected);
            for (int index = cards.Count - 1; index >= 0; --index)
            {
                var card = CardAt(index);
                if (index >= count)
                {
                    card.Root.gameObject.SetActive(false);
                    if (compact && first > 0 && index == cards.Count - 1 &&
                        artwork.TryGetValue(visible[first - 1].templateId, out var previous))
                        card.BindPortrait(previous.id);
                    else card.ClearArt();
                    continue;
                }
                int itemIndex = first + index;
                HeroInventoryItem item = visible[itemIndex];
                int column = itemIndex % columns;
                bool active = compact && itemIndex == selectedIndex;
                if (compact)
                {
                    FocusedRosterPresentation.Place(focusedRoster, card.Root, itemIndex, height, transferOpen && !item.canTransfer);
                }
                else if (roster)
                {
                    FocusedRosterPresentation.Reset(card.Root);
                    FocusedRosterPresentation.SetDepth(card.Root,0f);
                    card.Root.anchorMin=card.Root.anchorMax=new Vector2(.5f,1);
                    card.Root.pivot=new Vector2(.5f,1);
                    card.Root.sizeDelta=FocusedRosterScroll.CardSize;
                    card.Root.anchoredPosition=new Vector2((column-1.5f)*ExpandedColumnPitch*gridFit,-(itemIndex/columns)*height);
                    float scale=ExpandedCardScale*gridFit;
                    card.Root.localScale=new Vector3(scale,scale,1);
                }
                else
                {
                    card.Root.anchorMin = new Vector2((float)column / columns, 1);
                    card.Root.anchorMax = new Vector2((float)(column + 1) / columns, 1);
                    card.Root.pivot = new Vector2(.5f, 1f);
                    card.Root.sizeDelta = new Vector2(0f,height);
                    card.Root.anchoredPosition = new Vector2(0f, -(itemIndex / columns) * height);
                    card.Root.localScale = Vector3.one;
                }
                if (roster && scrolling && card.Root.gameObject.activeSelf && card.Item == item) continue;
                artwork.TryGetValue(item.templateId, out var art);
                card.Display(item, Name(item), Level(item), art, heroArt, active, transferOpen ? item.level : roster ? OwnedHeroPower(item) : 0);
                if (!roster)
                {
                    card.DisplayArtifact(artifacts?.EquippedCard(item.instanceId) ?? default);
                    if (equipment != null) card.DisplayGear(item.instanceId,equipment);
                }
            }
            if (compact && count > 0 && (!scrolling || orderedFocus != focus))
                FocusedRosterScroll.RaiseNearest(count, focus - first, RaiseCard);
            orderedFocus = focus;
        }

        private void RaiseCard(int index) => CardAt(index).Root.SetAsLastSibling();

        private void SetDetail()
        {
            if (!roster) return;
            if(transferOpen)
            {
                view.Title.text=locale.Resolve(TextPrefix+"heroes");
                AccountHeader.FitHelp(formHeader,view.Title);
                return;
            }
            PaintHeroActions();
            HomeHeroArt.Hero art = null;
            if (selected != null) artwork.TryGetValue(selected.templateId, out art);
            view.Title.text = selected == null ? locale.Resolve(TextPrefix + "heroes") : Name(selected);
            if(roster)AccountHeader.FitHelp(formHeader,view.Title);
            view.DetailName.text = selected == null ? "" : Name(selected);
            view.DetailLevel.text = selected == null ? "" : Level(selected);
            if (expanded) { portrait.SetVisible(false); images.Sprite(view.DetailIllustration,art?.id,CharacterSpriteUse.Detail); }
            else portraitReady = portrait.ShowWithFallbackAsync(art,images,view.DetailIllustration);
            SetSprite(view.DetailElement, art?.element);
            SetSprite(view.DetailRole, art?.role);
            SetSprite(view.DetailZodiac, art?.zodiacIcon);
            view.DetailElementName.text = DetailLabel("element", art?.elementId);
            view.DetailRoleName.text = DetailLabel("role", art?.heroClass);
            view.DetailZodiacName.text = DetailLabel("zodiac", art?.zodiac);
            for (int index = 0; index < 6; ++index)
                HeroGradeStars.Paint(view.DetailStar(index), index, selected?.stars ?? 0, selected?.awakenings ?? 0, star, awakenedStar);
            artifacts?.PaintSlot(selected);
            equipment?.PaintSlots(selected?.instanceId);
            SetDetailStats();
            RefreshGrowthOverview(art);
        }

        private string DetailLabel(string category, string value) => string.IsNullOrEmpty(value)
            ? "" : locale.Resolve(TextPrefix + category + "." + value);

        private BattleStats BaseStats(HeroInventoryItem hero)
        {
            return hero != null && artwork.TryGetValue(hero.templateId,out var art)
                ? OwnedHeroStats.BaseStats(hero,art.growth,art.awakeningSteps,heroArt.GetSpecialty(hero.templateId)) : null;
        }

        private BattleImprint[] FocusFor(HeroInventoryItem hero) =>
            hero!=null && hero.imprintSelf && artwork.TryGetValue(hero.templateId,out var art)
                ? OwnedHeroStats.Focus(art,true,hero.imprintRank) : null;

        private int OwnedHeroPower(HeroInventoryItem hero)
        {
            var basis = BaseStats(hero);
            if (basis == null) return 0;
            var (artifactStars, artifactLevel) = artifacts?.EquippedProgress(hero.instanceId) ?? (0, 0);
            if (artifactStars < 0) return 0;
            var (artifactAttack, artifactHealth) = artifacts?.EquippedStats(hero.instanceId) ?? (0, 0);
            var pieces = equipment?.Pieces(hero.instanceId) ?? Array.Empty<EquipmentPiece>();
            return OwnedHeroStats.CombatPower(OwnedHeroStats.Equipped(basis, pieces, artifactAttack, artifactHealth, FocusFor(hero)),
                artifactStars, artifactLevel);
        }

        private void SetDetailStats()
        {
            var basis = BaseStats(selected);
            var stats = basis;
            if (stats != null)
                stats = EquipmentStatCalculator.Calculate(stats,equipment?.Pieces(selected.instanceId) ?? Array.Empty<EquipmentPiece>(), FocusFor(selected));
            var (artifactAttack, artifactHealth) = selected == null
                ? (0, 0) : artifacts?.EquippedStats(selected.instanceId) ?? (0, 0);
            bool artifactKnown = artifacts == null || selected == null || artifacts.EquippedProgress(selected.instanceId).Stars >= 0;
            Paint("attack", stats?.Attack + artifactAttack, basis?.Attack, bonusKnown: artifactKnown);
            Paint("defense", stats?.Defense, basis?.Defense);
            Paint("health", stats?.MaxHealth + artifactHealth, basis?.MaxHealth, bonusKnown: artifactKnown);
            Paint("speed", stats?.Speed, basis?.Speed);
            Paint("critChance", stats?.CritChanceBp, basis?.CritChanceBp, true);
            Paint("critDamage", stats?.CritDamageBp, basis?.CritDamageBp, true);
            Paint("effectiveness", stats?.EffectivenessBp, basis?.EffectivenessBp, true);
            Paint("resistance", stats?.EffectResistanceBp, basis?.EffectResistanceBp, true);

            void Paint(string key, int? total, int? plain, bool percent = false, bool bonusKnown = true)
            {
                view.DetailStat(key).text = percent ? StatPercent(total) : StatNumber(total);
                int bonus = total.HasValue && plain.HasValue ? total.Value - plain.Value : 0;
                var label = view.DetailBonus(key);
                bool showBonus = bonusKnown && bonus > 0;
                label.text = showBonus ? (percent ? StatPercent(bonus) : StatNumber(bonus)) : "";
                label.gameObject.SetActive(showBonus);
                view.DetailBonusArrow(key).gameObject.SetActive(showBonus);
            }
        }

        private static string StatNumber(int? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
        private static string StatPercent(int? basisPoints) =>
            basisPoints == null ? "" : (basisPoints.Value / 100m).ToString("0.##", CultureInfo.InvariantCulture) + "%";

        private string Name(HeroInventoryItem item) =>
            artwork.TryGetValue(item.templateId, out var art) ? art.name : locale.Resolve(TextPrefix + "unknown_hero");

        private string Level(HeroInventoryItem item) => GameText.Format(locale, TextPrefix + "level",
            item.level.ToString(CultureInfo.InvariantCulture));

        private static void SetSprite(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite;
        }

        private sealed class Card
        {
            private readonly GameText name, level, numericLevel;
            private readonly Image portrait, selection, element, role;
            private readonly Image[] stars;
            private readonly EquipmentSlotBinder artifactSlot;
            private readonly CenteredRarityStars bagPortraitStars, artifactStars;
            private readonly Image artifactLock;
            private readonly EquipmentInventoryBinder.WornSlot[] gearSlots;
            private readonly bool roster;
            private readonly HeroRosterCard rosterCard;

            internal readonly RectTransform Root;
            internal readonly GameButton Button;
            internal HeroArtImages Images;
            internal void ClearArt() => Images.Clear(portrait);
            internal void BindPortrait(string hero) =>
                Images.RosterPortrait(portrait, hero, HeroRosterCard.FitPortrait);
            internal HeroInventoryItem Item { get; private set; }

            internal Card(GameObject instance, bool roster)
            {
                this.roster = roster;
                Root = (RectTransform)instance.transform;
                var map = instance.GetComponent<BindingMap>();
                name = map.Require<GameText>("name");
                portrait = map.Require<Image>("portrait");
                selection = map.Require<Image>("selection");
                element = map.Require<Image>("element");
                role = map.Require<Image>("role");
                stars = Enumerable.Range(0, 6).Select(index => map.Require<Image>("star" + index)).ToArray();
                Button = instance.GetComponent<GameButton>();
                string prefix = roster ? "rosterLevel" : "bagLevel";
                numericLevel = map.Require<GameText>(prefix);
                if (roster)
                {
                    rosterCard = new HeroRosterCard(map);
                    numericLevel.enabled = false;
                }
                else
                {
                    level = map.Require<GameText>("level");
                    artifactSlot = new EquipmentSlotBinder(map.Require<BindingMap>("bagArtifactSlot"));
                    bagPortraitStars = new CenteredRarityStars(stars, portrait.rectTransform);
                    artifactStars = new CenteredRarityStars(Enumerable.Range(0, 5)
                        .Select(i => map.Require<Image>("bagArtifactStar" + i)).ToArray());
                    artifactLock = map.Require<Image>("bagArtifactLock");
                    gearSlots = Enumerable.Range(0,6).Select(i => new EquipmentInventoryBinder.WornSlot(map.Require<Image>("emptyGear" + i)
                        .GetComponentInParent<BindingMap>(true))).ToArray();
                }
            }

            internal void DisplayArtifact((Sprite Portrait, int Level, int Stars, bool Locked) equipped)
            {
                artifactSlot.Set(equipped.Portrait, equipped.Level);
                artifactStars.Show(equipped.Stars);
                artifactLock.enabled = equipped.Locked;
            }

            internal void DisplayGear(string heroId, EquipmentInventoryBinder gear)
            {
                gear.PaintWornSlots(gearSlots, heroId);
            }

            // item 为英雄实例，title、levelText 为显示文字，art、catalog 为模板及名册图集。
            // selected 指示选中状态，combatPower 为当前显示值。无返回值。
            internal void Display(HeroInventoryItem item, string title, string levelText, HomeHeroArt.Hero art, HomeHeroArt catalog,
                bool selected, int combatPower)
            {
                Item = item;
                Root.name = global::AstralOath.Client.Core.NodeLabel.Format(item.instanceId);
                if (roster)
                {
                    var map = Root.GetComponent<BindingMap>();
                    HeroGradeStars.ShowImprint(map, catalog.ImprintIcon(art?.growth?.nativeStars ?? 0, item.imprintRank));
                    rosterCard.DisplayPower(title, portrait.sprite, art?.role,
                        art?.cardElement ? art.cardElement : art?.element, item.stars, combatPower, item.skillPlus, item.favorite, item.representative);
                    HeroGradeStars.ShowLock(map, item.locked ? catalog.rosterLock : null);
                }
                else
                {
                    name.text = title;
                    level.text = levelText;

                    SetSprite(element, art?.element);
                    SetSprite(role, art?.role);
                    bool max = item.level == (item.stars == 1 ? 15 : item.stars * 10);
                    numericLevel.text = max ? "M" : item.level.ToString(CultureInfo.InvariantCulture);
                    numericLevel.enabled = true;
                }
                selection.enabled = selected;
                for (int index = 0; index < stars.Length; ++index)
                    HeroGradeStars.Paint(stars[index], index, item.stars, item.awakenings, catalog.star, catalog.awakenedStar);
                bagPortraitStars?.Show(catalog.star ? item.stars : 0);
                Root.gameObject.SetActive(true);
                if(roster) BindPortrait(art?.id);
                else Images.Thumb(portrait,art?.id);
                if(!roster)foreach(var slot in Root.GetComponentsInChildren<EquipmentSlotLayout>(true))slot.EnsureLayout();
            }
        }
    }
}
