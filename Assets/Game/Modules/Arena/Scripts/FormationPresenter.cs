using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    // Composition bridge: Common owns selection/UI; this module supplies existing native rendering and filter metadata.
    public static class FormationPresenter
    {
        public static FormationRendering BindModels(BindingMap ui,CharacterUiArt characters,ArenaDraftArt effects,
            BindingScope scope,FormationHero[] heroes)
        {
            var owned=heroes.ToDictionary(h=>h.instanceId,StringComparer.Ordinal);
            var surfaces=new ArenaDraftPortrait[4];var models=new ArenaHeroSurface[4];
            var front=new ArenaDraftPortrait[4];var back=new ArenaDraftPortrait[4];
            var particles=effects?effects.ParticleTextures.ToDictionary(t=>SourceAssetKey.Of(t)):new Dictionary<string,Texture2D>();
            if(effects&&effects.FormationStar)particles[SourceAssetKey.Of(effects.FormationStar)]=effects.FormationStar;
            for(int i=0;i<4;i++)
            {
                surfaces[i]=new ArenaDraftPortrait(ui.Require<RawImage>("allyModel"+i),miniature:true);
                models[i]=new ArenaHeroSurface(characters,scope,surfaces[i],ui.Require<Image>("allyFace"+i),CharacterSkeletonUse.Model);
                front[i]=new ArenaDraftPortrait(ui.Require<RawImage>("positionFront"+i),nativeEffectSize:new Vector2(2560,2560),formationLight:true);
                back[i]=new ArenaDraftPortrait(ui.Require<RawImage>("positionBack"+i),nativeEffectSize:new Vector2(2560,2560),formationLight:true);
            }
            int lastFrame=-1;
            void Tick()
            {
                if(scope.Token.IsCancellationRequested||lastFrame==Time.frameCount)return;lastFrame=Time.frameCount;
                for(int i=0;i<4;i++){surfaces[i].Tick(Time.unscaledDeltaTime);front[i].Tick(Time.unscaledDeltaTime);back[i].Tick(Time.unscaledDeltaTime);}
            }
            Canvas.willRenderCanvases+=Tick;
            scope.Add(()=>{Canvas.willRenderCanvases-=Tick;for(int i=0;i<4;i++){models[i].Dispose();surfaces[i].Dispose();front[i].Dispose();back[i].Dispose();}});
            return new FormationRendering
            {
                ShowTeam=slots=>
                {
                    for(int i=0;i<4;i++)
                    {
                        FormationHero hero=null;if(i<slots.Length&&!string.IsNullOrEmpty(slots[i]))owned.TryGetValue(slots[i],out hero);
                        ui.Require<GameObject>("allyTag"+i).SetActive(hero!=null);
                        var role=ui.Require<Image>("allyClass"+i);role.sprite=hero?.role;role.enabled=role.sprite;
                        var badge=ui.Require<BindingMap>("allyLevel"+i);var affinity=badge.Require<Image>("element");
                        affinity.sprite=hero?.levelBackground;affinity.enabled=affinity.sprite;
                        if(hero!=null)HeroLevelBadgeBinder.Show(badge,hero.level);
                        _=Observe(models[i].ShowAsync(hero?.templateId,hero?.elementId),scope.Token);
                    }
                },
                ClearPosition=i=>{front[i].Clear();back[i].Clear();},
                PlayPosition=(i,selected)=>
                {
                    if(!effects)return;
                    string clip=selected?"intro":"set",loop=selected?"loop":null;
                    back[i].PlayOneShot(effects.FormationBack.MakeSource(),clip,loopAfter:loop);
                    front[i].PlayOneShot(effects.FormationFront.MakeSource(),clip,loopAfter:loop);
                    if(selected)foreach(string bone in new[]{"pati1","pati2"})back[i].AddParticleTrack(effects.FormationBack.Particles,particles,.5f,0,2,bone);
                    else front[i].AddParticleTrack(effects.FormationFront.Particles,particles,0,0,3);
                }
            };
        }

        public static FormationFilter BindFilter(BindingMap ui,ArenaDraftArt art,ILocaleService locale,
            WindowCoordinator windows,BindingScope scope,Action changed)
        {
            var definitions=art?art.Heroes.ToDictionary(h=>h.Id,StringComparer.Ordinal):new Dictionary<string,ArenaDraftArt.Hero>(StringComparer.Ordinal);
            var filter=new ArenaDraftRosterFilter(ui.Require<BindingMap>("filters"),ui.Require<GameButton>("sort"),
                ui.Require<GameText>("order"),locale,windows,changed,formation:true,toolbarPower:ui.Require<Image>("orderPowerIcon"));
            filter.Bind(scope);
            return new FormationFilter
            {
                Compact=()=>filter.Compact,
                Apply=rows=>
                {
                    var chosen=rows.Where(h=>filter.Matches(definitions.TryGetValue(h.templateId,out var definition)?definition:null,h.level,h.stars)).ToArray();
                    var byId=chosen.ToDictionary(h=>h.instanceId,StringComparer.Ordinal);
                    return filter.OrderOwned(chosen.Select(h=>new TowerHeroDto{instanceId=h.instanceId,heroId=h.templateId,displayName=h.name,
                        level=h.level,stars=h.stars,awakenings=h.awakenings,combatPower=h.combatPower,activeSets=h.activeSets})).Select(h=>byId[h.instanceId]);
                }
            };
        }

        public static async Task BindPortrait(FormationHero hero,Image image,CharacterUiArt art,BindingScope scope)
        {
            var lease=await art.AcquireSpriteAsync(hero.templateId,CharacterSpriteUse.Card,scope);scope.Token.ThrowIfCancellationRequested();
            if(!image)return;image.sprite=lease.Value;image.enabled=image.sprite;HeroRosterCard.FitPortrait(image);
            scope.Add(()=>{if(image){image.sprite=null;image.enabled=false;}});
        }
        static async Task Observe(Task task,CancellationToken ct)
        {try{await task;}catch(OperationCanceledException)when(ct.IsCancellationRequested){}catch(Exception error){Debug.LogException(error);}}
    }
}
