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
using AstralOath.Shared.Battle;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Scripting;

namespace AstralOath.Client.FoundationDemo
{
    internal sealed partial class StartupNavigation
    {
        private DungeonStageDto dungeonStage;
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

        private Task ShowDungeons(CancellationToken ct,DungeonStageDto selected=null)
        {
            ct.ThrowIfCancellationRequested();
            return ShowPageWithMail(async scope=>
            {
                var view=await views.CreateAsync<DungeonMenu>(assets,parent,scope);
                var (services,copy)=await DungeonServices(scope);
                await new DungeonMenuBinder(view,copy,services,ShowDungeonReady,ShowHome).OpenAsync(scope,selected);
            });
        }

        private Task ShowDungeonReady(DungeonStageDto stage,CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return ShowPageWithMail(async scope=>
            {
                var view=await views.CreateAsync<DungeonReady>(assets,parent,scope);
                var (services,copy)=await DungeonServices(scope,true);
                // Only the visible preparation page owns a preload. Inspection describes every
                // wave, while the common formation callback supplies the selected four heroes.
                var inspect=services.ReadEnemies;
                var render=services.CreateFormationRendering;
                DungeonEnemyDto[] enemies=null;
                services.ReadEnemies=async (row,assetsScope)=>enemies=await inspect(row,assetsScope);
                services.CreateFormationRendering=async (map,heroes,assetsScope)=>
                {
                    var rendering=await render(map,heroes,assetsScope);
                    scope.Token.ThrowIfCancellationRequested();
                    var lease=BattleOnlineLaunch.BeginPreload(assets,scenes,scope.Token,requireDecisionClock:false);
                    if(lease==null)return rendering;
                    dungeonPreparation=lease;
                    scope.Add(()=>
                    {
                        if(dungeonPreparation!=lease)return;
                        dungeonPreparation=null;lease.Dispose();
                    });
                    if(enemies!=null)lease.WarmDungeon(enemies.Select(e=>e.id));
                    var show=rendering.ShowTeam;
                    var byId=heroes.ToDictionary(h=>h.instanceId,h=>h.templateId,StringComparer.Ordinal);
                    string[] last=null;
                    rendering.ShowTeam=slots=>
                    {
                        show?.Invoke(slots);
                        if(lease!=dungeonPreparation)return;
                        var selected=slots.Where(s=>!string.IsNullOrEmpty(s)&&byId.ContainsKey(s)).Select(s=>byId[s]).ToArray();
                        if(last!=null&&last.SequenceEqual(selected))return;
                        last=selected;lease.WarmRoster(selected);
                    };
                    return rendering;
                };
                await new DungeonReadyBinder(view,copy,services,()=>ShowDungeons(token,stage)).OpenAsync(scope,stage);
            });
        }

