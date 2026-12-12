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

        private async Task StartDungeon(DungeonStageDto stage,string[] heroes,CancellationToken ct)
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
                        request=>EndDungeonForNavigation(true,request),stage.id,dungeonCategoryTitle),dungeonPreparation,curtain);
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

        private async Task EndDungeonForNavigation(bool restart,CancellationToken ct)
        {
            if(endingDungeon||string.IsNullOrEmpty(dungeonBattleId))return;
            endingDungeon=true;
            try
            {
                string id=dungeonBattleId;var stage=dungeonStage;var heroes=(string[])dungeonHeroes.Clone();
                var abandoned=await ReadFeature<DungeonReceipt>("/api/dungeons/battles/"+id+"/abandon","{}",ct);
                if(!abandoned.finished||!abandoned.abandoned)throw new InvalidDataException("The active dungeon was not abandoned.");
                firstReads.ReconcileInventories();firstReads.ReconcileEquipment();
                var final=dungeonFinal;dungeonBattleId=null;dungeonFinal=null;suppressDungeonReturning=true;
                try{await BattleOnlineLaunch.ExitAsync();}
                catch{dungeonBattleId=id;dungeonFinal=final;throw;}
                finally{suppressDungeonReturning=false;}
                if(restart)await StartDungeon(stage,heroes,token);
                else await ShowDungeonReady(stage,token);
            }
            finally{endingDungeon=false;}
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
                var view=await views.CreateAsync<DungeonReward>(assets,BattleOnlineLaunch.DungeonOverlayRoot,scope);
                var (services,copy)=await DungeonServices(scope);
                var receipt=await ReadFeature<DungeonReceipt>("/api/dungeons/battles/"+id+"/result",null,scope.Token);
                if(!receipt.finished||receipt.id!=id)throw new InvalidDataException("Dungeon settlement is not ready.");
                firstReads.ReconcileInventories();firstReads.ReconcileEquipment();
                await RefreshRankAccountAsync(scope.Token);
                var roster=await services.ReadHeroes(scope);
                var byId=roster.ToDictionary(h=>h.instanceId);
                var allies=receipt.allies.Where(h=>byId.ContainsKey(h.instanceId)).Select(h=>byId[h.instanceId]).ToArray();
                var heroFaces=await (await pages.CharacterArt.Get()).AcquireThumbnailsAsync(allies.Select(hero=>hero.templateId),scope);
                scope.Token.ThrowIfCancellationRequested();
                foreach(var hero in allies)hero.face=heroFaces.Get(hero.templateId);
                await Task.WhenAll(allies.Select(async hero=>hero.maxLevel=(await heroInventory.FetchGrowthAsync(hero.instanceId,scope.Token)).levelCap));
                var mvpUnit=snapshot.Units.Where(u=>u.Slot.Side==BattleSide.Ally).OrderByDescending(u=>
                    u.Contribution.Damage+u.Contribution.Healing+u.Contribution.DamageTaken).FirstOrDefault();
                string mvpId=receipt.allies.FirstOrDefault(h=>h.slot==mvpUnit?.Slot.Position)?.instanceId;
                var mvp=allies.FirstOrDefault(h=>h.instanceId==mvpId)??allies.FirstOrDefault();
                var result=new DungeonRewardDto{battleId=id,outcome=receipt.outcome==(int)BattleOutcome.AllyVictory?"ally_win":"enemy_win",
                    rank=receipt.rank,accountExperience=receipt.accountExperience,energyCredit=receipt.rankUp?.energyCredit??0,
                    mvp=mvp,heroes=allies.Select(h=>new DungeonRewardHero{hero=h}).ToArray(),
                    items=receipt.rewards.materials.Concat(receipt.rewards.equipment.Select(e=>new DungeonItemDto{id=e.instanceId,instanceId=e.instanceId,quantity=1,itemLevel=e.itemLevel})).ToArray()};
                var profile=profileSession.Self;
                if(profile?.rank?.available==true&&profile.rank.value==receipt.rank&&profile.rank.nextThreshold>profile.rank.currentThreshold)
                {
                    result.rankExpCurrent=Math.Max(0,profile.rank.experience-profile.rank.currentThreshold);
                    result.rankExpRequired=profile.rank.nextThreshold-profile.rank.currentThreshold;
                }
                if(!string.IsNullOrEmpty(profile?.avatarId))
                {
                    var faces=await (await pages.CharacterArt.Get()).AcquireThumbnailsAsync(new[]{profile.avatarId},scope);
                    result.accountFace=faces.Get(profile.avatarId);
                }
                var browser=(await pages.Inventory.Get()).Root.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
                foreach(var item in result.items)
                {
                    var piece=receipt.rewards.equipment.FirstOrDefault(e=>e.instanceId==item.instanceId);
                    if(piece!=null)item.setIcon=browser.Require<Image>("set_"+piece.setId).sprite;
                }
                if(receipt.rewards.equipment.Any(e=>!Guid.TryParseExact(e.instanceId,"N",out _)))
                    throw new InvalidDataException("Dungeon equipment rewards require their awarded inventory identity.");
                var gear=receipt.rewards.equipment.ToDictionary(e=>e.instanceId);
                var materialIcon=services.RewardIcon;var materialFrame=services.RewardFrame;var materialInspect=services.InspectItem;
                services.RewardIcon=key=>gear.TryGetValue(key,out var item)?browser.Require<Image>("icon_"+item.slot).sprite:materialIcon(key);
                services.RewardFrame=key=>gear.TryGetValue(key,out var item)?browser.Require<Image>("grade_"+item.grade).sprite:materialFrame(key);
                services.InspectItem=(item,anchor,owner)=>gear.TryGetValue(item.id,out var piece)?InspectDungeonEquipment(piece,anchor,owner,browser,copy):materialInspect(item,anchor,owner);
                async Task Confirm()
                {
                    await ShowDungeonActions(view,scope,copy);
                    view.Hide();
                    BattleOnlineLaunch.SetDungeonOverlayBlocked(false);
                    await RefreshRankAccountAsync(scope.Token);
                    if(receipt.rankUp?.IsValid==true)
                        await ShowRankNoticeAsync(receipt.rankUp.currentRank,receipt.rankUp.energyCredit,receipt.rankUp.previousCap,receipt.rankUp.currentCap);
                }
                await new DungeonRewardBinder(view,copy,services,Confirm).OpenAsync(scope,result);
                scope.Token.ThrowIfCancellationRequested();
                BattleOnlineLaunch.CompleteDungeonResult(id,visible:true);
                if(receipt.outcome==(int)BattleOutcome.AllyVictory&&mvp!=null)BattleOnlineLaunch.PlayDungeonVictory(mvp.templateId);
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
                    await StartDungeon(stage,formation,token);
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
                var binder=new HeroInventoryBinder(view,await pages.Heroes.Get(),await pages.CharacterArt.Get(),locale,
                    firstReads.ReadHeroesAsync,()=>{panel.Close();return Task.CompletedTask;},await pages.Artifacts.Get(),
                    artifacts,firstReads.ReadArtifactsAsync,equipment,firstReads.ReadEquipmentAsync,growthApi:heroInventory);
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

        private async Task InspectDungeonEquipment(DungeonEquipRow item,RectTransform anchor,BindingScope owner,BindingMap browser,ILocaleService copy)
        {
            var source=await assets.LoadAsync<GameObject>("common/item-tooltip",owner);owner.Token.ThrowIfCancellationRequested();
            string key="dungeon-gear"+Guid.NewGuid().ToString("N");
            windows.ShowOverlay(key,scope=>
            {
                var root=UnityEngine.Object.Instantiate(source,BattleOnlineLaunch.DungeonOverlayRoot,false);root.SetActive(false);
                scope.Add(()=>{if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}});
                var map=root.GetComponent<BindingMap>();
                string Stat(DungeonStat stat)
                {
                    bool ratio=stat.kind.EndsWith("Pct",StringComparison.Ordinal)||stat.kind.EndsWith("Bp",StringComparison.Ordinal);
                    string value=ratio?(stat.value/100m).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)+"%":stat.value.ToString();
                    return locale.Resolve("home.gear."+stat.kind)+" "+value;
                }
                string name=string.Format(locale.Resolve("home.gear.title"),locale.Resolve("home.gear."+item.slot));
                ItemTooltipBinder.Show(map,anchor,string.Format(copy.Resolve("dungeon.level"),item.itemLevel),name,Stat(item.mainStat)+"\n\n"+string.Join("\n",item.substats.Select(Stat)),500,null,true);
                map.Require<Image>("tooltipIcon").sprite=browser.Require<Image>("icon_"+item.slot).sprite;
                map.Require<GameButton>("tooltipClose").KeepBrightnessOnPress=true;
                map.Require<GameButton>("tooltipClose").BindBack(scope,()=>{windows.CloseOverlay(key);return Task.CompletedTask;});
                scope.Add(owner.Add(()=>windows.CloseOverlay(key)));
                owner.Token.ThrowIfCancellationRequested();
                root.SetActive(true);
            });
        }

        [Serializable,Preserve] private sealed class DungeonReceipt
        {
            public string id;public bool finished,abandoned;public int outcome,rank;
            public long accountExperience;public RankUpReceipt rankUp;public DungeonLootRow rewards;public DungeonAllyRow[] allies;
        }
        [Serializable,Preserve] private sealed class DungeonAllyRow{public string instanceId;public int slot;}
        [Serializable,Preserve] private sealed class DungeonLootRow{public DungeonItemDto[] materials;public DungeonEquipRow[] equipment;}
        [Serializable,Preserve] private sealed class DungeonEquipRow
        {public string instanceId,templateId,slot,grade,setId;public int itemLevel;public DungeonStat mainStat;public DungeonStat[] substats;}
        [Serializable,Preserve] private sealed class DungeonStat{public string kind;public int value;}
    }
}
