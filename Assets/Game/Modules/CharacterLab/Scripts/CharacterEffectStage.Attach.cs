using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Skeletons;
using AstralOath.Client.Core.Rendering;
using Newtonsoft.Json.Linq;
using UnityEngine;
namespace AstralOath.Client.CharacterLab
{
    public sealed partial class CharacterEffectStage
    {
        // One CFX invocation and one anchor own this map. No actor/global source lookup.
        sealed class CfxLinkGroup : IDisposable
        {
            SourceLayerOrder layerDomain;
            SourceLayerOrder.Owner layerOwner;
            SourceLayerOrder.Invocation layerInvocation;
            bool screenLayer;
            readonly Dictionary<JObject,SourceLayerOrder.Node> layerNodes=new Dictionary<JObject,SourceLayerOrder.Node>();
            readonly Dictionary<ISkeletonPlayer,SourceLayerOrder.Node> layerPlayers=new Dictionary<ISkeletonPlayer,SourceLayerOrder.Node>();
            public void EnableLayers(SourceLayerOrder domain,SourceLayerOrder.Owner owner,JObject context,bool screen)
            {
                float? Read(string key)
                {
                    if(context?[key]==null)return null;
                    if(float.TryParse(context[key].ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float value)&&float.IsFinite(value))return value;
                    throw new FormatException("Unplayable source layer "+key+"="+context[key]);
                }
                try
                {
                    layerInvocation=domain.Begin(owner,Read("z"),Read("globalZ"));
                    layerDomain=domain;layerOwner=owner;screenLayer=screen;
                }
                catch(FormatException error){report(error.Message+"; retaining legacy effect ordering.");}
            }
            public void AddLayer(JObject part,int index)
            {
                if(layerInvocation==null)return;
                float Read(string key,float fallback)=>part[key]==null?fallback:float.Parse(part[key].ToString(),System.Globalization.CultureInfo.InvariantCulture);
                layerNodes.Add(part,layerDomain.AddPrimitive(layerInvocation,index,Read("z",0),part["globalZ"]==null?(float?)null:Read("globalZ",0)));
            }
            public void RegisterLayerPlayer(JObject part,ISkeletonPlayer player)
            {
                if(layerNodes.TryGetValue(part,out var node))layerPlayers[player]=node;
            }
            public IDisposable RegisterLayer(JObject part,Renderer renderer,Func<Material,bool> owns)
            {
                if(layerDomain==null||!renderer||!layerNodes.TryGetValue(part,out var node))return null;
                layerOwner.Refresh();
                var band=screenLayer?SourceLayerBand.Fixed(renderer.sortingLayerID,renderer.sortingOrder):
                    SourceLayerBand.AtOwnerOffset(renderer.sortingOrder-layerOwner.CurrentAnchor.Order);
                return layerDomain.RegisterOwned(node,renderer,owns,band);
            }
            public IDisposable RegisterLayers(JObject part,IEnumerable<Renderer> renderers,Func<Material,bool> owns)
            {
                var leases=renderers.Select(renderer=>RegisterLayer(part,renderer,owns)).Where(lease=>lease!=null).ToArray();
                return new LayerLeases(leases);
            }
            sealed class LayerLeases : IDisposable
            {
                IDisposable[] leases;
                public LayerLeases(IDisposable[] leases){this.leases=leases;}
                public void Dispose(){if(leases==null)return;foreach(var lease in leases)lease.Dispose();leases=null;}
            }
            readonly Dictionary<string,int> counts;
            readonly Dictionary<string,ISkeletonPlayer> players = new Dictionary<string,ISkeletonPlayer>(StringComparer.Ordinal);
            // Finite upper bounds belong to this invocation, never to a global source name.
            readonly Dictionary<ISkeletonPlayer,double> finiteUntil = new Dictionary<ISkeletonPlayer,double>();
            readonly List<(SkeletonBoneBind Bind,Action Release)> links = new List<(SkeletonBoneBind,Action)>();
            readonly Action<string> report;
            readonly List<Action> pending = new List<Action>();
            readonly List<Action> retired = new List<Action>();
            public void RetireWith(Action release)=>retired.Add(release);
            readonly List<(Func<bool> Alive, Action Release)> owned = new List<(Func<bool>, Action)>();
            public bool Canceled { get; private set; }
            // Only an explicitly named direct-particle invocation drains after its authored STOP.
            public bool HasNamedParticleTail { get; set; }
            public bool Complete => pending.Count == 0 && owned.Count == 0 && links.Count == 0;
            public Action Pending(Action cancel)
            {
                pending.Add(cancel); return () => pending.Remove(cancel);
            }
            public Action Own(Func<bool> alive, Action release)
            {
                var item = (alive, release); owned.Add(item); return () => owned.Remove(item);
            }
            public CfxLinkGroup(IEnumerable<JObject> primitives,Action<string> report)
            {
                counts=primitives.Where(p=>!string.IsNullOrEmpty((string)p["source"]))
                    .GroupBy(p=>(string)p["source"],StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
                this.report=report;
            }
            public void Register(string source,ISkeletonPlayer player,double? deadline)
            {
                if(!counts.TryGetValue(source,out int count)||count!=1)return;
                players[source]=player;
                if(deadline.HasValue&&double.IsFinite(deadline.Value))finiteUntil[player]=deadline.Value;
            }
            public bool TryParentDeadline(JObject part,out double deadline)
            {
                deadline=0;
                return Resolve(part,out var parent,out _)&&finiteUntil.TryGetValue(parent,out deadline);
            }
            public bool Resolve(JObject part,out ISkeletonPlayer player,out bool expired)
            {
                player=null;expired=Canceled;
                if(Canceled)return false;
                string value=(string)part["attach"];
                if(string.IsNullOrEmpty(value))return false;
                string[] target=value.Split('/');
                if(target.Length!=2||target.Any(string.IsNullOrEmpty)||!counts.TryGetValue(target[0],out int count)||count!=1)
                {report("Unresolved CFX attach '"+value+"'; retaining the pre-existing unbound preview, not claiming source attachment.");return false;}
                if(!players.TryGetValue(target[0],out player))
                {report("CFX attach parent is not yet active: "+value+"; retaining the pre-existing unbound preview.");return false;}
                if(!player.Root||!player.Root.activeSelf){expired=true;player=null;return false;}
                return true;
            }
            public SkeletonBoneBind Bind(JObject part,Transform child,Vector3 position,Quaternion rotation,Vector3 scale,Action release)
            {
                if(!Resolve(part,out var parent,out _))return null;
                try
                {
                    // Source CFX repeats '?' for each flag. The full matrix already inherits both transforms.
                    string bone = ((string)part["attach"]).Split('/')[1];
                    int query = bone.IndexOf('?');
                    if (query >= 0)
                    {
                        string options = bone.Substring(query);
                        if (options != "?inherit_scale=1" && options != "?inherit_scale=1?inherit_rotate=1")
                            throw new NotSupportedException("Unsupported CFX attachment options: " + options);
                        bone = bone.Substring(0, query);
                    }
                    var binding=new SkeletonBoneBind(parent,bone,child,position,rotation,scale);
                    if(layerNodes.TryGetValue(part,out var childNode)&&layerPlayers.TryGetValue(parent,out var parentNode))
                        layerDomain.Attach(childNode,parentNode);
                    links.Add((binding,release));return binding;
                }
                catch(Exception error)when(error is ArgumentException||error is NotSupportedException||error is InvalidOperationException)
                {report("Unresolved CFX attach '"+part["attach"]+"': "+error.Message);return null;}
            }
            public void Tick()
            {
                bool removed;
                do
                {
                    removed=false;
                    for(int index=links.Count-1;index>=0;index--)
                    {
                        var link=links[index];bool alive;
                        try{alive=link.Bind.Update();}catch(InvalidOperationException error){report(error.Message);alive=false;}
                        if(alive)continue;
                        links.RemoveAt(index);link.Bind.Dispose();link.Release();removed=true;
                    }
                }while(removed); // A removed parent can invalidate descendants in this same tick.
                foreach (var item in owned.ToArray()) if (!item.Alive()) item.Release();
            }
            public void CancelPending()
            {
                Canceled=true;
                foreach (var cancel in pending.ToArray()) cancel();
                pending.Clear();
            }
            public void Dispose()
            {
                CancelPending();
                var old=links.ToArray();links.Clear();
                foreach(var link in old){link.Bind.Dispose();link.Release();}
                foreach (var item in owned.ToArray()) item.Release();
                owned.Clear(); players.Clear(); finiteUntil.Clear();
                layerInvocation?.Dispose();layerInvocation=null;layerNodes.Clear();layerPlayers.Clear();
                foreach(var release in retired.ToArray())release();retired.Clear();
            }
        }
        readonly List<(string Id,CfxLinkGroup Links)> cfxLinks=new List<(string,CfxLinkGroup)>();
        void TickCfxLinks()
        {
            foreach(var group in cfxLinks.ToArray())
            {
                group.Links.Tick();
                if (!group.Links.Complete) continue;
                group.Links.Dispose(); cfxLinks.Remove(group);
            }
            sourceLayers.Refresh();
        }
        void CancelCfxLinks(string id)
        {
            foreach(var group in cfxLinks.ToArray()) if(group.Id==id)
            {
                if(group.Links.HasNamedParticleTail)group.Links.CancelPending();
                else {group.Links.Dispose();cfxLinks.Remove(group);}
            }
        }
        void DisposeCfxLinks(){foreach(var group in cfxLinks.ToArray())group.Links.Dispose();cfxLinks.Clear();}

