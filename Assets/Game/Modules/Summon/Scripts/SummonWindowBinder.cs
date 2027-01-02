using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Skeletons;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Summon
{
    public sealed partial class SummonWindowBinder
    {
        private const string Prefix = "summon.";
        private const string Covenant = "covenant";
        private const string Up = "iseria"; // Existing prefab binding for the featured slot.
        private const string IseriaHero = "c1024";
        private const string RaviHero = "c1019";
        private const string Bookmarks = "bookmarks";
        private const string EpicBookmarks = "epic_bookmarks";
        private const string Free = "free";
        public Func<CancellationToken,Task> OpenHelp { get; set; }
        public Func<bool, string, CancellationToken, Task> OpenInformation { private get; set; }

        private readonly CharacterUiArt characterArt;
        private HeroArtImages images;
        private CharacterArtBinding<SkeletonPlayerSource> miniature;
        private readonly SummonWindow view;
        private readonly SummonApi api;
        private readonly Dictionary<string, HomeHeroArt.Hero> heroes;
        private readonly ArtifactArtCatalog artifactArt;
        private readonly SummonPresentation presentation;
        private readonly IAssetService assets;
        private readonly ILocaleService locale;
        private readonly Func<Task> goHome;
        private readonly HashSet<string> wishHeroes = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> wishArtifacts = new HashSet<string>(StringComparer.Ordinal);

        private BindingScope screen;
        private GameToastBinder notice;
        private HeroRosterPortrait featuredPortrait, revealPortrait;
        private SummonReward displayedReward;
        private SummonSkillLoop.Player featuredSkill;
        private BindingScope featuredSkillScope;
        private Task<SummonSkillCatalog> featuredSkillCatalog;
        private string featuredSkillKey, rotationBanner;
        private int rotationIndex;
        private bool fadeNext;
        private double nextPoster = double.PositiveInfinity;
        private UIPageLayers layers;
        private GameObject openOverlay;
        public Func<GameObject,bool,Task<bool>> FadePanel { private get; set; }
        private RosterFilterControls wishFilter;
        private WindowCoordinator wishWindows;
        private HeroRosterPortrait[] wishPortraits;
        private SummonPresentation.Player player;
        private SummonState state;
        private readonly Func<int> currentChannel;
        private SummonRequest quote;
        private GameText targetWarning;
        private RectTransform groupNotice;
        private SummonReceipt lastReceipt;
        private SummonStorage storage;
        private CancellationTokenSource playback;
        private TaskCompletionSource<bool> next;
        private string bannerId;
        private Sprite iseriaBanner;
        private Sprite mysticBanner;
        private Vector2 pickupOrigin;
        private Texture iseriaBackdrop;
        private Rect iseriaBackdropUv;
        private bool busy, wantsArtifacts, onlyUnowned;

        public SummonWindowBinder(SummonWindow view, SummonApi api, HomeHeroArt heroArt, CharacterUiArt characterArt,
            ArtifactArtCatalog artifactArt, SummonPresentation presentation, IAssetService assets, ILocaleService locale, Func<Task> goHome, Func<int> currentChannel = null)
        {
            this.characterArt=characterArt ?? throw new ArgumentNullException(nameof(characterArt));
            this.view = view;
            this.api = api;
            this.artifactArt = artifactArt;
            this.presentation = presentation;
            this.assets = assets;
            this.locale = locale;
            this.goHome = goHome;
            this.currentChannel = currentChannel;
            heroes = heroArt.heroes.ToDictionary(hero => hero.id, StringComparer.Ordinal);
        }

        public Task OpenAsync(BindingScope scope) => OpenAsync(scope, null);

        /// <summary>初始化召唤页的展示资源、窗口和交互，并加载当前卡池。</summary>
        /// <param name="scope">BindingScope，管理页面事件、异步任务和资源的生命周期。</param>
        /// <param name="initial">SummonState，预读的召唤状态，传入 null 时向服务端查询。</param>
        /// <returns>Task，完成页面初始化和首轮状态读取的任务。</returns>
        public async Task OpenAsync(BindingScope scope, SummonState initial)
        {
            screen = scope;
            images=new HeroArtImages(characterArt,scope);
            scope.Add(ReleaseFeaturedSkill);
            notice = new GameToastBinder(GameToast.ForInstance(view.Panel("noticeToast")));
            var pickupPoster = view.Image(Up + "Poster");
            var pickupBackdrop = view.Raw("featuredBackdropImage");
            iseriaBanner = pickupPoster.sprite;
            var bannerScene = view.Image("moonBanner");
            mysticBanner = bannerScene.sprite;
            pickupOrigin = pickupPoster.rectTransform.anchoredPosition;
            iseriaBackdrop = pickupBackdrop.texture;
            iseriaBackdropUv = pickupBackdrop.uvRect;
            scope.Add(() =>
            {
                if (pickupPoster)
                {
                    pickupPoster.sprite = iseriaBanner;
                    pickupPoster.rectTransform.anchoredPosition = pickupOrigin;
                }
                if (bannerScene) bannerScene.sprite = mysticBanner;
                if (!pickupBackdrop) return;
                pickupBackdrop.texture = iseriaBackdrop;
                pickupBackdrop.uvRect = iseriaBackdropUv;
            });
            WatchBannerSchedule(scope);
            view.Show();
            view.BindCardLayout(scope);
            view.BindBannerScroll(scope);
            SummonResultCard.BindStyle(view.Panel("resultCardTemplate").GetComponent<BindingMap>(), scope);
            var comboLayer = GroupBox(view.Root.transform, "GroupLayer", 0, 0, 0, 0);
            comboLayer.anchorMin = Vector2.zero;
            comboLayer.anchorMax = Vector2.one;
            groupLayer = comboLayer.gameObject;
            scope.Add(ReleaseGroup);
            layers = new UIPageLayers(
                new[] { view.Panel("mainPage"), view.Panel("resultPanel"), view.Panel("revealPanel") },
                new[] { view.Panel("confirmPanel"), view.Panel("infoPanel"), view.Panel("wishPanel"), view.Panel("storagePanel"), view.Panel("settingsPanel"), groupLayer });
            ShowPanel(null);
            BindReveal(scope);
            featuredPortrait = new HeroRosterPortrait(view.Raw("upPortrait"), renderSize: 1024, positionOffset: 2000, framing: 1.04f, headFocus: .23f, matchSurfaceAspect: true);
            wishPortraits = Enumerable.Range(0, 7).Select(index => new HeroRosterPortrait(view.Raw("wishHero" + index),
                renderSize: 480, animated: true, positionOffset: 4000 + index * 1000, framing: .83f, headFocus: .30f)).ToArray();
            featuredPortrait.Attach(characterArt,scope);
            foreach(var portrait in wishPortraits) portrait.Attach(characterArt,scope);
            Canvas.willRenderCanvases += featuredPortrait.Tick;
            foreach (var portrait in wishPortraits) Canvas.willRenderCanvases += portrait.Tick;
            scope.Add(() =>
            {
                moonFaces?.Dispose();
                moonFaces = null;
                Canvas.willRenderCanvases -= featuredPortrait.Tick;
                featuredPortrait.Dispose();
                foreach (var portrait in wishPortraits)
                {
                    Canvas.willRenderCanvases -= portrait.Tick;
                    portrait.Dispose();
                }
                wishCards.Clear();
                if (!view.Root) return;
                foreach (string list in new[] { "infoHeroColumn", "infoArtifactColumn", "wishItems", "wishSelectedHeroes", "wishSelectedArtifacts", "storageItems", "resultItems" })
                    Clear(list);
                if (view.Root) view.Hide();
            });

            view.Button("back").BindBack(scope, () => busy ? Task.CompletedTask : layers.BackAsync(goHome));
            Hook("covenant", _ => ChooseBanner(Covenant));
            Hook(Up, _ => ChooseBanner(FeaturedBanner?.id));
            scope.Add(ClearExtraTabs);
            scope.Add(ReleaseMoonControls);
            Hook("moonInspect", ct => InspectMoon(0, ct));
            Hook("moonInspect2", ct => InspectMoon(1, ct));
            Hook("moonSelect", _ => SelectMoon(0));
            Hook("moonSelect2", _ => SelectMoon(1));
            Hook("single", ct => api.Pending != null ? Recover(ct) : Quote(1, SinglePayment(Banner)));
            Hook("ten", ct => api.Pending != null ? Recover(ct) : Quote(BatchCount(Banner), Payment(Banner, BatchCount(Banner))));
            Hook("free", ct => api.Pending != null ? Recover(ct) : Quote(1, Free));
            BindSummonUtilities();
            view.Button("inspectFeatured").gameObject.SetActive(false);
            Hook("inspectArtifact", InspectPickupArtifact);
            Hook("info", _ => ShowInfo());
            Hook("infoNotesTab", _ => ShowRateTab(false));
            Hook("infoHeroInspect", ct => InspectRateCard(true, ct));
            Hook("infoArtifactInspect", ct => InspectRateCard(false, ct));
            Hook("infoPreview", PreviewRateSkill);
            Hook("infoRatesTab", _ => ShowRateTab(true));
            Hook("wish", _ => ShowWishes());
            Hook("help", ct => OpenHelp?.Invoke(ct)??ShowInfo());
            BindStorage();
            Hook("confirmYes", Confirm);
            Hook("confirmNo", _ => layers.BackAsync(() => ClosePanel(screen.Token)));
            Hook("infoClose", _ => layers.BackAsync(() => ClosePanel(screen.Token)));
            Hook("wishHero", _ => ShowWishCategory(false));
            Hook("wishArtifact", _ => ShowWishCategory(true));
            Hook("wishSave", SaveWishes);
            Hook("wishUnowned", _ => { onlyUnowned = !onlyUnowned; return ShowWishCategory(wantsArtifacts); });
            Hook("wishClose", _ => layers.BackAsync(() => ClosePanel(screen.Token)));
            Hook("wishDismiss", _ => layers.BackAsync(() => ClosePanel(screen.Token)));
            Hook("wishInfo", _ => ToggleWishOverlay("wishHelp"));
            wishWindows = new WindowCoordinator(scope.Token);
            scope.Add(wishWindows.Dispose);
            await wishWindows.ShowPageAsync(_ => Task.CompletedTask);
            var filter = view.Panel("wishFilters").GetComponent<BindingMap>();
            var toggle = view.Button("wishFilter");
            wishFilter = new RosterFilterControls(filter, toggle, toggle.GetComponentInChildren<GameText>(true),
                locale, wishWindows, () => ShowWishCategory(wantsArtifacts), "summon/wish-filter", "stars",
                new[] { "stars", "name" });
            // Candidates are templates. They have no level, equipment or inventory layout.
            foreach (var key in new[] { "hideMax", "compact", "showAbility" })
                filter.Require<GameButton>(key).gameObject.SetActive(false);
            wishFilter.Bind(scope);
            Hook("wishRecommend", _ =>
            {
                wishHeroes.Clear();
                wishArtifacts.Clear();
                wishHeroes.UnionWith(state.wishHeroCandidates.Take(7));
                wishArtifacts.UnionWith(state.wishArtifactCandidates.Take(7));
                return ShowWishCategory(wantsArtifacts);
            });
            Hook("resultClose", _ => layers.BackAsync(() => ClosePanel(screen.Token)));
            Hook("resultAgain", _ => CanRepeat(Banner)
                ? Quote(lastReceipt.count, RepeatPayment(lastReceipt)) : Task.CompletedTask);

            view.Text("title").text = L("title");
            view.Text("infoTitle").text = L("info.title");
            view.Text("wishTitle").text = L("wish.title");
            view.Text("resultTitle").text = L("result.title");
            if (view.Music) player.PlayTheme(view.Music, ceremony: false);
            SetStatus(null);
            await ReadState(scope.Token,initial);
            scope.Token.ThrowIfCancellationRequested();
            if (api.Pending != null && !scope.Token.IsCancellationRequested)
                SetStatus("status.recover");
        }

        private SummonBanner Banner => state?.banners?.FirstOrDefault(item => item.id == bannerId);
        private SummonBanner FeaturedBanner => state?.banners?.FirstOrDefault(IsPickupTab);

        private async Task ReadState(CancellationToken token, SummonState initial = null)
        {
            try
            {
                state = initial ?? await api.GetAsync(token);
                token.ThrowIfCancellationRequested();
                if (Banner == null)
                    bannerId = FeaturedBanner?.id ?? Covenant;
                SetStatus(null);
            }
            catch (Exception error) when ((error is IOException or HttpRequestException) && !token.IsCancellationRequested)
            {
                Debug.LogWarning("Could not read summon state: " + error.GetType().Name + ". " + error.Message);
                SetStatus("status.error");
            }
            RenderMain();
        }

        private Task ChooseBanner(string id)
        {
            var target = state?.banners?.FirstOrDefault(candidate => candidate.id == id);
            if (target == null) return Task.CompletedTask;
            int index = id == bannerId && DisplayFeatures(target).Length > 1 ? rotationIndex + 1 : ActiveSide(target);
            return SwitchBanner(target, index);
        }

        private CharacterThumbLease moonFaces;
        private readonly Dictionary<string, CharacterArtLease<SkeletonPlayerSource>> stagedPortraits = new();

        // Leave the old banner live until both its replacement and any moon portraits
        // can be bound together. Only the incoming and visible art are held during a swap.
        private async Task SwitchBanner(SummonBanner target, int index, bool fade = false, bool force = false)
        {
            if (!force && target == Banner && rotationIndex == index) return;
            var token = screen.Token;
            var features = DisplayFeatures(target);
            string featured = features.Length > 0 ? features[index % features.Length].heroId : target.featuredHero;
            var ids = target.id == Covenant ? state.wishHeroes ?? Array.Empty<string>() : target.group?.heroIds ?? new[] { featured };
            var jobs = ids.Where(id => id != null && heroes.ContainsKey(id)).Distinct().ToDictionary(id => id,
                id => characterArt.AcquirePortraitPreviewAsync(id, screen));
            var pending = new List<Task>(jobs.Values);
            Task<CharacterThumbLease> faces = null;
            if (target.payment == SummonBanner.MysticMedals)
            {
                var pair = features.Length > 0 ? features.Select(feature => feature.heroId) : ids;
                faces = characterArt.AcquireThumbnailsAsync(pair.Where(id => id != null && heroes.ContainsKey(id)), screen);
                pending.Add(faces);
            }
            bool committed = false;
            bool stagingRoster = false;
            var previousPlayer = featuredSkill;
            if (previousPlayer != null) previousPlayer.LeavingPoster = true;
            try
            {
                await Task.WhenAll(pending);
                token.ThrowIfCancellationRequested();
                if (!state.banners.Contains(target)) return;
                if (target.id == Covenant && target != Banner)
                {
                    // Each player allocates a camera, a render target and a skeleton. Build
                    // behind the old banner so none of those frames show an empty roster.
                    stagingRoster = true;
                    int count = Math.Min(ids.Length, wishPortraits.Length);
                    for (int i = 0; i < count; i++)
                    {
                        if (ids[i] == null || !jobs.Remove(ids[i], out var prepared)) continue;
                        await wishPortraits[i].ShowAsync(heroes[ids[i]], prepared: prepared.Result);
                        if (i % 2 == 1 && i + 1 < count) await Task.Yield();
                        token.ThrowIfCancellationRequested();
                        if (!state.banners.Contains(target)) return;
                    }
                }
                foreach (var job in jobs) stagedPortraits.Add(job.Key, job.Value.Result);
                var outgoing = moonFaces;
                moonFaces = faces?.Result;
                committed = true;
                bannerId = target.id;
                rotationIndex = index;
                fadeNext = fade;
                SetStatus(null);
                try { RenderMain(); }
                finally { outgoing?.Dispose(); }
            }
            finally
            {
                if (previousPlayer != null) previousPlayer.LeavingPoster = false;
                if (!committed)
                {
                    if (stagingRoster && !token.IsCancellationRequested)
                        foreach (var portrait in wishPortraits) portrait.SetVisible(false);
                    foreach (var job in jobs.Values)
                        if (job.Status == TaskStatus.RanToCompletion) job.Result.Dispose();
                    if (faces?.Status == TaskStatus.RanToCompletion) faces.Result.Dispose();
                }
                foreach (var unused in stagedPortraits.Values) unused.Dispose();
                stagedPortraits.Clear();
            }
        }

        public Task InitialPortrait { get; private set; } = Task.CompletedTask;

        private Task ShowPortrait(HeroRosterPortrait slot, HomeHeroArt.Hero hero)
        {
            stagedPortraits.Remove(hero.id, out var prepared);
            return slot.ShowAsync(hero, prepared: prepared);
        }

        private bool painting;
        private void RenderMain()
        {
            if (painting) return;
            painting = true;
            try { PaintMain(); }
            finally { painting = false; }
        }

        private void PaintMain()
        {
            if (Banner == null) bannerId = state?.banners?.FirstOrDefault()?.id ?? Covenant;
            RefreshBannerSchedule();
            HideUnavailableBannerActions();
            var banner = Banner;
            void Balance(string key, int? value) =>
                view.Text(key).text = value?.ToString("#,0", CultureInfo.InvariantCulture) ?? "—";
            Balance("balance", state?.bookmarks);
            Balance("transmitBalance", state?.goldTransmitStones);
            Balance("moonBalance", state?.galaxyBookmarks);
            bool covenantFunds = banner?.id == Covenant && banner.allowsEpicBookmarks;
            Balance("mysticBalance", covenantFunds ? state?.epicBookmarks : state?.mysticMedals);
            RenderSummonUtilities(covenantFunds);
            Balance("skyBalance", state?.skystones);
            view.Text("bannerTitle").text = banner == null ? "" : bannerId == Covenant ? banner.title : L("banner.pickup_tag");
            if (rotationBanner != bannerId)
            {
                rotationBanner = bannerId;
                rotationIndex = ActiveSide(banner);
                fadeNext = false;
            }
            string heroId = CurrentFeature?.heroId ?? banner?.featuredHero;
            view.Text("featuredHero").text = string.IsNullOrEmpty(heroId) ? "" : Name("hero", heroId);
            view.Text("featuredHeroShadow").text = view.Text("featuredHero").text;
            view.Text("featuredArtifact").text = string.IsNullOrEmpty(banner?.featuredArtifact) ? "" : Name("artifact", banner.featuredArtifact);
            view.Text("pity").richText = true;
            view.Text("pity").text = GuaranteeHint(banner);

            bool covenant = bannerId == Covenant;
            bool pickup = !covenant && !IsGalaxy(banner) && banner?.group == null;
            view.Panel("covenantBackdrop").SetActive(covenant);
            view.Panel("upBackdrop").SetActive(pickup);
            view.Panel("wishRoster").SetActive(covenant);
            // The pickup tag and its glow are siblings of the text, behind the transparent roster.
            view.Group("featuredActorLayer").gameObject.SetActive(pickup);
            HomeHeroArt.Hero featured = null;
            if (pickup && !string.IsNullOrEmpty(heroId)) heroes.TryGetValue(heroId, out featured);
            bool mainVisible=view.Panel("mainPage").activeInHierarchy;
            if (mainVisible && featured != null) InitialPortrait = ShowPortrait(featuredPortrait, featured);
            else
            {
                InitialPortrait = Task.CompletedTask;
                featuredPortrait.SetVisible(false);
            }
            view.Panel("featuredBadges").SetActive(featured != null);
            if (featured != null)
                view.SetFeaturedGrade(banner.entries?.FirstOrDefault(e => e.kind == "hero" && e.templateId == heroId)?.stars
                    ?? featured.growth?.nativeStars ?? 5);
            SetImage(view.Image("featuredElement"), featured?.cardElement ?? featured?.element);
            SetImage(view.Image("featuredRole"), featured?.role);
            var artifact = pickup ? artifactArt.Find(banner?.featuredArtifact) : null;
            SetImage(view.Image("artifactArt"), artifact?.card);
            SetImage(view.Image("artifactEmblem"), artifact?.combatIcon);
            var artifactRole = artifact == null ? null :
                heroes.Values.FirstOrDefault(hero => hero.heroClass == artifact.template.HeroClass)?.role;
            var roleIcon = view.Image("artifactRole");
            SetImage(roleIcon, artifactRole);
            roleIcon.gameObject.SetActive(artifactRole != null);
            for (int star = 0; star < 6; star++)
                view.Panel("artifactStar" + star).SetActive(artifact != null && star < artifact.template.Stars);
            view.Panel("artifactFrame").SetActive(artifact != null && artifact.card);
            RenderBannerTabs(covenant);
            UpdateFeaturedSkill();
            RenderWishRoster(mainVisible && covenant);

            int perDraw = banner?.bookmarksPerDraw ?? 0;
            int batch = BatchCount(banner);
            bool bonus = HasBonus(banner);
            view.Text("singleLabel").text = L(bonus ? "draw.bonus" : "draw.single");
            view.Text("tenLabel").text = batch == 10 ? L("draw.ten") : F("draw.batch", batch);
            LayoutGroup(banner?.group, mainVisible);
            view.LayoutSingle(bonus, batch <= 1);
            view.Text("singlePrice").text = bonus ? L("draw.free") : perDraw.ToString(CultureInfo.InvariantCulture);
            view.Text("tenPrice").text = (perDraw * batch).ToString(CultureInfo.InvariantCulture);
            SetImage(view.Image("singleCoin"), bonus ? null : PaymentIcon(Payment(banner, 1)));
            SetImage(view.Image("tenCoin"), PaymentIcon(Payment(banner, batch)));
            if (quote != null && quote.bannerId == banner?.id) RenderQuoteCost(quote, banner);
            if (lastReceipt != null && view.Panel("resultPanel").activeSelf) RenderRepeat();
            view.Text("freeLabel").text = F("free", state?.freeRemaining ?? 0);

            bool usable = banner != null && !busy && GroupReady(banner);
            view.Button("single").interactable = usable;
            view.Button("ten").gameObject.SetActive(batch > 1);
            view.Button("ten").interactable = usable && batch > 1;
            view.Button("free").interactable = usable && HasFree(banner);
            view.Button("free").gameObject.SetActive(HasFree(banner));
            view.Button("epic").gameObject.SetActive(!IsGalaxy(banner) && !HasSelection(banner) && banner?.group == null);
            view.Button("info").interactable = banner != null;
            view.Button("help").interactable = banner != null;
            view.Button("wish").gameObject.SetActive(covenant);
            view.Button("wish").interactable = banner?.usesWishlist == true;
            int wishCount = (state?.wishHeroes?.Length ?? 0) + (state?.wishArtifacts?.Length ?? 0);
            view.Text("wishButtonLabel").text = F("wish.total", wishCount, wishCount == 14 ? "71BA24" : "E8EDF1");
        }

        private void RenderWishRoster(bool visible)
        {
            var wish = state?.wishHeroes ?? Array.Empty<string>();
            var acquired = state?.acquiredWishIds ?? state?.ownedWishIds ?? Array.Empty<string>();
            for (int index = 0; index < wishPortraits.Length; index++)
            {
                string key = "wishHero" + index;
                var card = view.Panel(key + "Card");
                if (!visible || index >= wish.Length || !heroes.TryGetValue(wish[index], out var selected))
                {
                    card.SetActive(false);
                    wishPortraits[index].SetVisible(false);
                    continue;
                }
                card.SetActive(true);
                _ = ShowPortrait(wishPortraits[index], selected);
                var ownership = view.Text(key + "Owned");
                ownership.richText = true;
                ownership.text = "<i angle=18>" + L("wish.unowned_badge") + "</i>";
                ownership.transform.parent.gameObject.SetActive(!acquired.Contains(selected.id));
                var name = view.Text(key + "Name");
                name.richText = true;
                // gacha_wish.csb uses a local ten-degree skew. Keep the main font's
                // default italic angle intact for every other screen.
                name.text = "<i angle=18>" + selected.name + "</i>";
                SetImage(view.Image(key + "Role"), selected.role);
                SetImage(view.Image(key + "Element"), selected.cardElement ?? selected.element);
            }
        }

        private bool HasFree(SummonBanner banner) =>
            banner?.dailyFree == true && state.freeAvailable && state.freeRemaining > 0;

        private string SinglePayment(SummonBanner banner) => HasBonus(banner)
            ? SummonBanner.GalaxyBonus : HasFree(banner) ? Free : Payment(banner, 1);

        // banner 为当前卡池，count 为本次抽数。返回 string 支付编号，誓约召唤优先用足额史诗书签，不混扣。
        private string Payment(SummonBanner banner, int count) =>
            banner?.id == Covenant && banner.allowsEpicBookmarks && state.epicBookmarks >= (long)count * banner.bookmarksPerDraw
            && banner.bookmarksPerDraw > 0 ? EpicBookmarks : banner?.payment ?? Bookmarks;

        private bool Accepts(SummonBanner banner, string payment, int count) => banner != null && GroupReady(banner) && (payment switch
        {
            Free => count == 1 && HasFree(banner),
            SummonBanner.GalaxyBonus => count == 1 && HasBonus(banner),
            SummonBanner.GalaxyBookmarks => IsGalaxy(banner) && count > 0 && count <= BatchCount(banner),
            EpicBookmarks => (count is 1 or 10) && banner.id == Covenant && banner.allowsEpicBookmarks,
            Bookmarks or SummonBanner.MysticMedals => (count is 1 or 10) && payment == (banner.payment ?? Bookmarks),
            _ => false
        });

        // payment 是报价货币。返回顶栏长按与召唤确认框共用的物品编号。
        private static string PaymentItemId(string payment) => payment switch
        {
            SummonBanner.MysticMedals => nameof(SummonState.mysticMedals),
            SummonBanner.GalaxyBookmarks => nameof(SummonState.galaxyBookmarks),
            EpicBookmarks => nameof(SummonState.epicBookmarks),
            _ => Bookmarks
        };

        private Sprite PaymentIcon(string payment) => payment switch
        {
            SummonBanner.MysticMedals => view.Image("mysticCoin").sprite,
            EpicBookmarks => view.Coin(true),
            SummonBanner.GalaxyBookmarks => view.Text("moonBalance").GetComponentInParent<BindingMap>(true)
                .Require<Image>("icon").sprite,
            Bookmarks => view.Coin(false),
            _ => null
        };

        private int Balance(string payment) => payment switch
        {
            SummonBanner.MysticMedals => state.mysticMedals ?? 0,
            SummonBanner.GalaxyBookmarks => state.galaxyBookmarks ?? 0,
            SummonBanner.GalaxyBonus => Banner?.bonusAvailable ?? 0,
            EpicBookmarks => state.epicBookmarks,
            Bookmarks => state.bookmarks,
            _ => 0
        };

        /// <summary>根据实际支付方式更新报价、余额、货币图标和通用物品底框。</summary>
        /// <param name="request">SummonRequest，待确认的召唤请求，含次数和支付方式。</param>
        /// <param name="banner">SummonBanner，当前卡池的价格与保底配置。</param>
        /// <returns>void，仅更新确认弹窗显示。</returns>
        private void RenderQuoteCost(SummonRequest request, SummonBanner banner)
        {
            int cost = QuoteCost(banner, request);
            int balance = Balance(request.payment);
            bool grouped = banner.group != null;
            bool first = banner.group is { locked: false };
            string currency = L(grouped && request.payment == Bookmarks ? "group.payment" : "payment." + request.payment);
            var prompt = view.Text("confirmPrompt");
            prompt.text = request.payment == SummonBanner.GalaxyBonus ? L("confirm.prompt_bonus") :
                request.count is 1 or 10 ? F(request.count == 10 ? "confirm.prompt_ten" : "confirm.prompt_single", currency) :
                F("confirm.prompt_batch", currency, request.count);
            // 保留报价与书签行的通用布局。首次确认只在问题下追加一行红字，不提前锁定目标。
            if (grouped && !targetWarning)
            {
                var sheet = view.Panel("confirmHeroRow").transform.parent;
                targetWarning = GroupLabel(sheet, "TargetWarning", L("group.first"), 30, 0, 121, 1070, 54);
                targetWarning.color = new Color32(255, 69, 59, 255);
                groupNotice = GroupBox(view.Panel("confirmPanel").transform, "GroupNotice", 0, -435, 1460, 96);
                var icon = view.Button("wishInfo").transform.GetChild(0).GetComponent<Image>().sprite;
                GroupImage(groupNotice, "Info", icon, -702, 13, 32, 32).color = new Color32(172, 183, 196, 255);
                var notes = GroupLabel(groupNotice, "Notes", L("group.notice"), 25, -109, 0, 1112, 86,
                    TMPro.TextAlignmentOptions.MidlineLeft);
                notes.color = new Color32(177, 187, 199, 255);
                var details = GroupButton(groupNotice, "GroupDetails", L("group.details"), false,
                    600, 0, 220, 82, _ => ShowInfo());
                details.image.sprite = presentation.groupBlack;
                screen.Add(() =>
                {
                    if (targetWarning) Object.Destroy(targetWarning.gameObject);
                    if (groupNotice) Object.Destroy(groupNotice.gameObject);
                });
            }
            if (targetWarning)
            {
                targetWarning.gameObject.SetActive(first);
                prompt.rectTransform.anchoredPosition = first ? Vector2.up * 33f : Vector2.zero;
                groupNotice.gameObject.SetActive(grouped);
                if (grouped)
                    groupNotice.localScale = Vector3.one * Mathf.Min(1f, ((RectTransform)groupNotice.parent).rect.width / 1460f);
            }
            view.Text("confirmCurrency").text = currency;
            view.Text("confirmCost").text = cost.ToString(CultureInfo.InvariantCulture);
            view.Text("confirmBody").text = balance < cost ? L("status.insufficient") :
                F("confirm.owned", currency, request.payment == Free ? state.freeRemaining : balance);
            string itemId = PaymentItemId(request.payment);
            SetImage(view.Image("confirmFrame"), view.CurrencyFrame(itemId));
            SetImage(view.Image("confirmCoin"), PaymentIcon(request.payment));
        }

        private Task Quote(int count, string payment)
        {
            var banner = Banner;
            if (banner == null || api.Pending != null)
            {
                SetStatus(api.Pending == null ? "status.unavailable" : "status.recover");
                return Task.CompletedTask;
            }
            if (!Accepts(banner, payment, count))
            {
                SetStatus("status.unavailable");
                return Task.CompletedTask;
            }
            quote = new SummonRequest
            {
                requestId = Guid.NewGuid().ToString("N"), bannerId = banner.id, revision = banner.revision,
                count = count, payment = payment, autoMask = state.autoMask
            };
            view.Text("confirmTitle").text = payment == SummonBanner.GalaxyBonus ? L("draw.bonus") :
                count is 1 or 10 ? L(count == 10 ? "confirm.ten" : "confirm.single") : F("confirm.batch", count);
            RenderQuoteCost(quote, banner);
            var focus = banner.group != null ? null : HasSelection(banner) ? ActiveTarget(banner) : CurrentFeature?.heroId ?? banner.featuredHero;
            bool showFeatured = !string.IsNullOrEmpty(focus);
            // The bookmark ten-draw shows only the cost and the player's balance
            // for a single pickup. Shared guarantees and mystic offers keep their row.
            bool compact = count == 10 && payment == Bookmarks && HasPickupCards;
            view.Panel("confirmHeroRow").SetActive(showFeatured && !compact);
            images.Thumb(view.Image("confirmHeroPortrait"),showFeatured ? focus : null);
            view.Text("confirmHeroName").text = !HasSelection(banner) && banner.featuredHeroes?.Length > 1
                ? banner.title : showFeatured ? Name("hero", focus) : "";
            view.Text("confirmHeroPity").richText = true;
            view.Text("confirmHeroPity").text = showFeatured ? GuaranteeHint(banner, confirmation: true) : "";
            view.LayoutConfirmation(showFeatured && !compact, payment == SummonBanner.GalaxyBonus);
            ShowPanel("confirmPanel");
            return Task.CompletedTask;
        }

        private async Task Confirm(CancellationToken token)
        {
            var request = quote;
            if (request == null) return;
            var banner = Banner;
            if (banner?.id != request.bannerId || banner.revision != request.revision || !Accepts(banner, request.payment, request.count) ||
                request.count == 1 && request.payment != SinglePayment(banner))
            {
                quote = null;
                await ReturnFromConfirmation();
                token.ThrowIfCancellationRequested();
                SetStatus("status.changed");
                return;
            }
            if (Balance(request.payment) < QuoteCost(banner, request))
            {
                notice.Show(L("status.insufficient"), screen);
                return;
            }
            quote = null;
            request.channel = currentChannel?.Invoke() ?? 1;
            drawGeneration++;
            api.Pending = request;
            await DrawPending(request, token, ReturnFromConfirmation());
        }

        // request 是 SummonRequest 已确认的抽取，token 为窗口 CancellationToken，closing 为可选的确认层退场 Task。
        // 返回 Task。请求与退场同时进行，二者都完成后才能按回执播放对应品级的演出，恢复请求无需再次退场。
        private async Task DrawPending(SummonRequest request, CancellationToken token, Task closing = null)
        {
            try
            {
                var draw = api.DrawAsync(request, token);
                if (closing != null) await Task.WhenAll(draw, closing);
                var receipt = await draw;
                token.ThrowIfCancellationRequested();
                await ShowReceipt(receipt, token);
            }
            catch (SummonRequestException error) when (error.Status >= 400 && error.Status < 500)
            {
                // The server returned a definitive rejection. A new quote must reflect the new state.
                api.Pending = null;
                await ReadState(token);
                if (error.Code == "insufficient_bookmarks" && Banner?.id == request.bannerId &&
                    Banner.revision == request.revision && Accepts(Banner, request.payment, request.count))
                {
                    await Quote(request.count, request.payment);
                    notice.Show(L("status.insufficient"), screen);
                    return;
                }
                SetStatus(error.Status == 409 ? "status.changed" : "status.rejected");
            }
            catch (Exception error) when ((error is IOException or HttpRequestException) && !token.IsCancellationRequested)
            {
                SetStatus("status.recover");
            }
        }

        private async Task Recover(CancellationToken token)
        {
            try
            {
                var pending = api.Pending;
                if (pending == null) return;
                var receipt = await api.ReceiptAsync(pending.requestId, token);
                if (receipt != null)
                    await ShowReceipt(receipt, token, recovered: true);
                else await DrawPending(pending, token);
            }
            catch (Exception error) when ((error is IOException or HttpRequestException) && !token.IsCancellationRequested)
            {
                SetStatus(api.Pending == null ? "status.error" : "status.recover");
            }
        }

        private Task ShowWishes()
        {
            if (state == null) return Task.CompletedTask;
            wishHeroes.Clear();
            wishHeroes.UnionWith(state.wishHeroes);
            wishArtifacts.Clear();
            wishArtifacts.UnionWith(state.wishArtifacts);
            onlyUnowned = false;
            wishFilter.Reset();
            ShowPanel("wishPanel");
            Canvas.ForceUpdateCanvases();
            return ShowWishCategory(false);
        }

        private Task ToggleWishOverlay(string key)
        {
            bool open = !view.Panel(key).activeSelf;
            view.Panel("wishHelp").SetActive(false);
            wishFilter.Close();
            view.Panel(key).SetActive(open);
            return Task.CompletedTask;
        }

        private Task ShowWishCategory(bool artifacts)
        {
            if (wantsArtifacts != artifacts) wishFilter.Reset();
            wantsArtifacts = artifacts;
            view.Panel("wishHelp").SetActive(false);
            RenderSelectedWishes("wishSelectedHeroes", "hero", wishHeroes);
            RenderSelectedWishes("wishSelectedArtifacts", "artifact", wishArtifacts);
            ResizeWishGrid("wishItems", false);
            var selected = artifacts ? wishArtifacts : wishHeroes;
            string kind = artifacts ? "artifact" : "hero";
            var candidates = artifacts ? state.wishArtifactCandidates : state.wishHeroCandidates;
            var known = state.ownedWishIds ?? Array.Empty<string>();
            var rows = candidates.Where(id =>
            {
                if (onlyUnowned && known.Contains(id)) return false;
                if (artifacts)
                    return wishFilter.Matches(null, artifactArt.Find(id)?.template.HeroClass, 1, 5, null);
                heroes.TryGetValue(id, out var hero);
                return wishFilter.Matches(hero?.elementId, hero?.heroClass, 1, 5, hero?.filterEffects);
            });
            if (wishFilter.Sort == "name")
            {
                var comparer = StringComparer.Create(CultureInfo.GetCultureInfo("zh-Hans"), true);
                rows = wishFilter.Ascending ? rows.OrderBy(id => Name(kind, id), comparer)
                    : rows.OrderByDescending(id => Name(kind, id), comparer);
            }
            RenderWishCards("wishItems", kind, rows, selected, false);
            foreach (bool artifactTab in new[] { false, true })
            {
                var tab = view.Button(artifactTab ? "wishArtifact" : "wishHero");
                bool active = artifactTab == artifacts;
                tab.image.color = active ? new Color32(255, 255, 255, 229) : Color.clear;
                tab.GetComponentInChildren<GameText>(true).color = active ? Color.black : new Color32(184, 188, 191, 255);
                view.Panel((artifactTab ? "wishArtifact" : "wishHero") + "Highlight").SetActive(active);
            }
            view.Text("wishCount").text = F("wish.count", wishHeroes.Count, wishArtifacts.Count);
            view.Image("wishUnownedCheck").enabled = onlyUnowned;
            bool dirty = !wishHeroes.SetEquals(state.wishHeroes) || !wishArtifacts.SetEquals(state.wishArtifacts);
            view.Text("wishCount").gameObject.SetActive(dirty);
            var save = view.Button("wishSave");
            save.interactable = wishHeroes.Count == 7 && wishArtifacts.Count == 7;
            save.gameObject.SetActive(dirty);
            bool recommended = wishHeroes.SetEquals(state.wishHeroCandidates.Take(7)) &&
                wishArtifacts.SetEquals(state.wishArtifactCandidates.Take(7));
            var recommend = view.Button("wishRecommend");
            recommend.interactable = !recommended;
            recommend.GetComponentInChildren<GameText>(true).color = recommended ? new Color32(255, 255, 255, 127) : Color.white;
            return Task.CompletedTask;
        }

        private void RenderSelectedWishes(string list, string kind, HashSet<string> selected)
        {
            ResizeWishGrid(list, true);
            RenderWishCards(list, kind, selected.OrderBy(value => value, StringComparer.Ordinal), selected, true);
        }

        // Retain unchanged GameObjects and their thumbnail leases across toggles and filtering.
        // Destroying the grid here used to leave a white frame until each image rebound.
        private readonly Dictionary<(string list, string id), BindingMap> wishCards = new();

        private void RenderWishCards(string list, string kind, IEnumerable<string> ids, HashSet<string> selected, bool chosen)
        {
            int index = 0;
            var items = view.Items(list);
            foreach (string id in ids)
            {
                if (!wishCards.TryGetValue((list, id), out var card))
                    wishCards[(list, id)] = card = CreateWishCard(list, kind, id);
                if (index != card.transform.GetSiblingIndex()) card.transform.SetSiblingIndex(index);
                ++index;
                bool marked = !chosen && selected.Contains(id);
                card.Require<Image>("icon").color = marked ? new Color32(150, 150, 150, 255) : Color.white;
                card.Require<Image>("selected").enabled = marked;
                card.Require<GameObject>("remove").SetActive(chosen && wantsArtifacts == (kind == "artifact"));
                card.gameObject.SetActive(true);
            }
            for (; index < items.childCount; ++index) items.GetChild(index).gameObject.SetActive(false);
        }

        private void ResizeWishGrid(string key, bool chosen)
        {
            var items = view.Items(key);
            var grid = items.GetComponent<GridLayoutGroup>();
            float side = (items.rect.width - (grid.constraintCount - 1) * grid.spacing.x) / grid.constraintCount;
            if (chosen) side = Mathf.Min(side, (items.rect.height - 3f * grid.spacing.y) / 4f);
            if (side > 0) grid.cellSize = new Vector2(side, side);
        }

        private BindingMap CreateWishCard(string list, string kind, string id)
        {
            bool isArtifact = kind == "artifact";
            var entry = Object.Instantiate(view.WishTemplate, view.Items(list), false);
            var bindings = entry.GetComponent<BindingMap>();
            var button = bindings.Require<GameButton>("button");
            button.onClick.AddListener(() => RunClick(_ => ToggleWish(id, isArtifact), false));
            heroes.TryGetValue(id, out var hero);
            var artifact = isArtifact ? artifactArt.Find(id) : null;
            var icon = bindings.Require<Image>("icon");
            if (isArtifact) SetImage(icon,artifact?.combatIcon);
            else images.Thumb(icon,hero?.id);
            bindings.Require<Image>("heroFrame").enabled = !isArtifact;
            var role = isArtifact && artifact != null
                ? heroes.Values.FirstOrDefault(item => item.heroClass == artifact.template.HeroClass)?.role : hero?.role;
            SetImage(bindings.Require<Image>("role"), role);
            SetImage(bindings.Require<Image>("element"), hero?.element);
            bindings.Require<GameText>("name").text = Name(kind, id);
            return bindings;
        }

        /// <summary>切换愿望单选择，达到单类上限时保留计数并显示通用底部提示。</summary>
        /// <param name="id">string，点击的英雄或神器模板编号。</param>
        /// <param name="isArtifact">bool，为真时操作神器列表，否则操作英雄列表。</param>
        /// <returns>Task，界面刷新完成或超限提示已发出。</returns>
        private Task ToggleWish(string id, bool isArtifact)
        {
            var selected = isArtifact ? wishArtifacts : wishHeroes;
            if (!selected.Remove(id))
            {
                if (selected.Count >= 7)
                {
                    notice.Show(L("wish.full"), screen);
                    return Task.CompletedTask;
                }
                selected.Add(id);
            }
            SetStatus(null);
            return ShowWishCategory(wantsArtifacts);
        }

        private async Task SaveWishes(CancellationToken token)
        {
            if (wishHeroes.Count != 7 || wishArtifacts.Count != 7)
            {
                SetStatus("status.wish_complete");
                return;
            }
            state = await api.SaveWishesAsync(wishHeroes.OrderBy(id => id, StringComparer.Ordinal).ToArray(),
                wishArtifacts.OrderBy(id => id, StringComparer.Ordinal).ToArray(), token);
            token.ThrowIfCancellationRequested();
            if (await FadeOutOverlay()) { ShowPanel(null); RenderMain(); }
        }

        private async Task OpenStorage(CancellationToken token)
        {
            storage = await api.StorageAsync(token);
            token.ThrowIfCancellationRequested();
            ShowPanel("storagePanel");
            storageBatch = false;
            storageArtifacts = storage.items?.FirstOrDefault()?.kind == "artifact";
            RenderStorage();
        }

        private const int ClaimLimit = 10;
        private bool storageArtifacts, storageBatch;
        private readonly List<SummonReward> chosenRewards = new();
        private readonly List<BindingMap> storageRows = new();
        private int? StorageRoom => storageArtifacts ? storage.artifactRoom : storage.heroRoom;
        private int StorageLimit => Mathf.Clamp(StorageRoom ?? ClaimLimit, 0, ClaimLimit);
        private bool OnStorageTab(SummonReward item) => (item.kind == "artifact") == storageArtifacts;

        private void BindStorage()
        {
            Hook("storage", OpenStorage);
            // A local choice must not repaint the featured actor or restart the
            // banner behind this modal. Only opening and claiming issue requests.
            void Local(string key, Action action)
            {
                var button = view.Button(key);
                UnityAction changed = () =>
                {
                    if (!busy && button && button.isActiveAndEnabled && button.IsInteractable()) action();
                };
                button.onClick.AddListener(changed);
                screen.Add(() => { if (button) button.onClick.RemoveListener(changed); });
            }
            Local("storageHero", () => ShowStorage(false));
            Local("storageArtifact", () => ShowStorage(true));
            Hook("storageDismiss", _ => layers.BackAsync(() => ClosePanel(screen.Token)));
            Hook("storageClose", _ => layers.BackAsync(() => ClosePanel(screen.Token)));
            Hook("storageConfirm", ClaimStorage);
            Local("storageClear", () =>
            {
                chosenRewards.Clear();
                RefreshSelection();
            });
            Local("storageBatch", () =>
            {
                storageBatch = !storageBatch;
                if (!storageBatch) chosenRewards.Clear();
                notice.Show(L(storageBatch ? "storage.batch" : "storage.single"), screen);
                RefreshSelection();
            });
            Local("storageAll", () =>
            {
                if (StorageLimit == 0)
                {
                    notice.Show(L("storage.full"), screen);
                    return;
                }
                storageBatch = true;
                chosenRewards.Clear();
                chosenRewards.AddRange(storage.items.Where(OnStorageTab).Take(StorageLimit));
                RefreshSelection();
            });
            var slots = view.Items("storageSlots");
            for (int i = 0; i < slots.childCount; i++)
            {
                int index = i;
                var slot = slots.GetChild(i).GetComponent<GameButton>();
                UnityAction remove = () =>
                {
                    if (!busy && slot && slot.isActiveAndEnabled && index < chosenRewards.Count)
                    {
                        chosenRewards.RemoveAt(index);
                        RefreshSelection();
                    }
                };
                slot.onClick.AddListener(remove);
                screen.Add(() => { if (slot) slot.onClick.RemoveListener(remove); });
            }
        }

        private void ShowStorage(bool artifacts)
        {
            if (storage == null) return;
            if (artifacts != storageArtifacts) chosenRewards.Clear();
            storageArtifacts = artifacts;
            bool any = false;
            for (int i = 0; i < storageRows.Count; i++)
            {
                bool visible = OnStorageTab(storage.items[i]);
                storageRows[i].gameObject.SetActive(visible);
                any |= visible;
            }
            view.Panel("storageHeroSelected").SetActive(!artifacts);
            view.Panel("storageArtifactSelected").SetActive(artifacts);
            view.Panel("storageEmpty").SetActive(!any);
            view.Text("storageHelp").text = L(artifacts ? "storage.artifacts" : "storage.heroes");
            view.Text("storageRoom").text = StorageRoom is int free
                ? F("storage.room", free) : F("storage.used", storageRows.Count, storage.capacity);
            SetStorageAction("storageAll", any);
            var scroll = view.Items("storageItems").GetComponentInParent<ScrollRect>(true);
            scroll.StopMovement();
            scroll.verticalNormalizedPosition = 1f;
            RefreshSelection();
        }

        private void SetStorageAction(string key, bool enabled)
        {
            var button = view.Button(key);
            button.KeepBrightnessWhenDisabled = true;
            button.interactable = enabled;
            view.Group(key + "Ink").alpha = enabled ? 1f : .32f;
        }

        private void ToggleStorage(SummonReward item)
        {
            if (!OnStorageTab(item)) return;
            if (!chosenRewards.Remove(item))
            {
                if (!storageBatch) chosenRewards.Clear();
                if (chosenRewards.Count >= StorageLimit)
                {
                    notice.Show(StorageLimit < ClaimLimit ? L("storage.full") : F("storage.limit", ClaimLimit), screen);
                    return;
                }
                chosenRewards.Add(item);
            }
            RefreshSelection();
        }

        private void RefreshSelection()
        {
            view.Panel("storageBatchOn").SetActive(storageBatch);
            view.Image("storageBatchIcon").gameObject.SetActive(!storageBatch);
            view.Text("storageCount").text = F("storage.choice", chosenRewards.Count, ClaimLimit);
            SetStorageAction("storageClear", chosenRewards.Count > 0);
            SetStorageAction("storageConfirm", chosenRewards.Count > 0);
            var slots = view.Items("storageSlots");
            for (int i = 0; i < slots.childCount; ++i)
            {
                var slot = slots.GetChild(i);
                var icon = slot.GetChild(0).GetComponent<Image>();
                slot.gameObject.SetActive(i < chosenRewards.Count);
                if (i >= chosenRewards.Count) { images.Clear(icon); continue; }
                var item = chosenRewards[i];
                if (!storageArtifacts) images.Thumb(icon, item.templateId);
                else
                {
                    images.Clear(icon);
                    SetImage(icon, artifactArt.Find(item.templateId)?.combatIcon);
                }
            }
            for (int i = 0; i < storageRows.Count; ++i)
            {
                var item = storage.items[i];
                if (!OnStorageTab(item)) continue;
                string stars = F("entry.stars", item.stars);
                storageRows[i].Require<GameText>("detail").text =
                    chosenRewards.Contains(item) ? stars + "   " + L("storage.selected") : stars;
            }
        }

        private async Task ClaimStorage(CancellationToken token)
        {
            if (chosenRewards.Count == 0 || chosenRewards.Count > StorageLimit) return;
            string[] ids = chosenRewards.Select(item => item.instanceId).ToArray();
            try
            {
                storage = await api.ClaimAsync(ids, token);
            }
            catch (SummonRequestException error) when (error.Status is 409 or 404)
            {
                // The account's free space or the library may have changed since opening.
                storage = await api.StorageAsync(token);
                token.ThrowIfCancellationRequested();
                notice.Show(L(error.Code == "inventory_full" ? "storage.full" : "status.error"), screen);
            }
            catch (Exception error) when (error is IOException or HttpRequestException)
            {
                token.ThrowIfCancellationRequested();
                notice.Show(L("status.error"), screen);
                return;
            }
            token.ThrowIfCancellationRequested();
            RenderStorage();
        }

        private void RenderStorage()
        {
            Clear("storageItems");
            storageRows.Clear();
            chosenRewards.Clear();
            view.Text("storageTitle").text = L("storage.title");
            view.Text("storageHeroLabel").text = L("entry.hero");
            view.Text("storageArtifactLabel").text = L("entry.artifact");
            view.Text("storageEmptyLabel").text = L("storage.empty");
            view.Text("storageAllLabel").text = L("storage.all");
            view.Text("storageClearLabel").text = L("storage.clear");
            view.Text("storageConfirmLabel").text = L("storage.claim");
            view.Text("storageDismissLabel").text = L("storage.dismiss");
            var parent = view.Items("storageItems");
            foreach (var item in storage.items ?? Array.Empty<SummonReward>())
            {
                var row = Object.Instantiate(view.RowTemplate, parent).GetComponent<BindingMap>();
                row.Require<GameText>("name").text = Name(item.kind, item.templateId);
                var icon = row.Require<Image>("icon");
                icon.preserveAspect = true;
                if (item.kind == "artifact") SetImage(icon, artifactArt.Find(item.templateId)?.combatIcon);
                else images.Sprite(icon, item.templateId, CharacterSpriteUse.Card);
                var button = row.Require<GameButton>("button");
                button.onClick.AddListener(() =>
                {
                    if (!busy && button && button.isActiveAndEnabled) ToggleStorage(item);
                });
                storageRows.Add(row);
            }
            ShowStorage(storageArtifacts);
        }

        private Action acquisitionVoice;
        private BattleSkillPreviewDefinition.PreviewAudio rewardAudio;

        private async Task PrepareRewardAudio(SummonReward[] rewards, CancellationToken token)
        {
            var ids = rewards.Where(item => item.kind == "hero").Select(item => item.templateId).Distinct().ToArray();
            if (ids.Length == 0) return;
            try
            {
                var stage = await LoadStage();
                token.ThrowIfCancellationRequested();
                if (!stage) return;
                var audio = await stage.PrepareAudioAsync(ids, token);
                if (token.IsCancellationRequested) { audio?.Dispose(); return; }
                rewardAudio = audio;
                if (audio != null) Canvas.willRenderCanvases += audio.Tick;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) { Debug.LogWarning("Summon voice unavailable: " + error.Message); }
        }

        private void StopRewardAudio()
        {
            acquisitionVoice?.Invoke();
            acquisitionVoice = null;
            if (rewardAudio == null) return;
            Canvas.willRenderCanvases -= rewardAudio.Tick;
            rewardAudio.Dispose();
            rewardAudio = null;
        }

        /// <summary>参数 scope 是本次窗口的资源和事件生命周期。返回 void，给卡池和自选箱绑定同一套揭晓动作、台词及跳过按钮。</summary>
        private void BindReveal(BindingScope scope)
        {
            var dialogue = new SoftTextShadow(scope);
            dialogue.Bind(view.Text("revealSpeaker"));
            dialogue.Bind(view.Text("revealQuote"));
            player = presentation.CreatePlayer(view.Effects, view.Audio);
            revealPortrait = new HeroRosterPortrait(view.Raw("revealHero"), renderSize: 1024, positionOffset: 3000, framing: 1.20f, headFocus: .26f);
            revealPortrait.Attach(characterArt, scope);
            miniature = new CharacterArtBinding<SkeletonPlayerSource>(scope, player.ShowHeroMiniature, Debug.LogException);
            Canvas.willRenderCanvases += revealPortrait.Tick;
            scope.Add(() =>
            {
                playback?.Cancel();
                StopRewardAudio();
                Canvas.willRenderCanvases -= revealPortrait.Tick;
                revealPortrait.Dispose();
                miniature.Dispose();
                player.Dispose();
            });
            Hook("skip", _ => { playback?.Cancel(); return Task.CompletedTask; }, allowBusy: true);
            Hook("next", Next, allowBusy: true);
            Hook("revealDismiss", _ => { CloseRewardDialogue(); return Task.CompletedTask; }, allowBusy: true);
            Hook("revealDetails", token => displayedReward == null || OpenInformation == null
                ? Task.CompletedTask
                : OpenInformation(displayedReward.kind == "hero", displayedReward.templateId, token), allowBusy: true);
            Hook("revealVoice", _ => { ShowRewardDialogue(); return Task.CompletedTask; }, allowBusy: true);
            view.Text("skipLabel").text = L("reveal.skip");
        }

        /// <summary>参数 receipt 为卡池回执、windowToken 随窗口取消、recovered 表示断线后恢复。返回 Task，更新余额与保底并呈现抽取结果。</summary>
        private async Task ShowReceipt(SummonReceipt receipt, CancellationToken windowToken, bool recovered = false)
        {
            if (receipt?.results == null || receipt.results.Length != receipt.count || receipt.count is < 1 or > 10)
                throw new IOException("Invalid summon receipt.");
            windowToken.ThrowIfCancellationRequested();
            // 成功的组合召唤必须返回锁定状态。回执不完整时保留原请求号，通过恢复流程重新获取权威快照。
            if (!recovered && Banner?.group != null && Banner.id == receipt.bannerId && receipt.group?.locked != true)
                throw new IOException("Missing group lock in summon receipt.");
            drawGeneration++;
            api.Pending = null;
            SetStatus(null);
            lastReceipt = receipt;
            if (recovered)
            {
                bannerId = receipt.bannerId;
                await ReadState(windowToken);
                windowToken.ThrowIfCancellationRequested();
                if (view.Music) player.PlayTheme(view.Music, ceremony: true);
                player.PlaySummary();
                ShowSummary();
                return;
            }
            if (state != null)
            {
                // 已获得记录包含转化或转入保管箱的结果，保管箱也计入持有，自动转化的结果不计入持有。
                var drawn = receipt.results.Where(r=>r!=null && r.templateId!=null && r.kind is "hero" or "artifact").ToArray();
                var owned = state.ownedWishIds ?? Array.Empty<string>();
                state.acquiredWishIds = (state.acquiredWishIds ?? owned).Union(drawn.Select(r=>r.templateId)).ToArray();
                state.ownedWishIds = owned.Union(drawn.Where(r=>!r.converted).Select(r=>r.templateId)).ToArray();
                state.bookmarks = receipt.bookmarks;
                state.epicBookmarks = receipt.epicBookmarks;
                state.drawTotal = Math.Max(state.drawTotal, receipt.drawTotal);
                state.stoneClaimed = Math.Max(state.stoneClaimed, receipt.stoneClaimed);
                state.mysticMedals = receipt.mysticMedals ?? state.mysticMedals;
                state.freeAvailable = receipt.freeAvailable;
                state.freeRemaining = receipt.freeRemaining;
                bannerId = receipt.bannerId;
                state.galaxyBookmarks = receipt.galaxyBookmarks ?? state.galaxyBookmarks;
                if (Banner != null)
                {
                    if (receipt.group != null)
                    {
                        Banner.group = receipt.group;
                        Banner.endUtc = receipt.group.drawEndUtc;
                        // 个人截止时间以服务器快照为锚点，十连后连抽不会重置计时。
                        if (ParseServerDate(receipt.group.drawEndUtc, out var end))
                        {
                            var deadline = serverOffset + end.ToUnixTimeSeconds();
                            bannerDeadlines[bannerId] = deadline;
                            nextBoundary = Math.Min(nextBoundary, deadline);
                        }
                    }
                    Banner.misses = receipt.misses;
                    Banner.fiveMisses = receipt.fiveMisses;
                    Banner.fourMisses = receipt.fourMisses;
                    Banner.bonusProgress = receipt.bonusProgress;
                    Banner.bonusAvailable = receipt.bonusAvailable;
                }
            }
            RenderMain();

            await PlayRewardsAsync(receipt.results, windowToken);
            if (windowToken.IsCancellationRequested) return;
            player.PlaySummary();
            ShowSummary();
        }

        /// <summary>参数 rewards 为服务器已发放的奖励、windowToken 为窗口取消令牌。返回 Task，只播放获得过程，不提交抽卡、不更改卡池或历史。</summary>
        private async Task PlayRewardsAsync(SummonReward[] rewards, CancellationToken windowToken)
        {
            using var sequence = CancellationTokenSource.CreateLinkedTokenSource(windowToken);
            using var audioWarmup = CancellationTokenSource.CreateLinkedTokenSource(sequence.Token);
            audioWarmup.CancelAfter(TimeSpan.FromSeconds(20));
            playback = sequence;
            var token = sequence.Token;
            ShowPanel("revealPanel");
            view.Button("skip").gameObject.SetActive(true);
            view.Button("next").gameObject.SetActive(false);
            ResetReveal();
            if (view.Music) player.PlayTheme(view.Music, ceremony: true);
            try
            {
                var ready = PrepareRewardAudio(rewards, audioWarmup.Token);
                await player.PlayOpeningAsync(rewards.Select(EffectGrade).Max(), token);
                foreach (var result in rewards.OrderBy(item => item.position))
                {
                    bool isArtifact = result.kind == "artifact";
                    heroes.TryGetValue(result.templateId, out var hero);
                    var track = isArtifact ? ArtifactTrack() : view.Image("revealArt").rectTransform;
                    await player.PlayRevealAsync(result.stars, isArtifact, token, () =>
                    {
                        FillReveal(result);
                        player.PlayCardFlip(result.stars >= 4, result.isNew);
                        if (hero != null)
                            BindMiniature(hero);
                    }, track, hero?.heroClass,
                        SetCaptionOpacity,
                        moonlight: EffectGrade(result) is SummonEffectGrade.Violet or SummonEffectGrade.VioletStars);
                    token.ThrowIfCancellationRequested();
                    if (!isArtifact && hero != null)
                    {
                        await ready;
                        token.ThrowIfCancellationRequested();
                        audioWarmup.CancelAfter(Timeout.Infinite);
                    }
                    player.PlayCardReady();
                    var step = new TaskCompletionSource<bool>();
                    next = step;
                    view.Button("next").gameObject.SetActive(true);
                    view.Text("nextLabel").text = L("reveal.next");
                    if (!isArtifact && hero != null)
                        ShowRewardDialogue();
                    using var cancel = token.Register(() => step.TrySetCanceled(token));
                    await step.Task;
                    token.ThrowIfCancellationRequested();
                    next = null;
                    view.Button("next").gameObject.SetActive(false);
                    ResetReveal();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error)
            {
#if UNITY_EDITOR
                Debug.LogWarning("Summon presentation failed: " + error);
#else
                Debug.LogWarning("Summon presentation failed: " + error.GetType().Name);
#endif
            }
            finally
            {
                audioWarmup.Cancel();
                StopRewardAudio();
                playback = null;
                next = null;
            }
            if (windowToken.IsCancellationRequested) return;
            // A skip can interrupt either the scene or the wait on a visible card.
            // No voice, portrait or live next button should survive into the summary.
            view.Button("skip").gameObject.SetActive(false);
            view.Button("next").gameObject.SetActive(false);
            if (displayedReward != null) ResetReveal();
        }

        /// <summary>关闭召唤台词或继续展示本次实抽的下一项奖励。</summary>
        /// <param name="token">CancellationToken，所属页面的取消信号。</param>
        /// <returns>Task，本次点击已处理。</returns>
        private Task Next(CancellationToken token)
        {
            if (view.Panel("revealSpeech").activeSelf)
            {
                CloseRewardDialogue();
                return Task.CompletedTask;
            }
            next?.TrySetResult(true);
            return Task.CompletedTask;
        }

        private SummonEffectGrade EffectGrade(SummonReward reward)
        {
            if (reward.stars < 4) return SummonEffectGrade.Blue;
            bool violet = reward.kind == "hero" && heroes.TryGetValue(reward.templateId, out var hero)
                && (hero.elementId is "light" or "dark");
            if (reward.stars == 4) return violet ? SummonEffectGrade.Violet : SummonEffectGrade.Gold;
            return violet ? SummonEffectGrade.VioletStars : SummonEffectGrade.GoldStars;
        }

        private void SetCaptionOpacity(float opacity)
        {
            var group = view.Group("revealCaptionFade");
            group.alpha = opacity;
            group.interactable = group.blocksRaycasts = opacity >= 1f;
        }

        // 无参数，返回 void。重置本次揭晓的角色和神器表现，恢复下一张英雄卡的原始标题布局。
        private void ResetReveal()
        {
            resetArtifactCaption?.Invoke();
            resetArtifactCaption = null;
            if (artifactTrack) artifactTrack.gameObject.SetActive(false);
            miniature?.Clear();
            images.Clear(view.Image("revealArt"));
            displayedReward = null;
            CloseRewardDialogue();
            view.Panel("revealCaption").SetActive(false);
            view.Panel("heroCaption").SetActive(false);
            view.Panel("artifactCaption").SetActive(false);
            view.Text("revealName").text = "";
            view.Text("revealStars").text = "";
            view.Text("revealLabel").text = "";
            revealPortrait.SetVisible(false);
            SetImage(view.Image("revealArt"), null);
        }

        // reward 为已发放的单次召唤结果。返回 void，按类型填充角色立绘和台词或神器卡面。
        private void FillReveal(SummonReward reward)
        {
            displayedReward = reward;
            SetCaptionOpacity(1f);
            CloseRewardDialogue();
            heroes.TryGetValue(reward.templateId, out var hero);
            var artifact = reward.kind == "artifact" ? artifactArt.Find(reward.templateId) : null;
            bool isHero = reward.kind == "hero" && hero != null;
            string name = Name(reward.kind, reward.templateId);

            view.Panel("revealCaption").SetActive(true);
            view.Panel("heroCaption").SetActive(isHero);
            view.Panel("artifactCaption").SetActive(!isHero);
            view.Panel("revealNew").SetActive(reward.isNew);
            view.Button("revealVoice").gameObject.SetActive(isHero);
            view.Text("revealName").text = name;
            view.Text("revealStars").text = "";
            view.Text("revealLabel").text = isHero ? L("reveal." + reward.templateId + ".intro") : "";
            var grade = view.Items("revealGrade");
            var label = view.Text("revealName");
            // Text length varies independently of the name box. Place the first star at the rendered name edge.
            grade.anchoredPosition = new Vector2(31f * 1.5f + label.GetPreferredValues(name).x + 8f, grade.anchoredPosition.y);
            for (int i = 0; i < 6; i++) view.Panel("revealStar" + i).SetActive(i < reward.stars);
            if (isHero)
            {
                SetImage(view.Image("revealElement"), hero.element);
                SetImage(view.Image("revealRole"), hero.role);
                SetImage(view.Image("revealZodiac"), hero.zodiacIcon);
                view.Text("revealElementText").text = L("reveal.element." + hero.elementId);
                view.Text("revealRoleText").text = L("reveal.role." + hero.heroClass);
                view.Text("revealZodiacText").text = L("reveal.zodiac." + hero.zodiac);
                view.Text("revealCV").text = L("reveal." + hero.id + ".cv");
            }

            var artwork=view.Image("revealArt");
            if (isHero) revealPortrait.ShowWithFallback(hero,images,artwork);
            else
            {
                revealPortrait.SetVisible(false);
                images.Clear(artwork);
                if (artifact != null) ShowArtifactReward(artifact);
            }
        }

        // 无参数，返回 void。首获演出和语音按钮显示当前英雄台词，资料查询统一交给详情弹板。
        private void ShowRewardDialogue()
        {
            var reward = displayedReward;
            if (reward?.kind != "hero") return;
            view.Text("revealSpeaker").text = Name(reward.kind, reward.templateId);
            view.Text("revealQuote").text = L("reveal." + reward.templateId + ".line");
            view.Panel("revealSpeech").SetActive(true);
            acquisitionVoice?.Invoke();
            acquisitionVoice = rewardAudio?.PlayAcquisition(reward.templateId);
            if (acquisitionVoice == null) player.PlayHeroVoice(reward.templateId);
        }

        private void CloseRewardDialogue()
        {
            view.Panel("revealSpeech").SetActive(false);
            acquisitionVoice?.Invoke();
            acquisitionVoice = null;
            player?.StopHeroVoice();
        }

        // 按回执顺序创建结果卡，逐张决定特效并绑定详情入口。无参数，返回 void，不修改召唤结果。
        private void ShowSummary()
        {
            Clear("resultItems");
            ShowPanel("resultPanel");
            var template = view.Panel("resultCardTemplate");
            var parent = view.Items("resultItems");
            int position = 0;
            foreach (var result in lastReceipt.results.OrderBy(item => item.position))
            {
                var row = Object.Instantiate(template, parent);
                var bindings = row.GetComponent<BindingMap>();
                heroes.TryGetValue(result.templateId, out var hero);
                var artifact = result.kind == "artifact" ? artifactArt.Find(result.templateId) : null;
                SummonResultCard.Place((RectTransform)row.transform, ++position, lastReceipt.count);
                SummonResultCard.Present(bindings, result, Name(result.kind, result.templateId), hero, artifact, images);
                var benefits = SummonResultCard.ConversionBenefits(bindings, result, presentation);
                SummonResultGlow.Attach(bindings, EffectGrade(result), result.kind == "artifact", position, presentation, benefits);
                bindings.Require<GameButton>("button").Bind(screen, token =>
                {
                    if (busy || openOverlay) return Task.CompletedTask;
                    if (OpenInformation == null)
                        throw new InvalidOperationException("Missing summon result information route.");
                    return OpenInformation(result.kind == "hero", result.templateId, token);
                });
                row.SetActive(true);
            }

            RenderRepeat();
            // 旧版回执仅记录整单合计，仍保留按张数的提示，避免将总收益重复显示在每张卡上。
            int convertedHeroes = lastReceipt.results.Count(item => item.converted && item.conversion == null && item.kind == "hero");
            int convertedArtifacts = lastReceipt.results.Count(item => item.converted && item.conversion == null && item.kind == "artifact");
            if (convertedHeroes + convertedArtifacts > 0)
                notice.Show(F("settings.summary", convertedHeroes, convertedArtifacts), screen);
        }

        private bool CanRepeat(SummonBanner banner) => banner != null && lastReceipt != null &&
            banner.id == lastReceipt.bannerId && banner.revision == lastReceipt.revision &&
            lastReceipt.payment != SummonBanner.GalaxyBonus && !HasBonus(banner) &&
            Accepts(banner, RepeatPayment(lastReceipt), lastReceipt.count);

        // 无参数，返回 void。按最新回执重算连抽资格和花费，组合池同时展示实有硬币。
        private void RenderRepeat()
        {
            var banner = Banner;
            bool canRepeat = CanRepeat(banner);
            string payment = canRepeat ? RepeatPayment(lastReceipt) : null;
            var repeat = view.Button("resultAgain");
            repeat.interactable = canRepeat;
            repeat.gameObject.SetActive(canRepeat);
            ShowRepeatGuarantee(canRepeat ? banner : null);
            var group = canRepeat ? banner.group : null;
            var reminder = repeat.transform.Find("GroupContinuation");
            if (group != null && !reminder)
            {
                var plate = GroupImage(repeat.transform,"GroupContinuation",presentation.groupBalloon,0,111,506,118);
                plate.type = Image.Type.Sliced;
                plate.color = new Color32(255,250,237,255);
                reminder = plate.transform;
                screen.Add(() => { if (plate) UnityEngine.Object.Destroy(plate.gameObject); });
                GroupImage(reminder,"Currency",presentation.groupCoin,-196,20,56,56).preserveAspect=true;
                GroupImage(reminder,"Line",null,-145,2,2,74).color=new Color32(112,96,73,120);
                var coins=GroupLabel(reminder,"Coins","",26,-196,-24,104,33);
                var caption=GroupLabel(reminder,"Caption",L("group.continue"),26,51,4,368,50);
                coins.fontSharedMaterial=coins.font.material;
                caption.fontSharedMaterial=caption.font.material;
                caption.color=coins.color=new Color32(62,49,34,255);
            }
            if (reminder)
            {
                reminder.gameObject.SetActive(group!=null);
                if (group!=null) reminder.Find("Coins").GetComponent<GameText>().text=group.coins.ToString("N0",CultureInfo.CurrentCulture);
            }
            SetImage(view.Image("resultAgainCurrency"), PaymentIcon(payment));
            view.Image("resultAgainEpicCurrency").enabled = false;
            view.Text("resultAgainPrice").text = canRepeat
                ? payment == Free ? F("free", 1) : (banner.bookmarksPerDraw * lastReceipt.count).ToString(CultureInfo.CurrentCulture) : "";
        }

        private string RepeatPayment(SummonReceipt receipt) => receipt.count == 1 ? SinglePayment(Banner) : Payment(Banner, receipt.count);

        private void Clear(string list)
        {
            var content = view.Items(list);
            if (!content) return;
            for (int i = content.childCount - 1; i >= 0; --i)
            {
                var child = content.GetChild(i).gameObject;
                if (child == view.RowTemplate) continue;
                child.SetActive(false);
                Object.Destroy(child);
            }
        }

        private void Hook(string key, Func<CancellationToken, Task> click, bool allowBusy = false)
        {
            var button = view.Button(key);
            void Call()
            {
                if (button && button.isActiveAndEnabled && button.IsInteractable())
                    RunClick(click, allowBusy);
            }
            UnityAction call = Call;
            button.onClick.AddListener(call);
            screen.Add(() => { if (button) button.onClick.RemoveListener(call); });
        }

        private async void RunClick(Func<CancellationToken, Task> click, bool allowBusy)
        {
            CancellationToken token = screen.Token;
            if (token.IsCancellationRequested || !allowBusy && busy) return;
            if (!allowBusy) busy = true;
            try { await click(token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception error) when ((error is IOException or HttpRequestException) && !token.IsCancellationRequested) { SetStatus("status.error"); }
            finally
            {
                if (!allowBusy)
                {
                    busy = false;
                    if (!token.IsCancellationRequested && view.Root && state != null && openOverlay != view.Panel("wishPanel")) RenderMain();
                }
            }
        }

        private async Task ClosePanel(CancellationToken token)
        {
            if (groupBack != null)
            {
                var back = groupBack;
                groupBack = null;
                back();
                return;
            }
            if (moonChoices != null)
            {
                await CloseMoonChoices();
                return;
            }
            if (wishWindows?.TryCloseOverlay() == true) return;
            if (!await FadeOutOverlay() || token.IsCancellationRequested) return;
            // 从报价下方进入详情时，仅收起说明页。保留报价及来源页，返回后再由确认按钮重新校验。
            if (openOverlay == view.Panel("infoPanel") && quote != null && view.Panel("confirmPanel").activeSelf)
            {
                layers.CloseOverlay();
                openOverlay = view.Panel("confirmPanel");
                return;
            }
            quote = null;
            if (lastReceipt != null)
            {
                lastReceipt = null;
                featuredSkill?.FadeInPoster(fromResult: true);
                player.Stop();
                if (view.Music) player.PlayTheme(view.Music, ceremony: false);
            }
            ShowPanel(null);
            SetStatus(null);
        }

        private async Task<bool> FadeOutOverlay()
        {
            var closing=openOverlay;
            if (!closing) return true;
            if (FadePanel!=null && !await FadePanel(closing,false)) return false;
            return closing==openOverlay && !screen.Token.IsCancellationRequested;
        }

        private void ShowPanel(string active)
        {
            notice?.Hide();
            if (openOverlay && openOverlay == groupLayer) ClearGroupPanel();
            // 神秘池选人会克隆原确认框。退出报价时还原模板，叠加详情页时则保留当前报价。
            if (groupNotice && groupNotice.gameObject.activeSelf && (active is null or "resultPanel" or "revealPanel"))
            {
                targetWarning.gameObject.SetActive(false);
                groupNotice.gameObject.SetActive(false);
                view.Text("confirmPrompt").rectTransform.anchoredPosition = Vector2.zero;
            }
            switch (active)
            {
                case null:
                    openOverlay=null;
                    layers.ShowPage(view.Panel("mainPage"));
                    break;
                case "resultPanel":
                case "revealPanel":
                    openOverlay=null;
                    layers.ShowPage(view.Panel(active));
                    break;
                case "confirmPanel":
                    openOverlay=view.Panel(active);
                    layers.ShowOverlay(openOverlay, () =>
                    {
                        quote = null;
                        return ReturnFromConfirmation();
                    });
                    if(FadePanel!=null)_=FadePanel(openOverlay,true);
                    break;
                default:
                    if (active == "infoPanel") infoBannerId = bannerId;
                    openOverlay=view.Panel(active);
                    layers.ShowOverlay(openOverlay, () => ClosePanel(screen.Token));
                    if(FadePanel!=null)_=FadePanel(openOverlay,true);
                    break;
            }
            UpdateFeaturedSkill();
            if (active != "revealPanel") { revealPortrait?.SetVisible(false); miniature?.Clear(); }
            if(active=="revealPanel" || active=="resultPanel")
            {
                foreach (var actor in groupPortraits) actor.SetVisible(false);
                featuredPortrait?.SetVisible(false);
                if(wishPortraits!=null) foreach(var portrait in wishPortraits) portrait.SetVisible(false);
            }
        }

        private async Task ReturnFromConfirmation()
        {
            if(await FadeOutOverlay())ShowPanel(lastReceipt == null ? null : "resultPanel");
        }

        private string Name(string kind, string id)
        {
            if (string.IsNullOrEmpty(id)) return L("entry.unknown");
            if (kind == "hero" && heroes.TryGetValue(id, out var hero)) return hero.name;
            if (kind == "artifact") return artifactArt.Find(id)?.template.Name ?? L("entry.unknown");
            return L("entry.unknown");
        }

        private void BindMiniature(HomeHeroArt.Hero hero)
        {
            if(hero==null) { miniature.Clear(); return; }
            var slot=miniature;
            _=slot.BindAsync(hero.id,async owner =>
            {
                var lease=await characterArt.AcquireSkeletonAsync(hero.id,CharacterSkeletonUse.Model,owner);
                lease.BeforeRelease(() => { if (slot.IsCurrent(owner)) slot.Clear(); });
                return lease.Value;
            });
        }

        private static void SetImage(Image image, Sprite sprite)
        {
            image.sprite = sprite;
            image.enabled = sprite;
        }

        private void SetStatus(string key) => view.Text("status").text = key == null ? "" : L(key);
        private string L(string key) => locale.Resolve(Prefix + key);
        private string F(string key, params object[] args) => GameText.Format(locale, Prefix + key, args);
    }
}
