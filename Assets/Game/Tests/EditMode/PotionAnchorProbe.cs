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
    public sealed class PotionAnchorProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Shared="Assets/Game/Common/Res/Prefab/HeroSkillButton.prefab";
        sealed class Entry{internal string Id,Role,Path;internal bool Candidate;internal int[] Address;internal RectTransform Source;}
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>x.Contains(".element.")?"火焰属性":x.Contains(".role.")?"骑士":x.Contains(".zodiac.")?"天秤座":x.StartsWith("summon.reveal.")?"只测节点的英雄介绍":"选择英雄";
        }
        [Test]public void SavedPotion39RolesAreStandard()
        {foreach(var e in Resolve(AssetDatabase.LoadAssetAtPath<GameObject>(Page),JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_POTION_ANCHOR_SCOPE")))).Where(e=>e.Candidate))Assert.That(Axis(e.Source.anchorMin.x,e.Source.anchorMax.x)&&Axis(e.Source.anchorMin.y,e.Source.anchorMax.y),Is.True,e.Id+" "+e.Path);}
        [Test]public void MeasureRealPotionDetailNameStarsAndGridThroughResize()
        {
            string scopeFile=Environment.GetEnvironmentVariable("ASTRAL_POTION_ANCHOR_SCOPE").Replace('\\','/'),output=Environment.GetEnvironmentVariable("ASTRAL_POTION_ANCHOR_PROBE");
            Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=JObject.Parse(File.ReadAllText(scopeFile));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(source,scope);Assert.That(entries.Length,Is.EqualTo(57));
            var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[Shared]=Hash(Shared),[Shared+".meta"]=Hash(Shared+".meta"),[scopeFile]=Hash(scopeFile)};Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));
            var surface=new GameObject("PotionProbe",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.gameObject.SetActive(false);
            var art=ScriptableObject.CreateInstance<HomeHeroArt>();GameObject instance=null;HeroRosterPortrait portrait=null;var rows=new JArray();var frames=new JArray();
            try
            {
                surface.sizeDelta=new Vector2(1920,1080);instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);
                foreach(var b in instance.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;
                foreach(var p in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=p.main;main.playOnAwake=false;}
                Assert.That(PrefabUtility.GetCorrespondingObjectFromSource(instance),Is.EqualTo(source));
                var view=new HeroInventory();Invoke(typeof(UIBaseView),view,"Attach",instance);var map=instance.GetComponent<BindingMap>();var picker=map.Require<BindingMap>("bagPotionPicker");picker.gameObject.SetActive(true);
                var icon=map.Require<BindingMap>("growth").Require<Image>("goldIcon").sprite;Assert.That(icon,Is.Not.Null);
                var card=map.Require<GameObject>("rosterRow").GetComponent<BindingMap>();art.star=card.Require<Image>("baseStar").sprite;art.awakenedStar=card.Require<Image>("awakenedStar").sprite;Assert.That(art.star&&art.awakenedStar,Is.True);
                HomeHeroArt.Hero Hero(string id,string name)
                {
                    var hero=new HomeHeroArt.Hero{id=id,name=name,heroClass="knight",elementId="fire",zodiac="libra",role=icon,element=icon,zodiacIcon=icon,skills=Enumerable.Range(0,3).Select(i=>new HomeHeroArt.Skill{name="技能"+i,id="c1001.s"+(i+1),burnCost=i==1?"10":null}).ToArray()};
                    var field=typeof(HomeHeroArt.Hero).GetField("growth");var preset=Activator.CreateInstance(field.FieldType);preset.GetType().GetField("id").SetValue(preset,id);
                    foreach(var v in new[]{("nativeStars",3),("attackCoefficientMilli",150000),("healthCoefficientMilli",250000),("defenseCoefficientMilli",70000),("speedMilli",100000)})preset.GetType().GetField(v.Item1).SetValue(preset,v.Item2);field.SetValue(hero,preset);
                    var stepsField=typeof(HomeHeroArt.Hero).GetField("awakeningSteps");var type=stepsField.FieldType.GetElementType();var steps=Array.CreateInstance(type,6);for(int i=0;i<6;i++){var step=Activator.CreateInstance(type);type.GetField("rank").SetValue(step,i+1);steps.SetValue(step,i);}stepsField.SetValue(hero,steps);return hero;
                }
                var shortHero=Hero("c1001","拉斯");var longHero=Hero("c1002","用于节点测试的长名字英雄");art.heroes=new[]{shortHero,longHero};
                var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                var binder=new HeroInventoryBinder(view, art, imageArt,new Labels(),null,null);
                typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));Set(binder,"potionPicker",picker);var grid=picker.Require<GridLayoutGroup>("grid");Set(binder,"pickerGrid",grid);
                portrait=new HeroRosterPortrait(null,32,false);portrait.Attach(imageArt,imageScope);portrait.FrameToStage((RectTransform)picker.Require<RawImage>("live").transform.parent.parent,470,Vector2.zero,new Vector2(469,-200));Set(binder,"pickerPortrait",portrait);
                var buttons=(HeroSkillButton[])typeof(HeroInventoryBinder).GetField("potionSkillButtons",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(binder);for(int i=0;i<3;i++)buttons[i]=new HeroSkillButton(picker.Require<BindingMap>("skillButton"+i));
                surface.gameObject.SetActive(true);
                foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
                {
                    float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);
                    Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",false);Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");
                    foreach(var stage in new[]{("Empty",(HeroInventoryItem)null),("ShortGold3",new HeroInventoryItem{instanceId="Short",templateId=shortHero.id,level=14,stars=3,awakenings=0}),("LongAwake6",new HeroInventoryItem{instanceId="Long",templateId=longHero.id,level=60,stars=6,awakenings=6}),("ShortAgain",new HeroInventoryItem{instanceId="Short",templateId=shortHero.id,level=14,stars=3,awakenings=0})})
                    {
                        Set(binder,"potionTarget",stage.Item2);Invoke(typeof(HeroInventoryBinder),binder,"PaintPotionDetail");Invoke(typeof(HeroInventoryBinder),binder,"FitGrowthGrids");
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();
                        var name=picker.Require<GameText>("name");var stars=picker.Require<RectTransform>("stars");Assert.That(stars.anchoredPosition.x,Is.EqualTo(name.preferredWidth+15f));Assert.That(stars.rect.size,Is.EqualTo(new Vector2(186,50)));
                        Assert.That(typeof(HomeHeroArt.Hero).GetField("skeleton"),Is.Null);
                        frames.Add(new JObject{["mode"]=stage.Item1,["width"]=viewport.x,["height"]=viewport.y,["preferredNameWidth"]=name.preferredWidth,["rarityPosition"]=new JArray(stars.anchoredPosition.x,stars.anchoredPosition.y),["cell"]=new JArray(grid.cellSize.x,grid.cellSize.y),["spacing"]=new JArray(grid.spacing.x,grid.spacing.y),["padding"]=new JArray(grid.padding.left,grid.padding.right,grid.padding.top,grid.padding.bottom),["gridChildren"]=grid.transform.childCount});
                        foreach(var e in entries)
                        {
                            var rt=(RectTransform)At(instance.transform,e.Address);var parent=(RectTransform)rt.parent;
                            Assert.That(rt.name,Is.EqualTo(e.Source.name),e.Id+" full sibling address");Assert.That(rt.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(e.Source.GetComponents<Component>().Select(c=>c.GetType())),e.Id+" source component identity");
                            if(e.Candidate){Assert.That(rt.rect.width,Is.GreaterThan(0),e.Path);Assert.That(rt.rect.height,Is.GreaterThan(0),e.Path);}else{Assert.That(rt.rect.width,Is.GreaterThanOrEqualTo(0),e.Path);Assert.That(rt.rect.height,Is.GreaterThanOrEqualTo(0),e.Path);}
                            Assert.That(parent.rect.width,Is.GreaterThan(0),e.Path);Assert.That(parent.rect.height,Is.GreaterThan(0),e.Path);if(e.Role=="FixedStar")Assert.That(parent.rect.size,Is.EqualTo(new Vector2(186,50)));
                            rows.Add(new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["mode"]=stage.Item1,["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(rt,surface,viewport),["parent"]=Measure(parent,surface,viewport),["actualAnchors"]=Saved(rt),["state"]=State(rt)});
                        }
                    }
                }
                Assert.That(rows.Count,Is.EqualTo(912));Assert.That(frames.Count,Is.EqualTo(16));
            }
            finally{portrait?.Dispose();if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(art);Object.DestroyImmediate(surface.gameObject);}
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));Directory.CreateDirectory(output);
            var data=new JObject{["status"]="CapturedRealPotionDetailAndNativeGridResize",["sourceHashes"]=pins,["rows"]=rows,["frames"]=frames,["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["sourceReference"]=Reference(e.Source),["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)})),["scope"]="Actual original PaintPotionDetail and FitGrowthGrids, no-skeleton metadata heroes/real shared star sprites, null growthApi and three real HeroSkillButton wrappers.39own candidates+15own boundaries+3bound shared skill roots. Original name.preferredWidth+15 rarity writer,3column native grid and SkillStageLayout preserved. Empty grid kept empty; no tile/card population,Open/fetch/UsePotion/API/audio/model/mesh/PNG."};
            File.WriteAllText(Path.Combine(output,"Geometry.json"),data.ToString());string baseline=Environment.GetEnvironmentVariable("ASTRAL_POTION_ANCHOR_BEFORE");if(!string.IsNullOrEmpty(baseline)){var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),data);delta["beforeSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Page);var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());
            var own=((JArray)scope["candidates"]).Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=id,Candidate=x["candidate"].Value<bool>(),Role=(string)x["role"],Path=(string)x["path"],Source=found[0],Address=Address(source.transform,found[0])};}).ToList();
            Assert.That(own.Count(e=>e.Candidate),Is.EqualTo(39));Assert.That(own.Count,Is.EqualTo(54));var picker=source.GetComponent<BindingMap>().Require<BindingMap>("bagPotionPicker");
            for(int i=0;i<3;i++){var rt=(RectTransform)picker.Require<BindingMap>("skillButton"+i).transform;own.Add(new Entry{Id="SkillBoundary"+i,Candidate=false,Role="SharedSkillBoundary",Path="Binding:skillButton"+i,Source=rt,Address=Address(source.transform,rt)});}return own.ToArray();
        }
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;
            void Exact(JToken x,JToken y,string p){Assert.That(x==null,Is.EqualTo(y==null),p);if(x==null)return;if(x.Type==JTokenType.Float||x.Type==JTokenType.Integer){Assert.That(y.Value<float>(),Is.EqualTo(x.Value<float>()),p);return;}if(x is JObject o){Assert.That(((JObject)y).Properties().Select(v=>v.Name),Is.EquivalentTo(o.Properties().Select(v=>v.Name)));foreach(var v in o.Properties())Exact(v.Value,y[v.Name],p+"/"+v.Name);return;}if(x is JArray r){Assert.That(y.Count(),Is.EqualTo(r.Count));for(int i=0;i<r.Count;i++)Exact(r[i],y[i],p+"/"+i);return;}Assert.That(JToken.DeepEquals(x,y),Is.True,p);}
            void V(JToken x,JToken y,string p){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void Box(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"],p+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];var old=((JArray)a["rows"]).ToDictionary(Key);var current=((JArray)b["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(old.Keys));Assert.That(current.Count,Is.EqualTo(912));
            foreach(var p in old){var x=p.Value;var y=current[p.Key];Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"/parent");Exact(x["state"],y["state"],p.Key+"/state");var rt=y["actualAnchors"];if(y["candidate"].Value<bool>())Assert.That(Axis(rt["min"][0].Value<float>(),rt["max"][0].Value<float>())&&Axis(rt["min"][1].Value<float>(),rt["max"][1].Value<float>()),Is.True,p.Key);}
            Exact(a["frames"],b["frames"],"Native grid and rarity writer");var saved=((JArray)a["savedSources"]).ToDictionary(x=>(string)x["id"]);foreach(var x in b["savedSources"]){var prior=saved[(string)x["id"]];foreach(string f in new[]{"sourceReference","state","parent"})Exact(prior[f],x[f],"Saved/"+f);foreach(string f in x["candidate"].Value<bool>()?new[]{"pivot","scale","rotation"}:new[]{"min","max","position","size","pivot","scale","rotation"})Exact(prior["rect"][f],x["rect"][f],"Saved/"+f);}
            foreach(var pin in ((JObject)a["sourceHashes"]).Properties())if(pin.Name!=Page)Exact(pin.Value,b["sourceHashes"][pin.Name],"Pin");return new JObject{["passed"]=true,["rows"]=912,["frames"]=16,["axes"]=axes,["maximumDistance"]=maximum,["tolerance"]=.003f};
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
