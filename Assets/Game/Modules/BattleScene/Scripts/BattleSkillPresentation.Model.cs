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
        {
            modelOnly=true;worldRoot=source.worldRoot;graphs=source.graphs;assets=source.assets;cache=source.cache;
            participants=Array.Empty<BattlePreviewActor>();
            targetBodyHolds=new Dictionary<Renderer,TargetBody>();caster=actor;
            root=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Battle Model Effects")).transform;
            root.SetParent(worldRoot,false);
        }
        internal ModelEffects CreateModelEffects(BattlePreviewActor actor)=>new ModelEffects(actor,this);
        internal sealed class ModelEffects:IDisposable
        {
            readonly BattlePreviewActor actor;
            readonly BattleSkillPresentation runtime;
            readonly List<(float At,string Function,JObject Parameters)> frames=new List<(float,string,JObject)>();
            float elapsed;
            bool playing,disposed,idlePlaying;
            TextAsset idleDocument;
            internal ModelEffects(BattlePreviewActor actor,BattleSkillPresentation source)
            {this.actor=actor;runtime=new BattleSkillPresentation(actor,source);}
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
                // The action stage already schedules these exact model frames. It also
                // relays remove to this owner; never create the same skill effect twice.
                if(stageOwnsTimeline||!document||string.IsNullOrEmpty(animation))return;
                var models=runtime.assets.Values.Where(a=>a.document==document&&
                    a.source.StartsWith("model/",StringComparison.Ordinal)&&a.source.EndsWith(".scsp",StringComparison.Ordinal)).ToArray();
                if(models.Length!=1)
                {
                    if(models.Length>1)runtime.Warn("Ambiguous model timeline source for "+document.name);
                    return;
                }
                string source=models[0].source.Substring(0,models[0].source.Length-5)+".timeline";
                if(!runtime.assets.ContainsKey(source))return;
                if(runtime.Document(source)?["timeline"]?["default"]?[animation]?["frames"]is not JArray original)return;
                idlePlaying=configuredIdle;idleDocument=configuredIdle?document:null;
                foreach(var frame in original.OfType<JObject>().OrderBy(frame=>Seconds(frame,"time")))
                    if(frame["param"]is JObject parameters)frames.Add((Seconds(frame,"time"),(string)frame["func"],parameters));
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
            void Dispatch(string function,JObject node)
            {
                switch(function)
                {
                    case "remove":Remove((string)node["targetId"]);break;
                    case "effect" when !string.IsNullOrEmpty((string)node["source"]):
                        runtime.CfxLayered((string)node["source"],actor,Array.Empty<BattlePreviewActor>(),(int?)node["location"]??1,
                            Number(node,"scale",1),new Vector2(Number(node,"x"),Number(node,"y")),false,
                            anchorName:(string)node["locationBone"]??(string)node["locationParam"],modelTimeline:true,effectId:(string)node["id"],layerContext:node);
                        break;
                    default:runtime.Warn("Unsupported autonomous model timeline function: "+function);break;
                }
            }
            internal void RefreshPose(){if(!disposed&&playing)runtime.Advance(0);}
            internal void Remove(string id){if(!disposed)runtime.RemoveModelEffect(id);}
            internal void Reset()
            {
                if(disposed)return;playing=false;idlePlaying=false;idleDocument=null;frames.Clear();elapsed=0;
                runtime.EndAction();runtime.caster=actor;
            }
            public void Dispose(){if(disposed)return;disposed=true;frames.Clear();runtime.Dispose();}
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
