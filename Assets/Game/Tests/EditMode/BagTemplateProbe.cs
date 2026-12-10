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
    public sealed class BagTemplateProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        sealed class Entry{internal string Id,Role,Path;internal bool Candidate;internal int[] Address;internal RectTransform Source;}
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>x.Contains(".element.")?"火焰属性":x.Contains(".role.")?"骑士":x.Contains(".zodiac.")?"天秤座":x.StartsWith("summon.reveal.")?"只测节点的英雄介绍":"选择英雄";
        }
        [Test]public void Saved32BagTemplateRolesHaveStandardAxes()
        {foreach(var e in Resolve(AssetDatabase.LoadAssetAtPath<GameObject>(Page),ReadScope()).Where(e=>e.Candidate))Assert.That(Axis(e.Source.anchorMin.x,e.Source.anchorMax.x)&&Axis(e.Source.anchorMin.y,e.Source.anchorMax.y),Is.True,e.Id+" "+e.Path);}
        static JObject ReadScope()=>JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_BAG_TEMPLATE_SCOPE")));
        [Test]public void MeasureActualBagRowsAndRarityWritersThroughResize()
        {
            string scopeFile=Environment.GetEnvironmentVariable("ASTRAL_BAG_TEMPLATE_SCOPE").Replace('\\','/'),output=Environment.GetEnvironmentVariable("ASTRAL_BAG_TEMPLATE_PROBE");Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=ReadScope();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var template=source.GetComponent<BindingMap>().Require<GameObject>("bagRow");var entries=Resolve(source,scope);Assert.That(entries.Length,Is.EqualTo(274));var sourceMaps=Maps(template.transform);var allowedZeroes=AllowedZeroSources(template);
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopeFile]=Hash(scopeFile)};Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));foreach(string dependency in new[]{"EquipmentSlot","EquipmentItemCard","NotificationBadge","PlayerAvatar"})foreach(string extension in new[]{".prefab",".prefab.meta"}){string file="Assets/Game/Common/Res/Prefab/"+dependency+extension;pins[file]=Hash(file);}
            var surface=new GameObject("BagTemplateProbe",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.gameObject.SetActive(false);
            var art=ScriptableObject.CreateInstance<HomeHeroArt>();GameObject instance=null;var rows=new JArray();var frames=new JArray();var zeroDiagnostics=new JArray();var stable=new Dictionary<string,Vector2>();
            try
            {
                surface.sizeDelta=new Vector2(1920,1080);instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);
                foreach(var b in instance.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                foreach(var p in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=p.main;main.playOnAwake=false;}
                var view=new HeroInventory();Invoke(typeof(UIBaseView),view,"Attach",instance);var map=instance.GetComponent<BindingMap>();map.Require<GameObject>("bag").SetActive(true);map.Require<GameObject>("roster").SetActive(false);
                var cardArt=map.Require<GameObject>("rosterRow").GetComponent<BindingMap>();art.star=cardArt.Require<Image>("baseStar").sprite;art.awakenedStar=cardArt.Require<Image>("awakenedStar").sprite;Assert.That(art.star&&art.awakenedStar,Is.True);
                art.heroes=new[]{new HomeHeroArt.Hero{id="c1001",name="BagNodeProbe",element=art.star,role=art.star}};
                var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                var binder=new HeroInventoryBinder(view, art, imageArt,new Labels(),null,null);
                typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));var scroll=map.Require<ScrollRect>("bagScroll");typeof(HeroInventoryBinder).GetProperty("Scroll",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(binder,scroll);
                surface.gameObject.SetActive(true);var item=new HeroInventoryItem{instanceId="BagNodeProbe",templateId="c1001"};Set(binder,"visible",new[]{item});
                foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
                {
                    float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",false);Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");
                    var modes=new[]{"Three","AwakenedSix","MaximumSix","EmptyArtifact","ThreeAgain"};
                    for(int stage=0;stage<modes.Length;stage++)
                    {
                        item.stars=stage==1||stage==2?6:3;item.awakenings=stage==1?3:stage==2?6:0;item.level=stage==2?60:stage==1?35:1;
                        Invoke(typeof(HeroInventoryBinder),binder,"ResizeGridContent");scroll.content.anchoredPosition=Vector2.zero;Invoke(typeof(HeroInventoryBinder),binder,"ShowCards");
                        var cards=(System.Collections.IList)typeof(HeroInventoryBinder).GetField("bagCards",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(binder);Assert.That(cards.Count,Is.EqualTo(1));var card=cards[0];var row=(RectTransform)card.GetType().GetField("Root",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(card);
                        Invoke(card.GetType(),card,"DisplayArtifact",(art.star,17,stage==3?0:stage==1||stage==2?5:3,stage==1));
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();Assert.That(row.rect.width,Is.EqualTo(1680f));Assert.That(row.rect.height,Is.EqualTo(217.5f));Assert.That(row.gameObject.activeInHierarchy,Is.True);
                        Exact(sourceMaps,Maps(row),"RuntimeBindingMaps");frames.Add(new JObject{["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["row"]=Measure(row,surface,viewport),["content"]=Measure(scroll.content,surface,viewport),["scroll"]=Measure((RectTransform)scroll.transform,surface,viewport),["maps"]=Maps(row),["heroStars"]=new JArray(Enumerable.Range(0,6).Select(i=>row.GetComponent<BindingMap>().Require<Image>("star"+i).enabled)),["artifactStars"]=new JArray(Enumerable.Range(0,5).Select(i=>row.GetComponent<BindingMap>().Require<Image>("bagArtifactStar"+i).enabled)),["maximumLevel"]=row.GetComponent<BindingMap>().Require<GameText>("bagLevel").text == "M"});
                        foreach(var e in entries)
                        {
                            var rt=(RectTransform)At(row,e.Address);var parent=(RectTransform)rt.parent;Assert.That(rt.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(e.Source.GetComponents<Component>().Select(c=>c.GetType())));
                            if(rt.rect.width<=0||rt.rect.height<=0||parent.rect.width<=0||parent.rect.height<=0)zeroDiagnostics.Add(new JObject{["id"]=e.Id,["path"]=e.Path,["candidate"]=e.Candidate,["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["sourceReference"]=Reference(e.Source),["sourceName"]=e.Source.name,["sourcePath"]=Names(e.Source),["sourceParentReference"]=Reference(e.Source.parent),["sourceRect"]=Saved(e.Source),["sourceActualSize"]=new JArray(e.Source.rect.width,e.Source.rect.height),["sourceState"]=State(e.Source),["sourceDrivers"]=Drivers(e.Source),["cloneName"]=rt.name,["clonePath"]=Names(rt),["cloneRect"]=Saved(rt),["cloneActualSize"]=new JArray(rt.rect.width,rt.rect.height),["cloneState"]=State(rt),["cloneDrivers"]=Drivers(rt),["parentRect"]=Saved(parent),["parentActualSize"]=new JArray(parent.rect.width,parent.rect.height),["parentState"]=State(parent),["parentDrivers"]=Drivers(parent)});
                            if(e.Candidate){if(stable.TryGetValue(e.Id,out var previous))Assert.That(Vector2.Distance(parent.rect.size,previous),Is.LessThanOrEqualTo(.003f),e.Path);else stable.Add(e.Id,parent.rect.size);}
                            rows.Add(new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(rt,surface,viewport),["parent"]=Measure(parent,surface,viewport),["actualAnchors"]=Saved(rt),["state"]=State(rt)});
                        }
                    }
                }
                Assert.That(rows.Count,Is.EqualTo(entries.Length*20));
            }
            finally{if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(art);Object.DestroyImmediate(surface.gameObject);}
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));Directory.CreateDirectory(output);var data=new JObject{["status"]="CapturedActualBagCardDisplayAndRarityWriters",["sourceHashes"]=pins,["rows"]=rows,["frames"]=frames,["zeroDiagnostics"]=zeroDiagnostics,["allowedZeroSources"]=allowedZeroes,["sourceMaps"]=sourceMaps,["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["sourceReference"]=Reference(e.Source),["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)})),["scope"]="Actual ShowCards and ResizeGridContent,Card.Display and DisplayArtifact on one real BagScroll row.4resize surfaces and5star/max/empty/repeated states.32own targets+12own boundaries+all nested owner rects; no Open/API/audio/model/font mesh/PNG."};File.WriteAllText(Path.Combine(output,"Geometry.json"),data.ToString());
            ValidateZeroes(zeroDiagnostics,allowedZeroes);
            string baseline=Environment.GetEnvironmentVariable("ASTRAL_BAG_TEMPLATE_BEFORE");if(!string.IsNullOrEmpty(baseline)){var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),data);delta["beforeSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Page);var template=source.GetComponent<BindingMap>().Require<GameObject>("bagRow");var by=template.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());var own=((JArray)scope["candidates"]).Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=id,Candidate=x["candidate"].Value<bool>(),Role=(string)x["role"],Path=(string)x["path"],Source=found[0],Address=Address(template.transform,found[0])};}).ToList();Assert.That(own.Count,Is.EqualTo(44));Assert.That(own.Count(e=>e.Candidate),Is.EqualTo(32));var seen=new HashSet<RectTransform>(own.Select(e=>e.Source));foreach(var rt in template.GetComponentsInChildren<RectTransform>(true))if(seen.Add(rt)){var address=Address(template.transform,rt);own.Add(new Entry{Id="Nested:"+string.Join("/",address),Candidate=false,Role="NestedOwnerBoundary",Path="BagRow/"+string.Join("/",address),Source=rt,Address=address});}return own.ToArray();
        }
        [Test]public void HiddenForeignZeroGuardRejectsVisibleOwnedAndWrongOwner()
        {
            string file=Environment.GetEnvironmentVariable("ASTRAL_BAG_TEMPLATE_DIAGNOSTICS");Assert.That(Hash(file),Is.EqualTo("f1219c2a2bbefb345867a824e11f50d5065ac3ba13ff1af84d5c25058ef1a76c"));var data=JObject.Parse(File.ReadAllText(file));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var proof=AllowedZeroSources(source.GetComponent<BindingMap>().Require<GameObject>("bagRow"));var original=(JArray)data["zeroDiagnostics"];ValidateZeroes(original,proof);
            void Reject(Action<JObject> change){var clone=(JArray)original.DeepClone();change((JObject)clone[0]);Assert.Throws<AssertionException>(()=>ValidateZeroes(clone,proof));}
            Reject(x=>x["candidate"]=true);Reject(x=>x["cloneState"]["activeInHierarchy"]=true);Reject(x=>x["cloneState"]["activeSelf"]=true);Reject(x=>x["id"]="Nested:23/3");Reject(x=>x["sourceReference"]="5df659e978850ac4abd5aaa2b21c121a:6077695888986031472");Reject(x=>x["cloneDrivers"][3]["placement"]=2);
        }
        static JObject AllowedZeroSources(GameObject template)
        {
            var proof=new JObject();var map=template.GetComponent<BindingMap>();string commonGuid=AssetDatabase.AssetPathToGUID("Assets/Game/Common/Res/Prefab/NotificationBadge.prefab");Assert.That(commonGuid,Is.EqualTo("fc3dae0edbad437d8f6855644e86ec78"));
            foreach(string key in Enumerable.Range(0,6).Select(i=>"emptyGear"+i).Concat(new[]{"emptyExclusive"}))
            {
                var slot=map.Require<Image>(key).GetComponentInParent<BindingMap>(true);var badge=slot.Require<BindingMap>("badge");var root=(RectTransform)badge.transform;var group=badge.Require<RectTransform>("sourceGroup");var authored=root.GetComponent<AuthoredHeightLayout>();var owner=root.GetComponent<OwnedBadgeLayout>();Assert.That(authored&&owner,Is.True,key);Assert.That(authored.AuthoredHeight,Is.EqualTo(45f));Assert.That(new SerializedObject(authored).FindProperty("content").objectReferenceValue,Is.EqualTo(group));Assert.That(new SerializedObject(owner).FindProperty("placement").intValue,Is.EqualTo(1));Assert.That(root.gameObject.activeSelf,Is.False,key);Assert.That(group.gameObject.activeSelf,Is.True);Assert.That(root.gameObject.activeInHierarchy||group.gameObject.activeInHierarchy,Is.False);Assert.That(group.rect.size,Is.EqualTo(new Vector2(66,45)));Assert.That(group.localScale,Is.EqualTo(new Vector3(0,0,1)));
                void Add(RectTransform r,string role,string originalId)
                {
                    var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);Assert.That(original,Is.Not.Null,key+" original provenance");Assert.That(Reference(original),Is.EqualTo(commonGuid+":"+originalId));string id="Nested:"+string.Join("/",Address(template.transform,r));Assert.That(proof[id],Is.Null);
                    proof[id]=new JObject{["binding"]=key,["role"]=role,["sourceReference"]=Reference(r),["originalReference"]=Reference(original),["sourceState"]=State(r),["sourceDrivers"]=Drivers(r),["sourceRect"]=Saved(r),["sourceParentReference"]=Reference(r.parent)};
                }
                Add(root,"BadgeRoot","594511391337610330");Add(group,"SourceGroup","6896202649764892646");
            }
            Assert.That(proof.Count,Is.EqualTo(14));return proof;
        }
        static void ValidateZeroes(JArray zeroes,JObject proof)
        {
            Assert.That(zeroes.Count,Is.EqualTo(280));var counts=new Dictionary<string,int>();foreach(var d in zeroes)
            {
                string id=(string)d["id"];Assert.That(d["candidate"].Value<bool>(),Is.False,id);var expected=proof[id];Assert.That(expected,Is.Not.Null,id+" unknown zero owner");counts[id]=counts.TryGetValue(id,out int n)?n+1:1;foreach(string field in new[]{"sourceReference","sourceState","sourceDrivers","sourceRect","sourceParentReference"})Exact(expected[field],d[field],id+"/"+field);Exact(d["sourceState"],d["cloneState"],id+" inactive source/clone");Exact(d["sourceDrivers"],d["cloneDrivers"],id+" native drivers");Assert.That(d["cloneState"]["activeInHierarchy"].Value<bool>(),Is.False,id);
                void Pair(JToken values,float x,float y){Assert.That(values[0].Value<float>(),Is.EqualTo(x),id);Assert.That(values[1].Value<float>(),Is.EqualTo(y),id);}
                var rect=d["cloneRect"];Pair(rect["position"],0,0);Pair(d["sourceActualSize"],d["sourceRect"]["size"][0].Value<float>(),d["sourceRect"]["size"][1].Value<float>());
                if((string)expected["role"]=="BadgeRoot")
                {Pair(d["cloneActualSize"],0,0);Pair(rect["min"],0,0);Pair(rect["max"],0,0);Pair(rect["size"],0,0);Pair(rect["scale"],1,1);Assert.That(d["parentActualSize"][0].Value<float>(),Is.GreaterThan(0),id);Assert.That(d["parentActualSize"][1].Value<float>(),Is.GreaterThan(0),id);}
                else
                {Assert.That((string)expected["role"],Is.EqualTo("SourceGroup"));Pair(d["cloneActualSize"],66,45);Pair(rect["min"],1,.5f);Pair(rect["max"],1,.5f);Pair(rect["size"],66,45);Pair(rect["scale"],0,0);Pair(d["parentActualSize"],0,0);Assert.That(d["parentState"]["activeSelf"].Value<bool>(),Is.False,id);}
                Assert.That(rect["scale"][2].Value<float>(),Is.EqualTo(1f),id);
            }
            Assert.That(counts.Keys,Is.EquivalentTo(proof.Properties().Select(p=>p.Name)));foreach(var pair in counts)Assert.That(pair.Value,Is.EqualTo(20),pair.Key);
        }
        static string Names(Transform t){var names=new Stack<string>();for(;t;t=t.parent)names.Push(t.name);return string.Join("/",names);}
        static JArray Drivers(RectTransform r)
        {
            var data=new JArray();foreach(var c in r.GetComponents<Component>()){var item=new JObject{["type"]=c.GetType().FullName,["enabled"]=c is Behaviour b?new JValue(b.enabled):JValue.CreateNull()};var so=new SerializedObject(c);foreach(string field in new[]{"placement","authoredHeight","m_AspectMode","m_AspectRatio","m_IgnoreLayout","m_PreferredWidth","m_PreferredHeight","m_FlexibleWidth","m_FlexibleHeight"}){var p=so.FindProperty(field);if(p!=null)item[field]=p.propertyType==SerializedPropertyType.Float?new JValue(p.floatValue):p.propertyType==SerializedPropertyType.Boolean?new JValue(p.boolValue):new JValue(p.intValue);}data.Add(item);}return data;
        }
        static JArray Maps(Transform root)
        {
            var a=new JArray();foreach(var map in root.GetComponentsInChildren<BindingMap>(true)){map.Validate();var so=new SerializedObject(map);var list=so.FindProperty("entries");var entries=new JArray();for(int i=0;i<list.arraySize;i++){var e=list.GetArrayElementAtIndex(i);var v=e.FindPropertyRelative("component").objectReferenceValue;var t=v is GameObject go?go.transform:((Component)v).transform;entries.Add(new JObject{["key"]=e.FindPropertyRelative("key").stringValue,["type"]=v.GetType().FullName,["address"]=new JArray(Address(root,t))});}a.Add(new JObject{["address"]=new JArray(Address(root,map.transform)),["entries"]=entries});}return a;
        }
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;
            void V(JToken x,JToken y,string p){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void Box(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"],p+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];var old=((JArray)a["rows"]).ToDictionary(Key);var current=((JArray)b["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(old.Keys));Assert.That(current.Count,Is.EqualTo(a["rows"].Count()));Exact(a["sourceMaps"],b["sourceMaps"],"SourceMaps");Exact(a["allowedZeroSources"],b["allowedZeroSources"],"DeclaredForeignZeroSources");Exact(a["zeroDiagnostics"],b["zeroDiagnostics"],"AllNativeZeroObservations");
            foreach(var p in old){var x=p.Value;var y=current[p.Key];Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"/parent");Exact(x["state"],y["state"],p.Key+"/state");var rt=y["actualAnchors"];if(y["candidate"].Value<bool>())Assert.That(Axis(rt["min"][0].Value<float>(),rt["max"][0].Value<float>())&&Axis(rt["min"][1].Value<float>(),rt["max"][1].Value<float>()),Is.True,p.Key);}
            var priorFrames=((JArray)a["frames"]).ToDictionary(x=>x["mode"]+":"+x["width"]+":"+x["height"]);foreach(var f in b["frames"]){var oldFrame=priorFrames[f["mode"]+":"+f["width"]+":"+f["height"]];foreach(string part in new[]{"row","content","scroll"})Box(oldFrame[part],f[part],"Frame/"+part);foreach(string part in new[]{"maps","heroStars","artifactStars","maximumLevel"})Exact(oldFrame[part],f[part],"Frame/"+part);}
            var saved=((JArray)a["savedSources"]).ToDictionary(x=>(string)x["id"]);foreach(var x in b["savedSources"]){var prior=saved[(string)x["id"]];foreach(string f in new[]{"sourceReference","state","parent"})Exact(prior[f],x[f],"Saved/"+f);foreach(string f in x["candidate"].Value<bool>()?new[]{"pivot","scale","rotation"}:new[]{"min","max","position","size","pivot","scale","rotation"})Exact(prior["rect"][f],x["rect"][f],"Saved/"+f);}
            foreach(var pin in ((JObject)a["sourceHashes"]).Properties())if(pin.Name!=Page)Exact(pin.Value,b["sourceHashes"][pin.Name],"Pin");return new JObject{["passed"]=true,["rows"]=current.Count,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f};
        }
        static void Exact(JToken x,JToken y,string p){Assert.That(x==null,Is.EqualTo(y==null),p);if(x==null)return;if(x.Type==JTokenType.Float||x.Type==JTokenType.Integer){Assert.That(y.Value<float>(),Is.EqualTo(x.Value<float>()),p);return;}if(x is JObject o){Assert.That(((JObject)y).Properties().Select(v=>v.Name),Is.EquivalentTo(o.Properties().Select(v=>v.Name)));foreach(var v in o.Properties())Exact(v.Value,y[v.Name],p+"/"+v.Name);return;}if(x is JArray r){Assert.That(y.Count(),Is.EqualTo(r.Count));for(int i=0;i<r.Count;i++)Exact(r[i],y[i],p+"/"+i);return;}Assert.That(JToken.DeepEquals(x,y),Is.True,p);}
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
