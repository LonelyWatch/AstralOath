#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Home;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Extra small-tree boundaries for the four foreign placements. The original31 probe stays frozen.
    public sealed class HeroCacheProbe
    {
        const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,S=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        static readonly Type Original=typeof(HeroOwnProbe),Up=typeof(ArtifactUpProbe),Tail=typeof(TowerTailProbe);
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_HERO_CACHE_QA");
        [UnityTest,Timeout(300000)]
        public IEnumerator OriginalForeignTreesAndFirstNaturalFactoriesRetainTheirGeometry()
        {
            Assert.That(Path.IsPathRooted(Folder),Is.True);string phase=Environment.GetEnvironmentVariable("ASTRAL_HERO_CACHE_PHASE")??"Before";Assert.That(new[]{"Before","After"},Does.Contain(phase));
            var scope=(JObject)CallStatic(Original,"Scope");if(phase=="Before")CallStatic(Original,"Pin",scope);
            string file=Path.Combine(Folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));
            var rows=new JArray();var result=new JObject{["complete"]=false,["rows"]=rows,["method"]="Four original foreign placement small trees plus first actual Materials/Tools/Potion factories. Original31 Before remains unchanged. No rect initialization or extra native layout calls; sourceMap plus full instance address; strict scale/style and .003 world/size."};Save(file,result);
            var type=typeof(ArtifactCardProbe).GetNestedType("NarrowAssets",BindingFlags.NonPublic);var data=(IDisposable)Activator.CreateInstance(type,I,null,new object[]{Environment.GetEnvironmentVariable("ASTRAL_HERO_OWN_DATA")},null);
            try
            {
                var heroes=(HomeHeroArt)Field(data,"Heroes");var art=(ArtifactArtCatalog)Field(data,"Artifacts");var stats=JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("ASTRAL_HERO_OWN_STATS")));var hero=heroes.heroes.Single();hero.growth=stats["growth"].ToObject<global::AstralOath.Shared.Battle.BattleCatalogData.GrowthRow>();hero.awakeningSteps=stats["awakeningSteps"].ToObject<global::AstralOath.Shared.Battle.BattleCatalogData.AwakeningRow[]>();hero.skills=Array.Empty<HomeHeroArt.Skill>();
                foreach(var ratio in scope["ratios"])
                {
                    var size=new Vector2Int((int)ratio[0],(int)ratio[1]);using var render=new AnchorRenderScope(size);render.Camera.enabled=false;var sourceMap=(IDictionary)Up.GetField("Sources",S).GetValue(null);sourceMap.Clear();var ft=Up.GetNestedType("Fixture",BindingFlags.NonPublic);var fixture=(IDisposable)Activator.CreateInstance(ft,true);
                    try
                    {
                        yield return Await((Task)Call(fixture,"OpenWithArt",render.Root.transform,heroes,art));yield return Settle();var root=(GameObject)Property(fixture,"Root");CallStatic(Original,"Silent",root);var map=root.GetComponent<BindingMap>();var actual=(Dictionary<string,RectTransform>)CallStatic(Original,"Resolve",root,scope);var binder=(HeroInventoryBinder)Field(fixture,"binder");
                        foreach(var target in scope["targets"].Where(t=>((string)t["key"]).StartsWith("instance:",StringComparison.Ordinal)))Capture("Authored",(string)target["key"],actual[(string)target["key"]]);
                        var growth=map.Require<BindingMap>("growth");var bag=map.Require<BindingMap>("bagGrowth");var foods=Enumerable.Range(0,16).Select(i=>new HeroGrowthItem{itemId="OwnFood"+i,name="企鹅",icon="icon_ma_m8011",category="material",subcategory="growth",action="level",rarity=1,value=500,gold=100,quantity=100}).ToArray();var bloom=new HeroGrowthItem{itemId="OwnBloom",name="晋升素材",icon=foods[0].icon,category="material",subcategory="growth",action="bloom",rarity=3,value=1,gold=100,quantity=100};
                        var state=new HeroGrowthState{instanceId="Hero",heroId="c1001",level=1,stars=3,levelCap=30,starLevelCaps=new[]{15,20,30,40,50,60},gold=10000000,levels=Enumerable.Range(1,60).Select(i=>new HeroGrowthLevel{level=i,xp=150}).ToArray(),items=foods.Take(3).Append(bloom).ToArray(),awakeningSteps=Array.Empty<HeroGrowthAwakening>(),skills=Array.Empty<HeroGrowthSkill>(),promotion=new HeroGrowthPromotion{itemId=bloom.itemId,quantity=12,gold=1200}};
                        Set(binder,"selected",new HeroInventoryItem{instanceId="Hero",templateId="c1001",level=1,stars=3});Set(binder,"growthState",state);CallStatic(Original,"Activate",growth.transform,root.transform);growth.Require<GameObject>("page").SetActive(true);Set(binder,"section","promotion");Call(binder,"PaintGrowth");yield return Settle();Capture("Promotion","SelectedOffering",(RectTransform)growth.Require<Image>("promotionIcon").transform.parent);
                        growth.Require<GameObject>("page").SetActive(false);CallStatic(Original,"Activate",bag.transform,root.transform);Set(binder,"bagGrid",bag.Require<GridLayoutGroup>("grid"));CallStatic(Original,"SetTab",binder,"Materials");Set(binder,"materialFilter","all");Set(binder,"growthBagState",new HeroGrowthBagState{items=foods});Call(binder,"PaintGrowthBag");Call(binder,"FitGrowthGrids");yield return Settle();var material=((IEnumerable)Field(binder,"itemTiles")).Cast<GameObject>().First();CallStatic(Original,"Map",bag.Require<BindingMap>("item").gameObject,material);Capture("MaterialsFirst","GrowthCard",(RectTransform)material.transform);
                        var potion=new HeroGrowthItem{itemId="OwnPotion",name="晋升药水",icon=foods[0].icon,category="tool",subcategory="all",action="ascend",rarity=4,value=6,quantity=1};CallStatic(Original,"SetTab",binder,"Tools");Set(binder,"growthBagState",new HeroGrowthBagState{items=new[]{potion}});Call(binder,"PaintGrowthBag");yield return Settle();var tool=((IEnumerable)Field(binder,"itemTiles")).Cast<GameObject>().Single();CallStatic(Original,"Map",bag.Require<BindingMap>("item").gameObject,tool);Capture("ToolsFirst","GrowthCard",(RectTransform)tool.transform);bag.Require<GameButton>("use").onClick.Invoke();var picker=map.Require<BindingMap>("bagPotionPicker");yield return (IEnumerator)CallStatic(Original,"Visible",picker.gameObject);yield return Settle();var tile=((IEnumerable)Field(binder,"potionTiles")).Cast<GameObject>().Single();CallStatic(Original,"Map",picker.Require<BindingMap>("tile").gameObject,tile);Capture("PotionFirst","HeroChoice",(RectTransform)tile.transform);picker.Require<GameButton>("cancel").onClick.Invoke();yield return (IEnumerator)CallStatic(Original,"Hidden",picker.gameObject);Assert.That((int)Field(fixture,"Requests"),Is.Zero);Save(file,result);
                        void Capture(string stateName,string key,RectTransform target)
                        {
                            var nodes=target.GetComponentsInChildren<RectTransform>(true);Assert.That(nodes.Length,Is.GreaterThan(1));var tree=new JArray(nodes.Select(n=>(JToken)Tail.GetMethod("Node",S).Invoke(null,new object[]{render,n,root.transform})));foreach(JObject node in tree)node.Remove("nativeHeightScale");
                            var owners=new JArray(target.GetComponentsInChildren<AuthoredHeightLayout>(true).Select(owner=>{var content=(RectTransform)typeof(AuthoredHeightLayout).GetField("content",I).GetValue(owner);Assert.That(content&&content.parent==owner.transform,Is.True);return new JObject{["ownerPath"]=Address(owner.transform,root.transform),["contentPath"]=Address(content,root.transform),["authoredHeight"]=owner.AuthoredHeight,["enabled"]=owner.enabled,["active"]=owner.isActiveAndEnabled,["persistent"]=EditorUtility.IsPersistent(owner)};}));
                            rows.Add(new JObject{["width"]=size.x,["height"]=size.y,["state"]=stateName,["placement"]=key,["tree"]=tree,["heightOwners"]=owners});Save(file,result);
                        }
                    }
                    finally{fixture.Dispose();}
                }
                Assert.That(rows.Count,Is.EqualTo(32));result["complete"]=true;Save(file,result);
                if(phase=="After")Compare(JObject.Parse(File.ReadAllText(Path.Combine(Folder,"Before","Geometry.json"))),result);
            }
            finally{Save(file,result);data.Dispose();}
        }
        static void Compare(JToken a,JToken b,string label="cache")
        {
            Assert.That(b,Is.Not.Null,label);if(a is JObject obj){Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);if(obj["corners"]!=null&&obj["size"]!=null&&obj["identity"]!=null){Compare(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);foreach(string key in new[]{"pivot","rotation","scale"})Compare(a[key],b[key],label+"/"+key);return;}foreach(var p in obj.Properties())Compare(p.Value,b[p.Name],label+"/"+p.Name);return;}if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),label);for(int i=0;i<array.Count;i++)Compare(array[i],b[i],label+"/"+i);return;}if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),label);else Assert.That(JToken.DeepEquals(a,b),Is.True,label);
        }
        static void Point(JToken a,JToken b,string label)=>Assert.That(Vector2.Distance(new Vector2((float)a["x"],(float)a["y"]),new Vector2((float)b["x"],(float)b["y"])),Is.LessThanOrEqualTo(.003f),label);
        static string Address(Transform t,Transform root)=>t==root?"":Address(t.parent,root)+"/"+t.name+"["+t.GetSiblingIndex()+"]";
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static object Property(object value,string name)=>value.GetType().GetProperty(name,I).GetValue(value);
        static void Set(object value,string name,object data)=>value.GetType().GetField(name,I).SetValue(value,data);
        static object Call(object value,string name,params object[] args)=>value.GetType().GetMethod(name,I).Invoke(value,args);
        static object CallStatic(Type type,string name,params object[] args)=>type.GetMethod(name,S).Invoke(null,args);
        static IEnumerator Await(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static void Save(string file,JObject result)=>File.WriteAllText(file,result.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
