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
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class EquipmentReviewProbe
    {
        const string Review="Assets/Game/Modules/Home/Res/Prefab/EquipmentReview.prefab";
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Up=typeof(ArtifactUpProbe),Gear=typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder",true);
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)};
        static readonly string[] Contexts={"HeroNestedNatural","StandaloneReboundPrototype"};
        static readonly string[] States={"ThreeItems","OneItem","Empty","ReopenedThreeItems"};

        [UnityTest,Timeout(300000)]
        public IEnumerator MeasureRealReviewPlacementsAtFourParents()
        {
            Assert.That(Application.isPlaying,Is.True);string folder=Environment.GetEnvironmentVariable("ASTRAL_REVIEW39_QA");Assert.That(Path.IsPathRooted(folder),Is.True);var scope=ReadScope(folder);string requested=Environment.GetEnvironmentVariable("ASTRAL_REVIEW39_PHASE"),phase=requested=="After"?"After":requested=="InitBefore"?"NativeBefore":"Before";JObject before=null,nativeBefore=null;if(phase!="After")Assert.That(Hash(Asset(Review)),Is.EqualTo((string)scope["sourceSHA256"]),"Before must use unchanged original Review raw.");if(phase!="Before"){string baseline=Path.Combine(folder,"Before","Geometry.json");Assert.That(Hash(baseline),Is.EqualTo("0412336376ab989d76cb55ed8cc87483e95e021f0e8e7c63ec0f66c1452253d4"));before=JObject.Parse(File.ReadAllText(baseline));Assert.That((bool)before["complete"],Is.True);}if(phase=="After"){Assert.That(Hash(Asset(Review)),Is.EqualTo("8f95e5c5a3df3d9e67e90bf6b5387a7499481ddfaabc15d1aec91c44dda1acd3"));nativeBefore=JObject.Parse(File.ReadAllText(Path.Combine(folder,"NativeBefore","Geometry.json")));Assert.That((bool)nativeBefore["complete"],Is.True);Assert.That((string)nativeBefore["sourceHashes"][Review],Is.EqualTo((string)scope["sourceSHA256"]));}
            string file=Path.Combine(folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));var frames=new JArray();var rows=new JArray();var firstFree=new JArray();var firstShown=new JArray();var hashes=new JObject{[Review]=Hash(Asset(Review)),[Review+".meta"]=Hash(Asset(Review+".meta")),[Hero]=Hash(Asset(Hero))};var result=new JObject{["complete"]=false,["phase"]=phase,["frames"]=frames,["rows"]=rows,["firstFree"]=firstFree,["firstShown"]=firstShown,["sourceHashes"]=hashes,["scopeSHA256"]=Hash(Path.Combine(folder,"Scope.json")),["method"]="Actual Gear.LoadAsync/Show/bagPane.review -> real ReviewBinder/CardBinder. Natural prelude records firstfree cache, then exactly one worn boots item at each of3 sorted columns, then hides through Binder. No manual activation, Rect/scale/config or layout calls. Exact SlotHero smallportrait9202a49f69995d947b4cd2718f213774. Each39/allvisible and full calibrated32frames remain strict. Source context explicitly rebound only in tests. No network/economic/HomeHeroArt/PNG/audio/forcedglyph.",["scopeBoundary"]="39 inherited consumer placements only; old36 Review-owned nodes and Card/Stat/Button internals measured. Only precisely bound, previously uninitialized inactive AvatarArtwork subtree gets supplemental native-state evidence; no visible difference waived."};Save(file,result);
            foreach(var size in Sizes)foreach(string context in Contexts)
            {
                using var render=new AnchorRenderScope(size);render.Camera.enabled=false;using var fixture=new Fixture(render.Root.transform,context=="StandaloneReboundPrototype");
                var targets=((JArray)scope["targets"]).ToDictionary(t=>(string)t["role"],t=>Resolve(fixture.Review,t));Assert.That(targets.Count,Is.EqualTo(39));Assert.That(targets.Values.Distinct().Count(),Is.EqualTo(39));
                if(phase!="Before")
                {
                    fixture.Open(3);yield return Visible(fixture.Review.gameObject);yield return Settle();firstFree.Add(Snapshot(render,fixture,targets,size,context,"FirstFree",false));Save(file,result);fixture.Close();yield return Hidden(fixture.Review.gameObject);
                    for(int column=0;column<3;column++){fixture.Open(3,column);yield return Visible(fixture.Review.gameObject);yield return Settle();var snapshot=Snapshot(render,fixture,targets,size,context,"FirstWornColumn"+column,false);snapshot["wornColumn"]=column;ValidateWorn(snapshot,column);firstShown.Add(snapshot);Save(file,result);fixture.Close();yield return Hidden(fixture.Review.gameObject);}
                }
                foreach(string state in States)
                {
                    int count=state=="OneItem"?1:state=="Empty"?0:3;fixture.Open(count);yield return Visible(fixture.Review.gameObject);yield return Settle();Assert.That(fixture.Network,Is.Zero);Assert.That(fixture.VisibleItems,Is.EqualTo(count));Assert.That(fixture.Review.Require<GameText>("empty").gameObject.activeSelf,Is.EqualTo(count==0));
                    for(int i=0;i<3;i++)Assert.That(fixture.Review.Require<BindingMap>("column"+i).gameObject.activeSelf,Is.EqualTo(i<count));
                    var body=fixture.Review.Require<RectTransform>("body");Assert.That(Vector2.Distance(body.rect.size,new Vector2(1560,1005)),Is.LessThanOrEqualTo(.003f));var root=(RectTransform)fixture.Review.transform;var all=fixture.Review.GetComponentsInChildren<RectTransform>(true);var outside=new JArray(all.Where(rect=>!targets.Values.Contains(rect)).Select(rect=>Node(render,rect,root)));
                    frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["context"]=context,["state"]=state,["itemCount"]=count,["root"]=Rect(render,root),["actualParent"]=Rect(render,(RectTransform)root.parent),["body"]=Rect(render,body),["outside39"]=outside,["wearers"]=Wearers(render,fixture.Review,phase!="Before"),["visibleColumns"]=new JArray(Enumerable.Range(0,3).Select(i=>fixture.Review.Require<BindingMap>("column"+i).gameObject.activeSelf)),["requests"]=fixture.Network});
                    foreach(var target in (JArray)scope["targets"])
                    {
                        var rect=targets[(string)target["role"]];var parent=(RectTransform)rect.parent;Assert.That(parent.rect.width,Is.GreaterThan(0),(string)target["role"]+"/parentWidth");Assert.That(parent.rect.height,Is.GreaterThan(0),(string)target["role"]+"/parentHeight");var node=Node(render,rect,root);node["role"]=(string)target["role"];node["width"]=size.x;node["height"]=size.y;node["context"]=context;node["state"]=state;node["bindingComponentAliasID"]=(string)target["boundComponentAliasID"];node["placementKey"]=(string)target["placementKey"];rows.Add(node);
                    }
                    Save(file,result);fixture.Close();yield return Hidden(fixture.Review.gameObject);Assert.That(fixture.Network,Is.Zero);
                }
            }
            Assert.That(frames.Count,Is.EqualTo(32));Assert.That(rows.Count,Is.EqualTo(1248));var stable=new JArray();foreach(var group in rows.GroupBy(row=>(string)row["role"]))
            {
                var first=group.First()["parent"]["size"];float max=0;foreach(var row in group){var size=row["parent"]["size"];float delta=Vector2.Distance(new Vector2((float)first["x"],(float)first["y"]),new Vector2((float)size["x"],(float)size["y"]));max=Mathf.Max(max,delta);Assert.That(delta,Is.LessThanOrEqualTo(.003f),group.Key+"/actualFixedParentAcrossFourRatiosAndBothContexts");}stable.Add(new JObject{["role"]=group.Key,["actualParentSize"]=first.DeepClone(),["maxSizeDelta"]=max,["observations"]=group.Count()});
            }
            Assert.That(stable.Count,Is.EqualTo(39));foreach(var item in hashes.Properties())Assert.That(Hash(Asset(item.Name)),Is.EqualTo((string)item.Value));result["parentStability"]=stable;result["complete"]=true;Save(file,result);if(before!=null){Assert.That(firstFree.Count,Is.EqualTo(8));Assert.That(firstShown.Count,Is.EqualTo(24));result["historicalInactiveChanges"]=CompareHistorical(before,result);if(nativeBefore!=null)result["preludeUninitializedChanges"]=CompareInitialized(nativeBefore,result);result["comparisonPassed"]=true;Save(file,result);}
        }

        [Test]
        public void InheritedReviewPlacementsUseStandardAnchors()
        {
            var scope=ReadScope(Environment.GetEnvironmentVariable("ASTRAL_REVIEW39_QA"));var map=AssetDatabase.LoadAssetAtPath<GameObject>(Review).GetComponent<BindingMap>();var bad=new List<string>();foreach(var target in (JArray)scope["targets"]){var rect=Resolve(map,target);if(!Axis(rect.anchorMin.x,rect.anchorMax.x)||!Axis(rect.anchorMin.y,rect.anchorMax.y))bad.Add((string)target["role"]+" "+rect.anchorMin+"/"+rect.anchorMax);}Assert.That(bad,Is.Empty,"These39 inherited consumer placements are separate from the already adopted36 Review-owned nodes.");
        }

        static JObject ReadScope(string folder)
        {
            Assert.That(Path.IsPathRooted(folder),Is.True);string file=Path.Combine(folder,"Scope.json");Assert.That(Hash(file),Is.EqualTo("56a95edb3cbf5bead785e10843b0d10f22a782d58de3e64af528422f58d265a4"));var scope=JObject.Parse(File.ReadAllText(file));Assert.That((string)scope["asset"],Is.EqualTo(Review));Assert.That(((JArray)scope["targets"]).Count,Is.EqualTo(39));Assert.That(scope["targets"].Select(t=>(string)t["placementKey"]).Distinct().Count(),Is.EqualTo(39));return scope;
        }
        static RectTransform Resolve(BindingMap root,JToken target)
        {
            string column=(string)target["column"];var map=string.IsNullOrEmpty(column)?root:root.Require<BindingMap>(column);var component=map.Require<Component>((string)target["bindingKey"]);var rect=(RectTransform)component.transform;var original=(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{rect});Assert.That((string)original["guid"],Is.EqualTo((string)target["sourceGUID"]),(string)target["role"]+"/originalGUID");Assert.That((string)original["fileID"],Is.EqualTo((string)target["sourceRectID"]),(string)target["role"]+"/originalID");
            var reference=PrefabUtility.GetCorrespondingObjectFromSourceAtPath(component,Review);if(!reference&&AssetDatabase.GetAssetPath(component)==Review)reference=component;Assert.That(reference,Is.Not.Null,(string)target["role"]+"/connectedBindingAlias");Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(reference,out string _,out long local),Is.True);Assert.That(local.ToString(System.Globalization.CultureInfo.InvariantCulture),Is.EqualTo((string)target["boundComponentAliasID"]),(string)target["role"]+"/exactReviewBindingAlias");return rect;
        }
        static JObject Snapshot(AnchorRenderScope render,Fixture fixture,Dictionary<string,RectTransform> targets,Vector2Int size,string context,string state,bool native)
        {
            var map=fixture.Review;var root=(RectTransform)map.transform;return new JObject{["width"]=size.x,["height"]=size.y,["context"]=context,["state"]=state,["itemCount"]=3,["root"]=Rect(render,root),["actualParent"]=Rect(render,(RectTransform)root.parent),["body"]=Rect(render,map.Require<RectTransform>("body")),["outside39"]=new JArray(map.GetComponentsInChildren<RectTransform>(true).Where(rect=>!targets.Values.Contains(rect)).Select(rect=>Node(render,rect,root))),["roles"]=new JArray(targets.Select(pair=>{var node=Node(render,pair.Value,root);node["role"]=pair.Key;return node;})),["wearers"]=Wearers(render,map,native),["visibleColumns"]=new JArray(Enumerable.Range(0,3).Select(i=>map.Require<BindingMap>("column"+i).gameObject.activeSelf)),["requests"]=fixture.Network};
        }
        static JArray Wearers(AnchorRenderScope render,BindingMap map,bool requireNative)
        {
            var result=new JArray();for(int i=0;i<3;i++)
            {
                var card=map.Require<BindingMap>("column"+i).Require<BindingMap>("card");var wearer=card.Require<BindingMap>("wearer");var owner=wearer.GetComponent<AuthoredHeightLayout>();Assert.That(owner,Is.Not.Null);Assert.That(wearer.GetComponents<AuthoredHeightLayout>().Length,Is.EqualTo(1));var content=(RectTransform)typeof(AuthoredHeightLayout).GetField("content",I).GetValue(owner);Assert.That(content.parent,Is.SameAs(wearer.transform));var layout=wearer.GetComponent<PlayerAvatarLayout>();Assert.That(layout,Is.Not.Null);Assert.That(typeof(PlayerAvatarLayout).GetField("content",I).GetValue(layout),Is.SameAs(content));var portrait=wearer.Require<UnityEngine.UI.Image>("portrait");Assert.That(card.Require<UnityEngine.UI.Image>("wearerIcon"),Is.SameAs(portrait));
                var proof=new JObject{["column"]=i,["rootPath"]=PathOf(wearer.transform,map.transform),["contentPath"]=PathOf(content,map.transform),["ownerIdentity"]=(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{owner}),["rootIdentity"]=(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{wearer.transform}),["contentIdentity"]=(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{content}),["layoutIdentity"]=(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{layout}),["authoredHeight"]=owner.AuthoredHeight,["enabled"]=owner.enabled,["persistent"]=EditorUtility.IsPersistent(owner),["rootRuntimeID"]=wearer.transform.GetInstanceID(),["contentRuntimeID"]=content.GetInstanceID(),["contentParentRuntimeID"]=content.parent.GetInstanceID(),["contentFieldRuntimeID"]=((RectTransform)typeof(AuthoredHeightLayout).GetField("content",I).GetValue(owner)).GetInstanceID(),["rootRect"]=Rect(render,(RectTransform)wearer.transform),["contentRect"]=Rect(render,content),["activeSelf"]=wearer.gameObject.activeSelf,["active"]=wearer.gameObject.activeInHierarchy,["portraitEnabled"]=portrait.enabled,["portraitSprite"]=(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{portrait.sprite})};
                float expected=((RectTransform)wearer.transform).rect.height/126f;proof["nativeRatioMatches"]=content.localScale.x==expected&&content.localScale.y==expected&&content.localScale.z==1f;ValidateOwner(proof);if(requireNative)ValidateNative(proof);result.Add(proof);
            }
            return result;
        }
        static void ValidateOwner(JToken proof)
        {
            foreach(string field in new[]{"ownerIdentity","rootIdentity","contentIdentity","layoutIdentity"})Assert.That((string)proof[field]["guid"],Is.EqualTo("71327706d39b11d429430a2fbaec4aba"));Assert.That((string)proof["ownerIdentity"]["fileID"],Is.EqualTo("7553397036157409337"));Assert.That((string)proof["rootIdentity"]["fileID"],Is.EqualTo("8463755015317989630"));Assert.That((string)proof["contentIdentity"]["fileID"],Is.EqualTo("4302309990139478217"));Assert.That((float)proof["authoredHeight"],Is.EqualTo(126f));Assert.That((bool)proof["enabled"],Is.True);Assert.That((bool)proof["persistent"],Is.False);Assert.That((int)proof["contentParentRuntimeID"],Is.EqualTo((int)proof["rootRuntimeID"]));Assert.That((int)proof["contentFieldRuntimeID"],Is.EqualTo((int)proof["contentRuntimeID"]));Assert.That((float)proof["rootRect"]["size"]["y"],Is.GreaterThan(0));
        }
        static void ValidateNative(JToken proof)
        {
            ValidateOwner(proof);float scale=(float)proof["rootRect"]["size"]["y"]/126f;Assert.That((float)proof["contentRect"]["scale"][0],Is.EqualTo(scale));Assert.That((float)proof["contentRect"]["scale"][1],Is.EqualTo(scale));Assert.That((float)proof["contentRect"]["scale"][2],Is.EqualTo(1f));
        }
        static void ValidateWorn(JObject frame,int column)
        {
            foreach(var proof in frame["wearers"]){bool shown=(int)proof["column"]==column;Assert.That((bool)proof["activeSelf"],Is.EqualTo(shown));Assert.That((bool)proof["active"],Is.EqualTo(shown));if(shown){Assert.That((bool)proof["portraitEnabled"],Is.True);Assert.That((string)proof["portraitSprite"]["guid"],Is.EqualTo("9202a49f69995d947b4cd2718f213774"));Assert.That((string)proof["portraitSprite"]["fileID"],Is.EqualTo("21300000"));ValidateNative(proof);}}
        }
        static string FrameKey(JToken frame)=>(int)frame["width"]+"/"+(int)frame["height"]+"/"+(string)frame["context"]+"/"+(string)frame["state"];
        static JToken ContentProof(JToken frame,string path)
        {
            if(!(frame["wearers"] is JArray proofs))return null;var matching=proofs.Where(proof=>(string)proof["contentPath"]==path).ToArray();Assert.That(matching.Length,Is.LessThanOrEqualTo(1));return matching.SingleOrDefault();
        }
        static bool InsideContent(JToken frame,string path,out JToken proof)
        {
            proof=null;foreach(var owner in frame["wearers"]){string prefix=(string)owner["contentPath"];if(path==prefix||path.StartsWith(prefix+"/",StringComparison.Ordinal)){Assert.That(proof,Is.Null);proof=owner;}}return proof!=null;
        }
        static string ParentPath(string path)=>path.LastIndexOf('/')<0?"@ActualParent":path.Substring(0,path.LastIndexOf('/'));
        static void CompareNativeBox(JToken a,JToken b,string path,JToken oldFrame,JToken frame,string label)
        {
            var oldProof=ContentProof(oldFrame,path);var proof=ContentProof(frame,path);Assert.That(oldProof==null,Is.EqualTo(proof==null));if(proof==null){EqualRect(a,b,label);return;}ValidateNative(oldProof);ValidateNative(proof);Exact(oldProof["ownerIdentity"],proof["ownerIdentity"],label+"/ownerIdentity");Exact(oldProof["layoutIdentity"],proof["layoutIdentity"],label+"/layoutIdentity");Exact(a,oldProof["contentRect"],label+"/oldActualContentLink");Exact(b,proof["contentRect"],label+"/actualContentLink");float unit=(int)frame["height"]/1080f;Vector2 Extent(JToken rect)=>new Vector2((float)rect["size"]["x"]*(float)rect["scale"][0],(float)rect["size"]["y"]*(float)rect["scale"][1])*unit;Assert.That(Vector2.Distance(Extent(a),Extent(b)),Is.LessThanOrEqualTo(.003f),label+"/nativeScaledSizePixels");EqualRect(a,b,label,true);
        }
        static void SameNativeNode(JToken a,JToken b,JToken oldFrame,JToken frame,string label,bool allowUninitialized,JArray diagnostic)
        {
            foreach(string field in new[]{"identity","instancePath","activeSelf","active","style"})Exact(a[field],b[field],label+"/"+field);string path=(string)b["instancePath"];
            if(allowUninitialized&&!(bool)a["active"]&&!(bool)b["active"]&&InsideContent(frame,path,out var proof)&&InsideContent(oldFrame,path,out var oldProof)&&(!(bool)oldProof["nativeRatioMatches"]||!(bool)proof["nativeRatioMatches"]))
            {
                foreach(var native in new[]{oldProof,proof}){ValidateOwner(native);if((bool)native["nativeRatioMatches"])ValidateNative(native);else Exact(native["contentRect"]["scale"],new JArray(1f,1f,1f),label+"/onlyOriginalUninitializedScale");}foreach(string part in new[]{"root","parent"})foreach(string field in new[]{"identity","pivot","rotation"})Exact(a[part][field],b[part][field],label+"/uninitialized/"+part+"/"+field);diagnostic.Add(new JObject{["label"]=label,["path"]=path,["oldRoot"]=a["root"].DeepClone(),["newRoot"]=b["root"].DeepClone(),["scope"]="Only exact inactive, not-yet-first-displayed bound AvatarArtwork subtree. Separate diagnostic; visible first-shown and all post-natural-initialization32frames stay strict."});return;
            }
            CompareNativeBox(a["root"],b["root"],path,oldFrame,frame,label+"/root");CompareNativeBox(a["parent"],b["parent"],ParentPath(path),oldFrame,frame,label+"/parent");
        }
        static void FrameGlobals(JToken old,JToken frame,string label)
        {
            foreach(string field in new[]{"itemCount","visibleColumns","requests"})Exact(old[field],frame[field],label+"/"+field);foreach(string field in new[]{"root","actualParent","body"})EqualRect(old[field],frame[field],label+"/"+field);
        }
        static JArray CompareHistorical(JObject original,JObject current)
        {
            var oldFrames=((JArray)original["frames"]).ToDictionary(FrameKey);var oldRows=((JArray)original["rows"]).ToDictionary(row=>FrameKey(row)+"/"+(string)row["role"]);foreach(var row in current["rows"]){string key=FrameKey(row)+"/"+(string)row["role"];SameNode(oldRows[key],row,"original39/"+key);foreach(string field in new[]{"bindingComponentAliasID","placementKey"})Exact(oldRows[key][field],row[field],key+"/"+field);}
            var changes=new JArray();foreach(var frame in current["frames"])
            {
                string label=FrameKey(frame);var old=oldFrames[label];FrameGlobals(old,frame,label);var previous=((JArray)old["outside39"]).ToDictionary(node=>(string)node["instancePath"]);Assert.That(frame["outside39"].Select(node=>(string)node["instancePath"]),Is.EquivalentTo(previous.Keys));foreach(var node in frame["outside39"])
                {
                    var prior=previous[(string)node["instancePath"]];if(!(bool)prior["active"]&&!(bool)node["active"]&&InsideContent(frame,(string)node["instancePath"],out var proof))
                    {
                        ValidateNative(proof);foreach(string field in new[]{"identity","instancePath","activeSelf","active","style"})Exact(prior[field],node[field],label+"/historicalNative/"+field);foreach(string part in new[]{"root","parent"})foreach(string field in new[]{"identity","pivot","rotation"})Exact(prior[part][field],node[part][field],label+"/historicalNative/"+part+"/"+field);changes.Add(new JObject{["frame"]=label,["path"]=node["instancePath"].DeepClone(),["oldRoot"]=prior["root"].DeepClone(),["nativeRoot"]=node["root"].DeepClone(),["note"]="Original inactive uninitialized cache recorded separately; never waived visible geometry. Native baseline is original raw after genuine Binder first-display in all3 columns."});
                    }
                    else SameNode(prior,node,label+"/originalBoundary");
                }
            }
            return changes;
        }
        static JArray CompareInitialized(JObject before,JObject after)
        {
            var diagnostic=new JArray();
            foreach(string section in new[]{"frames","firstFree","firstShown"})
            {
                var oldFrames=((JArray)before[section]).ToDictionary(FrameKey);Assert.That(after[section].Select(FrameKey),Is.EquivalentTo(oldFrames.Keys));foreach(var frame in after[section])
                {
                    string label=section+"/"+FrameKey(frame);var old=oldFrames[FrameKey(frame)];FrameGlobals(old,frame,label);var previous=((JArray)old["outside39"]).ToDictionary(node=>(string)node["instancePath"]);Assert.That(frame["outside39"].Select(node=>(string)node["instancePath"]),Is.EquivalentTo(previous.Keys));foreach(var node in frame["outside39"])SameNativeNode(previous[(string)node["instancePath"]],node,old,frame,label+"/outside",section!="frames",diagnostic);
                    if(section!="frames"){var roles=((JArray)old["roles"]).ToDictionary(row=>(string)row["role"]);foreach(var role in frame["roles"])SameNode(roles[(string)role["role"]],role,label+"/role");}if(section=="firstShown"){ValidateWorn((JObject)old,(int)old["wornColumn"]);ValidateWorn((JObject)frame,(int)frame["wornColumn"]);}
                }
            }
            string Key(JToken row)=>FrameKey(row)+"/"+(string)row["role"];var previousRows=((JArray)before["rows"]).ToDictionary(Key);Assert.That(after["rows"].Select(Key),Is.EquivalentTo(previousRows.Keys));foreach(var row in after["rows"]){SameNode(previousRows[Key(row)],row,Key(row));var min=row["root"]["anchorMin"];var max=row["root"]["anchorMax"];Assert.That(Axis((float)min["x"],(float)max["x"])&&Axis((float)min["y"],(float)max["y"]),Is.True,Key(row)+"/canonical");}return diagnostic;
        }
        static void Compare(JObject before,JObject after)
        {
            string Key(JToken node)=>(int)node["width"]+"/"+(int)node["height"]+"/"+(string)node["context"]+"/"+(string)node["state"];
            var oldFrames=((JArray)before["frames"]).ToDictionary(Key);var frames=(JArray)after["frames"];Assert.That(frames.Count,Is.EqualTo(32));Assert.That(frames.Select(Key),Is.EquivalentTo(oldFrames.Keys));
            foreach(var frame in frames)
            {
                string key=Key(frame);var old=oldFrames[key];foreach(string field in new[]{"itemCount","visibleColumns","requests"})Exact(old[field],frame[field],key+"/"+field);foreach(string field in new[]{"root","actualParent","body"})EqualRect(old[field],frame[field],key+"/"+field);var a=((JArray)old["outside39"]).ToDictionary(node=>(string)node["instancePath"]);var b=((JArray)frame["outside39"]).ToDictionary(node=>(string)node["instancePath"]);Assert.That(b.Keys,Is.EquivalentTo(a.Keys));foreach(var node in a)SameNode(node.Value,b[node.Key],key+"/outside/"+node.Key);
            }
            string RowKey(JToken node)=>Key(node)+"/"+(string)node["role"];var oldRows=((JArray)before["rows"]).ToDictionary(RowKey);var rows=(JArray)after["rows"];Assert.That(rows.Count,Is.EqualTo(1248));Assert.That(rows.Select(RowKey),Is.EquivalentTo(oldRows.Keys));foreach(var row in rows)
            {
                string key=RowKey(row);SameNode(oldRows[key],row,key);foreach(string field in new[]{"role","bindingComponentAliasID","placementKey"})Exact(oldRows[key][field],row[field],key+"/"+field);var min=row["root"]["anchorMin"];var max=row["root"]["anchorMax"];Assert.That(Axis((float)min["x"],(float)max["x"])&&Axis((float)min["y"],(float)max["y"]),Is.True,key+"/canonical");
            }
            Exact(before["sourceHashes"][Review+".meta"],after["sourceHashes"][Review+".meta"],"Review/meta");Exact(before["scopeSHA256"],after["scopeSHA256"],"Scope");
        }
        static void SameNode(JToken a,JToken b,string label){foreach(string field in new[]{"identity","instancePath","activeSelf","active","style"})Exact(a[field],b[field],label+"/"+field);EqualRect(a["root"],b["root"],label+"/root");EqualRect(a["parent"],b["parent"],label+"/parent");}
        static void EqualRect(JToken a,JToken b,string label,bool nativeScale=false)
        {
            Exact(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");Assert.That(b["corners"].Count(),Is.EqualTo(4));for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);foreach(string field in new[]{"pivot","rotation"})Exact(a[field],b[field],label+"/"+field);if(!nativeScale)Exact(a["scale"],b["scale"],label+"/scale");
        }
        static void Point(JToken a,JToken b,string label)=>Assert.That(Vector2.Distance(new Vector2((float)a["x"],(float)a["y"]),new Vector2((float)b["x"],(float)b["y"])),Is.LessThanOrEqualTo(.003f),label);
        static void Exact(JToken a,JToken b,string label)
        {
            Assert.That(b,Is.Not.Null,label);if(a.Type==JTokenType.Null){Assert.That(b.Type,Is.EqualTo(JTokenType.Null),label);return;}if(a is JObject obj){Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);foreach(var property in obj.Properties())Exact(property.Value,b[property.Name],label+"/"+property.Name);}else if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),label);for(int i=0;i<array.Count;i++)Exact(array[i],b[i],label+"/"+i);}else if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),label);else Assert.That(JToken.DeepEquals(a,b),Is.True,label);
        }
        sealed class Fixture:IDisposable
        {
            readonly IDisposable fixture;readonly object gear;readonly GameObject root;readonly BindingMap page;readonly Type fixtureType;long version=20;
            internal readonly BindingMap Review;
            internal int Network=>(int)fixtureType.GetField("Network",I).GetValue(fixture);
            internal int VisibleItems=>((EquipmentInventoryItem[])Field(gear,"reviewItems")).Length;
            internal Fixture(Transform parent,bool standalone)
            {
                fixtureType=typeof(SingleSlotProbe).GetNestedType("Fixture",BindingFlags.NonPublic);fixture=(IDisposable)Activator.CreateInstance(fixtureType,I,null,new object[]{parent,false},null);root=(GameObject)fixtureType.GetField("root",I).GetValue(fixture);page=(BindingMap)fixtureType.GetField("page",I).GetValue(fixture);gear=fixtureType.GetField("Binder",I).GetValue(fixture);Review=page.Require<BindingMap>("gearReview");
                if(standalone)
                {
                    Review.gameObject.SetActive(false);var clone=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(EquipmentReviewProbe.Review),Review.transform.parent);clone.SetActive(false);Review=clone.GetComponent<BindingMap>();var field=typeof(BindingMap).GetField("entries",I);var entries=(Array)field.GetValue(page);int count=0;for(int i=0;i<entries.Length;i++){var item=entries.GetValue(i);if((string)item.GetType().GetField("key").GetValue(item)!="gearReview")continue;item.GetType().GetField("component").SetValue(item,Review);entries.SetValue(item,i);count++;}Assert.That(count,Is.EqualTo(1));page.Validate();
                }
                new EquipmentReview(Review).Validate();MapSource(AssetDatabase.LoadAssetAtPath<GameObject>(EquipmentReviewProbe.Review),Review.gameObject);Silence();
            }
            internal void Open(int count,int wornColumn=-1)
            {
                Assert.That(wornColumn,Is.InRange(-1,2));var items=Enumerable.Range(0,count).Select(i=>(EquipmentInventoryItem)typeof(ThumbnailRefCapture).GetMethod("Item",S).Invoke(null,new object[]{"ReviewItem"+i,i+3,wornColumn>=0&&i==2-wornColumn?"SlotHero":null})).ToArray();if(wornColumn>=0)Assert.That(items.Count(item=>item.equippedHeroId=="SlotHero"),Is.EqualTo(1));var snapshot=new EquipmentInventorySnapshot{version=++version,capacity=500,used=items.Length,items=items,materials=new EquipmentEnhancementBalances()};var scope=(BindingScope)fixtureType.GetField("scope",I).GetValue(fixture);((Task)Gear.GetMethod("LoadAsync",I).Invoke(gear,new object[]{snapshot,scope.Token})).GetAwaiter().GetResult();Gear.GetMethod("Show",I).Invoke(gear,new object[]{false,null});var pane=(BindingMap)Field(gear,"bagPane");var button=pane.Require<GameButton>("review");Assert.That(button.isActiveAndEnabled&&button.IsInteractable(),Is.True);button.onClick.Invoke();Assert.That(Review.gameObject.activeInHierarchy,Is.True);Silence();
            }
            internal void Close(){Review.Require<GameButton>("close").onClick.Invoke();}
            void Silence(){foreach(var button in root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;}
            public void Dispose()=>fixture.Dispose();
        }
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)=>new JObject{["identity"]=Identity(rect),["instancePath"]=PathOf(rect,root),["activeSelf"]=rect.gameObject.activeSelf,["active"]=rect.gameObject.activeInHierarchy,["root"]=Rect(render,rect),["parent"]=Rect(render,(RectTransform)rect.parent),["style"]=Style(rect)};
        static JObject Style(RectTransform rect){var value=(JObject)typeof(ArtifactDetailProbe).GetMethod("Style",S).Invoke(null,new object[]{rect});if(rect.TryGetComponent<GameText>(out var text))value["text"]=text.text;if(rect.TryGetComponent<Selectable>(out var selectable)){value["interactable"]=selectable.interactable;value["transition"]=(int)selectable.transition;}return value;}
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static void MapSource(GameObject source,GameObject actual)=>Up.GetMethod("MapSource",S).Invoke(null,new object[]{source,actual});
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static string PathOf(Transform node,Transform root)=>node==root?"":PathOf(node.parent,root)+"/"+node.name+"["+node.GetSiblingIndex()+"]";
        static bool Axis(float min,float max)=>min==max&&(min==0||min==.5f||min==1)||min==0&&max==1;
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Visible(GameObject root){float until=Time.realtimeSinceStartup+5;while(Time.realtimeSinceStartup<until){var group=root.GetComponent<CanvasGroup>();if(root.activeInHierarchy&&(!group||group.alpha>=.99999f)&&Vector3.Distance(root.transform.localScale,Vector3.one)<.00001f)yield break;yield return null;}Assert.Fail("Actual Review did not become visible.");}
        static IEnumerator Hidden(GameObject root){float until=Time.realtimeSinceStartup+5;while(root.activeSelf&&Time.realtimeSinceStartup<until)yield return null;Assert.That(root.activeSelf,Is.False);}
        static string Asset(string path)=>Path.Combine(Application.dataPath,"..",path);
        static string Hash(string file){using var sha=SHA256.Create();using var stream=File.OpenRead(file);return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
        static void Save(string path,JObject value)=>File.WriteAllText(path,value.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
