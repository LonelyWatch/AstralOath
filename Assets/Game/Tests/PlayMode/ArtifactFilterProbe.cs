#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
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
    public sealed class ArtifactFilterProbe
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Guid="5df659e978850ac4abd5aaa2b21c121a";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Up=typeof(ArtifactUpProbe);
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)};
        static readonly string[] Entries={"BagSort","ReplacementSort"},States={"Default","Three","Multiple","Options","GrowthEmpty","AttackDown","AttackUp","Name","Reopened"};
        [UnityTest,Timeout(240000)]
        public IEnumerator RealArtifactOptionsThroughBagAndReplacementSort()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_FILTER_QA");Assert.That(Path.IsPathRooted(folder),Is.True);Assert.That(HashFile(Path.Combine(folder,"Scope.json")),Is.EqualTo("a411f429f32473d2728940b43464244f262c462c0ee92e537f25bd905661d88e"));var scope=JObject.Parse(File.ReadAllText(Path.Combine(folder,"Scope.json")));var ids=scope["targets"].Select(x=>(string)x["id"]).ToArray();Assert.That(ids.Distinct().Count(),Is.EqualTo(42));
            string phase=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_FILTER_PHASE")=="After"?"After":"Before";JObject before=null;if(phase=="After"){string baseline=Path.Combine(folder,"Before","Geometry.json");Assert.That(HashFile(baseline),Is.EqualTo("d096adde0021a484ebc8ff3e59add9d740738f0bd6185d5bf194c4ec61e6cab9"));before=JObject.Parse(File.ReadAllText(baseline));Assert.That((bool)before["complete"],Is.True);}
            string file=Path.Combine(folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));
            var narrow=typeof(ArtifactCardProbe).GetNestedType("NarrowAssets",BindingFlags.NonPublic);var data=Activator.CreateInstance(narrow,I,null,new object[]{Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_FILTER_DATA")},null);
            try
            {
                var heroes=(HomeHeroArt)Field(data,"Heroes");var art=(ArtifactArtCatalog)Field(data,"Artifacts");var frames=new JArray();var rows=new JArray();var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["sourceSHA256"]=HashFile(Asset(Hero)),["targets"]=JArray.FromObject(ids),["boundary"]="Actual fullHeroInventory and low-memory originalmetadata. Real bagSort and replacement.sort callbacks; selectedrarities/options/order/reverse/close-reopen. Node-only; no fullHomeHeroArt, mesh, model, screenshot, audio, API or economic writes. Native sharedCard/picker/detail/scroll parents remain boundaries; no fake compatible5star in knight picker."};Save(file,result);
                foreach(var size in Sizes)
                {
                    using var render=new AnchorRenderScope(size);render.Camera.enabled=false;var type=Up.GetNestedType("Fixture",BindingFlags.NonPublic);var fixture=Activator.CreateInstance(type,true);
                    try
                    {
                        var open=(System.Threading.Tasks.Task)type.GetMethod("OpenWithArt",I).Invoke(fixture,new object[]{render.Root.transform,heroes,art});while(!open.IsCompleted)yield return null;open.GetAwaiter().GetResult();
                        var root=(GameObject)type.GetProperty("Root",I).GetValue(fixture);var map=root.GetComponent<BindingMap>();var owner=Field(fixture,"artifacts");var page=(BindingMap)Field(owner,"heroPage");var filter=(BindingMap)Field(owner,"listOptionsView");
                        foreach(var button in root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                        var targets=filter.GetComponentsInChildren<RectTransform>(true).Where(rect=>(string)Identity(rect)["guid"]==Guid&&ids.Contains((string)Identity(rect)["fileID"])).ToDictionary(rect=>(string)Identity(rect)["fileID"]);Assert.That(targets.Keys,Is.EquivalentTo(ids));
                        foreach(string entry in Entries)
                        {
                            map.Require<GameButton>("tabHeroes").onClick.Invoke();yield return Settle();map.Require<GameButton>("tabArtifacts").onClick.Invoke();yield return Settle();
                            if(entry=="ReplacementSort")
                            {
                                var snapshot=(ArtifactInventorySnapshot)Field(owner,"snapshot");snapshot.artifacts.Single(x=>x.instanceId=="Target").heroInstanceId=null;snapshot.artifacts.Single(x=>x.instanceId=="Spare0").heroInstanceId="Hero";
                                map.Require<GameButton>("tabHeroes").onClick.Invoke();yield return Settle();map.Require<GameButton>("tabArtifacts").onClick.Invoke();yield return Settle();yield return Select(owner,map.Require<ScrollRect>("artifactItems"),"Spare0");map.Require<GameButton>("artifactChange").onClick.Invoke();yield return Visible(page.Require<GameObject>("picker"));
                            }
                            var sort=entry=="BagSort"?map.Require<GameButton>("artifactSort"):page.Require<GameButton>("sort");Assert.That(sort.isActiveAndEnabled&&sort.IsInteractable(),Is.True);sort.onClick.Invoke();yield return Visible(filter.gameObject);
                            var options=Field(owner,entry=="BagSort"?"bagOptions":"pickerOptions");
                            foreach(string state in States)
                            {
                                if(state=="Reopened"){filter.Require<GameButton>("dismiss").onClick.Invoke();yield return Hidden(filter.gameObject);sort.onClick.Invoke();yield return Visible(filter.gameObject);}
                                else
                                {
                                    filter.Require<GameButton>("rarity0").onClick.Invoke();for(int i=0;i<4;i++)if(filter.Require<Image>("check"+i).enabled)filter.Require<GameButton>("option"+i).onClick.Invoke();
                                    filter.Require<GameButton>("order0").onClick.Invoke();if((bool)Field(options,"reversed"))filter.Require<GameButton>("order0").onClick.Invoke();
                                    if(state=="Three"||state=="Multiple")filter.Require<GameButton>("rarity3").onClick.Invoke();if(state=="Multiple")filter.Require<GameButton>("rarity1").onClick.Invoke();
                                    if(state=="Options")foreach(int i in new[]{0,2,3})filter.Require<GameButton>("option"+i).onClick.Invoke();
                                    if(state=="GrowthEmpty")filter.Require<GameButton>("option1").onClick.Invoke();
                                    if(state=="AttackDown"||state=="AttackUp"){filter.Require<GameButton>("order3").onClick.Invoke();if(state=="AttackUp")filter.Require<GameButton>("order3").onClick.Invoke();}
                                    if(state=="Name")filter.Require<GameButton>("order4").onClick.Invoke();
                                }
                                yield return Settle();Assert.That(filter.gameObject.activeInHierarchy,Is.True);Assert.That((int)Field(fixture,"Requests"),Is.Zero);Assert.That(Field(owner,"pending"),Is.Null);
                                var choices=(ArtifactInventoryItem[])Field(owner,entry=="BagSort"?"visible":"heroChoices");if(state=="GrowthEmpty")Assert.That(choices,Is.Empty);
                                var list=entry=="BagSort"?map.Require<ScrollRect>("artifactItems"):(ScrollRect)Field(owner,"heroList");var outside=new JArray();foreach(var rect in filter.GetComponentsInChildren<RectTransform>(true)){var id=Identity(rect);if((string)id["guid"]==Guid&&ids.Contains((string)id["fileID"]))continue;outside.Add(new JObject{["identity"]=id,["root"]=Rect(render,rect),["active"]=rect.gameObject.activeInHierarchy,["style"]=Style(rect)});}
                                var pool=((IEnumerable)Field(owner,entry=="BagSort"?"cards":"heroRows")).Cast<object>().Where(card=>CardRoot(card).gameObject.activeInHierarchy).ToArray();
                                JToken card25=JValue.CreateNull();if(pool.Length>0){var card=CardRoot(pool[0]);var prototype=entry=="BagSort"?map.Require<GameObject>("artifactCard"):page.Require<GameObject>("row");var sources=(IDictionary)Up.GetField("Sources",S).GetValue(null);Up.GetMethod("MapSource",S).Invoke(null,new object[]{(GameObject)sources[prototype.GetInstanceID()],card.gameObject});var owned=card.GetComponent<ArtifactCardLayout>().OwnedRects.ToArray();Assert.That(owned.Length,Is.EqualTo(25));card25=new JArray(owned.Select(rect=>new JObject{["identity"]=Identity(rect),["root"]=Rect(render,rect),["style"]=Style(rect),["active"]=rect.gameObject.activeInHierarchy}));}
                                frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["entry"]=entry,["state"]=state,["filter"]=Rect(render,(RectTransform)filter.transform),["outside42"]=outside,["listViewport"]=Rect(render,list.viewport),["listContent"]=Rect(render,list.content),["sharedCard25"]=card25,["visibleRows"]=new JArray(pool.Select(card=>new JObject{["instanceId"]=Item(card).instanceId,["root"]=Rect(render,CardRoot(card))})),["choices"]=new JArray(choices.Select(item=>item.instanceId)),["selectedRarities"]=JArray.FromObject(((IEnumerable)Field(options,"stars")).Cast<int>().OrderBy(x=>x)),["options"]=JArray.FromObject(Field(options,"options")),["order"]=(int)Field(options,"order"),["reversed"]=(bool)Field(options,"reversed"),["requests"]=0});
                                foreach(var pair in targets){var rect=pair.Value;var parent=(RectTransform)rect.parent;Assert.That(parent.rect.width,Is.GreaterThan(0),pair.Key+"/parentX");Assert.That(parent.rect.height,Is.GreaterThan(0),pair.Key+"/parentY");rows.Add(new JObject{["width"]=size.x,["height"]=size.y,["entry"]=entry,["state"]=state,["identity"]=Identity(rect),["active"]=rect.gameObject.activeInHierarchy,["root"]=Rect(render,rect),["parent"]=Rect(render,parent),["style"]=Style(rect)});}Save(file,result);
                            }
                            filter.Require<GameButton>("dismiss").onClick.Invoke();yield return Hidden(filter.gameObject);if(entry=="ReplacementSort"){page.Require<GameButton>("back").onClick.Invoke();yield return Hidden(page.Require<GameObject>("picker"));}
                        }
                    }
                    finally{((IDisposable)fixture).Dispose();}
                }
                Assert.That(frames.Count,Is.EqualTo(72));Assert.That(rows.Count,Is.EqualTo(3024));Assert.That(HashFile(Asset(Hero)),Is.EqualTo((string)result["sourceSHA256"]));result["complete"]=true;Save(file,result);if(before!=null){Compare(before,result);result["comparisonPassed"]=true;Save(file,result);}
            }
            finally{((IDisposable)data).Dispose();}
        }
        [Test]
        public void SavedArtifactFilterRolesUseStandardAxes()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_FILTER_QA");var scope=JObject.Parse(File.ReadAllText(Path.Combine(folder,"Scope.json")));var ids=scope["targets"].Select(row=>(string)row["id"]).ToArray();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Hero);var found=source.GetComponentsInChildren<RectTransform>(true).Where(rect=>(string)Raw(rect)["guid"]==Guid&&ids.Contains((string)Raw(rect)["fileID"])).ToArray();Assert.That(found.Length,Is.EqualTo(42));var layer=source.GetComponent<BindingMap>().Require<BindingMap>("artifactListOptions");var layout=layer.GetComponent<ArtifactFilterLayout>();Assert.That(layout,Is.Not.Null);Assert.That(layer.GetComponents<ArtifactFilterLayout>().Length,Is.EqualTo(1));Assert.That(layout.OwnedRects,Is.EquivalentTo(found));layout.CalculateLayoutInputHorizontal();layout.CalculateLayoutInputVertical();Assert.That(new[]{layout.minWidth,layout.preferredWidth,layout.flexibleWidth,layout.minHeight,layout.preferredHeight,layout.flexibleHeight},Is.All.EqualTo(0));Assert.That(found.Where(rect=>!Axis(rect.anchorMin.x,rect.anchorMax.x)||!Axis(rect.anchorMin.y,rect.anchorMax.y)).Select(rect=>rect.name).ToArray(),Is.Empty);
        }
        static void Compare(JObject before,JObject after)
        {
            string Context(JToken value)=>(int)value["width"]+"/"+(int)value["height"]+"/"+(string)value["entry"]+"/"+(string)value["state"];
            var oldFrames=((JArray)before["frames"]).ToDictionary(Context);var frames=(JArray)after["frames"];Assert.That(frames.Count,Is.EqualTo(72));Assert.That(frames.Select(Context),Is.EquivalentTo(oldFrames.Keys));
            foreach(var frame in frames)
            {
                string label=Context(frame);var old=oldFrames[label];foreach(string name in new[]{"choices","selectedRarities","options","order","reversed","requests"})Exact(old[name],frame[name],label+"/"+name);
                foreach(string name in new[]{"filter","listViewport","listContent"})EqualRect(old[name],frame[name],label+"/"+name);
                var a=(JArray)old["outside42"];var b=(JArray)frame["outside42"];Assert.That(b.Count,Is.EqualTo(a.Count),label+"/outsideCount");
                for(int i=0;i<a.Count;i++){Exact(a[i]["identity"],b[i]["identity"],label+"/outsideId"+i);Exact(a[i]["active"],b[i]["active"],label+"/outsideActive"+i);EqualRect(a[i]["root"],b[i]["root"],label+"/outsideRect"+i);Exact(a[i]["style"],b[i]["style"],label+"/outsideStyle"+i);}
                a=(JArray)old["visibleRows"];b=(JArray)frame["visibleRows"];Assert.That(b.Count,Is.EqualTo(a.Count),label+"/poolCount");for(int i=0;i<a.Count;i++){Exact(a[i]["instanceId"],b[i]["instanceId"],label+"/poolItem"+i);EqualRect(a[i]["root"],b[i]["root"],label+"/poolRoot"+i);}
                var oldCard=old["sharedCard25"];var card=frame["sharedCard25"];if(oldCard.Type==JTokenType.Null)Assert.That(card.Type,Is.EqualTo(JTokenType.Null));else{Assert.That(card.Count(),Is.EqualTo(25));for(int i=0;i<25;i++){Exact(oldCard[i]["identity"],card[i]["identity"],label+"/CardId"+i);Exact(oldCard[i]["active"],card[i]["active"],label+"/CardActive"+i);EqualRect(oldCard[i]["root"],card[i]["root"],label+"/CardRoot"+i);Exact(oldCard[i]["style"],card[i]["style"],label+"/CardStyle"+i);}}
            }
            string Key(JToken value)=>Context(value)+"/"+(string)value["identity"]["fileID"];
            var oldRows=((JArray)before["rows"]).ToDictionary(Key);var rows=(JArray)after["rows"];Assert.That(rows.Count,Is.EqualTo(3024));Assert.That(rows.Select(Key),Is.EquivalentTo(oldRows.Keys));
            foreach(var row in rows){string label=Key(row);var old=oldRows[label];Exact(old["identity"],row["identity"],label+"/identity");Exact(old["active"],row["active"],label+"/active");EqualRect(old["root"],row["root"],label+"/root");EqualRect(old["parent"],row["parent"],label+"/parent");Exact(old["style"],row["style"],label+"/style");var min=row["root"]["anchorMin"];var max=row["root"]["anchorMax"];Assert.That(Axis((float)min["x"],(float)max["x"])&&Axis((float)min["y"],(float)max["y"]),Is.True,label+"/canonical");}
        }
        static void EqualRect(JToken a,JToken b,string label)
        {
            Exact(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");Assert.That(b["corners"].Count(),Is.EqualTo(4));for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);
            foreach(string key in new[]{"pivot","scale","rotation"})Exact(a[key],b[key],label+"/"+key);
        }
        static void Point(JToken a,JToken b,string label)=>Assert.That(Vector2.Distance(new Vector2((float)a["x"],(float)a["y"]),new Vector2((float)b["x"],(float)b["y"])),Is.LessThanOrEqualTo(.003f),label);
        static void Exact(JToken a,JToken b,string label)
        {
            Assert.That(b,Is.Not.Null,label);
            if(a is JObject obj){Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);foreach(var p in obj.Properties())Exact(p.Value,b[p.Name],label+"/"+p.Name);}
            else if(a is JArray){Assert.That(b.Count(),Is.EqualTo(a.Count()),label);for(int i=0;i<a.Count();i++)Exact(a[i],b[i],label+"/"+i);}
            else if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),label);
            else Assert.That(JToken.DeepEquals(a,b),Is.True,label);
        }
        static IEnumerator Select(object owner,ScrollRect list,string id)
        {
            foreach(float position in new[]{1f,0f}){list.StopMovement();list.verticalNormalizedPosition=position;list.onValueChanged.Invoke(list.normalizedPosition);yield return Settle();var cards=((IEnumerable)Field(owner,"cards")).Cast<object>().Where(card=>Item(card)?.instanceId==id&&CardRoot(card).gameObject.activeInHierarchy).ToArray();if(cards.Length==0)continue;Assert.That(cards.Length,Is.EqualTo(1));CardRoot(cards[0]).GetComponent<BindingMap>().Require<GameButton>("artifactCardButton").onClick.Invoke();yield break;}Assert.Fail("Actual bag top/bottom pool did not contain "+id);
        }
        static ArtifactInventoryItem Item(object card)=>(ArtifactInventoryItem)card.GetType().GetProperty("Item",I).GetValue(card);
        static RectTransform CardRoot(object card)=>(RectTransform)card.GetType().GetProperty("Root",I).GetValue(card);
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static JObject Raw(Object value)=>(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{value});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static JObject Style(RectTransform rect){var style=(JObject)typeof(ArtifactDetailProbe).GetMethod("Style",S).Invoke(null,new object[]{rect});if(rect.TryGetComponent<GameText>(out var text))style["text"]=text.text;return style;}
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Visible(GameObject root){float until=Time.realtimeSinceStartup+5;while(Time.realtimeSinceStartup<until){var cg=root.GetComponent<CanvasGroup>();if(root.activeInHierarchy&&(!cg||cg.alpha>=.99999f)&&Vector3.Distance(root.transform.localScale,Vector3.one)<.00001f)yield break;yield return null;}Assert.Fail("Actual window failed to become visible: "+root.name);}
        static IEnumerator Hidden(GameObject root){float until=Time.realtimeSinceStartup+5;while(root.activeSelf&&Time.realtimeSinceStartup<until)yield return null;Assert.That(root.activeSelf,Is.False);}
        static string Asset(string path)=>Path.Combine(Application.dataPath,"..",path);
        static string HashFile(string file){using var sha=SHA256.Create();using var input=File.OpenRead(file);return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();}
        static void Save(string file,JObject value)=>File.WriteAllText(file,value.ToString());
    }
}
#endif
