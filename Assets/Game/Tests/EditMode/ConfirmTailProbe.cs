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
    public sealed class ConfirmTailProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        sealed class Entry{internal string Id,Role,Path;internal bool Candidate;internal int[] Address;internal RectTransform Source;}
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>x.Contains(".element.")?"火焰属性":x.Contains(".role.")?"骑士":x.Contains(".zodiac.")?"天秤座":x.StartsWith("summon.reveal.")?"只测节点的英雄介绍":"选择英雄";
        }
        const string CatalogFile="Assets/Game/Modules/Home/Configs/ArtifactCatalog.json";
        [Test]public void Saved43ConfirmationRolesHaveStandardAxes()
        {foreach(var e in Resolve(AssetDatabase.LoadAssetAtPath<GameObject>(Page),ReadScope()).Where(e=>e.Candidate))Assert.That(Axis(e.Source.anchorMin.x,e.Source.anchorMax.x)&&Axis(e.Source.anchorMin.y,e.Source.anchorMax.y),Is.True,e.Id+" "+e.Path);}
        static JObject ReadScope()=>JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_CONFIRM_TAIL_SCOPE")));
        [Test]public void MeasureOriginalPureConfirmationPresentersAndNativePrototypeRows()
        {
            string scopeFile=Environment.GetEnvironmentVariable("ASTRAL_CONFIRM_TAIL_SCOPE").Replace('\\','/'),output=Environment.GetEnvironmentVariable("ASTRAL_CONFIRM_TAIL_PROBE");Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);var scope=ReadScope();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(source,scope);Assert.That(entries.Length,Is.EqualTo(59));
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopeFile]=Hash(scopeFile),[CatalogFile]=Hash(CatalogFile)};Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));Assert.That((string)pins[CatalogFile],Is.EqualTo((string)scope["catalogSHA"]));
            var surface=new GameObject("ConfirmTailProbe",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.gameObject.SetActive(false);GameObject instance=null;var art=ScriptableObject.CreateInstance<ArtifactArtCatalog>();var rows=new JArray();var frames=new JArray();var zeroDiagnostics=new JArray();var clones=new List<GameObject>();
            try
            {
                surface.sizeDelta=new Vector2(1920,1080);instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);foreach(var b in instance.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;foreach(var p in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=p.main;main.playOnAwake=false;}
                var view=new HeroInventory();Invoke(typeof(UIBaseView),view,"Attach",instance);var map=instance.GetComponent<BindingMap>();var gear=map.Require<BindingMap>("gearBrowser");for(Transform t=gear.transform;t&&t!=surface;t=t.parent)t.gameObject.SetActive(true);
                var hero=new HeroInventoryItem{instanceId="ConfirmHero",templateId="ConfirmHero",stars=3,level=1};var equipmentType=typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder",true);var binder=Activator.CreateInstance(equipmentType,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,new object[]{map,new Labels(),null,(Func<CancellationToken,Task<EquipmentInventorySnapshot>>)(_=>throw new InvalidOperationException("No fetch in node probe")),(Func<HeroInventoryItem[]>)(()=>new[]{hero}),(Func<HeroInventoryItem>)(()=>hero),(Func<string,string>)(_=>"拉斯"),(Func<HeroInventoryItem,BattleStats>)(_=>new BattleStats(70,300,60,95)),(Func<string,(int attack,int health)>)(_ => (0,0)),(Action<Image,string>)((image,id)=>{image.sprite=null;image.enabled=false;}),(Action)(()=>{}),null,null},null);Invoke(equipmentType,binder,"ConfigureCombatPower",(Func<string,(int stars,int level)>)(_=>(0,0)));
                var selected=new EquipmentInventoryItem{instanceId="ConfirmItem",templateId="training_speed_weapon",slot="weapon",setId="speed",grade="epic",itemLevel=85,mainStat=new EquipmentStatValue{kind="attack",value=70},substats=Array.Empty<EquipmentStatValue>()};Set(binder,"selected",selected);Set(binder,"targetId",hero.instanceId);
                var data=JsonUtility.FromJson<ArtifactCatalogData>(File.ReadAllText(CatalogFile));var catalog=new ArtifactCatalog(data);string templateId=data.templates[0].id;var entry=(ArtifactArtCatalog.Entry)Activator.CreateInstance(typeof(ArtifactArtCatalog.Entry),BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{catalog.Get(templateId),null,null,null},null);Set(art,"catalog",catalog);Set(art,"entries",new Dictionary<string,ArtifactArtCatalog.Entry>{{templateId,entry}});
                var assembly=typeof(HeroInventoryBinder).Assembly;var bindingsType=assembly.GetType("AstralOath.Client.Home.ArtifactInventoryBindings",true);var bindings=Activator.CreateInstance(bindingsType,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{map},null);var artifactType=assembly.GetType("AstralOath.Client.Home.ArtifactInventoryBinder",true);var artifact=Activator.CreateInstance(artifactType,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{bindings,null,art,new Labels(),(Func<HeroInventoryItem>)(()=>hero),(Func<string,string>)(_=>"knight"),(Func<string,string>)(_=>"拉斯"),(Action)(()=>{}),(Func<CancellationToken,Task<ArtifactInventorySnapshot>>)(_=>throw new InvalidOperationException("No artifact fetch in node probe")),(Action<Image,string>)((image,id)=>{image.sprite=null;image.enabled=false;}),(Func<string,HeroInventoryItem>)(_=>hero)},null);
                var artifactItem=new ArtifactInventoryItem{instanceId="ConfirmArtifact",templateId=templateId,level=1,limitBreaks=0};var other=new ArtifactInventoryItem{instanceId="OtherArtifact",templateId=templateId,level=0};var snapshot=new ArtifactInventorySnapshot{capacity=100,used=2,artifacts=new[]{artifactItem,other},materials=new ArtifactInventoryMaterials{gold=100000,lesserCharm=2,greaterCharm=2,epicCharm=2,bottle=1}};Set(artifact,"snapshot",snapshot);var pendingType=artifactType.GetNestedType("Pending",BindingFlags.NonPublic);var scroll=gear.Require<ScrollRect>("targets");var prototype=gear.Require<GameObject>("targetTemplate");surface.gameObject.SetActive(true);
                foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
                {
                    float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");var modes=new[]{"ChooseOne","ChooseThree","EquipQuote","RemoveQuote","ManageIncrease","ManageDecrease","ArtifactSell","ArtifactEnhanceNone","ArtifactEnhanceCharm","Capacity"};
                    for(int stage=0;stage<modes.Length;stage++)
                    {
                        foreach(var row in clones)Object.DestroyImmediate(row);clones.Clear();bool equipment=stage<6,management=stage==4||stage==5,choose=stage<2;gear.Require<GameObject>("dialog").SetActive(equipment);gear.Require<GameObject>("ordinaryQuote").SetActive(equipment&&!management);gear.Require<GameObject>("managementQuote").SetActive(equipment&&management);scroll.gameObject.SetActive(equipment&&choose);map.Require<GameObject>("artifactConfirmation").SetActive(stage>=6&&stage<=8);map.Require<GameObject>("artifactCapacityNotice").SetActive(stage==9);
                        if(choose)
                        {
                            gear.Require<GameText>("summary").text="选择英雄";gear.Require<GameText>("change").text="";gear.Require<GameButton>("confirm").interactable=false;for(int i=0;i<(stage==0?1:3);i++){var row=Object.Instantiate(prototype,scroll.content,false);var fields=row.GetComponent<BindingMap>();fields.Require<GameText>("title").text=i==0?"拉斯 Lv.1":"节点量测较长英雄名称 Lv.60";row.SetActive(true);clones.Add(row);}
                        }
                        else if(equipment)
                        {
                            bool remove=stage==3||stage==5;Set(binder,"picker",management);Set(binder,"action",remove?"unequip":"equip");selected.equippedHeroId=remove?hero.instanceId:null;Set(binder,"snapshot",new EquipmentInventorySnapshot{items=remove?new[]{selected}:Array.Empty<EquipmentInventoryItem>()});Invoke(equipmentType,binder,"Quote");
                        }
                        else if(stage<9)
                        {
                            var pending=Activator.CreateInstance(pendingType,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,new object[]{stage==6?"sell":"enhance",artifactItem,hero.instanceId},null);if(stage==8)Set(pending,"Material",new ArtifactInventoryMaterial{kind="lesserCharm"});Set(artifact,"pending",pending);Set(artifact,"busy",false);Invoke(artifactType,artifact,"DrawConfirmation");
                        }
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();var observedClones=new JArray();foreach(var row in clones){var rt=(RectTransform)row.transform;var title=row.GetComponent<BindingMap>().Require<GameText>("title").rectTransform;observedClones.Add(new JObject{["root"]=Measure(rt,surface,viewport),["caption"]=Measure(title,surface,viewport),["actualAnchors"]=Saved(rt),["state"]=State(title),["sourcePrototype"]=Reference(source.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser").Require<GameObject>("targetTemplate"))});}
                        frames.Add(new JObject{["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["activePanels"]=new JArray(equipment,equipment&&!management,equipment&&management,stage>=6&&stage<=8,stage==9),["clones"]=observedClones});
                        foreach(var e in entries)
                        {
                            var rt=(RectTransform)At(instance.transform,e.Address);var parent=(RectTransform)rt.parent;Assert.That(rt.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(e.Source.GetComponents<Component>().Select(c=>c.GetType())));if(e.Candidate&&(rt.rect.width<=0||rt.rect.height<=0||parent.rect.width<=0||parent.rect.height<=0))zeroDiagnostics.Add(new JObject{["id"]=e.Id,["path"]=e.Path,["mode"]=modes[stage],["rect"]=new JArray(rt.rect.width,rt.rect.height),["parent"]=new JArray(parent.rect.width,parent.rect.height)});
                            rows.Add(new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(rt,surface,viewport),["parent"]=Measure(parent,surface,viewport),["actualAnchors"]=Saved(rt),["state"]=State(rt)});
                        }
                    }
                }
                Assert.That(rows.Count,Is.EqualTo(entries.Length*40));
            }
            finally{if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(art);Object.DestroyImmediate(surface.gameObject);}
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));Directory.CreateDirectory(output);var result=new JObject{["status"]="CapturedActualPureConfirmationPresentersAndNativePrototypeRows",["sourceHashes"]=pins,["rows"]=rows,["frames"]=frames,["zeroDiagnostics"]=zeroDiagnostics,["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["sourceReference"]=Reference(e.Source),["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)})),["scope"]="43owncandidate+2source-nativeprototype+11canonicalcontext+3outerparents,4viewports10states. Actual pureEquipmentQuote/ManagementQuote andArtifactDrawConfirmation fromvalidated23KBArtifactCatalog metadata only. Targetselection usesactual sourceprototype instantiated initsrealVLayoutcontent; itdoesnotexercisePrepare/fade/API.1/3nativeclones recorded separately; no reward/audio/model/fontmesh/PNG."};File.WriteAllText(Path.Combine(output,"Geometry.json"),result.ToString());Assert.That(zeroDiagnostics.Count,Is.EqualTo(0),"Candidate owners must be positive; allcomplete nativegeometry retained");string baseline=Environment.GetEnvironmentVariable("ASTRAL_CONFIRM_TAIL_BEFORE");if(!string.IsNullOrEmpty(baseline)){var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),result);delta["beforeSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Page);var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());var entries=((JArray)scope["candidates"]).Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=id,Candidate=x["candidate"].Value<bool>(),Role=(string)x["role"],Path=(string)x["path"],Source=found[0],Address=Address(source.transform,found[0])};}).ToList();Assert.That(entries.Count,Is.EqualTo(56));Assert.That(entries.Count(x=>x.Candidate),Is.EqualTo(43));var seen=new HashSet<RectTransform>(entries.Select(x=>x.Source));foreach(var e in entries.ToArray()){var p=(RectTransform)e.Source.parent;if(seen.Add(p)){var a=Address(source.transform,p);entries.Add(new Entry{Id="Parent:"+string.Join("/",a),Candidate=false,Role="OuterParentBoundary",Path=p.name,Source=p,Address=a});}}return entries.ToArray();
        }
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;
            void V(JToken x,JToken y,string p){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void Box(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"],p+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];var old=((JArray)a["rows"]).ToDictionary(Key);var current=((JArray)b["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(old.Keys));Assert.That(current.Count,Is.EqualTo(a["rows"].Count()));
            foreach(var p in old){var x=p.Value;var y=current[p.Key];Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"/parent");Exact(x["state"],y["state"],p.Key+"/state");var rt=y["actualAnchors"];if(y["candidate"].Value<bool>())Assert.That(Axis(rt["min"][0].Value<float>(),rt["max"][0].Value<float>())&&Axis(rt["min"][1].Value<float>(),rt["max"][1].Value<float>()),Is.True,p.Key);}
            var oldFrames=((JArray)a["frames"]).ToDictionary(x=>x["mode"]+":"+x["width"]+":"+x["height"]);foreach(var f in b["frames"]){var prior=oldFrames[f["mode"]+":"+f["width"]+":"+f["height"]];Exact(prior["activePanels"],f["activePanels"],"Panels");Assert.That(f["clones"].Count(),Is.EqualTo(prior["clones"].Count()));for(int i=0;i<f["clones"].Count();i++){foreach(string part in new[]{"root","caption"}){Box(prior["clones"][i][part],f["clones"][i][part],"NativeClone/"+part);}Exact(prior["clones"][i]["state"],f["clones"][i]["state"],"NativeCloneState");}}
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
