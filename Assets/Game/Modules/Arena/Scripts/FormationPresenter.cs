using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Arena
{
    // Composition bridge: Common owns selection/UI; this module supplies existing native rendering and filter metadata.
    public static class FormationPresenter
    {
        // This page owns four live models and at most one squad's worth of paused
        // previews. Each entry owns its art lease, idle player, camera and last frame.
        sealed class Model : IDisposable
        {
            readonly string template, skin;
            readonly ArenaHeroSurface surface;
            internal readonly ArenaDraftPortrait Portrait;

            // 为 FormationHero hero 创建模型，RawImage output 为席位，CharacterUiArt characters 提供资源，
            // BindingScope scope 为页面生命周期，PreviewCache cache 复用解析数据。构造无返回值。
            internal Model(FormationHero hero,RawImage output,CharacterUiArt characters,BindingScope scope,PreviewCache cache)
            {
                template=hero.templateId;skin=hero.elementId;
                Portrait=ArenaDraftPortrait.PrepareFormation(output);
                surface=new ArenaHeroSurface(characters,scope,Portrait,null,CharacterSkeletonUse.Model){ModelCache=cache};
            }

            internal bool Matches(FormationHero hero)=>hero!=null&&hero.templateId==template&&hero.elementId==skin;
            internal bool Loaded=>surface.HasSkeleton;
            internal bool Ready { get; private set; }
            internal Task Load(CancellationToken token)=>surface.HasSkeleton?Task.CompletedTask:Observe(surface.ShowAsync(template,skin),token);
            internal bool DrawFirstFrame()=>Ready=Loaded&&Portrait.DrawFormationFrame()&&Portrait.ParkFormation();
            internal bool Park()=>Ready&&Portrait.ParkFormation();
            public void Dispose(){surface.Dispose();Portrait.Dispose();}
        }

        public static FormationRendering BindModels(BindingMap ui,CharacterUiArt characters,ArenaDraftArt effects,
            BindingScope scope,FormationHero[] heroes)=>BindModels(ui,characters,effects,scope,heroes,null);

        // 仅在首屏保留预读租约。双方初始席位绑定后仍使用原来的逐槽位租约与页面弱缓存。
        public sealed class PreviewCache
        {
            readonly BindingScope page;
            readonly Dictionary<string,Task<CharacterArtLease<SkeletonPlayerSource>>> opening=new(StringComparer.Ordinal);
            internal readonly CharacterUiArt.ModelPreviewCache Decoded;
            bool closed;

            internal IAssetService Effects { get; }

            // scope 是页面生命周期，effects 按席位加载待机挂件。关闭时停止预读并释放模型。构造无返回值。
            public PreviewCache(BindingScope scope, IAssetService effects = null)
            {
                Effects=effects;
                page=scope;
                Decoded=new CharacterUiArt.ModelPreviewCache(scope,ArenaHeroSurface.DecodeModel,ArenaHeroSurface.PrepareModel);
                scope.Add(FinishOpening);
            }

            // characters 提供模型，heroIds 为双方模板。返回 Task，最多并行读两名角色，不创建相机。
            public async Task PrimeAsync(CharacterUiArt characters,IEnumerable<string> heroIds)
            {
                if(closed)return;
                var ids=heroIds.Distinct(StringComparer.Ordinal).Take(8).ToArray();
                for(int i=0;i<ids.Length&&!closed;i+=2)
                {
                    page.Token.ThrowIfCancellationRequested();
                    await Task.WhenAll(ids.Skip(i).Take(2).Select(Reserve));
                }

                // id 为预计展示的模板。返回 Task，在读取完成时回收已经不需要的模型。
                async Task Reserve(string id)
                {
                    if(opening.Count>=8||opening.ContainsKey(id))return;
                    var read=characters.AcquireModelPreviewAsync(id,page,Decoded);
                    opening.Add(id,read);
                    var lease=await read;
                    if(closed&&opening.Remove(id))lease.Dispose();
                }
            }

            // characters 提供模型，id 为模板，owner 管理席位。返回 Task<CharacterArtLease<SkeletonPlayerSource>>，
            // 接管在途或已完成的首屏读取。预测失败由正式请求重试，换人或关闭席位即释放租约。
            internal async Task<CharacterArtLease<SkeletonPlayerSource>> AcquireAsync(CharacterUiArt characters,string id,BindingScope owner)
            {
                owner.Token.ThrowIfCancellationRequested();
                if(!closed&&opening.Remove(id,out var read))
                {
                    CharacterArtLease<SkeletonPlayerSource> lease=null;
                    try { lease=await read; }
                    catch(Exception) when(!owner.Token.IsCancellationRequested&&!page.Token.IsCancellationRequested)
                    {
                        // 预测失败由正式请求重试。
                    }
                    if(lease?.Value!=null)
                    {
                        lease.BeforeRelease(owner.Add(lease.Dispose));
                        owner.Token.ThrowIfCancellationRequested();
                        return lease;
                    }
                }
                return await characters.AcquireModelPreviewAsync(id,owner,Decoded);
            }

            // 无参数，返回 void。首轮绑定完成时释放未命中的模型，未完成的请求由 Reserve 收尾。
            internal void FinishOpening()
            {
                if(closed)return;
                closed=true;
                foreach(var id in opening.Keys.ToArray())
                {
                    var read=opening[id];
                    if(!read.IsCompleted)continue;
                    opening.Remove(id);
                    if(read.Status==TaskStatus.RanToCompletion)read.Result.Dispose();
                }
            }
        }

        // ui 为配队控件，characters 和 effects 提供人物和特效，scope 控制页面，heroes 是可用名册。
        // firstFrame 接收首批实绘结果，cache 复用前页预读。返回 FormationRendering，供编队控制器同步换队。
        public static FormationRendering BindModels(BindingMap ui,CharacterUiArt characters,ArenaDraftArt effects,
            BindingScope scope,FormationHero[] heroes,Action<Task<bool>> firstFrame, PreviewCache cache=null)
        {
            bool firstTeam=true;
            var owned=heroes.ToDictionary(h=>h.instanceId,StringComparer.Ordinal);
            var rendering=BindSide(ui,characters,effects,scope,firstFrame,defenders:false,out var show,
                cache??=new PreviewCache(scope));
            void Render(string[] slots,bool preload)
            {
                if(scope.Token.IsCancellationRequested)return;
                var wanted=new FormationHero[4];
                for(int i=0;i<4&&i<slots.Length;i++)
                    if(!string.IsNullOrEmpty(slots[i]))owned.TryGetValue(slots[i],out wanted[i]);
                show(wanted,preload);
            }
            int generation=0;
            // string[] ids 是候选队伍中的英雄实例，int version 标记本轮意图。返回 Task，只预读待机数据，逐个让出主线程。
            async Task Warm(string[] ids,int version)
            {
                if(firstTeam)
                {
                    var templates=ids.Where(id=>!string.IsNullOrEmpty(id)&&owned.ContainsKey(id)).Select(id=>owned[id].templateId);
                    await cache.PrimeAsync(characters,templates);
                    return;
                }
                foreach(var id in ids)
                {
                    if(version!=generation || scope.Token.IsCancellationRequested)return;
                    if(!owned.TryGetValue(id,out var record))continue;
                    try
                    {
                        using var lease=await characters.AcquireModelPreviewAsync(record.templateId,scope,cache.Decoded);
                    }
                    catch(OperationCanceledException) when(scope.Token.IsCancellationRequested){return;}
                    catch(System.IO.IOException){ /* 预测失败由正式选中时重试。 */ }
                }
            }
            rendering.WarmSources=ids=>Warm(ids,++generation);
            rendering.PreloadTeam=slots=>Render(slots,true);
            rendering.ShowTeam=slots=>
            {
                ++generation;
                Render(slots,false);
                if(!firstTeam)return;
                firstTeam=false;
                cache.FinishOpening();
            };
            return rendering;
        }

        // ui 为对手槽位，characters 提供资源，scope 控制生命周期，heroes 是阵容，cache 共享待机解析。
        // 返回 Task<bool>，表示所有实际占用的对手席位是否已绘制首帧。
        internal static Task<bool> BindDefenders(BindingMap ui,CharacterUiArt characters,BindingScope scope,FormationHero[] heroes,
            PreviewCache cache)
        {
            Task<bool> first=null;
            BindSide(ui,characters,null,scope,task=>first=task,defenders:true,out var show,cache);
            show(heroes,false);
            return first;
        }

        // 绑定单侧阵容。BindingMap ui 提供席位，CharacterUiArt characters 与 ArenaDraftArt effects 提供角色和光效，
        // BindingScope scope 管理整页，Action<Task<bool>> firstFrame 接收首帧结果，bool defenders 指示敌方，
        // out Action<FormationHero[],bool> show 提交阵容和预热标记，返回 FormationRendering 供页面调度。
        static FormationRendering BindSide(BindingMap ui,CharacterUiArt characters,ArenaDraftArt effects,
            BindingScope scope,Action<Task<bool>> firstFrame,bool defenders,out Action<FormationHero[],bool> show,PreviewCache cache)
        {
            string side=defenders?"enemy":"ally";
            var slotsForModels=new RawImage[4];var models=new Model[4];
            var tags=new GameObject[4];var roles=new Image[4];
            var badges=new BindingMap[4];var affinities=new Image[4];
            var parked=new List<Model>(8);
            CancellationTokenSource pending=null;
            FormationHero[] preloading=null;
            int lastSetupFrame=-1;
            const long parkedPixelLimit=8L*1024*1024; // ARGB32, no depth: at most 32 MiB of spare render targets.
            var front=new ArenaDraftPortrait[4];var back=new ArenaDraftPortrait[4];
            var particles=effects?effects.ParticleTextures.ToDictionary(t=>SourceAssetKey.Of(t)):new Dictionary<string,Texture2D>();
            if(effects&&effects.FormationStar)particles[SourceAssetKey.Of(effects.FormationStar)]=effects.FormationStar;
            for(int i=0;i<4;i++)
            {
                var slot=slotsForModels[i]=ui.Require<RawImage>(side+"Model"+i);
                slot.enabled=false;slot.texture=null;slot.raycastTarget=false;
                var face=ui.Require<Image>(side+"Face"+i);face.sprite=null;face.enabled=false;
                tags[i]=ui.Require<GameObject>(side+"Tag"+i);
                roles[i]=ui.Require<Image>(side+"Class"+i);
                badges[i]=ui.Require<BindingMap>(side+"Level"+i);
                affinities[i]=badges[i].Require<Image>("element");
                tags[i].SetActive(false);
                if(defenders)continue;
                front[i]=new ArenaDraftPortrait(ui.Require<RawImage>("positionFront"+i),nativeEffectSize:new Vector2(2560,2560),formationLight:true);
                back[i]=new ArenaDraftPortrait(ui.Require<RawImage>("positionBack"+i),nativeEffectSize:new Vector2(2560,2560),formationLight:true);
            }
            int lastFrame=-1;
            void Tick()
            {
                if(scope.Token.IsCancellationRequested||lastFrame==Time.frameCount)return;lastFrame=Time.frameCount;
                for(int i=0;i<4;i++){models[i]?.Portrait.Tick(Time.unscaledDeltaTime);front[i]?.Tick(Time.unscaledDeltaTime);back[i]?.Tick(Time.unscaledDeltaTime);}
            }
            Canvas.willRenderCanvases+=Tick;
            scope.Add(()=>
            {
                Canvas.willRenderCanvases-=Tick;
                pending?.Cancel();
                for(int i=0;i<4;i++){models[i]?.Dispose();front[i]?.Dispose();back[i]?.Dispose();}
                foreach(var model in parked)model.Dispose();
                parked.Clear();
            });
            void TrimParked()
            {
                long pixels=0;
                foreach(var model in parked)pixels+=model.Portrait.FormationPixels;
                while(parked.Count>4||pixels>parkedPixelLimit)
                {
                    var oldest=parked[0];parked.RemoveAt(0);
                    pixels-=oldest.Portrait.FormationPixels;oldest.Dispose();
                }
            }
            void Present(FormationHero[] wanted,bool openingPage)
            {
                // Detach all displaced actors before filling any slot. This also
                // handles swaps without a late callback clearing a new occupant.
                for(int i=0;i<4;i++)
                {
                    var current=models[i];
                    if(current==null||(current.Ready&&current.Matches(wanted[i])))continue;
                    models[i]=null;
                    if(current.Park())parked.Add(current);
                    else current.Dispose(); // Cancel cold loads; only complete previews are reusable.
                }
                for(int i=0;i<4;i++)
                {
                    if(models[i]!=null||wanted[i]==null)continue;
                    for(int j=parked.Count-1;j>=0;j--)
                    {
                        var model=parked[j];
                        if(!model.Matches(wanted[i]))continue;
                        parked.RemoveAt(j);
                        if(model.Portrait.ResumeFormation(slotsForModels[i])){models[i]=model;break;}
                        model.Dispose();
                    }
                }
                // Evict only after every slot has had a chance to claim its old model.
                TrimParked();
                var publish=firstFrame;
                firstFrame=null;
                var opening=publish==null?null:new List<Task<bool>>(4);
                for(int i=0;i<4;i++)
                {
                    // A failed preparation must not leave the previous model or
                    // a floating level/health badge in this seat.
                    var hero=openingPage||models[i]!=null?wanted[i]:null;
                    if(tags[i].activeSelf!=(hero!=null))tags[i].SetActive(hero!=null);
                    var role=roles[i];role.sprite=hero?.role;role.enabled=role.sprite;
                    var badge=badges[i];var affinity=affinities[i];
                    affinity.sprite=hero?.levelBackground;affinity.enabled=affinity.sprite;
                    if(hero!=null)HeroLevelBadgeBinder.Show(badge,hero.level);
                    if(hero==null)continue;
                    if(opening==null)continue;
                    var model=models[i]=new Model(hero,slotsForModels[i],characters,scope,cache);
                    opening.Add(OpenSlot(model,i));
                }
                publish?.Invoke(WaitForOpening(opening,scope.Token));
            }
            async Task<bool> OpenSlot(Model model,int slot)
            {
                if(!await PrepareModel(model,scope.Token))return false;
                // A previous selection or a late completion must never overwrite a newer seat.
                if(scope.Token.IsCancellationRequested||models[slot]!=model)return false;
                return model.Portrait.ResumeFormation(slotsForModels[slot]);
            }
            async Task<bool> PrepareModel(Model model,CancellationToken token)
            {
                await model.Load(token);
                if(!model.Loaded)return false;
                // Decode all sources in parallel, but spread Unity player creation,
                // mesh setup and camera.Render over separate frames on this side.
                while(!token.IsCancellationRequested&&lastSetupFrame==Time.frameCount)await Task.Yield();
                if(token.IsCancellationRequested)return false;
                lastSetupFrame=Time.frameCount;
                return model.DrawFirstFrame();
            }
            async Task PrepareTeam(FormationHero[] wanted,List<Model> replacements)
            {
                using var request=CancellationTokenSource.CreateLinkedTokenSource(scope.Token);
                pending=request;
                try
                {
                    var loads=replacements.Select(model=>PrepareModel(model,request.Token)).ToArray();
                    var complete=Task.WhenAll(loads);
                    if(!complete.IsCompleted)
                        await Task.WhenAny(complete,Task.Delay(TimeSpan.FromSeconds(15),request.Token));
                    if(request.IsCancellationRequested)return;
                    if(complete.IsFaulted)Debug.LogException(complete.Exception);
                    for(int i=0;i<loads.Length;i++)
                    {
                        if(loads[i].Status!=TaskStatus.RanToCompletion||!loads[i].Result)continue;
                        parked.Add(replacements[i]);
                        replacements[i]=null;
                    }
                    // A slow selection response may arrive after all four models.
                    // Leave these paused until the authoritative ShowTeam call.
                    if(preloading!=null){TrimParked();return;}
                    // No yield between detaching the old team and assigning the
                    // prepared cameras, rendered frames and badges to the new team.
                    Present(wanted,false);
                }
                finally
                {
                    if(pending==request){pending=null;preloading=null;}
                    request.Cancel();
                    foreach(var model in replacements)model?.Dispose();
                }
            }
            void Show(FormationHero[] wanted,bool preload)
            {
                if(preload)
                {
                    // An explicit selection takes priority over a different idle prediction.
                    // Reuse an identical in-flight request and promote it on acknowledgement.
                    if(preloading!=null&&!preloading.SequenceEqual(wanted))
                    {
                        preloading=null;
                        pending?.Cancel();
                        pending=null;
                    }
                    // Do not interrupt a previously confirmed team still being drawn.
                    if(pending!=null||firstFrame!=null)return;
                }
                else
                {
                    // An early acknowledgement promotes the existing work in place.
                    if(preloading!=null&&preloading.SequenceEqual(wanted)){preloading=null;return;}
                    preloading=null;
                    pending?.Cancel();
                    if(firstFrame!=null){Present(wanted,true);return;}
                }

                // Reserve each reusable model once, including when two seats
                // request the same template. Never detach a live model here.
                var spare=new List<Model>(parked);
                foreach(var model in models)if(model!=null&&model.Ready)spare.Add(model);
                List<Model> replacements=null;
                for(int i=0;i<4;i++)
                {
                    var hero=wanted[i];
                    if(hero==null)continue;
                    int match=spare.FindLastIndex(model=>model.Matches(hero));
                    if(match>=0){spare.RemoveAt(match);continue;}
                    replacements??=new List<Model>(4);
                    replacements.Add(new Model(hero,slotsForModels[i],characters,scope,cache));
                }
                if(replacements==null){if(!preload)Present(wanted,false);return;}
                // Allocate at most four spare previews, counting those in flight.
                while(parked.Count+replacements.Count>4)
                {
                    var oldest=parked.Find(spare.Contains);
                    parked.Remove(oldest);oldest.Dispose();
                }
                if(preload)preloading=wanted;
                _=Observe(PrepareTeam(wanted,replacements),scope.Token);
            }
            show=Show;
            return new FormationRendering
            {
                OwnsSeatVisibility=true,
                CancelPreload=()=>
                {
                    if(preloading==null)return;
                    preloading=null;
                    pending?.Cancel();
                },
                ClearPosition=i=>{front[i]?.Clear();back[i]?.Clear();},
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

        static async Task<bool> WaitForOpening(List<Task<bool>> loads,CancellationToken owner)
        {
            if(loads.Count==0)return true;
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(owner);
            try
            {
                // Cap the curtain separately from the art lease. On a timeout an active
                // page can still receive a late model, or the user can leave immediately.
                var loaded=Task.WhenAll(loads);
                if(!loaded.IsCompleted)
                {
                    var timeout=Task.Delay(TimeSpan.FromSeconds(15),limit.Token);
                    await Task.WhenAny(loaded,timeout);
                }
                owner.ThrowIfCancellationRequested();
                return loaded.IsCompleted && (await loaded).All(ready=>ready);
            }
            finally{limit.Cancel();}
        }

        public static FormationFilter BindFilter(BindingMap ui,ArenaDraftArt art,ILocaleService locale,
            WindowCoordinator windows,BindingScope scope,Action changed) =>
            BindFilter(ui, art, locale, windows, scope, changed, null);

        public static FormationFilter BindFilter(BindingMap ui,ArenaDraftArt art,ILocaleService locale,
            WindowCoordinator windows,BindingScope scope,Action changed,Action<RosterFilterControls> configure)
        {
            var definitions=art?art.Heroes.ToDictionary(h=>h.Id,StringComparer.Ordinal):new Dictionary<string,ArenaDraftArt.Hero>(StringComparer.Ordinal);
            var filter=new ArenaDraftRosterFilter(ui.Require<BindingMap>("filters"),ui.Require<GameButton>("sort"),
                ui.Require<GameText>("order"),locale,windows,changed,formation:true,toolbarPower:ui.Require<Image>("orderPowerIcon"));
            configure?.Invoke(filter);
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
