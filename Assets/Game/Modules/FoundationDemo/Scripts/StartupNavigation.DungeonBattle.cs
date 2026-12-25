using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private string dungeonRequestId,dungeonRequestBody;
        private BattleSnapshot dungeonFinal;

        // Exit restores the setup canvas before the result check and wallet refresh finish.
        // Until then only the confirmed restart can own a new launch.
        private Task StartDungeon(DungeonStageDto stage,string[] heroes,CancellationToken ct)
            =>endingDungeon ? Task.CompletedTask : LaunchDungeon(stage,heroes,ct);

        private async Task LaunchDungeon(DungeonStageDto stage,string[] heroes,CancellationToken ct)
        {
            if(startingDungeon||BattleOnlineLaunch.IsActive)return;
            startingDungeon=true;
            try
            {
                string identity=stage.id+"|"+string.Join("|",heroes);
                if(dungeonRequestBody!=identity){dungeonRequestBody=identity;dungeonRequestId=Guid.NewGuid().ToString("N");}
                var input=JsonUtility.ToJson(new ChallengeInput{requestId=dungeonRequestId,heroInstanceIds=heroes});
                using var curtain = new BattleOnlineLaunch.DungeonCurtain(ct);
                double requested = Time.realtimeSinceStartupAsDouble;
                var invitation=await ReadFeature<ArtifactTrialInvitation>("/api/dungeons/stages/"+Uri.EscapeDataString(stage.id)+"/start",input,ct);
                if (Debug.isDebugBuild)
                    Debug.Log("ASTRAL_DUNGEON_INVITATION requestMs=" +
                        ((Time.realtimeSinceStartupAsDouble - requested) * 1000).ToString("F0", System.Globalization.CultureInfo.InvariantCulture));
                var artifactArt=await pages.Artifacts.Get();ct.ThrowIfCancellationRequested();
                dungeonStage=stage;dungeonHeroes=(string[])heroes.Clone();dungeonFinal=null;
                dungeonBattleId=invitation.opening.snapshot.battleId;
                await BattleOnlineLaunch.LoadDungeonAsync(assets,scenes,endpoint,invitation.roomId,dungeonBattleId,
                    invitation.contentHash,invitation.battleContentHash,await socialBearer(ct),ct,
                    id=>{var item=artifactArt.Find(id);return(item?.template.Name,item?.combatIcon);},currentPresentation,
                    new DungeonBattleUi(stage.displayName,request=>EndDungeonForNavigation(false,request),
                        request=>EndDungeonForNavigation(true,request),stage.id,dungeonCategoryTitle)
                        {RankBeforeClear=CreateDungeonRankPreview(dungeonBattleId)},dungeonPreparation,curtain);
                dungeonPreparation=null;
                dungeonRequestId=dungeonRequestBody=null;
            }
            catch
            {
                // Keep the accepted request for an idempotent retry, but no battle route owns a failed entry.
                dungeonPreparation?.Dispose();dungeonPreparation=null;
                dungeonBattleId=null;dungeonFinal=null;
                throw;
            }
            finally{startingDungeon=false;}
        }

        // Repeat and next-stage requests run after the previous battle has already unloaded.
        private async Task StartDungeonAfterExit(DungeonStageDto stage,string[] heroes)
        {
            try { await LaunchDungeon(stage,heroes,token); }
            catch (IOException error) when ((error.Message=="equipment_inventory_full" || error.Message=="energy_insufficient") && !token.IsCancellationRequested)
            {
                await ShowDungeonReady(stage,token,inventoryFull:error.Message=="equipment_inventory_full");
            }
        }

        private async Task<bool> AbandonDungeonForExit(string id,bool restart,CancellationToken ct,Func<Task> exit)
        {
            // The POST commits the abandon and normally returns HTTP 204. Stop the old
            // scene before polling its closed room, and use the login token after unload.
            string path="/api/dungeons/battles/"+Uri.EscapeDataString(id);
            var receipt=await ReadFeature<DungeonReceipt>(path+"/abandon","{}",ct);
            await exit();
            if(!restart)return false;
            // The idempotent POST also succeeds if completion won the race. Only a
            // verified abandon may start another paid attempt. Otherwise return to setup.
            try
            {
                receipt??=await ReadFeature<DungeonReceipt>(path+"/result",null,token);
                return receipt!=null && receipt.id==id && receipt.finished && receipt.abandoned && receipt.outcome==0;
            }
            catch(Exception error) when(error is IOException || error is InvalidDataException || error is ArgumentException)
            {
                Debug.LogWarning("Dungeon restart could not be verified: "+error.GetType().Name);
                return false;
            }
        }

        private async Task EndDungeonForNavigation(bool restart,CancellationToken ct)
        {
            if(endingDungeon||string.IsNullOrEmpty(dungeonBattleId))return;
            endingDungeon=true;
            try
            {
                string id=dungeonBattleId;var stage=dungeonStage;var heroes=(string[])dungeonHeroes.Clone();
                async Task Exit()
                {
                    ct.ThrowIfCancellationRequested();
                    firstReads.ReconcileInventories();firstReads.ReconcileEquipment();
                    dungeonResultScope?.Dispose();dungeonResultScope=null;
                    var final=dungeonFinal;dungeonBattleId=null;dungeonFinal=null;suppressDungeonReturning=true;
                    try{await BattleOnlineLaunch.ExitAsync();}
                    catch{if(BattleOnlineLaunch.IsActive){dungeonBattleId=id;dungeonFinal=final;}throw;}
                    finally{suppressDungeonReturning=false;}
                }
                bool retry=await AbandonDungeonForExit(id,restart,ct,Exit);
                await RefreshRankAccountAsync(token);
                if(retry)await StartDungeonAfterExit(stage,heroes);
                else await ShowDungeonReady(stage,token);
            }
            finally{endingDungeon=false;}
        }

        private DungeonReceipt preparedDungeonReceipt;
        private string earlyDungeonRankId;

        // This is a GET of an already committed result. Never wait on network or
        // asset I/O to start CLEAR. Slow or failed preparation uses the normal notice.
        private Func<bool,bool> CreateDungeonRankPreview(string id)
        {
            preparedDungeonReceipt=null;
            earlyDungeonRankId=null;
            BindingScope preview=null;
            SocialPanel panel=null;
            Action show=null;
            double until=0;
            async Task Prepare()
            {
                try
                {
                    var receipt=await ReadFeature<DungeonReceipt>("/api/dungeons/battles/"+id+"/result",null,preview.Token);
                    if(id!=dungeonBattleId||preview.Token.IsCancellationRequested||receipt.id!=id||!receipt.finished||
                        receipt.abandoned||receipt.outcome!=(int)BattleOutcome.AllyVictory)return;
                    preparedDungeonReceipt=receipt;
                    var rank=receipt.rankUp;
                    if(rank?.IsValid!=true)return;
                    panel=new SocialPanel(BattleOnlineLaunch.DungeonOverlayRoot,220,preview.Token,fadePortal:false);
                    panel.Parent.gameObject.SetActive(false);
                    await panel.OpenAsync(async scope=>
                    {
                        var art=await assets.LoadAsync<RankUpArt>(RankUpArt.Address,scope);
                        var page=await panel.CreateViewAsync<RankUp>(views,assets,scope);
                        scope.Token.ThrowIfCancellationRequested();
                        show=()=>
                        {
                            panel.Parent.gameObject.SetActive(true);
                            new RankUpBinder(page).Open(scope,rank.currentRank,rank.energyCredit,art,()=>
                            {panel.Dispose();return Task.CompletedTask;});
                        };
                    });
                }
                catch(OperationCanceledException)when(preview.Token.IsCancellationRequested){}
                catch(Exception error){show=null;Debug.LogWarning("Dungeon rank preview: "+error.GetType().Name);}
            }
            return ready=>
            {
                if(id!=dungeonBattleId||token.IsCancellationRequested)return false;
                if(!ready)
                {
                    dungeonResultScope?.Dispose();
                    dungeonResultScope=preview=new BindingScope(token);
                    _=Prepare();
                    return false;
                }
                if(preview==null||preview.Token.IsCancellationRequested)return false;
                if(show!=null&&panel.IsOpen)
                {
                    var open=show;show=null;
                    try
                    {
                        open();
                        earlyDungeonRankId=id;
                        until=Time.realtimeSinceStartupAsDouble+3;
                    }
                    catch(Exception error){Debug.LogWarning("Dungeon rank display: "+error.GetType().Name);}
                }
                if(until>Time.realtimeSinceStartupAsDouble&&panel.IsOpen)return true;
                preview.Dispose();
                return false;
            };
        }

        private void DungeonFinished(string id,BattleSnapshot snapshot)
        {
            if(id!=dungeonBattleId||dungeonResultTask!=null&&!dungeonResultTask.IsCompleted)return;
            dungeonFinal=snapshot;dungeonResultTask=PresentDungeonResult(id,snapshot);
        }

        private async Task PresentDungeonResult(string id,BattleSnapshot snapshot)
        {
            var scope=new BindingScope(token);
            dungeonResultScope?.Dispose();dungeonResultScope=scope;
            try
            {
                var viewTask=views.CreateAsync<DungeonReward>(assets,BattleOnlineLaunch.DungeonOverlayRoot,scope);
                var servicesTask=DungeonServices(scope);
                var receiptTask=preparedDungeonReceipt?.id==id ? Task.FromResult(preparedDungeonReceipt) :
                    ReadFeature<DungeonReceipt>("/api/dungeons/battles/"+id+"/result",null,scope.Token);
                preparedDungeonReceipt=null;
                await Task.WhenAll(viewTask,servicesTask,receiptTask);
                var view=await viewTask;
                var (services,copy)=await servicesTask;
                var receipt=await receiptTask;
                if(!receipt.finished||receipt.id!=id)throw new InvalidDataException("Dungeon settlement is not ready.");
                firstReads.ReconcileInventories();firstReads.ReconcileEquipment();
                bool victory=receipt.outcome==(int)BattleOutcome.AllyVictory;
                var rosterTask=victory?services.ReadHeroes(scope):Task.FromResult(Array.Empty<DungeonHeroDto>());
                await Task.WhenAll(RefreshRankAccountAsync(scope.Token),rosterTask);
                var roster=await rosterTask;
                var byId=roster.ToDictionary(h=>h.instanceId);
                var allies=receipt.allies.Where(h=>byId.ContainsKey(h.instanceId)).Select(h=>byId[h.instanceId]).ToArray();
                if(allies.Length!=0)
                {
                    var characters=await pages.CharacterArt.Get();
                    var faces=characters.AcquireThumbnailsAsync(allies.Select(hero=>hero.templateId),scope);
                    var caps=Task.WhenAll(allies.Select(async hero=>hero.maxLevel=(await heroInventory.FetchGrowthAsync(hero.instanceId,scope.Token)).levelCap));
                    await Task.WhenAll(faces,caps);
                    scope.Token.ThrowIfCancellationRequested();
                    var heroFaces=await faces;
                    foreach(var hero in allies)hero.face=heroFaces.Get(hero.templateId);
                }
                var mvpUnit=snapshot.Units.Where(u=>u.Slot.Side==BattleSide.Ally).OrderByDescending(u=>
                    u.Contribution.Damage+u.Contribution.Healing+u.Contribution.DamageTaken).FirstOrDefault();
                string mvpId=receipt.allies.FirstOrDefault(h=>h.slot==mvpUnit?.Slot.Position)?.instanceId;
                var mvp=allies.FirstOrDefault(h=>h.instanceId==mvpId)??allies.FirstOrDefault();
                var result=new DungeonRewardDto{battleId=id,outcome=receipt.outcome==(int)BattleOutcome.AllyVictory?"ally_win":"enemy_win",
                    rank=receipt.rank,accountExperience=receipt.accountExperience,energyCredit=receipt.rankUp?.energyCredit??0,
                    energyRefund=receipt.energyRefund,
                    mvp=mvp,heroes=allies.Select(h=>new DungeonRewardHero{hero=h}).ToArray(),
                    items=receipt.rewards.materials.Concat(receipt.rewards.equipment.Select(e=>new DungeonItemDto{id=e.instanceId,instanceId=e.instanceId,quantity=1,itemLevel=e.itemLevel})).ToArray()};
                var profile=profileSession.Self;
                if(profile?.rank?.available==true&&profile.rank.value==receipt.rank&&profile.rank.nextThreshold>profile.rank.currentThreshold)
                {
                    result.rankExpCurrent=Math.Max(0,profile.rank.experience-profile.rank.currentThreshold);
                    result.rankExpRequired=profile.rank.nextThreshold-profile.rank.currentThreshold;
                }
                if(victory&&!string.IsNullOrEmpty(profile?.avatarId))
                {
                    var faces=await (await pages.CharacterArt.Get()).AcquireThumbnailsAsync(new[]{profile.avatarId},scope);
                    result.accountFace=faces.Get(profile.avatarId);
                }
                if(receipt.rewards.equipment.Length!=0)
                {
                    if(receipt.rewards.equipment.Any(e=>!Guid.TryParseExact(e.instanceId,"N",out _)))
                        throw new InvalidDataException("Dungeon equipment rewards require their awarded inventory identity.");
                    var gear=receipt.rewards.equipment.ToDictionary(e=>e.instanceId);
                    var inventory=await pages.Inventory.Get();
                    var cards=(await pages.Heroes.Get()).gearCards;
                    scope.Token.ThrowIfCancellationRequested();
                    var browser=inventory.Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                    foreach(var item in result.items)
                        if(item.instanceId!=null&&gear.TryGetValue(item.instanceId,out var drop))
                            item.setIcon=SingleSlotEquipmentBinder.ResolveSetIcon(browser,cards,drop.setId);

                    var materialIcon=services.RewardIcon;var materialFrame=services.RewardFrame;var materialInspect=services.InspectItem;
                    services.RewardIcon=key=>gear.TryGetValue(key,out var item)?SingleSlotEquipmentBinder.ResolveIcon(browser,cards,item):materialIcon(key);
                    services.RewardFrame=key=>gear.TryGetValue(key,out var item)?browser.Require<Image>("grade_"+item.grade).sprite:materialFrame(key);
                    services.InspectItem=(item,anchor,owner)=>gear.TryGetValue(item.id,out var piece)?InspectDungeonEquipment(piece,owner,browser):materialInspect(item,anchor,owner);
                }
                async Task Confirm()
                {
                    await ShowDungeonActions(view,scope,copy);
                    view.Hide();
                    BattleOnlineLaunch.SetDungeonOverlayBlocked(false);
                    await RefreshRankAccountAsync(scope.Token);
                    if(receipt.rankUp?.IsValid==true)
                    {
                        if(earlyDungeonRankId!=id)
                            await ShowRankNoticeAsync(receipt.rankUp.currentRank,receipt.rankUp.energyCredit,receipt.rankUp.previousCap,receipt.rankUp.currentCap);
                        else if(receipt.rankUp.currentCap>receipt.rankUp.previousCap)
                            await ShowRankCapNoticeAsync(receipt.rankUp.previousCap,receipt.rankUp.currentCap);
                    }
                }
                await new DungeonRewardBinder(view,copy,services,Confirm).OpenAsync(scope,result,
                    progress=>BattleOnlineLaunch.FadeDungeonResult(id,progress));
                scope.Token.ThrowIfCancellationRequested();
                // Keep FAILED alive behind the refund and statistics controls until Confirm.
                if(victory)BattleOnlineLaunch.CompleteDungeonResult(id,visible:true);
                if(victory&&mvp!=null)BattleOnlineLaunch.PlayDungeonVictory(mvp.templateId);
            }
            catch(OperationCanceledException)when(scope.Token.IsCancellationRequested){CloseFailedResult();}
            catch(Exception error)
            {
                Debug.LogError("Dungeon result could not be displayed: "+error.GetType().Name);
                CloseFailedResult();
            }
            void CloseFailedResult()
            {
                scope.Dispose();
                if(!ReferenceEquals(dungeonResultScope,scope))return;
                dungeonResultScope=null;
                BattleOnlineLaunch.CompleteDungeonResult(id,visible:false);
            }
        }

        private async Task ShowDungeonActions(DungeonReward view,BindingScope scope,ILocaleService copy)
        {
            var page=await ReadFeature<DungeonPageDto>("/api/dungeons",null,scope.Token);
            scope.Token.ThrowIfCancellationRequested();
            var next=page.stages.FirstOrDefault(s=>s.typeId==dungeonStage.typeId&&s.difficulty==dungeonStage.difficulty+1);
            var repeat=page.stages.First(s=>s.id==dungeonStage.id);
            string leaveLabel=copy.Resolve("dungeon.leave"),lobbyLabel=copy.Resolve("dungeon.lobby"),
                repeatLabel=copy.Resolve("dungeon.repeat"),nextLabel=copy.Resolve("dungeon.next");
            var source=view.Root.GetComponent<BindingMap>().Require<BindingMap>("terminal");
            var composing=new BindingScope(scope.Token);
            var detach=scope.Add(composing.Dispose);
            try
            {
                var actions=UnityEngine.Object.Instantiate(source,BattleOnlineLaunch.DungeonOverlayRoot,false);
                actions.gameObject.SetActive(false);
                composing.Add(()=>{if(actions){actions.gameObject.SetActive(false);UnityEngine.Object.Destroy(actions.gameObject);}});
                actions.Require<GameText>("leaveLabel").text=leaveLabel;
                actions.Require<GameText>("lobbyLabel").text=lobbyLabel;
                actions.Require<GameText>("repeatLabel").text=repeatLabel;
                actions.Require<GameText>("nextLabel").text=nextLabel;
                string balance=page.energy.ToString(System.Globalization.CultureInfo.InvariantCulture);
                actions.Require<GameText>("repeatCost").text=repeat.energyCost.ToString(System.Globalization.CultureInfo.InvariantCulture)+"/"+balance;
                actions.Require<GameText>("nextCost").text=next==null?"":next.energyCost.ToString(System.Globalization.CultureInfo.InvariantCulture)+"/"+balance;
                actions.Require<GameButton>("leave").Bind(composing,_=>BattleOnlineLaunch.ExitAsync());
                actions.Require<GameButton>("lobby").Bind(composing,async _=>
                {
                    string old=dungeonBattleId;dungeonBattleId=null;
                    try{await BattleOnlineLaunch.ExitAsync();}
                    catch{dungeonBattleId=old;throw;}
                    scope.Dispose();if(ReferenceEquals(dungeonResultScope,scope))dungeonResultScope=null;
                    await ShowHome();
                });
                actions.Require<GameButton>("repeat").interactable=page.energy>=repeat.energyCost&&DungeonSelection.CanEnter(repeat,page.rank);
                actions.Require<GameButton>("next").interactable=next!=null&&page.energy>=next.energyCost&&DungeonSelection.CanEnter(next,page.rank);
                bool leaving=false;
                async Task Again(DungeonStageDto stage)
                {
                    if(leaving)return;leaving=true;
                    var formation=(string[])dungeonHeroes.Clone();
                    // Returning is suppressed only for a new accepted launch after the old scene has fully unloaded.
                    string old=dungeonBattleId;dungeonBattleId=null;
                    try{await BattleOnlineLaunch.ExitAsync();}
                    catch{dungeonBattleId=old;leaving=false;throw;}
                    scope.Dispose();if(ReferenceEquals(dungeonResultScope,scope))dungeonResultScope=null;
                    await StartDungeonAfterExit(stage,formation);
                }
                actions.Require<GameButton>("repeat").Bind(composing,_=>Again(repeat));
                actions.Require<GameButton>("next").Bind(composing,_=>Again(next));
                composing.Token.ThrowIfCancellationRequested();
                actions.gameObject.SetActive(true);
            }
            catch
            {
                detach();composing.Dispose();throw;
            }
        }

        private async Task OpenDungeonInventory(BindingScope owner)
        {
            owner.Token.ThrowIfCancellationRequested();
            var panel=new SocialPanel(BattleOnlineLaunch.DungeonOverlayRoot,185,owner.Token);
            owner.Add(panel.Dispose);
            await panel.OpenAsync(async scope=>
            {
                var view=await views.CreateAsync<HeroInventory>(assets,panel.Parent,scope);
                var items = HeaderItems(scope);
                items.BindEnhancement(view.Root.GetComponent<BindingMap>());
                foreach (var header in view.Root.GetComponentsInChildren<BindingMap>(true))
                    if (AccountHeader.TryGetPage(header, out _)) items.BindAccount(header);
                var binder=new HeroInventoryBinder(view,await pages.Heroes.Get(),await pages.CharacterArt.Get(),locale,
                    firstReads.ReadHeroesAsync,()=>{panel.Close();return Task.CompletedTask;},await pages.Artifacts.Get(),
                    artifacts,firstReads.ReadArtifactsAsync,equipment,firstReads.ReadEquipmentAsync,growthApi:heroInventory)
                {
                    OpenPotionChoice = (choice, ct) => ShowPotionChoiceAsync(choice, ct, panel.Parent)
                };
                await binder.OpenAsync(false,scope,firstReads.Heroes,firstReads.Artifacts,firstReads.Equipment);
            });
        }

        private async Task ShowDungeonStatistics(BindingScope owner,ILocaleService copy)
        {
            if(dungeonFinal==null)return;
            var art=await pages.CharacterArt.Get();
            var faces=await art.AcquireThumbnailsAsync(dungeonFinal.Units.Where(u=>u.Slot.Side==BattleSide.Ally).Select(u=>u.DefinitionId),owner);
            var transition=await assets.LoadAsync<BattleOnlineTransitionAssets>(BattleOnlineTransitionAssets.Address,owner);
            var sprites=dungeonFinal.Units.Where(u=>u.Slot.Side==BattleSide.Ally).Select(u=>u.DefinitionId).Distinct()
                .ToDictionary(id=>id+"_s",faces.Get);
            IDisposable panel=null;
            panel=BattlePartyStats.Open(BattleOnlineLaunch.DungeonOverlayRoot,transition,dungeonFinal,sprites,()=>panel?.Dispose());
            owner.Add(panel.Dispose);
        }

        private Task InspectDungeonEquipment(EquipmentInventoryItem item,BindingScope owner,BindingMap browser)
        {
            owner.Token.ThrowIfCancellationRequested();
            var source=browser.Require<BindingMap>("singleSlot").gameObject;
            ShowDungeonHold("dungeon-gear",source,BattleOnlineLaunch.DungeonOverlayRoot,owner,
                map=>SingleSlotEquipmentBinder.ShowPreview(map,browser,locale,item,pages?.Heroes.Loaded?.gearCards));
            return Task.CompletedTask;
        }

        private void ShowDungeonHold(string prefix,GameObject prefab,Transform overlay,BindingScope owner,Action<BindingMap> present)
        {
            string key=prefix+Guid.NewGuid().ToString("N");
            windows.ShowOverlay(key,scope=>
            {
                var root=UnityEngine.Object.Instantiate(prefab,overlay,false);root.SetActive(false);
                scope.Add(()=>{if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}});
                // Both detail panels have a full-screen dismiss button. A hold must keep its original pointer target.
                if(!root.TryGetComponent<CanvasGroup>(out var group))group=root.AddComponent<CanvasGroup>();
                group.blocksRaycasts=group.interactable=false;
                present(root.GetComponent<BindingMap>());
                scope.Add(owner.Add(()=>windows.CloseOverlay(key)));
                owner.Token.ThrowIfCancellationRequested();
                root.SetActive(true);
            });
        }

        [Serializable,Preserve] private sealed class DungeonReceipt
        {
            public string id;public bool finished,abandoned;public int outcome,rank,energyRefund;
            public long accountExperience;public RankUpReceipt rankUp;public DungeonLootRow rewards;public DungeonAllyRow[] allies;
        }
        [Serializable,Preserve] private sealed class DungeonAllyRow{public string instanceId;public int slot;}
        [Serializable,Preserve] private sealed class DungeonLootRow{public DungeonItemDto[] materials;public EquipmentInventoryItem[] equipment;}
    }
}
