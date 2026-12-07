#if UNITY_EDITOR
using System;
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
    // Real current model/CFX consumers and source assets. Render-key contracts only;
    // the separate URP pixel probe must validate the backend comparison assumption.
    public sealed class CfxLayerSourceTests
    {
        const BindingFlags Private=BindingFlags.NonPublic|BindingFlags.Instance;
        const string Back="sez_gaien_m_b_idle_readyeff_b",Fore="sez_gaien_m_b_idle_readyeff_f";
        [Test] public void OriginalReadyRearMustHaveAKeyBeforeItsBody()
        {
            WithActor((t,a,r,s,w,g)=>{t.GetMethod("SetTurnReady",Private).Invoke(a,new object[]{true});
                // Original b_idle_ready first attaches rear artwork at0.133300006s.
                t.GetMethod("AdvanceEditorPreview",Private).Invoke(a,new object[]{.14f});
                var rear=Find(w,Back);RequireVisible(rear);
                Assert.That(KeyCompare(rear,Body(t,a)),Is.LessThan(0),"Original ready z=-1 is not the default positive global layer.");});
        }
        [Test] public void OriginalReadyForegroundRemainsAfterItsBody()
        {
            WithActor((t,a,r,s,w,g)=>{t.GetMethod("SetTurnReady",Private).Invoke(a,new object[]{true});
                Assert.That(KeyCompare(Find(w,Fore),Body(t,a)),Is.GreaterThan(0),"Original ready z=+1 remains a foreground control.");});
        }
        [Test] public void OriginalBattleIdleMinusThirtyMustHaveAKeyBeforeItsBody()
        {
            WithActor((t,a,r,s,w,g)=>{t.GetMethod("SetTurnReady",Private).Invoke(a,new object[]{true});
                t.GetMethod("AdvanceEditorPreview",Private).Invoke(a,new object[]{.87f});
                Assert.That(KeyCompare(Find(w,Back),Body(t,a)),Is.LessThan(0),"Missing invocation z must not trap primitive z=-30 in an after-body wrapper.");});
        }
        [Test] public void OriginalHazelNegativeInvocationKeepsItsWholeCrowdBeforeBody()
        {
            WithActor((t,a,r,s,w,g)=>{var before=Renderers(w).Select(x=>x.GetInstanceID()).ToHashSet();
                Effect(r,s,a,OriginalNode(g,9));Tick(r,s,.4f);var created=Renderers(w).Where(x=>!before.Contains(x.GetInstanceID())).ToArray();
                foreach(var item in created)Assert.That(IsVisible(item)||IsLogicalRig(item),Is.True,"Only verified empty rigs may be excluded from visible crowd ordering.");
                var crowd=created.Where(IsVisible).ToArray();
                Assert.That(crowd.Length,Is.GreaterThan(20),"Full visible original crowd must spawn before checking its keys.");
                foreach(var item in crowd)Assert.That(KeyCompare(item,Body(t,a)),Is.LessThan(0),"Hazel invocation z=-1 owns internal local front/back; source="+item.name);},true);
        }
        [Test] public void OriginalHazelTwoLocalMinusTwoPrecedesOneLocalMinusOne()
        {
            WithActor((t,a,r,s,w,g)=>{Effect(r,s,a,OriginalNode(g,9));Tick(r,s,.4f);
                var two=Find(w,"magicbook_fire_c_fighting_two");var one=Find(w,"magicbook_fire_c_fighting_one");
                Assert.That(IsLogicalRig(two)&&IsLogicalRig(one),Is.True,"Original one/two rigs have empty default skins and only own attach bones.");
                var twoTree=Renderers(w).Where(x=>x!=two&&x.transform.IsChildOf(two.transform)&&IsVisible(x)).ToArray();
                var oneTree=Renderers(w).Where(x=>x!=one&&x.transform.IsChildOf(one.transform)&&IsVisible(x)).ToArray();
                Assert.That(twoTree.Length,Is.GreaterThan(0),"Original two attach subtree must contain real visible descendants.");
                Assert.That(oneTree.Length,Is.GreaterThan(0),"Original one attach subtree must contain real visible descendants.");
                foreach(var child in twoTree.Concat(oneTree))RequireVisible(child);
                foreach(var rear in twoTree)foreach(var front in oneTree)
                    Assert.That(KeyCompare(rear,front),Is.LessThan(0),"The whole original two(z=-2) attach subtree precedes one(z=-1); distinct local values cannot collapse to equal global sign.");},true);
        }
        [Test] public void OriginalHazelPositiveMainlightRemainsAfterBody()
        {
            WithActor((t,a,r,s,w,g)=>{Effect(r,s,a,OriginalNode(g,11));Tick(r,s,0);
                Assert.That(KeyCompare(Find(w,"magicbook_fire_c_mainlight"),Body(t,a)),Is.GreaterThan(0));},true);
        }
        [Test] public void ExplicitGlobalMagnitudeOrdersTwoBeforeThree()
        {
            WithActor((t,a,r,s,w,g)=>{ControlDocument(r,s,new[]{3f,2f});var before=Renderers(w).Select(x=>x.GetInstanceID()).ToHashSet();
                Effect(r,s,a,ControlNode(0));Tick(r,s,0);var made=NewRenderers(w,before);
                Assert.That(made.Length,Is.EqualTo(2));Assert.That(KeyCompare(made[1],made[0]),Is.LessThan(0),"Explicit global2 precedes global3 even when global3 arrived first.");});
        }
        [Test] public void ExplicitGlobalIsIndependentOfOppositeInvocationLocalValues()
        {
            WithActor((t,a,r,s,w,g)=>{var before=Renderers(w).Select(x=>x.GetInstanceID()).ToHashSet();
                ControlDocument(r,s,new[]{1f});Effect(r,s,a,ControlNode(500));Tick(r,s,0);var first=NewRenderers(w,before).Single();before.Add(first.GetInstanceID());
                ControlDocument(r,s,new[]{2f});Effect(r,s,a,ControlNode(-500));Tick(r,s,0);var second=NewRenderers(w,before).Single();
                Assert.That(KeyCompare(first,second),Is.LessThan(0),"Global1/global2 are independent values, not local+global sums or local substitutions.");});
        }
        [Test] public void EqualExplicitGlobalAndLocalRetainsStrictSourceArrival()
        {
            WithActor((t,a,r,s,w,g)=>{ControlDocument(r,s,new[]{2f,2f});var before=Renderers(w).Select(x=>x.GetInstanceID()).ToHashSet();
                Effect(r,s,a,ControlNode(0));Tick(r,s,0);var made=NewRenderers(w,before);
                Assert.That(made.Length,Is.EqualTo(2));Assert.That(KeyCompare(made[0],made[1]),Is.LessThan(0),"An unresolved distance/material tie cannot stand in for explicit stable source arrival.");});
        }
        static JObject OriginalNode(JObject graph,int id)=>(JObject)graph["source"]["entities"].Single(n=>(int)n["guid"]==id).DeepClone();
        static JObject ControlNode(float z)=>new JObject{["etty"]="EFFECT",["source"]="sez_gaien_m_idle.cfx",["location"]=1,["z"]=z};
        static void ControlDocument(Type runtime,object stage,float[] globals)
        {
            // Controlled explicit-domain cases use the exact imported idle skeleton/clip;
            // only CFX author values change in this fixture's private cached JObject.
            var document=(JObject)runtime.GetMethod("Document",Private).Invoke(stage,new object[]{"effect/sez_gaien_m_idle.cfx"});
            var original=(JObject)document["primitive"][0].DeepClone();var parts=new JArray();
            for(int i=0;i<globals.Length;i++){var p=(JObject)original.DeepClone();p["z"]=0;p["globalZ"]=globals[i];p["lifeTime"]=1000;p["x"]=i*10;parts.Add(p);}document["primitive"]=parts;
        }
        static void Effect(Type runtime,object stage,object actor,JObject node)=>runtime.GetMethod("Effect",Private).Invoke(stage,new[]{node,actor,Array.CreateInstance(actor.GetType(),0)});
        static void Tick(Type runtime,object stage,float delta)=>runtime.GetMethod("Tick").Invoke(stage,new object[]{delta});
        static Renderer Body(Type type,object actor)=>((ISkeletonPlayer)type.GetField("player",Private).GetValue(actor)).Root.GetComponent<MeshRenderer>();
        static Renderer[] Renderers(GameObject world)=>world.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.gameObject.activeSelf).Cast<Renderer>().ToArray();
        static Renderer Find(GameObject world,string source)
        {
            string expected=NodeLabel.Format(source);var live=Renderers(world);var matches=live.Where(r=>r.name==expected).ToArray();
            Assert.That(matches.Length,Is.EqualTo(1),"Fixture must resolve exact emitted source label: "+source+" -> "+expected+"; live="+string.Join(",",live.Select(r=>r.name)));
            return matches[0];
        }
        static Renderer[] NewRenderers(GameObject world,HashSet<int> old)=>Renderers(world).Where(r=>!old.Contains(r.GetInstanceID())).OrderBy(r=>r.transform.parent.GetSiblingIndex()).ToArray();
        static bool IsVisible(Renderer renderer)=>renderer.GetComponent<MeshFilter>()?.sharedMesh?.vertexCount>0&&renderer.sharedMaterials.Length>0;
        static bool IsLogicalRig(Renderer renderer)=>renderer is MeshRenderer&&renderer.GetComponent<MeshFilter>()?.sharedMesh?.vertexCount==0&&renderer.sharedMaterials.Length==0;
        static void RequireVisible(Renderer renderer)
        {
            Assert.That(renderer.GetComponent<MeshFilter>()?.sharedMesh?.vertexCount,Is.GreaterThan(0));
            Assert.That(renderer.sharedMaterials.Length,Is.GreaterThan(0));
        }
        static int KeyCompare(Renderer left,Renderer right)
        {
            int order=SortingLayer.GetLayerValueFromID(left.sortingLayerID).CompareTo(SortingLayer.GetLayerValueFromID(right.sortingLayerID));if(order!=0)return order;
            order=left.sortingOrder.CompareTo(right.sortingOrder);if(order!=0)return order;
            Assert.That(left.sharedMaterials.Length,Is.GreaterThan(0));Assert.That(right.sharedMaterials.Length,Is.GreaterThan(0));
            return left.sharedMaterials.Min(m=>m.renderQueue).CompareTo(right.sharedMaterials.Min(m=>m.renderQueue));
        }
        static void WithActor(Action<Type,object,Type,IDisposable,GameObject,JObject> run,bool hazel=false)
        {
            string hero=hazel?"c4041":"c2038", family=hazel?"magicbook_fire_c":"sez_gaien_m";
            var rows=JObject.Parse(File.ReadAllText("Assets/Game/Modules/CharacterPresentation/Configs/ImportManifest.json"))["entries"].OfType<JObject>().ToArray();
            JObject Entry(string source,string kind)=>rows.Single(r=>(string)r["source"]==source&&(string)r["type"]==kind);
            T Load<T>(string address)where T:Object=>AssetDatabase.LoadAssetAtPath<T>((string)rows.Single(r=>(string)r["address"]==address)["path"]);
            JObject Read(JObject row)=>JObject.Parse(AssetDatabase.LoadAssetAtPath<TextAsset>((string)row["path"]).text);
            var graphRow=Entry("stagept/c_"+family+"_skill_03.stg","graph");var graphAsset=AssetDatabase.LoadAssetAtPath<TextAsset>((string)graphRow["path"]);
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
            var model=Add(Entry("model/"+family+".scsp","skeleton"));
            var array=Array.CreateInstance(assetType,assets.Count);int index=0;foreach(var value in assets.Values)array.SetValue(value,index++);
            var world=new GameObject(NodeLabel.Format("Actual c2038 ambient fixture"));world.SetActive(false);
            IDisposable stage=null;
            try
            {
                var actorRoot=new GameObject(hero);actorRoot.transform.SetParent(world.transform,false);var actor=actorRoot.AddComponent(actorType);
                actorType.GetMethod("ConfigureOffscreenPreview",Private).Invoke(actor,new[]{model,"default","Actual original "+hero,hero});
                actorType.GetMethod("EnableEditorPreview",Private).Invoke(actor,null);
                stage=(IDisposable)Activator.CreateInstance(runtime,world.transform,new[]{graphAsset},array,null,null,null);
                runtime.GetMethod("Prepare").Invoke(stage,new object[]{actor,(string)graph["id"]});
                runtime.GetField("caster",Private).SetValue(stage,actor);
                run(actorType,actor,runtime,stage,world,graph);
            }
            finally{stage?.Dispose();Object.DestroyImmediate(world);}
        }
    }
}
#endif
