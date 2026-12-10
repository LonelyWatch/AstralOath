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
        private string dungeonBattleId;
        private string[] dungeonHeroes;
        private BindingScope dungeonResultScope;
        private bool startingDungeon;
        private Task dungeonResultTask;
        private readonly HashSet<int> dungeonRenderSlots=new HashSet<int>();

        private void InstallDungeons()
        {
            views.Register<DungeonMenu>();views.Register<DungeonReady>();views.Register<DungeonReward>();
            views.Register<HeroSearchPanel>();views.Register<HeroRosterFilter>();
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
                var (services,copy)=await DungeonServices(scope);
                await new DungeonReadyBinder(view,copy,services,()=>ShowDungeons(token,stage)).OpenAsync(scope,stage);
            });
        }

        private async Task<(DungeonUiServices Services,ILocaleService Copy)> DungeonServices(BindingScope owner)
        {
            var art=await assets.LoadAsync<DungeonUiArt>(DungeonUiArt.Address,owner);
            var copy=new DungeonCopy(locale,await assets.LoadAsync<TextAsset>("dungeons/text",owner));
            return (new DungeonUiServices
            {
                Art=art,
                ReadPage=ct=>ReadFeature<DungeonPageDto>("/api/dungeons",null,ct),
                ReadHeroes=ReadDungeonHeroes,
                ReadSquads=ct=>ReadFeature<DungeonSquadsDto>("/api/dungeons/squads",null,ct),
                SaveSquad=(number,heroes,ct)=>ReadFeature<DungeonSquadsDto>("/api/dungeons/squads/"+number,
                    JsonUtility.ToJson(new ChallengeInput{heroInstanceIds=heroes}),ct,HttpMethod.Put),
                SelectSquad=(number,ct)=>ReadFeature<DungeonSquadsDto>("/api/dungeons/squads/selected/"+number,null,ct,HttpMethod.Put),
                Start=StartDungeon,
                ReadEnemies=async(stage,scope)=>
                {
                    var result=await ReadFeature<DungeonInspection>("/api/dungeons/stages/"+Uri.EscapeDataString(stage.id),null,scope.Token);
                    return result.enemies.Select(e=>new DungeonEnemyDto{id=e.definitionId,name=copy.Resolve("dungeon.enemy.slime"),
                        level=e.level,element=e.element,face=art.MonsterFace(e.element)}).ToArray();
                },
                BindHeader=(map,scope)=>AccountHeader.ShowPage(map,AccountHeaderPage.Hero),
                ShowModel=(hero,image,scope)=>ShowDungeonModel(hero,image,scope,false),
                ShowMvp=(hero,image,scope)=>ShowDungeonModel(hero,image,scope,true),
                RewardIcon=art.Material,RewardFrame=art.FrameForItem,
                InspectItem=(item,anchor,scope)=>InspectDungeonItem(item,anchor,scope,art,copy),
                MountRosterTools=MountDungeonRosterTools,
                ShowStatistics=(result,scope)=>ShowDungeonStatistics(scope,copy)
            },copy);
        }

        private async Task<DungeonHeroDto[]> ReadDungeonHeroes(BindingScope scope)
        {
            var roster=await ReadTowerRoster(scope.Token);
            var art=await pages.Heroes.Get();
            var characters=await pages.CharacterArt.Get();
            var thumbs=await characters.AcquireThumbnailsAsync(roster.Select(h=>h.heroId),scope);
            var rows=new List<DungeonHeroDto>();
            foreach(var hero in roster)
            {
                var definition=art.heroes.First(h=>h.id==hero.heroId);
                rows.Add(new DungeonHeroDto{instanceId=hero.instanceId,templateId=hero.heroId,name=hero.displayName,
                    level=hero.level,stars=hero.stars,awakenings=hero.awakenings,combatPower=hero.combatPower,
                    face=thumbs.Get(hero.heroId),role=definition.role,element=definition.element,elementId=definition.elementId});
            }
            return rows.ToArray();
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

        private async Task MountDungeonRosterTools(RectTransform toolbar,BindingScope scope,Action<string> query,
            Action<Func<DungeonHeroDto,bool>> predicate)
        {
            var map=toolbar.GetComponent<BindingMap>();
            var filterView=await views.CreateAsync<HeroRosterFilter>(assets,parent,scope);
            var search=await views.CreateAsync<HeroSearchPanel>(assets,parent,scope);
            var definitions=(await towerArt.Get()).Heroes.ToDictionary(h=>h.Id);
            RosterFilterControls filter=null;
            void Apply()=>predicate(hero=>definitions.TryGetValue(hero.templateId,out var def) &&
                filter.Matches(def.Element,def.Class,hero.level,hero.stars,def.FilterEffects));
            filter=new RosterFilterControls(filterView.Root.GetComponent<BindingMap>(),map.Require<GameButton>("filter"),
                map.Require<GameText>("filterLabel"),locale,windows,Apply,"dungeon-filter","level",new[]{"level","power","name"});
            filter.Bind(scope);
            var searchMap=search.Root.GetComponent<BindingMap>();
            var input=searchMap.Require<TMPro.TMP_InputField>("input");
            void Close()=>windows.CloseOverlay("dungeon-search");
            map.Require<GameButton>("search").Bind(scope,_=>
            {
                windows.ShowOverlay("dungeon-search",overlay=>
                {
                    search.Show();overlay.Add(search.Hide);
                    searchMap.Require<GameButton>("dismiss").BindBack(overlay,()=>{Close();return Task.CompletedTask;});
                    searchMap.Require<GameButton>("clear").Bind(overlay,ignored=>{input.text="";query("");return Task.CompletedTask;});
                    searchMap.Require<GameButton>("submit").BindBack(overlay,()=>{query(input.text);Close();return Task.CompletedTask;});
                    input.ActivateInputField();
                });
                return Task.CompletedTask;
            });
            scope.Add(()=>{windows.CloseOverlay("dungeon-search");windows.CloseOverlay("dungeon-filter");});
        }

        private async Task InspectDungeonItem(DungeonItemDto item,RectTransform anchor,BindingScope owner,DungeonUiArt art,ILocaleService copy)
        {
            var prefab=await assets.LoadAsync<GameObject>("common/item-tooltip",owner);owner.Token.ThrowIfCancellationRequested();
            windows.ShowOverlay("dungeon-item",scope=>
            {
                var overlay=BattleOnlineLaunch.IsActive?BattleOnlineLaunch.DungeonOverlayRoot:parent;
                var root=UnityEngine.Object.Instantiate(prefab,overlay,false);scope.Add(()=>UnityEngine.Object.Destroy(root));
                var map=root.GetComponent<BindingMap>();
                ItemTooltipBinder.Show(map,anchor,copy.Resolve("dungeon.item.kind"),copy.Resolve("dungeon.item."+item.id),
                    copy.Resolve("dungeon.item.description"),420,string.Format(copy.Resolve("dungeon.item.quantity"),item.quantity),true);
                map.Require<Image>("tooltipIcon").sprite=art.Material(item.id);
                map.Require<GameButton>("tooltipClose").KeepBrightnessOnPress=true;
                map.Require<GameButton>("tooltipClose").BindBack(scope,()=>{windows.CloseOverlay("dungeon-item");return Task.CompletedTask;});
            });
        }

        [Serializable,Preserve] private sealed class DungeonInspection { public DungeonEnemyRow[] enemies; }
        [Serializable,Preserve] private sealed class DungeonEnemyRow { public string definitionId,nameKey,element;public int level; }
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