        private async Task<(DungeonUiServices Services,ILocaleService Copy)> DungeonServices(BindingScope owner,bool preparing=false)
        {
            var art=await assets.LoadAsync<DungeonUiArt>(DungeonUiArt.Address,owner);
            var copy=new DungeonCopy(locale,await assets.LoadAsync<TextAsset>("dungeons/text",owner));
            ArenaDraftArt formationArt=null;
            int squadCount=0,pendingSquadNumber=0;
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
                ReadHeroes=ReadDungeonHeroes,
                ReadSquads=ReadSquads,AddSquad=AddSquad,
                SaveSquad=(row,ct)=>ReadFeature<DungeonSquadsDto>("/api/dungeons/squads/"+row.number,
                    JsonUtility.ToJson(row),ct,HttpMethod.Put),
                SelectSquad=(number,ct)=>ReadFeature<DungeonSquadsDto>("/api/dungeons/squads/selected/"+number,null,ct,HttpMethod.Put),
                Start=(stage,heroes,ct)=>{dungeonCategoryTitle=copy.Resolve("dungeon.type."+stage.typeId);return StartDungeon(stage,heroes,ct);},
                ReadEnemies=(stage,scope)=>ReadOriginalDungeonEnemies(stage,scope,copy),
                InspectEnemy=(enemy,scope)=>InspectDungeonEnemy(enemy,scope,copy),
                BindHeader=(map,scope)=>
                {
                    AccountHeader.ShowPage(map,AccountHeaderPage.Hero);
                    var help=(RectTransform)map.Require<GameButton>("help").transform;
                    help.anchoredPosition=new Vector2(preparing?378f:296f,help.anchoredPosition.y);
                },
                ShowModel=(hero,image,scope)=>ShowDungeonModel(hero,image,scope,false),
                ShowMvp=(hero,image,scope)=>ShowDungeonModel(hero,image,scope,true),
                BindAvatar=BindDungeonAvatar,
                CreateFormationRendering=async(map,heroes,scope)=>
                {
                    var characterLoad=pages.CharacterArt.Get();
                    var formationLoad=towerArt.Get();
                    await Task.WhenAll(characterLoad,formationLoad);
                    var characters=await characterLoad;
                    formationArt=await formationLoad;
                    scope.Token.ThrowIfCancellationRequested();
                    return FormationPresenter.BindModels(map,characters,formationArt,scope,heroes);
                },
                BindFormationFilter=(map,coordinator,scope,changed)=>
                    FormationPresenter.BindFilter(map,formationArt??throw new InvalidOperationException("Formation art is not ready."),copy,coordinator,scope,changed),
                BindFormationPortrait=async(hero,image,scope)=>
                    await FormationPresenter.BindPortrait(hero,image,await pages.CharacterArt.Get(),scope),
                InspectHero=(hero,ct)=>OpenCatalogInformationAsync(true,hero.templateId,ct,hero.level,hero.stars,hero.awakenings),
                RewardIcon=art.Material,RewardFrame=art.FrameForItem,
                InspectItem=(item,anchor,scope)=>InspectDungeonItem(item,anchor,scope,art,copy),
                OpenInventory=OpenDungeonInventory,
                ShowStatistics=(result,scope)=>ShowDungeonStatistics(scope,copy)
            },copy);
        }

        private async Task<DungeonHeroDto[]> ReadDungeonHeroes(BindingScope scope)
        {
            var roster=await ReadTowerRoster(scope.Token);
            var art=await pages.Heroes.Get();
            var rows=new List<DungeonHeroDto>();
            foreach(var hero in roster)
            {
                var definition=art.heroes.First(h=>h.id==hero.heroId);
                rows.Add(new DungeonHeroDto{instanceId=hero.instanceId,templateId=hero.heroId,name=hero.displayName,
                    level=hero.level,stars=hero.stars,awakenings=hero.awakenings,combatPower=hero.combatPower,
                    role=definition.role,element=definition.element,elementId=definition.elementId,
                    classId=definition.heroClass,activeSets=hero.activeSets,filterEffects=definition.filterEffects,imprintFormation=definition.imprintFormation});
            }
            return rows.ToArray();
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

        private async Task InspectDungeonItem(DungeonItemDto item,RectTransform anchor,BindingScope owner,DungeonUiArt art,ILocaleService copy)
        {
            owner.Token.ThrowIfCancellationRequested();
            async Task<long> ReadOwned()
            {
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
                var inventory=await ReadFeature<EquipmentInventorySnapshot>("/api/inventory/equipment",null,owner.Token);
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
            string key="dungeon-item"+Guid.NewGuid().ToString("N");
            windows.ShowOverlay(key,scope=>
            {
                var overlay=BattleOnlineLaunch.IsActive?BattleOnlineLaunch.DungeonOverlayRoot:parent;
                var root=UnityEngine.Object.Instantiate(prefab,overlay,false);root.SetActive(false);
                scope.Add(()=>{if(root){root.SetActive(false);UnityEngine.Object.Destroy(root);}});
                var map=root.GetComponent<BindingMap>();
                ItemTooltipBinder.Show(map,anchor,copy.Resolve("dungeon.item.kind"),copy.Resolve("dungeon.item."+item.id),
                    copy.Resolve("dungeon.item.description"),420,string.Format(copy.Resolve("dungeon.item.owned"),owned),true);
                map.Require<Image>("tooltipIcon").sprite=art.Material(item.id);
                map.Require<GameButton>("tooltipClose").KeepBrightnessOnPress=true;
                map.Require<GameButton>("tooltipClose").BindBack(scope,()=>{windows.CloseOverlay(key);return Task.CompletedTask;});
                scope.Add(owner.Add(()=>windows.CloseOverlay(key)));
                owner.Token.ThrowIfCancellationRequested();
                root.SetActive(true);
            });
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
