#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class TowerBadgeProbe
    {
        const string Page="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab",ScopeSha="e8c079ba3ae5c292befd9312480e53628b1f3b5f9b9d191c07b848309c58ab55";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Native=typeof(TowerNativeProbe),Tail=typeof(TowerTailProbe),Up=typeof(ArtifactUpProbe);
        static readonly string[] States={"Authored","Empty","Filled","Last10","Commands","SwapStart","SwapEnd","History","Reopened"};
        [UnityTest,Timeout(300000)]
        public IEnumerator MeasureEightBadgeConsumersAndActualParents()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_TOWER_BADGE_QA");Assert.That(Path.IsPathRooted(folder),Is.True);Assert.That(Hash(Path.Combine(folder,"Scope.json")),Is.EqualTo(ScopeSha));Assert.That(Hash(Path.Combine(folder,"Metadata.json")),Is.EqualTo("7d2f73d14ba954ee312a56c722e368877e1b92c6e8bf36bf2d38f1bbff549105"));var scope=Read(Path.Combine(folder,"Scope.json"));var metadata=Read(Path.Combine(folder,"Metadata.json"));bool after=Environment.GetEnvironmentVariable("ASTRAL_TOWER_BADGE_PHASE")=="After";JObject before=null;if(after){string prior=Path.Combine(folder,"Before","Geometry.json");Assert.That(Hash(prior),Is.EqualTo("915d3ced8384527efe40d193fe19dc55771d968c40323ec86851497def3b472a"));before=Read(prior);Assert.That((bool)before["complete"],Is.True);}PinOriginalConsumers(scope,!after);string file=Path.Combine(folder,after?"After":"Before","Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));var frames=new JArray();var rows=new JArray();var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["scopeSHA256"]=ScopeSha,["sourceSHA256"]=Hash(Asset(Page)),["metaSHA256"]=Hash(Asset(Page+".meta")),["badgeSHA256"]=Hash(Asset((string)scope["badgeSource"])),["method"]="Independent8 consumer roots via exact allyLevel0..3/enemyLevel0..3 BindingMap+fullpath+PFI pins. Reuses frozenNative38 actualFixture/seat event clock endpoints, actual challenge/squad2/10/swap/history/reopen. No source Rect setters, forced warmup, new hero data, network/economics/models/PNG/audio/glyph mesh. Root/UnitInfo/Pad/all5 badgeRects and exact current27-height owner field/pointer/native-cache states recorded separately. Natural preset has three heroes: fourth slot visibility gap remains explicit."};Save(file,result);
            try
            {
                foreach(var ratio in scope["ratios"])
                {
                    var size=new Vector2Int((int)ratio[0],(int)ratio[1]);using var render=new AnchorRenderScope(size);render.Camera.enabled=false;using var fixture=new Fixture(render.Root.transform,metadata);var root=fixture.Root.transform;var consumers=scope["targets"].ToDictionary(role=>(string)role["binding"],role=>fixture.Ui.Require<BindingMap>((string)role["binding"]));Assert.That(consumers.Values.Select(map=>map.transform).Distinct().Count(),Is.EqualTo(8));object animation=null;
                    foreach(string state in States)
                    {
                        if(state=="Empty"){yield return Await(fixture.Open());fixture.Call("OpenFormation");yield return fixture.Ready();animation=Activator.CreateInstance(Native.GetNestedType("AnimationWriter",BindingFlags.NonPublic),I,null,new object[]{fixture.Ui},null);}
                        if(state=="Filled")fixture.Call("ChooseSquad",2);
                        if(state=="Last10")fixture.Call("ChooseSquad",10);
                        if(state=="Commands")fixture.Ui.Require<GameButton>("position0").onClick.Invoke();
                        if(state=="SwapStart"){fixture.Ui.Require<GameButton>("change1").onClick.Invoke();animation.GetType().GetMethod("Sample",I).Invoke(animation,new object[]{false});}
                        if(state=="SwapEnd")animation.GetType().GetMethod("Sample",I).Invoke(animation,new object[]{true});
                        if(state=="History"){fixture.Original("CloseFormation");yield return Hidden(fixture.Ui.gameObject);fixture.Original("OpenHistory");yield return Visible(fixture.Ui.gameObject);}
                        if(state=="Reopened"){fixture.Ui.Require<GameButton>("historyBack").onClick.Invoke();yield return Hidden(fixture.Ui.gameObject);fixture.Call("OpenFormation");yield return fixture.Ready();}
                        if(state!="SwapStart"&&state!="SwapEnd")yield return Settle();fixture.Call("AssertNoEconomicOrMedia");frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["root"]=Rect(render,(RectTransform)root),["formationActive"]=fixture.Ui.Require<GameObject>("scene").activeInHierarchy,["historyActive"]=fixture.Ui.Require<GameObject>("history").activeInHierarchy});
                        foreach(var role in scope["targets"])
                        {
                            string key=(string)role["binding"];var map=consumers[key];var rect=(RectTransform)map.transform;var parent=(RectTransform)rect.parent;var tag=fixture.Ui.Require<GameObject>((string)role["tagBinding"]);Assert.That(parent,Is.SameAs(tag.transform),key+"/actualBoundUnitInfo");Assert.That(PathNames(rect,root),Is.EqualTo(((string)role["path"]).Substring(fixture.Root.name.Length+1)),key+"/uniqueFullPath");Assert.That((string)Identity(rect)["guid"],Is.EqualTo((string)scope["badgeGUID"]));Assert.That((string)Identity(rect)["fileID"],Is.EqualTo((string)role["sourceRootID"]));Assert.That((string)Raw(parent)["fileID"],Is.EqualTo((string)role["parentID"]));Assert.That(parent.rect.width,Is.GreaterThan(0),key+"/positiveActualParentX");Assert.That(parent.rect.height,Is.GreaterThan(0),key+"/positiveActualParentY");var owner=map.GetComponent<AuthoredHeightLayout>();Assert.That(owner,Is.Not.Null);Assert.That(map.GetComponents<AuthoredHeightLayout>().Length,Is.EqualTo(1));Assert.That(owner.AuthoredHeight,Is.EqualTo((float)scope["authoredHeight"]));var content=(RectTransform)typeof(AuthoredHeightLayout).GetField("content",I).GetValue(owner);Assert.That(content.parent,Is.SameAs(rect));float expected=rect.rect.height/owner.AuthoredHeight;bool exact=content.localScale.x==expected&&content.localScale.y==expected&&content.localScale.z==1; if(rect.gameObject.activeInHierarchy)Assert.That(exact,Is.True,key+"/visibleActualParentHOver27");
                            rows.Add(new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["binding"]=key,["instanceID"]=role["instanceID"].DeepClone(),["consumer"]=Node(render,rect,root),["parent"]=Node(render,parent,root),["pad"]=Node(render,(RectTransform)parent.parent,root),["badgeNodes"]=new JArray(rect.GetComponentsInChildren<RectTransform>(true).Select(value=>Node(render,value,root))),["nativeHeight"]=new JObject{["controller"]=Identity(owner),["content"]=Identity(content),["authoredHeight"]=owner.AuthoredHeight,["actualRootHeight"]=rect.rect.height,["expectedScale"]=expected,["actualScale"]=new JArray(content.localScale.x,content.localScale.y,content.localScale.z),["exactRatioNow"]=exact,["enabled"]=owner.enabled,["active"]=owner.isActiveAndEnabled,["contentRuntimeID"]=content.GetInstanceID(),["fieldContentRuntimeID"]=((RectTransform)typeof(AuthoredHeightLayout).GetField("content",I).GetValue(owner)).GetInstanceID(),["actualParentRuntimeID"]=content.parent.GetInstanceID(),["rootRuntimeID"]=rect.GetInstanceID()},["naturalVisibility"]=key.EndsWith("3",StringComparison.Ordinal)?"Fourth slot absent in genuine three-hero data; source/hidden-parent geometry only.":"Actual natural visible/hidden states recorded."});
                        }
                    }
                    Save(file,result);
                }
                Assert.That(frames.Count,Is.EqualTo(36));Assert.That(rows.Count,Is.EqualTo(288));var dimensions=new JArray();foreach(var group in rows.GroupBy(row=>(string)row["binding"]))
                {
                    var first=group.First()["parent"]["root"]["size"];foreach(var row in group){Assert.That((float)row["parent"]["root"]["size"]["x"],Is.EqualTo((float)first["x"]),group.Key+"/exactFixedParentX");Assert.That((float)row["parent"]["root"]["size"]["y"],Is.EqualTo((float)first["y"]),group.Key+"/exactFixedParentY");}dimensions.Add(new JObject{["binding"]=group.Key,["actualLogicalParentSize"]=first.DeepClone(),["observations"]=group.Count(),["visibleObservations"]=group.Count(row=>(bool)row["consumer"]["active"]),["exactFixedAcrossFourRatiosAndStates"]=true});
                }
                Assert.That(dimensions.Count,Is.EqualTo(8));Assert.That(Hash(Asset(Page)),Is.EqualTo((string)result["sourceSHA256"]));PinOriginalConsumers(scope,!after);result["dimensions"]=dimensions;result["complete"]=true;Save(file,result);if(before!=null){Compare(before,result);result["comparisonPassed"]=true;}
            }
            finally{Save(file,result);}
        }
        [Test]
        public void EightBadgePlacementsUseCenteredSavedAnchors()
        {
            var scope=Read(Path.Combine(Environment.GetEnvironmentVariable("ASTRAL_TOWER_BADGE_QA"),"Scope.json"));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page).GetComponent<BindingMap>();var ui=source.Require<GameObject>("overlay").GetComponent<BindingMap>();Assert.That(scope["targets"].Count(),Is.EqualTo(8));foreach(var role in scope["targets"]){var rect=(RectTransform)ui.Require<BindingMap>((string)role["binding"]).transform;Assert.That(rect.anchorMin,Is.EqualTo(Vector2.one*.5f),(string)role["binding"]);Assert.That(rect.anchorMax,Is.EqualTo(Vector2.one*.5f),(string)role["binding"]);}
        }
        sealed class Fixture:IDisposable
        {
            readonly object value,original;readonly Type type,inner;internal readonly GameObject Root;internal readonly BindingMap Ui;
            internal Fixture(Transform parent,JObject metadata){type=Native.GetNestedType("Fixture",BindingFlags.NonPublic);value=Activator.CreateInstance(type,I,null,new object[]{parent,metadata},null);Root=(GameObject)type.GetField("Root",I).GetValue(value);Ui=(BindingMap)type.GetField("Ui",I).GetValue(value);original=type.GetField("actual",I).GetValue(value);inner=original.GetType();}
            internal object Call(string key,params object[] args)=>type.GetMethod(key,I).Invoke(value,args);internal object Original(string key,params object[] args)=>inner.GetMethod(key,I).Invoke(original,args);internal Task Open()=>(Task)Call("Open");internal IEnumerator Ready()=>(IEnumerator)Call("FormationReady");public void Dispose()=>((IDisposable)value).Dispose();
        }
        static void Compare(JObject before,JObject after)
        {
            string Key(JToken value)=>(int)value["width"]+"/"+(int)value["height"]+"/"+(string)value["state"];var oldFrames=before["frames"].ToDictionary(Key);Assert.That(after["frames"].Select(Key),Is.EquivalentTo(oldFrames.Keys));foreach(var frame in after["frames"])Tail.GetMethod("CompareToken",S).Invoke(null,new object[]{oldFrames[Key(frame)],frame,"frames/"+Key(frame)});string RowKey(JToken value)=>Key(value)+"/"+(string)value["binding"];var oldRows=before["rows"].ToDictionary(RowKey);Assert.That(after["rows"].Select(RowKey),Is.EquivalentTo(oldRows.Keys));foreach(var row in after["rows"]){var a=oldRows[RowKey(row)].DeepClone();var b=row.DeepClone();foreach(var token in new[]{a,b}){var proof=(JObject)token["nativeHeight"];Assert.That((int)proof["contentRuntimeID"],Is.EqualTo((int)proof["fieldContentRuntimeID"]));Assert.That((int)proof["actualParentRuntimeID"],Is.EqualTo((int)proof["rootRuntimeID"]));Assert.That((float)proof["authoredHeight"],Is.EqualTo(27f));Assert.That((bool)proof["exactRatioNow"],Is.True,"All288 original native owner states were exact, no hidden-cache waiver.");foreach(string key in new[]{"contentRuntimeID","fieldContentRuntimeID","actualParentRuntimeID","rootRuntimeID"})proof.Remove(key);}Tail.GetMethod("CompareToken",S).Invoke(null,new object[]{a,b,"rows/"+RowKey(row)});}foreach(string pin in new[]{"scopeSHA256","metaSHA256","badgeSHA256"})Assert.That((string)after[pin],Is.EqualTo((string)before[pin]));
        }
        static void PinOriginalConsumers(JObject scope,bool original)
        {
            Assert.That(Hash(Asset(Page+".meta")),Is.EqualTo((string)scope["metaSHA256"]));Assert.That(Hash(Asset((string)scope["badgeSource"])),Is.EqualTo((string)scope["badgeSHA256"]));Assert.That(Hash(Asset((string)scope["badgeSource"]+".meta")),Is.EqualTo((string)scope["badgeMetaSHA256"]));string raw=File.ReadAllText(Asset(Page));foreach(var role in scope["targets"]){string Doc(string kind,string id)=>System.Text.RegularExpressions.Regex.Match(raw,@"(?ms)^--- !u!"+kind+" &"+id+@"\r?\n.*?(?=^---|\z)").Value;if(original)Assert.That(HashBytes(System.Text.Encoding.UTF8.GetBytes(Doc("1001",(string)role["instanceID"]))),Is.EqualTo((string)role["instanceSHA256"]));Assert.That(HashBytes(System.Text.Encoding.UTF8.GetBytes(Doc("224",(string)role["parentID"]))),Is.EqualTo((string)role["parentSHA256"]));}
        }
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)=>(JObject)Tail.GetMethod("Node",S).Invoke(null,new object[]{render,rect,root});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static JObject Identity(Object obj)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{obj});
        static JObject Raw(Object obj)=>(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{obj});
        static string PathNames(Transform node,Transform root)=>node==root?"":(node.parent==root?"":PathNames(node.parent,root)+"/")+node.name;
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Await(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}
        static IEnumerator Hidden(GameObject root)=>(IEnumerator)Tail.GetMethod("Hidden",S).Invoke(null,new object[]{root});
        static IEnumerator Visible(GameObject root)=>(IEnumerator)Tail.GetMethod("Visible",S).Invoke(null,new object[]{root});
        static string Asset(string path)=>Path.Combine(Application.dataPath,"..",path);
        static JObject Read(string path)=>JObject.Parse(File.ReadAllText(path));
        static string Hash(string path)=>HashBytes(File.ReadAllBytes(path));
        static string HashBytes(byte[] data){using var hash=SHA256.Create();return BitConverter.ToString(hash.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
        static void Save(string file,JObject value)=>File.WriteAllText(file,value.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
