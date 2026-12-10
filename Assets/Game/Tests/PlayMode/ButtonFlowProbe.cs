#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ButtonFlowProbe
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        const BindingFlags Statics=BindingFlags.Static|BindingFlags.NonPublic;
        const string Asset="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_BUTTON_FLOW_QA");
        [UnityTest,Timeout(120000)]
        public IEnumerator ActualLayoutAndDisplayCallbacksPublishResponsiveButtonParents()
        {
            Assert.That(Application.isPlaying,Is.True);Assert.That(string.IsNullOrWhiteSpace(Folder),Is.False);string scopeFile=Path.Combine(Folder,"Scope.json");Assert.That(Hash(scopeFile),Is.EqualTo("b11eefd7451e22538246d9d26f4de8f706a852bc482a4b03ad499fa3c956113a"));var spec=JObject.Parse(File.ReadAllText(scopeFile));Assert.That(spec["targets"].Count(),Is.EqualTo(11));string phase=Environment.GetEnvironmentVariable("ASTRAL_BUTTON_FLOW_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            string run=Path.Combine(Folder,phase+DateTime.UtcNow.ToString("yyyyMMddHHmmss",CultureInfo.InvariantCulture)+Guid.NewGuid().ToString("N").Substring(0,8));Directory.CreateDirectory(run);string manifest=Path.Combine(run,phase+".json");File.WriteAllBytes(Path.Combine(run,"Hero.prefab"),File.ReadAllBytes(Asset));File.WriteAllBytes(Path.Combine(run,"Hero.prefab.meta"),File.ReadAllBytes(Asset+".meta"));string sourceSha=Hash(Asset),metaSha=Hash(Asset+".meta");var owners=new JArray();var proof=new JObject{["phase"]=phase,["complete"]=false,["sourceSha256"]=sourceSha,["metaSha256"]=metaSha,["owners"]=owners,["method"]="Actual HeroInventory.Attach and exact View.LayoutGrowthPage/LayoutGrowthSkillCosts/LayoutPotionPicker plus real Binder.PaintTraining(level/promotion), PaintWornFilters(ability/level), FitGrowthGrids. Fixed memory-only metadata/state; no OpenAsync/API/network/economy/portrait/skeleton upload. This is explicitly the real Tick's layout/display portion, not a complete natural business opening or full portrait Tick. Original saved source identities, sibling-index/component mapping and all root BindingMap references checked. Only node geometry, no PNG/audio/fontmesh/glyph."};Save();
            var codePins=new JObject();int codeIndex=0;foreach(string path in new[]{"HeroInventory.cs","HeroInventoryBinder.Growth.cs","HeroInventoryBinder.GrowthBag.cs","HeroInventoryBinder.GrowthPresentation.cs","HeroInventoryBinder.WornBag.cs"}){string source="Assets/Game/Modules/Home/Scripts/"+path;codePins[source]=Hash(source);File.WriteAllBytes(Path.Combine(run,"Callback"+codeIndex+++".cs"),File.ReadAllBytes(source));}proof["callbackSourcePins"]=codePins;Save();
            var saved=AssetDatabase.LoadAssetAtPath<GameObject>(Asset);var sources=spec["targets"].ToDictionary(t=>(string)t["role"],t=>Resolve(saved,(JObject)t));
            foreach(var ratio in spec["ratios"])
            {
                using var canvas=new AnchorRenderScope(new Vector2Int((int)ratio[0],(int)ratio[1]));canvas.Camera.enabled=false;var safe=AnchorRenderScope.Box(canvas.Root.transform,"FlowSafe",Vector2.zero,Vector2.zero);safe.anchorMin=Vector2.zero;safe.anchorMax=Vector2.one;safe.offsetMin=safe.offsetMax=Vector2.zero;var host=(GameObject)PrefabUtility.InstantiatePrefab(saved,safe);var art=ScriptableObject.CreateInstance<HomeHeroArt>();
                try
                {
                    Silent(host);var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[]{host});var map=host.GetComponent<BindingMap>();int refs=(int)typeof(RosterPageProbe).GetMethod("VerifyMap",Statics).Invoke(null,new object[]{saved.GetComponent<BindingMap>(),map,saved.transform,host.transform});var actual=sources.ToDictionary(p=>p.Key,p=>At(saved.transform,host.transform,p.Value.transform));var growth=map.Require<BindingMap>("growth");var bag=map.Require<BindingMap>("bagGrowth");var picker=map.Require<BindingMap>("bagPotionPicker");
                    var hero=new HomeHeroArt.Hero{id="c1001",name="Flow Hero",elementId="fire",heroClass="soul_weaver",zodiac="virgo",growth=new BattleCatalogData.GrowthRow{id="c1001",nativeStars=3,attackCoefficientMilli=1000,healthCoefficientMilli=1000,defenseCoefficientMilli=1000,speedMilli=100000}};art.heroes=new[]{hero};var texts=(ILocaleService)Activator.CreateInstance(typeof(FilterSortLife).GetNestedType("Texts",BindingFlags.NonPublic),true);var imageScope=global::AstralOath.Editor.TestCharacterArt.Scope(view.Root);
                    var imageArt=global::AstralOath.Editor.TestCharacterArt.Open(imageScope);
                    var binder=new HeroInventoryBinder(view, art, imageArt,texts,_=>throw new InvalidOperationException("No callback probe reads"),()=>throw new InvalidOperationException("No callback probe navigation"));
                    typeof(HeroInventoryBinder).GetField("images",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).SetValue(binder,new HeroArtImages(imageArt,imageScope));
                    Set(binder,"growth",growth);Set(binder,"growthBag",bag);Set(binder,"bagGrid",bag.Require<GridLayoutGroup>("grid"));Set(binder,"growthState",new HeroGrowthState{instanceId="FlowInstance",heroId="c1001",level=1,stars=3,levelCap=30,gold=100000,levels=new[]{new HeroGrowthLevel{level=1,xp=100}},items=Array.Empty<HeroGrowthItem>(),awakeningSteps=Array.Empty<HeroGrowthAwakening>(),skills=Array.Empty<HeroGrowthSkill>(),starLevelCaps=new[]{10,20,30,40,50,60}});
                    Set(binder,"wornFilters",typeof(HeroInventory).GetProperty("WornFilters",Hidden).GetValue(view));var caption=(GameText)typeof(HeroInventory).GetMethod("BagCaption",Hidden).Invoke(view,new object[]{"Sort"});var states=new JArray();owners.Add(new JObject{["width"]=(int)ratio[0],["height"]=(int)ratio[1],["bindingReferencesVerified"]=refs,["states"]=states});
                    foreach(var stage in new[]{("Level","level",false,false), ("Promotion","promotion",false,false), ("GrowthInset","level",true,false), ("SkillCosts","level",true,false), ("Bag","bag",false,false), ("BagInset","bag",true,false), ("Potion","potion",false,false), ("PotionInset","potion",true,false), ("SortAbility","sort",false,true), ("SortLevel","sort",false,false), ("Restored","level",false,false)})
                    {
                        bool inset=stage.Item3;safe.offsetMin=inset?new Vector2(31,97):Vector2.zero;safe.offsetMax=inset?new Vector2(-47,-111):Vector2.zero;Field(growth,"page").gameObject.SetActive(stage.Item2 is "level" or "promotion");bag.gameObject.SetActive(stage.Item2=="bag");picker.gameObject.SetActive(stage.Item2=="potion");
                        if(stage.Item2 is "level" or "promotion"){foreach(string key in new[]{"page","training","awakeningPage","skillPage"})Activate(Field(growth,key),host.transform);Set(binder,"section",stage.Item2);Call(view,"LayoutGrowthPage",growth);Call(binder,"PaintTraining",hero);Call(view,"LayoutGrowthSkillCosts",growth,stage.Item1=="SkillCosts",5);}
                        if(stage.Item2=="bag"){Activate(bag.transform,host.transform);Call(binder,"FitGrowthGrids");}
                        if(stage.Item2=="potion"){Activate(picker.transform,host.transform);Call(view,"LayoutPotionPicker",picker);}
                        if(stage.Item2=="sort"){Activate(caption.transform,host.transform);Set(binder,"wornSort",stage.Item4?"ability":"level");Call(binder,"PaintWornFilters");}
                        Call(view,"FitEquipmentLayout");canvas.Layer();var immediateCaption=Measure(caption.rectTransform);Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
                        var skillParent=(RectTransform)actual["SkillSubmit"].parent;var fitter=skillParent.GetComponent<AspectRatioFitter>();Assert.That(fitter,Is.Not.Null);if(skillParent.gameObject.activeInHierarchy)Assert.That(skillParent.rect.width,Is.EqualTo(skillParent.rect.height*fitter.aspectRatio).Within(.003),"Real HeightControlsWidth must settle before sampling; no assigned width/height");
                        var rows=new JArray(actual.Select(p=>new JObject{["role"]=p.Key,["root"]=Measure(p.Value),["parent"]=Measure((RectTransform)p.Value.parent)}));var grid=bag.Require<GridLayoutGroup>("grid");states.Add(new JObject{["state"]=stage.Item1,["safe"]=Measure(safe),["growthPage"]=Measure((RectTransform)Field(growth,"page")),["skillColumn"]=Measure(skillParent),["rows"]=rows,["sortCaptionImmediate"]=immediateCaption,["sortCaptionSettled"]=Measure(caption.rectTransform),["sortCaptionLayouts"]=new JArray(caption.GetComponentsInParent<HorizontalLayoutGroup>(true).Select(l=>new JObject{["enabled"]=l.enabled,["controlWidth"]=l.childControlWidth,["forceWidth"]=l.childForceExpandWidth})),["bagGrid"]=new JObject{["cellSize"]=V(grid.cellSize),["spacing"]=V(grid.spacing)},["isolation"]="All growth layout regions may coexist in this layout-only seam; original cost rows are not prewarmed, no alpha override."});
                    }
                    Assert.That(states.Select(s=>(float)s["skillColumn"]["size"][1]).Distinct().Count(),Is.GreaterThan(1),"Actual growth callback must observe changed parent height; do not treat old untouched design SD as fixed.");Save();
                    JObject Measure(RectTransform rect){var parent=rect.parent as RectTransform;return new JObject{["size"]=V(rect.rect.size),["parentSize"]=parent?V(parent.rect.size):null,["parentLocalPivot"]=parent?V(parent.InverseTransformPoint(rect.position)):null,["corners"]=new JArray(canvas.Corners(rect).Select(v=>(JToken)V(v))),["anchorMin"]=V(rect.anchorMin),["anchorMax"]=V(rect.anchorMax),["pivot"]=V(rect.pivot),["scale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["rotation"]=new JArray(rect.localRotation.x,rect.localRotation.y,rect.localRotation.z,rect.localRotation.w),["activeSelf"]=rect.gameObject.activeSelf,["active"]=rect.gameObject.activeInHierarchy};}
                }
                finally{Object.DestroyImmediate(host);Object.DestroyImmediate(art);Object.DestroyImmediate(safe.gameObject);}
                yield return null;
            }
            Assert.That(Hash(Asset),Is.EqualTo(sourceSha));Assert.That(Hash(Asset+".meta"),Is.EqualTo(metaSha));proof["complete"]=true;Save();if(phase=="After"){string file=(string)JObject.Parse(File.ReadAllText(Path.Combine(Folder,"BeforeLatest.json")))["manifest"];typeof(CommonButtonProbe).GetMethod("Compare",Statics).Invoke(null,new object[]{proof,JObject.Parse(File.ReadAllText(file))});Save();}File.WriteAllText(Path.Combine(Folder,phase+"Latest.json"),new JObject{["manifest"]=manifest,["sha256"]=Hash(manifest)}.ToString());
            void Save()=>File.WriteAllText(manifest,proof.ToString(Formatting.None));
        }
        static GameButton Resolve(GameObject source,JObject spec){Transform node=source.transform;foreach(int index in ((JArray)spec["address"]).Values<int>())node=node.GetChild(index);Assert.That(PathOf(node,source.transform),Is.EqualTo((string)spec["path"]));var button=node.GetComponent<GameButton>();Assert.That(button,Is.Not.Null);var original=PrefabUtility.GetCorrespondingObjectFromOriginalSource(button);if(!original)original=button;Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original,out string guid,out long id),Is.True);Assert.That(guid+":"+id.ToString(CultureInfo.InvariantCulture),Is.EqualTo((string)spec["sourceButtonIdentity"]));return button;}
        static Transform Field(BindingMap map,string key){var value=map.Require<Object>(key);return value is GameObject go?go.transform:((Component)value).transform;}
        static void Set(object target,string key,object value)=>target.GetType().GetField(key,Hidden).SetValue(target,value);
        static object Call(object target,string key,params object[] values)=>target.GetType().GetMethod(key,Hidden).Invoke(target,values);
        static RectTransform At(Transform saved,Transform clone,Transform node)=>(RectTransform)typeof(RosterPageProbe).GetMethod("At",Statics).Invoke(null,new object[]{saved,clone,node});
        static void Activate(Transform node,Transform stop){for(var t=node;t;t=t.parent){t.gameObject.SetActive(true);if(t==stop)break;}}
        static void Silent(GameObject root){foreach(var b in root.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var a in root.GetComponentsInChildren<AudioSource>(true)){a.playOnAwake=false;a.Stop();a.clip=null;a.mute=true;}}
        static JArray V(Vector2 v)=>new JArray(v.x,v.y);
        static string PathOf(Transform node,Transform root){var path=new Stack<string>();for(;node!=root;node=node.parent)path.Push(node.name);path.Push(root.name);return string.Join("/",path);}
        static string Hash(string file){using var h=SHA256.Create();return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(file))).Replace("-",string.Empty).ToLowerInvariant();}
    }
}
#endif
