#if UNITY_EDITOR
using System;
using System.Collections;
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
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ArtifactDetailProbe
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Card="Assets/Game/Modules/Home/Res/Prefab/ArtifactInventoryCard.prefab";
        const string HeroGuid="5df659e978850ac4abd5aaa2b21c121a",CardGuid="35f96ec1b8b148a09f00b0b41639f72b";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Up=typeof(ArtifactUpProbe);
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)};
        static readonly string[] States={"FiveWornSkill","FiveWornStory","FiveFreeSkill","FiveLockedMax","ThreeFreeSkill","Empty","Reopened"};
        [UnityTest,Timeout(180000)]
        public IEnumerator RealBagDetailRolesFollowLayoutBrowserAcrossFourParents()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_DETAIL_QA");Assert.That(Path.IsPathRooted(folder),Is.True);
            string scopePath=Path.Combine(folder,"Scope.json");Assert.That(HashFile(scopePath),Is.EqualTo("99d65a95104de5fcb8e7d778a2adbf45762da7b6ce952985e41b1ca10f4bf68f"));var scope=JObject.Parse(File.ReadAllText(scopePath));var ids=scope["targets"].Select(row=>(string)row["id"]).ToArray();Assert.That(ids.Distinct().Count(),Is.EqualTo(48));
            string phase=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_DETAIL_PHASE")??"Before";Assert.That(phase=="Before"||phase=="After",Is.True);
            string file=Path.Combine(folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));JObject before=null;
            if(phase=="After"){string baseline=Path.Combine(folder,"Before","Geometry.json");Assert.That(HashFile(baseline),Is.EqualTo("388284f2dd473db2c0bf3cfb05978f795f92a72971203f524400e0e2ed97c13c"));before=JObject.Parse(File.ReadAllText(baseline));Assert.That((bool)before["complete"],Is.True);}
            var narrow=typeof(ArtifactCardProbe).GetNestedType("NarrowAssets",BindingFlags.NonPublic);
            var data=Activator.CreateInstance(narrow,I,null,new object[]{Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_DETAIL_DATA")},null);
            try
            {
                var heroes=(HomeHeroArt)Field(data,"Heroes");var art=(ArtifactArtCatalog)Field(data,"Artifacts");var frames=new JArray();var rows=new JArray();
                var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["targets"]=JArray.FromObject(ids),["sourceSHA256"]=HashAsset(Hero),["cardSHA256"]=HashAsset(Card),
                    ["boundary"]="Actual completeHeroInventory/Artifact Binder, exact adopted2-template/c1001/sprite NarrowAssets, realtabArtifacts and realpooledcard/skill/story callbacks. Local readonly authority-shaped snapshots cover worn/free/lockedMax/3star/empty/reopened without API/write. Scope48ownHero nodes includes nativeLayoutBrowser root and semanticActions/Description containers; no fixedparent assumption. SharedCard25, Badge, scrollcontent/text and existingCommon CTA roots/labels are separate measured boundaries. Worn/Picker/Enhancement owners stay closed. Source metadata/IDs preserved; no fullHomeHeroArt/native model/Forcemesh/glyph/PNG/audio/network or visual acceptance. Legacy pickingMaterial is not manufactured as a natural entry."};Save(file,result);
                foreach(var size in Sizes)
                {
                    using var render=new AnchorRenderScope(size);render.Camera.enabled=false;
                    var type=Up.GetNestedType("Fixture",BindingFlags.NonPublic);var fixture=Activator.CreateInstance(type,true);
                    try
                    {
                        var open=(System.Threading.Tasks.Task)type.GetMethod("OpenWithArt",I).Invoke(fixture,new object[]{render.Root.transform,heroes,art});while(!open.IsCompleted)yield return null;open.GetAwaiter().GetResult();
                        var root=(GameObject)type.GetProperty("Root",I).GetValue(fixture);var map=root.GetComponent<BindingMap>();var owner=Field(fixture,"artifacts");
                        foreach(var button in root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
                        var snapshot=(ArtifactInventorySnapshot)Field(owner,"snapshot");var all=snapshot.artifacts;int used=snapshot.used;
                        var target=all.Single(item=>item.instanceId=="Target");var three=all.Single(item=>item.instanceId=="Spare0");
                        var detail=(RectTransform)map.Require<GameObject>("artifactDetail").transform;var browser=map.Require<RectTransform>("artifactBrowser");var scroll=map.Require<ScrollRect>("artifactItems");var description=map.Require<ScrollRect>("artifactDescriptionScroll");
                        var targets=detail.GetComponentsInChildren<RectTransform>(true).Where(rect=>(string)Identity(rect)["guid"]==HeroGuid&&ids.Contains((string)Identity(rect)["fileID"])).ToDictionary(rect=>(string)Identity(rect)["fileID"]);Assert.That(targets.Keys,Is.EquivalentTo(ids));
                        var heroPage=map.Require<BindingMap>("artifactHeroEquipment");
                        foreach(string state in States)
                        {
                            snapshot.artifacts=state=="Empty"?Array.Empty<ArtifactInventoryItem>():all;snapshot.used=state=="Empty"?0:used;
                            target.heroInstanceId=state=="FiveWornSkill"||state=="FiveWornStory"||state=="Reopened"?"Hero":null;target.locked=state=="FiveLockedMax";target.limitBreaks=state=="FiveLockedMax"?5:0;target.level=state=="FiveLockedMax"?30:0;target.experience=art.Catalog.ExperienceForLevel(target.level);
                            three.heroInstanceId=null;three.locked=false;three.level=0;three.limitBreaks=0;three.experience=0;
                            // Both callbacks are real: reopening reads the same local authoritative snapshot,
                            // runs native ordering/Refresh/LayoutBrowser and never guesses a virtualized index.
                            map.Require<GameButton>("tabHeroes").onClick.Invoke();yield return Settle();map.Require<GameButton>("tabArtifacts").onClick.Invoke();yield return Settle();
                            RectTransform selectedCard=null;
                            if(state!="Empty")
                            {
                                string chosen=state=="ThreeFreeSkill"?"Spare0":"Target";
                                foreach(float position in new[]{1f,0f})
                                {
                                    scroll.StopMovement();scroll.verticalNormalizedPosition=position;scroll.onValueChanged.Invoke(scroll.normalizedPosition);yield return Settle();
                                    var cards=((IEnumerable)Field(owner,"cards")).Cast<object>().Where(card=>((ArtifactInventoryItem)card.GetType().GetProperty("Item",I).GetValue(card))?.instanceId==chosen&&((RectTransform)card.GetType().GetProperty("Root",I).GetValue(card)).gameObject.activeInHierarchy).ToArray();
                                    if(cards.Length==0)continue;Assert.That(cards.Length,Is.EqualTo(1));selectedCard=(RectTransform)cards[0].GetType().GetProperty("Root",I).GetValue(cards[0]);selectedCard.GetComponent<BindingMap>().Require<GameButton>("artifactCardButton").onClick.Invoke();break;
                                }
                                Assert.That(selectedCard,Is.Not.Null,"Actual native top/bottom pool must contain "+chosen);yield return Settle();
                                map.Require<GameButton>(state=="FiveWornStory"?"artifactDetailStoryTab":"artifactDetailSkillTab").onClick.Invoke();yield return Settle();
                                Assert.That(((ArtifactInventoryItem)Field(owner,"selected")).instanceId,Is.EqualTo(chosen));Assert.That(detail.gameObject.activeInHierarchy,Is.True);
                            }
                            else Assert.That(detail.gameObject.activeSelf,Is.False);
                            Assert.That((int)Field(fixture,"Requests"),Is.Zero);Assert.That(Field(owner,"pending"),Is.Null);Assert.That((bool)Field(owner,"pickingMaterial"),Is.False);
                            Assert.That(heroPage.Require<GameObject>("popup").activeSelf,Is.False);Assert.That(heroPage.Require<GameObject>("picker").activeSelf,Is.False);Assert.That(Field(owner,"enhancementTarget"),Is.Null);
                            var outside=new JArray();
                            foreach(var rect in detail.GetComponentsInChildren<RectTransform>(true))
                            {
                                var identity=Identity(rect);if(string.IsNullOrEmpty((string)identity["guid"])||((string)identity["guid"]==HeroGuid&&ids.Contains((string)identity["fileID"])))continue;
                                outside.Add(new JObject{["identity"]=identity,["active"]=rect.gameObject.activeInHierarchy,["root"]=Rect(render,rect),["style"]=Style(rect)});
                            }
                            JToken cardBoundary=JValue.CreateNull();
                            if(selectedCard)
                            {
                                var prototype=map.Require<GameObject>("artifactCard");var sources=(IDictionary)Up.GetField("Sources",S).GetValue(null);var persistent=(GameObject)sources[prototype.GetInstanceID()];
                                Up.GetMethod("MapSource",S).Invoke(null,new object[]{persistent,selectedCard.gameObject});var layout=selectedCard.GetComponent<ArtifactCardLayout>();Assert.That(layout,Is.Not.Null);var own=layout.OwnedRects.ToArray();Assert.That(own.Length,Is.EqualTo(25));
                                Assert.That(own.All(rect=>(string)Identity(rect)["guid"]==CardGuid),Is.True);Assert.That(own.Select(rect=>(string)Identity(rect)["fileID"]).Distinct().Count(),Is.EqualTo(25));
                                cardBoundary=new JObject{["root"]=Rect(render,selectedCard),["roles"]=new JArray(own.Select(rect=>new JObject{["identity"]=Identity(rect),["root"]=Rect(render,rect),["active"]=rect.gameObject.activeInHierarchy,["style"]=Style(rect)}))};
                            }
                            var last=(Vector2)Field(owner,"lastBrowserSize");Assert.That(Vector2.Distance(last,browser.rect.size),Is.LessThanOrEqualTo(.003f));float expected=Mathf.Min(598.5f,browser.rect.width*.34f);Assert.That(detail.rect.width,Is.EqualTo(expected).Within(.003f));
                            frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["browser"]=Rect(render,browser),["detail"]=Rect(render,detail),["actualLayoutBrowserSize"]=V(last),["expectedSideWidth"]=expected,["requests"]=0,["outsideOwn48"]=outside,["sharedCard25"]=cardBoundary,["descriptionViewport"]=Rect(render,description.viewport),["descriptionContent"]=Rect(render,description.content),["descriptionNormalized"]=description.verticalNormalizedPosition,["descriptionScrollableSpan"]=Mathf.Max(0,description.content.rect.height-description.viewport.rect.height)});
                            foreach(var pair in targets)
                            {
                                var rect=pair.Value;var parent=(RectTransform)rect.parent;Assert.That(parent.rect.width,Is.GreaterThan(0),pair.Key+"/actualParentX");Assert.That(parent.rect.height,Is.GreaterThan(0),pair.Key+"/actualParentY");
                                rows.Add(new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["identity"]=Identity(rect),["active"]=rect.gameObject.activeInHierarchy,["root"]=Rect(render,rect),["parent"]=Rect(render,parent),["style"]=Style(rect)});
                            }
                            Save(file,result);
                        }
                    }
                    finally{((IDisposable)fixture).Dispose();}
                }
                Assert.That(frames.Count,Is.EqualTo(28));Assert.That(rows.Count,Is.EqualTo(1344));Assert.That(HashAsset(Hero),Is.EqualTo((string)result["sourceSHA256"]));Assert.That(HashAsset(Card),Is.EqualTo((string)result["cardSHA256"]));result["complete"]=true;Save(file,result);
                if(before!=null){Compare(before,result);result["comparisonPassed"]=true;Save(file,result);}
            }
            finally{((IDisposable)data).Dispose();}
        }
        [Test]
        public void SavedDetailSourceRolesUseStandardAxes()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_DETAIL_QA");var scope=JObject.Parse(File.ReadAllText(Path.Combine(folder,"Scope.json")));var ids=scope["targets"].Select(row=>(string)row["id"]).ToArray();
            var saved=AssetDatabase.LoadAssetAtPath<GameObject>(Hero);var roles=saved.GetComponentsInChildren<RectTransform>(true).Where(rect=>ids.Contains((string)RawIdentity(rect)["fileID"])&&(string)RawIdentity(rect)["guid"]==HeroGuid).ToArray();Assert.That(roles.Length,Is.EqualTo(48));
            var detail=(RectTransform)saved.GetComponent<BindingMap>().Require<GameObject>("artifactDetail").transform;var layout=detail.GetComponent<ArtifactDetailLayout>();Assert.That(layout,Is.Not.Null);Assert.That(detail.GetComponents<ArtifactDetailLayout>().Length,Is.EqualTo(1));Assert.That(layout.OwnedRects,Is.EquivalentTo(roles));
            layout.CalculateLayoutInputHorizontal();layout.CalculateLayoutInputVertical();Assert.That(new[]{layout.minWidth,layout.preferredWidth,layout.flexibleWidth,layout.minHeight,layout.preferredHeight,layout.flexibleHeight},Is.All.EqualTo(0),"Detail cannot request space from LayoutBrowser.");
            var errors=roles.Where(rect=>!Axis(rect.anchorMin.x,rect.anchorMax.x)||!Axis(rect.anchorMin.y,rect.anchorMax.y)).Select(rect=>(string)RawIdentity(rect)["fileID"]+"/"+rect.name).ToArray();Assert.That(errors,Is.Empty,"All48 saved roles need standard authored axes; actual responsive/scroll/layout owners still retain their separate semantics.");
        }
        static void Compare(JObject before,JObject after)
        {
            string Context(JToken value)=>(int)value["width"]+"/"+(int)value["height"]+"/"+(string)value["state"];
            var oldFrames=((JArray)before["frames"]).ToDictionary(Context);var frames=(JArray)after["frames"];Assert.That(frames.Count,Is.EqualTo(28));Assert.That(frames.Select(Context),Is.EquivalentTo(oldFrames.Keys));
            foreach(var frame in frames)
            {
                string label=Context(frame);var old=oldFrames[label];Assert.That((int)frame["requests"],Is.Zero);
                foreach(string part in new[]{"browser","detail","descriptionViewport","descriptionContent"})EqualRect(old[part],frame[part],label+"/"+part);
                var a=(JArray)old["outsideOwn48"];var b=(JArray)frame["outsideOwn48"];Assert.That(b.Count,Is.EqualTo(a.Count),label+"/outsideBoundaryCount");
                for(int i=0;i<a.Count;i++){Exact(a[i]["identity"],b[i]["identity"],label+"/boundaryIdentity"+i);Assert.That((bool)b[i]["active"],Is.EqualTo((bool)a[i]["active"]));EqualRect(a[i]["root"],b[i]["root"],label+"/boundaryRect"+i);Exact(a[i]["style"],b[i]["style"],label+"/boundaryStyle"+i);}
                var oldCard=old["sharedCard25"];var card=frame["sharedCard25"];
                if(oldCard.Type==JTokenType.Null)Assert.That(card.Type,Is.EqualTo(JTokenType.Null));
                else
                {
                    EqualRect(oldCard["root"],card["root"],label+"/CardRoot");var x=(JArray)oldCard["roles"];var y=(JArray)card["roles"];Assert.That(y.Count,Is.EqualTo(25));
                    for(int i=0;i<25;i++){Exact(x[i]["identity"],y[i]["identity"],label+"/CardIdentity"+i);Assert.That((bool)y[i]["active"],Is.EqualTo((bool)x[i]["active"]));EqualRect(x[i]["root"],y[i]["root"],label+"/CardRect"+i);Exact(x[i]["style"],y[i]["style"],label+"/CardStyle"+i);}
                }
                if(Mathf.Max((float)old["descriptionScrollableSpan"],(float)frame["descriptionScrollableSpan"])>.003f)Assert.That((float)frame["descriptionNormalized"],Is.EqualTo((float)old["descriptionNormalized"]).Within(.003f),label+"/scrollNormalized");
            }
            string Key(JToken value)=>Context(value)+"/"+(string)value["identity"]["fileID"];
            var oldRows=((JArray)before["rows"]).ToDictionary(Key);var rows=(JArray)after["rows"];Assert.That(rows.Count,Is.EqualTo(1344));Assert.That(rows.Select(Key),Is.EquivalentTo(oldRows.Keys));
            foreach(var row in rows)
            {
                string label=Key(row);var old=oldRows[label];Exact(old["identity"],row["identity"],label+"/identity");Assert.That((bool)row["active"],Is.EqualTo((bool)old["active"]),label+"/active");EqualRect(old["root"],row["root"],label+"/root");EqualRect(old["parent"],row["parent"],label+"/parent");Exact(old["style"],row["style"],label+"/style");
                var min=row["root"]["anchorMin"];var max=row["root"]["anchorMax"];Assert.That(Axis((float)min["x"],(float)max["x"])&&Axis((float)min["y"],(float)max["y"]),Is.True,label+"/canonical");
            }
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
        static JObject Style(RectTransform rect)
        {
            var value=new JObject();if(rect.TryGetComponent<Graphic>(out var graphic)){value["enabled"]=graphic.enabled;value["color"]=new JArray(graphic.color.r,graphic.color.g,graphic.color.b,graphic.color.a);value["raycast"]=graphic.raycastTarget;}
            if(rect.TryGetComponent<Image>(out var image)){value["sprite"]=RawIdentity(image.sprite);value["type"]=(int)image.type;value["ppu"]=image.pixelsPerUnitMultiplier;value["preserveAspect"]=image.preserveAspect;}
            if(rect.TryGetComponent<GameText>(out var text)){value["font"]=RawIdentity(text.font);value["material"]=RawIdentity(text.fontSharedMaterial);value["fontSize"]=text.fontSize;value["fontStyle"]=(int)text.fontStyle;value["lineSpacing"]=text.lineSpacing;value["characterSpacing"]=text.characterSpacing;}
            return value;
        }
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static JObject RawIdentity(Object value)=>(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{value});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static JObject V(Vector2 v)=>new JObject{["x"]=v.x,["y"]=v.y};
        static string HashAsset(string path)=>HashFile(Path.Combine(Application.dataPath,"..",path));
        static string HashFile(string path){using var hash=SHA256.Create();using var file=File.OpenRead(path);return BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").ToLowerInvariant();}
        static void Save(string file,JObject data)=>File.WriteAllText(file,data.ToString());
    }
}
#endif
