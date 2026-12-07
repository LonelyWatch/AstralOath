#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.CharacterLab;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    // Only the original prepared STG nodes25/26 and their real imported particle/texture closure.
    // This is not a full-skill/cutin or exact original particle-emission parity acceptance test.
    public sealed class DirectParticleControlTests
    {
        const string StageSource="stagept/c_doublesword_wind_c_skill_03.stg";
        const string ParticleSource="effect/doublesword_wind_c_skill_03_02pati3.particle";
        const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        [Test] public void BattlePreparedFiniteBoundUsesActualStopAndTailWithoutSourceMutation()
        {using(var h=new Harness(false))h.CheckPreparedBound();}
        [Test] public void BattleMissingIndependentStopIsDiagnosedAndWithheld()
        {using(var h=new Harness(false))h.CheckMissingIndependentStop();}
        [Test] public void LabUnboundedCompletionIsRejectedRatherThanClaimedAsZero()
        {using(var h=new Harness(true))h.CheckLabCompletionRejectsUnknown();}
        [Test] public void BattleModelUnboundedParticleWithoutNamedStopIsWithheld()
        {using(var h=new Harness(false))h.CheckModelParticleRefusal();}
        [UnityTest] public IEnumerator BattleOriginalIdlessFiniteParticleDrainsWithoutStop()=>Finite(false);
        [UnityTest] public IEnumerator LabOriginalIdlessFiniteParticleDrainsWithoutStop()=>Finite(true);
        IEnumerator Finite(bool lab)
        {
            using(var h=new Harness(lab,true))
            {
                float end=h.EmitFiniteOriginal();h.AdvanceTo(.12f);
                Assert.That(h.VisibleMeshVertices,Is.GreaterThan(0));Assert.That(h.Capture("FiniteEmitting"),Is.GreaterThan(32));
                var owned=h.OwnedParticleObjects();Assert.That(owned.Length,Is.GreaterThan(0));h.AdvanceTo(end+.2f);yield return null;
                Assert.That(h.ParticleRenderers,Is.Empty);Assert.That(h.LiveParticleAges(),Is.Empty);
                foreach(var value in owned)Assert.That(value==null,Is.True);
            }
            yield return null;
        }
        [UnityTest] public IEnumerator BattleCancellationReleasesOwnedParticleObjects()=>Cancel(false);
        [UnityTest] public IEnumerator LabCancellationReleasesOwnedParticleObjects()=>Cancel(true);
        IEnumerator Cancel(bool lab)
        {
            using(var h=new Harness(lab))
            {
                h.Begin();h.AdvanceTo(h.StartAt+.12f);Assert.That(h.VisibleMeshVertices,Is.GreaterThan(0));
                var owned=h.OwnedParticleObjects();h.CancelAndReplay();yield return null;
                Assert.That(h.ParticleRenderers,Is.Empty);Assert.That(h.LiveParticleAges(),Is.Empty);
                foreach(var value in owned)Assert.That(value==null,Is.True);
            }
            // A second real invocation owns fresh callbacks/materials; no cross-invocation stop/cancel state.
            using(var h=new Harness(lab))
            {h.Begin();h.AdvanceTo(h.StartAt+.12f);Assert.That(h.VisibleMeshVertices,Is.GreaterThan(0));h.StopOriginal();h.AdvanceTo(h.StopAt+h.MaximumSourceParticleLife+.25f);yield return null;Assert.That(h.ParticleRenderers,Is.Empty);}
        }
        sealed class Harness:IDisposable
        {
            readonly bool lab;readonly JObject[] rows;readonly JObject graph,particle;readonly Type actorType,runtime,assetType;
            readonly GameObject world;readonly Camera camera;readonly object actor,battle;readonly object stage;
            readonly List<string> diagnostics=new List<string>();readonly BindingScope scope;readonly ServiceRegistry services;
            readonly ISkeletonPlayerFactory factory;readonly ISkeletonPlayer caster;readonly string output;
            readonly JObject startNode,stopNode;float clock;
            public float StartAt {get;} public float StopAt {get;} public float MaximumSourceParticleLife {get;}
            public Harness(bool lab,bool finite=false)
            {
                this.lab=lab;rows=JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"))["entries"].OfType<JObject>().ToArray();
                graph=Read(Entry(StageSource,"graph"));particle=Read(Entry(ParticleSource,"particle"));
                startNode=(JObject)graph["source"]["entities"].Single(n=>(int)n["guid"]==25).DeepClone();stopNode=(JObject)graph["source"]["entities"].Single(n=>(int)n["guid"]==26).DeepClone();
                Assert.That((string)startNode["source"],Is.EqualTo("doublesword_wind_c_skill_03_02pati3.particle"));Assert.That((string)startNode["id"],Is.EqualTo("self_pati"));Assert.That((string)stopNode["targetId"],Is.EqualTo("self_pati"));
                Assert.That(particle["emitters"],Has.Count.EqualTo(2));Assert.That(particle["emitters"].Any(e=>(float)e["duration"]<0),Is.True);
                MaximumSourceParticleLife=particle["emitters"].Max(e=>(float)e["particleLifespan"]+Mathf.Abs((float?)e["particleLifespanVariance"]??0));
                output=Environment.GetEnvironmentVariable("ASTRAL_DIRECT_PARTICLE_DIR");if(string.IsNullOrEmpty(output))output=Path.GetFullPath(".artifacts/TestCaptures/DirectParticleControlTests");
                Assert.That(Path.IsPathRooted(output),Is.True);output=Path.Combine(output,lab?"Lab":"Battle");Directory.CreateDirectory(output);
                actorType=Type.GetType("AstralOath.Client.BattleScene.BattlePreviewActor, AstralOath.Client.BattleScene",true);runtime=actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation",true);assetType=actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentationAsset",true);
                world=new GameObject(NodeLabel.Format("Original STG direct particle fixture"));world.SetActive(false);
                var cam=new GameObject("DirectParticleCamera");cam.transform.SetParent(world.transform,false);camera=cam.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.aspect=1;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.cullingMask=1<<30;
                var anchor=new GameObject("Original c4013 actor");anchor.transform.SetParent(world.transform,false);actor=anchor.AddComponent(actorType);
                var assets=new Dictionary<string,object>(StringComparer.Ordinal);
                object Add(JObject row)
                {
                    string source=(string)row["source"];if(assets.TryGetValue(source,out var existing))return existing;
                    var v=Activator.CreateInstance(assetType);void Set(string key,object value)=>assetType.GetField(key).SetValue(v,value);
                    Set("source",source);string kind=(string)row["type"];
                    if(kind=="skeleton")
                    {
                        var d=Read(row);Set("document",Load<TextAsset>((string)d["jsonAddress"]));string atlas=(string)d["atlasAddress"];if(!string.IsNullOrEmpty(atlas))Set("atlas",Load<TextAsset>(atlas));
                        var pages=d["pages"].OfType<JObject>().ToArray();Set("pageNames",pages.Select(p=>(string)p["name"]).ToArray());Set("pages",pages.Select(p=>Load<Texture2D>((string)p["address"])).ToArray());Set("scale",(float)d["scale"]);Set("premultipliedAlpha",(bool)d["premultipliedAlpha"]);
                    }
                    else if(kind=="texture")Set("texture",AssetDatabase.LoadAssetAtPath<Texture2D>((string)row["path"]));
                    else Set("document",AssetDatabase.LoadAssetAtPath<TextAsset>((string)row["path"]));
                    assets.Add(source,v);return v;
                }
                var dependencies=graph["assets"].OfType<JObject>().ToArray();
                if(finite)
                {
                    var finiteGraph=Read(Entry("stagept/c_jenua_skill_02.stg","graph"));
                    dependencies=dependencies.Concat(finiteGraph["assets"].OfType<JObject>().Where(x=>(string)x["type"]=="particle"||(string)x["type"]=="texture")).ToArray();
                }
                foreach(var x in dependencies)Add(rows.Single(r=>(string)r["address"]==(string)x["address"]));
                var modelRow=Entry("model/doublesword_wind_c.scsp","skeleton");var model=Add(modelRow);
                var values=Array.CreateInstance(assetType,assets.Count);int index=0;foreach(var v in assets.Values)values.SetValue(v,index++);
                actorType.GetMethod("ConfigureOffscreenPreview",Fields).Invoke(actor,new[]{model,"default","Original c4013","c4013"});actorType.GetMethod("EnableEditorPreview",Fields).Invoke(actor,null);
                battle=Activator.CreateInstance(runtime,world.transform,new[]{AssetDatabase.LoadAssetAtPath<TextAsset>((string)Entry(StageSource,"graph")["path"])},values,camera,null,null);
                var cues=((IEnumerable)runtime.GetMethod("GetPreparedCues",Fields).Invoke(battle,new[]{actor,(object)(string)graph["id"]})).Cast<object>().ToArray();
                object Cue(int id)=>cues.Single(c=>(int?)((JObject)c.GetType().GetField("Item2").GetValue(c))["guid"]==id);
                float At(int id)=>(float)Cue(id).GetType().GetField("Item1").GetValue(Cue(id));StartAt=At(25);StopAt=At(26);
                Assert.That(StopAt,Is.GreaterThan(StartAt+.05f),"The real prepared STOP must follow the real node25, without hardcoded fixture times.");
                runtime.GetField("caster",Fields).SetValue(battle,actor);
                if(lab)
                {
                    factory=new SkeletonPlayerFactory();caster=factory.Create(Skeleton(modelRow),world.transform);caster.Root.GetComponent<MeshRenderer>().forceRenderingOff=true;
                    scope=new BindingScope(default);services=new ServiceRegistry(default);services.AddBorrowed<IAssetService>(new NoAssets());
                    var ctx=new CharacterLabLaunchContext(services,scope,world.transform,world.transform,camera,factory,new SilentAudio());
                    stage=new CharacterEffectStage(ctx,scope,caster,(string)graph["id"],true,diagnostics.Add,null);
                    var docs=(Dictionary<string,JObject>)stage.GetType().GetField("documents",Fields).GetValue(stage);var textures=(Dictionary<string,Texture2D>)stage.GetType().GetField("textures",Fields).GetValue(stage);
                    foreach(var dep in dependencies)
                    {
                        string source=(string)dep["source"],kind=(string)dep["type"];var row=rows.Single(r=>(string)r["address"]==(string)dep["address"]);
                        if(kind=="particle"||kind=="effect"||kind=="timeline"||kind=="cutin")docs[source]=Read(row);
                        if(kind=="texture")textures[source]=AssetDatabase.LoadAssetAtPath<Texture2D>((string)row["path"]);
                    }
                }
                else stage=battle;
                foreach(var renderer in anchor.GetComponentsInChildren<MeshRenderer>(true))renderer.forceRenderingOff=true;
                world.SetActive(true);
            }
            public void CheckModelParticleRefusal()
            {
                var method=runtime.GetMethod("CfxLayered",Fields);
                string raw=startNode.ToString();
                var args=method.GetParameters().Select(p=>p.HasDefaultValue?p.DefaultValue:p.ParameterType.IsValueType?Activator.CreateInstance(p.ParameterType):null).ToArray();
                void Set(string name,object value)=>args[Array.FindIndex(method.GetParameters(),p=>p.Name==name)]=value;
                Set("source",(string)startNode["source"]);Set("primary",actor);Set("targets",Array.CreateInstance(actorType,0));Set("location",1);Set("scale",1f);Set("modelTimeline",true);Set("layerContext",startNode);
                method.Invoke(battle,args);
                var reports=((IEnumerable)runtime.GetProperty("EditorDiagnostics",Fields).GetValue(battle)).Cast<string>().ToArray();
                Assert.That(reports.Any(x=>x.Contains("unbounded emission requires a named STOP")),Is.True,"Model callbacks do not inherit a STOP id from an unrelated STG effect.");
                Assert.That(ParticleRenderers,Is.Empty);Assert.That(startNode.ToString(),Is.EqualTo(raw));
            }
            public void CheckPreparedBound()
            {
                var graphMap=(Dictionary<string,JObject>)runtime.GetField("graphs",Fields).GetValue(battle);
                string raw=graphMap[(string)graph["id"]].ToString();
                var cues=((IEnumerable)runtime.GetMethod("GetPreparedCues",Fields).Invoke(battle,new[]{actor,(object)(string)graph["id"]})).Cast<object>().ToArray();
                var cue=cues.Single(c=>(int?)((JObject)c.GetType().GetField("Item2").GetValue(c))["guid"]==25);
                float duration=(float)cue.GetType().GetField("Item3").GetValue(cue);
                Assert.That(duration,Is.EqualTo(StopAt-StartAt+MaximumSourceParticleLife).Within(.0001f),"No fake zero/1.8s: prepared full lifetime includes the actual independently reached STOP and maximum live tail.");
                runtime.GetMethod("Begin",Fields).Invoke(battle,new[]{(object)(string)graph["id"],actor,actor,Array.CreateInstance(actorType,0)});
                Assert.That((float)runtime.GetProperty("FullDuration",Fields).GetValue(battle),Is.GreaterThanOrEqualTo(StopAt+MaximumSourceParticleLife-.0001f));
                Assert.That(graphMap[(string)graph["id"]].ToString(),Is.EqualTo(raw),"Prepared bound fields cannot mutate the imported source graph.");
            }
            public void CheckMissingIndependentStop()
            {
                var map=(Dictionary<string,JObject>)runtime.GetField("graphs",Fields).GetValue(battle);
                var derived=(JObject)map[(string)graph["id"]].DeepClone();
                foreach(var edge in derived["source"]["connections"].OfType<JObject>().Where(e=>(int)e["to"]==26).ToArray())edge.Remove();
                map[(string)graph["id"]]=derived;
                var cache=runtime.GetField("cache",Fields).GetValue(battle);
                ((IDictionary)cache.GetType().GetField("Cues",Fields).GetValue(cache)).Clear();
                string raw=derived.ToString();
                var cues=((IEnumerable)runtime.GetMethod("GetPreparedCues",Fields).Invoke(battle,new[]{actor,(object)(string)graph["id"]})).Cast<object>().ToArray();
                Assert.That(cues.Any(c=>(int?)((JObject)c.GetType().GetField("Item2").GetValue(c))["guid"]==25),Is.False,"No independently reachable STOP must withhold the unbounded effect, rather than publish a false finite cue.");
                var reports=((IEnumerable)runtime.GetProperty("EditorDiagnostics",Fields).GetValue(battle)).Cast<string>().ToArray();
                Assert.That(reports.Any(x=>x.Contains("no independently reachable named STOP")),Is.True);
                Assert.That(derived.ToString(),Is.EqualTo(raw));
            }
            public void CheckLabCompletionRejectsUnknown()
            {
                Assert.Throws<InvalidOperationException>(()=>((CharacterEffectStage)stage).EffectDuration(startNode));
            }
            public float EmitFiniteOriginal()
            {
                var g=Read(Entry("stagept/c_jenua_skill_02.stg","graph"));var n=(JObject)g["source"]["entities"].Single(x=>(int)x["guid"]==26);
                Assert.That(n["id"],Is.Null);Assert.That((string)n["source"],Is.EqualTo("jenua_sk2.particle"));
                var p=Read(Entry("effect/jenua_sk2.particle","particle"));
                float expected=p["emitters"].OfType<JObject>().Where(x=>(bool?)x["disable"]!=true).Max(x=>Mathf.Max(0,(float?)x["startDelay"]??0)+Mathf.Max(0,((int?)x["repeat"]??1)-1)*((float?)x["interval"]??0)+(float)x["duration"]+(float)x["particleLifespan"]+Mathf.Abs((float?)x["particleLifespanVariance"]??0));
                double duration=lab?((CharacterEffectStage)stage).EffectDuration(n):Convert.ToDouble(runtime.GetMethod("EffectDuration",Fields).Invoke(battle,new object[]{(string)n["source"],true}));
                Assert.That(duration,Is.EqualTo(expected).Within(.0001));
                if(lab)((CharacterEffectStage)stage).Effect((JObject)n.DeepClone());
                else runtime.GetMethod("Effect",Fields).Invoke(battle,new[]{(object)n.DeepClone(),actor,Array.CreateInstance(actorType,0)});
                Tick(0);return expected;
            }
            public void CancelAndReplay()
            {
                if(lab)
                {
                    // Disposing the owning preview cancels all root/mesh/material leases immediately.
                    ((CharacterEffectStage)stage).Dispose();
                }
                else
                {
                    runtime.GetMethod("EndAction",Fields,null,Type.EmptyTypes,null).Invoke(battle,null);
                }
            }
            JObject Entry(string source,string kind)=>rows.Single(r=>(string)r["source"]==source&&(string)r["type"]==kind);
            JObject Read(JObject row)=>JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)row["path"]).text);
            T Load<T>(string address)where T:Object=>AssetDatabase.LoadAssetAtPath<T>((string)rows.Single(r=>(string)r["address"]==address)["path"]);
            SkeletonPlayerSource Skeleton(JObject row)
            {
                var d=Read(row);string atlas=(string)d["atlasAddress"];return new SkeletonPlayerSource(Load<TextAsset>((string)d["jsonAddress"]).text,string.IsNullOrEmpty(atlas)?"":Load<TextAsset>(atlas).text,
                    d["pages"].OfType<JObject>().ToDictionary(p=>(string)p["name"],p=>Load<Texture2D>((string)p["address"])),(bool)d["premultipliedAlpha"],(float)d["scale"]);
            }
            public void Begin()
            {
                AdvanceTo(StartAt);
                if(lab)((CharacterEffectStage)stage).Effect((JObject)startNode.DeepClone());
                else runtime.GetMethod("Effect",Fields).Invoke(stage,new[]{(object)startNode.DeepClone(),actor,Array.CreateInstance(actorType,0)});
                Tick(0);
            }
            void Tick(float delta){stage.GetType().GetMethod("Tick",Fields).Invoke(stage,new object[]{delta});clock+=delta;}
            public void AdvanceTo(float at){while(clock<at-.00001f)Tick(Mathf.Min(1f/120f,at-clock));}
            public void StopOriginal()
            {if(lab)((CharacterEffectStage)stage).Effect((JObject)stopNode.DeepClone());else runtime.GetMethod("StopEffects",Fields).Invoke(stage,new[]{(object)stopNode.DeepClone()});Tick(0);}
            // Inspect the actual stage-owned particle engines. NodeLabel fallback names are not reversible.
            // Never collect renderers from actor bodies, ambient objects, or unrelated scene children.
            IEnumerable<object> ParticleEngines()
            {
                var owners=new List<object>();
                if(lab)owners.AddRange(((IEnumerable)stage.GetType().GetField("particles",Fields).GetValue(stage)).Cast<object>());
                else
                    foreach(object visual in (IEnumerable)runtime.GetField("active",Fields).GetValue(stage))
                    {
                        var tick=(Delegate)visual.GetType().GetField("Item2").GetValue(visual);if(tick?.Target==null)continue;
                        foreach(var field in tick.Target.GetType().GetFields(Fields))
                        {var value=field.GetValue(tick.Target);if(value?.GetType().FullName=="AstralOath.Client.BattleScene.BattleHudParticles")owners.Add(value);}
                    }
                return owners.Distinct();
            }
            IEnumerable<object> ParticleEmitters()=>ParticleEngines().SelectMany(owner=>
                ((IEnumerable)owner.GetType().GetField("emitters",Fields).GetValue(owner)).Cast<object>());
            MeshRenderer EmitterRenderer(object emitter)
            {
                var root=(GameObject)emitter.GetType().GetField("root",Fields).GetValue(emitter);
                if(!root)return null;
                Assert.That(root.transform.IsChildOf(world.transform),Is.True,"The renderer must belong to this fixture's actual particle engine.");
                return root.GetComponent<MeshRenderer>();
            }
            public MeshRenderer[] ParticleRenderers=>ParticleEmitters().Select(EmitterRenderer)
                .Where(renderer=>renderer&&renderer.gameObject.activeInHierarchy&&renderer.enabled&&!renderer.forceRenderingOff).Distinct().ToArray();
            public int VisibleMeshVertices=>ParticleRenderers.Sum(renderer=>renderer.GetComponent<MeshFilter>()?.sharedMesh?.vertexCount??0);
            public Object[] OwnedParticleObjects()=>ParticleEmitters().SelectMany(emitter=>new Object[]{
                (Object)emitter.GetType().GetField("root",Fields).GetValue(emitter),
                (Object)emitter.GetType().GetField("mesh",Fields).GetValue(emitter),
                (Object)emitter.GetType().GetField("material",Fields).GetValue(emitter)}).Where(value=>value).Distinct().ToArray();
            public float[] LiveParticleAges()
            {
                var ages=new List<float>();
                foreach(var emitter in ParticleEmitters())
                    foreach(var particle in (IEnumerable)emitter.GetType().GetField("particles",Fields).GetValue(emitter))
                    {
                        var field=particle.GetType().GetField("Age",Fields)??particle.GetType().GetField("age",Fields);
                        Assert.That(field,Is.Not.Null);ages.Add(Convert.ToSingle(field.GetValue(particle)));
                    }
                return ages.ToArray();
            }
            public int Capture(string name)
            {
                var renderers=ParticleRenderers;var visible=renderers.Where(r=>r.GetComponent<MeshFilter>().sharedMesh.vertexCount>0).ToArray();
                var particleSet=new HashSet<Renderer>(renderers);
                var flags=world.GetComponentsInChildren<Renderer>(true).Select(renderer=>(Renderer:renderer,ForceOff:renderer.forceRenderingOff)).ToArray();
                // Isolate actual particle contribution; normal caster/body restoration must not fake a live tail.
                foreach(var flag in flags)if(!particleSet.Contains(flag.Renderer))flag.Renderer.forceRenderingOff=true;
                if(visible.Length>0){var bounds=visible[0].bounds;foreach(var r in visible.Skip(1))bounds.Encapsulate(r.bounds);camera.transform.position=new Vector3(bounds.center.x,bounds.center.y,bounds.center.z-10);camera.orthographicSize=Mathf.Max(.05f,Mathf.Max(bounds.extents.x,bounds.extents.y)*1.2f);}
                foreach(var t in world.GetComponentsInChildren<Transform>(true))t.gameObject.layer=30;
                var target=new RenderTexture(512,512,24,RenderTextureFormat.ARGB32);var image=new Texture2D(512,512,TextureFormat.RGBA32,false);var previous=RenderTexture.active;
                try{Assert.That(target.Create(),Is.True);camera.targetTexture=target;camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,512,512),0,0);image.Apply();File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());var pixels=image.GetPixels32();var bg=pixels[0];return pixels.Count(p=>Mathf.Abs(p.r-bg.r)>3||Mathf.Abs(p.g-bg.g)>3||Mathf.Abs(p.b-bg.b)>3);}
                finally
                {
                    foreach(var flag in flags)if(flag.Renderer)flag.Renderer.forceRenderingOff=flag.ForceOff;
                    camera.targetTexture=null;RenderTexture.active=previous;target.Release();Object.Destroy(target);Object.Destroy(image);
                }
            }
            public void Record(bool stop)
            {
                var d=lab?diagnostics.ToArray():((IEnumerable)runtime.GetProperty("EditorDiagnostics",Fields).GetValue(stage)).Cast<string>().ToArray();
                Assert.That(d.Any(x=>x.Contains(".particle.cfx")||x.Contains("Missing particle")||x.Contains("Missing CFX")),Is.False,"Expected the exact real particle; missing diagnostics cannot pass.");
                File.WriteAllText(Path.Combine(output,stop?"StopReceipt.json":"EmitReceipt.json"),new JObject{["pipeline"]=lab?"Lab":"Battle",["startCueSeconds"]=StartAt,["stopCueSeconds"]=StopAt,["sourceMaximumParticleLife"]=MaximumSourceParticleLife,["currentStageSeconds"]=clock,["node25"]=startNode.DeepClone(),["node26"]=stopNode.DeepClone(),["remainingMeshes"]=ParticleRenderers.Length,["diagnostics"]=new JArray(d)}.ToString());
            }
            public void Dispose(){(stage as IDisposable)?.Dispose();if(lab)(battle as IDisposable)?.Dispose();caster?.Dispose();(factory as IDisposable)?.Dispose();scope?.Dispose();services?.Dispose();world.SetActive(false);Object.Destroy(world);}
        }
        sealed class NoAssets:IAssetService
        {public Task<T> LoadAsync<T>(string address,BindingScope scope)where T:Object=>Task.FromException<T>(new InvalidOperationException("Fixture requires the actual imported closure."));}
        sealed class SilentAudio:ICharacterAudioService
        {public bool IsAvailable=>false;public string Diagnostic=>"Direct particle visual probe";public ICharacterAudioPlayback PlayEvent(string path)=>throw new NotSupportedException();public ICharacterAudioPlayback PlayVoice(string key)=>throw new NotSupportedException();}
    }
}
#endif
