using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.CharacterPresentation;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using UnityEngine;
using AstralOath.Client.Core.Rendering;
namespace AstralOath.Client.CharacterLab
{
    // A diagnostic preview, with raw documents retained and explicit opt-in for location mappings.
    public sealed partial class CharacterEffectStage : IDisposable
    {
        private readonly CharacterLabLaunchContext context;
        private readonly IAssetService assets;
        private readonly BindingScope scope;
        private readonly ISkeletonPlayer caster;
        private readonly Action<string> report;
        private readonly bool experimental;
        private readonly MeshRenderer cutinTemplate;
        private readonly string skillId;
        private readonly Dictionary<string,JObject> documents=new Dictionary<string,JObject>(StringComparer.Ordinal);
        private readonly Dictionary<string,SkeletonPlayerSource> skeletons=new Dictionary<string,SkeletonPlayerSource>(StringComparer.Ordinal);
        private readonly Dictionary<string,Dictionary<string,float>> clipDurations=new Dictionary<string,Dictionary<string,float>>(StringComparer.Ordinal);
        private readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>(StringComparer.Ordinal);
        private readonly List<(double at,Action action)> pending=new List<(double,Action)>();
        private readonly Dictionary<ISkeletonPlayer,float> active=new Dictionary<ISkeletonPlayer,float>();
        private readonly List<ISkeletonPlayer> allies=new List<ISkeletonPlayer>();
        private readonly List<CharacterParticlePreview> particles=new List<CharacterParticlePreview>();
        private readonly Dictionary<string,List<ISkeletonPlayer>> named=new Dictionary<string,List<ISkeletonPlayer>>(StringComparer.Ordinal);
        private readonly Dictionary<string,List<Action>> particleStops=new Dictionary<string,List<Action>>(StringComparer.Ordinal);
        private HashSet<string> preparedParticleStops;
        private readonly List<(GameObject root,JObject descriptor,double start)> cutins=new List<(GameObject,JObject,double)>();
        private readonly Vector3 casterPosition,casterScale,cameraPosition;
        private readonly float cameraSize;
        public JObject Timeline { get; private set; }
        private double time;
        private double cutinTime,cutinEnd;
        public bool HasCutin=>cutins.Count>0;
        private int timelineGeneration;
        private bool disposed;
        private readonly CharacterScreenEffects screen;
        private readonly SourceLayerOrder sourceLayers=new SourceLayerOrder();
        private bool assistTriggered;
        public CharacterEffectStage(CharacterLabLaunchContext context,BindingScope scope,ISkeletonPlayer caster,string skillId,bool experimental,Action<string> report,MeshRenderer cutinTemplate,CharacterBlurPreview blur=null)
        {
            this.context=context;this.scope=scope;this.caster=caster;this.skillId=skillId;this.experimental=experimental;this.report=report;
            this.cutinTemplate=cutinTemplate;
            assets=context.Services.Get<IAssetService>();casterPosition=caster.Root.transform.localPosition;casterScale=caster.Root.transform.localScale;
            cameraPosition=context.PreviewCamera.transform.position;cameraSize=context.PreviewCamera.orthographicSize;
            screen=new CharacterScreenEffects(context,scope,skeletons,report,blur);scope.Add(screen.Dispose);
        }
        public async Task PrepareAsync(JObject graph,CharacterRecord character,CharacterLabCatalog catalog,string modelTimeline=null)
        {
            preparedParticleStops = new HashSet<string>((graph["source"]?["entities"]??new JArray()).OfType<JObject>()
                .Where(node=>(string)node["etty"]=="STOP").Select(node=>(string)node["targetId"]).Where(id=>!string.IsNullOrEmpty(id)),StringComparer.Ordinal);
            foreach(var item in graph["assets"]??new JArray())
            {
                string source=(string)item["source"],address=(string)item["address"],type=(string)item["type"];
                if(string.IsNullOrEmpty(source)||string.IsNullOrEmpty(address))continue;
                try
                {
                    if(type=="skeleton")
                        skeletons[source]=await CharacterSkeletonLoader.LoadSourceAsync(address,assets,scope);
                    else if(type=="effect"||type=="particle"||type=="timeline"||type=="cutin")
                        documents[source]=JObject.Parse((await assets.LoadAsync<TextAsset>(address,scope)).text);
                    else if(type=="texture")textures[source]=await assets.LoadAsync<Texture2D>(address,scope);
                }
                catch(OperationCanceledException){throw;}
                catch(Exception error){report("Missing dependency "+source+": "+error.Message);}
            }
            foreach(var doc in documents.Where(pair=>pair.Key.EndsWith(".webp",StringComparison.Ordinal)).ToArray())
                foreach(var frame in doc.Value["frames"]??new JArray())
                {
                    string address=(string)frame["address"];
                    if(!string.IsNullOrEmpty(address)&&!textures.ContainsKey(address))
                        textures[address]=await assets.LoadAsync<Texture2D>(address,scope);
                }
            string timeline=modelTimeline??character.timelineAddress;
            if(!string.IsNullOrEmpty(timeline)&&!SelectTimeline(graph,timeline))
                Timeline=JObject.Parse((await assets.LoadAsync<TextAsset>(timeline,scope)).text);
            if(experimental)
            {
                report("EXPERIMENTAL locations: 1/11 caster, 5 test opponent, 6 selected allies; positions are lab anchors, not verified source coordinates.");
                context.PreviewCamera.orthographicSize=Mathf.Max(5,cameraSize);context.PreviewCamera.transform.position=new Vector3(0,1,-10);
                var records=new[]{catalog.characters.First(c=>c.id=="c1001"),catalog.characters.First(c=>c.id=="c1005"),catalog.characters.First(c=>c.id=="c1062")};
                caster.Root.transform.localPosition=new Vector3(-2.7f,-2,0);caster.Root.transform.localScale=casterScale*.65f;
                allies.Add(caster);
                for(int i=0;i<3;i++)
                {
                    var record=records[(i+(character.id=="c1001"?1:0))%records.Length];
                    var ally=await CharacterSkeletonLoader.LoadAsync(record.battleSkeletonAddress,assets,context.Skeletons,context.WorldRoot,scope);
                    ally.Root.transform.localPosition=new Vector3(-.9f+i*1.8f,-2,0);ally.Root.transform.localScale*=.65f;
                    string idle=ally.Animations.FirstOrDefault(a=>a.Name=="b_idle"||a.Name=="idle")?.Name;
                    if(idle!=null)ally.Play(idle,true);
                    allies.Add(ally);active.Add(ally,1f);
                }
                if(skillId=="c_ras_skill_02")report("Ras S2: explicit test partner is Mercedes. Assist is presentation only.");
                if(skillId=="c_angelica_skill_02")report("Angelica S2: two selected allied test actors.");
                if(skillId=="c_angelica_skill_03")report("Angelica S3: all four allied test actors.");
            }
        }
        public bool SelectTimeline(JObject graph,string address)
        {
            string source=(string)graph["assets"]?.FirstOrDefault(item=>(string)item["address"]==address)?["source"];
            if(source==null||!documents.TryGetValue(source,out var timeline))return false;
            Timeline=timeline;
            return true;
        }
        public double EffectDuration(JObject node)
        {
            string source=(string)node["source"];
            if(string.IsNullOrEmpty(source))return 0;
            string path=source.StartsWith("effect/",StringComparison.Ordinal)?source:"effect/"+source;
            if(path.EndsWith(".particle",StringComparison.Ordinal))
            {
                double duration=DirectParticleDuration(path);
                if(duration<0)throw new InvalidOperationException("Unverified direct particle completion for "+path+"; an authored named STOP cannot be replaced by a zero completion edge.");
                return duration;
            }
            if(!path.EndsWith(".cfx",StringComparison.Ordinal))path+=".cfx";
            if(!documents.TryGetValue(path,out var document))return 0;
            double end=0;
            foreach(var part in document["primitive"]?.OfType<JObject>()??Enumerable.Empty<JObject>())
            {
                if(!TryValidatePrimitiveScalars(part,out _))continue;
                double life=PrimitiveLifetime(part);
                if(life<0){report("Unverified CFX completion for "+path+"/"+part["source"]);continue;}
                end=Math.Max(end,Number(part["delay"],0)/1000d+life);
            }
            return end;
        }
        // Exact directly-authored particle completion; no inferred default lifetime for unlimited emission.
        private double DirectParticleDuration(string path)
        {
            if(!documents.TryGetValue(path,out var document))return -1;
            double end=0;bool unbounded=false;
            foreach(var emitter in (document["emitters"]??new JArray()).OfType<JObject>().Where(item=>(bool?)item["disable"]!=true))
            {
                bool burst=(int?)emitter["burningType"]==1;float duration=Number(emitter["duration"],-1);
                if(!burst&&duration<0){unbounded=true;continue;}
                float start=Mathf.Max(0,Number(emitter["startDelay"],0)+Mathf.Abs(Number(emitter["startDelayVar"],0)));
                float repeats=Mathf.Max(0,Number(emitter["repeat"],1)-1)*Number(emitter["interval"],0);
                float life=Mathf.Max(.01f,Number(emitter["particleLifespan"],0)+Mathf.Abs(Number(emitter["particleLifespanVariance"],0)));
                end=Math.Max(end,start+repeats+(burst?0:duration)+life);
            }
            return unbounded?-1:end;
        }
        private double PrimitiveLifetime(JObject part)
        {
            float explicitLife=Number(part["lifeTime"],-1);
            if(explicitLife>=0)return explicitLife/1000d;
            string key="effect/"+(string)part["source"]+".scsp";
            if((string)part["format"]!="spine"||!skeletons.TryGetValue(key,out var skeleton))return -1;
            if(!clipDurations.TryGetValue(key,out var clips))
            {
                var animations=(JObject)JObject.Parse(skeleton.Json)["animations"];
                clips=animations.Properties().ToDictionary(clip=>clip.Name,
                    clip=>clip.Value.SelectTokens("$..time").Values<float>().DefaultIfEmpty().Max(),StringComparer.Ordinal);
                clipDurations.Add(key,clips);
            }
            float speed=Number(part["timeScale"],1);
            string initial=InitialSpineClip(part,clips);
            if(initial==null)return -1;
            double life=clips[initial]/speed;
            if(TrySpineLoop(part,clips,out _,out string loop))life+=clips[loop]/speed;
            foreach(var action in part["actions"]?.OfType<JObject>()??Enumerable.Empty<JObject>())
                if((string)action["action"] is string name&&clips.TryGetValue(name,out float duration))
                    life=Math.Max(life,Number(action["delay"],0)/1000d+duration/speed);
            return life;
        }
        private static string InitialSpineClip(JObject part,IReadOnlyDictionary<string,float> clips)
        {
            string requested=(string)part["ani"];
            if(!string.IsNullOrEmpty(requested))
            {
                if(clips.ContainsKey(requested))return requested;
                return TrySpineLoop(part,clips,out string first,out _)?first:null;
            }
            if(clips.ContainsKey("animation"))return "animation";
            return clips.ContainsKey("idle")?"idle":clips.Keys.FirstOrDefault();
        }
        private static bool TrySpineLoop(JObject part,IReadOnlyDictionary<string,float> clips,out string first,out string loop)
        {
            first=loop=null;
            string requested=(string)part["ani"];
            if(string.IsNullOrEmpty(requested)||clips.ContainsKey(requested))return false;
            string[] names=requested.Split(',');
            if(names.Length!=2||((int?)part["loop"]!=1&&requested!="intro,loop")||
                !clips.TryGetValue(names[0],out float entry)||entry<=0||
                !clips.TryGetValue(names[1],out float cycle)||cycle<=0)return false;
            first=names[0];loop=names[1];return true;
        }
        public Vector3? ResolveLocation(int location)
        {
            if(!experimental)return null;
            if(location==1||location==11)return new Vector3(-2.7f,-2,0);
            if((location==5||location==12||location==16)&&allies.Count>1)return allies[1].Root.transform.position;
            if(location==31&&allies.Count>=2)return (allies[0].Root.transform.position+allies[1].Root.transform.position)*.5f;
            if((location==32||location==41||location==42)&&allies.Count>0)
                return allies.Select(a=>a.Root.transform.position).Aggregate(Vector3.zero,(a,b)=>a+b)/allies.Count;
            return null;
        }
        public void Assist(string animationEvent)
        {
            if(!experimental||assistTriggered||skillId!="c_ras_skill_02"||animationEvent!="hit"||allies.Count<2)return;
            assistTriggered=true; report("Test assist starts once on the first caster hit event; original assist timing is not verified.");
            var partner=allies[1];
            if(partner.Animations.Any(a=>a.Name=="skill1"))partner.Play("skill1",false);
        }
        public void Animation(string name)
        {
            int generation=++timelineGeneration;
            var frames=Timeline?["timeline"]?["default"]?[name]?["frames"] as JArray;
            if(frames==null)return;
            foreach(JObject frame in frames)
            {
                if ((string)frame["func"] == "event") continue; // Delivered by the STG session to ONEVENT.
                double delay=Number(frame["time"],0)/1000d;
                pending.Add((time+delay,()=>{
                    if(generation!=timelineGeneration)return;
                    string function=(string)frame["func"];var param=(JObject)frame["param"]??new JObject();
                    if(function=="effect")Effect(param);
                    else if(function=="remove")Remove((string)param["targetId"]);
                    else if (function=="shake")
                    {
                        var shake=(JObject)param.DeepClone();shake["etty"]="SHAKE";Effect(shake);
                    }
                    else report("Unsupported timeline function "+frame.ToString(Newtonsoft.Json.Formatting.None));
                }));
            }
        }
        public void Effect(JObject node)
        {
            if(disposed)return;
            string kind=(string)node["etty"];
            if(kind=="DARK"||kind=="STOP"||kind=="SHAKE"||kind=="PPEFFECT")
            {
                if(experimental){screen.Play(node);if(kind=="STOP")Remove((string)node["targetId"]);}
                else report("Strict mode retains unsupported "+kind+" fields: "+node.ToString(Newtonsoft.Json.Formatting.None));
                return;
            }
            if(kind=="CUTIN"){Cutin(node);return;}
            string source=(string)node["source"]??(string)node["effect"];
            if(string.IsNullOrEmpty(source))return;
            int location=node["location"]?.Value<int>()??5;
            if(!experimental){report("Unverified location="+location+" for "+source);return;}
            string path=source.StartsWith("effect/",StringComparison.Ordinal)?source:"effect/"+source;
            JArray primitives;
            if(path.EndsWith(".particle",StringComparison.Ordinal))
            {
                if(!documents.TryGetValue(path,out var particle)){report("Missing particle "+path);return;}
                string id=(string)node["id"];
                if(DirectParticleDuration(path)<0 && (string.IsNullOrEmpty(id) || preparedParticleStops!=null&&!preparedParticleStops.Contains(id)))
                {report("Unverified direct particle lifetime for "+path+"; no named STOP. Effect withheld.");return;}
                primitives=new JArray(new JObject{["format"]="particle",["source"]=path.Substring("effect/".Length,path.Length-"effect/".Length-".particle".Length),["$directParticle"]=true});
            }
            else
            {
                if(!path.EndsWith(".cfx",StringComparison.Ordinal))path+=".cfx";
                if(!documents.TryGetValue(path,out var cfx)){report("Missing CFX "+path);return;}
                primitives=(JArray)cfx["primitive"]??new JArray();
            }
            Transform groupAnchor=null;
            IEnumerable<Transform> targets;
            if(location==1||location==11)targets=new[]{caster.Root.transform};
            else if(location==5)targets=new[]{allies.Count>1?allies[1].Root.transform:caster.Root.transform};
            else if(location==6)targets=allies.Take(skillId=="c_angelica_skill_02"?2:allies.Count).Select(a=>a.Root.transform);
            else if(location==41||location==42)
            {
                // Group effect plays once, at the center of the experimental target group.
                var group=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Lab effect group anchor")).transform;
                group.SetParent(context.WorldRoot,false);
                var recipients=allies.Skip(1).ToArray();
                group.position=recipients.Length==0?caster.Root.transform.position:
                    recipients.Select(a=>a.Root.transform.position).Aggregate(Vector3.zero,(a,b)=>a+b)/recipients.Length;
                group.localScale=caster.Root.transform.localScale;
                groupAnchor=group;
                targets=new[]{group};
            }
            else {report("Unsupported location "+location+" for "+path);return;}
            foreach(var target in targets)
            {
                var group=new CfxLinkGroup(primitives.OfType<JObject>(),report);
                cfxLinks.Add(((string)node["id"],group));
                group.EnableLayers(sourceLayers,sourceLayers.CreateOwner(target,()=>target?target.GetComponent<Renderer>():null,new SourceLayerAnchor(0,0,3000),report),node,false);
                if(groupAnchor==target)OwnGroupAnchor(group,groupAnchor);
                int sourceIndex=0;
                foreach(JObject primitive in primitives)
                {
                    if(!TryValidatePrimitiveScalars(primitive,out string diagnostic)){report(diagnostic);sourceIndex++;continue;}
                    group.AddLayer(primitive,sourceIndex++);
                    var captured=target;var part=primitive;
                    QueueCfx(time+Number(part["delay"],0)/1000d,group,()=>{
                        SpawnOwned(part,captured,(string)node["id"],Number(node["scale"],1),group);
                    });
                }
            }
            TickCfxLinks(); // Empty/fully rejected CFX still retire their owned group anchor.
        }
        public static bool TryValidatePrimitiveScalars(JObject primitive,out string diagnostic)
        {
            if (primitive["timeScale"] != null &&
                (!PresentationScalar.TryRead(primitive["timeScale"].ToString(), out float speed) || speed <= 0f))
            {
                diagnostic = $"Unsupported CFX timeScale={primitive["timeScale"]} for '{primitive["source"]}'.";
                return false;
            }
            foreach(string key in new[]{"x","y","z","globalZ","scale","rotate","delay","lifeTime"})
            {
                var value=primitive[key];
                if(value!=null&&!PresentationScalar.TryRead(value.ToString(),out _) &&
                    !(key == "scale" && PresentationScalar.TryReadScaleAxes(value.ToString(), out _, out _)))
                {
                    diagnostic="Unsupported CFX scalar/range "+primitive["source"]+"."+key+"="+value+"; primitive skipped, range semantics remain unverified.";
                    return false;
                }
            }
            foreach(JObject action in primitive["actions"]??new JArray())
                if((string)action["action"]!="Color"&&action["delay"]!=null&&!PresentationScalar.TryRead(action["delay"].ToString(),out _))
                {
                    diagnostic="Unsupported CFX action delay "+primitive["source"]+"="+action["delay"]+"; primitive skipped.";
                    return false;
                }
            diagnostic=null;return true;
        }
        private void Spawn(JObject part,Transform anchor,string id,float scale)=>SpawnOwned(part,anchor,id,scale,null);
        private void SpawnOwned(JObject part,Transform anchor,string id,float scale,CfxLinkGroup links)
        {
            if(links!=null){links.Resolve(part,out _,out bool expired);if(expired)return;}
            string source=(string)part["source"],format=(string)part["format"];
            if(format=="spine")
            {
                if((part["actions"] as JArray)?.OfType<JObject>().Any(a=>(string)a["action"]=="Fire")==true)
                {
                    report("Unverified CFX Fire action; primitive withheld rather than playing its default animation at a guessed time: "+part.ToString(Newtonsoft.Json.Formatting.None));
                    return;
                }
                string path="effect/"+source+".scsp";
                if(!skeletons.TryGetValue(path,out var data)){report("Missing spineFX "+path);return;}
                var effect=context.Skeletons.Create(data,context.WorldRoot);
                effect.Root.transform.position=anchor.position+new Vector3(Number(part["x"],0)*.01f,Number(part["y"],0)*.01f,-Number(part["z"]??part["globalZ"],0)*.001f);
                effect.Root.transform.localScale=PrimitiveScale(part["scale"])*scale*anchor.localScale.x;
                effect.Root.transform.localRotation=Quaternion.Euler(0,0,-Number(part["rotate"],0));
                float speed=Number(part["timeScale"],1);
                active.Add(effect,speed);
                if(!string.IsNullOrEmpty(id)){if(!named.TryGetValue(id,out var list))named.Add(id,list=new List<ISkeletonPlayer>());list.Add(effect);}
                Action release=OwnSpine(effect,id,links);
                var clips=effect.Animations.ToDictionary(a=>a.Name,a=>a.Duration,StringComparer.Ordinal);
                string animation=InitialSpineClip(part,clips);
                if(animation==null){report("Unresolved CFX animation "+part["ani"]+" in "+path);release();return;}
                var updateTint=PrimitiveTint(part,effect.Root.GetComponent<MeshRenderer>());
                if(updateTint!=null)primitiveTints.Add(effect,updateTint);
                links?.RegisterLayerPlayer(part,effect);
                var binding=links?.Bind(part,effect.Root.transform,new Vector3(Number(part["x"],0),Number(part["y"],0),0)*.01f,
                    Quaternion.Euler(0,0,-Number(part["rotate"],0)),PrimitiveScale(part["scale"]),release);
                RegisterSpineLayer(part,effect,links);
                bool sequence=TrySpineLoop(part,clips,out string first,out string loop);
                if(sequence)
                    QueueCfx(time+clips[first]/speed,links,()=>
                    {
                        if(!disposed&&active.ContainsKey(effect)&&effect.Root&&effect.Root.activeSelf)effect.Play(loop,true);
                    });
                foreach(JObject action in part["actions"]??new JArray())
                {
                    string name=(string)action["action"];
                    if(name=="Color")continue;
                    if(effect.Animations.Any(a=>a.Name==name))QueueCfx(time+Number(action["delay"],0)/1000d,links,()=>
                    {
                        if(!disposed&&active.ContainsKey(effect)&&effect.Root&&effect.Root.activeSelf)effect.Play(name,false);
                    });
                    else report("Unverified CFX action "+action.ToString(Newtonsoft.Json.Formatting.None));
                }
                double lifetime=PrimitiveLifetime(part);
                bool finiteOwn=PresentationScalar.TryRead(part["lifeTime"]?.ToString(),out float ownMilliseconds)&&ownMilliseconds>=0f;
                double? deadline=finiteOwn?time+(double)ownMilliseconds/1000d:null;
                double parentDeadline=0d;
                bool finiteParent=binding!=null&&links.TryParentDeadline(part,out parentDeadline);
                if(finiteParent)deadline=deadline.HasValue?Math.Min(deadline.Value,parentDeadline):parentDeadline;
                bool singleClip=!sequence&&((string)part["ani"]==animation||(part["ani"]==null&&clips.Count==1))&&
                    !(part["actions"] as JArray??new JArray()).OfType<JObject>()
                        .Any(action=>(string)action["action"] is string name&&clips.ContainsKey(name));
                bool boundedLoop=(int?)part["loop"]==1&&singleClip&&deadline.HasValue;
                bool held=sequence&&!string.IsNullOrEmpty(id)&&(int?)part["loop"]==1&&Number(part["lifeTime"],-1)<0;
                if(boundedLoop)held=false;
                else if((int?)part["loop"]==1&&!sequence)
                    report("Unverified CFX loop lifetime for '"+source+
                        "'; retaining finite single-play behavior without a verified single clip and own/attached-parent deadline.");
                effect.Play(animation,boundedLoop);
                // A failed attachment cannot establish a lifetime proof for descendants.
                links?.Register(source,effect,string.IsNullOrEmpty((string)part["attach"])||binding!=null?deadline:null);
                if(!held)
                {
                    if(boundedLoop)QueueCfx(deadline.Value,links,release);
                    else if(lifetime>=0)QueueCfx(time+lifetime,links,release);
                }
            }
            else if(format=="particle")
            {
                string path="effect/"+source+".particle";
                if(!documents.TryGetValue(path,out var doc)){report("Missing particle "+path);return;}
                if(links!=null&&links.Resolve(part,out _,out _))
                {
                    var group=new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Lab particle bone anchor")).transform;
                    group.SetParent(context.WorldRoot,false);
                    var particle=new CharacterParticlePreview(doc,part,Vector3.zero,textures,group,report,true);
                    SkeletonBoneBind binding=null;
                    Action release=OwnParticle(particle,group,links,()=>binding?.Dispose(),(bool?)part["$directParticle"]==true?id:null);
                    binding=links.Bind(part,group,Vector3.zero,Quaternion.identity,Vector3.one,release);
                    if(binding!=null)RegisterParticleLayers(part,particle,links);
                    if(binding==null)
                    {
                        release();
                        var fallback=new CharacterParticlePreview(doc,part,anchor.position,textures,context.WorldRoot,report);
                        OwnParticle(fallback,null,links,id:(bool?)part["$directParticle"]==true?id:null);
                        RegisterParticleLayers(part,fallback,links);
                    }
                }
                else
                {
                    var particle=new CharacterParticlePreview(doc,part,anchor.position,textures,context.WorldRoot,report);
                    OwnParticle(particle,null,links,id:(bool?)part["$directParticle"]==true?id:null);
                    RegisterParticleLayers(part,particle,links);
                }
            }
            else report("Unsupported CFX primitive "+part.ToString(Newtonsoft.Json.Formatting.None));
        }
        private void Remove(string id)
        {
            if(id==null)return;
            CancelCfxLinks(id);
            if(particleStops.TryGetValue(id,out var stops))
            {particleStops.Remove(id);foreach(var stop in stops.ToArray())stop();}
            if(named.TryGetValue(id,out var values))
            {foreach(var value in values.ToArray())if(spineReleases.TryGetValue(value,out var release))release();named.Remove(id);}
            TickCfxLinks();
        }
        private void Cutin(JObject node)
        {
            string name = (string)node["args"];
            string path="cut/fhd/"+name+".webp";
            if(!documents.TryGetValue(path,out var descriptor)){report("Missing CUTIN "+path);return;}
            var root=UnityEngine.Object.Instantiate(cutinTemplate.gameObject,context.PreviewCamera.transform,false);
            var renderer=root.GetComponent<MeshRenderer>();
            root.name=global::AstralOath.Client.Core.NodeLabel.Format("CUTIN "+name);
            root.SetActive(true);
            var curtain = (string)node["curtain_color"];
            bool onBlack = (string.IsNullOrEmpty(curtain) || curtain == "0,0,0,255") &&
                Number(node["curtain_opacity"], 1f) >= 1f;
            var shader=onBlack ? renderer.sharedMaterial.shader : Resources.Load<Shader>("CharacterLabUnlit");
            if(!shader){UnityEngine.Object.Destroy(root);report("Missing CharacterLabUnlit shader.");return;}
            var material=new Material(shader);
            renderer.sharedMaterial=material;
            var mesh=Quad();root.GetComponent<MeshFilter>().sharedMesh=mesh;
            root.transform.localPosition=new Vector3(0,0,2);
            float height=context.PreviewCamera.orthographicSize*2;
            root.transform.localScale=new Vector3(height*Number(descriptor["width"],1920)/Number(descriptor["height"],1080),height,1);
            scope.Add(()=>{UnityEngine.Object.Destroy(root);UnityEngine.Object.Destroy(mesh);UnityEngine.Object.Destroy(material);});
            cutins.Add((root,descriptor,cutinTime));
            cutinEnd=Math.Max(cutinEnd,cutinTime+descriptor["frames"].Sum(frame=>(double)frame["durationSeconds"]));
            UpdateCutins();
        }
        public float ConsumeCutin(float delta)
        {
            if(!HasCutin)return delta;
            double used=Math.Min(delta,Math.Max(0,cutinEnd-cutinTime));
            cutinTime+=used;
            UpdateCutins();
            return (float)(delta-used);
        }
        public void BeginFrame() => screen.BeginFrame();
        public void Tick(float delta)
        {
            if(disposed)return;
            if(!float.IsFinite(delta)||delta<0)throw new ArgumentOutOfRangeException(nameof(delta));
            double finish=time+delta;
            while(!disposed)
            {
                // Run at the authored instant, then advance only the remaining local phase time.
                var due=pending.Where(item=>item.at<=time).OrderBy(item=>item.at).ToArray();
                if(due.Length>0)
                {
                    var item=due[0];pending.Remove(item);item.action();TickCfxLinks();continue;
                }
                if(time>=finish)break;
                double next=pending.Count==0?finish:Math.Min(finish,pending.Min(item=>item.at));
                float step=(float)(next-time);time=next;
                if(step>0)
                {
                    foreach(var item in active.ToArray())
                        if(item.Key.Root&&item.Key.Root.activeSelf)
                        {
                            item.Key.Tick(step*item.Value);
                            if(primitiveTints.TryGetValue(item.Key,out var updateTint))updateTint();
                        }
                    TickCfxLinks();
                    foreach(var item in particles.ToArray())item.Tick(step);
                    TickCfxLinks();
                }
                // A split frame must replace its previous camera offset, not accumulate each substep.
                screen.BeginFrame();screen.Tick(step);
            }
            screen.BeginFrame();screen.Tick(0f); // Also apply cues scheduled exactly at the final instant.
            UpdateCutins();
        }
        private void UpdateCutins()
        {
            foreach(var item in cutins.ToArray())
            {
                double elapsed=cutinTime-item.start;JObject current=null;
                foreach(JObject frame in item.descriptor["frames"]??new JArray())
                {double duration=(double)frame["durationSeconds"];if(elapsed+1e-9<duration){current=frame;break;}elapsed-=duration;}
                if(current==null){item.root.SetActive(false);cutins.Remove(item);continue;}
                string address=(string)current["address"];
                if(textures.TryGetValue(address,out var texture))item.root.GetComponent<MeshRenderer>().sharedMaterial.mainTexture=texture;
            }
        }
        internal static Mesh Quad()
        {
            var mesh=new Mesh();mesh.vertices=new[]{new Vector3(-.5f,-.5f),new Vector3(.5f,-.5f),new Vector3(.5f,.5f),new Vector3(-.5f,.5f)};
            mesh.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};mesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};
            mesh.triangles=new[]{0,2,1,0,3,2};return mesh;
        }
        internal static float Number(JToken value,float fallback)=>value==null?fallback:float.Parse(value.ToString(),CultureInfo.InvariantCulture);
        internal static Vector3 PrimitiveScale(JToken value) =>
            PresentationScalar.TryReadScaleAxes(value?.ToString(), out float x, out float y)
                ? new Vector3(x, y, 1f) : Vector3.one * Number(value, 1f);
        public void Dispose()
        {
            if(disposed)return;disposed=true;screen.Dispose();pending.Clear();DisposeOwnedCfx();sourceLayers.Dispose();
            foreach(var item in active.Keys)if(item.Root)item.Root.SetActive(false);
            active.Clear();primitiveTints.Clear();named.Clear();particleStops.Clear();cutins.Clear();
            foreach(var item in particles)item.Dispose();particles.Clear();
            if(caster.Root){caster.Root.transform.localPosition=casterPosition;caster.Root.transform.localScale=casterScale;}
            if(context.PreviewCamera){context.PreviewCamera.orthographicSize=cameraSize;context.PreviewCamera.transform.position=cameraPosition;}
        }
    }
}
