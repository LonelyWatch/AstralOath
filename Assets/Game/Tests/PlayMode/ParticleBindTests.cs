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
using Object=UnityEngine.Object;

namespace AstralOath.Tests
{
    public sealed class ParticleBindTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        const string Fx="effect/chermia_skeff_bi_loop.cfx";
        const string Rig="effect/chermia_skeff_bi_loop.scsp";
        [UnityTest] public IEnumerator OriginalParticleFollowsTheActualParentAffineFrame()
        {
            WithSource((stage,parent,particles,part)=>{
                void Compare()
                {
                    Assert.That(((ISkeletonBoneMatrix)parent).TryGetBoneSkeletonMatrix("bone271",out var matrix),Is.True);
                    var expected=parent.Root.transform.localToWorldMatrix*matrix*Matrix4x4.TRS(new Vector3(0,.5f),Quaternion.identity,Vector3.one);
                    foreach(var root in EmitterRoots(particles))
                    foreach(var point in new[]{Vector3.zero,Vector3.right,Vector3.up})
                        Assert.That(Vector2.Distance(root.transform.TransformPoint(point),expected.MultiplyPoint3x4(point)),Is.LessThan(.0005f),"The original particle emitter must inherit its specific parent's bone271 frame once.");
                }
                Compare();stage.Tick(.2f);Compare();
            });
            yield return null;
        }
        [UnityTest] public IEnumerator StopReleasesOriginalAttachedParticlesWithTheParent()
        {
            WithSource((stage,parent,particles,part)=>{
                typeof(CharacterEffectStage).GetMethod("Remove",Private).Invoke(stage,new object[]{"original-particle"});
                var live=(List<CharacterParticlePreview>)typeof(CharacterEffectStage).GetField("particles",Private).GetValue(stage);
                Assert.That(live,Is.Empty,"A named CFX STOP must release the attached emitters, not leave actor-origin particles running.");
            });
            yield return null;
        }
        static GameObject[] EmitterRoots(CharacterParticlePreview particle)
        {
            var values=(IEnumerable)typeof(CharacterParticlePreview).GetField("emitters",Private).GetValue(particle);
            var list=new List<GameObject>();foreach(var value in values)list.Add((GameObject)value.GetType().GetField("root").GetValue(value));
            Assert.That(list.Count,Is.EqualTo(2),"The actual original particle document has two supported emitters.");return list.ToArray();
        }
        static void WithSource(Action<CharacterEffectStage,ISkeletonPlayer,CharacterParticlePreview,JObject> run)
        {
            var manifest=JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"));
            var rows=manifest["entries"].OfType<JObject>().ToArray();
            JObject Entry(string source,string kind)=>rows.Single(r=>(string)r["source"]==source&&(string)r["type"]==kind);
            T Load<T>(string address)where T:Object=>AssetDatabase.LoadAssetAtPath<T>((string)rows.Single(r=>(string)r["address"]==address)["path"]);
            JObject Doc(JObject entry)=>JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)entry["path"]).text);
            var descriptor=Doc(Entry(Rig,"skeleton"));
            var texturePages=descriptor["pages"].OfType<JObject>().ToDictionary(p=>(string)p["name"],p=>Load<Texture2D>((string)p["address"]));
            var source=new SkeletonPlayerSource(Load<TextAsset>((string)descriptor["jsonAddress"]).text,Load<TextAsset>((string)descriptor["atlasAddress"]).text,texturePages,(bool)descriptor["premultipliedAlpha"],(float)descriptor["scale"]);
            var cfx=Doc(Entry(Fx,"effect"));Assert.That(cfx["primitive"],Has.Count.EqualTo(2));
            var part=(JObject)cfx["primitive"][1];Assert.That((string)part["attach"],Is.EqualTo("chermia_skeff_bi_loop/bone271"));
            var particleRow=Entry("effect/"+part["source"]+".particle","particle");
            var world=new GameObject("OriginalParticleFixture");world.SetActive(false);
            try
            {
                var camera=world.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=5;
                using var caster=new SkeletonPlayerFactory().Create(source,world.transform);
                caster.Root.transform.position=new Vector3(-3,1);caster.Root.transform.localScale=Vector3.one*.6f;
                using var lifetime=new BindingScope(default);using var services=new ServiceRegistry(default);
                services.AddBorrowed<IAssetService>(new NoAssets());
                var context=new CharacterLabLaunchContext(services,lifetime,world.transform,world.transform,camera,new SkeletonPlayerFactory(),new NoAudio());
                using var stage=new CharacterEffectStage(context,lifetime,caster,"source-particle-binding",true,_=>{},null);
                ((Dictionary<string,SkeletonPlayerSource>)typeof(CharacterEffectStage).GetField("skeletons",Private).GetValue(stage)).Add(Rig,source);
                var docs=(Dictionary<string,JObject>)typeof(CharacterEffectStage).GetField("documents",Private).GetValue(stage);
                docs.Add(Fx,cfx);docs.Add((string)particleRow["source"],Doc(particleRow));
                var textures=(Dictionary<string,Texture2D>)typeof(CharacterEffectStage).GetField("textures",Private).GetValue(stage);
                foreach(string address in particleRow["dependencies"].Values<string>())
                    textures.Add((string)rows.Single(r=>(string)r["address"]==address)["source"],Load<Texture2D>(address));
                stage.Effect(new JObject{["source"]=Fx,["location"]=1,["id"]="original-particle",["scale"]=1.25f});stage.Tick(0);
                var active=(Dictionary<ISkeletonPlayer,float>)typeof(CharacterEffectStage).GetField("active",Private).GetValue(stage);
                var particles=(List<CharacterParticlePreview>)typeof(CharacterEffectStage).GetField("particles",Private).GetValue(stage);
                Assert.That(active.Count,Is.EqualTo(1));Assert.That(particles.Count,Is.EqualTo(1));
                run(stage,active.Keys.Single(),particles.Single(),part);
            }
            finally{Object.Destroy(world);}
        }
        sealed class NoAssets:IAssetService
        {
            public Task<T> LoadAsync<T>(string a,BindingScope s)where T:Object=>Task.FromException<T>(new InvalidOperationException("Exact original inputs injected."));
        }
        sealed class NoAudio:ICharacterAudioService
        {
            public bool IsAvailable=>false;public string Diagnostic=>"Geometry-only source fixture";
            public ICharacterAudioPlayback PlayEvent(string p)=>throw new NotSupportedException();public ICharacterAudioPlayback PlayVoice(string p)=>throw new NotSupportedException();
        }
    }
}
