#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class DraftNativeProbe
    {
        const string Page="Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab",ScopeSha="281fcb580b27f1f88e3df3056a32b6116ef67d22f6b773a21ea20922c3cbdc71",MetadataSha="8f32e23825eac776d3ff5f31ca1319efacd64b3f9a336984f06d90aea7efd214";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Tail=typeof(TowerTailProbe),Up=typeof(ArtifactUpProbe);
        static readonly string[] States={"Authored","PrebanEmpty","PrebanSelected","PrebanSearchEmpty","PickOwn","PickOther","PickAllTen","Ban","Formation","RevealedFooter","ClockSingle"};
        [Test]
        public void Draft97UseSemanticTemplateOwnersAndStandardSourceAxes()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_DRAFT_NATIVE_QA");Assert.That(Hash(Path.Combine(folder,"Scope.json")),Is.EqualTo(ScopeSha));var scope=Read(Path.Combine(folder,"Scope.json"));var source=AssetDatabase.LoadAssetAtPath<GameObject>(Page);var type=typeof(BindingMap).Assembly.GetType("AstralOath.Client.Common.DraftCardLayout");Assert.That(type,Is.Not.Null,"The two dynamic template owners must precede canonical97 conversion.");var owners=source.GetComponentsInChildren(type,true);Assert.That(owners.Length,Is.EqualTo(2));var owned=owners.SelectMany(owner=>(IEnumerable<RectTransform>)type.GetProperty("OwnedRects").GetValue(owner)).ToArray();Assert.That(owned.Length,Is.EqualTo(26));Assert.That(owned.Distinct().Count(),Is.EqualTo(26));var templateIDs=scope["targets"].Where(role=>((string)role["group"]).EndsWith("TemplateAndNativeClone",StringComparison.Ordinal)).Select(role=>(string)role["id"]);Assert.That(owned.Select(rect=>(string)Raw(rect)["fileID"]),Is.EquivalentTo(templateIDs));foreach(ILayoutElement owner in owners){owner.CalculateLayoutInputHorizontal();owner.CalculateLayoutInputVertical();Assert.That(new[]{owner.minWidth,owner.preferredWidth,owner.flexibleWidth,owner.minHeight,owner.preferredHeight,owner.flexibleHeight},Is.All.EqualTo(0));}var ids=new HashSet<string>(scope["targets"].Select(role=>(string)role["id"]));var rects=source.GetComponentsInChildren<RectTransform>(true).Where(rect=>(string)Raw(rect)["guid"]==AssetDatabase.AssetPathToGUID(Page)&&ids.Contains((string)Raw(rect)["fileID"])).ToArray();Assert.That(rects.Length,Is.EqualTo(97));bool Axis(float min,float max)=>min==max&&(min==0||min==.5f||min==1)||min==0&&max==1;Assert.That(rects.Where(rect=>!Axis(rect.anchorMin.x,rect.anchorMax.x)||!Axis(rect.anchorMin.y,rect.anchorMax.y)).Select(rect=>(string)Raw(rect)["fileID"]+"/"+rect.name),Is.Empty);
        }
        [UnityTest,Timeout(300000)]
        public IEnumerator MeasureActualDraft97Before()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_DRAFT_NATIVE_QA");Assert.That(Path.IsPathRooted(folder),Is.True);Assert.That(Hash(Path.Combine(folder,"Scope.json")),Is.EqualTo(ScopeSha));Assert.That(Hash(Path.Combine(folder,"Metadata.json")),Is.EqualTo(MetadataSha));var scope=Read(Path.Combine(folder,"Scope.json"));var metadata=Read(Path.Combine(folder,"Metadata.json"));bool after=Environment.GetEnvironmentVariable("ASTRAL_DRAFT_NATIVE_PHASE")=="After";JObject before=null;if(after){string prior=Path.Combine(folder,"Before","Geometry.json");Assert.That(Hash(prior),Is.EqualTo("28870fee56811be997a6eedc78ea0467083371db9283b756b12cd2ffe1d84773"));before=Read(prior);Assert.That((bool)before["complete"],Is.True);Assert.That(Hash(Asset(Page)),Is.EqualTo("451626ba49f2dac7f4c7ee55cafe6115285735e400fbf237e818c8ce99db7890"),"Actual After must use exact clean97 raw, including original threePFI bytes.");}else Assert.That(Hash(Asset(Page)),Is.EqualTo((string)scope["sourceSHA256"]));Assert.That(Hash(Asset(Page+".meta")),Is.EqualTo((string)scope["metaSHA256"]));ValidateSprites(metadata);string file=Path.Combine(folder,after?"After":"Before","Geometry.json");Assert.That(File.Exists(file),Is.False,"Keep all actual failed/partial Before captures.");Directory.CreateDirectory(Path.GetDirectoryName(file));var frames=new JArray();var rows=new JArray();var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["sourceSHA256"]=Hash(Asset(Page)),["metaSHA256"]=Hash(Asset(Page+".meta")),["scopeSHA256"]=ScopeSha,["metadataSHA256"]=MetadataSha,["method"]="Full connected actual ArenaDraft/Attach/FitLayout and ArenaDraftBinder.OpenAsync/Adopt/Tick;14 exact original metadata rows+52 small sprites close ten distinct picks and two actual prebans per side. In-memory HttpMessageHandler handles poll/preview only; actions/launch/economy/external network throw. Actual grid/recent/selected/footer factories, real search/preban click and original GLG/scroll/row geometry. No full art object/HomeHeroArt/model/skeleton/effect raster/PNG/audio/forced glyph mesh.",["rawBoundary"]="97 own source, old262 separately, foreign2 PlayerAvatar+1 ConfirmButton placements remain separate. Raw surfaces record their actual outer node and real constructor nativeEffectSize; null-resource effects do not claim FX playback/feedback tween/RT internal surface rendering. Recent fixture entries use original AddHero after discarding runtime preference-derived rows; PlayerPrefs are never modified or recorded."};Save(file,result);
            try
            {
                foreach(var ratio in scope["ratios"])
                {
                    var size=new Vector2Int((int)ratio[0],(int)ratio[1]);using var render=new AnchorRenderScope(size);render.Camera.enabled=false;using var fixture=new Fixture(render.Root.transform,metadata);var own=fixture.Root.GetComponentsInChildren<RectTransform>(true).Where(rect=>(string)Raw(rect)["guid"]==AssetDatabase.AssetPathToGUID(Page)).ToDictionary(rect=>(string)Raw(rect)["fileID"]);Assert.That(scope["targets"].Count(),Is.EqualTo(97));var targets=scope["targets"].ToDictionary(role=>(string)role["id"],role=>own[(string)role["id"]]);var boundaries=scope["old262Boundaries"].ToDictionary(role=>(string)role["id"],role=>own[(string)role["id"]]);Assert.That(boundaries.Count,Is.EqualTo(262));var root=(RectTransform)fixture.Root.transform;
                    foreach(string state in States)
                    {
                        if(state=="PrebanEmpty"){yield return Await(fixture.Open());yield return Settle();fixture.ResetRecent();}
                        if(state=="PrebanSelected"){fixture.ChoosePreban(10);fixture.ChoosePreban(11);}
                        if(state=="PrebanSearchEmpty"){fixture.Map.Require<TMPro.TMP_InputField>("preSearch").text="DraftNativeNoMatch";yield return Settle();Assert.That(fixture.Map.Require<ScrollRect>("grid").content.Cast<Transform>().Count(child=>child.gameObject.activeSelf),Is.Zero);}
                        if(state=="PickOwn"){fixture.Map.Require<TMPro.TMP_InputField>("preSearch").text="";fixture.Adopt("pick","host",0,0);}
                        if(state=="PickOther"){fixture.FinishReveal();fixture.Adopt("pick","guest",1,0);}
                        if(state=="PickAllTen")fixture.Adopt("pick","host",5,5);
                        if(state=="Ban")fixture.Adopt("ban","both",5,5);
                        if(state=="Formation")fixture.Adopt("formation","both",5,5);
                        if(state=="RevealedFooter")fixture.Adopt("pick","guest",5,5);
                        yield return Settle();if(state=="ClockSingle")fixture.Clock(8);else if(state!="Authored")fixture.Clock(22);fixture.AssertNoRenderingOrWrites();
                        frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["root"]=Rect(render,root),["parent"]=Rect(render,(RectTransform)root.parent),["nativeLayout"]=Rect(render,fixture.Map.Require<RectTransform>("layout")),["phase"]=fixture.Phase,["sourcePrototypes"]=new JArray(new[]{"gridCell","chip","row"}.Select(key=>Node(render,(RectTransform)fixture.Map.Require<GameObject>(key).transform,root))),["nativeRows"]=fixture.NativeRows(render),["nativeEffectInputs"]=fixture.EffectInputs(),["scrolls"]=new JArray(new[]{"grid","roster"}.Select(key=>{var scroll=fixture.Map.Require<ScrollRect>(key);return new JObject{["key"]=key,["root"]=Rect(render,(RectTransform)scroll.transform),["viewport"]=Rect(render,scroll.viewport),["content"]=Rect(render,scroll.content),["span"]=Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height),["normalized"]=scroll.verticalNormalizedPosition};})),["old262"]=new JArray(scope["old262Boundaries"].Select(role=>{var node=GeometryOnly(render,boundaries[(string)role["id"]],root);node["sourceID"]=(string)role["id"];return node;})),["foreignBoundaries"]=fixture.ForeignBoundaries(render),["resourceAndNativeFlags"]=fixture.Flags(),["inMemoryPollReadsObserved"]=fixture.PollReads,["inMemoryPreviewsObserved"]=fixture.Previews,["externalRequests"]=0,["actions"]=0,["modelStages"]=0});
                        foreach(var role in scope["targets"]){var node=Node(render,targets[(string)role["id"]],root);node["sourceID"]=(string)role["id"];node["group"]=(string)role["group"];node["width"]=size.x;node["height"]=size.y;node["state"]=state;rows.Add(node);}
                    }
                    Save(file,result);
                }
                Assert.That(frames.Count,Is.EqualTo(44));Assert.That(rows.Count,Is.EqualTo(4268));Assert.That(Hash(Asset(Page)),Is.EqualTo((string)result["sourceSHA256"]));Assert.That(Hash(Asset(Page+".meta")),Is.EqualTo((string)result["metaSHA256"]));result["complete"]=true;Save(file,result);if(before!=null){Compare(before,result);bool Axis(float x,float y)=>x==y&&(x==0||x==.5f||x==1)||x==0&&y==1;void Standard(JToken node){Assert.That(Axis((float)node["root"]["anchorMin"]["x"],(float)node["root"]["anchorMax"]["x"])&&Axis((float)node["root"]["anchorMin"]["y"],(float)node["root"]["anchorMax"]["y"]),Is.True,(string)node["instancePath"]+"/runtimeCanonical");}foreach(var row in rows)Standard(row);var ids=new HashSet<string>(scope["targets"].Select(role=>(string)role["id"]));foreach(var frame in frames)foreach(var row in frame["nativeRows"])foreach(var node in row["nodes"])if(ids.Contains((string)node["identity"]["fileID"]))Standard(node);result["comparisonPassed"]=true;}
            }
            finally{Save(file,result);}
        }
        static void Compare(JObject before,JObject after)
        {
            string Key(JToken x)=>(int)x["width"]+"/"+(int)x["height"]+"/"+(string)x["state"];var oldFrames=before["frames"].ToDictionary(Key);Assert.That(after["frames"].Select(Key),Is.EquivalentTo(oldFrames.Keys));var oldRows=before["rows"].ToDictionary(x=>Key(x)+"/"+(string)x["sourceID"]);var newRows=after["rows"].ToDictionary(x=>Key(x)+"/"+(string)x["sourceID"]);Assert.That(newRows.Keys,Is.EquivalentTo(oldRows.Keys));foreach(var pair in newRows)Tail.GetMethod("CompareToken",S).Invoke(null,new object[]{oldRows[pair.Key],pair.Value,"rows/"+pair.Key});foreach(var frame in after["frames"])
            {
                string key=Key(frame);var a=(JObject)oldFrames[key].DeepClone();var b=(JObject)frame.DeepClone();foreach(string observed in new[]{"inMemoryPollReadsObserved","inMemoryPreviewsObserved"}){Assert.That((int)b[observed],Is.GreaterThanOrEqualTo(0));a.Remove(observed);b.Remove(observed);}var oldEffects=a["nativeEffectInputs"].ToDictionary(x=>(string)x["key"]);Assert.That(b["nativeEffectInputs"].Select(x=>(string)x["key"]),Is.EquivalentTo(oldEffects.Keys));foreach(var effect in b["nativeEffectInputs"]){string name=(string)effect["key"];if(name is "blueGuide" or "redGuide"){string id=name=="blueGuide"?"5931245298392319643":"3593907017812805687";CheckGuide(oldRows[key+"/"+id],newRows[key+"/"+id],oldEffects[name],effect,name,key);}else Tail.GetMethod("CompareToken",S).Invoke(null,new object[]{oldEffects[name],effect,"effects/"+key+"/"+name});}a.Remove("nativeEffectInputs");b.Remove("nativeEffectInputs");Tail.GetMethod("CompareToken",S).Invoke(null,new object[]{a,b,"frames/"+key});
            }
            foreach(string field in new[]{"scopeSHA256","metadataSHA256","metaSHA256","method","rawBoundary"})Assert.That((string)after[field],Is.EqualTo((string)before[field]));
        }
        static Vector2 GuideSize(JToken node,bool canonical)
        {
            Vector2 V(JToken value)=>new Vector2((float)value["x"],(float)value["y"]);var parent=V(node["parent"]["size"]);Assert.That(parent.x,Is.GreaterThan(0));Assert.That(parent.y,Is.GreaterThan(0));var size=V(node["root"]["size"]);var span=canonical?new Vector2(size.x/parent.x,size.y/parent.y):V(node["root"]["anchorMax"])-V(node["root"]["anchorMin"]);
            // Preserve both original Vector2 float-field boundaries. A scalar
            // multiply chain may keep wider Mono intermediates than Vector2.Scale.
            return Vector2.Scale(span,new Vector2(998f,720f))*2.24f;
        }
        static void CheckGuide(JToken original,JToken current,JToken oldEffect,JToken effect,string name,string label)
        {
            Assert.That(name=="blueGuide"||name=="redGuide",Is.True);var source=global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(Page).GetComponent<BindingMap>().Require<RawImage>(name);var output=Raw(source);var root=Raw(source.rectTransform);var parent=Raw(source.rectTransform.parent);foreach(var node in new[]{original,current}){Assert.That(JToken.DeepEquals(node["root"]["identity"],root),Is.True,label+"/boundOutputRect");Assert.That(JToken.DeepEquals(node["parent"]["identity"],parent),Is.True,label+"/boundActualParent");}foreach(var input in new[]{oldEffect,effect}){Assert.That(JToken.DeepEquals(input["output"],output),Is.True,label+"/boundRawOutput");Assert.That((bool)input["modelStageCreated"],Is.False);}
            var before=GuideSize(original,false);var after=GuideSize(current,true);float[] a={before.x,before.y},b={after.x,after.y};float square=0;for(int axis=0;axis<2;axis++){Assert.That((float)oldEffect["nativeEffectSize"][axis],Is.EqualTo(a[axis]),label+"/originalVectorCtorFormula");Assert.That((float)effect["nativeEffectSize"][axis],Is.EqualTo(b[axis]),label+"/actualRectVectorCtorFormula");var corners=current["root"]["corners"];var x=corners[axis==0?3:1];var y=corners[0];float pixels=Vector2.Distance(new Vector2((float)x["x"],(float)x["y"]),new Vector2((float)y["x"],(float)y["y"]));float projected=(b[axis]-a[axis])/a[axis]*pixels;square+=projected*projected;}Assert.That(Mathf.Sqrt(square),Is.LessThanOrEqualTo(.003f),label+"/nativeCtorDifferenceProjectedToScreen");
        }
        [Test]
        public void GuideCtorProofUsesBoundParentAndVectorOperations()
        {
            var prior=Read(Path.Combine(Environment.GetEnvironmentVariable("ASTRAL_DRAFT_NATIVE_QA"),"Before","Geometry.json"));var frame=prior["frames"].First(x=>(int)x["width"]==1920&&(int)x["height"]==1080&&(string)x["state"]=="PrebanEmpty");foreach(string name in new[]{"blueGuide","redGuide"}){string id=name=="blueGuide"?"5931245298392319643":"3593907017812805687";var original=prior["rows"].Single(x=>(int)x["width"]==1920&&(int)x["height"]==1080&&(string)x["state"]=="PrebanEmpty"&&(string)x["sourceID"]==id);var current=original.DeepClone();var input=frame["nativeEffectInputs"].Single(x=>(string)x["key"]==name);var effect=input.DeepClone();var native=GuideSize(current,true);effect["nativeEffectSize"]=new JArray(native.x,native.y);CheckGuide(original,current,input,effect,name,"positive");float scalar=((float)original["root"]["anchorMax"]["x"]-(float)original["root"]["anchorMin"]["x"])*998f*2.24f;TestContext.WriteLine(name+" originalVector="+GuideSize(original,false).x.ToString("R")+" scalarChain="+scalar.ToString("R")+" actualRect="+native.x.ToString("R"));var wrongParent=current.DeepClone();wrongParent["parent"]["identity"]["fileID"]="1";Assert.Throws<AssertionException>(()=>CheckGuide(original,wrongParent,input,effect,name,"wrongParent"));var wrongOutput=effect.DeepClone();wrongOutput["output"]["fileID"]="1";Assert.Throws<AssertionException>(()=>CheckGuide(original,current,input,wrongOutput,name,"wrongOutput"));var wrongSize=effect.DeepClone();wrongSize["nativeEffectSize"][0]=native.x+1;Assert.Throws<AssertionException>(()=>CheckGuide(original,current,input,wrongSize,name,"wrongNativeSize"));}
        }
        sealed class Replies:HttpMessageHandler
        {
            internal ArenaDraftState Current;internal int Reads,Previews,Forbidden;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            {
                token.ThrowIfCancellationRequested();if(request.Method==HttpMethod.Get&&request.RequestUri.AbsolutePath.EndsWith("/draft",StringComparison.Ordinal)){Reads++;return Json(Current);}if(request.Method==HttpMethod.Post&&request.RequestUri.AbsolutePath.EndsWith("/draft/preview",StringComparison.Ordinal)){Previews++;var data=JObject.Parse(await request.Content.ReadAsStringAsync());var next=JsonUtility.FromJson<ArenaDraftState>(JsonUtility.ToJson(Current));next.previewSequence=(int)data["sequence"];next.previewHeroId=(string)data["heroId"];return Json(next);}Forbidden++;throw new InvalidOperationException("No external or authoritative mutation routes: "+request.Method+" "+request.RequestUri.AbsolutePath);
            }
            static HttpResponseMessage Json(ArenaDraftState value)=>new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonUtility.ToJson(value),Encoding.UTF8,"application/json")};
        }
        sealed class Fixture:IDisposable
        {
            internal readonly GameObject Root;internal readonly BindingMap Map;readonly ArenaDraft view;readonly ArenaDraftArt art;readonly BindingScope life=new BindingScope(CancellationToken.None);readonly WindowCoordinator windows;readonly ArenaApi api;readonly Replies replies=new Replies();readonly string[] ids;readonly int stages;int version;
            internal int PollReads=>replies.Reads;internal int Previews=>replies.Previews;internal string Phase=>replies.Current?.phase??"Authored";
            internal Fixture(Transform parent,JObject metadata)
            {
                stages=ActiveStages();art=Project(metadata);ids=art.Heroes.Select(hero=>hero.Id).ToArray();Root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Page),parent);Map=Root.GetComponent<BindingMap>();MapSource(AssetDatabase.LoadAssetAtPath<GameObject>(Page),Root);view=new ArenaDraft();typeof(UIBaseView).GetMethod("Attach",I).Invoke(view,new object[]{Root});typeof(ArenaDraft).GetMethod("FitLayout",I).Invoke(view,null);Canvas.ForceUpdateCanvases();windows=new WindowCoordinator(life.Token);api=new ArenaApi(new Uri("https://draft.invalid/"),life.Token,new GameAccountSession("native-fixture","NativeLocal","Native","c1001"),replies);var locale=(ILocaleService)Activator.CreateInstance(typeof(ThumbnailRefCapture).GetNestedType("Labels",BindingFlags.NonPublic),true);Labels=locale;Silence();
            }
            readonly ILocaleService Labels;ArenaDraftBinder actual;
            internal Task Open(){actual=new ArenaDraftBinder(view,api,Labels,art,windows,null,null,()=>throw new InvalidOperationException("No room return/scene navigation."));replies.Current=State("preban","both",0,0);return windows.ShowPageAsync(owner=>actual.OpenAsync(replies.Current,owner));}
            ArenaDraftState State(string phase,string side,int own,int enemy)
            {
                ArenaDraftSeat Seat(bool local,int count)=>new ArenaDraftSeat{player=new ArenaPlayer{id=local?"NativeLocal":"NativeRemote",displayName=local?"原生本地":"原生对手",avatarId=ids[local?0:5]},picks=ids.Skip(local?0:5).Take(count).ToArray(),prebans=phase=="preban"?Array.Empty<string>():ids.Skip(local?10:12).Take(2).ToArray(),formation=phase=="formation"?ids.Skip(local?1:6).Take(4).ToArray():Array.Empty<string>(),ban=phase=="formation"?ids[local?5:0]:null,submitted=false};return new ArenaDraftState{id="NativeDraft",roomId="NativeRoom",version=++version,phase=phase,mySide="host",activeSide=side,firstPick="host",eligibleHeroIds=ids,prebanCount=2,picksRemainingInWindow=1,banProtection=true,host=Seat(true,own),guest=Seat(false,enemy)};
            }
            internal void Adopt(string phase,string side,int own,int enemy){replies.Current=State(phase,side,own,enemy);typeof(ArenaDraftBinder).GetMethod("Adopt",I).Invoke(actual,new object[]{replies.Current});Silence();}
            internal void ChoosePreban(int index){var content=Map.Require<ScrollRect>("grid").content;var row=content.Cast<Transform>().Single(child=>child.name==NodeLabel.Format(ids[index]));row.GetComponent<BindingMap>().Require<GameButton>("button").onClick.Invoke();}
            internal void Clock(int seconds){typeof(ArenaDraftBinder).GetField("localLatency",I).SetValue(actual,null);typeof(ArenaDraftBinder).GetMethod("ShowConnection",I).Invoke(actual,null);typeof(ArenaDraftBinder).GetField("deadline",I).SetValue(actual,DateTimeOffset.UtcNow.AddSeconds(seconds-.1));typeof(ArenaDraftBinder).GetField("lastSecond",I).SetValue(actual,int.MinValue);typeof(ArenaDraftBinder).GetMethod("UpdateTimer",I).Invoke(actual,null);Assert.That(Map.Require<GameText>("timer").text,Is.EqualTo(seconds.ToString()));}
            internal void FinishReveal(){for(int i=0;i<25;i++)typeof(ArenaDraftBinder).GetMethod("Tick",I).Invoke(actual,new object[]{.1f});}
            internal void ResetRecent(){var list=(IList)typeof(ArenaDraftBinder).GetField("recent",I).GetValue(actual);typeof(ArenaDraftBinder).GetMethod("Release",S).Invoke(null,new object[]{list});for(int i=0;i<3;i++)typeof(ArenaDraftBinder).GetMethod("AddHero",I).Invoke(actual,new object[]{list,"gridCell",Map.Require<GameObject>("recent").transform,ids[i]});Silence();}
            internal JArray NativeRows(AnchorRenderScope render)
            {
                var result=new JArray();foreach(var pair in new[]{(key:"grid",template:"gridCell",parent:Map.Require<ScrollRect>("grid").content),(key:"recent",template:"gridCell",parent:Map.Require<GameObject>("recent").transform),(key:"selected",template:"gridCell",parent:Map.Require<GameObject>("preSelected").transform),(key:"revealedOwn",template:"chip",parent:Map.Require<GameObject>("revealedOwn").transform),(key:"revealedEnemy",template:"chip",parent:Map.Require<GameObject>("revealedEnemy").transform)})foreach(Transform child in pair.parent){MapSource(Map.Require<GameObject>(pair.template),child.gameObject);result.Add(new JObject{["context"]=pair.key,["path"]=PathOf(child,Root.transform),["root"]=GeometryOnly(render,(RectTransform)child,Root.transform),["nodes"]=new JArray(child.GetComponentsInChildren<RectTransform>(true).Select(rect=>Node(render,rect,Root.transform)))});}return result;
            }
            internal JArray EffectInputs()
            {
                var result=new JArray();if(actual==null)return result;foreach(string key in new[]{"blueGuide","redGuide","banFeedback"})Add(key,typeof(ArenaDraftBinder).GetField(key,I).GetValue(actual));foreach(string side in new[]{"blueFeedback","redFeedback"}){var values=(Array)typeof(ArenaDraftBinder).GetField(side,I).GetValue(actual);for(int i=0;i<values.Length;i++)Add(side+i,values.GetValue(i));}return result;void Add(string key,object value){var size=(Vector2?)value.GetType().GetField("nativeEffectSize",I).GetValue(value);result.Add(new JObject{["key"]=key,["nativeEffectSize"]=size.HasValue?new JArray(size.Value.x,size.Value.y):(JToken)JValue.CreateNull(),["output"]=Identity(value.GetType().GetField("output",I).GetValue(value) as Object),["modelStageCreated"]=value.GetType().GetField("stage",I).GetValue(value) is GameObject stage&&stage});}
            }
            internal JArray ForeignBoundaries(AnchorRenderScope render)=>new JArray(new[]{"hostAvatar","guestAvatar"}.Select(key=>GeometryOnly(render,(RectTransform)Map.Require<BindingMap>(key).transform,Root.transform)).Concat(new[]{GeometryOnly(render,(RectTransform)Map.Require<GameButton>("action").transform,Root.transform)}));
            internal JObject Flags()=>new JObject{["preban"]=Map.Require<GameObject>("preban").activeSelf,["formation"]=Map.Require<GameObject>("formation").activeSelf,["reveal"]=Map.Require<GameObject>("reveal").activeSelf,["preHeader"]=Map.Require<GameObject>("preHeader").activeSelf,["gridCount"]=Map.Require<ScrollRect>("grid").content.childCount,["recentCount"]=Map.Require<GameObject>("recent").transform.childCount,["sourceGridInactive"]=!Map.Require<GameObject>("gridCell").activeSelf,["sourceChipInactive"]=!Map.Require<GameObject>("chip").activeSelf};
            internal void AssertNoRenderingOrWrites(){Assert.That(replies.Forbidden,Is.Zero);Assert.That(ActiveStages(),Is.EqualTo(stages));Assert.That(art.Heroes.All(hero=>!hero.ModelSkeleton&&!hero.ModelAtlas&&!hero.ModelPage&&!hero.PortraitSkeleton&&!hero.PortraitAtlas&&!hero.PortraitPage),Is.True);}
            void Silence(){foreach(var button in Root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var audio in Root.GetComponentsInChildren<AudioSource>(true))audio.enabled=false;}
            public void Dispose(){windows.Dispose();life.Dispose();actual?.Dispose();api.Dispose();if(Root)Object.DestroyImmediate(Root);if(art)Object.DestroyImmediate(art);}
        }
        static ArenaDraftArt Project(JObject metadata)
        {
            string raw=File.ReadAllText(Asset((string)metadata["source"]));Assert.That(Hash(Asset((string)metadata["source"])),Is.EqualTo((string)metadata["sourceSHA256"]));var art=ScriptableObject.CreateInstance<ArenaDraftArt>();art.Heroes=metadata["heroes"].Select(row=>{string block=Regex.Match(raw,@"(?ms)^  - Id: "+(string)row["Id"]+@"\r?\n.*?(?=^  - Id:|^  ScoreDigits:|\z)").Value.Replace("\r\n","\n");Assert.That(HashBytes(Encoding.UTF8.GetBytes(block)),Is.EqualTo((string)row["sourceBlockSHA256"]));return new ArenaDraftArt.Hero{Id=(string)row["Id"],Name=(string)row["Name"],Element=(string)row["Element"],Class=(string)row["Class"],Level=(int)row["Level"],Stars=(int)row["Stars"],Awakenings=(int)row["Awakenings"],BaseStars=(int)row["BaseStars"],Attack=(int)row["Attack"],Defense=(int)row["Defense"],Health=(int)row["Health"],Speed=(int)row["Speed"],FilterEffects=row["FilterEffects"].ToObject<string[]>(),Face=Sprite(row["Face"]),Card=Sprite(row["Card"]),ElementIcon=Sprite(row["ElementIcon"]),ClassIcon=Sprite(row["ClassIcon"])};}).ToArray();Assert.That(art.Heroes.Length,Is.EqualTo(14));foreach(var field in ((JObject)metadata["sprites"]).Properties())typeof(ArenaDraftArt).GetField(field.Name).SetValue(art,Sprite(field.Value));var labelArt=new SerializedObject(art);labelArt.FindProperty("scoreFont").objectReferenceValue=AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>("Assets/Game/Common/Res/Fonts/ScoreClockDigits.asset");labelArt.ApplyModifiedPropertiesWithoutUndo();ArenaDraftArt.NativeEffect Empty()=>new ArenaDraftArt.NativeEffect();art.BluePick=Enumerable.Range(0,5).Select(_=>Empty()).ToArray();art.RedPick=Enumerable.Range(0,5).Select(_=>Empty()).ToArray();art.FinalBan=Empty();art.BlueGuide=Empty();art.RedGuide=Empty();art.Preban=Empty();return art;
        }
        static void ValidateSprites(JObject metadata){foreach(var property in ((JObject)metadata["spriteAssets"]).Properties()){var row=property.Value;Assert.That(Hash(Asset((string)row["path"])),Is.EqualTo((string)row["SHA256"]));Assert.That(Hash(Asset((string)row["path"]+".meta")),Is.EqualTo((string)row["metaSHA256"]));}}
        static Sprite Sprite(JToken value){var sprite=AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath((string)value["guid"]));Assert.That(sprite,Is.Not.Null);Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(sprite,out string guid,out long id),Is.True);Assert.That(guid,Is.EqualTo((string)value["guid"]));Assert.That(id.ToString(),Is.EqualTo((string)value["fileID"]));return sprite;}
        static int ActiveStages(){var type=typeof(ArenaDraft).Assembly.GetType("AstralOath.Client.Arena.ArenaDraftPortrait",true);return ((HashSet<int>)type.GetField("ActiveStages",S).GetValue(null)).Count;}
        static JObject GeometryOnly(AnchorRenderScope render,RectTransform rect,Transform root)=>new JObject{["identity"]=Identity(rect),["instancePath"]=PathOf(rect,root),["activeSelf"]=rect.gameObject.activeSelf,["active"]=rect.gameObject.activeInHierarchy,["root"]=Rect(render,rect),["parent"]=Rect(render,(RectTransform)rect.parent)};
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)=>(JObject)Tail.GetMethod("Node",S).Invoke(null,new object[]{render,rect,root});
        static JObject Identity(Object obj)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{obj});
        static JObject Raw(Object obj)=>(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{obj});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static void MapSource(GameObject source,GameObject actual)=>Up.GetMethod("MapSource",S).Invoke(null,new object[]{source,actual});
        static string PathOf(Transform node,Transform root)=>node==root?"":PathOf(node.parent,root)+"/"+node.name+"["+node.GetSiblingIndex()+"]";
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Await(Task task){while(!task.IsCompleted)yield return null;task.GetAwaiter().GetResult();}
        static string Asset(string path)=>Path.Combine(Application.dataPath,"..",path);
        static JObject Read(string path)=>JObject.Parse(File.ReadAllText(path));
        static string Hash(string path)=>HashBytes(File.ReadAllBytes(path));
        static string HashBytes(byte[] bytes){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
        static void Save(string file,JObject value)=>File.WriteAllText(file,value.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
