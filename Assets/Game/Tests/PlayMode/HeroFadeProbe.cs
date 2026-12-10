#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed class HeroFadeProbe
    {
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        const string ScopeSha="441c85fa3b9b9127c19c671296e91ab397513dda9a81e23213f98ef638caff59";
        const string PinsSha="0335a9524b5570c683ec4657d739b9672d1b009bc6bfd1b3278a7fa67b3bf0ad";
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_HERO_FADE_QA");
        [UnityTest,Timeout(300000)]public IEnumerator SamePickerExitTasksSettleBeforeGrowthAndMaterials()
        {
            string phase=Environment.GetEnvironmentVariable("ASTRAL_HERO_FADE_PHASE");Assert.That(new[]{"Before","After"},Does.Contain(phase));Assert.That(Path.IsPathRooted(Folder),Is.True);
            string scopeFile=Path.Combine(Folder,"Scope.json");Assert.That(Hash(scopeFile),Is.EqualTo(ScopeSha));var scope=Read(scopeFile);Pin(phase,scope);
            string file=Path.Combine(Folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));
            var frames=new JArray();var requests=new JArray();var result=new JObject{["complete"]=false,["phase"]=phase,["heroAssetSHA256"]=Hash(Asset("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab")),["runtimePins"]=Read(Path.Combine(Folder,"Pins.json"))[phase].DeepClone(),["frames"]=frames,["requests"]=requests,["method"]="Same real popupZoom/rotate/paintBack/change/cardZoom/rotate/paintBack/back chain as original104. Await exact existing UIPanelBase.Panels State.Transition Tasks; never issue another visibility request or invoke HideHeroPageAfterExitAsync. Then require same revision's host inactive and capture Growthlevel/promotion/skill and MaterialsEightColumns. Fixed frame settling is only native layout preparation, never the fade completion boundary.",["limits"]="Node geometry/state only. No original104 evidence modified or active-state waiver; no image/FX/audio/mesh/network acceptance."};Save(file,result);
            var nt=typeof(ArtifactCardProbe).GetNestedType("NarrowAssets",BindingFlags.NonPublic);var data=(IDisposable)Activator.CreateInstance(nt,I,null,new object[]{Environment.GetEnvironmentVariable("ASTRAL_HERO_OWN_DATA")},null);
            try
            {
                var heroes=(HomeHeroArt)Field(data,"Heroes");var art=(ArtifactArtCatalog)Field(data,"Artifacts");string statsFile=Environment.GetEnvironmentVariable("ASTRAL_HERO_OWN_STATS");Assert.That(Hash(statsFile),Is.EqualTo("938d3b1a5c247860d18cb99b56bb8812698c762afa652c44d37a8c46da27541e"));var stats=Read(statsFile);var hero=heroes.heroes.Single();hero.growth=stats["growth"].ToObject<global::AstralOath.Shared.Battle.BattleCatalogData.GrowthRow>();hero.awakeningSteps=stats["awakeningSteps"].ToObject<global::AstralOath.Shared.Battle.BattleCatalogData.AwakeningRow[]>();hero.skills=Array.Empty<HomeHeroArt.Skill>();Assert.That(typeof(HomeHeroArt.Hero).GetField("skeleton"),Is.Null);
                foreach(var ratio in scope["ratios"])
                {
                    var size=new Vector2Int((int)ratio[0],(int)ratio[1]);using var render=new AnchorRenderScope(size);render.Camera.enabled=false;
                    ((IDictionary)typeof(ArtifactUpProbe).GetField("Sources",S).GetValue(null)).Clear();var fixture=(IDisposable)Activator.CreateInstance(typeof(ArtifactUpProbe).GetNestedType("Fixture",BindingFlags.NonPublic),true);
                    try
                    {
                        yield return Wait((Task)Call(fixture,"OpenWithArt",render.Root.transform,heroes,art));yield return Layout();var root=(GameObject)Property(fixture,"Root");var map=root.GetComponent<BindingMap>();var binder=(HeroInventoryBinder)Field(fixture,"binder");var owner=Field(fixture,"artifacts");var page=(BindingMap)Field(owner,"heroPage");var painting=page.Require<GameObject>("painting");var popup=page.Require<GameObject>("popup");Silent(root);
                        var inventory=(ArtifactInventorySnapshot)Field(owner,"snapshot");inventory.artifacts.Single(x=>x.instanceId=="Target").heroInstanceId=null;inventory.artifacts.Single(x=>x.instanceId=="Spare0").heroInstanceId="Hero";Assert.That(art.Find(inventory.artifacts.Single(x=>x.instanceId=="Spare0").templateId).template.Stars,Is.EqualTo(3));Call(owner,"Refresh",false);yield return Layout();
                        map.Require<GameButton>("tabHeroes").onClick.Invoke();yield return Layout();var card=((IEnumerable)Field(binder,"bagCards")).Cast<object>().Single(x=>((HeroInventoryItem)Property(x,"Item")).instanceId=="Hero");var cardMap=((RectTransform)Field(card,"Root")).GetComponent<BindingMap>();cardMap.Require<GameButton>("bagArtifact").onClick.Invoke();yield return Transition(owner,popup,true);
                        page.Require<GameButton>("popupZoom").onClick.Invoke();yield return Transition(owner,painting,true);page.Require<GameButton>("rotate").onClick.Invoke();yield return Layout();page.Require<GameButton>("rotate").onClick.Invoke();yield return Layout();page.Require<GameButton>("paintBack").onClick.Invoke();yield return Transition(owner,popup,true);
                        page.Require<GameButton>("change").onClick.Invoke();yield return Layout();Assert.That(page.Require<GameObject>("picker").activeInHierarchy,Is.True);page.Require<GameButton>("cardZoom").onClick.Invoke();yield return Transition(owner,painting,true);page.Require<GameButton>("rotate").onClick.Invoke();yield return Layout();page.Require<GameButton>("paintBack").onClick.Invoke();yield return Layout();
                        page.Require<GameButton>("back").onClick.Invoke();int revision=(int)Field(owner,"heroPageRevision");var popupState=State(owner,popup);var paintingState=State(owner,painting);var popupTask=(Task<bool>)Field(popupState,"Transition");var paintingTask=(Task<bool>)Field(paintingState,"Transition");
                        requests.Add(new JObject{["width"]=size.x,["height"]=size.y,["observedHostActiveAtRequest"]=page.gameObject.activeSelf,["observedPaintingActiveAtRequest"]=painting.activeSelf,["observedPopupPending"]=!popupTask.IsCompleted,["observedPaintingPending"]=!paintingTask.IsCompleted,["popupDesiredVisible"]=(bool)Field(popupState,"Visible"),["paintingDesiredVisible"]=(bool)Field(paintingState,"Visible")});Save(file,result);
                        Assert.That((bool)Field(popupState,"Visible"),Is.False);Assert.That((bool)Field(paintingState,"Visible"),Is.False);
                        yield return Wait(popupTask);yield return Wait(paintingTask);Assert.That(popupTask.Result&&paintingTask.Result,Is.True);
                        double deadline=Time.realtimeSinceStartupAsDouble+5;while(page.gameObject.activeSelf&&Time.realtimeSinceStartupAsDouble<deadline)yield return null;
                        Assert.That((int)Field(owner,"heroPageRevision"),Is.EqualTo(revision));Assert.That(State(owner,popup),Is.SameAs(popupState));Assert.That(State(owner,painting),Is.SameAs(paintingState));Assert.That(Field(popupState,"Transition"),Is.SameAs(popupTask));Assert.That(Field(paintingState,"Transition"),Is.SameAs(paintingTask));Assert.That(page.gameObject.activeSelf,Is.False);Assert.That(popup.activeSelf||painting.activeSelf,Is.False);Assert.That(popup.GetComponent<CanvasGroup>().alpha,Is.Zero);Assert.That(painting.GetComponent<CanvasGroup>().alpha,Is.Zero);Record("PickerExitSettled");
                        var growth=map.Require<BindingMap>("growth");var bag=map.Require<BindingMap>("bagGrowth");var food=Enumerable.Range(0,3).Select(i=>new HeroGrowthItem{itemId="OwnFood"+i,name="企鹅",icon=new[]{"icon_ma_m8011","icon_ma_m8021","icon_ma_m8031"}[i],category="material",subcategory="growth",action="level",rarity=i+1,value=500,gold=100,quantity=100}).ToArray();var bloom=new HeroGrowthItem{itemId="OwnBloom",name="晋升素材",icon=food[0].icon,category="material",subcategory="growth",action="bloom",rarity=3,value=1,gold=100,quantity=100};
                        Set(binder,"selected",new HeroInventoryItem{instanceId="Hero",templateId="c1001",level=1,stars=3});Set(binder,"growthState",new HeroGrowthState{instanceId="Hero",heroId="c1001",level=1,stars=3,levelCap=30,starLevelCaps=new[]{15,20,30,40,50,60},gold=10000000,levels=Enumerable.Range(1,60).Select(i=>new HeroGrowthLevel{level=i,xp=150}).ToArray(),items=food.Append(bloom).ToArray(),awakeningSteps=Array.Empty<HeroGrowthAwakening>(),skills=Array.Empty<HeroGrowthSkill>(),promotion=new HeroGrowthPromotion{itemId=bloom.itemId,quantity=12,gold=1200}});Activate(growth.transform,root.transform);growth.Require<GameObject>("page").SetActive(true);
                        foreach(string section in new[]{"level","promotion","skill"}){Set(binder,"section",section);Call(binder,"PaintGrowth");yield return Layout();Record("Growth"+section);}
                        growth.Require<GameObject>("page").SetActive(false);Activate(bag.transform,root.transform);Set(binder,"bagGrid",bag.Require<GridLayoutGroup>("grid"));var tab=typeof(HeroInventoryBinder).GetField("tab",I);tab.SetValue(binder,Enum.Parse(tab.FieldType,"Materials"));Set(binder,"materialFilter","all");Set(binder,"growthBagState",new HeroGrowthBagState{items=food.Concat(Enumerable.Range(3,13).Select(i=>new HeroGrowthItem{itemId="OwnFood"+i,name="企鹅",icon=food[0].icon,category="material",subcategory="growth",action="level",rarity=1,value=500,quantity=i})).ToArray()});Call(binder,"PaintGrowthBag");Call(binder,"FitGrowthGrids");yield return Layout();Record("MaterialsEightColumns");Assert.That((int)Field(fixture,"Requests"),Is.Zero);
                        void Record(string state)
                        {
                            Assert.That(page.gameObject.activeSelf||painting.activeInHierarchy,Is.False,"Same completed exit remains hidden at "+state);var frame=new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["hostActive"]=page.gameObject.activeSelf,["popupActive"]=popup.activeSelf,["paintingActive"]=painting.activeSelf,["paintingAlpha"]=painting.GetComponent<CanvasGroup>().alpha,["popupAlpha"]=popup.GetComponent<CanvasGroup>().alpha,["paintingImage"]=Node(render,page.Require<Image>("paintingImage").rectTransform,root.transform),["popupTaskCompleted"]=popupTask.IsCompletedSuccessfully,["paintingTaskCompleted"]=paintingTask.IsCompletedSuccessfully,["samePopupTask"]=ReferenceEquals(Field(popupState,"Transition"),popupTask),["samePaintingTask"]=ReferenceEquals(Field(paintingState,"Transition"),paintingTask)};frames.Add(frame);Save(file,result);
                        }
                    }
                    finally{fixture.Dispose();}
                }
                Assert.That(frames.Count,Is.EqualTo(20));Assert.That(requests.Count,Is.EqualTo(4));Pin(phase,scope);result["complete"]=true;Save(file,result);
                if(phase=="After")typeof(HeroOwnAfterProbe).GetMethod("Compare",S).Invoke(null,new object[]{Read(Path.Combine(Folder,"Before","Geometry.json"))["frames"],frames,"settledFrames"});
            }
            finally{Save(file,result);data.Dispose();}
        }
        static void Pin(string phase,JObject scope)
        {
            string file=Path.Combine(Folder,"Pins.json");Assert.That(Hash(file),Is.EqualTo(PinsSha));var pins=Read(file);foreach(var p in ((JObject)pins[phase]).Properties())Assert.That(Hash(Asset(p.Name)),Is.EqualTo((string)p.Value),phase+"/runtime closure");
            if(phase=="Before")typeof(HeroOwnProbe).GetMethod("Pin",S).Invoke(null,new object[]{scope});else typeof(HeroOwnAfterProbe).GetMethod("PinAfter",S).Invoke(null,new object[]{scope});
        }
        static object State(object owner,GameObject panel){var states=(IDictionary)Field(Field(owner,"panels"),"states");Assert.That(states.Contains(panel),Is.True);return states[panel];}
        static IEnumerator Transition(object owner,GameObject panel,bool visible){var state=State(owner,panel);Assert.That((bool)Field(state,"Visible"),Is.EqualTo(visible));var task=(Task<bool>)Field(state,"Transition");yield return Wait(task);Assert.That(task.Result,Is.True);Assert.That(Field(state,"Transition"),Is.SameAs(task));Assert.That(panel.activeSelf,Is.EqualTo(visible));}
        static IEnumerator Wait(Task task){double end=Time.realtimeSinceStartupAsDouble+10;while(!task.IsCompleted&&Time.realtimeSinceStartupAsDouble<end)yield return null;Assert.That(task.IsCompleted,Is.True,"Exact existing task must complete before deadline");task.GetAwaiter().GetResult();}
        static IEnumerator Layout(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static void Activate(Transform node,Transform root){var stack=new System.Collections.Generic.Stack<GameObject>();for(;node&&node!=root;node=node.parent)stack.Push(node.gameObject);foreach(var go in stack)go.SetActive(true);}
        static void Silent(GameObject root){foreach(var b in root.GetComponentsInChildren<GameButton>(true))b.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var a in root.GetComponentsInChildren<AudioSource>(true)){a.enabled=false;a.Stop();a.clip=null;}}
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static object Property(object value,string name)=>value.GetType().GetProperty(name,I).GetValue(value);
        static object Call(object value,string name,params object[] args)=>value.GetType().GetMethod(name,I).Invoke(value,args);
        static void Set(object value,string name,object data)=>value.GetType().GetField(name,I).SetValue(value,data);
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)=>(JObject)typeof(HeroOwnProbe).GetMethod("Node",S).Invoke(null,new object[]{render,rect,root});
        static string Asset(string path)=>Path.IsPathRooted(path)?path:Path.Combine(Application.dataPath,"..",path);
        static JObject Read(string path)=>JObject.Parse(File.ReadAllText(path));
        static string Hash(string path){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
        static void Save(string path,JObject value)=>File.WriteAllText(path,value.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
