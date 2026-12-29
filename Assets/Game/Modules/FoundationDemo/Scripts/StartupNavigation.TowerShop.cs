using System;
using AstralOath.Client.CharacterPresentation;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using AstralOath.Client.Shop;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Scripting;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        // Bridge the shop quote to the same read-only equipment view used for drops.
        internal sealed class ShopGearPreview : IShopEquipmentPreview
        {
            readonly BindingMap browser, view;
            readonly GearCardArt cards;
            readonly ILocaleService copy;
            readonly CanvasGroup input;
            readonly RectTransform layer;

            /// <summary>创建商店专用的通用装备预览副本。owner 管理预览生命周期，layer 是目录或确认框的挂载层，
            /// dismiss 关闭点击预览，browser 是背包装备模板，cards 提供装备图，copy 提供文案。构造函数无返回值。</summary>
            internal ShopGearPreview(BindingScope owner, RectTransform layer, Action dismiss,
                BindingMap browser, GearCardArt cards, ILocaleService copy)
            {
                this.browser=browser;
                this.layer=layer;
                this.cards=cards;
                this.copy=copy;
                view=UnityEngine.Object.Instantiate(browser.Require<BindingMap>("singleSlot"),layer,false);
                view.gameObject.SetActive(false);
                owner.Add(()=>{ if(view)UnityEngine.Object.Destroy(view.gameObject); });
                input=view.TryGetComponent<CanvasGroup>(out var group) ? group : view.gameObject.AddComponent<CanvasGroup>();
                // 同一登录下的背包弹板可能刚淡出。只重置副本，长按穿透和点击关闭仍由外层 input 控制。
                if(view.Require<GameObject>("popup").TryGetComponent<CanvasGroup>(out var popup))
                {
                    popup.alpha=1f;
                    popup.interactable=true;
                }
                var close=view.Require<GameButton>("dismiss");
                close.image.color=Color.clear;
                close.BindForWindow(owner,dismiss);
            }

            public void Hide() { if(view)view.gameObject.SetActive(false); }

            public void Show(ShopEquipmentDto equipment,RectTransform origin,bool held)
            {
                var piece=new EquipmentInventoryItem
                {
                    instanceId=string.Empty, templateId=equipment.templateId, slot=equipment.slot,
                    setId=equipment.setId, grade=equipment.grade, itemLevel=equipment.itemLevel,
                    enhanceLevel=equipment.enhanceLevel, mainStat=Value(equipment.mainStat),
                    substats=equipment.substats.Select(Value).ToArray()
                };
                input.blocksRaycasts=input.interactable=!held;
                SingleSlotEquipmentBinder.ShowPreview(view,browser,copy,piece,cards);
                view.gameObject.SetActive(true);
                // At 720 units high the recording places the panel 73 units right of the
                // item centre, starting above the selected row and bounded by the footer.
                var body=(RectTransform)view.Require<BindingMap>("popupItem").transform.parent;
                body.ForceUpdateRectTransforms();
                var p=layer.InverseTransformPoint(origin.position);
                float unit=layer.rect.height/720f;
                float scale=SingleSlotEquipmentBinder.PreviewWidth*unit/body.rect.width;
                float halfW=body.rect.width*scale*.5f,halfH=body.rect.height*scale*.5f;
                body.localScale=new Vector3(scale,scale,1);
                var area=layer.rect;
                float x=Mathf.Clamp(p.x+73*unit+halfW,area.xMin+halfW+8*unit,area.xMax-halfW-8*unit);
                float y=Mathf.Clamp(p.y+108*unit-halfH,area.yMin+halfH+50*unit,area.yMax-halfH-12*unit);
                body.position=layer.TransformPoint(new Vector3(x,y,0))-body.TransformVector(body.rect.center);

                static EquipmentStatValue Value(ShopEquipmentDto.Stat stat) => new EquipmentStatValue
                {
                    kind=stat.kind,value=stat.value,enhancementCount=stat.enhancementCount,
                    enhancementCountKnown=stat.enhancementCountKnown
                };
            }
        }

        private HttpClient exchangeHttp;
        private HomePagePreparation.Resource<ArenaTower> towerView;
        private HomePagePreparation.Resource<ArenaDraftArt> towerArt;
        private HomePagePreparation.Resource<ShopWindow> shopView;
        private readonly ShopExchangeRequests shopRequests = new ShopExchangeRequests();
        private readonly ShopIntents shopIntents = new ShopIntents();
        private SocialPanel walletPanel;
        private SocialPanel shopRewardPanel;
        private Action<ShopCurrencyDto[]> shopCurrencies;
        private string towerBattleToReturn;
        private bool returnToTower => !string.IsNullOrEmpty(towerBattleToReturn);
        private bool startingTower;

        // 无参数，返回 void。注册竞技场和商店的页面、资源及模拟战目录的导航回调。
        private void InstallTowerShop()
        {
            views.Register<ArenaTower>();
            views.Register<ShopWindow>();
            views.Register<WalletBuy>();
            views.Register<SingleItemReward>();
            lifetime.Add(() => walletPanel?.Dispose());
            lifetime.Add(() => shopRewardPanel?.Dispose());
            towerView = new HomePagePreparation.Resource<ArenaTower>(() => views.CreateAsync<ArenaTower>(assets,parent,lifetime));
            towerArt = new HomePagePreparation.Resource<ArenaDraftArt>(() => assets.LoadAsync<ArenaDraftArt>(ArenaDraftArt.Address,lifetime));
            shopView = new HomePagePreparation.Resource<ShopWindow>(() => views.CreateAsync<ShopWindow>(assets,parent,lifetime));
            exchangeHttp = new HttpClient(new HttpClientHandler { AllowAutoRedirect=false, UseProxy=!endpoint.IsLoopback })
                { MaxResponseContentBufferSize=512*1024 };
            if(!string.IsNullOrEmpty(currentPresentation?.ArchiveId))
                exchangeHttp.DefaultRequestHeaders.Add("X-Astral-Presentation",currentPresentation.ArchiveId);
            lifetime.Add(exchangeHttp.Dispose);
            home.OpenShop = ct => OpenArenaShop(ct,ReturnHome,"normal");
            directory.OpenTower = OpenTower;
            directory.OpenRecords = ct => OpenBattleRecords(ct, fromSimulation: true);
        }

        private Task OpenTower(CancellationToken request) =>
            fade.RunAsync(() => ShowTowerAsync(request, waitForReadyFrame: true), request);

        private async Task<TowerRewardDto> ReadLastRewardAsync(string battleId, CancellationToken request)
        {
            if (string.IsNullOrEmpty(battleId)) return null;
            // Missing receipts (e.g. battles predating the season) must not block re-entry.
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(request);
            deadline.CancelAfter(TimeSpan.FromSeconds(2));
            try
            {
                return await ReadFeature<TowerRewardDto>("/api/arena/tower/battles/" + Uri.EscapeDataString(battleId) + "/reward", null, deadline.Token);
            }
            catch (IOException) { return null; }
            catch (OperationCanceledException) when (!request.IsCancellationRequested) { return null; }
        }

        // request（CancellationToken）控制切页，waitForReadyFrame（bool）决定是否等待首帧，lastBattleId（string）用于查上一战奖励。
        // recheckSimulation（bool）决定是否重查模拟战资格。返回 Task，完成竞技场、领奖与出战页绑定，预热与开战共用场景租约。
        private async Task ShowTowerAsync(CancellationToken request, bool waitForReadyFrame, string lastBattleId = null,
            bool recheckSimulation = false)
        {
            var window = towerView.Get();
            var artLoad = towerArt.Get();
            var characterLoad = pages.CharacterArt.Get();
            var reward = ReadLastRewardAsync(lastBattleId, request);
            await WaitForPageLoadAsync(Task.WhenAll(window, artLoad, characterLoad, reward), request);
            var lastReward = await reward;
            var view = await window;
            var art = await artLoad;
            var characterArt = await characterLoad;
            var byId = art.Heroes.ToDictionary(x=>x.Id);
            await ShowPageWithMail(scope =>
            {
                int squadCount = 0;
                BattleOnlineLaunch.Preparation preparation = null;
                // formation 控制编队弹板，roster 为出战模板。返回 void，切队时仅更新同一预热租约的名册。
                void PrepareBattle(BindingScope formation, string[] roster)
                {
                    if (preparation == null)
                    {
                        // The page outlives the editable overlay. A successful handoff closes
                        // the overlay while the battle still needs its scene and models.
                        var lease = BattleOnlineLaunch.BeginPreload(assets, scenes, scope.Token, background: true);
                        if (lease == null) return;
                        preparation = lease;
                        formation.Add(() =>
                        {
                            if (preparation != lease) return;
                            preparation = null;
                            lease.Dispose();
                        });
                    }
                    preparation.WarmRoster(roster);
                }
                BattleOnlineLaunch.Preparation TakePreparation()
                {
                    var lease = preparation;
                    preparation = null;
                    return lease;
                }
                async Task<TowerSquadsDto> LoadSquads(CancellationToken ct)
                {
                    var result = await ReadFeature<TowerSquadsDto>("/api/arena/tower/squads",null,ct);
                    squadCount = result.squads.Length;
                    return result;
                }
                async Task<TowerSquadsDto> AddSquad(CancellationToken ct)
                {
                    var body = JsonUtility.ToJson(new SquadNumber { number=squadCount+1 });
                    var result = await ReadFeature<TowerSquadsDto>("/api/arena/tower/squads", body, ct);
                    squadCount = result.squads.Length;
                    return result;
                }
                GameToastBinder toast = null;
                void Notice(string text) => (toast ??= CreateArenaToast(view.Root.transform, scope)).Show(text, scope);
                Task RefreshAccess() => fade.RunAsync(() => ShowTowerAsync(token, waitForReadyFrame: true,
                    recheckSimulation: true), token);
                var binder = new ArenaTowerBinder(view,locale,windows,
                    ct => ReadFeature<TowerPageDto>("/api/arena/tower",null,ct),
                    (stage,ct) => ReadFeature<TowerTeamDto>("/api/arena/tower/stages/"+stage+"/clear-team",null,ct),
                    ReadTowerRoster,
                    async (stage,heroes,ct)=>
                    {
                        preparation?.UseForeground();
                        await BattleOnlineLaunch.WaitForRetiredPreloadAsync(ct);
                        await StartTowerBattle(stage,heroes,ct,TakePreparation);
                    }, characterArt,
                    ReturnHome, () => ReturnToArenaAsync(true, api, RefreshAccess, OpenSimulationAsync, scope.Token),
                    () => OpenArenaShop(scope.Token, () => OpenTower(token)),
                    Notice,
                    id=>byId.TryGetValue(id,out var hero)?hero.Name:id, art,LoadSquads,
                    (s,ct)=>ReadFeature<SquadNumber>("/api/arena/tower/squads/"+s.number,JsonUtility.ToJson(s),ct,HttpMethod.Put),
                    (n,ct)=>ReadFeature<SquadNumber>("/api/arena/tower/squads/selected/"+n,null,ct,HttpMethod.Put),AddSquad,
                    key=>ObserveSocial(key switch {
                        "more"=>OpenMore(scope.Token), "bag"=>OpenInventory(false,scope.Token),
                        "help"=>ShowHelpAsync("infounit1_6",scope.Token),
                        _=>ShowFeatureNoticeAsync(locale.Resolve("shop.nav.bell"),SocialLabels.Text("unavailable"),scope.Token)
                    }));
                binder.LastBattleReward = lastReward;
                binder.RecheckSimulation = recheckSimulation;
                binder.RankGranted = ShowRankReward;
                binder.ClaimRank = (id, division, ct) => ReadFeature<TowerPageDto>(
                    "/api/arena/tower/ranks/" + Uri.EscapeDataString(id) + "/" + division + "/claim", "{}", ct);
                binder.FormationAssets = assets;
                binder.ConfigureFormationFilter = ConfigureFormationSets;
                binder.ShowImprints = (owner,map,ids,refresh) => ShowTowerImprints(owner,map,ids,refresh,Notice);
                binder.PrepareBattle = PrepareBattle;
                binder.RefreshAccountWallet = ct => { _ = RefreshAccountWalletAsync(ct); };
                binder.BindFlagChanges = (owner, changed) => BindTowerFlags(mailSession, owner, changed);
                binder.OpenRecords = ct => OpenBattleRecords(ct, fromSimulation: false);
                binder.FadePanel = WindowFade.ForPanels(scope.Token);
                binder.ShowHero = (id, level, stars, awakenings, ct) => OpenCatalogInformationAsync(true, id, ct, level, stars, awakenings);
                binder.ShowOwnedHero = (id, level, stars, awakenings, instanceId, ct) =>
                    OpenCatalogInformationAsync(true, id, ct, level, stars, awakenings, heroInstanceId: instanceId);
                return binder.OpenAsync(scope);
            }, waitForReadyFrame);
        }

        // session 为当前登录的 MailSession，scope 为竞技场列表的 BindingScope，changed 接收 long 旗帜余额。
        // 返回 void，以列表数据为初值，转发会话确认的余额变动，切页自动取消订阅。
        internal static void BindTowerFlags(MailSession session, BindingScope scope, Action<long> changed)
        {
            if (session == null) return;
            var previous = session.Summary?.balances;
            // summary 为 MailSession 已按版本和时钟合并的 MailSummary。返回 void，保留同版本的自然恢复。
            void OnWallet(MailSummary summary)
            {
                var balances = summary?.balances;
                if (scope.Token.IsCancellationRequested || balances == null) return;
                if (previous != null && balances.revision == previous.revision && balances.flags == previous.flags) return;
                previous = balances;
                changed(balances.flags);
            }
            session.Changed += OnWallet;
            scope.Add(() => session.Changed -= OnWallet);
        }

        [Serializable,Preserve] private sealed class SquadNumber { public int number; }
        [Serializable,Preserve] private sealed class ChallengeInput { public string requestId; public string[] heroInstanceIds; }
        [Serializable,Preserve] private sealed class ShopInput { public string requestId,offerId; }
        [Serializable,Preserve] private sealed class FailureCode { public string code; }

        private async Task StartTowerBattle(TowerStageDto stage,string[] heroes,CancellationToken ct,
            Func<BattleOnlineLaunch.Preparation> takePreparation)
        {
            if (startingTower || BattleOnlineLaunch.IsActive) return;
            startingTower = true;
            double started = Time.realtimeSinceStartupAsDouble;
            BindingScope avatars = new BindingScope(CancellationToken.None);
            try
            {
                var bearer = await socialBearer(ct);
                ct.ThrowIfCancellationRequested();
                var pending = TowerChallengeRequest.Resume(endpoint, api.Player?.id ?? loginPlayerId, stage.stage, heroes);
                var body = JsonUtility.ToJson(new ChallengeInput {requestId = pending.Id, heroInstanceIds = heroes});
                ArtifactTrialInvitation invitation;
                try
                {
                    invitation = await ReadFeature<ArtifactTrialInvitation>("/api/arena/tower/stages/"+stage.stage+"/challenge",body,ct);
                }
                catch (IOException error) when (TowerChallengeRequest.IsRejected(error.Message))
                {
                    pending.Complete();
                    throw;
                }
                double accepted = Time.realtimeSinceStartupAsDouble;
                var art = await pages.Artifacts.Get();
                ct.ThrowIfCancellationRequested();
                var self=profileSession.Self;
                var avatarId=self?.avatarId ?? api.Player?.avatarId;
                var opponentAvatar=stage.heroIds.FirstOrDefault();
                var characterArt = await pages.CharacterArt.Get();
                var faces = await characterArt.AcquireThumbnailsAsync(new[] { avatarId, opponentAvatar }.Where(id => !string.IsNullOrEmpty(id)), avatars);
                using var players=new BattleOnlinePlayers(self?.displayName ?? api.Player?.displayName,
                    string.Format(locale.Resolve("tower.stage"),stage.stage),avatarId,opponentAvatar,
                    faces.Get(avatarId),faces.Get(opponentAvatar)).OwnArtwork(avatars);
                avatars = null;
                ct.ThrowIfCancellationRequested();
                double launching = Time.realtimeSinceStartupAsDouble;
                await BattleOnlineLaunch.LoadTowerAsync(assets,scenes,endpoint,invitation.roomId,
                    invitation.opening.snapshot.battleId,invitation.contentHash,invitation.battleContentHash,
                    bearer,ct,id=>{ var item=art.Find(id);return(item?.template.Name,item?.combatIcon); },players,currentPresentation,takePreparation(),
                    actions: CreateBattleActions());
                if (Debug.isDebugBuild)
                    Debug.Log($"ASTRAL_TOWER_INPUT_READY stage={stage.stage} challengeMs={(accepted-started)*1000:F0} " +
                        $"artMs={(launching-accepted)*1000:F0} startToReadyMs={(Time.realtimeSinceStartupAsDouble-started)*1000:F0}");
                towerBattleToReturn = invitation.roomId;
                pending.Complete();
            }
            finally { avatars?.Dispose(); startingTower = false; }
        }

        private Task OpenArenaShop(CancellationToken request,Func<Task> back,string category="arena") =>
            fade.RunAsync(() => ShowArenaShopAsync(request, back, category), request);

        private async Task ShowArenaShopAsync(CancellationToken request, Func<Task> back, string category)
        {
            var window = shopView.Get();
            var products = pages.Artifacts.Get();
            await WaitForPageLoadAsync(Task.WhenAll(window, products), request);
            var artifacts = await products;
            var view = await window;
            await ShowPageWithMail(scope =>
            {
                HeaderItems(scope).BindShop(view.Root.GetComponent<BindingMap>());
                var binder=new ShopWindowBinder(view,locale,windows,shopRequests,
                    ct => ReadFeature<ShopPageDto>("/api/shop/arena",null,ct),
                    (offer,id,ct) => throw new InvalidOperationException("Quantity-aware commerce must own this purchase."),back);
                binder.ConfigureCommerce(shopIntents,ReadShopCatalogAsync,SubmitShopAsync,category);
                binder.PrepareEquipment = async (owner, layer, dismiss) =>
                {
                    var inventory = await pages.Inventory.Get();
                    owner.Token.ThrowIfCancellationRequested();
                    var cards = (await pages.Heroes.Get()).gearCards;
                    owner.Token.ThrowIfCancellationRequested();
                    var browser = inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                    return new ShopGearPreview(owner, layer, dismiss, browser, cards, locale);
                };
                binder.ArtifactProduct = id =>
                {
                    var item = artifacts.Find(id) ?? throw new InvalidDataException("Missing shop artifact " + id);
                    return (item.combatIcon, item.template.Stars);
                };
                SocialPanel held = null;
                void Release() { held?.Dispose(); held = null; }
                scope.Add(Release);
                binder.HideArtifact = Release;
                binder.InspectArtifact = (id, origin) =>
                {
                    Release();
                    var panel = held = new SocialPanel(parent, 215, scope.Token, fadePortal:false);
                    panel.Parent.gameObject.AddComponent<CanvasGroup>().blocksRaycasts = false;
                    ObserveSocial(panel.OpenAsync(async opening =>
                    {
                        var info = await panel.CreateViewAsync<ArtifactInformation>(views, assets, opening);
                        opening.Token.ThrowIfCancellationRequested();
                        new ArtifactInformationBinder(info, artifacts.Find(id), locale, opening, panel.Close, true);
                    }));
                };
                binder.TicketOdds = async (id, ct) =>
                {
                    var options = await heroInventory.FetchChoicesAsync(id, ct);
                    if (options?.itemId != id || options.templateIds == null || options.templateIds.Length == 0 ||
                        options.stars?.Length != options.templateIds.Length || options.probabilities?.Length != options.stars.Length ||
                        (options.kind != "artifact" && options.kind != "hero"))
                        throw new InvalidDataException("Invalid ticket table " + id);
                    var heroes = options.kind == "hero" ? await pages.Heroes.Get() : null;
                    ct.ThrowIfCancellationRequested();
                    return options.templateIds.Select((key,i) =>
                    {
                        var name = heroes ? heroes.heroes.FirstOrDefault(h => h.id == key)?.name : artifacts.Find(key)?.template.Name;
                        var probability = options.probabilities[i];
                        if (string.IsNullOrEmpty(name) || !(probability >= 0 && probability <= 1))
                            throw new InvalidDataException("Unknown ticket outcome " + key);
                        return (name, options.stars[i], (float)(probability * 100));
                    }).ToArray();
                };
                binder.PurchaseReceived = grant => PresentShopGrantAsync(grant, scope.Token);
                binder.ConfigureMotion(assets);
                binder.FadePanel = WindowFade.ForPanels(scope.Token);
                binder.Navigate=(key,ct) => key switch
                {
                    "more" => OpenMore(ct), "bag" => OpenInventory(false,ct),
                    "energyShop" => OpenWalletBuyAsync("energy",ct),
                    _ => ShowFeatureNoticeAsync(locale.Resolve("shop.nav."+key),SocialLabels.Text("unavailable"),ct)
                };
                Action<ShopCurrencyDto[]> updateShop = binder.ApplyCommerceCurrencies;
                shopCurrencies = updateShop;
                scope.Add(() => { if (shopCurrencies == updateShop) shopCurrencies = null; });
                void Wallet(MailSummary summary)
                {
                    binder.ShowCurrencies(summary?.balances?.gold, summary?.balances?.crystals);
                    var balances = summary?.balances;
                    var energy = summary?.energy;
                    binder.ApplyCommerceCurrencies(new[]
                    {
                        energy == null ? null : new ShopCurrencyDto { id = "energy", balance = energy.balance,
                            naturalCap = (int)energy.naturalCap, revision = energy.revision },
                        balances == null ? null : new ShopCurrencyDto { id = "gold", balance = balances.gold, revision = balances.revision },
                        balances == null ? null : new ShopCurrencyDto { id = "skystones", balance = balances.crystals, revision = balances.revision },
                        balances == null ? null : new ShopCurrencyDto { id = "conquest_point", balance = balances.conquestPoints, revision = balances.revision },
                    });
                }
                Wallet(mailSession?.Summary);
                if(mailSession!=null)
                {
                    mailSession.Changed+=Wallet;
                    scope.Add(()=>mailSession.Changed-=Wallet);
                }
                return binder.OpenAsync(scope);
            }, waitForReadyFrame: true);
        }

        private static async Task WaitForPageLoadAsync(Task load, CancellationToken request)
        {
            if (!load.IsCompleted)
            {
                var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                using var registration = request.Register(() => cancelled.TrySetResult(true));
                if (await Task.WhenAny(load, cancelled.Task) != load)
                    _ = load.ContinueWith(failed => { _ = failed.Exception; }, CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            }
            request.ThrowIfCancellationRequested();
            await load;
        }

        private Task<ShopPageDto> ReadShopCatalogAsync(string category,CancellationToken ct) =>
            ReadFeature<ShopPageDto>("/api/shop/catalog?category="+Uri.EscapeDataString(category),null,ct);

        private async Task<ShopReceiptDto> SubmitShopAsync(ShopExchangeDto command,CancellationToken ct)
        {
            var receipt=await ReadFeature<ShopReceiptDto>("/api/shop/exchanges",JsonUtility.ToJson(command),ct);
            firstReads.ReconcileEquipment();
            if (!string.IsNullOrEmpty(receipt.deliveryId)) QueueMailRefresh(0);
            else if (receipt.rewards?.Any(row => pages.Artifacts.Loaded?.Find(row.id) != null) == true)
                firstReads.InvalidateArtifacts();
            _ = RefreshAccountWalletAsync(token);
            return receipt;
        }

        private async Task OpenWalletBuyAsync(string resource,CancellationToken owner)
        {
            if(resource=="crystals") { await OpenArenaShop(owner,ReturnHome,"skystones");return; }
            if(walletPanel?.IsOpen==true)return;
            var panel=new SocialPanel(parent,170,owner);walletPanel=panel;
            await panel.OpenAsync(async scope=>
            {
                var view=await views.CreateAsync<WalletBuy>(assets,panel.Parent,scope);
                var binder=new WalletBuyBinder(view,locale,shopIntents,
                    (key,ct)=>ReadFeature<ShopPageDto>("/api/wallet/exchanges",null,ct),SubmitShopAsync);
                await binder.OpenAsync(scope,resource,()=>{panel.Close();return Task.CompletedTask;}, grant =>
                {
                    shopCurrencies?.Invoke(grant.Receipt.page.currencies);
                    return PresentShopGrantAsync(grant, owner);
                });
            });
        }

        // grant 为 ShopGrant 成交回执，owner 为页面 CancellationToken。返回 Task，先同步余额，再请求展示奖励。
        private Task PresentShopGrantAsync(ShopGrant grant, CancellationToken owner)
        {
            UpdateAccountFromShop(mailSession, grant.Receipt.page.currencies);
            if (!owner.IsCancellationRequested) _ = ShowShopRewardAsync(grant, owner);
            return Task.CompletedTask;
        }

        // mailSession 为当前登录的 MailSession，currencies 为商店回执中的 ShopCurrencyDto[]。返回 void，按钱包版本合并余额。
        internal static void UpdateAccountFromShop(MailSession mailSession, ShopCurrencyDto[] currencies)
        {
            var current = mailSession?.Summary;
            if (current == null) return;
            ShopCurrencyDto Row(string id) => currencies.FirstOrDefault(row => row?.id == id);
            var energy = Row("energy");
            var gold = Row("gold");
            var crystals = Row("skystones");
            var flags = Row("flags");
            var conquest = Row("conquest_point");
            bool sameEnergyRules = energy != null && gold != null && current.energy != null && current.balances != null &&
                energy.revision - gold.revision == current.energy.revision - current.balances.revision;
            // Shop and mail expose the same server wallet revisions. Let the login session
            // discard an old receipt when an idempotent retry returns its original snapshot.
            // Only carry the existing absolute cap if the energy rules are still the same.
            mailSession.ApplySummary(new MailSummary
            {
                version = current.version,
                energy = sameEnergyRules ? new MailEnergy
                {
                    balance = energy.balance, naturalCap = energy.naturalCap,
                    revision = energy.revision, absoluteCap = current.energy.absoluteCap,
                    recoverySeconds = current.energy.recoverySeconds, recoveryAmount = current.energy.recoveryAmount,
                    nextRecoveryUtc = energy.balance < energy.naturalCap ? current.energy.nextRecoveryUtc : null,
                } : null,
                balances = gold != null && crystals != null && flags != null && conquest != null ? new MailBalances
                {
                    revision = gold.revision, gold = gold.balance, crystals = crystals.balance,
                    flags = flags.balance, flagCap = flags.naturalCap, conquestPoints = conquest.balance,
                    flagRecoverySeconds = current.balances?.flagRecoverySeconds ?? 0,
                    nextFlagUtc = flags.balance < flags.naturalCap ? current.balances?.nextFlagUtc : null,
                } : null,
            });
        }

        // 播放段位首达的通用顶部奖励，返回 void。Sprite icon 是天空石图，int quantity 取回执中的数量，
        // CancellationToken owner 随竞技场页面取消，关闭段位列表不打断领取反馈。
        private void ShowRankReward(Sprite icon, int quantity, CancellationToken owner)
        {
            if (quantity > 0 && !owner.IsCancellationRequested)
                _ = ShowSingleRewardAsync(_ => Task.FromResult(icon), quantity.ToString("N0"),
                    locale.Resolve("commerce.kind.currency"), locale.Resolve("gm.res.skystones"), "skystones", owner);
        }

        // Sprite icon 为当前召唤页的金光石图，int quantity 为本次实发数，CancellationToken owner 随页面关闭。
        // 返回 void，顶部提示独立播放，不阻塞下一次召唤，也不参与结算。
        private void ShowStoneReward(Sprite icon, int quantity, CancellationToken owner)
        {
            if (quantity > 0 && !owner.IsCancellationRequested)
                _ = ShowSingleRewardAsync(_ => Task.FromResult(icon), quantity.ToString("N0"),
                    locale.Resolve("commerce.kind.currency"), locale.Resolve("gm.res.goldTransmitStones"), "goldTransmitStones", owner);
        }

        // ShopGrant grant 是商店权威回执，CancellationToken owner 随页面取消。返回 Task，按单件、邮件或礼包分流。
        private async Task ShowShopRewardAsync(ShopGrant grant, CancellationToken owner)
        {
            var receipt = grant.Receipt;
            if (string.IsNullOrEmpty(receipt.deliveryId) && !(receipt.rewards?.Length > 1))
            {
                await ShowSingleRewardAsync(scope => LoadShopRewardIconAsync(grant, scope),
                    grant.Quantity.ToString("N0"), grant.Kind, grant.Name, grant.Resource, owner);
                return;
            }
            try
            {
                shopRewardPanel?.Dispose();
                var art = await RookieArt();
                owner.ThrowIfCancellationRequested();
                var notice = ShopBundle(locale, art, shopView.Loaded?.Root.GetComponent<BindingMap>(), grant.Name, receipt);
                await ShowTransferReward(notice, owner);
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { Debug.LogWarning("Shop reward: " + error.GetType().Name); }
        }

        // Func<BindingScope, Task<Sprite>> loadIcon 在弹板作用域取得图标，string quantity、kind、name 为数量、分类、名称。
        // string id 为品质查询所用的物品标识，CancellationToken owner 是来源页生命周期。返回 Task，在顶部通用弹板播完或取消后释放画面和音效。
        private async Task ShowSingleRewardAsync(Func<BindingScope, Task<Sprite>> loadIcon, string quantity, string kind,
            string name, string id, CancellationToken owner)
        {
            SocialPanel panel = null;
            try
            {
                owner.ThrowIfCancellationRequested();
                shopRewardPanel?.Dispose();
                panel = new SocialPanel(parent, 225, owner, fadePortal: false);
                shopRewardPanel = panel;
                SingleItemRewardBinder reward = null;
                await panel.OpenAsync(async scope =>
                {
                    var icon = await loadIcon(scope);
                    var sound = await assets.LoadAsync<AudioClip>(UiAudioPlayback.ClipAddress("SingleReward"), scope);
                    var view = await views.CreateAsync<SingleItemReward>(assets, panel.Parent, scope);
                    reward = new SingleItemRewardBinder(view, scope);
                    reward.Play(icon, quantity, kind, name, id);
                    var audio = view.Root.AddComponent<AudioSource>();
                    audio.playOnAwake = false;
                    audio.spatialBlend = 0;
                    ScopedUiAudio.For(scope).Play(audio, sound);
                });
                double start = Time.unscaledTimeAsDouble;
                while (!panel.Token.IsCancellationRequested && reward.IsPlaying)
                {
                    reward.Update((float)(Time.unscaledTimeAsDouble - start));
                    await Task.Yield();
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { Debug.LogWarning("Single reward: " + error.GetType().Name); }
            finally
            {
                panel?.Dispose();
                if (ReferenceEquals(shopRewardPanel, panel)) shopRewardPanel = null;
            }
        }

        internal static RewardNoticeBinder.Presentation ShopBundle(ILocaleService locale, RookieRewardArt art,
            BindingMap map, string name, ShopReceiptDto receipt)
        {
            bool mailed = !string.IsNullOrEmpty(receipt.deliveryId);
            var notice = new RewardNoticeBinder.Presentation
            {
                Title = locale.Resolve("shop.reward"),
                ItemTooltip = map ? map.Require<BindingMap>("itemTooltip") : null,
                CloseLabel = SocialLabels.Text("dismiss")
            };
            if (mailed)
            {
                notice.MailedPackage = true;
                notice.Message = GameText.Format(locale, "shop.sent", name);
                notice.Items = new[] { new RewardNoticeBinder.Item
                {
                    Icon = art.Icon("gm_gift"),
                    BindInspection = (scope, origin) => BindDeliveryTooltip(scope, origin, map, locale, name, receipt)
                } };
            }
            else
            {
                notice.Message = locale.Resolve("shop.directRewards");
                notice.Items = receipt.rewards.Select(row => new RewardNoticeBinder.Item
                {
                    ItemId = row.id,
                    Name = locale.Resolve("shop.rewardName." + row.id),
                    Kind = locale.Resolve(ShopPurchaseBinder.KindKey(row.id)),
                    Description = RewardItemText.Description(row.id),
                    Icon = art.Icon(row.id switch
                    {
                        "energy" => "to_stamina", "gold" => "token_gold",
                        "bookmarks" => "token_ticket_rare", "stigma" => "token_stigma",
                        "skystones" => "token_crystal", _ => row.id
                    }) ?? art.Icon("gm_gift"),
                    Quantity = row.quantity.ToString("N0")
                }).ToArray();
            }
            notice.CompactRow = true;
            return notice;
        }

        private static void BindDeliveryTooltip(BindingScope scope, RectTransform origin, BindingMap map,
            ILocaleService locale, string name, ShopReceiptDto receipt)
        {
            var prefab = map.Require<BindingMap>("itemTooltip");
            string DeliveryLine(ShopRewardDto row)
            {
                string key = row.id switch
                {
                    "ma_m8021" => "shop.deliveryLine.penguin",
                    "ma_elemental_1" => "shop.deliveryLine.flower",
                    "heroTicket45" or "heroTicket5" or "artifactTicket5" => "shop.deliveryLine.ticket",
                    _ => "shop.deliveryLine"
                };
                return GameText.Format(locale, key, row.quantity, locale.Resolve("shop.rewardName." + row.id));
            }
            var details = string.Join("\n", receipt.rewards.Select(DeliveryLine));
            BindingMap tip = null;
            void Hide() { if (tip) tip.gameObject.SetActive(false); }
            scope.Add(() => { if (tip) UnityEngine.Object.Destroy(tip.gameObject); });
            HoldTooltipBinding.Bind(origin.gameObject, scope, () =>
            {
                if (!tip)
                {
                    tip = UnityEngine.Object.Instantiate(prefab, origin.GetComponentInParent<Canvas>().transform, false);
                    foreach (var graphic in tip.GetComponentsInChildren<Graphic>(true)) graphic.raycastTarget = false;
                    var icon = tip.Require<Image>("tooltipIcon");
                    var frame = tip.Require<Image>("tooltipItemBackground");
                    icon.sprite = origin.GetComponent<Image>().sprite;
                    frame.sprite = origin.parent.GetComponent<Image>().sprite;
                    // Leave the six-texel shadow outside the 84-texel face of the gift.
                    frame.rectTransform.anchoredPosition = new Vector2(18, -18);
                    frame.rectTransform.sizeDelta = Vector2.one * 144;
                    icon.rectTransform.sizeDelta = Vector2.one * -18;
                    var kind = tip.Require<GameText>("tooltipKind");
                    var title = tip.Require<GameText>("tooltipName");
                    var body = tip.Require<GameText>("tooltipBody");
                    kind.rectTransform.anchoredPosition = new Vector2(0, -7);
                    title.rectTransform.anchoredPosition = new Vector2(0, -7);
                    title.margin = new Vector4(0, 0, 34, 0);
                    title.lineSpacing = 3;
                    body.rectTransform.anchoredPosition = new Vector2(0, -3);
                    body.fontSize = 28.9f;
                    body.color = new Color32(119, 135, 158, 255);
                    body.rectTransform.sizeDelta = new Vector2(0, 10 + 30 * Mathf.Max(0, receipt.rewards.Length - 3));
                }
                tip.gameObject.SetActive(true);
                float height = 219 + 30 * receipt.rewards.Length;
                ItemTooltipBinder.Show(tip, origin, locale.Resolve("shop.nav.packages"), name,
                    details, height, null, preferRight:true, offset:new Vector2(52.5f, 47.5f), width:471);
            }, Hide);
        }

        private async Task<Sprite> LoadShopRewardIconAsync(ShopGrant grant, BindingScope owner)
        {
            if (!string.IsNullOrEmpty(grant.ArtifactId))
            {
                var artifacts = await pages.Artifacts.Get();
                owner.Token.ThrowIfCancellationRequested();
                return artifacts.Find(grant.ArtifactId)?.combatIcon ?? throw new InvalidDataException("Missing reward artwork.");
            }
            bool wallet = grant.Resource == "energy" || grant.Resource == "flags";
            string address = wallet ? WalletBuy.Address : ShopWindow.Address;
            // Reacquire the source prefab and its atlas dependency for this toast. The old popup's
            // raw Sprite has already been released; retaining that Unity object cannot retain Yoo's bundle.
            var source = await assets.LoadAsync<GameObject>(address, owner);
            owner.Token.ThrowIfCancellationRequested();
            var map = source.GetComponent<BindingMap>();
            var icon = wallet ? map.Require<Image>("art." + grant.Resource).sprite :
                ShopWindow.ArtFor(map, new ShopOfferDto { id = grant.OfferId, icon = grant.IconId });
            if (!icon) throw new InvalidDataException("Missing shop reward artwork " + grant.OfferId);
            return icon;
        }

        private async Task<T> ReadFeature<T>(string path,string json,CancellationToken ct,HttpMethod method=null) where T:class
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct,token);
            deadline.CancelAfter(TimeSpan.FromSeconds(15));
            try
            {
                using var req=new HttpRequestMessage(method ?? (json==null ? HttpMethod.Get : HttpMethod.Post),new Uri(endpoint,path));
                req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",await socialBearer(deadline.Token));
                if(json!=null) req.Content=new StringContent(json,Encoding.UTF8,"application/json");
                using var response=await exchangeHttp.SendAsync(req,deadline.Token);
                var content=await response.Content.ReadAsStringAsync();
                deadline.Token.ThrowIfCancellationRequested();
                if(!response.IsSuccessStatusCode)
                {
                    string code=null;
                    try { code=JsonUtility.FromJson<FailureCode>(content)?.code; } catch(ArgumentException) { }
                    throw new IOException(code??"request_failed");
                }
                if(response.StatusCode==System.Net.HttpStatusCode.NoContent)return null;
                return JsonUtility.FromJson<T>(content)??throw new InvalidDataException("Empty server response.");
            }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested && !token.IsCancellationRequested)
            {throw new IOException("request_timeout");}
            catch(HttpRequestException ex) {throw new IOException("network_unavailable",ex);}
        }
    }
}
