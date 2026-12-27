using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace AstralOath.Client.BattleScene
{
    internal sealed partial class BattleSkillPresentation
    {
        readonly bool modelOnly;
        // This lightweight instance borrows source caches and their layer-order domain.
        // Its invocation leases own only its effects, never another actor or body clock.
        BattleSkillPresentation(BattlePreviewActor actor,BattleSkillPresentation source)
            : this(actor,source.worldRoot,source.assets,source.cache) { graphs=source.graphs; }

        // 编队在独立舞台 Transform stage 中使用待机资源表 entries 和会话缓存 session，战斗仍共享原场景实例。
        BattleSkillPresentation(BattlePreviewActor actor, Transform stage,
            Dictionary<string,BattleSkillPresentationAsset> entries, SessionCache session)
        {
            modelOnly=true;worldRoot=stage;assets=entries;cache=session;
            participants=Array.Empty<BattlePreviewActor>();
            targetBodyHolds=new Dictionary<Renderer,TargetBody>();caster=actor;
            root=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Battle Model Effects")).transform;
            root.SetParent(worldRoot,false);
            root.gameObject.layer=worldRoot.gameObject.layer;
        }
        internal ModelEffects CreateModelEffects(BattlePreviewActor actor)=>new ModelEffects(actor,this);
        internal sealed class ModelEffects:IDisposable
        {
            readonly BattlePreviewActor actor;
            readonly BattleSkillPresentation runtime;
            readonly List<(float At,string Function,JObject Parameters)> frames=new List<(float,string,JObject)>();
            readonly HashSet<string> turnEffects = new HashSet<string>(StringComparer.Ordinal);
            bool turnClip;
            float elapsed;
            bool playing,disposed,idlePlaying;
            TextAsset idleDocument;
            internal ModelEffects(BattlePreviewActor actor,BattleSkillPresentation source)
            {this.actor=actor;runtime=new BattleSkillPresentation(actor,source);}

            // 编队挂点 actor 使用 stage 的渲染层，只登记 assets 内的待机资源。构造无返回值。
            internal ModelEffects(BattlePreviewActor actor,Transform stage,BattleSkillPresentationAsset[] assets)
            {
                this.actor=actor;
                var cache=new SessionCache();
                foreach(var entry in assets)if(entry.texture)cache.Textures[entry.source]=entry.texture;
                runtime=new BattleSkillPresentation(actor,stage,assets.ToDictionary(e=>e.source,StringComparer.Ordinal),cache);
            }
            // document 是当前骨骼，animation 是动作名，stageOwnsTimeline 表示技能舞台已接管该时间轴。只调度一次，返回 void。
            internal void Animation(TextAsset document,string animation,bool stageOwnsTimeline)
            {
                if(disposed)return;
                bool configuredIdle=!stageOwnsTimeline&&actor.IsSourceIdleAnimation(animation);
                if(configuredIdle&&idlePlaying&&idleDocument==document)return;
                if(idlePlaying)
                {
                    // Only explicitly declared source idles use this policy. Ordinary hero
                    // timelines keep their existing named-remove and afterglow behavior.
                    Reset();
                }
                frames.Clear();elapsed=0;playing=true;
                // 准备动作产生的挂件会延续到回合待机。只有真正返回普通待机时才收尾，
                // 起手、插队攻击与技能中的延迟移除仍以原时间轴为准。
                turnClip = !stageOwnsTimeline && (animation is "b_idle_ready" or "b_idle");
                if (!stageOwnsTimeline && animation == "idle" && turnEffects.Count != 0)
                {
                    foreach (string id in turnEffects) runtime.RemoveModelEffect(id);
                    turnEffects.Clear();
                }
                // The action stage already schedules these exact model frames. It also
                // relays remove to this owner; never create the same skill effect twice.
                if(stageOwnsTimeline||!document||string.IsNullOrEmpty(animation))return;
                string source = actor.ModelTimelineSource;
                if (source == null)
                {
                    // 场景预置的怪物仍按当前骨骼引用解析，避免同名模型串用其他时间轴。
                    var models=runtime.assets.Values.Where(a=>a.document==document&&
                        a.source.StartsWith("model/",StringComparison.Ordinal)&&a.source.EndsWith(".scsp",StringComparison.Ordinal)).ToArray();
                    if(models.Length!=1)
                    {
                        if(models.Length>1)runtime.Warn("Ambiguous model timeline source for "+document.name);
                        return;
                    }
                    source=models[0].source.Substring(0,models[0].source.Length-5)+".timeline";
                }
                if(!runtime.assets.ContainsKey(source))return;
                if(runtime.Document(source)?["timeline"]?["default"]?[animation]?["frames"]is not JArray original)return;
                idlePlaying=configuredIdle;idleDocument=configuredIdle?document:null;
                foreach(var frame in original.OfType<JObject>().OrderBy(frame=>Seconds(frame,"time")))
                {
                    if (frame["param"] is not JObject parameters) continue;
                    string function = (string)frame["func"];
                    // 部分动作仅保留了无参数的音效或空白帧，声音由战斗音频播放器调度。
                    if (!parameters.HasValues && (string.IsNullOrEmpty(function) || function == "sound")) continue;
                    frames.Add((Seconds(frame,"time"),function,parameters));
                }
                Tick(0);
            }
            internal void Tick(float delta)
            {
                if(disposed||!playing)return;
                float finish=elapsed+Mathf.Max(0,delta);
                while(frames.Count>0&&frames[0].At<=finish)
                {
                    var frame=frames[0];frames.RemoveAt(0);
                    runtime.Tick(Mathf.Max(0,frame.At-elapsed));elapsed=Mathf.Max(elapsed,frame.At);
                    Dispatch(frame.Function,frame.Parameters);runtime.Tick(0);
                }
                runtime.Tick(Mathf.Max(0,finish-elapsed));elapsed=finish;
            }
            // function（string）为动作指令，node（JObject）为该帧参数。重入同名挂件时先释放旧实例，返回 void。
            void Dispatch(string function,JObject node)
            {
                switch(function)
                {
                    case "remove":Remove((string)node["targetId"]);break;
                    case "effect" when !string.IsNullOrEmpty((string)node["source"]):
                        string id = (string)node["id"];
                        Remove(id);
                        if (turnClip && !string.IsNullOrEmpty(id)) turnEffects.Add(id);
                        runtime.CfxLayered((string)node["source"],actor,Array.Empty<BattlePreviewActor>(),(int?)node["location"]??1,
                            Number(node,"scale",1),new Vector2(Number(node,"x"),Number(node,"y")),false,
                            anchorName:(string)node["locationBone"]??(string)node["locationParam"],modelTimeline:true,effectId:(string)node["id"],layerContext:node);
                        break;
                    default:runtime.Warn("Unsupported autonomous model timeline function: "+function);break;
                }
            }
            internal void RefreshPose()
            {
                if (disposed || !playing) return;
                if (runtime.active.Count != 0) runtime.Advance(0);
                SyncVisibility();
            }
            // 无参数、无返回值。挂件在独立的世界节点，随身体的剧情隐藏和布局恢复同步。
            internal void SyncVisibility()
            {
                if (disposed || !runtime.root || runtime.root.childCount == 0) return;
                bool visible = BattlePreviewActor.IsBodyVisible(actor.PresentationRenderer);
                if (runtime.root.gameObject.activeSelf != visible) runtime.root.gameObject.SetActive(visible);
            }
            // id（string）为当前英雄的挂件标识。显式移除后不再随回合待机收尾，返回 void。
            internal void Remove(string id)
            {
                if (disposed || string.IsNullOrEmpty(id)) return;
                turnEffects.Remove(id);
                runtime.RemoveModelEffect(id);
            }
            internal void Reset()
            {
                if(disposed)return;playing=false;idlePlaying=false;idleDocument=null;frames.Clear();elapsed=0;
                turnEffects.Clear();
                runtime.EndAction();runtime.caster=actor;
            }
            public void Dispose(){if(disposed)return;disposed=true;frames.Clear();turnEffects.Clear();runtime.Dispose();}
        }
        void RemoveModelEffect(string id)
        {
            if(string.IsNullOrEmpty(id))return;
            foreach(var item in cfxLinks.ToArray())if(item.Id==id)
            {item.Links.Dispose();cfxLinks.Remove(item);}
            effectStops.Remove(id);
        }
        void TickModelStage(float delta)
        {
            float remaining=Mathf.Max(0,delta);
            // 没有挂件或待执行事件的角色无需每帧刷新整场的排序。
            if (pending.Count == 0 && active.Count == 0 && cfxLinks.Count == 0)
            {
                time += remaining;
                return;
            }
            while(true)
            {
                if(pending.Count>0&&pending[0].At<=time)
                {var task=pending[0];pending.RemoveAt(0);task.Run();TickCfxLinks();continue;}
                if(remaining<=0)break;
                float step=pending.Count>0?Mathf.Min(remaining,pending[0].At-time):remaining;
                Advance(step);remaining-=step;
            }
        }
    }
}
