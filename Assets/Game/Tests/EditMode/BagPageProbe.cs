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
    public sealed class BagPageProbe
    {
        const string Page="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        sealed class Entry{internal string Id,Role,Path;internal bool Candidate;internal int[] Address;internal RectTransform Source;}
        sealed class Labels:ILocaleService
        {
            public string TextLocale=>"zh-Hans";public string VoiceLocale=>"ja";public event Action TextChanged{add{}remove{}}
            public void SelectText(string x){}public void SelectVoice(string x){}public string Resolve(string x)=>x.Contains(".element.")?"火焰属性":x.Contains(".role.")?"骑士":x.Contains(".zodiac.")?"天秤座":x.StartsWith("summon.reveal.")?"只测节点的英雄介绍":"选择英雄";
        }
        [Test]public void Saved44BagPageRolesHaveStandardAxes()
        {foreach(var e in Resolve(AssetDatabase.LoadAssetAtPath<GameObject>(Page),ReadScope()).Where(e=>e.Candidate))Assert.That(Axis(e.Source.anchorMin.x,e.Source.anchorMax.x)&&Axis(e.Source.anchorMin.y,e.Source.anchorMax.y),Is.True,e.Id+" "+e.Path);}
        static JObject ReadScope()=>JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_BAG_PAGE_SCOPE")));
        [Test]public void MeasureActualEquipmentAndGrowthBagThroughWindowResize()
        {
            string scopeFile=Environment.GetEnvironmentVariable("ASTRAL_BAG_PAGE_SCOPE").Replace('\\','/'),output=Environment.GetEnvironmentVariable("ASTRAL_BAG_PAGE_PROBE");Assert.That(Path.IsPathRooted(output),Is.True);Assert.That(!Directory.Exists(output)||!Directory.EnumerateFileSystemEntries(output).Any(),Is.True);
            var scope=ReadScope();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var entries=Resolve(source,scope);Assert.That(entries.Count(x=>x.Candidate),Is.EqualTo(44));var pins=new JObject{[Page]=Hash(Page),[Page+".meta"]=Hash(Page+".meta"),[scopeFile]=Hash(scopeFile)};Assert.That((string)pins[Page+".meta"],Is.EqualTo((string)scope["sourceMetaSHA"]));
            var surface=new GameObject("BagPageProbe",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();surface.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;surface.GetComponent<Canvas>().enabled=false;surface.gameObject.SetActive(false);GameObject instance=null;var art=ScriptableObject.CreateInstance<HomeHeroArt>();art.heroes=Array.Empty<HomeHeroArt.Hero>();var rows=new JArray();var frames=new JArray();var zeroDiagnostics=new JArray();var lifetime=new BindingScope(CancellationToken.None);HeroInventoryBinder binder=null;
            try
            {
                surface.sizeDelta=new Vector2(1920,1080);instance=(GameObject)PrefabUtility.InstantiatePrefab(source,surface);foreach(var b in instance.GetComponentsInChildren<Behaviour>(true))if(b is RawImage||b is AudioSource||b is Animator||b is Animation||(b.GetType().FullName??"").IndexOf("Spine",StringComparison.OrdinalIgnoreCase)>=0)b.enabled=false;foreach(var p in instance.GetComponentsInChildren<ParticleSystem>(true)){var main=p.main;main.playOnAwake=false;}
                var view=new HeroInventory();Invoke(typeof(UIBaseView),view,"Attach",instance);var map=instance.GetComponent<BindingMap>();var gear=map.Require<BindingMap>("gearBrowser");var bag=gear.Require<BindingMap>("bagPane");var growth=map.Require<BindingMap>("bagGrowth");map.Require<GameObject>("bag").SetActive(true);map.Require<GameObject>("roster").SetActive(false);var hero=new HeroInventoryItem{instanceId="BagPageHero",templateId="BagPageHero",stars=3,level=1};
                var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                binder=new HeroInventoryBinder(view, art, imageArt,new Labels(),null,null);
                typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));Set(binder,"screen",lifetime);Set(binder,"panels",new UIPanelBase.Panels(lifetime.Token));Set(binder,"growthBag",growth);Set(binder,"bagGrid",growth.Require<GridLayoutGroup>("grid"));Set(binder,"classFilter","all");Set(binder,"snapshot",new HeroInventorySnapshot{heroes=Array.Empty<HeroInventoryItem>(),used=0,capacity=100});typeof(HeroInventoryBinder).GetProperty("Scroll",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(binder,map.Require<ScrollRect>("bagScroll"));var tab=typeof(HeroInventoryBinder).GetNestedType("Tab",BindingFlags.NonPublic);
                var equipmentType=typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder",true);var equipment=Activator.CreateInstance(equipmentType,BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,null,new object[]{map,new Labels(),null,(Func<CancellationToken,Task<EquipmentInventorySnapshot>>)(_=>throw new InvalidOperationException("No fetch in node probe")),(Func<HeroInventoryItem[]>)(()=>new[]{hero}),(Func<HeroInventoryItem>)(()=>hero),(Func<string,string>)(_=>"拉斯"),(Func<HeroInventoryItem,BattleStats>)(_=>new BattleStats(70,300,60,95)),(Func<string,(int attack,int health)>)(_ => (0,0)),(Action<Image,string>)((image,id)=>{image.sprite=null;image.enabled=false;}),(Action)(()=>{}),null,null},null);Set(binder,"equipment",equipment);
                var gearCards=(List<GameObject>)Get(equipment,"cards");var tiles=(List<GameObject>)Get(binder,"itemTiles");var material=new HeroGrowthItem{itemId="BagPagePenguin",category="material",subcategory="growth",action="level",name="节点量测企鹅",description="节点量测描述",icon="icon_ma_m8011",quantity=2,rarity=1};var essence=new HeroGrowthItem{itemId="BagPageEssence",category="material",subcategory="growth",action="ascend",name="节点量测灵药",description="节点量测较长说明",icon="icon_ma_gradejump_1",quantity=3,rarity=3};var tool=new HeroGrowthItem{itemId="BagPageTool",category="tool",subcategory="currency",action="none",name="节点量测工具",description="节点量测工具说明",icon="token_gold",quantity=100000,rarity=1};surface.gameObject.SetActive(true);
                foreach(var viewport in new[]{new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)})
                {
                    float scale=viewport.y/1080f;surface.sizeDelta=new Vector2(viewport.x/scale,1080);surface.localScale=new Vector3(scale,scale,1);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",true);Invoke(typeof(HeroInventory),view,"FitInventoryLayout",false);Invoke(typeof(HeroInventory),view,"FitEquipmentLayout");
                    var modes=new[]{"HeroesEmpty","HeroesFailed","EquipmentEmpty","EquipmentFilled","EquipmentWorn","EquipmentFailed","MaterialsEmpty","MaterialsPenguin","MaterialsEssence","Tools","HeroesAgain"};
                    for(int stage=0;stage<modes.Length;stage++)
                    {
                        foreach(var go in gearCards.ToArray())Object.DestroyImmediate(go);gearCards.Clear();foreach(var go in tiles.ToArray())Object.DestroyImmediate(go);tiles.Clear();
                        bool equip=stage>=2&&stage<=5,grow=stage>=6&&stage<=9,tools=stage==9;string category=equip?"Equipment":grow?(tools?"Tools":"Materials"):"Heroes";Set(binder,"tab",Enum.Parse(tab,category));Set(binder,"failed",stage==1);Invoke(typeof(HeroInventoryBinder),binder,"Refresh",false,false);gear.gameObject.SetActive(equip);bag.gameObject.SetActive(equip);
                        if(equip)
                        {
                            var item=new EquipmentInventoryItem{instanceId="BagPageItem",templateId="training_speed_weapon",slot="weapon",setId="speed",grade="epic",itemLevel=85,enhanceLevel=0,equippedHeroId=stage==4?hero.instanceId:null,mainStat=new EquipmentStatValue{kind="attack",value=70},substats=new[]{new EquipmentStatValue{kind="speed",value=3},new EquipmentStatValue{kind="healthPct",value=400}}};var items=stage==3||stage==4?new[]{item}:Array.Empty<EquipmentInventoryItem>();Set(equipment,"picker",false);Set(equipment,"filter",null);Set(equipment,"loadFailed",stage==5);Set(equipment,"snapshot",new EquipmentInventorySnapshot{version=1,capacity=100,used=items.Length,items=items});Invoke(equipmentType,equipment,"Refresh");
                        }
                        if(grow)
                        {Set(binder,"materialFilter","all");Set(binder,"bagItem",null);Set(binder,"growthBagState",new HeroGrowthBagState{gold=100000,items=stage==6?Array.Empty<HeroGrowthItem>():stage==7?new[]{material}:stage==8?new[]{essence}:new[]{tool}});Invoke(typeof(HeroInventoryBinder),binder,"PaintGrowthBag");}
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)instance.transform);Canvas.ForceUpdateCanvases();var clones=new JArray();foreach(var go in gearCards)clones.Add(new JObject{["kind"]="Equipment",["rect"]=Measure((RectTransform)go.transform,surface,viewport)});foreach(var go in tiles)clones.Add(new JObject{["kind"]="Growth",["rect"]=Measure((RectTransform)go.transform,surface,viewport)});
                        var grid=growth.Require<GridLayoutGroup>("grid");frames.Add(new JObject{["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["nativeGrid"]=new JObject{["cell"]=new JArray(grid.cellSize.x,grid.cellSize.y),["spacing"]=new JArray(grid.spacing.x,grid.spacing.y),["columns"]=grid.constraintCount},["pageState"]=new JArray(equip,grow,bag.Require<GameObject>("detail").activeSelf,growth.Require<GameObject>("detail").activeSelf,map.Require<GameButton>("retry").gameObject.activeSelf,bag.Require<GameButton>("retry").gameObject.activeSelf),["clones"]=clones});
                        foreach(var e in entries)
                        {
                            var rt=(RectTransform)At(instance.transform,e.Address);var parent=(RectTransform)rt.parent;Assert.That(rt.name,Is.EqualTo(e.Source.name));Assert.That(rt.GetComponents<Component>().Select(c=>c.GetType()),Is.EqualTo(e.Source.GetComponents<Component>().Select(c=>c.GetType())));
                            if(e.Candidate&&(rt.rect.width<=0||rt.rect.height<=0||parent.rect.width<=0||parent.rect.height<=0))zeroDiagnostics.Add(new JObject{["id"]=e.Id,["path"]=e.Path,["mode"]=modes[stage],["rect"]=new JArray(rt.rect.width,rt.rect.height),["parent"]=new JArray(parent.rect.width,parent.rect.height)});
                            rows.Add(new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["mode"]=modes[stage],["width"]=viewport.x,["height"]=viewport.y,["rect"]=Measure(rt,surface,viewport),["parent"]=Measure(parent,surface,viewport),["actualAnchors"]=Saved(rt),["state"]=State(rt)});
                        }
                    }
                }
                Assert.That(rows.Count,Is.EqualTo(entries.Length*44));
            }
            finally{if(binder!=null)(Get(binder,"bagItemsScope") as IDisposable)?.Dispose();lifetime.Dispose();if(instance)Object.DestroyImmediate(instance);Object.DestroyImmediate(art);Object.DestroyImmediate(surface.gameObject);}
            foreach(var p in pins.Properties())Assert.That(Hash(p.Name),Is.EqualTo((string)p.Value));Directory.CreateDirectory(output);var result=new JObject{["status"]="CapturedActualBagPagePresenterMetadataAndNativeLayouts",["sourceHashes"]=pins,["rows"]=rows,["frames"]=frames,["zeroDiagnostics"]=zeroDiagnostics,["savedSources"]=new JArray(entries.Select(e=>new JObject{["id"]=e.Id,["candidate"]=e.Candidate,["role"]=e.Role,["path"]=e.Path,["sourceReference"]=Reference(e.Source),["parent"]=Reference(e.Source.parent),["rect"]=Saved(e.Source),["state"]=State(e.Source)})),["scope"]="44own targets(Growth13,Equipment22,Toolbar4,Global5)+actualparent/nativeCard/Stat/Slot/Scroll boundaries.4viewports11states with original HeroInventoryBinder.Refresh/PaintGrowthBag/SelectBagItem/FitGrowthGrids and EquipmentInventoryBinder.Refresh/PaintDetail/PaintBagStats.1metadataitem perpopulatedmode uses original nativeCard factory. No fullHomeHeroArt,model,network,API,Submit,audio,fontmesh,PNG."};File.WriteAllText(Path.Combine(output,"Geometry.json"),result.ToString());Assert.That(zeroDiagnostics.Count,Is.EqualTo(0),"Candidate owners mustpositive; unknownzero isnotallowed");string baseline=Environment.GetEnvironmentVariable("ASTRAL_BAG_PAGE_BEFORE");if(!string.IsNullOrEmpty(baseline)){var delta=Compare(JObject.Parse(File.ReadAllText(baseline)),result);delta["beforeSHA"]=Hash(baseline);File.WriteAllText(Path.Combine(output,"GeometryDelta.json"),delta.ToString());}
        }
        static Entry[] Resolve(GameObject source,JObject scope)
        {
            string guid=AssetDatabase.AssetPathToGUID(Page);var by=source.GetComponentsInChildren<RectTransform>(true).GroupBy(Reference).ToDictionary(g=>g.Key,g=>g.ToArray());var entries=((JArray)scope["candidates"]).Select(x=>{string id=(string)x["id"];Assert.That(by.TryGetValue(guid+":"+id,out var found),Is.True,id);Assert.That(found.Length,Is.EqualTo(1));return new Entry{Id=id,Candidate=true,Role=(string)x["role"],Path=(string)x["path"],Source=found[0],Address=Address(source.transform,found[0])};}).ToList();Assert.That(entries.Count,Is.EqualTo(44));var seen=new HashSet<RectTransform>(entries.Select(e=>e.Source));
            void Add(RectTransform r,string role){Assert.That(r,Is.Not.Null);if(!seen.Add(r))return;var a=Address(source.transform,r);entries.Add(new Entry{Id="Boundary:"+string.Join("/",a),Candidate=false,Role=role,Path=r.name,Source=r,Address=a});}
            void Field(BindingMap m,string key,string role){var value=m.Require<Object>(key);Add((RectTransform)(value is GameObject go?go.transform:((Component)value).transform),role);}
            var map=source.GetComponent<BindingMap>();var gear=map.Require<BindingMap>("gearBrowser");var bag=gear.Require<BindingMap>("bagPane");var growth=map.Require<BindingMap>("bagGrowth");
            Field(gear,"template","NativeEquipmentTemplate");Field(growth,"item","NativeGrowthTemplate");Field(growth,"penguin","NativePlayerAvatar");Field(bag,"thumbnail","NativeEquipmentThumbnail");Field(map,"bagRow","NativeHeroBagRow");foreach(string key in new[]{"bagMain","bagSub0","bagSub1","bagSub2","bagSub3","bagScore"})Field(gear,key,"NativeStatRow");foreach(string key in new[]{"filter_all","filter_weapon","filter_helmet","filter_armor","filter_necklace","filter_ring","filter_boots","apply","remove","enhance","review"})Field(bag,key,"NativeSharedButton");
            var scroll=bag.Require<ScrollRect>("items");Add(scroll.viewport,"NativeEquipmentViewport");Add(scroll.content,"NativeEquipmentGridContent");var grid=growth.Require<GridLayoutGroup>("grid");Add((RectTransform)grid.transform,"NativeGrowthGridContent");Add((RectTransform)grid.transform.parent,"NativeGrowthViewport");
            foreach(var e in entries.ToArray())Add((RectTransform)e.Source.parent,"OwnerParentBoundary");return entries.ToArray();
        }
        static object Get(object o,string field){var f=o.GetType().GetField(field,BindingFlags.Instance|BindingFlags.NonPublic);Assert.That(f,Is.Not.Null,field);return f.GetValue(o);}
        static JObject Compare(JObject a,JObject b)
        {
            int axes=0;float maximum=0;
            void V(JToken x,JToken y,string p){var d=new Vector3();Assert.That(x.Count(),Is.EqualTo(y.Count()));for(int i=0;i<x.Count();i++){d[i]=y[i].Value<float>()-x[i].Value<float>();axes++;}maximum=Mathf.Max(maximum,d.magnitude);Assert.That(d.magnitude,Is.LessThanOrEqualTo(.003f),p);}
            void Box(JToken x,JToken y,string p){V(x["size"],y["size"],p+"/size");Exact(x["scale"],y["scale"],p+"/scale");foreach(string f in new[]{"world","relative"})for(int i=0;i<4;i++)V(x[f][i],y[f][i],p+"/"+f);}
            string Key(JToken x)=>x["id"]+":"+x["mode"]+":"+x["width"]+":"+x["height"];var old=((JArray)a["rows"]).ToDictionary(Key);var current=((JArray)b["rows"]).ToDictionary(Key);Assert.That(current.Keys,Is.EquivalentTo(old.Keys));Assert.That(current.Count,Is.EqualTo(a["rows"].Count()));
            foreach(var p in old){var x=p.Value;var y=current[p.Key];Box(x["rect"],y["rect"],p.Key);Box(x["parent"],y["parent"],p.Key+"/parent");Exact(x["state"],y["state"],p.Key+"/state");var rt=y["actualAnchors"];if(y["candidate"].Value<bool>())Assert.That(Axis(rt["min"][0].Value<float>(),rt["max"][0].Value<float>())&&Axis(rt["min"][1].Value<float>(),rt["max"][1].Value<float>()),Is.True,p.Key);}
            var oldFrames=((JArray)a["frames"]).ToDictionary(x=>x["mode"]+":"+x["width"]+":"+x["height"]);foreach(var f in b["frames"]){var prior=oldFrames[f["mode"]+":"+f["width"]+":"+f["height"]];Exact(prior["nativeGrid"],f["nativeGrid"],"GridDriver");Exact(prior["pageState"],f["pageState"],"PageState");Assert.That(f["clones"].Count(),Is.EqualTo(prior["clones"].Count()));for(int i=0;i<f["clones"].Count();i++){Box(prior["clones"][i]["rect"],f["clones"][i]["rect"],"NativeClone");Exact(prior["clones"][i]["kind"],f["clones"][i]["kind"],"NativeCloneKind");}}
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
