#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Client.Mail;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class TooltipPlaceProbe
    {
        const string Tip="Assets/Game/Common/Res/Prefab/ItemTooltip.prefab",Mail="Assets/Game/Modules/Mail/Res/Prefab/MailWindow.prefab",Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Attend="Assets/Game/Modules/Home/Res/Prefab/MerurinAttendance.prefab",Art="Assets/Game/Modules/Home/Res/Attendance/MerurinAttendanceArt.asset";
        const string ScopeSha="06ff1b0ed7133b8dc16a9d282fc98d88286d12a5c20abad28ca62c7ead7b6f0e";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Up=typeof(ArtifactUpProbe),Tail=typeof(TowerTailProbe);
        static bool After=>Environment.GetEnvironmentVariable("ASTRAL_TOOLTIP_PLACE_PHASE")=="After";
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_TOOLTIP_PLACE_QA");
        static JObject Scope(){Assert.That(Path.IsPathRooted(Folder),Is.True);Assert.That(Hash(Path.Combine(Folder,"Scope.json")),Is.EqualTo(ScopeSha));return Read(Path.Combine(Folder,"Scope.json"));}
        [Test]
        public void ThreeSharedTooltipRolesUseStandardSavedAxes()
        {
            var roles=Roles(Load(Tip).GetComponent<BindingMap>());Assert.That(roles.Count,Is.EqualTo(3));foreach(var role in roles){bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;Assert.That(Axis(role.Value.anchorMin.x,role.Value.anchorMax.x)&&Axis(role.Value.anchorMin.y,role.Value.anchorMax.y),Is.True,role.Key);}
        }
        [UnityTest,Timeout(300000)]
        public IEnumerator ActualMailBagAttendanceTooltipPlacementsKeepNativeShowGeometry()
        {
            var scope=Scope();string file=Path.Combine(Folder,After?"After":"Before","Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));var frames=new JArray();var rows=new JArray();var result=new JObject{["complete"]=false,["scopeSHA256"]=ScopeSha,["frames"]=frames,["rows"]=rows,["sourceSHA256"]=Hash(Tip),["sourceMetaSHA256"]=Hash(Tip+".meta"),["method"]="Sourceprototype plusactualMail inspect/detailAttachment callbacks, realGrowthBag HoldTooltipBinding/8columnfactory and realAttendance silentBinder.Open/dayHold. Four actualheight-matched canvases and controlled parentinsets. OriginalItemTooltipBinder.Show owns WorldToLocal bounds/480xheight/18margin/24gap/nativeuniformScale/clamp. No SavedNodes zero-parent estimate, no forcedmesh/PNG/audio/network/claim/economy. Attendance smallcourier lifecycle isrequired byexistingOpen and isnotvisualacceptance.",["preShowBoundary"]="Source .78/.84 panel placement is authoring cache and never readbyShow. Only actualShow results are visibleBefore. Saved source/initial hidden anchors are recorded separately; no hiddenprototype is presented asnaturalvisible page."};Save(file,result);
            var original=Load(Tip);var saved=new JObject();foreach(var role in Roles(original.GetComponent<BindingMap>()))saved[role.Key]=RectSaved(role.Value);result["savedSourceRoles"]=saved;
            var narrow=typeof(ArtifactCardProbe).GetNestedType("NarrowAssets",BindingFlags.NonPublic);var data=Activator.CreateInstance(narrow,I,null,new object[]{Environment.GetEnvironmentVariable("ASTRAL_TOOLTIP_PLACE_DATA")},null);
            try
            {
                foreach(var ratio in scope["ratios"])
                {
                    var size=new Vector2Int((int)ratio[0],(int)ratio[1]);using var render=new AnchorRenderScope(size);render.Camera.enabled=false;if(!EventSystem.current){var events=new GameObject("TooltipPlaceEvents",typeof(EventSystem));events.transform.SetParent(render.Root.transform,false);}((IDictionary)Up.GetField("Sources",S).GetValue(null)).Clear();var safe=AnchorRenderScope.Box(render.Root.transform,"TooltipSafe",Vector2.zero,Vector2.zero);safe.anchorMin=Vector2.zero;safe.anchorMax=Vector2.one;safe.offsetMin=safe.offsetMax=Vector2.zero;
                    using(var life=new BindingScope(CancellationToken.None))using(var api=(IMailApi)Activator.CreateInstance(typeof(MailPresentationTests).GetNestedType("Replies",BindingFlags.NonPublic),true))using(var session=new MailSession(api))
                    {
                        var registry=new UIViewRegistry();registry.Register<MailWindow>();var assets=(IAssetService)Activator.CreateInstance(typeof(MailPresentationTests).GetNestedType("Assets",BindingFlags.NonPublic),true);var creating=registry.CreateAsync<MailWindow>(assets,safe,life);yield return Wait(creating);var view=creating.Result;MapSource(Load(Mail),view.Root);Silent(view.Root);var binder=new MailWindowBinder(view,life,null,session,view.Hide,(_,__)=>Task.CompletedTask);Silent(view.Root);yield return Wait(binder.InitializeAsync(life.Token));yield return Settle();var sourceInstance=(GameObject)PrefabUtility.InstantiatePrefab(original,safe);MapSource(original,sourceInstance);var sourceMap=sourceInstance.GetComponent<BindingMap>();
                        try
                        {
                            foreach(bool inset in new[]{false,true})
                            {
                                Inset(inset);yield return Settle();foreach(string id in new[]{"0","3"})
                                {
                                    var row=view.Map.Require<ScrollRect>("scroll").content.Cast<Transform>().Single(child=>child.name==NodeLabel.Format("Mail "+id));MapSource(Load(Mail).GetComponent<BindingMap>().Require<GameObject>("row"),row.gameObject);var inspect=row.GetComponent<BindingMap>().Require<GameButton>("attachment");Assert.That(inspect.isActiveAndEnabled,Is.True);inspect.onClick.Invoke();yield return Visible(view.Map.Require<GameObject>("tooltip"));yield return Settle();Capture("Mail",(id=="0"?"Energy":"Gift")+(inset?"Inset":"Full"),view.Map,(RectTransform)inspect.transform,false);var letter=((IEnumerable<MailLetter>)Field(api,"inbox")).Single(item=>item.deliveryId==id);var reward=letter.attachments[0];ItemTooltipBinder.Show(sourceMap,(RectTransform)inspect.transform,MailItemDescriptions.GetKind(reward),reward.name,MailItemDescriptions.GetDescription(reward),MailItemDescriptions.DesignHeight(reward),id=="0"?MailItemDescriptions.Owned(2000):null);yield return Settle();Capture("Source",(id=="0"?"Energy":"Gift")+(inset?"Inset":"Full"),sourceMap,(RectTransform)inspect.transform,false);view.Map.Require<GameButton>("tooltipClose").onClick.Invoke();yield return Hidden(view.Map.Require<GameObject>("tooltip"));
                                }
                                var gm=view.Map.Require<ScrollRect>("scroll").content.Cast<Transform>().Single(child=>child.name==NodeLabel.Format("Mail 4"));gm.GetComponent<BindingMap>().Require<GameButton>("action").onClick.Invoke();yield return Visible(view.Map.Require<GameObject>("detail"));yield return Settle();var detail=view.Map.Require<GameButton>("detailAttachment");detail.onClick.Invoke();yield return Visible(view.Map.Require<GameObject>("tooltip"));yield return Settle();Capture("Mail","DetailEnergy"+(inset?"Inset":"Full"),view.Map,(RectTransform)detail.transform,false);view.Map.Require<GameButton>("tooltipClose").onClick.Invoke();yield return Hidden(view.Map.Require<GameObject>("tooltip"));view.Map.Require<GameButton>("detailClose").onClick.Invoke();yield return Hidden(view.Map.Require<GameObject>("detail"));
                            }
                            Assert.That((int)Field(api,"writes"),Is.Zero);
                        }
                        finally{Object.DestroyImmediate(sourceInstance);}
                    }
                    Inset(false);var ft=Up.GetNestedType("Fixture",BindingFlags.NonPublic);var fixture=Activator.CreateInstance(ft,true);
                    try
                    {
                        yield return Wait((Task)Call(fixture,"OpenWithArt",safe,(HomeHeroArt)Field(data,"Heroes"),(ArtifactArtCatalog)Field(data,"Artifacts")));var root=(GameObject)Property(fixture,"Root");var map=root.GetComponent<BindingMap>();var binder=(HeroInventoryBinder)Field(fixture,"binder");var bag=map.Require<BindingMap>("bagGrowth");Activate(bag.transform,root.transform);var grid=bag.Require<GridLayoutGroup>("grid");Set(binder,"bagGrid",grid);var tab=typeof(HeroInventoryBinder).GetField("tab",I);tab.SetValue(binder,Enum.Parse(tab.FieldType,"Materials"));Set(binder,"materialFilter","all");Set(binder,"growthBagState",new HeroGrowthBagState{items=Enumerable.Range(0,16).Select(i=>new HeroGrowthItem{itemId="TooltipItem"+i,category="material",subcategory="growth",action="level",icon=new[]{"icon_ma_m8011","icon_ma_m8021","icon_ma_m8031"}[i%3],name="企鹅",description="用于英雄升级的企鹅。",rarity=1+i%3,value=500,quantity=i==0?1:i==15?999999:12}).ToArray()});Call(binder,"PaintGrowthBag");var tooltip=bag.Require<BindingMap>("itemTooltip");
                        foreach(bool inset in new[]{false,true})
                        {
                            Inset(inset);Call(binder,"FitGrowthGrids");yield return Settle();Call(binder,"FitGrowthGrids");yield return Settle();var tiles=((IEnumerable)Field(binder,"itemTiles")).Cast<GameObject>().ToArray();Assert.That(tiles.Length,Is.EqualTo(16));var prototype=(GameObject)((IDictionary)Up.GetField("Sources",S).GetValue(null))[bag.Require<BindingMap>("item").gameObject.GetInstanceID()];Assert.That(EditorUtility.IsPersistent(prototype),Is.True);foreach(var tile in tiles)MapSource(prototype,tile);foreach(int index in new[]{0,15}){var button=tiles[index].GetComponent<BindingMap>().Require<GameButton>("select");var gesture=button.GetComponent<GameLongPress>();var pointer=Hold(render,gesture,(RectTransform)button.transform);yield return Visible(tooltip.gameObject);yield return Settle();Capture("Bag","Item"+index+(inset?"Inset":"Full"),tooltip,(RectTransform)button.transform,true);gesture.OnPointerUp(pointer);yield return Hidden(tooltip.gameObject);}
                        }
                        Assert.That((int)Field(fixture,"Requests"),Is.Zero);
                    }
                    finally{((IDisposable)fixture).Dispose();}
                    Inset(false);using(var life=new BindingScope(CancellationToken.None))
                    {
                        var root=(GameObject)PrefabUtility.InstantiatePrefab(Load(Attend),safe);MapSource(Load(Attend),root);Silent(root);var view=new MerurinAttendance();typeof(UIBaseView).GetMethod("Attach",I).Invoke(view,new object[]{root});var map=root.GetComponent<BindingMap>();var art=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<MerurinAttendanceArt>(Art);var locale=(ILocaleService)Activator.CreateInstance(typeof(AttendanceProbe).GetNestedType("Labels",BindingFlags.NonPublic),true);var calendar=new AttendanceCalendar{serviceDay="2026-12-04",cycle=1,claimedDays=0,consecutiveDays=0,canClaim=true,rewards=Enumerable.Range(1,28).Select(i=>new AttendanceReward{day=i,itemId="TooltipReward"+i,name="签到奖励",description="签到奖励的物品说明。",quantity=i==28?999999:1,rarity=1,icon=SourceAssetKey.Of(art.icons[(i-1)%art.icons.Length])}).ToArray()};
                        try
                        {
                            new MerurinAttendanceBinder().Open(view,calendar,art,locale,life,()=>{},(tip,origin,reward)=>ItemTooltipBinder.Show(tip,origin,locale.Resolve("attendance.reward"),reward.name,reward.description,375,string.Format(locale.Resolve("attendance.quantity"),reward.quantity),preferRight:true),false);var tooltip=map.Require<BindingMap>("itemTooltip");
                            foreach(bool inset in new[]{false,true}){Inset(inset);yield return Settle();Call(view,"FitCalendarLayout");yield return Settle();foreach(int day in new[]{1,28}){var button=map.Require<BindingMap>("day"+day).Require<GameButton>("inspect");var gesture=button.GetComponent<GameLongPress>();var pointer=Hold(render,gesture,(RectTransform)button.transform);yield return Visible(tooltip.gameObject);yield return Settle();Capture("Attendance","Day"+day+(inset?"Inset":"Full"),tooltip,(RectTransform)button.transform,true);gesture.OnPointerUp(pointer);yield return Hidden(tooltip.gameObject);}}
                            Assert.That(root.GetComponentsInChildren<AudioSource>(true).All(audio=>!audio.isPlaying),Is.True);
                        }
                        finally{life.Dispose();Object.DestroyImmediate(root);}
                    }
                    yield return null;Save(file,result);
                    void Inset(bool value){safe.offsetMin=value?new Vector2(61,37):Vector2.zero;safe.offsetMax=value?new Vector2(-83,-43):Vector2.zero;}
                    void Capture(string family,string state,BindingMap map,RectTransform origin,bool right)
                    {
                        var panel=map.Require<RectTransform>("tooltipPanel");var tipMap=panel.parent.GetComponent<BindingMap>();var roles=Roles(tipMap);var area=(RectTransform)panel.parent;Assert.That(area.rect.width,Is.GreaterThan(0));Assert.That(area.rect.height,Is.GreaterThan(0));var actual=RectTransformUtility.CalculateRelativeRectTransformBounds(area,origin);var available=area.rect;float scale=Mathf.Max(.01f,Mathf.Min(1,(available.width-36)/480,(available.height-36)/panel.sizeDelta.y));Assert.That(panel.localScale,Is.EqualTo(Vector3.one*scale));Assert.That(panel.pivot,Is.EqualTo(Vector2.one));Assert.That(panel.anchorMin,Is.EqualTo(area.pivot));Assert.That(panel.anchorMax,Is.EqualTo(area.pivot));var extent=panel.sizeDelta*scale;float edge=right&&actual.max.x+24+extent.x<=available.xMax-18?actual.max.x+24+extent.x:actual.min.x-24;var expected=new Vector2(Mathf.Clamp(edge,available.xMin+extent.x+18,available.xMax-18),Mathf.Clamp(actual.max.y+24,available.yMin+extent.y+18,available.yMax-18));Assert.That(Vector2.Distance(panel.anchoredPosition,expected)*(size.y/1080f),Is.LessThanOrEqualTo(.003f),family+state+"/nativeposition");Assert.That(roles["Owned"].parent,Is.SameAs(roles["Divider"].parent));var tree=tipMap.GetComponentsInChildren<RectTransform>(true);Assert.That(tree.Length,Is.GreaterThan(10));frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["family"]=family,["state"]=state,["origin"]=Node(render,origin,render.Root.transform),["area"]=Rect(render,area),["nativeClamp"]=new JObject{["preferRight"]=right,["height"]=panel.sizeDelta.y,["scale"]=scale,["expectedPosition"]=new JArray(expected.x,expected.y),["boundsMin"]=new JArray(actual.min.x,actual.min.y),["boundsMax"]=new JArray(actual.max.x,actual.max.y),["margin"]=18,["gap"]=24},["ownedVisible"]=map.Require<GameObject>("tooltipOwnedFrame").activeSelf,["allNodes"]=new JArray(tree.Select(node=>Node(render,node,tipMap.transform)))});foreach(var role in roles){Assert.That((string)Identity(role.Value)["guid"],Is.EqualTo(AssetDatabase.AssetPathToGUID(Tip)));Assert.That(((RectTransform)role.Value.parent).rect.width,Is.GreaterThan(0));Assert.That(((RectTransform)role.Value.parent).rect.height,Is.GreaterThan(0));Assert.That(role.Value.rect.width,Is.GreaterThan(0));Assert.That(role.Value.rect.height,Is.GreaterThan(0));Assert.That((string)Identity(role.Value)["fileID"],Is.EqualTo(role.Key=="Panel"?"8109573750157283547":role.Key=="Owned"?"9216024759805515464":"4217023968987414481"));rows.Add(new JObject{["width"]=size.x,["height"]=size.y,["family"]=family,["state"]=state,["role"]=role.Key,["node"]=Node(render,role.Value,tipMap.transform),["positiveParent"]=((RectTransform)role.Value.parent).rect.width>0&&((RectTransform)role.Value.parent).rect.height>0});}Save(file,result);
                    }
                }
                Assert.That(frames.Count,Is.EqualTo(72));Assert.That(rows.Count,Is.EqualTo(216));Assert.That(rows.Select(row=>(string)row["family"]).Distinct(),Is.EquivalentTo(new[]{"Source","Mail","Bag","Attendance"}));Assert.That(Hash(Tip),Is.EqualTo((string)result["sourceSHA256"]));result["complete"]=true;Save(file,result);if(After){var originalBefore=Path.Combine(Folder,"Before","Geometry.json");Assert.That(Hash(originalBefore),Is.EqualTo("100dad9c9132917a7679f01f29700633a778940d6e6ff7a36d6e1f5f1a40dcbd"));Compare(Read(originalBefore),Read(file));result["comparisonPassed"]=true;Save(file,result);}
            }
            finally{Save(file,result);((IDisposable)data).Dispose();}
        }
        static void Exact(JToken a,JToken b,string label)
        {
            if(a is JObject obj){Assert.That(b is JObject,Is.True,label);Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);foreach(var property in obj.Properties())Exact(property.Value,b[property.Name],label+"/"+property.Name);}
            else if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),label);for(int i=0;i<array.Count;i++)Exact(array[i],b[i],label+"/"+i);}
            else if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),label);
            else Assert.That(JToken.DeepEquals(a,b),Is.True,label);
        }
        static void Point(JToken a,JToken b,string label)=>Assert.That(Vector2.Distance(new Vector2((float)a["x"],(float)a["y"]),new Vector2((float)b["x"],(float)b["y"])),Is.LessThanOrEqualTo(.003f),label);
        static void Geometry(JToken a,JToken b,string label)
        {
            if(a is JObject obj)
            {
                if(obj["corners"]!=null&&obj["identity"]!=null&&obj["size"]!=null)
                {
                    Exact(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");Assert.That(b["corners"].Count(),Is.EqualTo(4));for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);foreach(string field in new[]{"pivot","scale","rotation"})Exact(a[field],b[field],label+"/"+field);return;
                }
                Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);foreach(var property in obj.Properties())Geometry(property.Value,b[property.Name],label+"/"+property.Name);
            }
            else if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),label);for(int i=0;i<array.Count;i++)Geometry(array[i],b[i],label+"/"+i);}
            else Exact(a,b,label);
        }
        static void Compare(JObject before,JObject after)
        {
            Assert.That((bool)before["complete"]&&(bool)after["complete"],Is.True);Assert.That(before["frames"].Count(),Is.EqualTo(72));Assert.That(after["frames"].Count(),Is.EqualTo(72));Assert.That(before["rows"].Count(),Is.EqualTo(216));Assert.That(after["rows"].Count(),Is.EqualTo(216));foreach(string field in new[]{"scopeSHA256","sourceMetaSHA256","method","preShowBoundary"})Exact(before[field],after[field],field);
            Geometry(before["frames"],after["frames"],"frames");Geometry(before["rows"],after["rows"],"rows");foreach(var role in ((JObject)before["savedSourceRoles"]).Properties())Exact(role.Value["pivot"],after["savedSourceRoles"][role.Name]["pivot"],"savedPivot/"+role.Name);
        }
        static Dictionary<string,RectTransform> Roles(BindingMap map){var owned=map.Require<GameText>("tooltipOwned").rectTransform;return new Dictionary<string,RectTransform>{{"Panel",map.Require<RectTransform>("tooltipPanel")},{"Owned",owned},{"Divider",(RectTransform)owned.parent.Find(NodeLabel.Path("Original divider"))}};}
        static PointerEventData Hold(AnchorRenderScope render,GameLongPress gesture,RectTransform origin){Assert.That(gesture,Is.Not.Null);Assert.That(gesture.isActiveAndEnabled&&gesture.Held!=null,Is.True);var pointer=new PointerEventData(EventSystem.current){button=PointerEventData.InputButton.Left,pointerId=50,position=RectTransformUtility.WorldToScreenPoint(render.Camera,origin.TransformPoint(origin.rect.center)),eligibleForClick=true};gesture.OnPointerDown(pointer);typeof(GameLongPress).GetField("started",I).SetValue(gesture,Time.unscaledTimeAsDouble-.5);typeof(GameLongPress).GetMethod("Update",I).Invoke(gesture,null);Assert.That(gesture.ConsumedClick(pointer),Is.True);return pointer;}
        static void MapSource(GameObject original,GameObject instance)=>Up.GetMethod("MapSource",S).Invoke(null,new object[]{original,instance});
        static void Activate(Transform node,Transform root){var stack=new Stack<GameObject>();for(;node&&node!=root;node=node.parent)stack.Push(node.gameObject);foreach(var go in stack)go.SetActive(true);}
        static void Silent(GameObject root){foreach(var button in root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var audio in root.GetComponentsInChildren<AudioSource>(true)){audio.enabled=false;audio.playOnAwake=false;audio.Stop();audio.clip=null;}}
        static GameObject Load(string path)=>global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(path);
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static object Property(object value,string name)=>value.GetType().GetProperty(name,I).GetValue(value);
        static object Call(object value,string name,params object[] args)=>value.GetType().GetMethod(name,I).Invoke(value,args);
        static void Set(object value,string name,object data)=>typeof(HeroInventoryBinder).GetField(name,I).SetValue(value,data);
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)=>(JObject)Tail.GetMethod("Node",S).Invoke(null,new object[]{render,rect,root});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static JObject RectSaved(RectTransform rect)=>new JObject{["anchorMin"]=new JArray(rect.anchorMin.x,rect.anchorMin.y),["anchorMax"]=new JArray(rect.anchorMax.x,rect.anchorMax.y),["position"]=new JArray(rect.anchoredPosition.x,rect.anchoredPosition.y),["sizeDelta"]=new JArray(rect.sizeDelta.x,rect.sizeDelta.y),["pivot"]=new JArray(rect.pivot.x,rect.pivot.y)};
        static IEnumerator Wait(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Visible(GameObject root)=>(IEnumerator)Tail.GetMethod("Visible",S).Invoke(null,new object[]{root});
        static IEnumerator Hidden(GameObject root)=>(IEnumerator)Tail.GetMethod("Hidden",S).Invoke(null,new object[]{root});
        static JObject Read(string path)=>JObject.Parse(File.ReadAllText(path));
        static string Hash(string path){using var stream=File.OpenRead(Path.IsPathRooted(path)?path:Path.Combine(Application.dataPath,"..",path));using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
        static void Save(string path,JObject value)=>File.WriteAllText(path,value.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
