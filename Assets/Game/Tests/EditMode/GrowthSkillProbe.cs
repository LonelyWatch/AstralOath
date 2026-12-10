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
    public sealed class GrowthSkillProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        sealed class Entry{internal string Id,Role,Path;internal int[] Address;internal RectTransform Source;}
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>x;
        }
        [Test]public void All95SavedSkillAndFixedTrainingRolesAreStandard()
        {var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);foreach(var e in Resolve(source,JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_GROWTH_SKILL_SCOPE")))))Assert.That(Axis(e.Source.anchorMin.x,e.Source.anchorMax.x)&&Axis(e.Source.anchorMin.y,e.Source.anchorMax.y),Is.True,e.Id);}
        [Test]public void MeasureRealPaintSkillsFiveSixSevenStepsThroughResize()
        {
            string scopeFile=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_SKILL_SCOPE").Replace('\\','/'),output=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_SKILL_PROBE");
            Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=JObject.Parse(File.ReadAllText(scopeFile));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(source,scope);Assert.That(entries.Length,Is.EqualTo(95));
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopeFile]=Hash(scopeFile)};Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));
            var surface=new GameObject("GrowthSkills",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.gameObject.SetActive(false);
            var art=ScriptableObject.CreateInstance<HomeHeroArt>();art.heroes=Array.Empty<HomeHeroArt.Hero>();GameObject instance=null;var rows=new JArray();var stable=new Dictionary<string,Vector2>();
            try
            {
                surface.sizeDelta=new Vector2(1920,1080);instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);
                foreach(var b in instance.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                foreach(var p in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=p.main;main.playOnAwake=false;}
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(instance),Is.EqualTo(source));
                var view=new HeroInventory();Invoke(typeof(UIBaseView),view,"Attach",instance);var growth=instance.GetComponent<BindingMap>().Require<BindingMap>("growth");
                growth.gameObject.SetActive(true);growth.Require<GameObject>("page").SetActive(true);growth.Require<GameObject>("skillPage").SetActive(true);growth.Require<GameObject>("training").SetActive(false);
                var icon=growth.Require<Image>("goldIcon").sprite;Assert.That(icon,Is.Not.Null);
                var hero=new HomeHeroArt.Hero{id="c1001",name="矩形测量",skills=Enumerable.Range(0,3).Select(i=>new HomeHeroArt.Skill{name="技能测量"+i,id="c1001.s"+(i+1),soul="获得灵魂1点",cooldown="3回合",description="只核对节点布局",upgrades=string.Join("\n",Enumerable.Range(1,7).Select(r=>"+"+r+" 测量效果"))}).ToArray()};
                var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                var binder=new HeroInventoryBinder(view, art, imageArt,new Labels(),null,null);
                typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));Set(binder,"growth",growth);Set(binder,"chosenSkill",0);surface.gameObject.SetActive(true);
                foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
                {
                    float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);
                    Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",false);Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");
                    foreach(var stage in new[]{(5,false,"Description5"),(5,true,"Costs5"),(5,false,"Cached5"),(6,true,"Costs6"),(6,false,"Cached6"),(7,true,"Costs7"),(7,false,"Cached7"),(5,true,"Costs5Again")})
                    {
                        var state=new HeroGrowthState{gold=999999,skills=Enumerable.Range(0,3).Select(i=>new HeroGrowthSkill{skillId="Geometry"+i,materialId="Absent",rank=0,maxRank=stage.Item1,gold=2000,mola=1,steps=Enumerable.Range(1,stage.Item1).Select(r=>new HeroGrowthSkillCost{rank=r,gold=2000*r,mola=r}).ToArray()}).ToArray(),items=Array.Empty<HeroGrowthItem>()};
                        Set(binder,"growthState",state);Set(binder,"allSkillCosts",stage.Item2);Invoke(typeof(HeroInventoryBinder),binder,"PaintSkills",hero);
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                        foreach(var e in entries)
                        {
                            var r=(RectTransform)At(instance.transform,e.Address);var parent=(RectTransform)r.parent;
                            Assert.That(r.name,Is.EqualTo(e.Source.name),e.Id+" full sibling address");Assert.That(r.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(e.Source.GetComponents<Component>().Select(c=>c.GetType())),e.Id+" source component identity");
                            Assert.That(r.rect.width,Is.GreaterThan(0),e.Path);Assert.That(r.rect.height,Is.GreaterThan(0),e.Path);Assert.That(parent.rect.width,Is.GreaterThan(0),e.Path);Assert.That(parent.rect.height,Is.GreaterThan(0),e.Path);
                            if(e.Role!="CostRow"){if(stable.TryGetValue(e.Id,out var prior)){Assert.That(parent.rect.width,Is.EqualTo(prior.x),e.Path);Assert.That(parent.rect.height,Is.EqualTo(prior.y),e.Path);}else stable.Add(e.Id,parent.rect.size);}
                            rows.Add(new JObject{["id"]=e.Id,["role"]=e.Role,["path"]=e.Path,["mode"]=stage.Item3,["steps"]=stage.Item1,["allCosts"]=stage.Item2,["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(r,surface,viewport),["parent"]=Measure(parent,surface,viewport),["actualAnchors"]=Saved(r),["state"]=State(r)});
                        }
                    }
                }
                Assert.That(rows.Count,Is.EqualTo(3040));
            }
            finally{if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(art);Object.DestroyImmediate(surface.gameObject);}
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));
            Directory.CreateDirectory(output);var data=new JObject{["status"]="CapturedRealPaintSkillsFiveSixSevenAndDescriptionCacheResize",["sourceHashes"]=pins,["rows"]=rows,
                ["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["role"]=e.Role,["path"]=e.Path,["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)})),
                ["scope"]="One actual HeroInventory/attached View throughout four resize surfaces; original private PaintSkills with tiny in-memory art/DTO/locale,5/6/7-step costs and description/cache transitions. Related fixed-training anchors observed hidden. No Open/real inventory/API/audio/actors/font mesh/PNG/full HomeHeroArt."};
            File.WriteAllText(Path.Combine(output,"Geometry.json"),data.ToString());
            string baseline=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_SKILL_BEFORE");if(!string.IsNullOrEmpty(baseline)){var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),data);delta["beforeSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Page);var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            return ((JArray)scope["candidates"]).Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=id,Role=(string)x["role"],Path=(string)x["path"],Source=found[0],Address=Address(source.transform,found[0])};}).ToArray();
        }
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;
            void Exact(JToken x,JToken y,string p){Assert.That(x==null,Is.EqualTo(y==null),p);if(x==null)return;if(x.Type==JTokenType.Float||x.Type==JTokenType.Integer){Assert.That(y.Value<float>(),Is.EqualTo(x.Value<float>()),p);return;}if(x is JObject o){Assert.That(((JObject)y).Properties().Select(v=>v.Name),Is.EquivalentTo(o.Properties().Select(v=>v.Name)));foreach(var v in o.Properties())Exact(v.Value,y[v.Name],p+"/"+v.Name);return;}if(x is JArray r){Assert.That(y.Count(),Is.EqualTo(r.Count));for(int i=0;i<r.Count;i++)Exact(r[i],y[i],p+"/"+i);return;}Assert.That(JToken.DeepEquals(x,y),Is.True,p);}
            void V(JToken x,JToken y,string p){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void Box(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"],p+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];
            {
                var old=((JArray)a["rows"]).ToDictionary(Key);var current=((JArray)b["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(old.Keys));Assert.That(current.Count,Is.EqualTo(3040));
                foreach(var p in old){var x=p.Value;var y=current[p.Key];Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"/parent");Exact(x["state"],y["state"],p.Key+"/state");
                    var r=y["actualAnchors"];Assert.That(Axis(r["min"][0].Value<float>(),r["max"][0].Value<float>())&&Axis(r["min"][1].Value<float>(),r["max"][1].Value<float>()),Is.True,p.Key);}
            }
            var original=((JArray)a["savedSources"]).ToDictionary(x=>(string)x["id"]);foreach(var x in b["savedSources"]){var old=original[(string)x["id"]];foreach(string f in new[]{"state","parent"})Exact(old[f],x[f],"Saved/"+f);foreach(string f in new[]{"pivot","scale","rotation"})Exact(old["rect"][f],x["rect"][f],"Saved/"+f);}
            foreach(var pin in ((JObject)a["sourceHashes"]).Properties())if(pin.Name!=Page)Exact(pin.Value,b["sourceHashes"][pin.Name],"Pin");
            return new JObject{["passed"]=true,["rows"]=3040,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f};
        }
        static JObject State(RectTransform r)
        {
            var j=new JObject{["activeSelf"]=r.gameObject.activeSelf,["activeInHierarchy"]=r.gameObject.activeInHierarchy};var button=r.GetComponent<GameButton>();var image=r.GetComponent<Image>();var text=r.GetComponent<GameText>();
            if(button)j["button"]=new JObject{["enabled"]=button.enabled,["interactable"]=button.interactable,["raycast"]=button.targetGraphic&&button.targetGraphic.raycastTarget};
            if(image)j["image"]=new JObject{["enabled"]=image.enabled,["sprite"]=Reference(image.sprite),["color"]=new JArray(image.color.r,image.color.g,image.color.b,image.color.a),["type"]=image.type.ToString(),["aspect"]=image.preserveAspect};
            if(text)j["text"]=new JObject{["value"]=text.text,["font"]=Reference(text.font),["material"]=Reference(text.fontSharedMaterial),["size"]=text.fontSize,["style"]=text.fontStyle.ToString()};return j;
        }
        static JObject Saved(RectTransform r)=>new JObject{["min"]=new JArray(r.anchorMin.x,r.anchorMin.y),["max"]=new JArray(r.anchorMax.x,r.anchorMax.y),["position"]=new JArray(r.anchoredPosition.x,r.anchoredPosition.y),["size"]=new JArray(r.sizeDelta.x,r.sizeDelta.y),["pivot"]=new JArray(r.pivot.x,r.pivot.y),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["rotation"]=new JArray(r.localRotation.x,r.localRotation.y,r.localRotation.z,r.localRotation.w)};
        static JObject Measure(RectTransform r,Transform surface,Vector2Int viewport){var c=new Vector3[4];r.GetWorldCorners(c);return new JObject{["size"]=new JArray(r.rect.width,r.rect.height),["scale"]=new JArray(r.localScale.x,r.localScale.y,r.localScale.z),["world"]=new JArray(c.Select(p=>new JArray(p.x+viewport.x*.5f,p.y+viewport.y*.5f,p.z))),["relative"]=new JArray(c.Select(p=>{var v=surface.InverseTransformPoint(p);return new JArray(v.x,v.y,v.z);} ))};}
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string Reference(Object value)=>!value?"null":AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value,out string guid,out long id)?guid+":"+id:value.GetType().Name+":"+value.name;
        static int[] Address(Transform root,Transform node){var a=new Stack<int>();for(;node!=root;node=node.parent){Assert.That(node,Is.Not.Null);a.Push(node.GetSiblingIndex());}return a.ToArray();}
        static Transform At(Transform root,int[] a){foreach(int i in a)root=root.GetChild(i);return root;}
        static void Set(object o,string field,object value){var f=o.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic);Assert.That(f,Is.Not.Null,field);f.SetValue(o,value);}
        static void Invoke(Type type,object target,string method,params object[] args){var m=type.GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public);Assert.That(m,Is.Not.Null,method);m.Invoke(target,args);}
        static string Hash(string p){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(p))).Replace("-","").ToLowerInvariant();}
    }
}
#endif
