using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.BattleScene;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Scripting;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private DungeonStageDto dungeonStage;
        // A new account or realm creates a new StartupNavigation. No credentials or UI objects are retained.
        private Dictionary<string,DungeonSweepRequest> pendingDungeonSweeps;
        private BattleOnlineLaunch.Preparation dungeonPreparation;
        private string dungeonBattleId;
        private string dungeonCategoryTitle;
        private string[] dungeonHeroes;
        private BindingScope dungeonResultScope;
        private bool startingDungeon;
        private bool endingDungeon,suppressDungeonReturning;
        private Task dungeonResultTask;
        private readonly HashSet<int> dungeonRenderSlots=new HashSet<int>();

        private void InstallDungeons()
        {
            views.Register<DungeonMenu>();views.Register<DungeonReady>();views.Register<DungeonReward>();
            views.Register<RewardNotice>();
            home.OpenDungeons=OpenDungeons;
            BattleOnlineLaunch.DungeonFinished+=DungeonFinished;
            lifetime.Add(()=>{BattleOnlineLaunch.DungeonFinished-=DungeonFinished;dungeonResultScope?.Dispose();});
        }

        private Task OpenDungeons(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            windows.CloseOverlay(MoreOverlay);
            return fade.RunAsync(()=>ShowDungeons(token),token);
        }

        // Instantiate the inactive prefab and start its asset requests while the old page is
        // still visible. The new page takes ownership only after successful preparation.
        private async Task OpenDungeonPage<T>(CancellationToken request, bool quick,
            Func<BindingScope,T,DungeonUiServices,ILocaleService,Task> open, Action<Task<bool>> firstFrame=null)
            where T : UIBaseView, new()
        {
            request.ThrowIfCancellationRequested();
            var preparation = new BindingScope(token);
            T view = null;
            DungeonUiServices services = null;
            ILocaleService copy = null;
            async Task Prepare(CancellationToken ct)
            {
                var page = views.CreateAsync<T>(assets,parent,preparation);
                var setup = BuildDungeonServices(preparation,typeof(T)==typeof(DungeonReady),firstFrame);
                await WaitForPageLoadAsync(Task.WhenAll(page,setup),ct);
                view = await page;
                (services,copy) = await setup;
            }
            Task Present() => ShowPageWithMail(scope =>
            {
                scope.Add(preparation.Dispose);
                preparation = null;
                return open(scope,view,services,copy);
            },waitForReadyFrame:true);
            try
            {
                if (quick) await fade.RunCoveredAsync(Present,request,Prepare);
                else
                {
                    await Prepare(request);
                    await Present();
                }
            }
            finally { preparation?.Dispose(); }
        }

        private Task ShowDungeons(CancellationToken ct,DungeonStageDto selected=null,bool quick=false)
        {
            return OpenDungeonPage<DungeonMenu>(ct,quick,(scope,view,services,copy)=>
            {
                Task Prepare(DungeonStageDto stage,CancellationToken request)=>ShowDungeonReady(stage,request,quick:true);
                return new DungeonMenuBinder(view,copy,services,Prepare,ReturnHome)
                {
                    CategoryTransition = fade.RunAsync
                }.OpenAsync(scope,selected);
            });
        }

        // stage 为副本关卡，ct 控制切页，quick 表示短过渡，inventoryFull 指示背包告警。
        // 返回 Task，首队实绘且入场幕布完全揭开后再预读战斗场景。取消或直接开战时跳过预测。
        private async Task ShowDungeonReady(DungeonStageDto stage,CancellationToken ct,bool quick=false,bool inventoryFull=false)
        {
            double started=Time.realtimeSinceStartupAsDouble, pageReady=0, bound=0, painted=0;
            Task<bool> firstFrame=null;
            Action afterReveal=null;
            await OpenDungeonPage<DungeonReady>(ct,quick,async (scope,view,services,copy)=>
            {
                pageReady=Time.realtimeSinceStartupAsDouble;
                // Only the visible preparation page owns a preload. Inspection describes every
                // wave, while the common formation callback supplies the selected four heroes.
                var inspect=services.ReadEnemies;
                var readSquads=services.ReadSquads;
                var render=services.CreateFormationRendering;
                DungeonEnemyDto[] enemies=null;
                DungeonSquadsDto saved=null;
                Dictionary<string,string> byId=null;
                string[] last=null;
                BattleOnlineLaunch.Preparation lease=null;
                services.ReadSquads=async ct=>saved=await readSquads(ct);
                services.ReadEnemies=async (row,assetsScope)=>enemies=await inspect(row,assetsScope);
                services.CreateFormationRendering=async (map,heroes,assetsScope)=>
                {
                    var rendering=await render(map,heroes,assetsScope);
                    scope.Token.ThrowIfCancellationRequested();
                    var show=rendering.ShowTeam;
                    byId=heroes.ToDictionary(h=>h.instanceId,h=>h.templateId,StringComparer.Ordinal);
                    rendering.ShowTeam=slots=>
                    {
                        show?.Invoke(slots);
                        if(scope.Token.IsCancellationRequested)return;
                        var selected=slots.Where(s=>!string.IsNullOrEmpty(s)&&byId.ContainsKey(s)).Select(s=>byId[s]).ToArray();
                        if(last!=null&&last.SequenceEqual(selected))return;
                        last=selected;
                        if(lease!=null && lease==dungeonPreparation)lease.WarmRoster(selected);
                    };
                    return rendering;
                };
                Task Back()=>ShowDungeons(scope.Token,stage,quick:true);
                var ready=new DungeonReadyBinder(view,copy,services,Back);
                helpShortcut=()=>"infounit1_6";
                scope.Add(()=>helpShortcut=null);
                await ready.OpenAsync(scope,stage);
                if(inventoryFull && !scope.Token.IsCancellationRequested)ready.ShowInventoryWarning();
                // Keep the existing curtain until the initial actors have actually drawn.
                // A failed data request leaves the page's own error and back control usable.
                if(firstFrame==null)return;
                bound=Time.realtimeSinceStartupAsDouble;
                if(!await firstFrame)
                    Debug.LogWarning("Dungeon formation preview incomplete. The page remains available.");
                scope.Token.ThrowIfCancellationRequested();
                painted=Time.realtimeSinceStartupAsDouble;
                afterReveal=()=>
                {
                    // 使用新页面的 token，原关卡页按钮已在页面接管时正常取消。
                    if(scope.Token.IsCancellationRequested || startingDungeon || dungeonPreparation!=null)return;
                    lease=BattleOnlineLaunch.BeginPreload(assets,scenes,scope.Token,requireDecisionClock:false,background:true);
                    if(lease==null)return;
                    dungeonPreparation=lease;
                    scope.Add(()=>
                    {
                        if(dungeonPreparation!=lease)return;
                        dungeonPreparation=null;lease.Dispose();
                    });
                    if(enemies!=null)
                    {
                        var audioHeroes=saved.squads.SelectMany(row=>row.heroInstanceIds??Array.Empty<string>())
                            .Where(id=>!string.IsNullOrEmpty(id)&&byId.ContainsKey(id)).Select(id=>byId[id]);
                        lease.WarmDungeon(enemies.Select(e=>e.id),audioHeroes);
                    }
                    if(last!=null)lease.WarmRoster(last);
                };
            },task=>firstFrame=task);
            if(Debug.isDebugBuild && afterReveal!=null)
            {
                double visible=Time.realtimeSinceStartupAsDouble;
                // 只统计本次入场至揭幕，战斗场景在该行之后才启动。
                Debug.Log(FormattableString.Invariant(
                    $"ASTRAL_DUNGEON_FORMATION prepareMs={(pageReady-started)*1000:F0} bindMs={(bound-pageReady)*1000:F0} actorWaitMs={(painted-bound)*1000:F0} revealMs={(visible-painted)*1000:F0} enterBeforeBattlePreloadMs={(visible-started)*1000:F0}"));
            }
            afterReveal?.Invoke();
        }

        private Task<(DungeonUiServices Services,ILocaleService Copy)> DungeonServices(BindingScope owner,bool preparing=false)
            =>BuildDungeonServices(owner,preparing,null);

        // owner 负责副本页的资源和请求，preparing 指示备战路由，firstFrame 接收首队实绘结果。
        // 返回 Task<(DungeonUiServices,ILocaleService)>，仅真实备战入口并行请求名册、队伍与界面资源。
        private async Task<(DungeonUiServices Services,ILocaleService Copy)> BuildDungeonServices(
            BindingScope owner,bool preparing,Action<Task<bool>> firstFrame)
        {
            var artLoad=assets.LoadAsync<DungeonUiArt>(DungeonUiArt.Address,owner);
            var textLoad=assets.LoadAsync<TextAsset>("dungeons/text",owner);
            int squadCount=0,pendingSquadNumber=0;
            FormationPresenter.PreviewCache previews=null;
            Task<DungeonHeroDto[]> initialHeroes=null;
            Task<DungeonSquadsDto> initialSquads=null;
            if(preparing && firstFrame!=null)
            {
                previews=new FormationPresenter.PreviewCache(owner,assets);
                initialHeroes=ReadDungeonHeroes(owner);
                initialSquads=ReadSquads(owner.Token);
                _=Prime(initialHeroes,initialSquads,previews);
            }

            // heroes、squads 与正式绑定共用请求，cache 为本次预览缓存。返回 Task，预测失败交给正式展示处理。
            async Task Prime(Task<DungeonHeroDto[]> heroes,Task<DungeonSquadsDto> squads,FormationPresenter.PreviewCache cache)
            {
                try
                {
                    var characters=pages.CharacterArt.Get();
                    await Task.WhenAll(heroes,squads,characters);
                    owner.Token.ThrowIfCancellationRequested();
                    var selected=squads.Result.squads.FirstOrDefault(s=>s.number==squads.Result.selectedSquad);
                    if(selected?.heroInstanceIds==null)return;
                    var templates=heroes.Result.Where(h=>Array.IndexOf(selected.heroInstanceIds,h.instanceId)>=0)
                        .Select(h=>h.templateId).Take(4);
                    await cache.PrimeAsync(characters.Result,templates);
                }
                catch(OperationCanceledException) when(owner.Token.IsCancellationRequested){}
                catch(Exception error)
                {
                    if(!owner.Token.IsCancellationRequested)Debug.LogWarning("Dungeon formation preload failed: "+error.Message);
                }
            }
            if(preparing)await Task.WhenAll(artLoad,textLoad,pages.CharacterArt.Get(),towerArt.Get());
            else await Task.WhenAll(artLoad,textLoad);
            var art=await artLoad;
            var copy=new DungeonCopy(locale,await textLoad);
            ArenaDraftArt formationArt=null;
            // ct 取消服务器读取，返回 Task<DungeonSquadsDto>，同步更新新增队伍所需的编号。
            async Task<DungeonSquadsDto> ReadSquads(CancellationToken ct)
            {
                var result=await ReadFeature<DungeonSquadsDto>("/api/dungeons/squads",null,ct);
                squadCount=result.squads.Length;return result;
            }
            async Task<DungeonSquadsDto> AddSquad(CancellationToken ct)
            {
                if(pendingSquadNumber==0)pendingSquadNumber=squadCount+1;
                var result=await ReadFeature<DungeonSquadsDto>("/api/dungeons/squads",
                    JsonUtility.ToJson(new SquadNumber{number=pendingSquadNumber}),ct);
                squadCount=result.squads.Length;pendingSquadNumber=0;return result;
            }
            return (new DungeonUiServices
            {
                Art=art,
                ReadPage=ct=>ReadFeature<DungeonPageDto>("/api/dungeons",null,ct),
                ReadHeroes=scope=>
                {
                    var task=initialHeroes;
                    initialHeroes=null;
                    return task??ReadDungeonHeroes(scope);
                },
                ReadSquads=ct=>
                {
                    var task=initialSquads;
                    initialSquads=null;
                    return task??ReadSquads(ct);
                },
                AddSquad=AddSquad,
                SaveSquad=(row,ct)=>ReadFeature<DungeonSquadsDto>("/api/dungeons/squads/"+row.number,
                    JsonUtility.ToJson(row),ct,HttpMethod.Put),
                SelectSquad=(number,ct)=>ReadFeature<DungeonSquadsDto>("/api/dungeons/squads/selected/"+number,null,ct,HttpMethod.Put),
                Start=async (stage,heroes,ct)=>
                {
                    dungeonPreparation?.UseForeground();
                    await BattleOnlineLaunch.WaitForRetiredPreloadAsync(ct);
                    dungeonCategoryTitle=copy.Resolve("dungeon.type."+stage.typeId);
                    await StartDungeon(stage,heroes,ct);
                },
                PendingSweeps=pendingDungeonSweeps??=new Dictionary<string,DungeonSweepRequest>(StringComparer.Ordinal),
                Sweep=(stage,request,ct)=>SweepDungeon(stage,request,art,copy,ct),
                ReadEnemies=(stage,scope)=>ReadOriginalDungeonEnemies(stage,scope,copy),
                InspectEnemy=(enemy,scope)=>InspectDungeonEnemy(enemy,scope,copy),
                ShowEnergy=(map,amount,cap)=>AccountHeader.Amount(map,"energy",amount,cap),
                BindEnergyChanges=(scope,changed)=>
                {
                    var session=mailSession;
                    if(session==null)return;
                    // 副本页以自身读取的余额为起点，邮箱或其他货币的通知不得回填旧体力。
                    var prior=session.Summary?.energy;
                    void OnWallet(MailSummary summary)
                    {
                        var energy=summary?.energy;
                        if(scope.Token.IsCancellationRequested||energy==null||prior!=null&&energy.revision<=prior.revision)return;
                        prior=energy;
                        changed(energy.balance,(int)energy.naturalCap);
                    }
                    session.Changed+=OnWallet;
                    scope.Add(()=>session.Changed-=OnWallet);
                },
                BindHeader=(map,scope)=>
                {
                    AccountHeader.ShowPage(map,AccountHeaderPage.Hero);
                    var help=(RectTransform)map.Require<GameButton>("help").transform;
                    help.anchoredPosition=new Vector2(preparing?378f:296f,help.anchoredPosition.y);
                },
                ShowModel=(hero,image,scope)=>ShowDungeonModel(hero,image,scope,false),
                ShowMvp=(hero,image,scope)=>ShowDungeonModel(hero,image,scope,true),
                BindAvatar=BindDungeonAvatar,
                ReadImprintUnlock=ReadFormationUnlock,ApplyImprint=ChangeFormationImprint,
                CreateFormationRendering=async(map,heroes,scope)=>
                {
                    var characterLoad=pages.CharacterArt.Get();
                    var formationLoad=towerArt.Get();
                    await Task.WhenAll(characterLoad,formationLoad);
                    var characters=await characterLoad;
                    formationArt=await formationLoad;
                    scope.Token.ThrowIfCancellationRequested();
                    return FormationPresenter.BindModels(map,characters,formationArt,scope,heroes,firstFrame,previews);
                },
                BindFormationFilter=(map,coordinator,scope,changed)=>
                    FormationPresenter.BindFilter(map,formationArt??throw new InvalidOperationException("Formation art is not ready."),copy,coordinator,scope,changed,ConfigureFormationSets),
                BindFormationPortrait=async(hero,image,scope)=>
                    await FormationPresenter.BindPortrait(hero,image,await pages.CharacterArt.Get(),scope),
                InspectHero=(hero,ct)=>OpenCatalogInformationAsync(true,hero.templateId,ct,hero.level,hero.stars,hero.awakenings,heroInstanceId:hero.instanceId),
                RewardIcon=art.Material,RewardFrame=art.FrameForItem,
                InspectItem=(item,anchor,scope)=>InspectDungeonItem(item,anchor,scope,art,copy),
                OpenInventory=OpenDungeonInventory,
                ShowStatistics=(result,scope)=>ShowDungeonStatistics(scope,copy)
            },copy);
        }

        /// <summary>直接从当前英雄快照生成副本行，沿用同一次模板查找结果填充职业、属性及筛选信息。</summary>
        /// <param name="scope">BindingScope，副本配队页面的生命周期，关窗即取消。</param>
        /// <returns>Task&lt;DungeonHeroDto[]&gt;，顺序与服务端英雄背包一致的配队名册。</returns>
        private Task<DungeonHeroDto[]> ReadDungeonHeroes(BindingScope scope) =>
            ReadFormationRoster(scope.Token, (hero, definition, power, sets) => new DungeonHeroDto
            {
                instanceId = hero.instanceId, templateId = hero.templateId, name = definition.name,
                imprintBadge = pages.Heroes.Loaded.ImprintIcon(definition.growth?.nativeStars ?? 0, hero.imprintRank),
                lockBadge = hero.locked ? pages.Heroes.Loaded.rosterLock : null,
                skillPlus = hero.skillPlus, favorite = hero.favorite, representative = hero.representative,
                level = hero.level, stars = hero.stars, awakenings = hero.awakenings,
                combatPower = power, activeSets = sets,
                role = definition.role, element = definition.element, elementId = definition.elementId,
                classId = definition.heroClass, filterEffects = definition.filterEffects,
                imprintFormation = definition.imprintFormation, imprintSelf = hero.imprintSelf,
                imprintRank = hero.imprintRank, imprintUnlocked = hero.imprintUnlocked,
                formationEffect = OwnedHeroStats.ImprintBonus(definition,hero.imprintSelf,hero.imprintRank)
            });

        // hero 为 DungeonHeroDto 当前实例，ct 为 CancellationToken 弹板生命周期。
        // 返回 Task，给出碎片不足原因或确认框装配委托。已解锁的最新回执无需再次确认。
        private async Task<(string rejection,Action<BindingMap,BindingScope> decorate)> ReadFormationUnlock(
            DungeonHeroDto hero,CancellationToken ct)
        {
            var state=await heroInventory.FetchGrowthAsync(hero.instanceId,ct);
            ct.ThrowIfCancellationRequested();
            if(state.instanceId!=hero.instanceId||state.heroId!=hero.templateId||state.imprintRank!=hero.imprintRank)
                throw new System.IO.IOException("Invalid formation imprint quote.");
            hero.imprintUnlocked=state.imprintUnlocked;
            if(state.imprintUnlocked)return (null,null);
            var item=state.items?.FirstOrDefault(entry=>entry.action=="imprintUnlock");
            if(item==null||item.quantity<=0)return (ImprintLabels.NoShard,null);
            var inventory=pages.Inventory.Get();
            var rewards=OptionalRookieArt();
            await Task.WhenAll(inventory,rewards);
            ct.ThrowIfCancellationRequested();
            var map=inventory.Result.Root.GetComponent<BindingMap>();
            var bag=map.Require<BindingMap>("bagGrowth");
            var material=bag.Require<RectTransform>("icons").Find(NodeLabel.Path(item.icon));
            var icon=material?material.GetComponent<Image>().sprite:rewards.Result?rewards.Result.Icon(item.icon):null;
            if(!icon)throw new System.IO.IOException("Missing formation imprint material icon.");
            return (null,Decorate);

            // banner 为 BindingMap 通用确认板，owner 为 BindingScope 此次确认的生命周期。返回 void，素材与养成页共用。
            void Decorate(BindingMap banner,BindingScope owner)
            {
                HeroInventoryBinder.BuildUnlockQuestion(banner,map,item,icon,locale,out var amount,out var frame);
                amount.text=string.Format(ImprintLabels.Held,item.quantity.ToString("N0"));
                HoldTooltipBinding.BindItem(owner,frame.gameObject,frame.rectTransform,bag.Require<BindingMap>("itemTooltip"),
                    icon,RewardItemText.Kind(item.itemId),item.name,item.description??RewardItemText.Description(item.itemId),
                    GameText.Format(locale,"bag.growth.owned",item.quantity),frame.sprite);
            }
        }

        // hero 为 DungeonHeroDto 队员，self 为 bool 是否启用自身刻印，ct 为 CancellationToken 当前窗口令牌。
        // 返回 Task<DungeonHeroDto>，使用写入后刷新的名册计算效果和战力。回执不明只核对状态，绝不主动重发消耗请求。
        private async Task<DungeonHeroDto> ChangeFormationImprint(DungeonHeroDto hero,bool self,CancellationToken ct)
        {
            var command=new HeroGrowthCommand
            {
                requestId=Guid.NewGuid().ToString("N"),action=self&&!hero.imprintUnlocked?"imprintUnlock":"imprintSwitch",
                expectedHeroId=hero.templateId,expectedImprintRank=hero.imprintRank,imprintSelf=self
            };
            try
            {
                var receipt=await heroInventory.ApplyGrowthAsync(hero.instanceId,command,ct);
                if(receipt.instanceId!=hero.instanceId||receipt.heroId!=hero.templateId||receipt.imprintSelf!=self)
                    throw new System.IO.IOException("Invalid formation imprint receipt.");
            }
            catch(Exception error)when(!ct.IsCancellationRequested&&
                (error is HttpRequestException||error is System.IO.IOException||error is OperationCanceledException))
            {
                firstReads.ReconcileInventories();
            }
            using var owner=new BindingScope(ct);
            var roster=await ReadDungeonHeroes(owner);
            ct.ThrowIfCancellationRequested();
            return roster.Single(row=>row.instanceId==hero.instanceId&&row.templateId==hero.templateId&&
                row.imprintRank>0&&row.imprintUnlocked&&row.imprintSelf==self);
        }

        // owner 为 BindingScope 竞技场配队生命周期，ui 为 BindingMap 配队根，slots 为 string[] 四席实例编号，
        // refresh 为 Action<string,int> 更新英雄战力，notify 为 Action<string> 显示加载失败。返回 Task，弹板关闭时释放模板与图集。
        private async Task ShowTowerImprints(BindingScope owner,BindingMap ui,string[] slots,
            Action<string,int> refresh,Action<string> notify)
        {
            using var windows=new WindowCoordinator(owner.Token);
            try{await windows.ShowPageAsync(ShowPanel);}
            catch(OperationCanceledException)when(owner.Token.IsCancellationRequested){}
            catch(Exception error)
            {
                if(!owner.Token.IsCancellationRequested)
                {
                    Debug.LogWarning("Tower imprint panel: "+error.GetType().Name);
                    notify(locale.Resolve("arena.error.request_failed"));
                }
            }

            // lifetime 为 BindingScope 本次刻印窗口，返回 Task，等玩家关闭或页面退出后结束。
            async Task ShowPanel(BindingScope lifetime)
            {
                // 加载中的快照只属于点击时的队伍。避免在等待期间切队，配队页退出时由其自身恢复交互。
                var group=ui.GetComponent<CanvasGroup>();
                bool active=group.interactable;
                var art=assets.LoadAsync<GameObject>(DungeonReady.Address,lifetime);
                var labels=assets.LoadAsync<TextAsset>("dungeons/text",lifetime);
                var roster=ReadDungeonHeroes(lifetime);
                group.interactable=false;
                try{await Task.WhenAll(art,labels,roster);}
                finally{if(!owner.Token.IsCancellationRequested&&group)group.interactable=active;}
                lifetime.Token.ThrowIfCancellationRequested();
                var template=art.Result.GetComponent<BindingMap>();
                var panel=UnityEngine.Object.Instantiate(template.Require<BindingMap>("effectPanel"),ui.transform,false);
                lifetime.Add(()=>{if(panel)UnityEngine.Object.Destroy(panel.gameObject);});
                var services=new DungeonUiServices
                {
                    BindAvatar=BindDungeonAvatar,ReadImprintUnlock=ReadFormationUnlock,ApplyImprint=ChangeFormationImprint
                };
                var done=new TaskCompletionSource<bool>();
                using var stop=lifetime.Token.Register(()=>done.TrySetResult(false));
                var effects=new FormationMarkBinder(panel,template.Require<BindingMap>("sweepPanel"),lifetime,
                    services,new DungeonCopy(locale,labels.Result),refresh,()=>done.TrySetResult(true));
                effects.Open(slots,roster.Result);
                await done.Task;
            }
        }

        private async Task BindDungeonAvatar(DungeonHeroDto hero,Image image,BindingScope scope)
        {
            var characters=await pages.CharacterArt.Get();scope.Token.ThrowIfCancellationRequested();
            var faces=await characters.AcquireThumbnailsAsync(new[]{hero.templateId},scope);
            scope.Token.ThrowIfCancellationRequested();
            if(!image)return;
            image.sprite=faces.Get(hero.templateId);
            image.enabled=image.sprite;
            scope.Add(()=>{if(image){image.sprite=null;image.enabled=false;}});
        }

        private async Task ShowDungeonModel(DungeonHeroDto hero,RawImage image,BindingScope scope,bool portrait)
        {
            int slot=0;while(!dungeonRenderSlots.Add(slot))slot++;
            int renderSlot=slot;scope.Add(()=>dungeonRenderSlots.Remove(renderSlot));
            var characters=await pages.CharacterArt.Get();scope.Token.ThrowIfCancellationRequested();
            var source=await characters.AcquireSkeletonAsync(hero.templateId,portrait?CharacterSkeletonUse.Portrait:CharacterSkeletonUse.Model,scope);
            scope.Token.ThrowIfCancellationRequested();
            var player=new HeroRosterPortrait(image,1024,true,60000+renderSlot*2000,1.08f,0,matchSurfaceAspect:true);
            source.BeforeRelease(player.Dispose);
            if(!player.ShowSource(source.Value,portrait?null:hero.elementId)){player.Dispose();throw new InvalidOperationException("Missing dungeon hero presentation.");}
            Canvas.willRenderCanvases+=player.Tick;
            scope.Add(()=>{Canvas.willRenderCanvases-=player.Tick;player.Dispose();});
        }

        // id 为 string 掉落编号，fetch 为 Func<CancellationToken, Task<ArtifactInventorySnapshot>> 神器库存读取函数，
        // ct 为 CancellationToken 长按生命周期。返回 Task<long?>，非神器石交由其他库存继续处理。
        private static async Task<long?> ReadDungeonCharmAsync(string id,
            Func<CancellationToken, Task<ArtifactInventorySnapshot>> fetch, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (id is not ("lesserCharm" or "greaterCharm" or "epicCharm")) return null;
            var bag = (await fetch(ct))?.materials;
            ct.ThrowIfCancellationRequested();
            if (bag == null) throw new System.IO.InvalidDataException("Missing artifact material balances.");
            int count = id switch { "lesserCharm" => bag.lesserCharm, "greaterCharm" => bag.greaterCharm, _ => bag.epicCharm };
            if (count < 0) throw new System.IO.InvalidDataException("Invalid artifact material balance.");
            return count;
        }

        // item（DungeonItemDto）为实发奖励，art（DungeonUiArt）提供物品图和品质框，copy（ILocaleService）提供副本文案。
        // 返回 RewardNoticeBinder.Item 用于预览、普通结算和扫荡奖励。持有量另按背包实际余额读取。
        private static RewardNoticeBinder.Item DungeonMaterialNotice(DungeonItemDto item, DungeonUiArt art, ILocaleService copy)
        {
            string kind=RewardItemText.Kind(item.id);
            string description=RewardItemText.Description(item.id);
            return new RewardNoticeBinder.Item
            {
                ItemId=item.id,Icon=art.Material(item.id),Frame=art.FrameForItem(item.id),HasMaterialFrame=true,
                Name=copy.Resolve("dungeon.item."+item.id),
                Kind=string.IsNullOrEmpty(kind)?copy.Resolve("dungeon.item.kind"):kind,
                Description=string.IsNullOrEmpty(description)?copy.Resolve("dungeon.item.description"):description,
                Quantity=item.quantity.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)
            };
        }

        // item（DungeonItemDto）为奖励，anchor（RectTransform）为长按位置，owner（BindingScope）管理取消，
        // art（DungeonUiArt）与 copy（ILocaleService）提供图标和文案。返回 Task，读取持有量后显示提示。
        private async Task InspectDungeonItem(DungeonItemDto item,RectTransform anchor,BindingScope owner,DungeonUiArt art,ILocaleService copy)
        {
            owner.Token.ThrowIfCancellationRequested();
            // 无参数，返回 Task<long> 表示最新持有量。装备材料走专用库存接口，完整背包可能超过通用请求的 512 KiB 限制。
            async Task<long> ReadOwned()
            {
                var charm = await ReadDungeonCharmAsync(item.id, token => firstReads.ReadArtifactsAsync(token), owner.Token);
                if (charm.HasValue) return charm.Value;
                if(item.id=="reforge_crystal")
                {
                    var bag=await equipment.FetchAsync(owner.Token);
                    var quote=bag.materials?.reforge;
                    if(quote?.kind!=item.id || quote.available<0)
                        throw new System.IO.InvalidDataException("Missing reforge balance.");
                    return quote.available;
                }
                var growth=await ReadFeature<HeroGrowthBagState>("/api/inventory/growth",null,owner.Token);
                if(item.id=="gold")
                {
                    if(growth.gold<0)throw new System.IO.InvalidDataException("Invalid owned currency balance.");
                    return growth.gold;
                }
                if(growth.items==null)throw new System.IO.InvalidDataException("Missing growth material balances.");
                var material=growth.items.FirstOrDefault(row=>row.itemId==item.id);
                if(material!=null)
                {
                    if(material.quantity<0)throw new System.IO.InvalidDataException("Invalid owned growth material balance.");
                    return material.quantity;
                }
                var inventory=await equipment.FetchAsync(owner.Token);
                var enhancement=inventory.materials?.items?.FirstOrDefault(row=>row.kind==item.id);
                if(enhancement==null||enhancement.quantity<0)
                    throw new System.IO.InvalidDataException("Missing or invalid owned enhancement material balance.");
                return enhancement.quantity;
            }
            var prefabLoad=assets.LoadAsync<GameObject>("common/item-tooltip",owner);
            var ownedLoad=ReadOwned();
            await Task.WhenAll(prefabLoad,ownedLoad);
            owner.Token.ThrowIfCancellationRequested();
            var prefab=await prefabLoad;
            string owned=(await ownedLoad).ToString("N0",System.Globalization.CultureInfo.InvariantCulture);
            var overlay=BattleOnlineLaunch.IsActive?BattleOnlineLaunch.DungeonOverlayRoot:parent;
            ShowDungeonHold("dungeon-item",prefab,overlay,owner,map=>
            {
                var detail=DungeonMaterialNotice(item,art,copy);
                ItemTooltipBinder.Show(map,anchor,detail.Kind,detail.Name,detail.Description,420,
                    string.Format(copy.Resolve("dungeon.item.owned"),owned),true);
                map.Require<Image>("tooltipIcon").sprite=detail.Icon;
                if (detail.Frame) map.Require<Image>("tooltipItemBackground").sprite=detail.Frame;
            });
        }

        [Serializable,Preserve] private sealed class SweepReceipt
        {
            public string requestId,stageId;
            public ulong revision;
            public int count,energyCost,energy,naturalEnergyCap,rank;
            public long accountExperience;
            public RankUpReceipt rankUp;
            public DungeonLootRow rewards;
        }

        private async Task<DungeonSweepResult> SweepDungeon(DungeonStageDto stage,DungeonSweepRequest request,
            DungeonUiArt art,ILocaleService copy,CancellationToken ct)
        {
            var receipt=await ReadFeature<SweepReceipt>("/api/dungeons/stages/"+Uri.EscapeDataString(stage.id)+"/sweep",
                JsonUtility.ToJson(request),ct);
            if(receipt.requestId!=request.requestId||receipt.stageId!=stage.id||receipt.revision!=request.revision||
                receipt.count!=request.count||receipt.energyCost!=request.expectedEnergyCost||
                receipt.energy<0||receipt.rank<1||receipt.naturalEnergyCap<1||
                receipt.rewards?.materials==null||receipt.rewards.equipment==null)
                throw new System.IO.IOException("invalid_sweep_receipt");
            firstReads.ReconcileInventories();
            firstReads.ReconcileEquipment();
            await RefreshRankAccountAsync(ct);
            ct.ThrowIfCancellationRequested();
            return new DungeonSweepResult
            {
                rank=receipt.rank,energy=receipt.energy,naturalEnergyCap=receipt.naturalEnergyCap,
                ShowRewards=owner=>ShowSweepReceipt(owner,receipt,art,copy)
            };
        }

        // owner（BindingScope）管理页面，receipt（SweepReceipt）为扫荡收据，art（DungeonUiArt）与 copy（ILocaleService）提供展示数据。
        // 返回 Task，奖励弹板关闭后继续处理升级通知。
        private async Task ShowSweepReceipt(BindingScope owner,SweepReceipt receipt,DungeonUiArt art,ILocaleService copy)
        {
            var items=new List<RewardNoticeBinder.Item>();
            foreach(var material in receipt.rewards.materials)
                items.Add(DungeonMaterialNotice(material,art,copy));
            if(receipt.rewards.equipment.Length!=0)
            {
                var inventory=await pages.Inventory.Get();
                var cards=(await pages.Heroes.Get()).gearCards;
                owner.Token.ThrowIfCancellationRequested();
                var browser=inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                AddSweepEquipment(items,receipt.rewards.equipment,browser,cards,copy);
            }
            await ShowTransferReward(new RewardNoticeBinder.Presentation
            {
                Title=copy.Resolve("dungeon.sweep.completed"),
                Message=string.Format(copy.Resolve("dungeon.sweep.receipt"),receipt.count,
                    receipt.energyCost,receipt.accountExperience),
                CloseLabel=copy.Resolve("dungeon.tapClose"),Items=items.ToArray()
            },owner.Token);
            owner.Token.ThrowIfCancellationRequested();
            if(receipt.rankUp?.IsValid==true)
                await ShowRankNoticeAsync(receipt.rankUp.currentRank,receipt.rankUp.energyCredit,
                    receipt.rankUp.previousCap,receipt.rankUp.currentCap);
        }

        private static void AddSweepEquipment(List<RewardNoticeBinder.Item> items,EquipmentInventoryItem[] drops,
            BindingMap browser,GearCardArt cards,ILocaleService copy)
        {
            var slot=browser.Require<BindingMap>("singleSlot");
            var thumbnail=slot.Require<BindingMap>("popupItem").Require<BindingMap>("card");
            BindingMap preview=null;
            void Hide(){if(preview)preview.gameObject.SetActive(false);}

            foreach(var piece in drops)
            {
                var icon=SingleSlotEquipmentBinder.ResolveIcon(browser,cards,piece);
                var frame=browser.Require<Image>("grade_"+piece.grade).sprite;
                items.Add(new RewardNoticeBinder.Item {Icon=icon,Frame=frame,BindInspection=Bind});

                void Bind(BindingScope scope,RectTransform origin)
                {
                    // Replace only this grid cell's generic artwork with the inventory's square card.
                    origin.GetComponent<Image>().enabled=false;
                    origin.parent.GetComponent<Image>().enabled=false;
                    var card=UnityEngine.Object.Instantiate(thumbnail,origin,false);
                    var rect=(RectTransform)card.transform;
                    rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
                    rect.anchoredPosition=Vector2.zero;
                    rect.sizeDelta=origin.rect.size*(12f/84f);
                    var binder=new EquipmentItemCardBinder(card);
                    binder.Set(icon,frame,SingleSlotEquipmentBinder.ResolveSetIcon(browser,cards,piece.setId),
                        null,null,piece.itemLevel,piece.enhanceLevel,null);
                    binder.SetSelected(false);
                    var select=binder.Select;
                    select.interactable=true;
                    select.targetGraphic=card.Require<Image>("icon");
                    select.targetGraphic.raycastTarget=true;
                    select.BindForWindow(scope,()=>Show(false));
                    HoldTooltipBinding.Bind(select.gameObject,scope,()=>Show(true),Hide);
                    card.gameObject.SetActive(true);

                    void Show(bool held)
                    {
                        // Use one read-only popup outside the scroll mask. A hold must retain the original pointer.
                        if(!preview)
                        {
                            preview=UnityEngine.Object.Instantiate(slot,origin.GetComponentInParent<Canvas>().transform,false);
                            scope.Add(()=>{if(preview)UnityEngine.Object.Destroy(preview.gameObject);});
                            preview.Require<GameButton>("dismiss").BindForWindow(scope,Hide);
                        }
                        if(!preview.TryGetComponent<CanvasGroup>(out var group))group=preview.gameObject.AddComponent<CanvasGroup>();
                        group.blocksRaycasts=group.interactable=!held;
                        SingleSlotEquipmentBinder.ShowPreview(preview,browser,copy,piece,cards);
                        preview.gameObject.SetActive(true);
                    }
                }
            }
        }

        [Serializable,Preserve] private sealed class DungeonInspection { public DungeonEnemyRow[] enemies; }
        [Serializable,Preserve] private sealed class DungeonEnemyRow
        { public string definitionId,nameKey,element,rank,formId,presentationId;public int level,waveIndex;public string[] skillIds; }
        [Serializable,Preserve] private sealed class DungeonTextSource { public DungeonTextRow[] rows; }
        [Serializable,Preserve] private sealed class DungeonTextRow { public string key,text; }
        private sealed class DungeonCopy : ILocaleService
        {
            private readonly ILocaleService fallback;private readonly Dictionary<string,string> labels;
            public DungeonCopy(ILocaleService fallback,TextAsset source)
            {this.fallback=fallback;labels=JsonUtility.FromJson<DungeonTextSource>(source.text).rows.ToDictionary(r=>r.key,r=>r.text);}
            public string TextLocale=>fallback.TextLocale;public string VoiceLocale=>fallback.VoiceLocale;
            public event Action TextChanged {add=>fallback.TextChanged+=value;remove=>fallback.TextChanged-=value;}
            public void SelectText(string next)=>fallback.SelectText(next);public void SelectVoice(string next)=>fallback.SelectVoice(next);
            public string Resolve(string key)=>labels.TryGetValue(key,out var value)?value:fallback.Resolve(key);
        }
    }
}
