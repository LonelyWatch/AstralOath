#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;
namespace AstralOath.Client.Tests
{
    public sealed class BagChromeProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        sealed class Entry{internal string Id,Role,Path;internal bool Candidate;internal int[] Address;internal RectTransform Source;}
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>x.Contains(".element.")?"火焰属性":x.Contains(".role.")?"骑士":x.Contains(".zodiac.")?"天秤座":x.StartsWith("summon.reveal.")?"只测节点的英雄介绍":"选择英雄";
        }
        [Test]public void Saved26BagChromeRolesHaveStandardAxes()
        {foreach(var e in Resolve(AssetDatabase.LoadAssetAtPath<GameObject>(Page),ReadScope()).Where(e=>e.Candidate))Assert.That(Axis(e.Source.anchorMin.x,e.Source.anchorMax.x)&&Axis(e.Source.anchorMin.y,e.Source.anchorMax.y),Is.True,e.Id+" "+e.Path);}
        static JObject ReadScope()=>JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_BAG_CHROME_SCOPE")));
        [Test]public void MeasureActualFiveCategoryAndEmptyChromeStatesThroughResize()
        {
            string scopeFile=Environment.GetEnvironmentVariable("ASTRAL_BAG_CHROME_SCOPE").Replace('\\','/'),output=Environment.GetEnvironmentVariable("ASTRAL_BAG_CHROME_PROBE");Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=ReadScope();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(source,scope);Assert.That(entries.Length,Is.EqualTo(37));
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopeFile]=Hash(scopeFile)};Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));
            var surface=new GameObject("BagChromeProbe",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.gameObject.SetActive(false);
            var art=ScriptableObject.CreateInstance<HomeHeroArt>();art.heroes=Array.Empty<HomeHeroArt.Hero>();GameObject instance=null;var rows=new JArray();var frames=new JArray();var zeroDiagnostics=new JArray();var parentDrifts=new JArray();var stable=new Dictionary<string,Vector2>();
            try
            {
                surface.sizeDelta=new Vector2(1920,1080);instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);
                foreach(var b in instance.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                foreach(var p in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=p.main;main.playOnAwake=false;}
                var view=new HeroInventory();Invoke(typeof(UIBaseView),view,"Attach",instance);var map=instance.GetComponent<BindingMap>();map.Require<GameObject>("bag").SetActive(true);map.Require<GameObject>("roster").SetActive(false);
                var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                var binder=new HeroInventoryBinder(view, art, imageArt,new Labels(),null,null);
                typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));Set(binder,"growthBag",map.Require<BindingMap>("bagGrowth"));Set(binder,"classFilter","all");typeof(HeroInventoryBinder).GetProperty("Scroll",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(binder,map.Require<ScrollRect>("bagScroll"));var tab=typeof(HeroInventoryBinder).GetNestedType("Tab",BindingFlags.NonPublic);Assert.That(tab,Is.Not.Null);surface.gameObject.SetActive(true);
                foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
                {
                    float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",false);Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");
                    var modes=new[]{"Heroes","Equipment","Artifacts","Materials","Tools","HeroesAgain"};
                    for(int stage=0;stage<modes.Length;stage++)
                    {
                        string category=stage==5?"Heroes":modes[stage];Set(binder,"tab",Enum.Parse(tab,category));Invoke(typeof(HeroInventoryBinder),binder,"Refresh",false,false);LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                        var categories=new JArray();foreach(string key in new[]{"heroes","equipment","artifacts","materials","tools"}){var active=map.Require<Image>("tabActive_"+key);categories.Add(new JObject{["key"]=key,["active"]=active.gameObject.activeInHierarchy,["rect"]=Measure(active.rectTransform,surface,viewport)});}frames.Add(new JObject{["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["categories"]=categories,["emptyEquipment"]=map.Require<GameObject>("emptyEquipmentChrome").activeInHierarchy,["emptyArtifact"]=map.Require<GameObject>("emptyArtifactChrome").activeInHierarchy});
                        foreach(var e in entries)
                        {
                            var rt=(RectTransform)At(instance.transform,e.Address);var parent=(RectTransform)rt.parent;Assert.That(rt.name,Is.EqualTo(e.Source.name));Assert.That(rt.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(e.Source.GetComponents<Component>().Select(c=>c.GetType())));
                            if(rt.rect.width<=0||rt.rect.height<=0||parent.rect.width<=0||parent.rect.height<=0)zeroDiagnostics.Add(new JObject{["id"]=e.Id,["path"]=e.Path,["mode"]=modes[stage],["actual"]=new JArray(rt.rect.width,rt.rect.height),["parent"]=new JArray(parent.rect.width,parent.rect.height)});
                            if(e.Candidate){if(stable.TryGetValue(e.Id,out var previous)&&!parent.rect.size.Equals(previous))parentDrifts.Add(new JObject{["id"]=e.Id,["path"]=e.Path,["first"]=new JArray(previous.x,previous.y),["actual"]=new JArray(parent.rect.width,parent.rect.height),["distance"]=Vector2.Distance(parent.rect.size,previous)});else if(!stable.ContainsKey(e.Id))stable.Add(e.Id,parent.rect.size);}
                            rows.Add(new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(rt,surface,viewport),["parent"]=Measure(parent,surface,viewport),["actualAnchors"]=Saved(rt),["state"]=State(rt)});
                        }
                    }
                }
                Assert.That(rows.Count,Is.EqualTo(888));
            }
            finally{if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(art);Object.DestroyImmediate(surface.gameObject);}
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));Directory.CreateDirectory(output);var data=new JObject{["status"]="CapturedActualHeroBinderCategoryChromeAndEmptyStates",["sourceHashes"]=pins,["rows"]=rows,["frames"]=frames,["zeroDiagnostics"]=zeroDiagnostics,["parentDrifts"]=parentDrifts,["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["sourceReference"]=Reference(e.Source),["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)})),["scope"]="26own fixedchrome candidates(including2measured-deferred-info upgrade)+11trueparent boundaries. Original pure HeroInventoryBinder.Refresh/PaintGrowthTabVisibility over5tabs+heroesrepeat at4viewports. No SelectTab/Load/actualArtifactBrowserBinds/network/card population/model/audio/font mesh/PNG. Source emptyChrome info2 and distinct ArtifactBrowser.Detail binding not conflated."};File.WriteAllText(Path.Combine(output,"Geometry.json"),data.ToString());
            Assert.That(zeroDiagnostics.Count,Is.EqualTo(0));foreach(var drift in parentDrifts)Assert.That(drift["distance"].Value<float>(),Is.LessThanOrEqualTo(.003f),(string)drift["path"]);foreach(var frame in frames){string category=(string)frame["mode"];if(category=="HeroesAgain")category="Heroes";Assert.That(frame["categories"].Count(c=>c["active"].Value<bool>()),Is.EqualTo(1));Assert.That((string)frame["categories"].Single(c=>c["active"].Value<bool>())["key"],Is.EqualTo(category.ToLowerInvariant()));Assert.That(frame["emptyEquipment"].Value<bool>(),Is.EqualTo(category=="Equipment"));Assert.That(frame["emptyArtifact"].Value<bool>(),Is.EqualTo(category=="Artifacts"));}
            string baseline=Environment.GetEnvironmentVariable("ASTRAL_BAG_CHROME_BEFORE");if(!string.IsNullOrEmpty(baseline)){var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),data);delta["beforeSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Page);var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());var own=((JArray)scope["candidates"]).Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=id,Candidate=x["candidate"].Value<bool>()||(string)x["role"]=="DeferredEmptyArtifactInfoBoundary",Role=(string)x["role"],Path=(string)x["path"],Source=found[0],Address=Address(source.transform,found[0])};}).ToList();Assert.That(own.Count,Is.EqualTo(26));Assert.That(own.Count(e=>e.Candidate),Is.EqualTo(26));var seen=new HashSet<RectTransform>(own.Select(e=>e.Source));foreach(var e in own.ToArray()){var rt=(RectTransform)e.Source.parent;if(seen.Add(rt)){var address=Address(source.transform,rt);own.Add(new Entry{Id="Parent:"+string.Join("/",address),Candidate=false,Role="ParentBoundary",Path="Parent:"+rt.name,Source=rt,Address=address});}}return own.ToArray();
        }
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;
            var upgraded=new HashSet<string>(new[]{"7428376964140662946","8571513324868569249"});var oldFlags=((JArray)a["savedSources"]).ToDictionary(x=>(string)x["id"],x=>x["candidate"].Value<bool>());Assert.That(oldFlags.Count(x=>x.Value),Is.EqualTo(24));Assert.That(((JArray)b["savedSources"]).Count(x=>x["candidate"].Value<bool>()),Is.EqualTo(26));foreach(var e in b["savedSources"]){string id=(string)e["id"];Assert.That(e["candidate"].Value<bool>(),Is.EqualTo(oldFlags[id]||upgraded.Contains(id)),"Only2explicitlymeasured deferred nodes may join24");if(upgraded.Contains(id)){Assert.That(oldFlags[id],Is.False);Assert.That((string)e["role"],Is.EqualTo("DeferredEmptyArtifactInfoBoundary"));}}foreach(var e in a["rows"].Where(x=>upgraded.Contains((string)x["id"]))){Assert.That(e["parent"]["size"][0].Value<float>(),Is.EqualTo(598.5f));Assert.That(e["parent"]["size"][1].Value<float>(),Is.EqualTo(867f));}

            void Exact(JToken x,JToken y,string p){Assert.That(x==null,Is.EqualTo(y==null),p);if(x==null)return;if(x.Type==JTokenType.Float||x.Type==JTokenType.Integer){Assert.That(y.Value<float>(),Is.EqualTo(x.Value<float>()),p);return;}if(x is JObject o){Assert.That(((JObject)y).Properties().Select(v=>v.Name),Is.EquivalentTo(o.Properties().Select(v=>v.Name)));foreach(var v in o.Properties())Exact(v.Value,y[v.Name],p+"/"+v.Name);return;}if(x is JArray r){Assert.That(y.Count(),Is.EqualTo(r.Count));for(int i=0;i<r.Count;i++)Exact(r[i],y[i],p+"/"+i);return;}Assert.That(JToken.DeepEquals(x,y),Is.True,p);}
            void V(JToken x,JToken y,string p){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void Box(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"],p+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];var old=((JArray)a["rows"]).ToDictionary(Key);var current=((JArray)b["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(old.Keys));Assert.That(current.Count,Is.EqualTo(888));
            foreach(var p in old){var x=p.Value;var y=current[p.Key];Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"/parent");Exact(x["state"],y["state"],p.Key+"/state");var rt=y["actualAnchors"];if(y["candidate"].Value<bool>())Assert.That(Axis(rt["min"][0].Value<float>(),rt["max"][0].Value<float>())&&Axis(rt["min"][1].Value<float>(),rt["max"][1].Value<float>()),Is.True,p.Key);}
            var priorFrames=((JArray)a["frames"]).ToDictionary(x=>x["mode"]+":"+x["width"]+":"+x["height"]);foreach(var f in b["frames"]){var prior=priorFrames[f["mode"]+":"+f["width"]+":"+f["height"]];Exact(prior["emptyEquipment"],f["emptyEquipment"],"EmptyEquipment");Exact(prior["emptyArtifact"],f["emptyArtifact"],"EmptyArtifact");for(int i=0;i<5;i++){Exact(prior["categories"][i]["key"],f["categories"][i]["key"],"CategoryKey");Exact(prior["categories"][i]["active"],f["categories"][i]["active"],"CategoryActive");Box(prior["categories"][i]["rect"],f["categories"][i]["rect"],"CategoryRect");}}
            var saved=((JArray)a["savedSources"]).ToDictionary(x=>(string)x["id"]);foreach(var x in b["savedSources"]){var prior=saved[(string)x["id"]];foreach(string f in new[]{"sourceReference","state","parent"})Exact(prior[f],x[f],"Saved/"+f);foreach(string f in x["candidate"].Value<bool>()?new[]{"pivot","scale","rotation"}:new[]{"min","max","position","size","pivot","scale","rotation"})Exact(prior["rect"][f],x["rect"][f],"Saved/"+f);}
            foreach(var pin in ((JObject)a["sourceHashes"]).Properties())if(pin.Name!=Page)Exact(pin.Value,b["sourceHashes"][pin.Name],"Pin");return new JObject{["passed"]=true,["rows"]=888,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f};
        }
        static JObject State(RectTransform r)
        {
            var j=new JObject{["activeSelf"]=r.gameObject.activeSelf,["activeInHierarchy"]=r.gameObject.activeInHierarchy};var button=r.GetComponent<GameButton>();var image=r.GetComponent<Image>();var text=r.GetComponent<GameText>();
            if(button)j["button"]=new JObject{["enabled"]=button.enabled,["interactable"]=button.interactable,["raycast"]=button.targetGraphic&&button.targetGraphic.raycastTarget};
            if(image)j["image"]=new JObject{["enabled"]=image.enabled,["sprite"]=Reference(image.sprite),["color"]=new JArray(image.color.r,image.color.g,image.color.b,image.color.a),["type"]=image.type.ToString(),["aspect"]=image.preserveAspect};
            if(text)j["text"]=new JObject{["value"]=text.text==null?JValue.CreateNull():new JValue(text.text),["font"]=Reference(text.font),["material"]=Reference(text.fontSharedMaterial),["size"]=text.fontSize,["style"]=text.fontStyle.ToString(),["color"]=new JArray(text.color.r,text.color.g,text.color.b,text.color.a)};return j;
        }
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};
        static JObject Measure(RectTransform r,Transform surface,Vector2Int viewport){var c=new Vector3[4];r.GetWorldCorners(c);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["world"]=new JArray(c.Select(p=>new JArray(p.x+viewport.x*.5f,p.y+viewport.y*.5f,p.z))),["relative"]=new JArray(c.Select(p=>{var v=surface.InverseTransformPoint(p);return new JArray(v.x,v.y,v.z);} ))};}
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string Reference(Object value)=>!value?"null":AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+":"+id:value.GetType().Name+":"+value.name;
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static void Set(object o,string field,object value){var f=o.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic);Assert.That(f,Is.Not.Null,field);f.SetValue(o,value);}
        static object Invoke(Type type,object target,string method,params object[] args){var m=type.GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);Assert.That(m,Is.Not.Null,method);return m.Invoke(target,args);}
        static string Hash(string p){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
