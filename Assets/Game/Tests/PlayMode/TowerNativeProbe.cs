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
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class TowerNativeProbe
    {
        const string Page="Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab";
        const string ScopeHash="7e1bac45cedc6a757c9aa98a781224d07616b519dba590756bfb841851d7dfa4";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Tail=typeof(TowerTailProbe),Up=typeof(ArtifactUpProbe);
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)};
        static readonly string[] States={"DirectoryTop","DirectoryBottom","FormationEmpty","Squad2Top","Squad2Bottom","Squad10Bottom","Commands0","SwapStart","SwapEnd","FocusLast","SortName","SortPower","RenameShort","RenameLong","QueryEmpty","QueryRestored"};

        [Test]
        public void Native38UseStandardAxesAndExactSemanticOwners()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_TOWER_NATIVE_QA");Assert.That(Hash(Path.Combine(folder,"Scope.json")),Is.EqualTo(ScopeHash));var scope=JObject.Parse(File.ReadAllText(Path.Combine(folder,"Scope.json")));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var type=typeof(BindingMap).Assembly.GetType("AstralOath.Client.Common.TowerNativeLayout");Assert.That(type,Is.Not.Null,"Three semantic native layout owners are required; the old fraction anchors are not canonical.");var owners=source.GetComponentsInChildren(type,true);Assert.That(owners.Length,Is.EqualTo(3));Assert.That(owners.All(owner=>owner is ILayoutGroup&&owner is ILayoutElement),Is.True);var roles=owners.SelectMany(owner=>((IEnumerable<RectTransform>)type.GetProperty("OwnedRects").GetValue(owner))).ToArray();Assert.That(roles.Length,Is.EqualTo(38));Assert.That(roles.Distinct().Count(),Is.EqualTo(38));Assert.That(roles.Select(rect=>(string)Raw(rect)["fileID"]),Is.EquivalentTo(scope["targets"].Select(role=>(string)role["id"])));foreach(ILayoutElement owner in owners){owner.CalculateLayoutInputHorizontal();owner.CalculateLayoutInputVertical();Assert.That(new[]{owner.minWidth,owner.preferredWidth,owner.flexibleWidth,owner.minHeight,owner.preferredHeight,owner.flexibleHeight},Is.All.EqualTo(0));}bool Axis(float min,float max)=>min==max&&(min==0||min==.5f||min==1)||min==0&&max==1;Assert.That(roles.Where(rect=>!Axis(rect.anchorMin.x,rect.anchorMax.x)||!Axis(rect.anchorMin.y,rect.anchorMax.y)).Select(rect=>(string)Raw(rect)["fileID"]+"/"+rect.name),Is.Empty);
        }

        [UnityTest,Timeout(300000)]
        public IEnumerator MeasureActualTowerNative38()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_TOWER_NATIVE_QA");Assert.That(Path.IsPathRooted(folder),Is.True);Assert.That(Hash(Path.Combine(folder,"Scope.json")),Is.EqualTo(ScopeHash));var scope=JObject.Parse(File.ReadAllText(Path.Combine(folder,"Scope.json")));Assert.That(scope["targets"].Count(),Is.EqualTo(38));Assert.That(scope["boundaries"].Count(),Is.EqualTo(64));
            string metadataFile=Path.Combine(folder,"Metadata.json");Assert.That(Hash(metadataFile),Is.EqualTo("7d2f73d14ba954ee312a56c722e368877e1b92c6e8bf36bf2d38f1bbff549105"));var metadata=JObject.Parse(File.ReadAllText(metadataFile));string phase=Environment.GetEnvironmentVariable("ASTRAL_TOWER_NATIVE_PHASE")=="After"?"After":"Before";JObject before=null;
            if(phase=="Before")CheckSource(scope);else{before=JObject.Parse(File.ReadAllText(Path.Combine(folder,"Before","Geometry.json")));Assert.That((bool)before["complete"],Is.True);}
            string file=Path.Combine(folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False,"Keep every previous natural/failed capture.");Directory.CreateDirectory(Path.GetDirectoryName(file));var frames=new JArray();var rows=new JArray();var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["sourceSHA256"]=Hash(Asset(Page)),["metaSHA256"]=Hash(Asset(Page+".meta")),["scopeSHA256"]=Hash(Path.Combine(folder,"Scope.json")),["metadataSHA256"]=Hash(metadataFile),["method"]="Connected full ArenaTower and actual ArenaTowerBinder; exact3-hero/9-sprite small metadata reused from TowerTail. Source prototypes and genuine native162/90 rows are separate. Real selection, scroll callbacks, position/change buttons, in-memory SquadWrites, actual AnimateSeats delegate at clock endpoints, FocusedRosterScroll, native sort and TMP input focus/text/cancel. No game network/economy, model/particles, PNG/audio/glyph claims.",["animationSeam"]="Only private clock/frame inputs of the actual registered AnimateSeats delegate are set; no Rect or origin/displacement setter. Null effect resources deliberately leave actual geometry writer active without creating render stages."};Save(file,result);
            GameObject events=null;if(!EventSystem.current)events=new GameObject("TowerProbeEvents",typeof(EventSystem));
            try
            {
                foreach(var size in Sizes)
                {
                    using var render=new AnchorRenderScope(size);render.Camera.enabled=false;using var fixture=new Fixture(render.Root.transform,metadata);var own=fixture.Root.GetComponentsInChildren<RectTransform>(true).Where(rect=>(string)Raw(rect)["guid"]==AssetDatabase.AssetPathToGUID(Page)).ToDictionary(rect=>(string)Raw(rect)["fileID"]);var targets=scope["targets"].ToDictionary(role=>(string)role["id"],role=>own[(string)role["id"]]);var guards=scope["boundaries"].ToDictionary(role=>(string)role["id"],role=>own[(string)role["id"]]);var root=(RectTransform)fixture.Root.transform;yield return Await(fixture.Open());yield return Settle();
                    AnimationWriter animation=null;
                    foreach(string state in States)
                    {
                        if(state=="DirectoryTop")Scroll(fixture.Map.Require<ScrollRect>("list"),1);
                        if(state=="DirectoryBottom")Scroll(fixture.Map.Require<ScrollRect>("list"),0);
                        if(state=="FormationEmpty"){fixture.OpenFormation();yield return fixture.FormationReady();animation=new AnimationWriter(fixture.Ui);Assert.That(fixture.Saved.selectedSquad,Is.EqualTo(1));}
                        if(state=="Squad2Top"){fixture.ChooseSquad(2);Scroll(fixture.Ui.Require<ScrollRect>("squads"),1);}
                        if(state=="Squad2Bottom")Scroll(fixture.Ui.Require<ScrollRect>("squads"),0);
                        if(state=="Squad10Bottom"){fixture.ChooseSquad(10);Scroll(fixture.Ui.Require<ScrollRect>("squads"),0);}
                        if(state=="Commands0"){fixture.Ui.Require<GameButton>("position0").onClick.Invoke();for(int i=0;i<4;i++)Assert.That(fixture.Ui.Require<GameObject>("commands"+i).activeSelf,Is.True);Assert.That(fixture.Ui.Require<GameButton>("remove0").gameObject.activeSelf,Is.True);}
                        if(state=="SwapStart")
                        {
                            fixture.Ui.Require<GameButton>("change1").onClick.Invoke();var selected=fixture.Saved.squads.Single(squad=>squad.number==10);Assert.That(selected.heroInstanceIds.Take(2),Is.EqualTo(new[]{"TailHero1","TailHero0"}));Assert.That(fixture.MemoryWrites,Is.EqualTo(1));animation.Sample(false);
                        }
                        if(state=="SwapEnd")animation.Sample(true);
                        if(state=="FocusLast"){var list=fixture.Ui.Require<ScrollRect>("list");list.GetComponent<FocusedRosterScroll>().Focus(2);list.onValueChanged.Invoke(list.normalizedPosition);}
                        if(state=="SortName"||state=="SortPower")
                        {
                            fixture.Ui.Require<GameButton>("sort").onClick.Invoke();var filters=fixture.Ui.Require<BindingMap>("filters");yield return Visible(filters.gameObject);filters.Require<GameButton>(state=="SortName"?"sort_name":"sort_power").onClick.Invoke();yield return Settle();filters.Require<GameButton>("close").onClick.Invoke();yield return Hidden(filters.gameObject);
                        }
                        if(state=="RenameShort")
                        {
                            fixture.Ui.Require<GameButton>("rename").onClick.Invoke();yield return Visible(fixture.Ui.Require<GameObject>("renameDialog"));var input=fixture.Ui.Require<TMP_InputField>("renameInput");input.Select();input.ActivateInputField();input.text="NativeSquad";yield return null;Assert.That(input.isFocused,Is.True,"Real TMP input focus, not a Rect setter.");input.selectionAnchorPosition=0;input.selectionFocusPosition=input.text.Length;
                        }
                        if(state=="RenameLong"){var input=fixture.Ui.Require<TMP_InputField>("renameInput");input.text="NativeSquad012345678901234567890123456789";input.MoveTextEnd(false);}
                        if(state=="QueryEmpty")
                        {
                            fixture.Ui.Require<GameButton>("renameCancel").onClick.Invoke();yield return Hidden(fixture.Ui.Require<GameObject>("renameDialog"));fixture.Ui.Require<TMP_InputField>("renameInput").DeactivateInputField();fixture.Ui.Require<TMP_InputField>("query").text="TowerNativeNoMatch";yield return Settle();Assert.That(fixture.LiveRoster.Length,Is.Zero);Assert.That(fixture.Ui.Require<GameButton>("rosterAction").interactable,Is.False);
                        }
                        if(state=="QueryRestored"){fixture.Ui.Require<TMP_InputField>("query").text="";yield return Settle();Assert.That(fixture.LiveRoster.Length,Is.EqualTo(3));}
                        // Clock endpoints must be captured immediately: another Canvas tick is a different animation time.
                        if(state!="SwapStart"&&state!="SwapEnd")yield return Settle();fixture.AssertNoEconomicOrMedia();
                        var frame=new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["root"]=Rect(render,root),["parent"]=Rect(render,(RectTransform)root.parent),["selectedSquad"]=fixture.Saved.selectedSquad,["memoryWrites"]=fixture.MemoryWrites,["nativeRows"]=NativeRows(render,fixture,scope),["scrolls"]=Scrolls(render,fixture),["seats"]=new JArray(Enumerable.Range(0,4).Select(i=>Node(render,fixture.Ui.Require<RectTransform>("seat"+i),root))),["commands"]=new JArray(Enumerable.Range(0,4).Select(i=>new JObject{["slot"]=i,["active"]=fixture.Ui.Require<GameObject>("commands"+i).activeSelf,["change"]=fixture.Ui.Require<GameButton>("change"+i).gameObject.activeSelf,["remove"]=fixture.Ui.Require<GameButton>("remove"+i).gameObject.activeSelf})),["inputs"]=Inputs(fixture),["roster"]=new JArray(fixture.LiveRoster.Select(row=>Node(render,(RectTransform)row.transform,root))),["penGroup"]=Pen(fixture),["calls"]=fixture.Calls()};if(state=="SwapStart"||state=="SwapEnd")frame["actualAnimation"]=animation.Proof(render,state=="SwapEnd");frame["boundaries"]=new JArray(scope["boundaries"].Select(role=>WithID(Node(render,guards[(string)role["id"]],root),role)));frames.Add(frame);
                        foreach(var role in scope["targets"]){var rect=targets[(string)role["id"]];var node=WithID(Node(render,rect,root),role);node["width"]=size.x;node["height"]=size.y;node["state"]=state;rows.Add(node);}Save(file,result);
                    }
                }
            }
            finally{if(events)Object.DestroyImmediate(events);}
            Assert.That(frames.Count,Is.EqualTo(64));Assert.That(rows.Count,Is.EqualTo(2432));Assert.That(frames.Select(frame=>(string)frame["state"]).Distinct(),Is.EquivalentTo(States));Assert.That(Hash(Asset(Page)),Is.EqualTo((string)result["sourceSHA256"]));Assert.That(Hash(Asset(Page+".meta")),Is.EqualTo((string)result["metaSHA256"]));result["complete"]=true;Save(file,result);if(before!=null){Compare(before,result);result["comparisonPassed"]=true;Save(file,result);}
        }

        // Source and runtime use different row heights. The native row/root writer is measured, not replaced.
        static JArray NativeRows(AnchorRenderScope render,Fixture fixture,JObject scope)
        {
            var result=new JArray();var ids=new HashSet<string>(scope["targets"].Select(role=>(string)role["id"]));foreach(var tuple in new[]{(kind:"Stage162",list:fixture.Map.Require<ScrollRect>("list"),source:fixture.Map.Require<GameObject>("row")),(kind:"Squad90",list:fixture.Ui.Require<ScrollRect>("squads"),source:fixture.Ui.Require<GameObject>("squadRow"))})
            {
                foreach(Transform child in tuple.list.content)
                {
                    if(!child.gameObject.activeSelf)continue;MapSource(tuple.source,child.gameObject);var nodes=child.GetComponentsInChildren<RectTransform>(true).Where(rect=>ids.Contains((string)Identity(rect)["fileID"])).ToArray();Assert.That(nodes.Length,Is.EqualTo(tuple.kind=="Stage162"?12:3),tuple.kind+"/source identity closure");var root=(RectTransform)child;Assert.That(root.rect.height,Is.EqualTo(tuple.kind=="Stage162"?162:90).Within(.003f));result.Add(new JObject{["kind"]=tuple.kind,["instancePath"]=PathOf(child,fixture.Root.transform),["rowHeight"]=root.rect.height,["nodes"]=new JArray(nodes.Select(rect=>Node(render,rect,fixture.Root.transform)))});
                }
            }
            return result;
        }
        static JArray Scrolls(AnchorRenderScope render,Fixture fixture)=>new JArray(new[]{fixture.Map.Require<ScrollRect>("list"),fixture.Ui.Require<ScrollRect>("squads"),fixture.Ui.Require<ScrollRect>("list")}.Select(scroll=>new JObject{["identity"]=Identity(scroll),["root"]=Rect(render,(RectTransform)scroll.transform),["viewport"]=Rect(render,scroll.viewport),["content"]=Rect(render,scroll.content),["span"]=Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height),["normalized"]=scroll.verticalNormalizedPosition}));
        static JArray Inputs(Fixture fixture)=>new JArray(new[]{"renameInput","query"}.Select(key=>{var input=fixture.Ui.Require<TMP_InputField>(key);return new JObject{["key"]=key,["identity"]=Identity(input),["text"]=input.text,["isFocused"]=input.isFocused,["selectionAnchor"]=input.selectionAnchorPosition,["selectionFocus"]=input.selectionFocusPosition,["textViewport"]=Identity(input.textViewport)};}));
        static JObject Pen(Fixture fixture){var group=fixture.Ui.Require<GameButton>("rename").GetComponent<CanvasGroup>();return new JObject{["alpha"]=group.alpha,["blocksRaycasts"]=group.blocksRaycasts};}
        static JObject WithID(JObject value,JToken role){value["sourceID"]=(string)role["id"];value["group"]=(string)role["group"];return value;}
        static void Scroll(ScrollRect scroll,float position){scroll.StopMovement();scroll.verticalNormalizedPosition=position;scroll.onValueChanged.Invoke(scroll.normalizedPosition);}

        sealed class Fixture:IDisposable
        {
            readonly object actual;readonly Type type;internal readonly GameObject Root;internal readonly BindingMap Map,Ui;internal readonly TowerSquadsDto Saved;internal int MemoryWrites;
            internal Fixture(Transform parent,JObject metadata)
            {
                type=Tail.GetNestedType("Fixture",BindingFlags.NonPublic);actual=Activator.CreateInstance(type,I,null,new object[]{parent,metadata},null);Root=Field<GameObject>("Root");Map=Field<BindingMap>("Map");Ui=Field<BindingMap>("Ui");Saved=Field<TowerSquadsDto>("Saved");var art=Field<ArenaDraftArt>("art");art.FormationBack=new ArenaDraftArt.NativeEffect();art.FormationFront=new ArenaDraftArt.NativeEffect();var binder=Field<ArenaTowerBinder>("binder");Func<TowerSquadDto,CancellationToken,Task> memory=(row,token)=>{token.ThrowIfCancellationRequested();Assert.That(Saved.squads.Single(squad=>squad.number==row.number).heroInstanceIds,Is.EqualTo(row.heroInstanceIds));MemoryWrites++;return Task.CompletedTask;};typeof(ArenaTowerBinder).GetField("saveSquad",I).SetValue(binder,memory);Assert.That(typeof(ArenaTowerBinder).GetField("saveSquad",I).GetValue(binder),Is.SameAs(memory));
            }
            T Field<T>(string key)=>(T)type.GetField(key,I).GetValue(actual);
            object Call(string key,params object[] arguments)=>type.GetMethod(key,I).Invoke(actual,arguments);
            internal Task Open()=>(Task)Call("Open");internal void OpenFormation()=>Call("OpenFormation");internal IEnumerator FormationReady()=>(IEnumerator)Call("FormationReady",3);internal void ChooseSquad(int number)=>Call("ChooseSquad",number);internal GameObject[] LiveRoster=>(GameObject[])type.GetProperty("LiveRoster",I).GetValue(actual);internal JObject Calls(){var value=(JObject)Call("Calls");value["inMemorySquadWrites"]=MemoryWrites;return value;}internal void AssertNoEconomicOrMedia()=>Call("AssertNoEconomicOrMedia");public void Dispose()=>((IDisposable)actual).Dispose();
        }

        sealed class AnimationWriter
        {
            readonly Delegate writer;readonly object owner;readonly FieldInfo clock,frame;readonly RectTransform[] seats;readonly Vector2[] origin,displacement;int invocations;
            internal AnimationWriter(BindingMap ui)
            {
                var field=typeof(Canvas).GetField("willRenderCanvases",S);Assert.That(field,Is.Not.Null,"Actual Canvas event backing field required; no copied animation implementation.");var hooks=((Delegate)field.GetValue(null)).GetInvocationList().Where(value=>value.Method.Name.Contains("AnimateSeats")&&value.Target!=null).Where(value=>Fields(value.Target).Any(item=>item.FieldType==typeof(RectTransform[])&&((RectTransform[])item.GetValue(value.Target))?.FirstOrDefault()==ui.Require<RectTransform>("seat0"))).ToArray();Assert.That(hooks.Length,Is.EqualTo(1),"Unique actual writer by seat0 instance identity.");writer=hooks[0];owner=writer.Target;var fields=Fields(owner);seats=(RectTransform[])fields.Single(value=>value.Name=="seats").GetValue(owner);origin=(Vector2[])fields.Single(value=>value.Name=="origin").GetValue(owner);displacement=(Vector2[])fields.Single(value=>value.Name=="displacement").GetValue(owner);clock=fields.Single(value=>value.Name=="moveStarted");frame=fields.Single(value=>value.Name=="lastFrame");Assert.That(seats.Length,Is.EqualTo(4));
            }
            static FieldInfo[] Fields(object value)=>value.GetType().GetFields(I);
            internal void Sample(bool ended)
            {
                // Reset only actual clock inputs. Both requested times clamp exactly to0/1 despite frame-clock precision.
                var times=(float[])clock.GetValue(owner);for(int i=0;i<4;i++)times[i]=Time.unscaledTime+(ended?-2:2);frame.SetValue(owner,-1);writer.DynamicInvoke();invocations++;for(int i=0;i<4;i++)Assert.That(Vector2.Distance(seats[i].anchoredPosition,origin[i]+(ended?Vector2.zero:displacement[i])),Is.LessThanOrEqualTo(.003f),"Actual AnimateSeats endpoint "+i);Assert.That(displacement[0].sqrMagnitude,Is.GreaterThan(0));Assert.That(displacement[1],Is.EqualTo(-displacement[0]));
            }
            internal JObject Proof(AnchorRenderScope render,bool ended)=>new JObject{["writer"]=writer.Method.Name,["actualInvocations"]=invocations,["clockEndpoint"]=ended?1:0,["origin"]=new JArray(origin.Select(value=>new JArray(value.x,value.y))),["displacement"]=new JArray(displacement.Select(value=>new JArray(value.x,value.y))),["parentDelta"]=new JArray(seats[0].parent.InverseTransformVector(seats[1].parent.position-seats[0].parent.position).x,seats[0].parent.InverseTransformVector(seats[1].parent.position-seats[0].parent.position).y),["nodes"]=new JArray(seats.Select(rect=>Rect(render,rect)))};
        }

        static void CheckSource(JObject scope)
        {
            string raw=File.ReadAllText(Asset(Page));foreach(var role in scope["targets"]){var match=System.Text.RegularExpressions.Regex.Match(raw,@"(?ms)^--- !u!224 &"+(string)role["id"]+@"\r?\n.*?(?=^---|\z)");Assert.That(match.Success,Is.True,(string)role["path"]);Assert.That(HashBytes(System.Text.Encoding.UTF8.GetBytes(match.Value)),Is.EqualTo((string)role["rawSHA256"]),(string)role["path"]+"/unchanged38originaldoc");}Assert.That(Hash(Asset(Page+".meta")),Is.EqualTo((string)scope["metaSHA256"]));
        }
        static void Compare(JObject before,JObject after)
        {
            string Key(JToken value)=>(int)value["width"]+"/"+(int)value["height"]+"/"+(string)value["state"];foreach(string section in new[]{"frames","rows"}){string ItemKey(JToken value)=>Key(value)+(section=="rows"?"/"+(string)value["sourceID"]:"");var old=before[section].ToDictionary(ItemKey);Assert.That(after[section].Select(ItemKey),Is.EquivalentTo(old.Keys));foreach(var value in after[section]){var a=old[ItemKey(value)].DeepClone();var b=value.DeepClone();string label=section+"/"+ItemKey(value);if(section=="frames"&&a["actualAnimation"]!=null){CompareAnimation(a["actualAnimation"],b["actualAnimation"],(int)value["height"],label);((JObject)a).Remove("actualAnimation");((JObject)b).Remove("actualAnimation");}Tail.GetMethod("CompareToken",S).Invoke(null,new object[]{a,b,label});}}foreach(string pin in new[]{"scopeSHA256","metadataSHA256","metaSHA256"})Assert.That((string)after[pin],Is.EqualTo((string)before[pin]));
        }
        static void CompareAnimation(JToken a,JToken b,int height,string label)
        {
            Assert.That(((JObject)b).Properties().Select(property=>property.Name),Is.EquivalentTo(((JObject)a).Properties().Select(property=>property.Name)));void Vector(JToken x,JToken y){Assert.That(Vector2.Distance(new Vector2((float)x[0],(float)x[1]),new Vector2((float)y[0],(float)y[1]))*(height/1080f),Is.LessThanOrEqualTo(.003f),label+"/actualAnimationDerivedCoordinatePixels");}foreach(string field in new[]{"origin","displacement"}){Assert.That(b[field].Count(),Is.EqualTo(a[field].Count()));for(int i=0;i<a[field].Count();i++)Vector(a[field][i],b[field][i]);}Vector(a["parentDelta"],b["parentDelta"]);foreach(string field in new[]{"writer","actualInvocations","clockEndpoint","nodes"})Tail.GetMethod("CompareToken",S).Invoke(null,new object[]{a[field],b[field],label+"/actualAnimation/"+field});Vector(b["displacement"][0],b["parentDelta"]);
        }
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)=>(JObject)Tail.GetMethod("Node",S).Invoke(null,new object[]{render,rect,root});
        static void MapSource(GameObject source,GameObject actual)=>Up.GetMethod("MapSource",S).Invoke(null,new object[]{source,actual});
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static JObject Raw(Object value)=>(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{value});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static string PathOf(Transform node,Transform root)=>node==root?"":PathOf(node.parent,root)+"/"+node.name+"["+node.GetSiblingIndex()+"]";
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Await(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}
        static IEnumerator Visible(GameObject value)=>(IEnumerator)Tail.GetMethod("Visible",S).Invoke(null,new object[]{value});
        static IEnumerator Hidden(GameObject value)=>(IEnumerator)Tail.GetMethod("Hidden",S).Invoke(null,new object[]{value});
        static string Asset(string path)=>Path.Combine(Application.dataPath,"..",path);
        static string Hash(string path)=>HashBytes(File.ReadAllBytes(path));
        static string HashBytes(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        static void Save(string file,JObject value)=>File.WriteAllText(file,value.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
