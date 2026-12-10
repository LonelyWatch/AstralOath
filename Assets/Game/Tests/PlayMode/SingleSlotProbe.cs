#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using AstralOath.Shared.Battle;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SingleSlotProbe
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Slot="Assets/Game/Modules/Home/Res/Prefab/SingleSlotEquipment.prefab",SlotGuid="52b9bcf0fa9d81e418f292935efb04bc";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,S=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly Type Up=typeof(ArtifactUpProbe),Gear=typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder",true);
        static readonly Vector2Int[] Sizes={new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(2464,1080),new Vector2Int(1280,1080)};
        static readonly string[] Contexts={"HeroNestedNatural","StandaloneReboundPrototype"},States={"Popup","NoChoice","Candidate","Scrolled","Empty","Reopened"};
        [UnityTest,Timeout(300000)]
        public IEnumerator RealSingleSlotOwnersAndNativeRowsAtFourParents()
        {
            Assert.That(Application.isPlaying,Is.True);string folder=Environment.GetEnvironmentVariable("ASTRAL_SINGLE_SLOT_QA");Assert.That(Path.IsPathRooted(folder),Is.True);string sp=Path.Combine(folder,"Scope.json");Assert.That(HashFile(sp),Is.EqualTo("7fc126026c41416e1007baf4d9f892c26e3f8801c77e19648eb0676ff2406f5d"));var scope=JObject.Parse(File.ReadAllText(sp));var ids=scope["targets"].Select(x=>(string)x["id"]).ToArray();var rowIds=scope["targets"].Where(x=>(string)x["category"]=="NativeVLayoutRowPrototypeAndRuntime").Select(x=>(string)x["id"]).ToArray();Assert.That(ids.Distinct().Count(),Is.EqualTo(53));Assert.That(rowIds.Length,Is.EqualTo(5));
            if(Environment.GetEnvironmentVariable("ASTRAL_SINGLE_SLOT_PHASE")=="InitBefore"){yield return CaptureNativeBefore(folder,scope);yield break;}
            string phase=Environment.GetEnvironmentVariable("ASTRAL_SINGLE_SLOT_PHASE")=="After"?"After":"Before";JObject before=null;if(phase=="After"){string baseline=Path.Combine(folder,"Before","Geometry.json");Assert.That(HashFile(baseline),Is.EqualTo("f9021063950e25d7ef1a9a9992ab019be6ecf17b5d0bc46aa1b8f330e9763d88"));before=JObject.Parse(File.ReadAllText(baseline));Assert.That((bool)before["complete"],Is.True);Assert.That(HashFile(Asset(Slot)),Is.EqualTo(CandidateSlotSha));}
            string file=Path.Combine(folder,phase,"Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));var hashes=new JObject{[Hero]=HashFile(Asset(Hero)),[Slot]=HashFile(Asset(Slot))};var frames=new JArray();var rows=new JArray();var result=new JObject{["complete"]=false,["frames"]=frames,["rows"]=rows,["sourceHashes"]=hashes,["targets"]=JArray.FromObject(ids),["boundary"]=(string)scope["contextBoundary"],["method"]="Actual full Hero + real EquipmentInventoryBinder/SingleSlotEquipmentBinder/Small c1001portrait + original ThumbRef boots Item/locale helpers. Node only. No HomeHeroArt/TextAsset/hero model/glyphmesh/PNG/audio/network/equip/unequip/enhance. Both source prototype and actual native row dimensions retained, including inactive resource directory; Popup11/Card/Stat/Avatar remain boundaries."};Save(file,result);
            foreach(var size in Sizes)foreach(string context in Contexts)
            {
                using var render=new AnchorRenderScope(size);render.Camera.enabled=false;using var fixture=new Fixture(render.Root.transform,context=="StandaloneReboundPrototype");
                var page=fixture.Single;var list=page.Require<ScrollRect>("candidates");var source=AssetDatabase.LoadAssetAtPath<GameObject>(Slot);MapSource(source,page.gameObject);
                var targets=page.GetComponentsInChildren<RectTransform>(true).Where(rect=>!rect.IsChildOf(list.content)&&(string)Identity(rect)["guid"]==SlotGuid&&ids.Contains((string)Identity(rect)["fileID"])).ToDictionary(rect=>(string)Identity(rect)["fileID"]);Assert.That(targets.Keys,Is.EquivalentTo(ids));
                fixture.Open();yield return Visible(page.Require<GameObject>("popup"));
                foreach(string state in States)
                {
                    if(state=="NoChoice"){page.Require<GameButton>("change").onClick.Invoke();yield return Hidden(page.Require<GameObject>("popup"));yield return Visible(page.Require<GameObject>("comparison"));}
                    if(state=="Candidate"){fixture.Choose("SlotFree0");yield return Settle();Assert.That((string)Field(fixture.Binder,"candidateId"),Is.EqualTo("SlotFree0"));}
                    if(state=="Scrolled"){list.StopMovement();list.verticalNormalizedPosition=0;list.onValueChanged.Invoke(list.normalizedPosition);yield return Settle();}
                    if(state=="Empty"){page.Require<GameButton>("back").onClick.Invoke();fixture.Load(true);fixture.Open();yield return Hidden(page.Require<GameObject>("popup"));yield return Visible(page.Require<GameObject>("comparison"));Assert.That(fixture.LiveRows.Count,Is.Zero);}
                    if(state=="Reopened"){page.Require<GameButton>("back").onClick.Invoke();fixture.Load(false);fixture.Open();yield return Visible(page.Require<GameObject>("popup"));page.Require<GameButton>("change").onClick.Invoke();yield return Hidden(page.Require<GameObject>("popup"));yield return Visible(page.Require<GameObject>("comparison"));}
                    yield return Settle();if(before!=null){InitializePrototype(page);yield return Settle();}Assert.That(fixture.Network,Is.Zero);var outside=new JArray();foreach(var rect in page.GetComponentsInChildren<RectTransform>(true))
                    {
                        if(rect.IsChildOf(list.content))continue;var id=Identity(rect);if((string)id["guid"]==SlotGuid&&ids.Contains((string)id["fileID"]))continue;outside.Add(Node(render,rect,page.transform));
                    }
                    var live=LiveData(render,fixture,rowIds);
                    var directory=(RectTransform)page.transform.Find(NodeLabel.Path("Popup quality graphics"));Assert.That(directory.gameObject.activeSelf,Is.False);Assert.That(directory.GetComponentsInChildren<Image>(true).Length,Is.EqualTo(5));var layout=list.content.GetComponent<VerticalLayoutGroup>();Assert.That(layout,Is.Not.Null);Assert.That(layout.childControlWidth&&layout.childControlHeight&&!layout.childForceExpandHeight,Is.True);
                    frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["context"]=context,["state"]=state,["root"]=Rect(render,(RectTransform)page.transform),["actualParent"]=Rect(render,(RectTransform)page.transform.parent),["popup"]=Rect(render,(RectTransform)page.Require<GameObject>("popup").transform),["comparison"]=Rect(render,(RectTransform)page.Require<GameObject>("comparison").transform),["popupActive"]=page.Require<GameObject>("popup").activeSelf,["comparisonActive"]=page.Require<GameObject>("comparison").activeSelf,["outside53"]=outside,["nativePrototype"]=before!=null?NativeTemplate(render,page):(JToken)JValue.CreateNull(),["runtimeRows"]=live,["listViewport"]=Rect(render,list.viewport),["listContent"]=Rect(render,list.content),["scrollableSpan"]=Mathf.Max(0,list.content.rect.height-list.viewport.rect.height),["normalized"]=list.verticalNormalizedPosition,["rowPreferredHeight"]=page.Require<GameObject>("row").GetComponent<LayoutElement>().preferredHeight,["resourceDirectoryInactive"]=true,["requests"]=fixture.Network});
                    foreach(var pair in targets){var rect=pair.Value;var parent=(RectTransform)rect.parent;Assert.That(parent.rect.width,Is.GreaterThan(0),pair.Key+"/parentX");Assert.That(parent.rect.height,Is.GreaterThan(0),pair.Key+"/parentY");var row=Node(render,rect,page.transform);row["width"]=size.x;row["height"]=size.y;row["context"]=context;row["state"]=state;rows.Add(row);}Save(file,result);
                }
            }
            Assert.That(frames.Count,Is.EqualTo(48));Assert.That(rows.Count,Is.EqualTo(2544));foreach(var hash in hashes.Properties())Assert.That(HashFile(Asset(hash.Name)),Is.EqualTo((string)hash.Value));result["complete"]=true;Save(file,result);if(before!=null){Compare(before,result,JObject.Parse(File.ReadAllText(Path.Combine(folder,"NativeBefore","Geometry.json"))));result["comparisonPassed"]=true;Save(file,result);}
        }
        [Test]
        public void RemainingOwnSlotRolesHaveStandardAxes()
        {
            string folder=Environment.GetEnvironmentVariable("ASTRAL_SINGLE_SLOT_QA");var scope=JObject.Parse(File.ReadAllText(Path.Combine(folder,"Scope.json")));var ids=scope["targets"].Select(x=>(string)x["id"]).ToArray();var source=AssetDatabase.LoadAssetAtPath<GameObject>(Slot);var own=source.GetComponentsInChildren<RectTransform>(true).Where(r=>(string)Raw(r)["guid"]==SlotGuid&&ids.Contains((string)Raw(r)["fileID"])).ToArray();Assert.That(own.Length,Is.EqualTo(53));var page=source.GetComponent<SingleSlotLayout>();var row=source.GetComponent<BindingMap>().Require<GameObject>("row").GetComponent<SlotRowLayout>();Assert.That(page,Is.Not.Null);Assert.That(row,Is.Not.Null);Assert.That(source.GetComponents<SingleSlotLayout>().Length,Is.EqualTo(1));Assert.That(row.GetComponents<SlotRowLayout>().Length,Is.EqualTo(1));Assert.That(page.OwnedRects.Count(),Is.EqualTo(49));Assert.That(row.OwnedRects.Count(),Is.EqualTo(4));Assert.That(page.OwnedRects.Intersect(row.OwnedRects),Is.Empty);Assert.That(page.OwnedRects.Concat(row.OwnedRects),Is.EquivalentTo(own));foreach(var layout in new LayoutGroup[]{page,row}){layout.CalculateLayoutInputHorizontal();layout.CalculateLayoutInputVertical();Assert.That(new[]{layout.minWidth,layout.preferredWidth,layout.flexibleWidth,layout.minHeight,layout.preferredHeight,layout.flexibleHeight},Is.All.EqualTo(0));}Assert.That(row.GetComponent<LayoutElement>().preferredHeight,Is.EqualTo(150f));Assert.That(own.Where(r=>!Axis(r.anchorMin.x,r.anchorMax.x)||!Axis(r.anchorMin.y,r.anchorMax.y)).Select(r=>r.name).ToArray(),Is.Empty);
        }
        const string OriginalSlotSha="4ea68bf4149f3cb0d47b606dc30613faa938e7cf85687abb1b86535942e4f28e",CandidateSlotSha="e5cf067f783476559fea2ff9eb9a0af85361feac86af2f246d8d1498fd32e3f6";
        static string Context(JToken value)=>(int)value["width"]+"/"+(int)value["height"]+"/"+(string)value["context"]+"/"+(string)value["state"];
        static string SizeContext(JToken value)=>(int)value["width"]+"/"+(int)value["height"]+"/"+(string)value["context"];
        static string ParentPath(string path)=>path.Substring(0,path.LastIndexOf('/'));
        static System.Collections.Generic.Dictionary<string,JToken> Index(JArray nodes)=>nodes.ToDictionary(node=>(string)node["instancePath"],node=>(JToken)node);
        static bool NativeKind(JToken rect,out float height,out string controller)
        {
            string guid=(string)rect["identity"]["guid"],id=(string)rect["identity"]["fileID"];
            if(guid=="71327706d39b11d429430a2fbaec4aba"&&id=="4302309990139478217"){height=126;controller="7553397036157409337";return true;}
            if(guid=="fc3dae0edbad437d8f6855644e86ec78"&&id=="6896202649764892646"){height=45;controller="8615593469036352127";return true;}
            height=0;controller="";return false;
        }
        static JObject NativeInfo(AnchorRenderScope render,RectTransform rect,Transform root)
        {
            if(!NativeKind(Rect(render,rect),out float height,out string controller))return null;
            var parent=(RectTransform)rect.parent;var owner=parent.GetComponent<AuthoredHeightLayout>();Assert.That(owner,Is.Not.Null);Assert.That(parent.GetComponents<AuthoredHeightLayout>().Length,Is.EqualTo(1));Assert.That(typeof(AuthoredHeightLayout).GetField("content",I).GetValue(owner),Is.SameAs(rect));
            return new JObject{["controllerIdentity"]=Identity(owner),["authoredHeight"]=owner.AuthoredHeight,["enabled"]=owner.enabled,["contentPath"]=PathOf(rect,root),["parentPath"]=PathOf(parent,root),["contentRuntimeID"]=rect.GetInstanceID(),["parentRuntimeID"]=parent.GetInstanceID(),["contentParentRuntimeID"]=rect.parent.GetInstanceID(),["ownerRect"]=Rect(render,parent)};
        }
        static void NativeScale(JToken rect,JToken parent,float height,string label)
        {
            Assert.That((float)parent["size"]["y"],Is.GreaterThan(0));float scale=(float)parent["size"]["y"]/height;
            Assert.That((float)rect["scale"][0],Is.EqualTo(scale),label+"/actualParentHeightOverAuthored");Assert.That((float)rect["scale"][1],Is.EqualTo(scale),label+"/uniformY");Assert.That((float)rect["scale"][2],Is.EqualTo(1f),label+"/z");
        }
        static void NativeRect(JToken oldNode,JToken node,int viewportHeight,string label)
        {
            var a=oldNode["root"];var b=node["root"];Assert.That(NativeKind(a,out float authored,out string controller),Is.True);var proof=node["nativeHeightScale"];Assert.That(proof,Is.Not.Null);
            Assert.That((float)proof["authoredHeight"],Is.EqualTo(authored));Assert.That((bool)proof["enabled"],Is.True);Assert.That((string)proof["controllerIdentity"]["guid"],Is.EqualTo((string)b["identity"]["guid"]));Assert.That((string)proof["controllerIdentity"]["fileID"],Is.EqualTo(controller));Assert.That((string)proof["contentPath"],Is.EqualTo((string)node["instancePath"]));Assert.That((string)proof["parentPath"],Is.EqualTo(ParentPath((string)node["instancePath"])));Assert.That((int)proof["contentParentRuntimeID"],Is.EqualTo((int)proof["parentRuntimeID"]));Exact(proof["ownerRect"],node["parent"],label+"/actualOwnerRect");
            NativeScale(a,oldNode["parent"],authored,label+"/beforeNative");NativeScale(b,node["parent"],authored,label+"/afterNative");float units=viewportHeight/1080f;Vector2 Extent(JToken value)=>new Vector2((float)value["size"]["x"]*(float)value["scale"][0],(float)value["size"]["y"]*(float)value["scale"][1])*units;
            Assert.That(Vector2.Distance(Extent(a),Extent(b)),Is.LessThanOrEqualTo(.003f),label+"/nativeScaledSizePixels");EqualRect(a,b,label,true);
        }
        static void SameNode(JToken a,JToken b,string label,int viewportHeight,System.Collections.Generic.Dictionary<string,JToken> oldIndex=null,System.Collections.Generic.Dictionary<string,JToken> index=null)
        {
            foreach(string field in new[]{"identity","instancePath","active","style"})Exact(a[field],b[field],label+"/"+field);
            if(NativeKind(a["root"],out _,out _))NativeRect(a,b,viewportHeight,label+"/root");else EqualRect(a["root"],b["root"],label+"/root");
            if(NativeKind(a["parent"],out _,out _))
            {
                string path=ParentPath((string)a["instancePath"]);Assert.That(oldIndex!=null&&index!=null&&oldIndex.ContainsKey(path)&&index.ContainsKey(path),Is.True,label+"/actualParentInstancePath");var oldParent=oldIndex[path];var parent=index[path];Exact(oldParent["root"],a["parent"],label+"/oldParentLink");Exact(parent["root"],b["parent"],label+"/newParentLink");NativeRect(oldParent,parent,viewportHeight,label+"/parent");
            }
            else EqualRect(a["parent"],b["parent"],label+"/parent");
        }
        [TestCase(45f),TestCase(126f)]
        public void AuthoredScaleRequiresTheActualParentRatio(float authored)
        {
            var parent=new JObject{["size"]=new JObject{["y"]=authored*2}};var rect=new JObject{["scale"]=new JArray(2f,2f,1f)};NativeScale(rect,parent,authored,"valid");rect["scale"]=new JArray(2.00000024f,2.00000024f,1f);Assert.Throws<AssertionException>(()=>NativeScale(rect,parent,authored,"unrelatedOneUlp"));rect["scale"]=new JArray(2f,1.99999988f,1f);Assert.Throws<AssertionException>(()=>NativeScale(rect,parent,authored,"nonuniform"));rect["scale"]=new JArray(2f,2f,1.00000012f);Assert.Throws<AssertionException>(()=>NativeScale(rect,parent,authored,"wrongZ"));
        }
        static RectTransform TemplateSquare(BindingMap page)
        {
            var card=page.Require<GameObject>("row").GetComponent<BindingMap>().Require<BindingMap>("card");var square=(RectTransform)card.transform.parent;Assert.That(square.GetComponent<AspectRatioFitter>().aspectMode,Is.EqualTo(AspectRatioFitter.AspectMode.FitInParent));Assert.That(square.GetComponent<AspectRatioFitter>().aspectRatio,Is.EqualTo(1f));return square;
        }
        static JArray NativeTemplate(AnchorRenderScope render,BindingMap page)=>new JArray(TemplateSquare(page).GetComponentsInChildren<RectTransform>(true).Select(rect=>Node(render,rect,page.transform)));
        static void InitializePrototype(BindingMap page)
        {
            var row=(RectTransform)page.Require<GameObject>("row").transform;Assert.That(row.gameObject.activeSelf,Is.False);var square=TemplateSquare(page);var card=row.GetComponent<BindingMap>().Require<BindingMap>("card");Assert.That(card.transform.parent,Is.SameAs(square));var layout=card.GetComponent<EquipmentCardLayout>();Assert.That(layout,Is.Not.Null);var all=page.GetComponentsInChildren<RectTransform>(true);var flags=all.ToDictionary(rect=>rect,rect=>rect.gameObject.activeSelf);var outside=all.Where(rect=>!rect.IsChildOf(square)).ToDictionary(rect=>rect,NativeGuard);var squareGuard=NativeGuard(square);var size=row.rect.size;
            // The dormant ASRF keeps its original rectangle. Its public SetLayout methods are no-ops;
            // waking ancestors also wakes the sibling Scroll/VLG. Only the proven Card cache owners run.
            layout.SetLayoutHorizontal();layout.SetLayoutVertical();
            foreach(var owner in card.GetComponentsInChildren<PlayerAvatarLayout>(true)){owner.SetLayoutHorizontal();owner.SetLayoutVertical();}
            foreach(var owner in card.GetComponentsInChildren<OwnedBadgeLayout>(true)){owner.SetLayoutHorizontal();owner.SetLayoutVertical();}
            foreach(var owner in card.GetComponentsInChildren<AuthoredHeightLayout>(true)){owner.SetLayoutHorizontal();owner.SetLayoutVertical();}
            Assert.That(row.gameObject.activeSelf,Is.False);Assert.That(Vector2.Distance(row.rect.size,size),Is.LessThanOrEqualTo(.003f),"Native initialization must not turn the original prototype into a150-high row.");foreach(var rect in all)Assert.That(rect.gameObject.activeSelf,Is.EqualTo(flags[rect]));foreach(var pair in outside)Exact(pair.Value,NativeGuard(pair.Key),"NativeCardOnly/unchangedOutside");Exact(squareGuard,NativeGuard(square),"NativeCardOnly/dormantASRFUnchanged");
        }
        static JObject NativeGuard(RectTransform rect)=>new JObject{["size"]=new JArray(rect.rect.width,rect.rect.height),["min"]=new JArray(rect.anchorMin.x,rect.anchorMin.y),["max"]=new JArray(rect.anchorMax.x,rect.anchorMax.y),["delta"]=new JArray(rect.sizeDelta.x,rect.sizeDelta.y),["position"]=new JArray(rect.anchoredPosition3D.x,rect.anchoredPosition3D.y,rect.anchoredPosition3D.z),["pivot"]=new JArray(rect.pivot.x,rect.pivot.y),["scale"]=new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["rotation"]=new JArray(rect.localRotation.x,rect.localRotation.y,rect.localRotation.z,rect.localRotation.w),["activeSelf"]=rect.gameObject.activeSelf,["activeHierarchy"]=rect.gameObject.activeInHierarchy};
        static JArray LiveData(AnchorRenderScope render,Fixture fixture,string[] rowIds)
        {
            var page=fixture.Single;var list=page.Require<ScrollRect>("candidates");var live=new JArray();foreach(GameObject actual in fixture.LiveRows)
            {
                Assert.That(actual.activeSelf,Is.True);Assert.That(actual.transform.parent,Is.SameAs(list.content));MapSource(page.Require<GameObject>("row"),actual);var rect=(RectTransform)actual.transform;Assert.That(rect.rect.height,Is.EqualTo(150f).Within(.003f));var owned=actual.GetComponentsInChildren<RectTransform>(true).Where(r=>(string)Identity(r)["guid"]==SlotGuid&&rowIds.Contains((string)Identity(r)["fileID"])).ToArray();Assert.That(owned.Length,Is.EqualTo(5));
                live.Add(new JObject{["name"]=actual.name,["root"]=Rect(render,rect),["parent"]=Rect(render,list.content),["roles"]=new JArray(owned.Select(r=>Node(render,r,actual.transform))),["firstSharedBoundaries"]=live.Count==0?new JArray(actual.GetComponentsInChildren<RectTransform>(true).Where(r=>(string)Identity(r)["guid"]!=SlotGuid).Select(r=>Node(render,r,actual.transform))):(JToken)JValue.CreateNull()});
            }
            return live;
        }
        static void CompareLive(JArray a,JArray b,int height,string label,bool canonical)
        {
            Assert.That(b.Count,Is.EqualTo(a.Count));var oldLive=a.ToDictionary(x=>(string)x["name"]);Assert.That(b.Select(x=>(string)x["name"]),Is.EquivalentTo(oldLive.Keys));foreach(var live in b)
            {
                string rowLabel=label+"/"+(string)live["name"];var prior=oldLive[(string)live["name"]];EqualRect(prior["root"],live["root"],rowLabel+"/root");EqualRect(prior["parent"],live["parent"],rowLabel+"/parent");var x=(JArray)prior["roles"];var y=(JArray)live["roles"];Assert.That(y.Count,Is.EqualTo(5));for(int i=0;i<5;i++){SameNode(x[i],y[i],rowLabel+"/role"+i,height);if(canonical){var min=y[i]["root"]["anchorMin"];var max=y[i]["root"]["anchorMax"];Assert.That(Axis((float)min["x"],(float)max["x"])&&Axis((float)min["y"],(float)max["y"]),Is.True,rowLabel+"/nativeCanonical"+i);}}
                x=prior["firstSharedBoundaries"] as JArray;y=live["firstSharedBoundaries"] as JArray;if(x==null)Assert.That(y,Is.Null);else{Assert.That(y,Is.Not.Null);Assert.That(y.Count,Is.EqualTo(x.Count));var ax=Index(x);var by=Index(y);for(int i=0;i<x.Count;i++)SameNode(x[i],y[i],rowLabel+"/shared"+i,height,ax,by);}
            }
        }
        static IEnumerator CaptureNativeBefore(string folder,JObject scope)
        {
            Assert.That(HashFile(Asset(Slot)),Is.EqualTo(OriginalSlotSha),"NativeBefore requires unmodified original rawSlot, never the candidate.");string baseline=Path.Combine(folder,"Before","Geometry.json");Assert.That(HashFile(baseline),Is.EqualTo("f9021063950e25d7ef1a9a9992ab019be6ecf17b5d0bc46aa1b8f330e9763d88"));var original=JObject.Parse(File.ReadAllText(baseline));var oldFrames=((JArray)original["frames"]).ToDictionary(Context);var oldRows=((JArray)original["rows"]).ToLookup(Context);var ids=scope["targets"].Select(x=>(string)x["id"]).ToArray();var rowIds=scope["targets"].Where(x=>(string)x["category"]=="NativeVLayoutRowPrototypeAndRuntime").Select(x=>(string)x["id"]).ToArray();string file=Path.Combine(folder,"NativeBefore","Geometry.json");Assert.That(File.Exists(file),Is.False);Directory.CreateDirectory(Path.GetDirectoryName(file));var frames=new JArray();var result=new JObject{["complete"]=false,["sourceSlotSHA256"]=OriginalSlotSha,["originalNaturalSHA256"]=HashFile(baseline),["frames"]=frames,["boundary"]="Supplement only for original inactive template Card cache: public EquipmentCardLayout/PlayerAvatarLayout/OwnedBadgeLayout/AuthoredHeightLayout callbacks. No ancestor activation, no LayoutRebuilder or Canvas call in initializer, no Rect setters/config/product writes. Dormant Square ASRF unchanged; every outside Rect/active flag exact in-place. Source53, list/scroll and actual first8 factory rows strictly compare original naturalBefore."};Save(file,result);
            foreach(var size in Sizes)foreach(string context in Contexts)
            {
                using var render=new AnchorRenderScope(size);render.Camera.enabled=false;using var fixture=new Fixture(render.Root.transform,context=="StandaloneReboundPrototype");var page=fixture.Single;var list=page.Require<ScrollRect>("candidates");MapSource(AssetDatabase.LoadAssetAtPath<GameObject>(Slot),page.gameObject);fixture.Open();yield return Visible(page.Require<GameObject>("popup"));yield return Settle();var raw=NativeTemplate(render,page);InitializePrototype(page);yield return Settle();var initialized=NativeTemplate(render,page);var rawBy=Index(raw);var initializedBy=Index(initialized);Assert.That(initializedBy.Keys,Is.EquivalentTo(rawBy.Keys));var changes=new JArray();foreach(var item in initialized){var old=rawBy[(string)item["instancePath"]];foreach(string field in new[]{"identity","instancePath","active","style"})Exact(old[field],item[field],"initialization/"+field);float delta=0;for(int i=0;i<4;i++)delta=Mathf.Max(delta,Vector2.Distance(new Vector2((float)old["root"]["corners"][i]["x"],(float)old["root"]["corners"][i]["y"]),new Vector2((float)item["root"]["corners"][i]["x"],(float)item["root"]["corners"][i]["y"])));if(delta>0)changes.Add(new JObject{["instancePath"]=item["instancePath"].DeepClone(),["maxCornerChange"]=delta});}
                string popup=size.x+"/"+size.y+"/"+context+"/Popup";var oldPopup=oldFrames[popup];foreach(var item in new[]{("root",(RectTransform)page.transform),("actualParent",(RectTransform)page.transform.parent),("popup",(RectTransform)page.Require<GameObject>("popup").transform),("comparison",(RectTransform)page.Require<GameObject>("comparison").transform),("listViewport",list.viewport),("listContent",list.content)})EqualRect(oldPopup[item.Item1],Rect(render,item.Item2),popup+"/nativeInitPreservesNatural/"+item.Item1);var own=page.GetComponentsInChildren<RectTransform>(true).Where(rect=>!rect.IsChildOf(list.content)&&(string)Identity(rect)["guid"]==SlotGuid&&ids.Contains((string)Identity(rect)["fileID"])).ToDictionary(rect=>(string)Identity(rect)["fileID"]);Assert.That(own.Count,Is.EqualTo(53));foreach(var prior in oldRows[popup])SameNode(prior,Node(render,own[(string)prior["identity"]["fileID"]],page.transform),"original53AfterNativeInit",size.y);
                page.Require<GameButton>("change").onClick.Invoke();yield return Hidden(page.Require<GameObject>("popup"));yield return Visible(page.Require<GameObject>("comparison"));yield return Settle();var live=LiveData(render,fixture,rowIds);Assert.That(live.Count,Is.EqualTo(8));CompareLive((JArray)oldFrames[size.x+"/"+size.y+"/"+context+"/NoChoice"]["runtimeRows"],live,size.y,"firstActualFactoryAfterNativeInit",false);Assert.That(fixture.Network,Is.Zero);
                frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["context"]=context,["uninitialized"]=raw,["initialized"]=initialized,["initializationChanges"]=changes,["firstFactoryRows"]=live,["prototypeSize"]=Rect(render,(RectTransform)page.Require<GameObject>("row").transform),["requests"]=0});Save(file,result);
            }
            Assert.That(frames.Count,Is.EqualTo(8));Assert.That(HashFile(Asset(Slot)),Is.EqualTo(OriginalSlotSha));result["complete"]=true;Save(file,result);
        }
        static void Compare(JObject before,JObject after,JObject nativeBefore)
        {
            Assert.That((bool)nativeBefore["complete"],Is.True);Assert.That((string)nativeBefore["sourceSlotSHA256"],Is.EqualTo(OriginalSlotSha));Assert.That((string)nativeBefore["originalNaturalSHA256"],Is.EqualTo("f9021063950e25d7ef1a9a9992ab019be6ecf17b5d0bc46aa1b8f330e9763d88"));var nativeFrames=((JArray)nativeBefore["frames"]).ToDictionary(SizeContext);Assert.That(nativeFrames.Count,Is.EqualTo(8));var oldFrames=((JArray)before["frames"]).ToDictionary(Context);var frames=(JArray)after["frames"];Assert.That(frames.Count,Is.EqualTo(48));Assert.That(frames.Select(Context),Is.EquivalentTo(oldFrames.Keys));
            foreach(var frame in frames)
            {
                string label=Context(frame);var old=oldFrames[label];int height=(int)frame["height"];foreach(string field in new[]{"popupActive","comparisonActive","rowPreferredHeight","resourceDirectoryInactive","requests"})Exact(old[field],frame[field],label+"/"+field);foreach(string field in new[]{"root","actualParent","popup","comparison","listViewport","listContent"})EqualRect(old[field],frame[field],label+"/"+field);if(Mathf.Max((float)old["scrollableSpan"],(float)frame["scrollableSpan"])>.003f)Assert.That((float)frame["normalized"],Is.EqualTo((float)old["normalized"]).Within(.003f),label+"/scrollNormalized");
                var a=(JArray)old["outside53"];var b=(JArray)frame["outside53"];Assert.That(b.Count,Is.EqualTo(a.Count));var actual=Index(b);var native=Index((JArray)nativeFrames[SizeContext(frame)]["initialized"]);var newNative=Index((JArray)frame["nativePrototype"]);Assert.That(newNative.Keys,Is.EquivalentTo(native.Keys));Assert.That(native.Keys.All(actual.ContainsKey),Is.True);var geometry=new JArray(a.Select(node=>native.TryGetValue((string)node["instancePath"],out var initialized)?initialized:node));var reference=Index(geometry);
                for(int i=0;i<a.Count;i++){foreach(string field in new[]{"identity","instancePath","active","style"})Exact(a[i][field],b[i][field],label+"/originalOutside"+i+"/"+field);SameNode(geometry[i],b[i],label+"/outside"+i,height,reference,actual);}
                CompareLive((JArray)old["runtimeRows"],(JArray)frame["runtimeRows"],height,label+"/live",true);
            }
            string Key(JToken value)=>Context(value)+"/"+(string)value["identity"]["fileID"];var oldRows=((JArray)before["rows"]).ToDictionary(Key);var rows=(JArray)after["rows"];Assert.That(rows.Count,Is.EqualTo(2544));Assert.That(rows.Select(Key),Is.EquivalentTo(oldRows.Keys));foreach(var row in rows){string label=Key(row);SameNode(oldRows[label],row,label,(int)row["height"]);var min=row["root"]["anchorMin"];var max=row["root"]["anchorMax"];Assert.That(Axis((float)min["x"],(float)max["x"])&&Axis((float)min["y"],(float)max["y"]),Is.True,label+"/canonical");}
        }

        static void EqualRect(JToken a,JToken b,string label,bool nativeScale=false)
        {
            Exact(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");Assert.That(b["corners"].Count(),Is.EqualTo(4));for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);
            foreach(string key in new[]{"pivot","rotation"})Exact(a[key],b[key],label+"/"+key);if(!nativeScale)Exact(a["scale"],b["scale"],label+"/scale");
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
        sealed class Fixture:IDisposable
        {
            internal readonly BindingMap Single;internal readonly object Binder;internal int Network;readonly GameObject root;readonly BindingMap page;readonly BindingScope scope=new BindingScope(CancellationToken.None);readonly EquipmentInventoryApi api;long version;
            internal IList LiveRows=>(IList)Field(Field(Binder,"singleCards"),"instances");
            internal Fixture(Transform parent,bool standalone)
            {
                root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Hero),parent);foreach(Transform child in root.transform)child.gameObject.SetActive(false);root.SetActive(true);page=root.GetComponent<BindingMap>();var view=new HeroInventory();typeof(UIBaseView).GetMethod("Attach",I).Invoke(view,new object[]{root});typeof(HeroInventory).GetMethod("FitInventoryLayout",I).Invoke(view,new object[]{false});typeof(HeroInventory).GetMethod("FitEquipmentLayout",I).Invoke(view,null);var browser=page.Require<BindingMap>("gearBrowser");Single=browser.Require<BindingMap>("singleSlot");
                if(standalone){Single.gameObject.SetActive(false);var clone=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Slot),Single.transform.parent);clone.SetActive(false);Single=clone.GetComponent<BindingMap>();var field=typeof(BindingMap).GetField("entries",I);var entries=(Array)field.GetValue(browser);int count=0;for(int i=0;i<entries.Length;i++){var entry=entries.GetValue(i);if((string)entry.GetType().GetField("key").GetValue(entry)!="singleSlot")continue;entry.GetType().GetField("component").SetValue(entry,Single);entries.SetValue(entry,i);count++;}Assert.That(count,Is.EqualTo(1));browser.Validate();}
                api=new EquipmentInventoryApi(new Uri("http://127.0.0.1:1/"),_=>{Network++;throw new InvalidOperationException("No network in SingleSlot node fixture.");},scope.Token);var portrait=AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath("9202a49f69995d947b4cd2718f213774"));Assert.That(portrait,Is.Not.Null);var hero=new HeroInventoryItem{instanceId="SlotHero",templateId="c1001",level=50,stars=5};var labels=Activator.CreateInstance(typeof(ThumbnailRefCapture).GetNestedType("Labels",BindingFlags.NonPublic),true);
                Binder=Activator.CreateInstance(Gear,I,null,new object[]{page,labels,api,(Func<CancellationToken,Task<EquipmentInventorySnapshot>>)(_=>throw new InvalidOperationException("No implicit fetch in SingleSlot fixture.")),(Func<HeroInventoryItem[]>)(()=>new[]{hero}),(Func<HeroInventoryItem>)(()=>hero),(Func<string,string>)(_=>"拉斯"),(Func<HeroInventoryItem,BattleStats>)(_=>new BattleStats(100,1000,100,100)),(Func<string,(int attack,int health)>)(_ =>(0,0)),(Action<Image,string>)((image,id)=>{image.sprite=id==null?null:portrait;image.enabled=image.sprite;}),(Action)(()=>{}),null,null},null);Call("Bind",scope);Assert.That(((UIBaseView)Field(Binder,"singleView")).Root,Is.SameAs(Single.gameObject));Load(false);foreach(var button in root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;
            }
            internal void Load(bool empty)
            {
                var items=empty?Array.Empty<EquipmentInventoryItem>():new[]{Item("SlotWorn",3,"SlotHero")}.Concat(Enumerable.Range(0,8).Select(i=>Item("SlotFree"+i,i==0?15:i,null))).ToArray();var snapshot=new EquipmentInventorySnapshot{version=++version,capacity=500,used=items.Length,items=items,materials=new EquipmentEnhancementBalances()};((Task)Call("LoadAsync",snapshot,scope.Token)).GetAwaiter().GetResult();
            }
            internal void Open(){var button=page.Require<GameButton>("gearOpen_boots");for(var node=button.transform;node;node=node.parent){node.gameObject.SetActive(true);if(node==root.transform)break;}Assert.That(button.isActiveAndEnabled&&button.IsInteractable(),Is.True);button.onClick.Invoke();Assert.That(Single.gameObject.activeInHierarchy,Is.True);}
            internal void Choose(string id){var row=LiveRows.Cast<GameObject>().Single(go=>go.name==NodeLabel.Format(id));Assert.That(row.activeInHierarchy,Is.True);row.GetComponent<BindingMap>().Require<GameButton>("select").onClick.Invoke();}
            object Call(string name,params object[] args)=>Gear.GetMethod(name,I).Invoke(Binder,args);
            public void Dispose(){scope.Dispose();api.Dispose();if(root)Object.DestroyImmediate(root);}
        }
        static EquipmentInventoryItem Item(string id,int level,string hero)=>(EquipmentInventoryItem)typeof(ThumbnailRefCapture).GetMethod("Item",S).Invoke(null,new object[]{id,level,hero});
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static void MapSource(GameObject source,GameObject actual)=>Up.GetMethod("MapSource",S).Invoke(null,new object[]{source,actual});
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static JObject Raw(Object value)=>(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{value});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static JObject Style(RectTransform rect){var v=(JObject)typeof(ArtifactDetailProbe).GetMethod("Style",S).Invoke(null,new object[]{rect});if(rect.TryGetComponent<GameText>(out var text))v["text"]=text.text;return v;}
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)=>new JObject{["identity"]=Identity(rect),["instancePath"]=PathOf(rect,root),["active"]=rect.gameObject.activeInHierarchy,["root"]=Rect(render,rect),["parent"]=Rect(render,(RectTransform)rect.parent),["style"]=Style(rect),["nativeHeightScale"]=NativeInfo(render,rect,root)};
        static string PathOf(Transform node,Transform root)=>node==root?"":PathOf(node.parent,root)+"/"+node.name+"["+node.GetSiblingIndex()+"]";
        static bool Axis(float a,float b)=>a==b&&(a==0||a==.5f||a==1)||a==0&&b==1;
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static IEnumerator Visible(GameObject root){float until=Time.realtimeSinceStartup+5;while(Time.realtimeSinceStartup<until){var group=root.GetComponent<CanvasGroup>();if(root.activeInHierarchy&&(!group||group.alpha>=.99999f)&&Vector3.Distance(root.transform.localScale,Vector3.one)<.00001f)yield break;yield return null;}Assert.Fail("Actual SingleSlot window did not become visible: "+root.name);}
        static IEnumerator Hidden(GameObject root){float until=Time.realtimeSinceStartup+5;while(root.activeSelf&&Time.realtimeSinceStartup<until)yield return null;Assert.That(root.activeSelf,Is.False);}
        static string Asset(string path)=>Path.Combine(Application.dataPath,"..",path);
        static string HashFile(string path){using var sha=SHA256.Create();using var stream=File.OpenRead(path);return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
        static void Save(string file,JObject result)=>File.WriteAllText(file,result.ToString());
    }
}
#endif
