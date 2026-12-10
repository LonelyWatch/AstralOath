#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Shared.Battle;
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
    public sealed class ManageTailProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        sealed class Entry{internal string Id,Role,Path;internal bool Candidate;internal int[] Address;internal RectTransform Source;}
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>x.Contains(".element.")?"火焰属性":x.Contains(".role.")?"骑士":x.Contains(".zodiac.")?"天秤座":x.StartsWith("summon.reveal.")?"只测节点的英雄介绍":"选择英雄";
        }
        [Test]public void Saved28ManagementTailRolesHaveStandardAxes()
        {foreach(var e in Resolve(AssetDatabase.LoadAssetAtPath<GameObject>(Page),ReadScope()).Where(e=>e.Candidate))Assert.That(Axis(e.Source.anchorMin.x,e.Source.anchorMax.x)&&Axis(e.Source.anchorMin.y,e.Source.anchorMax.y),Is.True,e.Id+" "+e.Path);}
        static JObject ReadScope()=>JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_MANAGE_TAIL_SCOPE")));
        [Test]public void MeasureActualManagerHeaderStatsAndNativeContainersThroughResize()
        {
            string scopeFile=Environment.GetEnvironmentVariable("ASTRAL_MANAGE_TAIL_SCOPE").Replace('\\','/'),output=Environment.GetEnvironmentVariable("ASTRAL_MANAGE_TAIL_PROBE");Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=ReadScope();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(source,scope);var sourceMap=Bindings(source.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser"),source.transform);
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopeFile]=Hash(scopeFile)};Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));foreach(string dependency in new[]{"EquipmentStatRow","EquipmentSlot","EquipmentItemCard","NotificationBadge","PlayerAvatar"})foreach(string extension in new[]{".prefab",".prefab.meta"}){string file="Assets/Game/Common/Res/Prefab/"+dependency+extension;pins[file]=Hash(file);}
            var surface=new GameObject("ManageTailProbe",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.gameObject.SetActive(false);
            GameObject instance=null;var rows=new JArray();var frames=new JArray();var parentDrifts=new JArray();var zeroDiagnostics=new JArray();var stable=new Dictionary<string,Vector2>();
            try
            {
                surface.sizeDelta=new Vector2(1920,1080);instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);
                foreach(var b in instance.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                foreach(var p in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=p.main;main.playOnAwake=false;}
                var view=new HeroInventory();Invoke(typeof(UIBaseView),view,"Attach",instance);var map=instance.GetComponent<BindingMap>();var browser=map.Require<BindingMap>("gearBrowser");var composition=browser.Require<RectTransform>("manageComposition");for(Transform t=composition;t&&t!=surface;t=t.parent)t.gameObject.SetActive(true);
                var cardArt=map.Require<GameObject>("rosterRow").GetComponent<BindingMap>();var gold=cardArt.Require<Image>("baseStar").sprite;var awakened=cardArt.Require<Image>("awakenedStar").sprite;Assert.That(gold&&awakened,Is.True);
                var hero=new HeroInventoryItem{instanceId="ManageNodeProbe",templateId="ManageProbe",stars=3,level=1};bool known=true;string heroName="拉斯";
                var type=typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder",true);var binder=Activator.CreateInstance(type,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,new object[]{map,new Labels(),null,(Func<CancellationToken,Task<EquipmentInventorySnapshot>>)(_=>throw new InvalidOperationException("Probe must not fetch")),(Func<HeroInventoryItem[]>)(()=>new[]{hero}),(Func<HeroInventoryItem>)(()=>hero),(Func<string,string>)(_=>heroName),(Func<HeroInventoryItem,BattleStats>)(_=>known?new BattleStats(70,300,60,95):null),(Func<string,(int attack,int health)>)(_ => (0,0)),(Action<Image,string>)((image,id)=>{image.sprite=id==null?null:gold;image.enabled=image.sprite;}),(Action)(()=>{}),gold,awakened},null);
                Set(binder,"picker",true);var selected=new EquipmentInventoryItem{instanceId="CandidateProbe",templateId="training_speed_weapon",slot="weapon",setId="speed",grade="epic",itemLevel=85,enhanceLevel=9,mainStat=new EquipmentStatValue{kind="attack",value=70},substats=new[]{new EquipmentStatValue{kind="speed",value=3},new EquipmentStatValue{kind="defense",value=8},new EquipmentStatValue{kind="healthPct",value=500},new EquipmentStatValue{kind="critChanceBp",value=300}}};
                surface.gameObject.SetActive(true);
                foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
                {
                    float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");
                    var modes=new[]{"ShortThree","LongSixSelected","UnknownStats","ShortThreeAgain"};
                    for(int stage=0;stage<modes.Length;stage++)
                    {
                        known=stage!=2;heroName=stage==1?"装备管理测试较长英雄名称":"拉斯";hero.stars=stage==1?6:3;hero.awakenings=stage==1?6:0;Set(binder,"selected",stage==1||stage==2?selected:null);browser.Require<GameObject>("detail").SetActive(stage==1||stage==2);Invoke(type,binder,"PaintManager");
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();Assert.That(composition.rect.width,Is.EqualTo(2217.6f));Assert.That(composition.rect.height,Is.EqualTo(1080f));Exact(sourceMap,Bindings(browser,instance.transform),"BrowserMap");
                        var strip=(RectTransform)browser.Require<Image>("manageHeroStar0").transform.parent;var nativeStrip=new Vector2(154.5f,37.5f);frames.Add(new JObject{["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["composition"]=Measure(composition,surface,viewport),["starStrip"]=Measure(strip,surface,viewport),["starStripSize"]=new JArray(strip.rect.width,strip.rect.height),["heroName"]=heroName,["knownStats"]=known,["selected"]=stage==1||stage==2});
                        foreach(var e in entries)
                        {
                            var rt=(RectTransform)At(instance.transform,e.Address);var parent=(RectTransform)rt.parent;Assert.That(rt.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(e.Source.GetComponents<Component>().Select(c=>c.GetType())));
                            if(e.Candidate&&(rt.rect.width<=0||rt.rect.height<=0||parent.rect.width<=0||parent.rect.height<=0))zeroDiagnostics.Add(new JObject{["id"]=e.Id,["path"]=e.Path,["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["sourceReference"]=Reference(e.Source),["actualSize"]=new JArray(rt.rect.width,rt.rect.height),["parentSize"]=new JArray(parent.rect.width,parent.rect.height),["state"]=State(rt)});
                            if(e.Candidate){if(stable.TryGetValue(e.Id,out var previous)&&!parent.rect.size.Equals(previous))parentDrifts.Add(new JObject{["id"]=e.Id,["path"]=e.Path,["first"]=new JArray(previous.x,previous.y),["actual"]=new JArray(parent.rect.width,parent.rect.height),["distance"]=Vector2.Distance(parent.rect.size,previous)});else if(!stable.ContainsKey(e.Id))stable.Add(e.Id,parent.rect.size);}
                            rows.Add(new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(rt,surface,viewport),["parent"]=Measure(parent,surface,viewport),["actualAnchors"]=Saved(rt),["state"]=State(rt)});
                        }
                    }
                }
                Assert.That(rows.Count,Is.EqualTo(entries.Length*16));
            }
            finally{if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(surface.gameObject);}
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));Directory.CreateDirectory(output);var data=new JObject{["status"]="CapturedActualManagerTailAndNativeLayouts",["sourceHashes"]=pins,["rows"]=rows,["frames"]=frames,["parentDrifts"]=parentDrifts,["zeroDiagnostics"]=zeroDiagnostics,["sourceMap"]=sourceMap,["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["sourceReference"]=Reference(e.Source),["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)})),["scope"]="Actual View FitEquipmentLayout and original PaintManager,4viewportsx4states.28own targets plus their true nativeStatRow/star/header/scroll parent boundaries. Original HLayout/VLayout and emptyCandidates Grid+CSF untouched. No Refresh/API/reward/audio/model/font mesh/PNG; populatedCandidates card contents intentionally outside this fixedScroll-root scope."};File.WriteAllText(Path.Combine(output,"Geometry.json"),data.ToString());
            Assert.That(zeroDiagnostics.Count,Is.EqualTo(0),"All candidate owners must be positive; complete geometry retained");foreach(var frame in frames)Assert.That(Vector2.Distance(new Vector2(frame["starStripSize"][0].Value<float>(),frame["starStripSize"][1].Value<float>()),new Vector2(154.5f,37.5f)),Is.LessThanOrEqualTo(.003f),"Actual native HLayout star strip");foreach(var drift in parentDrifts)Assert.That(drift["distance"].Value<float>(),Is.LessThanOrEqualTo(.003f),(string)drift["path"]);
            string baseline=Environment.GetEnvironmentVariable("ASTRAL_MANAGE_TAIL_BEFORE");if(!string.IsNullOrEmpty(baseline)){var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),data);delta["beforeSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Page);var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());var own=((JArray)scope["candidates"]).Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=id,Candidate=true,Role=(string)x["role"],Path=(string)x["path"],Source=found[0],Address=Address(source.transform,found[0])};}).ToList();Assert.That(own.Count,Is.EqualTo(28));var seen=new HashSet<RectTransform>(own.Select(e=>e.Source));void Add(RectTransform rt,string role){if(seen.Add(rt)){var address=Address(source.transform,rt);own.Add(new Entry{Id="Boundary:"+string.Join("/",address),Candidate=false,Role=role,Path=role+":"+rt.name,Source=rt,Address=address});}}
            foreach(var e in own.ToArray())Add((RectTransform)e.Source.parent,"ActualParentBoundary");var browser=source.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");Add(browser.Require<GameText>("manageHeroName").rectTransform,"NativeHeaderChildBoundary");var scroll=browser.Require<ScrollRect>("items");Add(scroll.viewport,"NativeScrollViewportBoundary");Add(scroll.content,"NativeGridContentBoundary");return own.ToArray();
        }
        static JArray Bindings(BindingMap map,Transform root)
        {
            map.Validate();var so=new SerializedObject(map);var list=so.FindProperty("entries");var entries=new JArray();for(int i=0;i<list.arraySize;i++){var e=list.GetArrayElementAtIndex(i);var v=e.FindPropertyRelative("component").objectReferenceValue;var t=v is GameObject go?go.transform:((Component)v).transform;entries.Add(new JObject{["key"]=e.FindPropertyRelative("key").stringValue,["type"]=v.GetType().FullName,["address"]=new JArray(Address(root,t))});}return entries;
        }
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;
            void V(JToken x,JToken y,string p){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void Box(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"],p+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];var old=((JArray)a["rows"]).ToDictionary(Key);var current=((JArray)b["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(old.Keys));Assert.That(current.Count,Is.EqualTo(a["rows"].Count()));Exact(a["sourceMap"],b["sourceMap"],"SourceMap");
            foreach(var p in old){var x=p.Value;var y=current[p.Key];Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"/parent");Exact(x["state"],y["state"],p.Key+"/state");var rt=y["actualAnchors"];if(y["candidate"].Value<bool>())Assert.That(Axis(rt["min"][0].Value<float>(),rt["max"][0].Value<float>())&&Axis(rt["min"][1].Value<float>(),rt["max"][1].Value<float>()),Is.True,p.Key);}
            var priorFrames=((JArray)a["frames"]).ToDictionary(x=>x["mode"]+":"+x["width"]+":"+x["height"]);foreach(var f in b["frames"]){var prior=priorFrames[f["mode"]+":"+f["width"]+":"+f["height"]];foreach(string part in new[]{"composition","starStrip"})Box(prior[part],f[part],"Frame/"+part);foreach(string part in new[]{"starStripSize","heroName","knownStats","selected"})Exact(prior[part],f[part],"Frame/"+part);}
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
