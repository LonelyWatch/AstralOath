using System;
using AstralOath.Client.CharacterPresentation;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using AstralOath.Client.PlayerProfile;
using AstralOath.Client.Summon;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private readonly WindowCoordinator windows;
        private readonly UIPanelBase.Panels menus;
        private readonly ScreenFadeTransition fade;
        private readonly HomeWindow lobby;
        private readonly HomeWindowBinder home;
        private readonly ArenaDirectoryBinder directory;
        private readonly ArenaRoomBinder room;
        private readonly UIViewRegistry views;
        private readonly IAssetService assets;
        private readonly ISceneAssetService scenes;
        private readonly Transform parent;
        private readonly BindingScope lifetime;
        private readonly ILocaleService locale;
        private readonly DesktopDisplayMode desktopDisplay;
        private readonly string displayName;
        private readonly HomePagePreparation pages;
        private readonly HomeFirstReads firstReads;
        private const string MoreOverlay = "home-more";
        private readonly ArenaApi api;
        private readonly HeroInventoryApi heroInventory;
        private readonly ArtifactInventoryApi artifacts;
        private readonly EquipmentInventoryApi equipment;
        private readonly SummonApi summon;
        private readonly Uri endpoint;
        private readonly CancellationToken token;
        private readonly CancellationTokenSource navigationWork;
        private string roomId, activeDraftId;
        private BindingScope pendingSpectator;
        private string returnedRoomId, returnedDraftId;
        private bool lostFocus;
        private Task equipmentFocusRead;
        private Func<Task> refreshGmPage;

        private StartupNavigation(BindingScope lifetime, ScreenFadeTransition fade, HomeWindow homeView, ArenaDirectory directoryView,
            ArenaCreateRoom createView, ArenaRoom roomView, UIViewRegistry views, IAssetService assets, ISceneAssetService scenes, Transform parent,
            ILocaleService locale, ArenaApi api, HeroInventoryApi inventory, ArtifactInventoryApi artifacts,
            EquipmentInventoryApi equipment, SummonApi summon, Uri endpoint, string playerName, DesktopDisplayMode display)
        {
            this.api = api;
            heroInventory = inventory;
            this.artifacts = artifacts;
            this.equipment = equipment;
            this.summon = summon;
            this.endpoint = endpoint;
            this.views = views;
            this.assets = assets;
            this.scenes = scenes;
            this.parent = parent;
            this.lifetime = lifetime;
            menus = new UIPanelBase.Panels(lifetime.Token);
            this.fade = fade;
            this.locale = locale;
            desktopDisplay = display;
            displayName = playerName;
            pages = new HomePagePreparation(views, assets, parent, lifetime);
            firstReads = new HomeFirstReads(inventory, artifacts, equipment, lifetime.Token);
            summon.InventoryGranted += firstReads.ApplyGrants;
            summon.InventoryUncertain += firstReads.ReconcileInventories;
            artifacts.InventoryMayChange += firstReads.InvalidateArtifacts;
            inventory.GrowthChanged += OnHeroGrowthChanged;
            equipment.InventoryChanged += OnEquipmentChanged;
            equipment.InventoryUncertain += firstReads.ReconcileEquipment;
            lifetime.Add(() =>
            {
                summon.InventoryGranted -= firstReads.ApplyGrants;
                summon.InventoryUncertain -= firstReads.ReconcileInventories;
                artifacts.InventoryMayChange -= firstReads.InvalidateArtifacts;
                inventory.GrowthChanged -= OnHeroGrowthChanged;
                equipment.InventoryChanged -= OnEquipmentChanged;
                equipment.InventoryUncertain -= firstReads.ReconcileEquipment;
            });
            navigationWork = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            lifetime.Add(navigationWork.Dispose);
            token = navigationWork.Token;
            Application.focusChanged += OnFocusChanged;
            lifetime.Add(() => Application.focusChanged -= OnFocusChanged);
            windows = new WindowCoordinator(token);
            lifetime.Add(windows.Dispose);
            lobby = homeView;
            home = new HomeWindowBinder(homeView, locale, OpenTower, OpenMore,
                ct => OpenInventory(false, ct), display);
            arenaToastTemplate = directoryView.Toast;
            directory = new ArenaDirectoryBinder(directoryView, createView, locale, api, windows, EnterRoomAsync, ReturnHome, playerName);
            room = new ArenaRoomBinder(roomView, locale, api, windows, ReturnToDirectory, OpenDraft, OpenSpectatorAsync, createView, OpenSettings);
            directory.LoadCharacterArt = pages.CharacterArt.Get;
            room.LoadCharacterArt = pages.CharacterArt.Get;
            BattleOnlineLaunch.Returning += ReturnFromBattleAsync;
            lifetime.Add(() =>
            {
                BattleOnlineLaunch.Returning -= ReturnFromBattleAsync;
                BattleOnlineLaunch.HideSceneForShutdown();
            });
        }

        private void OnFocusChanged(bool focused)
        {
            if (!focused) { lostFocus = true; return; }
            if (!lostFocus) return;
            lostFocus = false;
            if (equipmentFocusRead == null || equipmentFocusRead.IsCompleted)
                equipmentFocusRead = RefreshEquipmentOnReturnAsync();
        }

        private async Task RefreshEquipmentOnReturnAsync()
        {
            var current = firstReads.Equipment;
            if (current == null || token.IsCancellationRequested) return;
            try { await equipment.RefreshIfChangedAsync(current.version, token); }
            catch (OperationCanceledException) { }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                Debug.LogWarning("Equipment version check: " + error.GetType().Name);
            }
        }

        internal static async Task<StartupNavigation> StartAsync(GameLaunchContext context, BindingScope owner)
        {
            var fade = new ScreenFadeTransition(owner);
            StartupNavigation navigation = null;
            await fade.RunAsync(async () => { navigation = await LoadHomeAsync(context, owner, fade); }, owner.Token);
            return navigation;
        }

        private static async Task<StartupNavigation> LoadHomeAsync(GameLaunchContext context, BindingScope owner, ScreenFadeTransition fade)
        {
            var views = new UIViewRegistry();
            views.Register<HomeWindow>();
            views.Register<HomeMoreMenu>();
            views.Register<GameSettings>();
            views.Register<HeroInventory>();
            views.Register<HelpPanel>();
            views.Register<BattleRecords>();
            views.Register<ReplayBar>();
            views.Register<SummonWindow>();
            views.Register<ArenaDirectory>();
            views.Register<ArenaCreateRoom>();
            views.Register<ArenaRoom>();
            views.Register<ArenaDraft>();
            var assets = context.Services.Get<IAssetService>();
            var locale = await ArenaLabels.LoadAsync(assets, owner, context.TextLocale, context.VoiceLocale);
            var home = await views.CreateAsync<HomeWindow>(assets, context.ViewRoot, owner);
            var directory = await views.CreateAsync<ArenaDirectory>(assets, context.ViewRoot, owner);
            var create = await views.CreateAsync<ArenaCreateRoom>(assets, context.ViewRoot, owner);
            var room = await views.CreateAsync<ArenaRoom>(assets, context.ViewRoot, owner);
            context.Services.TryGet<GameAccountSession>(out var account);
            if (DungeonCheckRequested)
                account = ReadDungeonCheckAccount(context.Services.Get<GameServerEndpoint>().Address);
            if (account == null && TowerBattleVerificationRequested && context.Services.Get<GameServerEndpoint>().Address.IsLoopback)
                account = ReadTowerVerificationAccount();
            if (account == null && ReplayCheckRequested && context.Services.Get<GameServerEndpoint>().Address.IsLoopback)
                account = ReadReplayCheckAccount();
            context.Services.TryGet<CurrentPresentation>(out var presentation);
            var api = new ArenaApi(context.Services.Get<GameServerEndpoint>().Address, owner.Token, account, null, presentation);
            owner.Add(api.Dispose);
            string name = account?.DisplayName ?? Environment.GetEnvironmentVariable("ASTRAL_ARENA_PLAYER_NAME");
            if (string.IsNullOrWhiteSpace(name))
            {
                name = PlayerPrefs.GetString("arena.guest-name", "");
                if (string.IsNullOrEmpty(name))
                {
                    name = GameText.Format(locale, "arena.guest_name", Guid.NewGuid().ToString("N").Substring(0, 6).ToUpperInvariant());
                    PlayerPrefs.SetString("arena.guest-name", name);
                    PlayerPrefs.Save();
                }
            }
            var display = context.ViewRoot.GetComponentInParent<DesktopDisplayMode>();
            var scenes = context.Services.Get<ISceneAssetService>();
            var endpoint = context.Services.Get<GameServerEndpoint>().Address;
            Task<string> Bearer(CancellationToken ct) =>
                account == null ? api.GetSessionTokenAsync(name, ct) : Task.FromResult(account.Token);

            var inventory = new HeroInventoryApi(endpoint, Bearer, owner.Token);
            var artifacts = new ArtifactInventoryApi(endpoint, Bearer, owner.Token);
            var equipment = new EquipmentInventoryApi(endpoint, Bearer, owner.Token);
            var summon = new SummonApi(endpoint, Bearer, owner.Token);
            owner.Add(inventory.Dispose);
            owner.Add(artifacts.Dispose);
            owner.Add(equipment.Dispose);
            owner.Add(summon.Dispose);
            var navigation = new StartupNavigation(owner, fade, home, directory, create, room, views, assets, scenes,
                context.ViewRoot, locale, api, inventory, artifacts, equipment, summon, endpoint, name, display);
            navigation.InstallMail(Bearer);
            navigation.InstallSocial(Bearer, account);
            if (account != null && context.Services.TryGet<LoginReturn>(out var returnToLogin))
                navigation.WatchSession(returnToLogin);
            navigation.currentPresentation=presentation;
            navigation.InstallTowerShop();
            navigation.InstallDungeons();
            context.Services.TryGet<IReplayArchives>(out navigation.replayArchives);
            navigation.InstallReplayLifecycle();
            context.Services.AddBorrowed<IAppShutdown>(navigation);
            if (MailVerificationRequested) navigation.ConfigureMailVerification(Bearer);
            if (EquipmentPlayerSmoke.EnhancementRequested || EquipmentPlayerSmoke.GrowthRequested)
                navigation.equipmentSmokeBearer = Bearer;
            await Task.WhenAll(navigation.pages.PrepareAsync(owner.Token),
                navigation.firstReads.PrepareAsync(Bearer, summon, owner.Token), navigation.PrepareMailAsync(), navigation.PrepareSocialAsync());
            navigation.ApplyProfileHeader(navigation.profileSession.Self);
            owner.Token.ThrowIfCancellationRequested();
            await navigation.ShowHome();
            if (Application.isEditor || Debug.isDebugBuild)
                await navigation.InstallDevelopmentGmAsync(Bearer);
            context.Services.Add<ILocaleService>(locale);
            context.OpenButton.gameObject.SetActive(false);
            context.StartupStatus.gameObject.SetActive(false);
            return navigation;
        }

        private async Task InstallDevelopmentGmAsync(Func<CancellationToken, Task<string>> bearer)
        {
            await Task.WhenAll(pages.Heroes.Get(), pages.Inventory.Get(), pages.Artifacts.Get());
            // The same immutable source sprites already used by mail provide the base currencies.
            // This login lease is independent of opening or closing a mail/GM window.
            var gmResourceArt = await assets.LoadAsync<GameObject>(MailWindow.Address, lifetime);
            views.Register<DevelopmentGmWindow>();
            var gmView = await views.CreateAsync<DevelopmentGmWindow>(assets, parent, lifetime);
            var client = new DevelopmentGmApi(endpoint, bearer);
            lifetime.Add(client.Dispose);
            string Name(string kind, string id)
            {
                if (kind == "hero") return pages.Heroes.Loaded?.heroes.FirstOrDefault(item => item.id == id)?.name;
                if (kind == "artifact") return pages.Artifacts.Loaded?.Find(id)?.template.Name;
                if (kind == "equipment" && id.StartsWith("training_", StringComparison.Ordinal))
                {
                    int split = id.LastIndexOf('_');
                    if (split <= "training_".Length) return id;
                    var set = id.Substring("training_".Length, split - "training_".Length);
                    var slot = id.Substring(split + 1);
                    try { return SingleSlotEquipmentBinder.ResolveSetName(locale, set) + GameText.Format(locale, "home.gear.title", locale.Resolve("home.gear." + slot)); }
                    catch (System.Collections.Generic.KeyNotFoundException) { return id; }
                }
                return null;
            }
            void Reconcile()
            {
                firstReads.ReconcileInventories();
                firstReads.ReconcileEquipment();
            }
            var binder = new DevelopmentGmWindowBinder(gmView, windows, client, locale, Name, Reconcile,
                () => refreshGmPage?.Invoke() ?? Task.CompletedTask);
            Sprite Artwork(string kind, string id)
            {
                if (kind == "hero") return null;
                if (kind == "artifact") return pages.Artifacts.Loaded?.Find(id)?.combatIcon;
                if (kind == "equipment") return pages.Heroes.Loaded?.gearCards?.TemplateIcon(id);
                var inventoryRoot = pages.Inventory.Loaded?.Root;
                if (!inventoryRoot) return null;
                return inventoryRoot.GetComponentsInChildren<Image>(true).Concat(gmResourceArt.GetComponentsInChildren<Image>(true)).Select(image => image.sprite)
                    .FirstOrDefault(sprite => sprite && SourceAssetKey.Of(sprite) == id);
            }
            binder.ConfigureArtwork(Artwork);
            binder.ConfigureRewardIcons(await OptionalRookieArt());
            binder.ConfigureCharacterArtwork(await pages.CharacterArt.Get());
            binder.ConfigureMail(mailSession, new DevelopmentGmMailApi(endpoint, bearer));
            binder.Install(lifetime);
        }

        private async Task OpenMore(CancellationToken cancellation)
        {
            if (windows.IsOverlayOpen(MoreOverlay)) { windows.CloseOverlay(MoreOverlay); return; }
            var view = await pages.More.Get();
            cancellation.ThrowIfCancellationRequested();
            if (windows.IsOverlayOpen(MoreOverlay)) return;
            // Mail and friends are overlays with headers of their own. Replacing
            // either overlay just to show a drawer loses the user's current page.
            if (windows.IsOverlayOpen(MailOverlay) || windows.IsOverlayOpen(FriendWindow.Address))
            {
                var nested = new BindingScope(cancellation);
                nested.Add(cancellation.Register(nested.Dispose).Dispose);
                try { Show(nested, nested.Dispose, null); }
                catch { nested.Dispose(); throw; }
            }
            else windows.ShowOverlay(MoreOverlay, scope =>
                Show(scope, () => windows.CloseOverlay(MoreOverlay), home.ActiveNavigation));

            void Show(BindingScope scope, Action close, RectTransform navigation)
            {
                // The drawer's button token ends when it closes. Hand off the
                // requested transition to the login lifetime before changing pages.
                Func<CancellationToken,Task> Route(Func<CancellationToken,Task> go) => ct =>
                {
                    ct.ThrowIfCancellationRequested();
                    close();
                    return go(token);
                };
                var binder = new HomeMoreMenuBinder(view, locale, Route(OpenHeroes), Route(OpenSummon), close);
                binder.ConfigureNavigation(Route(OpenTower), OpenUnavailableAsync, Route(ct => OpenInventory(false, ct)));
                binder.OpenShop = Route(ct => OpenArenaShop(ct, ReturnHome, "normal"));
                binder.OpenDungeons = Route(OpenDungeons);
                binder.OpenSettings = Route(OpenSettings);
                binder.OpenFriends = Route(OpenFriendsAsync);
                binder.Open(scope, menus, navigation, menuLaunchers);
                BindDrawerFriendDot(view, scope);
            }
        }

        private async Task OpenSettings(CancellationToken request)
        {
            var page = await pages.Settings.Get();
            request.ThrowIfCancellationRequested();
            windows.ShowOverlay(GameSettings.Address, scope =>
            {
                var binder = new GameSettingsBinder(page, locale, desktopDisplay, displayName);
                binder.Open(scope, menus, () => windows.CloseOverlay(GameSettings.Address));
            });
        }

        private Task OpenHeroes(CancellationToken request)
        {
            request.ThrowIfCancellationRequested();
            windows.CloseOverlay(MoreOverlay);
            return fade.RunAsync(() => OpenInventory(true, token), token);
        }

        internal async Task VerifySummonAsync(CancellationToken cancellation, SummonApi isolatedGuest = null)
        {
            await OpenMore(cancellation);
            var view = await ShowSummonPageAsync(cancellation, isolatedGuest);
            var bindings = view.Root.GetComponent<BindingMap>();
            bool covenant = bindings.Require<GameButton>("covenant").interactable;
            bool pickup = bindings.Require<GameButton>("iseria").IsInteractable();
            var published = await (isolatedGuest ?? summon).GetAsync(cancellation);
            var featured = Array.Find(published.banners, banner => !string.IsNullOrEmpty(banner.featuredHero));
            if (!view.Root.activeInHierarchy || !covenant || pickup != (featured != null) ||
                bindings.Require<GameButton>("iseria").gameObject.activeInHierarchy != pickup)
                throw new InvalidOperationException($"Packaged banner availability disagrees with the service. Active={view.Root.activeInHierarchy}, covenant={covenant}, pickup={pickup}, publishedPickup={featured?.id}.");

            var preview = bindings.Require<UnityEngine.UI.RawImage>("featuredSkillCanvas");
            if (featured?.featuredHero == "c1024")
            {
                var poster = bindings.Require<CanvasGroup>("featuredActorLayer");
                while (!preview.enabled || !preview.texture || poster.alpha > .05f || preview.color.a < .95f)
                    await Task.Delay(50, cancellation);
                if (!(preview.texture is RenderTexture live) || !live.IsCreated())
                    throw new InvalidOperationException("The packaged skill preview has no live battle render target.");
                Debug.Log($"ASTRAL_SUMMON_FEATURED_LIVE target={live.width}x{live.height} screen={Screen.width}x{Screen.height}");
            }
            bindings.Require<GameButton>("covenant").onClick.Invoke();
            if (preview.enabled || !bindings.Require<GameObject>("wishRoster").activeInHierarchy)
                throw new InvalidOperationException("The covenant roster did not replace the featured preview.");
            bindings.Require<GameButton>("wish").onClick.Invoke();
            bindings.Require<GameButton>("wishArtifact").onClick.Invoke();
            if (!bindings.Require<GameObject>("wishArtifactHighlight").activeInHierarchy ||
                bindings.Require<RectTransform>("wishSelectedArtifacts").childCount < 7)
                throw new InvalidOperationException("The packaged artifact wishlist did not display its selected items.");
            bindings.Require<GameButton>("wishClose").onClick.Invoke();
            while (bindings.Require<GameObject>("wishPanel").activeInHierarchy)
            {
                cancellation.ThrowIfCancellationRequested();
                await Task.Yield();
            }
            cancellation.ThrowIfCancellationRequested();
            if (isolatedGuest != null) await SummonPlayerSmoke.VerifyResultResizeAsync(bindings, cancellation);
        }

        private Task OpenSummon(CancellationToken cancellation) => ShowSummonPageAsync(cancellation);

        private async Task<SummonWindow> ShowSummonPageAsync(CancellationToken cancellation, SummonApi isolatedGuest = null)
        {
            SummonWindow view = null;
            await fade.RunAsync(async () =>
            {
                var heroes = pages.Heroes.Get();
                var artifacts = pages.Artifacts.Get();
                var presentation = pages.Presentation.Get();
                var window = pages.Summon.Get();
                var characterLoad = pages.CharacterArt.Get();
                var ready = Task.WhenAll(heroes, artifacts, presentation, window, characterLoad);
                if (!ready.IsCompleted)
                {
                    // These loads belong to the login and can be reused after an abandoned entry.
                    var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    using var registration = cancellation.Register(() => cancelled.TrySetResult(true));
                    await Task.WhenAny(ready, cancelled.Task);
                }
                cancellation.ThrowIfCancellationRequested();
                await ready;
                view = await window;
                var heroArt = await heroes;
                var characterArt = await characterLoad;
                var artifactArt = await artifacts;
                var summonPresentation = await presentation;
                await ShowPageWithMail(async scope =>
                {
                    var binder = new SummonWindowBinder(view, isolatedGuest ?? summon, heroArt, characterArt, artifactArt, summonPresentation, assets, locale, ReturnHome, () => chatSession?.Channel ?? 1);
                    HeaderItems(scope).BindSummon(view.Root.GetComponent<BindingMap>(), () => binder.SharedHeaderItemId);
                    binder.StoneGranted = ShowStoneReward;
                    binder.OpenHelp = ct => ShowHelpAsync("infogach_1", ct);
                    binder.OpenInformation = (hero, id, ct) => OpenCatalogInformationAsync(hero, id, ct, showArtifactMaximum: true);
                    binder.FadePanel = WindowFade.ForPanels(scope.Token);
                    reconcileMailPage = binder.RefreshExternalAsync;
                    refreshGmPage = async () => { await binder.RefreshExternalAsync(scope.Token); await mailSession.RefreshAsync(scope.Token); };
                    scope.Add(() => { refreshGmPage = null; reconcileMailPage = null; });
                    await binder.OpenAsync(scope, isolatedGuest == null ? firstReads.TakeSummon() : null);
                    await WaitForPortraitAsync(binder.InitialPortrait, scope.Token);
                }, waitForReadyFrame: true);
            }, cancellation);
            return view;
        }

        /// <summary>应用装备回执。updated 为服务端装备与材料快照，返回 void，金币变化时同步各页共用的钱包。</summary>
        private void OnEquipmentChanged(EquipmentInventorySnapshot updated)
        {
            firstReads.ApplyEquipment(updated);
            if (updated.materials != null && mailSession != null && mailSession.Summary?.balances?.gold != updated.materials.gold)
                _ = RefreshAccountWalletAsync(token);
        }

        private void OnHeroGrowthChanged()
        {
            firstReads.ReconcileInventories();
            if (mailSession != null && !token.IsCancellationRequested) _ = RefreshGrowthBalance();

            async Task RefreshGrowthBalance()
            {
                try { await mailSession.RefreshAsync(token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception e) { Debug.LogWarning("Hero growth balance refresh: " + e.GetType().Name); }
            }
        }

        private static async Task WaitForPortraitAsync(Task drawing, CancellationToken page)
        {
            // Slow art may still finish on its own page. Never strand the player under the curtain.
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(page);
            limit.CancelAfter(TimeSpan.FromSeconds(3));
            try { await WaitForPageLoadAsync(drawing, limit.Token); }
            catch (OperationCanceledException) when (!page.IsCancellationRequested && limit.IsCancellationRequested) { }
        }

        // stars 为获得的英雄星级，ct 为背包取消令牌，window 可指定副本浮层内独立的窗口。
        // 返回 Task<SummonWindowBinder>，在同一加载期限内取得通用选择和揭晓所需资源。
        private async Task<SummonWindowBinder> TicketPresenter(int stars, CancellationToken ct, Task<SummonWindow> window = null)
        {
            window ??= pages.Summon.Get();
            var effects = pages.Presentation.Get();
            var art = pages.Heroes.Get();
            var characters = pages.CharacterArt.Get();
            var relics = pages.Artifacts.Get();
            using var loading = CancellationTokenSource.CreateLinkedTokenSource(ct);
            loading.CancelAfter(TimeSpan.FromSeconds(30));
            await WaitForPageLoadAsync(Task.WhenAll(window, effects, art, characters, relics), loading.Token);
            ct.ThrowIfCancellationRequested();
            return new SummonWindowBinder(window.Result, summon, art.Result, characters.Result, relics.Result,
                effects.Result, assets, locale, ReturnHome)
            {
                OpenInformation = (hero, id, cancel) => OpenCatalogInformationAsync(hero, id, cancel, heroStars: stars, showArtifactMaximum: true)
            };
        }

        // choice 包含药剂和可用英雄，ct 随背包关闭取消，portal 指向副本背包所在的画布（大厅为空）。
        // 返回 Task，等待选择结束，离开时释放临时窗口和预览资源。
        private async Task ShowPotionChoiceAsync(PotionChoice choice, CancellationToken ct, Transform portal = null)
        {
            using var scope = new BindingScope(ct);
            var presenter = await TicketPresenter(0, ct, portal ? views.CreateAsync<SummonWindow>(assets, portal, scope) : null);
            choice.Inspect = (hero, cancel) => OpenCatalogInformationAsync(true, hero.templateId, cancel,
                hero.level, hero.stars, hero.awakenings, heroInstanceId: hero.instanceId, infoRoot: portal);
            await presenter.OpenPotionAsync(scope, choice);
        }

        // binder（HeroInventoryBinder）为当前窗口，roster（bool）选择英雄或背包，scope（BindingScope）管理页面生命周期。
        // rewards（RookieRewardArt）补充预制体外的物品图标。heroes、artifacts、equipment 为三类初始库存快照。
        // 返回 Task，图标绑定后完成首次装载。英雄页的刻印解锁与背包共用同一物品库。
        internal static Task OpenInventoryPage(HeroInventoryBinder binder, bool roster, BindingScope scope,
            RookieRewardArt rewards, HeroInventorySnapshot heroes, ArtifactInventorySnapshot artifacts,
            EquipmentInventorySnapshot equipment)
        {
            scope.Token.ThrowIfCancellationRequested();
            if (rewards) binder.ExtraItemIcon = rewards.Icon;
            return binder.OpenAsync(roster, scope, heroes, artifacts, equipment);
        }

        // roster（bool）选择英雄或背包，cancellation（CancellationToken）控制导航。返回 Task，首次展示完成时结束。
        private async Task OpenInventory(bool roster, CancellationToken cancellation)
        {
            var view = await pages.Inventory.Get();
            var art = await pages.Heroes.Get();
            var artifactArt = await pages.Artifacts.Get();
            var characterArt = await pages.CharacterArt.Get();
            cancellation.ThrowIfCancellationRequested();
            using var backdrop = !roster && lobby.Root.activeInHierarchy ? new BindingScope(token) : null;
            if (backdrop != null) home.KeepStage(backdrop);
            Task Present() => ShowPageWithMail(async scope =>
            {
                Func<Task> back = ReturnHome;
                if (!roster) back = async () =>
                {
                    using var returning = new BindingScope(token);
                    home.KeepStage(returning);
                    await BlendBagAsync(view.Root, scope.Token, returning, opening: false);
                    scope.Token.ThrowIfCancellationRequested();
                    await ShowHome();
                };
                HeaderItems(scope).BindEnhancement(view.Root.GetComponent<BindingMap>());
                var binder = new HeroInventoryBinder(view, art, characterArt, locale, firstReads.ReadHeroesAsync, back,
                    artifactArt, artifacts, firstReads.ReadArtifactsAsync, equipment, firstReads.ReadEquipmentAsync, growthApi: heroInventory)
                {
                    LevelVoiceAssets = assets,
                    TransferReward = ShowTransferReward,
                    OpenPotionChoice = (choice, ct) => ShowPotionChoiceAsync(choice, ct),
                    OpenChoice = async (options, owned, confirmationTemplate, redeem, ct) =>
                    {
                        using var book = new BindingScope(ct);
                        var choice = await TicketPresenter(5, ct);
                        if (options.kind == "artifact")
                        {
                            var artifactsOwned = await firstReads.ReadArtifactsAsync(ct);
                            ct.ThrowIfCancellationRequested();
                            owned = artifactsOwned.artifacts.Select(row => row.templateId).ToArray();
                        }
                        await choice.OpenChoiceAsync(book, options, owned, confirmationTemplate, async (id, cancel) =>
                        {
                            var granted = await redeem(id, cancel);
                            firstReads.ReconcileInventories();
                            return granted;
                        });
                    },
                    TicketReceived = async (receipt, ct) =>
                    {
                        bool isNew = receipt.kind == "hero"
                            ? firstReads.Heroes?.heroes?.Any(item => item.templateId == receipt.templateId) == false
                            : firstReads.Artifacts?.artifacts?.Any(item => item.templateId == receipt.templateId) == false;
                        firstReads.ReconcileInventories();
                        using var reveal = new BindingScope(ct);
                        var presenter = await TicketPresenter(receipt.stars, ct);
                        await presenter.PlayTicketAsync(reveal, receipt, isNew);
                    },
                    RepresentativeChanged = ct => profileSession.ReadAsync(null,ct),
                    SpecialtyTransition = fade.RunAsync
                };
                var rewards = await OptionalRookieArt();
                scope.Token.ThrowIfCancellationRequested();
                helpShortcut=()=>binder.HelpShortcut;
                scope.Add(()=>helpShortcut=null);
                reconcileMailPage = binder.RefreshExternalAsync;
                refreshGmPage = async () => { await binder.RefreshExternalAsync(scope.Token); await mailSession.RefreshAsync(scope.Token); };
                scope.Add(() => { refreshGmPage = null; reconcileMailPage = null; });
                var loading = OpenInventoryPage(binder, roster, scope, rewards, firstReads.Heroes, firstReads.Artifacts, firstReads.Equipment);
                if (backdrop != null)
                    await Task.WhenAll(loading, BlendBagAsync(view.Root, scope.Token, backdrop, opening: true));
                else await loading;
                if (roster) await WaitForPortraitAsync(binder.InitialPortrait, scope.Token);
            }, waitForReadyFrame: backdrop == null);

            // Only a live lobby can stay behind the translucent bag. All other routes
            // must finish binding the replacement before its blue backdrop is visible.
            if (!roster && backdrop == null) await fade.RunCoveredAsync(Present, cancellation);
            else await Present();
        }

        // The lobby sits behind the bag. Its old page bindings are already gone, so it
        // can be used as a non-interactive backdrop without capturing another texture.
        private async Task BlendBagAsync(GameObject bag, CancellationToken page, BindingScope stage, bool opening)
        {
            page.ThrowIfCancellationRequested();
            var backdrop = lobby.Root;
            if (!backdrop.TryGetComponent<CanvasGroup>(out var below)) below = backdrop.AddComponent<CanvasGroup>();
            if (!bag.TryGetComponent<CanvasGroup>(out var sheet)) sheet = bag.AddComponent<CanvasGroup>();
            bool input = below.interactable, raycasts = below.blocksRaycasts, bagInput = sheet.interactable;
            float opacity = sheet.alpha;
            bool restored = false;
            void Restore()
            {
                if (restored) return;
                restored = true;
                if (below)
                {
                    below.interactable = input;
                    below.blocksRaycasts = raycasts;
                }
                if (opening || page.IsCancellationRequested) stage.Dispose();
                if (sheet)
                {
                    sheet.alpha = opacity;
                    sheet.interactable = bagInput;
                }
            }

            // Restore before another page can claim either root, even if it opens in this frame.
            using var cancellation = page.Register(Restore);
            try
            {
                below.interactable = below.blocksRaycasts = sheet.interactable = false;
                float t = 0f;
                double start = Time.unscaledTimeAsDouble;
                int lastFrame = Time.frameCount;
                while (!restored && sheet)
                {
                    sheet.alpha = opacity * (opening ? t : 1f - t);
                    if (t >= 1f) break;
                    await Task.Yield();
                    if (Time.frameCount == lastFrame) continue;
                    lastFrame = Time.frameCount;
                    t = WindowFade.CurtainProgress(t, (float)((Time.unscaledTimeAsDouble - start) / .14));
                }
            }
            finally { Restore(); }
        }

        private Task OpenDirectory(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            return ReturnToDirectory();
        }

        private Task OpenRoom(ArenaRoomState state, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (state?.room == null) throw new InvalidOperationException("Arena room response is missing.");
            CancelPendingSpectator();
            roomId = state.room.id;
            StartRoomNotices(roomId);
            activeDraftId = null;
            return ShowPageWithMail(scope => room.OpenAsync(state, scope));
        }

        private async Task OpenDraft(ArenaDraftState state)
        {
            if (state.roomId != roomId || state.phase == "battle" && returnedDraftId != null &&
                state.roomId == returnedRoomId && state.id == returnedDraftId) return;
            var loading = new BindingScope(token);
            var release = lifetime.Add(loading.Dispose);
            try
            {
                // Wait for the draft art without adding its model pages to initial home loading.
                var draftView = await views.CreateAsync<ArenaDraft>(assets, parent, loading);
                var draftArt = await assets.LoadAsync<ArenaDraftArt>(ArenaDraftArt.Address, loading);
                var heroArt = state.ownedHeroes?.Any(h => h != null && (h.imprintRank > 0 || h.locked)) == true ? await pages.Heroes.Get() : null;
                var characterArt = await pages.CharacterArt.Get();
                loading.Token.ThrowIfCancellationRequested();
                if (roomId != state.roomId) return;
                await ShowPageWithMail(scope =>
                {
                    activeDraftId = state.id;
                    scope.Add(loading.Dispose);
                    scope.Add(release);
                    var draft = new ArenaDraftBinder(draftView, api, locale, draftArt, characterArt, windows, assets, scenes, ReopenRoomAsync);
                    if (heroArt)
                    {
                        draft.ImprintIcon = heroArt.ImprintIcon;
                        draft.RosterLock = heroArt.rosterLock;
                    }
                    draft.BattleActions = CreateBattleActions();
                    scope.Add(draft.Dispose);
                    return draft.OpenAsync(state, scope);
                });
                loading = null;
            }
            finally
            {
                if (loading != null) { release(); loading.Dispose(); }
            }
        }

        private Task EnterRoomAsync(ArenaRoomState state, CancellationToken request)
        {
            returnedRoomId = null;
            returnedDraftId = null;
            return OpenRoom(state, request);
        }

        private async Task OpenSpectatorAsync(SpectatorSession observer)
        {
            var current = observer.Current;
            if (current.RoomId != roomId || current.RoomId == returnedRoomId && current.DraftId == returnedDraftId)
            { observer.Dispose(); return; }
            CancelPendingSpectator();
            var loading = new BindingScope(token);
            pendingSpectator = loading;
            var release = lifetime.Add(loading.Dispose);
            bool pageOwnsLoading = false, opened = false;
            try
            {
                var characterArt = await pages.CharacterArt.Get();
                loading.Token.ThrowIfCancellationRequested();
                await SpectatorFlow.OpenAsync(observer, assets, scenes, characterArt, parent, locale, open =>
                {
                    loading.Token.ThrowIfCancellationRequested();
                    if (pendingSpectator != loading || roomId != current.RoomId)
                        throw new OperationCanceledException("The source room no longer owns this observer opening.");
                    return ShowPageWithMail(async scope =>
                    {
                        // The ordinary page switch closes the old room. Transfer
                        // only after the liveness check, and clear the pending slot
                        // before the new observer can return/open another page.
                        loading.Token.ThrowIfCancellationRequested();
                        pendingSpectator = null;
                        scope.Add(loading.Dispose); scope.Add(release);
                        pageOwnsLoading = true;
                        activeDraftId = current.DraftId;
                        await open(scope);
                    });
                }, ReturnFromSpectatorAsync, loading.Token, SocialLabels.Realm);
                opened = true;
            }
            catch (OperationCanceledException) when (loading.Token.IsCancellationRequested && !token.IsCancellationRequested) { }
            finally
            {
                if (pendingSpectator == loading) pendingSpectator = null;
                if (!pageOwnsLoading) { release(); loading.Dispose(); }
                if (!opened) observer.Dispose();
            }
        }

        private void CancelPendingSpectator()
        {
            var pending = pendingSpectator;
            pendingSpectator = null;
            pending?.Dispose();
        }

        private Task ReturnFromSpectatorAsync()
        {
            returnedRoomId = roomId;
            returnedDraftId = activeDraftId;
            return ReopenRoomAsync();
        }

        private async Task ReopenRoomAsync()
        {
            try { await OpenRoom(await api.GetAsync(roomId, token), token); }
            catch (ArenaRequestException) { await ReturnToDirectory(); }
        }

        // 根据当前会话提供战斗窗口入口。无参数，返回只由该场景持有的 BattleHudActions。
        private BattleHudActions CreateBattleActions() => new BattleHudActions
        {
            Chat = chatSession == null ? null : OpenChannelAsync,
            Help = (root, owner) => OpenHelpPanel("contents_1", owner, root),
            Return = () => ExitResultAsync(false)
        };

        // lobby 表示从副本直接回大厅。返回切换任务，黑幕覆盖目标页数据准备、原场景卸载及首帧布局。
        private Task ExitResultAsync(bool lobby) => fade.RunAsync(async () =>
        {
            if (lobby)
            {
                string old = dungeonBattleId;
                dungeonBattleId = null;
                try { await BattleOnlineLaunch.ExitAsync(); }
                catch { dungeonBattleId = old; throw; }
                dungeonResultScope?.Dispose();
                dungeonResultScope = null;
                await ShowHome();
            }
            else await BattleOnlineLaunch.ExitAsync();
            token.ThrowIfCancellationRequested();
            Canvas.ForceUpdateCanvases();
            await Task.Yield();
        }, token);

        // 无参数，返回 Task。在卸载战斗前恢复副本、回放记录、竞技场塔或仍有权限访问的模拟战页面。
        private async Task ReturnFromBattleAsync()
        {
            if(replayStopping || suppressDungeonReturning)return;
            if(dungeonBattleId!=null && !token.IsCancellationRequested)
            {
                string id=dungeonBattleId;dungeonBattleId=null;
                dungeonResultScope?.Dispose();dungeonResultScope=null;
                if(dungeonFinal==null)
                {
                    try{await ReadFeature<DungeonReceipt>("/api/dungeons/battles/"+id+"/abandon","{}",token);}
                    catch(System.IO.IOException error){Debug.LogWarning("Dungeon abandon was not acknowledged: "+error.GetType().Name);}
                }
                firstReads.ReconcileInventories();firstReads.ReconcileEquipment();
                if(dungeonFinal!=null)await ShowDungeons(token,dungeonStage);
                else await ShowDungeonReady(dungeonStage,token);
                await RefreshRankAccountAsync(token);
                return;
            }
            if (replayStopping || replayLaunch != null && !replayLaunch.IsCompleted) return;
            if (returnToRecords && !token.IsCancellationRequested)
            {
                await ShowBattleRecordsAsync(token, waitForReadyFrame: false, fromSimulation: recordsFromSimulation);
                return;
            }
            if (returnToTower && !token.IsCancellationRequested)
            {
                string battleId = towerBattleToReturn;
                towerBattleToReturn = null;
                var oldRank = profileSession.Self?.rank;
                var oldCap = mailSession?.Summary?.energy?.naturalCap;
                await ShowTowerAsync(token, waitForReadyFrame: false, lastBattleId: battleId);
                await RefreshRankNoticeAsync(battleId, oldRank, oldCap);
                return;
            }
            if (token.IsCancellationRequested || string.IsNullOrEmpty(roomId)) return;
            if (!string.IsNullOrEmpty(activeDraftId))
            {
                returnedRoomId = roomId;
                returnedDraftId = activeDraftId;
            }
            try
            {
                var membership = await api.CurrentAsync(token);
                token.ThrowIfCancellationRequested();
                if (membership?.room != null)
                    await OpenRoom(membership, token);
                else
                    await ShowDirectory(directory.OpenAfterBattleAsync);
            }
            catch (ArenaRequestException) when (!token.IsCancellationRequested)
            {
                // 恢复失败可能是模拟战资格已失效，不要在旧战斗场景后面先展示目录。
                ClearRoomNavigation();
                await ShowTowerAsync(token, waitForReadyFrame: false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }

        // fromSimulation（bool）标记模拟战入口，api（ArenaApi）按服务端资格查询当前房间，tower（Func<Task>）打开普通竞技场。
        // simulation（Func<ArenaRoomState, Task>）接收已有房间或空值，request（CancellationToken）随页面或会话取消。
        // 返回 Task，确认资格后只进入一处。普通竞技场的战报返回不触发模拟战请求。
        private static async Task ReturnToArenaAsync(bool fromSimulation, ArenaApi api, Func<Task> tower,
            Func<ArenaRoomState, Task> simulation, CancellationToken request)
        {
            request.ThrowIfCancellationRequested();
            ArenaRoomState membership = null;
            if (fromSimulation)
            {
                try { membership = await api.CurrentAsync(request); }
                catch (ArenaRequestException) { fromSimulation = false; }
                request.ThrowIfCancellationRequested();
            }
            await (fromSimulation ? simulation(membership) : tower());
        }

        // membership（ArenaRoomState）为服务端确认的房间，空值表示没有房间。返回 Task，直接恢复房间或读取目录列表。
        private Task OpenSimulationAsync(ArenaRoomState membership) => membership == null
            ? ShowDirectory(directory.OpenConfirmedAsync)
            : EnterRoomAsync(membership, token);

        // 无参数，返回 Task。离开房间或恢复失败时先解除旧房间监听，再按当前资格决定是否恢复目录。
        private Task ReturnToDirectory()
        {
            ClearRoomNavigation();
            return ReturnToArenaAsync(true, api, () => OpenTower(token), OpenSimulationAsync, token);
        }

        // open（Func<BindingScope, Task>）是已通过资格检查的目录打开回调。返回 Task，在新页面作用域内初始化目录。
        private Task ShowDirectory(Func<BindingScope, Task> open)
        {
            ClearRoomNavigation();
            return ShowPageWithMail(open);
        }

        // 无参数，返回 void。取消旧观战请求及房间消息，避免迟到的响应重新打开已退出的选禁页。
        private void ClearRoomNavigation()
        {
            CancelPendingSpectator();
            roomId = null;
            StartRoomNotices(null);
            activeDraftId = null;
        }

        private Task ReturnHome() =>
            fade.RunAsync(() => ShowPageWithMail(OpenHomeWithProfileAsync, waitForReadyFrame: true), token);

        private Task ShowHome() => ShowPageWithMail(OpenHomeWithProfileAsync);
    }
}
