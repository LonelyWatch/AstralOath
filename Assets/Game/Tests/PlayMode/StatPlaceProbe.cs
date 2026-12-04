#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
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
    public sealed class StatPlaceProbe
    {
        const string Hero="Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab",Slot="Assets/Game/Modules/Home/Res/Prefab/SingleSlotEquipment.prefab",Guid="547ecd903ec91a2449df984a4a9a2df0",RootId="5788893609276490397";
        const string ScopeSha="477d74b808f86f88df696613267864b2894f97dd9dbfb7fdd31433ec1e85344a",ReuseSha="7731c57b09528e9d4dc3c404d88857ff8cf5eb9fcb013de36581599ba37316c5";
        const BindingFlags I=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public,S=BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
        static readonly Type Up=typeof(ArtifactUpProbe),Tail=typeof(TowerTailProbe),Ft=typeof(SingleSlotProbe).GetNestedType("Fixture",BindingFlags.NonPublic);
        static bool After=>Environment.GetEnvironmentVariable("ASTRAL_STAT_PLACE_PHASE")=="After";
        static string Folder=>Environment.GetEnvironmentVariable("ASTRAL_STAT_PLACE_QA");
        static JObject Scope(){Assert.That(Path.IsPathRooted(Folder),Is.True);Assert.That(Hash(Path.Combine(Folder,"Scope.json")),Is.EqualTo(ScopeSha));return Read(Path.Combine(Folder,"Scope.json"));}
        [Test]
        public void All24StatConsumerRootsHaveStandardSavedAxes()
        {
            var scope=Scope();Assert.That(scope["targets"].Count(),Is.EqualTo(24));var failures=new List<string>();
            foreach(var target in scope["targets"]){var rect=Source(target);if(!Axis(rect.anchorMin.x,rect.anchorMax.x)||!Axis(rect.anchorMin.y,rect.anchorMax.y))failures.Add((string)target["nodePath"]);}
            Assert.That(failures,Is.Empty,"Only24 foreignStat roots; adoptedinnerRow and layout-driven substats are excluded.");
        }
        [UnityTest,Timeout(240000)]
        public IEnumerator RealManagerBagAndReusedSlotMeasureAll24Placements()
        {
            var scope=Scope();Pin(scope);string file=Path.Combine(Folder,After?"After":"Before","Geometry.json");Assert.That(File.Exists(file),Is.False,"Preserve all existing/partial Before data.");Directory.CreateDirectory(Path.GetDirectoryName(file));
            var reusedFile=Path.Combine(Folder,"ReusedSlot.json");Assert.That(Hash(reusedFile),Is.EqualTo(ReuseSha));var reused=Read(reusedFile);Assert.That((bool)reused["complete"],Is.True);Assert.That(Hash((string)reused["originalFile"]),Is.EqualTo((string)reused["originalSHA256"]));Assert.That(reused["rows"].Count(),Is.EqualTo(144));
            var frames=new JArray();var rows=new JArray();var assets=new[]{Hero,Slot,(string)scope["source"]};var hashes=JObject.FromObject(assets.SelectMany(path=>new[]{path,path+".meta"}).ToDictionary(path=>path,Hash));
            var result=new JObject{["complete"]=false,["scopeSHA256"]=ScopeSha,["reusedSHA256"]=ReuseSha,["sourceHashes"]=hashes,["frames"]=frames,["rows"]=rows,["reusedSlot"]=reused,["method"]="Actual existingSingleSlot fixture supplies fullHero UIView+EquipmentInventoryBinder with readonlyboots snapshot, smallc1001portrait, realManage button/filter/candidate/reset and bag Show/empty/restore. FouractualCanvas ratios. Only18 newHero consumer roots; exact6effectiveSingleSlot placements reuse original48frames144root/576node actualBefore. No HomeHeroArt/metadata projection/PNG/audio/mesh/network/equip/unequip/claim.",["limits"]="SourceGUID/rootUID + full consumer path + exact BindingMap/source-object provenance, never repeatedoriginUID alone. HiddenCurrent/Preview/Candidate observations remain labelled. Parent sizes measured, never inferred from detachedsource0. OldStat inner profiles/ColumnGap/fonts/Map/LE and all native row/scroll controls remain boundaries."};Save(file,result);
            foreach(var ratio in scope["ratios"])
            {
                var size=new Vector2Int((int)ratio[0],(int)ratio[1]);using var render=new AnchorRenderScope(size);render.Camera.enabled=false;((IDictionary)Up.GetField("Sources",S).GetValue(null)).Clear();var fixture=(IDisposable)Activator.CreateInstance(Ft,I,null,new object[]{render.Root.transform,false},null);
                try
                {
                    var root=(GameObject)Field(fixture,"root");var page=(BindingMap)Field(fixture,"page");var gear=Field(fixture,"Binder");var browser=page.Require<BindingMap>("gearBrowser");Up.GetMethod("MapSource",S).Invoke(null,new object[]{Load(Hero),root});Silent(root);
                    var selected=scope["targets"].Where(t=>!(bool)t["reusedSlot"]).ToArray();Assert.That(selected.Length,Is.EqualTo(18));var actual=selected.ToDictionary(t=>(string)t["key"],t=>browser.Require<BindingMap>((string)t["binding"]));
                    foreach(var target in selected)
                    {
                        var rect=(RectTransform)actual[(string)target["key"]].transform;var source=Source(target);var origins=(IDictionary)Up.GetField("Sources",S).GetValue(null);Assert.That(origins.Contains(rect.GetInstanceID()),Is.True);Assert.That(origins[rect.GetInstanceID()],Is.SameAs(source),(string)target["binding"]+"/exactFullPathBindingSource");Assert.That(rect,Is.SameAs(root.transform.Find(((string)target["nodePath"]).Substring(root.name.Length+1))));
                    }
                    var manage=page.Require<GameButton>("gearManage");Activate(manage.transform,root.transform);Assert.That(manage.isActiveAndEnabled&&manage.IsInteractable(),Is.True);manage.onClick.Invoke();yield return Settle();Assert.That((bool)Field(gear,"picker"),Is.True);Assert.That(browser.Require<GameObject>("pickerSurface").activeInHierarchy,Is.True);Record("ManagerNoChoice",false);
                    var filter=browser.Require<GameButton>("manageCurrentSelect_boots");Assert.That(filter.isActiveAndEnabled&&filter.IsInteractable(),Is.True);filter.onClick.Invoke();yield return Settle();Record("ManagerBootFilter",false);
                    var cards=(IDictionary)Field(gear,"itemCards");Assert.That(cards.Contains("SlotFree0"),Is.True);var card=(EquipmentItemCardBinder)cards["SlotFree0"];Assert.That(card.Select.isActiveAndEnabled&&card.Select.IsInteractable(),Is.True);card.Select.onClick.Invoke();yield return Settle();Assert.That(((EquipmentInventoryItem)Field(gear,"selected")).instanceId,Is.EqualTo("SlotFree0"));Assert.That(browser.Require<BindingMap>("manageItemStat0").gameObject.activeInHierarchy,Is.True);Record("ManagerCandidate",false);
                    var reset=browser.Require<GameButton>("manageReset");Assert.That(reset.isActiveAndEnabled&&reset.IsInteractable(),Is.True);reset.onClick.Invoke();yield return Settle();Assert.That(Field(gear,"selected"),Is.Null);Record("ManagerReset",false);
                    Call(gear,"Show",false,null);yield return Settle();Assert.That(browser.Require<BindingMap>("bagPane").gameObject.activeInHierarchy,Is.True);Record("BagSelected",true);
                    Call(fixture,"Load",true);Call(gear,"Show",false,null);yield return Settle();Assert.That(Field(gear,"selected"),Is.Null);Record("BagEmpty",true);
                    Call(fixture,"Load",false);Call(gear,"Show",false,null);yield return Settle();Assert.That(Field(gear,"selected"),Is.Not.Null);Record("BagRestored",true);
                    Save(file,result);
                    void Record(string state,bool bag)
                    {
                        Assert.That((int)Field(fixture,"Network"),Is.Zero);var roles=selected.Where(t=>((string)t["family"]=="Bag")==bag).ToArray();Assert.That(roles.Length,Is.EqualTo(bag?1:17));var list=bag?browser.Require<BindingMap>("bagPane").Require<ScrollRect>("items"):browser.Require<ScrollRect>("items");
                        frames.Add(new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["root"]=Rect(render,(RectTransform)root.transform),["composition"]=Rect(render,browser.Require<RectTransform>("manageComposition")),["browser"]=Rect(render,(RectTransform)browser.transform),["viewport"]=Rect(render,list.viewport),["content"]=Rect(render,list.content),["rows"]=roles.Length,["requests"]=(int)Field(fixture,"Network")});
                        foreach(var target in roles)
                        {
                            var map=actual[(string)target["key"]];var rect=(RectTransform)map.transform;var parent=(RectTransform)rect.parent;Assert.That(parent.rect.width,Is.GreaterThan(0),(string)target["binding"]+"/actualParentX");Assert.That(parent.rect.height,Is.GreaterThan(0),(string)target["binding"]+"/actualParentY");var identity=Identity(rect);Assert.That((string)identity["guid"],Is.EqualTo(Guid));Assert.That((string)identity["fileID"],Is.EqualTo(RootId));
                            rows.Add(new JObject{["width"]=size.x,["height"]=size.y,["state"]=state,["placement"]=(string)target["asset"]+":"+(string)target["key"],["family"]=target["family"].DeepClone(),["binding"]=target["binding"].DeepClone(),["node"]=Node(render,rect,root.transform),["nodes"]=new JArray(rect.GetComponentsInChildren<RectTransform>(true).Select(child=>Node(render,child,root.transform))),["rootLayoutDrivers"]=new JArray(rect.GetComponents<Component>().Where(c=>c is ILayoutController).Select(c=>c.GetType().FullName)),["parentLayoutDrivers"]=new JArray(parent.GetComponents<Component>().Where(c=>c is ILayoutController).Select(c=>c.GetType().FullName))});
                        }
                        Save(file,result);
                    }
                }
                finally{fixture.Dispose();}
            }
            Assert.That(frames.Count,Is.EqualTo(28));Assert.That(rows.Count,Is.EqualTo(284));Assert.That(rows.Select(r=>(string)r["placement"]).Concat(reused["rows"].Select(r=>(string)r["placement"])).Distinct().Count(),Is.EqualTo(24));Pin(scope);foreach(var hash in hashes.Properties())Assert.That(Hash(hash.Name),Is.EqualTo((string)hash.Value),hash.Name+"/noPersistentWrite");if(After){var slots=new JArray();yield return CaptureSlots(scope,slots);result["slotAfter"]=slots;}foreach(var finalHash in hashes.Properties())Assert.That(Hash(finalHash.Name),Is.EqualTo((string)finalHash.Value),"No persistentwrite throughallslotfactorycontexts");result["complete"]=true;Save(file,result);if(After){string original=Path.Combine(Folder,"Before","Geometry.json");Assert.That(Hash(original),Is.EqualTo("2c761f2ed438abb5f100aaa86989ab03a99aa257271f77d46cbf6b19d0fe9dba"));Compare(Read(original),Read(file));result["comparisonPassed"]=true;Save(file,result);}
        }
        static RectTransform Source(JToken target)
        {
            var source=Load((string)target["asset"]);var path=((string)target["nodePath"]).Substring(source.name.Length+1);var rect=source.transform.Find(path) as RectTransform;Assert.That(rect,Is.Not.Null,path);var id=(JObject)Up.GetMethod("RawIdentity",S).Invoke(null,new object[]{rect});Assert.That((string)id["guid"],Is.EqualTo(Guid));Assert.That((string)id["fileID"],Is.EqualTo(RootId));return rect;
        }
        static void Pin(JObject scope)
        {
            Assert.That(Hash((string)scope["source"]),Is.EqualTo((string)scope["sourceSHA256"]));Assert.That(Hash((string)scope["source"]+".meta"),Is.EqualTo((string)scope["sourceMetaSHA256"]));if(After){var contractFile=Path.Combine(Folder,"AfterContract.json");Assert.That(Hash(contractFile),Is.EqualTo("2b883b87547a1d4fa9ca2cdd73e260b1eb94d1e67bbefae6fbbedf70a9772342"));foreach(var asset in ((JObject)Read(contractFile)["direct21PFIOriginalOtherFields"]).Properties()){string current=File.ReadAllText(Asset(asset.Name)).Replace("\r\n","\n");foreach(var pin in ((JObject)asset.Value).Properties()){string doc=Regex.Match(current,@"(?ms)^--- !u!1001 &"+pin.Name+@"\n.*?(?=^---|\z)").Value;doc=Regex.Replace(doc,@"(?m)^    - target: \{fileID: 5788893609276490397, guid: 547ecd903ec91a2449df984a4a9a2df0, type: 3\}\n      propertyPath: m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta)\.[xy]\n      value:[^\n]*\n      objectReference:[^\n]*\n","");Assert.That(HashBytes(Encoding.UTF8.GetBytes(doc)),Is.EqualTo((string)pin.Value),asset.Name+"/"+pin.Name+"/allOtherPFIBytesExact");}}return;}foreach(var target in scope["targets"]){Source(target);string raw=File.ReadAllText(Asset((string)target["asset"])).Replace("\r\n","\n");foreach(var pin in ((JObject)target["instancePins"]).Properties()){var doc=Regex.Match(raw,@"(?ms)^--- !u!1001 &"+pin.Name+@"\n.*?(?=^---|\z)").Value;Assert.That(HashBytes(Encoding.UTF8.GetBytes(doc)),Is.EqualTo((string)pin.Value),(string)target["binding"]+"/exactExistingPFI");}}
        }
        static IEnumerator CaptureSlots(JObject scope,JArray output)
        {
            foreach(var ratio in scope["ratios"])foreach(bool standalone in new[]{false,true})
            {
                var size=new Vector2Int((int)ratio[0],(int)ratio[1]);using var render=new AnchorRenderScope(size);render.Camera.enabled=false;((IDictionary)Up.GetField("Sources",S).GetValue(null)).Clear();var fixture=(IDisposable)Activator.CreateInstance(Ft,I,null,new object[]{render.Root.transform,standalone},null);
                try
                {
                    var full=(GameObject)Field(fixture,"root");var page=(BindingMap)Field(fixture,"Single");var prototype=Load(standalone?Slot:Hero);Up.GetMethod("MapSource",S).Invoke(null,new object[]{prototype,standalone?page.gameObject:full});var candidates=scope["targets"].Where(t=>(bool)t["reusedSlot"]&&(string)t["asset"]==(standalone?Slot:Hero)).ToArray();Assert.That(candidates.Length,Is.EqualTo(3));Call(fixture,"Open");yield return (IEnumerator)Tail.GetMethod("Visible",S).Invoke(null,new object[]{page.Require<GameObject>("popup")});var list=page.Require<ScrollRect>("candidates");
                    foreach(string state in new[]{"Popup","NoChoice","Candidate","Scrolled","Empty","Reopened"})
                    {
                        if(state=="NoChoice"){page.Require<GameButton>("change").onClick.Invoke();yield return (IEnumerator)Tail.GetMethod("Hidden",S).Invoke(null,new object[]{page.Require<GameObject>("popup")});yield return (IEnumerator)Tail.GetMethod("Visible",S).Invoke(null,new object[]{page.Require<GameObject>("comparison")});}
                        if(state=="Candidate")Call(fixture,"Choose","SlotFree0");
                        if(state=="Scrolled"){list.StopMovement();list.verticalNormalizedPosition=0;list.onValueChanged.Invoke(list.normalizedPosition);}
                        if(state=="Empty"){page.Require<GameButton>("back").onClick.Invoke();Call(fixture,"Load",true);Call(fixture,"Open");yield return (IEnumerator)Tail.GetMethod("Hidden",S).Invoke(null,new object[]{page.Require<GameObject>("popup")});yield return (IEnumerator)Tail.GetMethod("Visible",S).Invoke(null,new object[]{page.Require<GameObject>("comparison")});}
                        if(state=="Reopened"){page.Require<GameButton>("back").onClick.Invoke();Call(fixture,"Load",false);Call(fixture,"Open");yield return (IEnumerator)Tail.GetMethod("Visible",S).Invoke(null,new object[]{page.Require<GameObject>("popup")});page.Require<GameButton>("change").onClick.Invoke();yield return (IEnumerator)Tail.GetMethod("Hidden",S).Invoke(null,new object[]{page.Require<GameObject>("popup")});yield return (IEnumerator)Tail.GetMethod("Visible",S).Invoke(null,new object[]{page.Require<GameObject>("comparison")});}
                        yield return Settle();foreach(var target in candidates)
                        {
                            var pieces=((string)target["binding"]).Split('.');var rect=(RectTransform)page.Require<BindingMap>(pieces[0]).Require<BindingMap>(pieces[1]).transform;Assert.That(((IDictionary)Up.GetField("Sources",S).GetValue(null))[rect.GetInstanceID()],Is.SameAs(Source(target)),"Exactactualslotconsumer, notoriginUID Single.");var nodes=rect.GetComponentsInChildren<RectTransform>(true);Assert.That(nodes.Length,Is.EqualTo(4));output.Add(new JObject{["width"]=size.x,["height"]=size.y,["context"]=standalone?"StandaloneReboundPrototype":"HeroNestedNatural",["state"]=state,["placement"]=(string)target["asset"]+":"+(string)target["key"],["binding"]=target["binding"].DeepClone(),["node"]=LegacyNode(render,rect,page.transform),["nodes"]=new JArray(nodes.Select(n=>LegacyNode(render,n,page.transform)))});
                        }
                        Assert.That((int)Field(fixture,"Network"),Is.Zero);
                    }
                }
                finally{fixture.Dispose();}
            }
            Assert.That(output.Count,Is.EqualTo(144));
        }
        static JObject LegacyNode(AnchorRenderScope render,RectTransform rect,Transform root)
        {
            var node=(JObject)typeof(SingleSlotProbe).GetMethod("Node",S).Invoke(null,new object[]{render,rect,root});var added=node["nativeHeightScale"];Assert.That(added==null||added.Type==JTokenType.Null,Is.True,"Stat subtree contains no nativeheight owner; do not drop a realproof.");node.Remove("nativeHeightScale");return node;
        }
        static void Exact(JToken a,JToken b,string label)
        {
            if(a is JObject obj){Assert.That(b is JObject,Is.True,label);Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);foreach(var p in obj.Properties())Exact(p.Value,b[p.Name],label+"/"+p.Name);}else if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),label);for(int i=0;i<array.Count;i++)Exact(array[i],b[i],label+"/"+i);}else if(a.Type==JTokenType.Float||a.Type==JTokenType.Integer)Assert.That(b.Value<float>(),Is.EqualTo(a.Value<float>()),label);else Assert.That(JToken.DeepEquals(a,b),Is.True,label);
        }
        static void Geometry(JToken a,JToken b,string label)
        {
            if(a is JObject obj){if(obj["corners"]!=null&&obj["identity"]!=null&&obj["size"]!=null){Exact(a["identity"],b["identity"],label+"/identity");Point(a["size"],b["size"],label+"/size");Assert.That(b["corners"].Count(),Is.EqualTo(4));for(int i=0;i<4;i++)Point(a["corners"][i],b["corners"][i],label+"/corner"+i);foreach(string field in new[]{"pivot","scale","rotation"})Exact(a[field],b[field],label+"/"+field);return;}Assert.That(((JObject)b).Properties().Select(p=>p.Name),Is.EquivalentTo(obj.Properties().Select(p=>p.Name)),label);foreach(var p in obj.Properties())Geometry(p.Value,b[p.Name],label+"/"+p.Name);}else if(a is JArray array){Assert.That(b.Count(),Is.EqualTo(array.Count),label);for(int i=0;i<array.Count;i++)Geometry(array[i],b[i],label+"/"+i);}else Exact(a,b,label);
        }
        static void Point(JToken a,JToken b,string label)=>Assert.That(Vector2.Distance(new Vector2((float)a["x"],(float)a["y"]),new Vector2((float)b["x"],(float)b["y"])),Is.LessThanOrEqualTo(.003f),label);
        static void Compare(JObject before,JObject after)
        {
            Assert.That((bool)before["complete"]&&(bool)after["complete"],Is.True);Exact(before["scopeSHA256"],after["scopeSHA256"],"scope");Exact(before["reusedSHA256"],after["reusedSHA256"],"reuse");Exact(before["method"],after["method"],"method");Exact(before["limits"],after["limits"],"limits");Exact(before["reusedSlot"],after["reusedSlot"],"originalLegacyFileExact");Geometry(before["frames"],after["frames"],"frames");Geometry(before["rows"],after["rows"],"newHero18");var old=(JArray)before["reusedSlot"]["rows"];var current=(JArray)after["slotAfter"];string Key(JToken row)=>(int)row["width"]+"/"+(int)row["height"]+"/"+(string)row["context"]+"/"+(string)row["state"]+"/"+(string)row["placement"];var a=old.ToDictionary(Key);var b=current.ToDictionary(Key);Assert.That(a.Count,Is.EqualTo(144));Assert.That(b.Keys,Is.EquivalentTo(a.Keys));foreach(var p in a)Geometry(p.Value,b[p.Key],"legacySlot6/"+p.Key);
        }
        static bool Axis(float low,float high)=>low==high&&(low==0||low==.5f||low==1)||low==0&&high==1;
        static object Field(object value,string name)=>value.GetType().GetField(name,I).GetValue(value);
        static object Call(object value,string name,params object[] args)=>value.GetType().GetMethod(name,I).Invoke(value,args);
        static void Activate(Transform node,Transform root){var chain=new Stack<GameObject>();for(;node&&node!=root;node=node.parent)chain.Push(node.gameObject);foreach(var item in chain)item.SetActive(true);}
        static void Silent(GameObject root){foreach(var button in root.GetComponentsInChildren<GameButton>(true))button.FeedbackSound=GameUiFeedback.Sound.Silent;foreach(var audio in root.GetComponentsInChildren<AudioSource>(true)){audio.enabled=false;audio.playOnAwake=false;audio.Stop();audio.clip=null;}}
        static GameObject Load(string path)=>global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(path);
        static JObject Node(AnchorRenderScope render,RectTransform rect,Transform root)=>(JObject)Tail.GetMethod("Node",S).Invoke(null,new object[]{render,rect,root});
        static JObject Rect(AnchorRenderScope render,RectTransform rect)=>(JObject)Up.GetMethod("Rect",S).Invoke(null,new object[]{render,rect});
        static JObject Identity(Object value)=>(JObject)Up.GetMethod("Identity",S).Invoke(null,new object[]{value});
        static IEnumerator Settle(){Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();}
        static JObject Read(string path)=>JObject.Parse(File.ReadAllText(path));
        static string Asset(string path)=>Path.IsPathRooted(path)?path:Path.Combine(Application.dataPath,"..",path);
        static string Hash(string path)=>HashBytes(File.ReadAllBytes(Asset(path)));
        static string HashBytes(byte[] data){using var sha=SHA256.Create();return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
        static void Save(string path,JObject data)=>File.WriteAllText(path,data.ToString(Newtonsoft.Json.Formatting.None));
    }
}
#endif