        readonly Dictionary<ISkeletonPlayer,IDisposable> spineLayers=new Dictionary<ISkeletonPlayer,IDisposable>();
        readonly Dictionary<CharacterParticlePreview,IDisposable> particleLayers=new Dictionary<CharacterParticlePreview,IDisposable>();
        void RegisterSpineLayer(JObject part,ISkeletonPlayer player,CfxLinkGroup owner)
        {
            if(owner==null)return;
            owner.RegisterLayerPlayer(part,player);
            spineLayers[player]=owner.RegisterLayer(part,player.Root.GetComponent<Renderer>(),material=>(player as ISkeletonMaterialOwner)?.OwnsMaterial(material)==true);
        }
        void RegisterParticleLayers(JObject part,CharacterParticlePreview particle,CfxLinkGroup owner)
        {
            if(owner!=null)particleLayers[particle]=owner.RegisterLayers(part,particle.OwnedRenderers,particle.OwnsMaterial);
        }
        readonly Dictionary<ISkeletonPlayer,Action> spineReleases=new Dictionary<ISkeletonPlayer,Action>();
        readonly Dictionary<CharacterParticlePreview,Action> particleReleases=new Dictionary<CharacterParticlePreview,Action>();
        void QueueCfx(double at,CfxLinkGroup owner,Action action)
        {
            Action untrack=null;
            Action run=()=>{untrack?.Invoke();if(!disposed&&owner?.Canceled!=true)action();};
            pending.Add((at,run));
            untrack=owner?.Pending(()=>pending.RemoveAll(item=>item.action==run));
        }
        Action OwnSpine(ISkeletonPlayer player,string id,CfxLinkGroup owner)
        {
            Action lease=null,untrack=null;bool released=false;
            Action release=()=>
            {
                if(released)return;released=true;
                lease?.Invoke();untrack?.Invoke();active.Remove(player);primitiveTints.Remove(player);spineReleases.Remove(player);
                if(!string.IsNullOrEmpty(id)&&named.TryGetValue(id,out var list))
                {list.Remove(player);if(list.Count==0)named.Remove(id);}
                if(spineLayers.TryGetValue(player,out var layer)){layer?.Dispose();spineLayers.Remove(player);}
                player.Dispose();
            };
            spineReleases.Add(player,release);lease=scope.Add(release);
            untrack=owner?.Own(()=>player.Root&&player.Root.activeSelf,release);
            return release;
        }
        Action OwnParticle(CharacterParticlePreview particle,Transform group,CfxLinkGroup owner,Action beforeRelease=null,string id=null)
        {
            Action lease=null,untrack=null;bool released=false;
            Action stop=string.IsNullOrEmpty(id)?null:(Action)particle.StopEmission;
            Action release=()=>
            {
                if(released)return;released=true;
                if(stop!=null&&particleStops.TryGetValue(id,out var stops))
                {stops.Remove(stop);if(stops.Count==0)particleStops.Remove(id);}
                lease?.Invoke();untrack?.Invoke();beforeRelease?.Invoke();
                if(particleLayers.TryGetValue(particle,out var layer)){layer?.Dispose();particleLayers.Remove(particle);}
                particles.Remove(particle);particleReleases.Remove(particle);particle.Dispose();
                if(group){if(Application.isPlaying)UnityEngine.Object.Destroy(group.gameObject);else UnityEngine.Object.DestroyImmediate(group.gameObject);}
            };
            particles.Add(particle);particleReleases.Add(particle,release);lease=scope.Add(release);
            if(stop!=null)
            {
                if(owner!=null)owner.HasNamedParticleTail=true;
                if(!particleStops.TryGetValue(id,out var stops))particleStops.Add(id,stops=new List<Action>());stops.Add(stop);
            }
            untrack=owner?.Own(()=>!particle.IsComplete&&(!group||group.gameObject.activeSelf),release);
            return release;
        }
        void DisposeOwnedCfx()
        {
            DisposeCfxLinks();
            foreach(var release in spineReleases.Values.ToArray())release();
            foreach(var release in particleReleases.Values.ToArray())release();
        }
        void OwnGroupAnchor(CfxLinkGroup owner,Transform anchor)
        {
            Action lease=null;bool released=false;
            Action release=()=>
            {
                if(released)return;released=true;lease?.Invoke();
                if(anchor){if(Application.isPlaying)UnityEngine.Object.Destroy(anchor.gameObject);else UnityEngine.Object.DestroyImmediate(anchor.gameObject);}
            };
            lease=scope.Add(release);owner.RetireWith(release);
        }
    }
}
