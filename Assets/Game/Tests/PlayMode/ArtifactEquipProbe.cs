#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
    public sealed class ArtifactEquipProbe
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",HeroGuid="5df659e978850ac4abd5aaa2b21c121a",CardGuid="35f96ec1b8b148a09f00b0b41639f72b";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Up=typeof(ArtifactUpProbe);
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)};
        static readonly string[] Entries={"BagChange","WornChange"},States={"Worn","Free","LockedMax","Bottom","Empty","Reopened"};
        [UnityTest,Timeout(240000)]
        public IEnumerator RealReplacementPickerAcrossTwoNaturalEntriesAndFourParents()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_EQUIP_QA");Assert.That(Path.IsPathRooted(folder),Is.True);string scopePath=Path.Combine(folder,"Scope.json");Assert.That(HashFile(scopePath),Is.EqualTo("06eb964331d5f433c8927f65bffd0aff48a64055732dc985f8ab77919d39d85a"));var scope=JObject.Parse(File.ReadAllText(scopePath));var ids=scope["targets"].Select(x=>(string)x["id"]).ToArray();Assert.That(ids.Distinct().Count(),Is.EqualTo(47));
            string phase=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_EQUIP_PHASE")=="After"?"After":"Before";JObject before=null;if(phase=="After"){string baseline=Path.Combine(folder,"Before","Geometry.json");Assert.That(HashFile(baseline),Is.EqualTo("1683aa6a1400eec6cba019b68777e98e028a55eac057a425cdb08de1cc893107"));before=JObject.Parse(File.ReadAllText(baseline));Assert.That((bool)before["complete"],Is.True);}
            string file=Path.Combine(folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));
            var narrow=typeof(ArtifactCardProbe).GetNestedType("NarrowAssets",BindingFlags.NonPublic);var data=Activator.CreateInstance(narrow,I,null,new object[]{Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_EQUIP_DATA")},null);
            try
            {
                var heroes=(HomeHeroArt)Field(data,"Heroes");var art=(ArtifactArtCatalog)Field(data,"Artifacts");var frames=new JArray();var rows=new JArray();var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["sourceSHA256"]=HashFile(Asset(Hero)),["targets"]=JArray.FromObject(ids),
                    ["boundary"]="Actual completeHeroInventory + realArtifact Binder through bagDetail.Change and HeroBag.ArtifactSlot->Worn.Change. Exact same low-memoryRun02 c1001knight/2artifact/sprite data. Universal3star ef301 alone is legal in this naturalPicker; efw01warrior5 is not forced into a knightPicker. Hidden5star positions measured but no5star/class-only visible acceptance. Actual callback selection/top-bottom/filter-empty/close-reopen, localreadonlysnapshot,0API. Native ARF portrait plane, sharedCard25/ordinaryButtons/Badge/native scroll are boundaries; no fullHomeArt/model/Forcemesh/PNG/audio/network/visual claim."};Save(file,result);
                foreach(var size in Sizes)
                {
                    using var render=new AnchorRenderScope(size);render.Camera.enabled=false;var ft=Up.GetNestedType("Fixture",BindingFlags.NonPublic);var fixture=Activator.CreateInstance(ft,true);
                    try
                    {
                        var open=(System.Threading.Tasks.Task)ft.GetMethod("OpenWithArt",I).Invoke(fixture,new object[]{render.Root.transform,heroes,art});while(!open.IsCompleted)yield return null;open.GetAwaiter().GetResult();
                        var root=(GameObject)ft.GetProperty("Root",I).GetValue(fixture);var map=root.GetComponent<BindingMap>();var owner=Field(fixture,"artifacts");var binder=Field(fixture,"binder");var snapshot=(ArtifactInventorySnapshot)Field(owner,"snapshot");var worn=snapshot.artifacts.Single(x=>x.instanceId=="Spare0");var free=snapshot.artifacts.Single(x=>x.instanceId=="Spare8");snapshot.artifacts.Single(x=>x.instanceId=="Target").heroInstanceId=null;
                        var page=(BindingMap)Field(owner,"heroPage");var picker=page.Require<GameObject>("picker");var list=(ScrollRect)Field(owner,"heroList");var filter=(BindingMap)Field(owner,"listOptionsView");
                        var targets=picker.GetComponentsInChildren<RectTransform>(true).Where(r=>(string)Identity(r)["guid"]==HeroGuid&&ids.Contains((string)Identity(r)["fileID"])).ToDictionary(r=>(string)Identity(r)["fileID"]);Assert.That(targets.Keys,Is.EquivalentTo(ids));
                        foreach(string entry in Entries)foreach(string state in States)
                        {
                            worn.heroInstanceId="Hero";worn.locked=false;worn.level=0;worn.limitBreaks=0;worn.experience=0;free.heroInstanceId=null;free.locked=state=="LockedMax";free.level=state=="LockedMax"?30:0;free.limitBreaks=state=="LockedMax"?5:0;free.experience=art.Catalog.ExperienceForLevel(free.level);
                            map.Require<GameButton>("tabHeroes").onClick.Invoke();yield return Settle();map.Require<GameButton>("tabArtifacts").onClick.Invoke();yield return Settle();
                            if(entry=="BagChange")
                            {
                                yield return Select(owner,map.Require<ScrollRect>("artifactItems"),"cards","Spare0");var change=map.Require<GameButton>("artifactChange");Assert.That(change.isActiveAndEnabled&&change.IsInteractable(),Is.True);change.onClick.Invoke();
                            }
                            else
                            {
                                map.Require<GameButton>("tabHeroes").onClick.Invoke();yield return Settle();var cards=((IEnumerable)Field(binder,"bagCards")).Cast<object>().Where(c=>((HeroInventoryItem)c.GetType().GetProperty("Item",I).GetValue(c)).instanceId=="Hero").ToArray();Assert.That(cards.Length,Is.EqualTo(1));var heroRoot=(RectTransform)Field(cards[0],"Root");heroRoot.GetComponent<BindingMap>().Require<GameButton>("bagArtifact").onClick.Invoke();yield return Visible(page.Require<GameObject>("popup"));page.Require<GameButton>("change").onClick.Invoke();
                            }
                            yield return Visible(picker);yield return Settle();Assert.That((bool)Field(owner,"inspectingWorn"),Is.False);
                            // Reset the previous empty-filter through its actual UI callback, not a flag.
                            page.Require<GameButton>("sort").onClick.Invoke();yield return Visible(filter.gameObject);
                            if(filter.Require<Image>("check1").enabled){filter.Require<GameButton>("option1").onClick.Invoke();yield return Settle();}
                            filter.Require<GameButton>("dismiss").onClick.Invoke();yield return Hidden(filter.gameObject);yield return Settle();
                            string selected=state=="Worn"||state=="Reopened"?"Spare0":"Spare8";yield return Select(owner,list,"heroRows",selected);yield return Settle();Assert.That(((ArtifactInventoryItem)Field(owner,"selected")).instanceId,Is.EqualTo(selected));
                            if(state=="Bottom"){list.StopMovement();list.verticalNormalizedPosition=0;list.onValueChanged.Invoke(list.normalizedPosition);yield return Settle();}
                            if(state=="Empty")
                            {
                                page.Require<GameButton>("sort").onClick.Invoke();yield return Visible(filter.gameObject);Assert.That(filter.Require<Image>("check1").enabled,Is.False);filter.Require<GameButton>("option1").onClick.Invoke();yield return Settle();filter.Require<GameButton>("dismiss").onClick.Invoke();yield return Hidden(filter.gameObject);Assert.That(((Array)Field(owner,"heroChoices")).Length,Is.Zero);Assert.That(page.Require<GameObject>("content").activeSelf,Is.False);yield return Settle();
                            }
                            foreach(var button in root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                            var outside=new JArray();var outsideNodes=new List<RectTransform>();foreach(var r in picker.GetComponentsInChildren<RectTransform>(true))
                            {
                                if(r.IsChildOf(list.content))continue;var identity=Identity(r);if(string.IsNullOrEmpty((string)identity["guid"])||(string)identity["guid"]==HeroGuid&&ids.Contains((string)identity["fileID"]))continue;
                                outsideNodes.Add(r);outside.Add(new JObject{["instancePath"]=InstancePath(r,picker.transform),["parentInstancePath"]=r==picker.transform?(JToken)JValue.CreateNull():new JValue(InstancePath(r.parent,picker.transform)),["runtimeID"]=r.GetInstanceID(),["parentRuntimeID"]=r.parent.GetInstanceID(),["identity"]=identity,["active"]=r.gameObject.activeInHierarchy,["root"]=Rect(render,r),["style"]=Style(r)});
                            }
                            var pool=((IEnumerable)Field(owner,"heroRows")).Cast<object>().Where(c=>CardRoot(c).gameObject.activeInHierarchy).ToArray();var cardRoots=new JArray(pool.Select(c=>new JObject{["instanceId"]=Item(c)?.instanceId,["root"]=Rect(render,CardRoot(c))}));JToken ordinary=JValue.CreateNull();
                            if(pool.Length>0)
                            {
                                var card=CardRoot(pool[0]);var prototype=page.Require<GameObject>("row");var sources=(IDictionary)Up.GetField("Sources",S).GetValue(null);Up.GetMethod("MapSource",S).Invoke(null,new object[]{(GameObject)sources[prototype.GetInstanceID()],card.gameObject});var owned=card.GetComponent<ArtifactCardLayout>().OwnedRects.ToArray();Assert.That(owned.Length,Is.EqualTo(25));Assert.That(owned.All(r=>(string)Identity(r)["guid"]==CardGuid),Is.True);
                                ordinary=new JObject{["root"]=Rect(render,card),["roles"]=new JArray(owned.Select(r=>new JObject{["identity"]=Identity(r),["root"]=Rect(render,r),["style"]=Style(r),["active"]=r.gameObject.activeInHierarchy}))};
                            }
                            var portrait=page.Require<Image>("cardPortrait").rectTransform;var plane=(RectTransform)portrait.parent;var fit=plane.GetComponent<AspectRatioFitter>();Assert.That(fit,Is.Not.Null);Assert.That(fit.aspectMode,Is.EqualTo(AspectRatioFitter.AspectMode.FitInParent));Assert.That((int)Field(fixture,"Requests"),Is.Zero);Assert.That(Field(owner,"pending"),Is.Null);
                            frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["entry"]=entry,["state"]=state,["picker"]=Rect(render,(RectTransform)picker.transform),["portraitPlane"]=Rect(render,plane),["portraitParent"]=Rect(render,(RectTransform)plane.parent),["badgeHeightScale"]=BadgeScale(render,plane,page.Require<BindingMap>("cardBadge"),outsideNodes.ToArray(),picker.transform),["nativeFitEnabled"]=fit.isActiveAndEnabled,["nativeAspect"]=fit.aspectRatio,["outside47"]=outside,["ordinaryCard25"]=ordinary,["visibleCardRoots"]=cardRoots,["listViewport"]=Rect(render,list.viewport),["listContent"]=Rect(render,list.content),["choices"]=((Array)Field(owner,"heroChoices")).Length,["requests"]=0});
                            foreach(var pair in targets)
                            {
                                var r=pair.Value;var parent=(RectTransform)r.parent;Assert.That(parent.rect.width,Is.GreaterThan(0),pair.Key+"/parentX");Assert.That(parent.rect.height,Is.GreaterThan(0),pair.Key+"/parentY");rows.Add(new JObject{["width"]=size.x,["height"]=size.y,["entry"]=entry,["state"]=state,["identity"]=Identity(r),["active"]=r.gameObject.activeInHierarchy,["root"]=Rect(render,r),["parent"]=Rect(render,parent),["style"]=Style(r)});
                            }
                            Save(file,result);page.Require<GameButton>("back").onClick.Invoke();yield return Hidden(picker);yield return Settle();
                        }
                    }
                    finally{((IDisposable)fixture).Dispose();}
                }
                Assert.That(frames.Count,Is.EqualTo(48));Assert.That(rows.Count,Is.EqualTo(2256));Assert.That(HashFile(Asset(Hero)),Is.EqualTo((string)result["sourceSHA256"]));result["complete"]=true;Save(file,result);if(before!=null){Compare(before,result);result["comparisonPassed"]=true;Save(file,result);}
            }
            finally{((IDisposable)data).Dispose();}
        }
        [Test]
        public void SavedEquipRolesHaveStandardAxes()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_EQUIP_QA");var scope=JObject.Parse(File.ReadAllText(Path.Combine(folder,"Scope.json")));var ids=scope["targets"].Select(x=>(string)x["id"]).ToArray();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Hero);var roles=source.GetComponentsInChildren<RectTransform>(true).Where(r=>(string)Raw(r)["guid"]==HeroGuid&&ids.Contains((string)Raw(r)["fileID"])).ToArray();Assert.That(roles.Length,Is.EqualTo(47));var picker=source.GetComponent<BindingMap>().Require<BindingMap>("artifactHeroEquipment").Require<GameObject>("picker");var layout=picker.GetComponent<ArtifactEquipLayout>();Assert.That(layout,Is.Not.Null);Assert.That(picker.GetComponents<ArtifactEquipLayout>().Length,Is.EqualTo(1));Assert.That(layout.OwnedRects,Is.EquivalentTo(roles));layout.CalculateLayoutInputHorizontal();layout.CalculateLayoutInputVertical();Assert.That(new[]{layout.minWidth,layout.preferredWidth,layout.flexibleWidth,layout.minHeight,layout.preferredHeight,layout.flexibleHeight},Is.All.EqualTo(0));Assert.That(roles.Where(r=>!Axis(r.anchorMin.x,r.anchorMax.x)||!Axis(r.anchorMin.y,r.anchorMax.y)).Select(r=>r.name).ToArray(),Is.Empty);
        }
        static void Compare(JObject before,JObject after)
        {
            string Context(JToken value)=>(int)value["width"]+"/"+(int)value["height"]+"/"+(string)value["entry"]+"/"+(string)value["state"];
            var oldFrames=((JArray)before["frames"]).ToDictionary(Context);var frames=(JArray)after["frames"];Assert.That(frames.Count,Is.EqualTo(48));Assert.That(frames.Select(Context),Is.EquivalentTo(oldFrames.Keys));
            foreach(var frame in frames)
            {
                string label=Context(frame);var old=oldFrames[label];Assert.That((int)frame["requests"],Is.Zero);Assert.That((int)frame["choices"],Is.EqualTo((int)old["choices"]));
                foreach(string part in new[]{"picker","portraitPlane","portraitParent","listViewport","listContent"})EqualRect(old[part],frame[part],label+"/"+part);
                foreach(string part in new[]{"nativeFitEnabled","nativeAspect"})Exact(old[part],frame[part],label+"/"+part);
                var a=(JArray)old["outside47"];var b=(JArray)frame["outside47"];Assert.That(b.Count,Is.EqualTo(a.Count),label+"/outsideCount");
                Assert.That(b.Select(node=>(string)node["instancePath"]).Distinct().Count(),Is.EqualTo(b.Count));Assert.That(b.Select(node=>(int)node["runtimeID"]).Distinct().Count(),Is.EqualTo(b.Count));
                var proof=frame["badgeHeightScale"];int inkIndex=(int)proof["contentIndex"],parentIndex=(int)proof["ownerIndex"];Assert.That(inkIndex,Is.InRange(0,b.Count-1));Assert.That(parentIndex,Is.InRange(0,b.Count-1));Assert.That(inkIndex,Is.Not.EqualTo(parentIndex));
                Assert.That(b.Count(node=>(string)node["instancePath"]==(string)proof["contentInstancePath"]),Is.EqualTo(1));Assert.That(b.Count(node=>(string)node["instancePath"]==(string)proof["ownerInstancePath"]),Is.EqualTo(1));
                Assert.That((string)b[inkIndex]["instancePath"],Is.EqualTo((string)proof["contentInstancePath"]));Assert.That((string)b[parentIndex]["instancePath"],Is.EqualTo((string)proof["ownerInstancePath"]));Assert.That((string)b[inkIndex]["parentInstancePath"],Is.EqualTo((string)proof["ownerInstancePath"]));
                Assert.That((int)b[inkIndex]["runtimeID"],Is.EqualTo((int)proof["contentRuntimeID"]));Assert.That((int)b[parentIndex]["runtimeID"],Is.EqualTo((int)proof["ownerRuntimeID"]));Assert.That((int)b[inkIndex]["parentRuntimeID"],Is.EqualTo((int)proof["ownerRuntimeID"]));Assert.That((string)proof["binding"],Is.EqualTo("cardBadge"));
                Assert.That(IsBadgeInk(a[inkIndex]["root"])&&IsBadgeParent(a[parentIndex]["root"]),Is.True);
                for(int i=0;i<a.Count;i++){Exact(a[i]["identity"],b[i]["identity"],label+"/outsideId"+i);Exact(a[i]["active"],b[i]["active"],label+"/outsideActive"+i);if(i==inkIndex)
                    {
                        var oldParent=a[parentIndex]["root"];var parent=b[parentIndex]["root"];
                        Assert.That((float)proof["authoredHeight"],Is.EqualTo(45f));Assert.That((bool)proof["enabled"],Is.True);Exact(proof["controllerIdentity"],new JObject{["guid"]="fc3dae0edbad437d8f6855644e86ec78",["fileID"]="8615593469036352127"},label+"/nativeScaleController");Exact(proof["owner"],parent,label+"/nativeScaleParent");Exact(proof["content"],b[i]["root"],label+"/nativeScaleContent");
                        NativeScale(a[i]["root"],oldParent,label+"/beforeNativeScale");NativeScale(b[i]["root"],parent,label+"/afterNativeScale");
                        float units=(int)frame["height"]/1080f;Vector2 Extent(JToken rect)=>new Vector2((float)rect["size"]["x"]*(float)rect["scale"][0],(float)rect["size"]["y"]*(float)rect["scale"][1])*units;
                        Assert.That(Vector2.Distance(Extent(a[i]["root"]),Extent(b[i]["root"])),Is.LessThanOrEqualTo(.003f),label+"/scaledSize");EqualRect(a[i]["root"],b[i]["root"],label+"/outsideRect"+i,true);
                    }
                    else EqualRect(a[i]["root"],b[i]["root"],label+"/outsideRect"+i);Exact(a[i]["style"],b[i]["style"],label+"/outsideStyle"+i);}
                a=(JArray)old["visibleCardRoots"];b=(JArray)frame["visibleCardRoots"];Assert.That(b.Count,Is.EqualTo(a.Count),label+"/poolCount");for(int i=0;i<a.Count;i++){Exact(a[i]["instanceId"],b[i]["instanceId"],label+"/poolItem"+i);EqualRect(a[i]["root"],b[i]["root"],label+"/poolRect"+i);}
                var oldCard=old["ordinaryCard25"];var card=frame["ordinaryCard25"];
                if(oldCard.Type==JTokenType.Null)Assert.That(card.Type,Is.EqualTo(JTokenType.Null));
                else
                {
                    EqualRect(oldCard["root"],card["root"],label+"/CardRoot");a=(JArray)oldCard["roles"];b=(JArray)card["roles"];Assert.That(b.Count,Is.EqualTo(25));
                    for(int i=0;i<25;i++){Exact(a[i]["identity"],b[i]["identity"],label+"/CardId"+i);Exact(a[i]["active"],b[i]["active"],label+"/CardActive"+i);EqualRect(a[i]["root"],b[i]["root"],label+"/CardRect"+i);Exact(a[i]["style"],b[i]["style"],label+"/CardStyle"+i);}
                }
            }
            string Key(JToken value)=>Context(value)+"/"+(string)value["identity"]["fileID"];
            var oldRows=((JArray)before["rows"]).ToDictionary(Key);var rows=(JArray)after["rows"];Assert.That(rows.Count,Is.EqualTo(2256));Assert.That(rows.Select(Key),Is.EquivalentTo(oldRows.Keys));
            foreach(var row in rows)
            {
                string label=Key(row);var old=oldRows[label];Exact(old["identity"],row["identity"],label+"/identity");Exact(old["active"],row["active"],label+"/active");EqualRect(old["root"],row["root"],label+"/root");EqualRect(old["parent"],row["parent"],label+"/parent");Exact(old["style"],row["style"],label+"/style");var min=row["root"]["anchorMin"];var max=row["root"]["anchorMax"];Assert.That(Axis((float)min["x"],(float)max["x"])&&Axis((float)min["y"],(float)max["y"]),Is.True,label+"/canonical");
            }
        }
        static void EqualRect(JToken a,JToken b,string label,bool nativeHeightScale=false)
        {
            Exact(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");Assert.That(b["corners"].Count(),Is.EqualTo(4));for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);
            foreach(string key in new[]{"pivot","rotation"})Exact(a[key],b[key],label+"/"+key);if(!nativeHeightScale)Exact(a["scale"],b["scale"],label+"/scale");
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
        [Test]
        public void AuthoredBadgeScaleRequiresItsMeasuredParentHeight()
        {
            var parent=new JObject{["size"]=new JObject{["y"]=90f}};var ink=new JObject{["scale"]=new JArray(2f,2f,1f)};NativeScale(ink,parent,"validNativeRatio");
            ink["scale"]=new JArray(2.00000024f,2.00000024f,1f);Assert.Throws<AssertionException>(()=>NativeScale(ink,parent,"wrongOneUlpRatio"));
            ink["scale"]=new JArray(2f,1.99999988f,1f);Assert.Throws<AssertionException>(()=>NativeScale(ink,parent,"nonUniform"));
            ink["scale"]=new JArray(2f,2f,1.00000012f);Assert.Throws<AssertionException>(()=>NativeScale(ink,parent,"wrongZ"));
        }
        static void NativeScale(JToken ink,JToken parent,string label)
        {
            float height=(float)parent["size"]["y"];Assert.That(height,Is.GreaterThan(0),label+"/positiveParent");float expected=height/45f;
            Assert.That((float)ink["scale"][0],Is.EqualTo(expected),label+"/parentHeightOver45");Assert.That((float)ink["scale"][1],Is.EqualTo(expected),label+"/uniformY");Assert.That((float)ink["scale"][2],Is.EqualTo(1f),label+"/z");
        }
        static bool IsBadgeInk(JToken rect)=>(string)rect["identity"]["guid"]=="fc3dae0edbad437d8f6855644e86ec78"&&(string)rect["identity"]["fileID"]=="6896202649764892646";
        static bool IsBadgeParent(JToken rect)=>(string)rect["identity"]["guid"]=="fc3dae0edbad437d8f6855644e86ec78"&&(string)rect["identity"]["fileID"]=="594511391337610330";
        static string InstancePath(Transform node,Transform root)=>node==root?"":InstancePath(node.parent,root)+"/"+node.name+"["+node.GetSiblingIndex()+"]";
        static JObject BadgeScale(AnchorRenderScope render,RectTransform plane,BindingMap map,RectTransform[] outside,Transform picker)
        {
            // cardBadge identifies this actual instance; header currency badges share
            // every sourceUID and therefore cannot be selected by sourceUID alone.
            Assert.That(map.transform.parent,Is.SameAs(plane));var layout=map.Require<AuthoredHeightLayout>("scaleLayout");var content=map.Require<RectTransform>("sourceGroup");Assert.That(layout.gameObject,Is.SameAs(map.gameObject));Assert.That(content.parent,Is.SameAs(layout.transform));var owner=(RectTransform)layout.transform;
            Assert.That(IsBadgeInk(Rect(render,content)),Is.True);Assert.That(IsBadgeParent(Rect(render,owner)),Is.True);Assert.That(outside.Count(value=>value==content),Is.EqualTo(1));Assert.That(outside.Count(value=>value==owner),Is.EqualTo(1));
            return new JObject{["binding"]="cardBadge",["controllerIdentity"]=Identity(layout),["authoredHeight"]=layout.AuthoredHeight,["enabled"]=layout.enabled,["ownerIndex"]=Array.IndexOf(outside,owner),["contentIndex"]=Array.IndexOf(outside,content),["ownerRuntimeID"]=owner.GetInstanceID(),["contentRuntimeID"]=content.GetInstanceID(),["ownerInstancePath"]=InstancePath(owner,picker),["contentInstancePath"]=InstancePath(content,picker),["owner"]=Rect(render,owner),["content"]=Rect(render,content)};
        }
        static IEnumerator Select(object owner,ScrollRect list,string field,string id)
        {
            foreach(float position in new[]{1f,0f})
            {
                list.StopMovement();list.verticalNormalizedPosition=position;list.onValueChanged.Invoke(list.normalizedPosition);yield return Settle();var found=((IEnumerable)Field(owner,field)).Cast<object>().Where(c=>Item(c)?.instanceId==id&&CardRoot(c).gameObject.activeInHierarchy).ToArray();if(found.Length==0)continue;Assert.That(found.Length,Is.EqualTo(1));CardRoot(found[0]).GetComponent<BindingMap>().Require<GameButton>("artifactCardButton").onClick.Invoke();yield break;
            }
            Assert.Fail("Actual top/bottom pool "+field+" cannot display "+id);
        }
        static ArtifactInventoryItem Item(object card)=>(ArtifactInventoryItem)card.GetType().GetProperty("Item",I).GetValue(card);
        static RectTransform CardRoot(object card)=>(RectTransform)card.GetType().GetProperty("Root",I).GetValue(card);
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Visible(GameObject root){float until=Time.realtimeSinceStartup+5;while(Time.realtimeSinceStartup<until){var cg=root.GetComponent<CanvasGroup>();if(root.activeInHierarchy&&(!cg||cg.alpha>=.99999f)&&Vector3.Distance(root.transform.localScale,Vector3.one)<.00001f)yield break;yield return null;}Assert.Fail("Actual window failed to reach visible state: "+root.name);}
        static IEnumerator Hidden(GameObject root){float until=Time.realtimeSinceStartup+5;while(root.activeSelf&&Time.realtimeSinceStartup<until)yield return null;Assert.That(root.activeSelf,Is.False);}
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static JObject Raw(Object value)=>(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{value});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static JObject Style(RectTransform rect)=>(JObject)typeof(ArtifactDetailProbe).GetMethod("Style",S).Invoke(null,new object[]{rect});
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static string Asset(string path)=>Path.Combine(Application.dataPath,"..",path);
        static string HashFile(string file){using var sha=SHA256.Create();using var input=File.OpenRead(file);return BitConverter.ToString(sha.ComputeHash(input)).Replace("-","").ToLowerInvariant();}
        static void Save(string file,JObject data)=>File.WriteAllText(file,data.ToString());
    }
}
#endif
