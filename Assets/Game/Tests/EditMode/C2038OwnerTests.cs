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
    public sealed class C2038OwnerTests
    {
        const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
        const string Fore="sez_gaien_m_b_idle_readyeff_f",Back="sez_gaien_m_b_idle_readyeff_b";
        [Test] public void PausedReadyDoesNotAdvanceBodyOrDelayedModelPrimitive()
        {
            WithActor((type,actor,runtime,stage)=>{
                type.GetMethod("SetTurnReady",Private).Invoke(actor,new object[]{true});
                var original=Effects(actor,Fore).Single();
                type.GetMethod("SetPaused").Invoke(actor,new object[]{true});
                type.GetMethod("AdvanceEditorPreview",Private).Invoke(actor,new object[]{1f});
                Assert.That(Body(type,actor).Time,Is.Zero);
                Assert.That(Effects(actor,Fore).Single(),Is.SameAs(original));
                var diagnostics=((IEnumerable)runtime.GetProperty("EditorDiagnostics",Private).GetValue(stage)).Cast<string>();
                Assert.That(diagnostics.Any(d=>d.Contains("b_idle")&&d.Contains(Fore)),Is.False,"Paused ready cannot emit its delayed missing-clip primitive early.");
                type.GetMethod("SetPaused").Invoke(actor,new object[]{false});
                type.GetMethod("AdvanceEditorPreview",Private).Invoke(actor,new object[]{.8661f});
                Assert.That(diagnostics.Any(d=>d.Contains("b_idle")&&d.Contains(Fore)),Is.True);
            });
        }
        [Test] public void ReenableAndRepeatedPrepareKeepOneOwnedEnvironment()
        {
            WithActor((type,actor,runtime,stage)=>{
                var graphs=(IDictionary)runtime.GetField("graphs",Private).GetValue(stage);
                string id=graphs.Keys.Cast<string>().Single();
                var owner=type.GetField("modelEffects",Private).GetValue(actor);
                for(int index=0;index<20;index++)
                {
                    type.GetMethod("DisableEditorPreview",Private).Invoke(actor,null);
                    Assert.That(Effects(actor,Fore),Is.Empty);
                    type.GetMethod("EnableEditorPreview",Private).Invoke(actor,null);
                    runtime.GetMethod("Prepare").Invoke(stage,new object[]{actor,id});
                    Assert.That(Effects(actor,Fore).Length,Is.EqualTo(1));
                    Assert.That(type.GetField("modelEffects",Private).GetValue(actor),Is.SameAs(owner));
                }
            });
        }
        [Test] public void DisablingOneActorDoesNotDisposeAnotherActorsBorrowedSourcesOrClock()
        {
            WithActor((type,actor,runtime,stage)=>{
                var assets=(IDictionary)runtime.GetField("assets",Private).GetValue(stage);
                var graphs=(IDictionary)runtime.GetField("graphs",Private).GetValue(stage);
                var first=(Component)actor;
                var secondRoot=new GameObject("Second actual c2038");secondRoot.transform.SetParent(first.transform.parent,false);
                var second=secondRoot.AddComponent(type);
                type.GetMethod("ConfigureOffscreenPreview",Private).Invoke(second,new object[]{assets["model/sez_gaien_m.scsp"],"default","Second actual original c2038","c2038"});
                type.GetMethod("EnableEditorPreview",Private).Invoke(second,null);
                runtime.GetMethod("Prepare").Invoke(stage,new object[]{second,graphs.Keys.Cast<string>().Single()});
                Assert.That(Effects(actor,Fore).Length,Is.EqualTo(2));
                type.GetMethod("DisableEditorPreview",Private).Invoke(actor,null);
                Assert.That(Effects(actor,Fore).Length,Is.EqualTo(1),"Actor ownership cannot clear a sibling using the same source cache.");
                type.GetMethod("AdvanceEditorPreview",Private).Invoke(second,new object[]{3.2f});
                Assert.That(Effects(actor,Fore).Length,Is.EqualTo(1));
                Assert.That(Body(type,second).CurrentAnimation,Is.EqualTo("idle"));
                type.GetMethod("DisableEditorPreview",Private).Invoke(second,null);
                Assert.That(Effects(actor,Fore),Is.Empty);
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