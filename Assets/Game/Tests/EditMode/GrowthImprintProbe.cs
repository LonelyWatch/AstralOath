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
    public sealed class GrowthImprintProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        sealed class Entry{internal string Id,Role,Path;internal bool Candidate;internal int[] Address;internal RectTransform Source;}
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>x;
        }
        [Test]public void All58SavedImprintRolesAreStandardAnd27BoundariesRemain()
        {
            var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(source,JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_GROWTH_IMPRINT_SCOPE"))));
            Assert.That(entries.Count(e=>e.Candidate),Is.EqualTo(58));Assert.That(entries.Count(e=>!e.Candidate),Is.EqualTo(27));
            foreach(var e in entries.Where(e=>e.Candidate))Assert.That(Axis(e.Source.anchorMin.x,e.Source.anchorMax.x)&&Axis(e.Source.anchorMin.y,e.Source.anchorMax.y),Is.True,e.Id+" "+e.Path);
        }
        [Test]public void MeasureRealImprintRanksScrollAndResize()
        {
            string scopeFile=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_IMPRINT_SCOPE").Replace('\\','/'),output=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_IMPRINT_PROBE");
            Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=JObject.Parse(File.ReadAllText(scopeFile));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(source,scope);Assert.That(entries.Length,Is.EqualTo(85));
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopeFile]=Hash(scopeFile)};Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));
            var surface=new GameObject("GrowthImprint",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.gameObject.SetActive(false);
            var art=ScriptableObject.CreateInstance<HomeHeroArt>();art.heroes=Array.Empty<HomeHeroArt.Hero>();GameObject instance=null;var rows=new JArray();
            try
            {
                surface.sizeDelta=new Vector2(1920,1080);instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);
                foreach(var b in instance.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                foreach(var p in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=p.main;main.playOnAwake=false;}
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(instance),Is.EqualTo(source));
                var view=new HeroInventory();Invoke(typeof(UIBaseView),view,"Attach",instance);var map=instance.GetComponent<BindingMap>();var growth=map.Require<BindingMap>("growth");
                growth.gameObject.SetActive(true);growth.Require<GameObject>("page").SetActive(false);growth.Require<GameObject>("imprintModal").SetActive(true);
                var icon=growth.Require<Image>("goldIcon").sprite;Assert.That(icon,Is.Not.Null);
                var hero=new HomeHeroArt.Hero{id="c1001",name="刻印测量",imprintFormation=icon};
                var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                var binder=new HeroInventoryBinder(view, art, imageArt,new Labels(),null,null);
                typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));Set(binder,"growth",growth);Set(binder,"inventoryMap",map);var scroll=growth.Require<ScrollRect>("imprintScroll");surface.gameObject.SetActive(true);
                string Grades(int count)=>string.Join("\n",new[]{"D","C","B","A","S","SS","SSS"}.Take(count).Select((rank,i)=>rank+" +"+(150+75*i)));
                foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
                {
                    float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);
                    Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",false);Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");
                    foreach(var stage in new[]{(0,0,1f,"Empty"),(1,0,1f,"One"),(3,2,1f,"Three"),(7,6,1f,"SevenTop"),(7,6,0f,"SevenBottom"),(1,0,1f,"OneAgain")})
                    {
                        hero.imprint=new HomeHeroArt.Imprint{stat="生命值",selfStat="攻击力",release=Grades(stage.Item1),focus=Grades(stage.Item2)};
                        Invoke(typeof(HeroInventoryBinder),binder,"PaintImprint",hero);
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();scroll.verticalNormalizedPosition=stage.Item3;
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                        Assert.That(scroll.content.rect.height,Is.EqualTo(Math.Max(1,Math.Max(stage.Item1,stage.Item2))*90f));
                        foreach(var e in entries)
                        {
                            var r=(RectTransform)At(instance.transform,e.Address);var parent=(RectTransform)r.parent;
                            Assert.That(r.name,Is.EqualTo(e.Source.name),e.Id+" full sibling address");Assert.That(r.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(e.Source.GetComponents<Component>().Select(c=>c.GetType())),e.Id+" source component identity");
                            Assert.That(r.rect.width,Is.GreaterThan(0),e.Path);Assert.That(r.rect.height,Is.GreaterThan(0),e.Path);Assert.That(parent.rect.width,Is.GreaterThan(0),e.Path);Assert.That(parent.rect.height,Is.GreaterThan(0),e.Path);
                            rows.Add(new JObject{["id"]=e.Id,["role"]=e.Role,["candidate"]=e.Candidate,["path"]=e.Path,["mode"]=stage.Item4,["releaseCount"]=stage.Item1,["focusCount"]=stage.Item2,["scroll"]=scroll.verticalNormalizedPosition,["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(r,surface,viewport),["parent"]=Measure(parent,surface,viewport),["actualAnchors"]=Saved(r),["state"]=State(r)});
                        }
                    }
                }
                Assert.That(rows.Count,Is.EqualTo(2040));
            }
            finally{if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(art);Object.DestroyImmediate(surface.gameObject);}
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));
            Directory.CreateDirectory(output);var data=new JObject{["status"]="CapturedRealImprintRanksScrollAndSameInstanceResize",["sourceHashes"]=pins,["rows"]=rows,
                ["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["role"]=e.Role,["candidate"]=e.Candidate,["path"]=e.Path,["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)})),
                ["scope"]="Actual attached HeroInventory View and original PaintImprint/columns; in-memory 0/1/3/7-rank metadata, top/bottom scroll and repeated cached one-rank state across4 real resize surfaces.58 candidates+27 owned source boundaries including14 semantic half-width fixed-height rows and hidden rank library. No Open/API/input transactions/audio/model/font mesh/PNG or nested Common mutation."};
            File.WriteAllText(Path.Combine(output,"Geometry.json"),data.ToString());
            string baseline=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_IMPRINT_BEFORE");if(!string.IsNullOrEmpty(baseline)){var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),data);delta["beforeSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Page);var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            return ((JArray)scope["candidates"]).Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=id,Role=(string)x["role"],Candidate=x["candidate"].Value<bool>(),Path=(string)x["path"],Source=found[0],Address=Address(source.transform,found[0])};}).ToArray();
        }
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0,scrollableFrames=0;float maximum=0;var emptyScroll=new JArray();
            void Exact(JToken x,JToken y,string p){Assert.That(x==null,Is.EqualTo(y==null),p);if(x==null)return;if(x.Type==JTokenType.Float||x.Type==JTokenType.Integer){Assert.That(y.Value<float>(),Is.EqualTo(x.Value<float>()),p);return;}if(x is JObject o){Assert.That(((JObject)y).Properties().Select(v=>v.Name),Is.EquivalentTo(o.Properties().Select(v=>v.Name)));foreach(var v in o.Properties())Exact(v.Value,y[v.Name],p+"/"+v.Name);return;}if(x is JArray r){Assert.That(y.Count(),Is.EqualTo(r.Count));for(int i=0;i<r.Count;i++)Exact(r[i],y[i],p+"/"+i);return;}Assert.That(JToken.DeepEquals(x,y),Is.True,p);}
            void V(JToken x,JToken y,string p){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void Box(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"],p+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];
            {
                var old=((JArray)a["rows"]).ToDictionary(Key);var current=((JArray)b["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(old.Keys));Assert.That(current.Count,Is.EqualTo(2040));
                foreach(var x in old.Values.Where(v=>((string)v["path"]).EndsWith("/Viewport/Content",StringComparison.Ordinal)))
                {
                    var y=current[Key(x)];var viewport=old.Values.Single(v=>v["mode"].ToString()==x["mode"].ToString()&&v["width"].Value<int>()==x["width"].Value<int>()&&v["height"].Value<int>()==x["height"].Value<int>()&&((string)v["path"]).EndsWith("/ImprintGrades/Viewport",StringComparison.Ordinal));
                    var afterViewport=current[Key(viewport)];float beforeSpan=x["rect"]["size"][1].Value<float>()-viewport["rect"]["size"][1].Value<float>(),afterSpan=y["rect"]["size"][1].Value<float>()-afterViewport["rect"]["size"][1].Value<float>();
                    if(beforeSpan>.003f||afterSpan>.003f){scrollableFrames++;Assert.That(Mathf.Abs(x["scroll"].Value<float>()-y["scroll"].Value<float>()),Is.LessThanOrEqualTo(.00001f),Key(x)+"/scroll");}
                    else
                        // UGUI's normalized endpoint is undefined without a positive scroll span.
                        // Retain both raw observations; all actual content/viewport/row quads still compare.
                        emptyScroll.Add(new JObject{["mode"]=x["mode"].DeepClone(),["width"]=x["width"].DeepClone(),["height"]=x["height"].DeepClone(),["beforeSpan"]=beforeSpan,["afterSpan"]=afterSpan,["before"]=x["scroll"].DeepClone(),["after"]=y["scroll"].DeepClone()});
                }
                foreach(var p in old){var x=p.Value;var y=current[p.Key];Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"/parent");Exact(x["state"],y["state"],p.Key+"/state");foreach(string f in new[]{"releaseCount","focusCount"})Exact(x[f],y[f],p.Key+"/"+f);
                    var r=y["actualAnchors"];if(y["candidate"].Value<bool>())Assert.That(Axis(r["min"][0].Value<float>(),r["max"][0].Value<float>())&&Axis(r["min"][1].Value<float>(),r["max"][1].Value<float>()),Is.True,p.Key);}
            }
            var original=((JArray)a["savedSources"]).ToDictionary(x=>(string)x["id"]);foreach(var x in b["savedSources"]){var old=original[(string)x["id"]];foreach(string f in new[]{"state","parent"})Exact(old[f],x[f],"Saved/"+f);foreach(string f in x["candidate"].Value<bool>()?new[]{"pivot","scale","rotation"}:new[]{"min","max","position","size","pivot","scale","rotation"})Exact(old["rect"][f],x["rect"][f],"Saved/"+f);}
            foreach(var pin in ((JObject)a["sourceHashes"]).Properties())if(pin.Name!=Page)Exact(pin.Value,b["sourceHashes"][pin.Name],"Pin");
            return new JObject{["passed"]=true,["rows"]=2040,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f,["scrollableFrames"]=scrollableFrames,["scrollTolerance"]=.00001f,["emptyScrollObservations"]=emptyScroll};
        }
        static JObject State(RectTransform r)
        {
            var j=new JObject{["activeSelf"]=r.gameObject.activeSelf,["activeInHierarchy"]=r.gameObject.activeInHierarchy};var button=r.GetComponent<GameButton>();var image=r.GetComponent<Image>();var text=r.GetComponent<GameText>();
            if(button)j["button"]=new JObject{["enabled"]=button.enabled,["interactable"]=button.interactable,["raycast"]=button.targetGraphic&&button.targetGraphic.raycastTarget};
            if(image)j["image"]=new JObject{["enabled"]=image.enabled,["sprite"]=Reference(image.sprite),["color"]=new JArray(image.color.r,image.color.g,image.color.b,image.color.a),["type"]=image.type.ToString(),["aspect"]=image.preserveAspect};
            if(text)j["text"]=new JObject{["value"]=text.text,["font"]=Reference(text.font),["material"]=Reference(text.fontSharedMaterial),["size"]=text.fontSize,["style"]=text.fontStyle.ToString(),["color"]=new JArray(text.color.r,text.color.g,text.color.b,text.color.a)};return j;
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
