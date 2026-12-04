#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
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
    public sealed class ControlRootProbe
    {
        const string ScopeHash="3de316c6fa3d5f6b63f50d0648a2f49949c86bfbf2ba3c4ad28235fefa5e405f",Roster="9068657042124066565";
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        static JObject Scope(){string p=Environment.GetEnvironmentVariable("ASTRAL_CONTROL_ROOT_SCOPE");Assert.That(Hash(p),Is.EqualTo(ScopeHash));return JObject.Parse(File.ReadAllText(p));}
        [Test] public void SevenFixedControlDefaultsUseCenteredAnchors()
        {
            var scope=Scope();int count=0;foreach(var e in scope["entries"].Where(e=>(bool)e["target"]))
            {var r=Resolve(AssetDatabase.LoadAssetAtPath<GameObject>((string)e["asset"]).transform,e);Assert.That(r.anchorMin,Is.EqualTo(Vector2.one*.5f),(string)e["key"]);Assert.That(r.anchorMax,Is.EqualTo(Vector2.one*.5f),(string)e["key"]);count++;}Assert.That(count,Is.EqualTo(7));
        }
        [Test,Timeout(300000)] public void MeasureDetachedDefaultsAllCallersAndNativeRosterClones()
        {
            var scope=Scope();string output=Environment.GetEnvironmentVariable("ASTRAL_CONTROL_ROOT_PROBE");Assert.That(System.IO.Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);Directory.CreateDirectory(output);string baseline=Environment.GetEnvironmentVariable("ASTRAL_CONTROL_ROOT_BEFORE");var previous=string.IsNullOrEmpty(baseline)?null:JObject.Parse(File.ReadAllText(baseline));if(previous!=null){var goldenSHA=Hash(baseline);Assert.That(goldenSHA=="378177e155cf5e082617a9c97d0ddd8f3f15e5aed78187c4b1f8dbbe579f150a"||goldenSHA=="5b280e603cdc29d5b767579871249f58592d88f02920e25c1cc7c2196f41b106",Is.True,"Use an actually measured original or final-adoption baseline; never waive persistent geometry.");Assert.That((bool)previous["complete"],Is.True);}
            var pins=((JObject)scope["sourceHashes"]).Properties().Select(p=>p.Name).SelectMany(p=>new[]{p,p+".meta"}).ToDictionary(p=>p,Hash);foreach(var p in ((JObject)scope["metaHashes"]).Properties())Assert.That(pins[p.Name],Is.EqualTo((string)p.Value));
            var saved=new JArray();var rows=new JArray();var live=new JArray();var frames=new JArray();var result=new JObject{["complete"]=false,["scopeSHA"]=ScopeHash,["sourceHashes"]=JObject.FromObject(pins),["savedRoots"]=saved,["callerRows"]=rows,["liveRosterRows"]=live,["frames"]=frames,["method"]="Five actual detached source rects plus65unique savedcaller roots. Real authored parent hierarchy/native layout at4viewports, HeroInventory actualFit methods. Three original hidden templates keptinactive and measured separately; their realScrollRect andFocusedRosterScroll layout+Place produce3visible clone poses. NoAPI/Audio/models/mesh/PNG. WholepageSHAs are capture provenance; everyoriginalroot GUID/path/70saved contracts independently checked."};
            try
            {
                foreach(var group in scope["entries"].GroupBy(e=>(string)e["asset"]))
                {
                    var source=AssetDatabase.LoadAssetAtPath<GameObject>(group.Key);Assert.That(source,Is.Not.Null);var entries=group.ToArray();var resolved=entries.ToDictionary(e=>(string)e["key"],e=>Resolve(source.transform,e));
                    foreach(var e in entries){var r=resolved[(string)e["key"]];AssertSaved(r,e,previous);if(previous!=null&&(bool)e["target"]&&(string)e["fileID"]==Roster){var owners=r.parent.GetComponents<RosterTemplateLayout>();Assert.That(owners.Length,Is.EqualTo(1));Assert.That(new SerializedObject(owners[0]).FindProperty("template").objectReferenceValue,Is.SameAs(r));}saved.Add(new JObject{["key"]=e["key"],["asset"]=group.Key,["target"]=e["target"],["origin"]=Origin(r),["actualRect"]=Box(r,source.transform,1),["saved"]=Saved(r),["parent"]=r.parent?Origin(r.parent):JValue.CreateNull(),["state"]=State(r)});}
                    var callers=entries.Where(e=>e["instanceChain"].Any()).ToArray();if(callers.Length==0)continue;
                    var surface=new GameObject("ControlRootProbe",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.gameObject.SetActive(false);surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.sizeDelta=new Vector2(1920,1080);GameObject instance=null;
                    try
                    {
                        instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);Silence(instance);var addresses=callers.ToDictionary(e=>(string)e["key"],e=>Address(source.transform,resolved[(string)e["key"]]));
                        foreach(var e in callers)for(var p=At(instance.transform,addresses[(string)e["key"]]).parent;p&&p!=surface;p=p.parent)p.gameObject.SetActive(true);
                        instance.SetActive(true);surface.gameObject.SetActive(true);HeroInventory hero=null;if(group.Key.EndsWith("/HeroInventory.prefab",StringComparison.Ordinal)){hero=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(hero,new object[]{instance});}
                        foreach(var ratio in scope["ratios"])
                        {
                            int width=(int)ratio[0],height=(int)ratio[1];float scale=height/1080f;surface.sizeDelta=new Vector2(width/scale,1080);surface.localScale=new Vector3(scale,scale,1);
                            if(hero!=null){typeof(HeroInventory).GetMethod("FitInventoryLayout",Hidden).Invoke(hero,new object[]{true});typeof(HeroInventory).GetMethod("FitInventoryLayout",Hidden).Invoke(hero,new object[]{false});typeof(HeroInventory).GetMethod("FitEquipmentLayout",Hidden).Invoke(hero,null);}
                            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                            foreach(var e in callers)
                            {
                                var r=(RectTransform)At(instance.transform,addresses[(string)e["key"]]);Assert.That(Origin(r),Is.EqualTo((string)e["sourceGuid"]+":"+(string)e["fileID"]));Assert.That(Path(r,instance.transform),Is.EqualTo(Relative((string)e["nodePath"])));Assert.That(r.rect.width,Is.GreaterThan(0),(string)e["key"]);Assert.That(r.rect.height,Is.GreaterThan(0),(string)e["key"]);
                                rows.Add(new JObject{["key"]=e["key"],["asset"]=group.Key,["width"]=width,["height"]=height,["target"]=e["target"],["origin"]=Origin(r),["root"]=Box(r,surface,scale),["parent"]=Box((RectTransform)r.parent,surface,scale),["saved"]=Saved(r),["state"]=State(r),["children"]=Children(r,surface,scale)});
                                if((string)e["fileID"]==Roster){Assert.That(r.gameObject.activeSelf,Is.False,"This is the original hidden template, not a live card.");MeasureRoster(instance,r,e,width,height,surface,scale,live);}
                            }
                            frames.Add(new JObject{["asset"]=group.Key,["width"]=width,["height"]=height,["window"]=Box((RectTransform)instance.transform,surface,scale),["callers"]=callers.Length});
                        }
                    }
                    finally{if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(surface.gameObject);}
                }
                Assert.That(saved.Count,Is.EqualTo(70));Assert.That(rows.Count,Is.EqualTo(260));Assert.That(live.Count,Is.EqualTo(36));foreach(var p in pins)Assert.That(Hash(p.Key),Is.EqualTo(p.Value),"Probe must not edit source: "+p.Key);result["complete"]=true;if(previous!=null){var delta=Compare(previous,result);File.WriteAllText(System.IO.Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
            }
            finally{File.WriteAllText(System.IO.Path.Combine(output,"Geometry.json"),result.ToString());}
        }
        static void MeasureRoster(GameObject host,RectTransform template,JToken entry,int width,int height,RectTransform surface,float scale,JArray rows)
        {
            var map=host.GetComponent<BindingMap>();ScrollRect scroll;
            string asset=(string)entry["asset"];
            if(asset.EndsWith("/HeroInventory.prefab",StringComparison.Ordinal))scroll=map.Require<ScrollRect>("rosterScroll");
            else if(asset.EndsWith("/ArenaTower.prefab",StringComparison.Ordinal))scroll=map.Require<GameObject>("overlay").GetComponent<BindingMap>().Require<ScrollRect>("list");
            else scroll=map.Require<ScrollRect>("roster");
            for(var p=scroll.transform;p&&p!=surface;p=p.parent)p.gameObject.SetActive(true);Assert.That(scroll.viewport.rect.width,Is.GreaterThan(0));Assert.That(scroll.viewport.rect.height,Is.GreaterThan(0));
            using var owner=new BindingScope(CancellationToken.None);var focus=FocusedRosterScroll.Bind(scroll,owner,null,_=>{});float step=focus.LayoutCards(3,((RectTransform)host.transform).rect.height);Assert.That(step,Is.GreaterThan(0));
            for(int i=0;i<3;i++)
            {
                var card=Object.Instantiate(template.gameObject,scroll.content,false);try{var rect=(RectTransform)card.transform;FocusedRosterPresentation.Place(focus,rect,i,step);card.SetActive(true);Canvas.ForceUpdateCanvases();Assert.That(rect.sizeDelta,Is.EqualTo(FocusedRosterScroll.CardSize));Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one));Assert.That(rect.anchorMax,Is.EqualTo(Vector2.one));rows.Add(new JObject{["asset"]=asset,["templateKey"]=entry["key"],["width"]=width,["height"]=height,["index"]=i,["step"]=step,["root"]=Box(rect,surface,scale),["parent"]=Box(scroll.content,surface,scale),["saved"]=Saved(rect),["state"]=State(rect),["children"]=Children(rect,surface,scale),["templateAfterNativeClone"]=Box(template,surface,scale)});}finally{Object.DestroyImmediate(card);}
            }
        }
        static RectTransform Resolve(Transform root,JToken e)
        {
            string path=Relative((string)e["nodePath"]);var found=root.GetComponentsInChildren<RectTransform>(true).Where(r=>Path(r,root)==path&&Origin(r)==(string)e["sourceGuid"]+":"+(string)e["fileID"]).ToArray();Assert.That(found.Length,Is.EqualTo(1),"Exact unique saved path+originalGUID/fileID: "+(string)e["asset"]+"|"+(string)e["key"]);return found.Single();
        }
        static void AssertSaved(RectTransform r,JToken e,JObject previous)
        {void V(Vector2 a,JToken b){Assert.That(a.x,Is.EqualTo((float)b[0]));Assert.That(a.y,Is.EqualTo((float)b[1]));}bool moved=previous!=null&&(bool)e["target"];V(r.anchorMin,moved?new JArray(.5f,.5f):e["anchorMin"]);V(r.anchorMax,moved?new JArray(.5f,.5f):e["anchorMax"]);V(r.anchoredPosition,e["anchoredPosition"]);var size=moved&&(string)e["fileID"]==Roster?previous["savedRoots"].Single(x=>(string)x["asset"]==(string)e["asset"]&&(string)x["key"]==(string)e["key"])["actualRect"]["size"]:e["sizeDelta"];V(r.sizeDelta,size);V(r.pivot,e["pivot"]);Assert.That(r.gameObject.activeSelf,Is.EqualTo((bool)e["activeSelf"]));}
        static JObject Compare(JObject a,JObject b)
        {
            float maximum=0;int vectors=0;void V(JToken x,JToken y,string p){Assert.That(x.Count(),Is.EqualTo(y.Count()));float squared=0;for(int i=0;i<x.Count();i++){float d=(float)x[i]-(float)y[i];squared+=d*d;}float delta=Mathf.Sqrt(squared);maximum=Mathf.Max(maximum,delta);vectors++;Assert.That(delta,Is.LessThanOrEqualTo(.003f),p);}void B(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"]);foreach(string s in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[s][i],y[s][i],p+"/"+s);}
            string K(JToken x)=>x["asset"]+"|"+x["key"];var old=a["savedRoots"].ToDictionary(K);foreach(var x in b["savedRoots"]){var y=old[K(x)];foreach(string f in new[]{"target","origin","parent","state"})Exact(y[f],x[f]);B(y["actualRect"],x["actualRect"],"persistent/"+K(x));foreach(string f in new[]{"position","pivot"})Exact(y["saved"][f],x["saved"][f]);if(!(bool)x["target"])Exact(y["saved"],x["saved"]);}
            void Children(JToken x,JToken y,string p){var oldKids=x.ToDictionary(v=>(string)v["path"]);Assert.That(y.Select(v=>(string)v["path"]),Is.EquivalentTo(oldKids.Keys));foreach(var n in y){var o=oldKids[(string)n["path"]];Exact(o["origin"],n["origin"]);Exact(o["state"],n["state"]);B(o["rect"],n["rect"],p+"/"+n["path"]);}}
            string C(JToken x)=>K(x)+"|"+x["width"]+"|"+x["height"];var callers=a["callerRows"].ToDictionary(C);Assert.That(b["callerRows"].Count(),Is.EqualTo(260));foreach(var x in b["callerRows"]){var y=callers[C(x)];foreach(string f in new[]{"target","origin","state"})Exact(y[f],x[f]);B(y["root"],x["root"],C(x));B(y["parent"],x["parent"],C(x)+"/parent");Children(y["children"],x["children"],C(x));}
            string L(JToken x)=>x["asset"]+"|"+x["templateKey"]+"|"+x["width"]+"|"+x["height"]+"|"+x["index"];var clones=a["liveRosterRows"].ToDictionary(L);Assert.That(b["liveRosterRows"].Count(),Is.EqualTo(36));foreach(var x in b["liveRosterRows"]){var y=clones[L(x)];Exact(y["step"],x["step"]);Exact(y["state"],x["state"]);Exact(y["saved"],x["saved"]);foreach(string f in new[]{"root","parent","templateAfterNativeClone"})B(y[f],x[f],L(x)+"/"+f);Children(y["children"],x["children"],L(x));}return new JObject{["passed"]=true,["savedRoots"]=70,["callerRows"]=260,["liveClones"]=36,["vectors"]=vectors,["maximumEuclidean"]=maximum,["tolerance"]=.003f};
        }
        static void Exact(JToken x,JToken y){Assert.That(x.Type==JTokenType.Float||x.Type==JTokenType.Integer?y.Type==JTokenType.Float||y.Type==JTokenType.Integer:x.Type==y.Type,Is.True);if(x.Type==JTokenType.Float||x.Type==JTokenType.Integer){Assert.That((float)x,Is.EqualTo((float)y));return;}if(x is JArray a){Assert.That(y.Count(),Is.EqualTo(a.Count));for(int i=0;i<a.Count;i++)Exact(a[i],y[i]);return;}if(x is JObject o){Assert.That(((JObject)y).Properties().Select(p=>p.Name),Is.EquivalentTo(o.Properties().Select(p=>p.Name)));foreach(var p in o.Properties())Exact(p.Value,y[p.Name]);return;}Assert.That(JToken.DeepEquals(x,y),Is.True);}
        static JArray Children(RectTransform r,Transform relative,float scale)=>new JArray(r.GetComponentsInChildren<RectTransform>(true).Where(x=>x!=r).Select(x=>new JObject{["path"]=Path(x,r),["origin"]=Origin(x),["rect"]=Box(x,relative,scale),["state"]=State(x)}));
        static JObject State(RectTransform r)=>new JObject{["activeSelf"]=r.gameObject.activeSelf,["activeInHierarchy"]=r.gameObject.activeInHierarchy,["buttonEnabled"]=r.GetComponent<GameButton>()?(JToken)r.GetComponent<GameButton>().enabled:JValue.CreateNull(),["interactable"]=r.GetComponent<GameButton>()?(JToken)r.GetComponent<GameButton>().interactable:JValue.CreateNull()};
        static JObject Box(RectTransform r,Transform relative,float scale){var v=new Vector3[4];r.GetWorldCorners(v);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["world"]=new JArray(v.Select(p=>new JArray(p.x,p.y,p.z))),["relative"]=new JArray(v.Select(p=>{var q=relative.InverseTransformPoint(p)*scale;return new JArray(q.x,q.y,q.z);}))};}
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y)};
        static string Origin(Object value){var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);if(original)value=original;return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+":"+id.ToString(System.Globalization.CultureInfo.InvariantCulture):"Runtime";}
        static int[] Address(Transform root,Transform value){var q=new List<int>();for(var p=value;p!=root;p=p.parent){Assert.That(p,Is.Not.Null);q.Add(p.GetSiblingIndex());}q.Reverse();return q.ToArray();}
        static Transform At(Transform root,int[] path){foreach(int n in path)root=root.GetChild(n);return root;}
        static string Relative(string p)=>p.Contains("/")?p.Substring(p.IndexOf('/')+1):"";
        static string Path(Transform t,Transform root){var q=new Stack<string>();for(;t&&t!=root;t=t.parent)q.Push(t.name);return string.Join("/",q);}
        static void Silence(GameObject root){foreach(var b in root.GetComponentsInChildren<Behaviour>(true))if(b is AudioSource||b is Animator||b is Animation||b is RawImage||(b.GetType().FullName??"").Contains("Spine"))b.enabled=false;foreach(var p in root.GetComponentsInChildren<ParticleSystem>(true)){var m=p.main;m.playOnAwake=false;p.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);}}
        static string Hash(string p){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
