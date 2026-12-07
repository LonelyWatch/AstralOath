using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
namespace AstralOath.Tests
{
    public sealed class C2038AmbientTests
    {
        const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
        const string Fore="sez_gaien_m_b_idle_readyeff_f",Back="sez_gaien_m_b_idle_readyeff_b";
        [Test] public void PreparedActualBodyCreatesItsOriginalIdleEnvironment()
        {
            WithActor((type,actor,runtime,stage)=>{
                Assert.That(Body(type,actor).CurrentAnimation,Is.EqualTo("idle"));
                Assert.That(Effects(actor,Fore).Length,Is.EqualTo(1),"Original model.timeline idle creates the separate foreground idle CFX.");
            });
        }
        [Test] public void ActualTurnEntryCreatesReadyEnvironmentAndReleasesIdle()
        {
            WithActor((type,actor,runtime,stage)=>{
                type.GetMethod("SetTurnReady",Private).Invoke(actor,new object[]{true});
                Assert.That(Body(type,actor).CurrentAnimation,Is.EqualTo("b_idle_ready"));
                Assert.That(Effects(actor,Back).Length,Is.EqualTo(1),"Actual turn-ready body transition must create original rear ready layer.");
                Assert.That(Effects(actor,Fore).Length,Is.EqualTo(1),"Ready must replace rather than stack the idle foreground layer.");
                var body=Body(type,actor);Assert.That(body.Time,Is.Zero,"Creating CFX must not advance the body twice.");
            });
        }
        [Test] public void ExactReadyCompletionReplacesEnvironmentWithoutAliasingMissingClip()
        {
            WithActor((type,actor,runtime,stage)=>{
                type.GetMethod("SetTurnReady",Private).Invoke(actor,new object[]{true});
                type.GetMethod("AdvanceEditorPreview",Private).Invoke(actor,new object[]{.8661f});
                Assert.That(Body(type,actor).CurrentAnimation,Is.EqualTo("b_idle_ready"));
                // Scalar b_idle is truly absent from the original foreground source. It must
                // remain diagnosed; never satisfy this test by choosing idle or another rig.
                var diagnostics=runtime.GetProperty("EditorDiagnostics",Private).GetValue(stage)as IEnumerable;
                Assert.That(diagnostics.Cast<string>().Any(d=>d.Contains("b_idle")&&d.Contains(Fore)),Is.True,
                    "The authored delayed missing clip must remain explicitly diagnosed.");
                type.GetMethod("AdvanceEditorPreview",Private).Invoke(actor,new object[]{.0005f});
                Assert.That(Body(type,actor).CurrentAnimation,Is.EqualTo("b_idle"));
                Assert.That(Effects(actor,Back).Length,Is.EqualTo(1),"Original b_idle rear effect must replace ready at exact body completion.");
                Assert.That(Effects(actor,Fore),Is.Empty,"Do not alias the missing ready foreground b_idle or leave old idle/ready objects.");
            });
        }
        [Test] public void OrdinaryS3BodyRecoveryCreatesBattleIdleWithoutStartingReadyAgain()
        {
            WithActor((type,actor,runtime,stage)=>{
                type.GetMethod("SetTurnReady",Private).Invoke(actor,new object[]{true});
                type.GetMethod("AdvanceEditorPreview",Private).Invoke(actor,new object[]{.87f});
                type.GetMethod("PlayBattleAnimation").Invoke(actor,new object[]{"skill3_1"});
                Assert.That(Effects(actor,Back),Is.Empty,"Source skill3_1 remove must release b_idle environment.");
                type.GetMethod("PlayBattleAnimation").Invoke(actor,new object[]{"skill3_2"});
                type.GetMethod("PlayBattleIdle",Private).Invoke(actor,null);
                Assert.That(Body(type,actor).CurrentAnimation,Is.EqualTo("b_idle"));
                Assert.That(Effects(actor,Back).Length,Is.EqualTo(1),"S3 return must restore original b_idle environment.");
                Assert.That(Effects(actor,Fore),Is.Empty,"Ordinary S3 IDLE does not restart b_idle_ready.");
                type.GetMethod("DisableEditorPreview",Private).Invoke(actor,null);
                Assert.That(Effects(actor,Back),Is.Empty,"Disabling an actor releases owned ambient CFX before its body.");
            });
        }
        [Test] public void OriginalIdleLoopPersistsWithoutDuplicatingTimelineOrSurvivingStop()
        {
            WithActor((type,actor,runtime,stage)=>{
                type.GetMethod("AdvanceEditorPreview",Private).Invoke(actor,new object[]{3.2f});
                var first=Effects(actor,Fore);
                Assert.That(first.Length,Is.EqualTo(1),"Original idle CFX has ani=idle, loop=1 and no lifeTime: it remains until source remove.");
                type.GetMethod("AdvanceEditorPreview",Private).Invoke(actor,new object[]{3.2f});
                var second=Effects(actor,Fore);
                Assert.That(second.Length,Is.EqualTo(1),"Repeating body idle must not replay model.timeline start frames.");
                Assert.That(second[0],Is.SameAs(first[0]),"Body loop boundaries must preserve the same original CFX instance.");
                type.GetMethod("SetTurnReady",Private).Invoke(actor,new object[]{true});
                Assert.That(first[0]==null,Is.True,"Source ready remove releases the persistent idle object rather than parking it.");
                type.GetMethod("DisableEditorPreview",Private).Invoke(actor,null);
                type.GetMethod("AdvanceEditorPreview",Private).Invoke(actor,new object[]{3.2f});
                Assert.That(Effects(actor,Fore),Is.Empty,"A canceled delayed ready primitive cannot resurrect after disable.");
                Assert.That(Effects(actor,Back),Is.Empty);
            });
        }
        static ISkeletonPlayer Body(Type type,object actor)=>(ISkeletonPlayer)type.GetField("player",Private).GetValue(actor);
        static Transform[] Effects(object actor,string source)
        {
            var component=(Component)actor;
            return component.transform.parent.GetComponentsInChildren<Transform>(true).Where(t=>t.name==NodeLabel.Format(source)&&t.GetComponent<MeshRenderer>()&&t.gameObject.activeSelf).ToArray();
        }
        static void WithActor(Action<Type,object,Type,IDisposable> run)
        {
            var rows=JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"))["entries"].OfType<JObject>().ToArray();
            JObject Entry(string source,string kind)=>rows.Single(r=>(string)r["source"]==source&&(string)r["type"]==kind);
            T Load<T>(string address)where T:Object=>AssetDatabase.LoadAssetAtPath<T>((string)rows.Single(r=>(string)r["address"]==address)["path"]);
            JObject Read(JObject row)=>JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)row["path"]).text);
            var graphRow=Entry("stagept/c_sez_gaien_m_skill_03.stg","graph");var graphAsset=AssetDatabase.LoadAssetAtPath<TextAsset>((string)graphRow["path"]);
            var graph=JObject.Parse(graphAsset.text);
            var actorType=Type.GetType("AstralOath.Client.BattleScene.BattlePreviewActor, AstralOath.Client.BattleScene",true);
            var runtime=actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentation",true);
            var assetType=actorType.Assembly.GetType("AstralOath.Client.BattleScene.BattleSkillPresentationAsset",true);
            var assets=new Dictionary<string,object>(StringComparer.Ordinal);
            object Add(JObject row)
            {
                string source=(string)row["source"];if(assets.TryGetValue(source,out var existing))return existing;
                var item=Activator.CreateInstance(assetType);void Set(string name,object value)=>assetType.GetField(name).SetValue(item,value);
                Set("source",source);string kind=(string)row["type"];
                if(kind=="skeleton")
                {
                    var d=Read(row);Set("document",Load<TextAsset>((string)d["jsonAddress"]));
                    string atlas=(string)d["atlasAddress"];if(!string.IsNullOrEmpty(atlas))Set("atlas",Load<TextAsset>(atlas));
                    var pages=d["pages"].OfType<JObject>().ToArray();Set("pageNames",pages.Select(p=>(string)p["name"]).ToArray());
                    Set("pages",pages.Select(p=>Load<Texture2D>((string)p["address"])).ToArray());Set("scale",(float)d["scale"]);Set("premultipliedAlpha",(bool)d["premultipliedAlpha"]);
                }
                else if(kind=="texture")Set("texture",AssetDatabase.LoadAssetAtPath<Texture2D>((string)row["path"]));
                else Set("document",AssetDatabase.LoadAssetAtPath<TextAsset>((string)row["path"]));
                assets.Add(source,item);return item;
            }
            foreach(var dep in graph["assets"].OfType<JObject>())Add(rows.Single(r=>(string)r["address"]==(string)dep["address"]));
            var model=Add(Entry("model/sez_gaien_m.scsp","skeleton"));
            var array=Array.CreateInstance(assetType,assets.Count);int index=0;foreach(var value in assets.Values)array.SetValue(value,index++);
            var world=new GameObject(NodeLabel.Format("Actual c2038 ambient fixture"));world.SetActive(false);
            IDisposable stage=null;
            try
            {
                var actorRoot=new GameObject("c2038");actorRoot.transform.SetParent(world.transform,false);var actor=actorRoot.AddComponent(actorType);
                actorType.GetMethod("ConfigureOffscreenPreview",Private).Invoke(actor,new[]{model,"default","Actual original c2038","c2038"});
                actorType.GetMethod("EnableEditorPreview",Private).Invoke(actor,null);
                stage=(IDisposable)Activator.CreateInstance(runtime,world.transform,new[]{graphAsset},array,null,null,null);
                runtime.GetMethod("Prepare").Invoke(stage,new object[]{actor,(string)graph["id"]});
                run(actorType,actor,runtime,stage);
            }
            finally{stage?.Dispose();Object.DestroyImmediate(world);}
        }
    }
}