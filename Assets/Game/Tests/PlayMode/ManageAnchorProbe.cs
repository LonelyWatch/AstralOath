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
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class ManageAnchorProbe
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080),new Vector2Int(2464,1200),
            new Vector2Int(3440,1440),new Vector2Int(1280,1080) };
        sealed class Node
        {
            internal string Id,Path; internal bool Nonstandard;
            internal JObject Identity; internal JArray Bindings;
        }
        sealed class Selection
        {
            internal readonly List<Node> Nodes = new List<Node>();
            internal readonly JArray Excluded = new JArray();
            internal readonly JArray BoundRuntime = new JArray();
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator OwnFixedManagementNodesHaveStablePositiveParentsAtFourRatios()
        {
            Assert.That(Application.isPlaying, Is.True);
            string output = Environment.GetEnvironmentVariable("ASTRAL_MANAGE_QA"); Assert.That(output, Is.Not.Null.And.Not.Empty);
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Page); Assert.That(source, Is.Not.Null);
            string guid = AssetDatabase.AssetPathToGUID(Page);
            var browser = source.GetComponent<BindingMap>().Require<BindingMap>("gearBrowser");
            var composition = browser.Require<RectTransform>("manageComposition");
            var selection = Select(source,composition,browser,guid);
            Assert.That(selection.Nodes.Count, Is.GreaterThan(0),"Never broaden the scope to meet an arbitrary target count.");
            bool converted = selection.Nodes.All(node => !node.Nonstandard);
            string phase = converted ? "After" : "Before", file = Path.Combine(output,phase,"Geometry.json");
            Assert.That(File.Exists(file), Is.False,"Never overwrite genuine Before or an existing After."); Directory.CreateDirectory(Path.GetDirectoryName(file));
            VerifyStyles(output,guid);
            var result = new JObject { ["complete"] = false,["phase"] = phase,["sourceGuid"] = guid,["sourceSha256"] = Hash(Page),["sourceMetaSha256"] = Hash(Page+".meta"),
                ["containerIdentity"] = Identity(composition),["selectedCount"] = selection.Nodes.Count,["nonstandardCount"] = selection.Nodes.Count(n => n.Nonstandard),
                ["selected"] = new JArray(selection.Nodes.Select(n => new JObject { ["path"] = n.Path,["identity"] = n.Identity,["nonstandard"] = n.Nonstandard,["bindings"] = n.Bindings })),
                ["excluded"] = selection.Excluded,["runtimeBindingExclusions"] = selection.BoundRuntime,["frames"] = new JArray(),["entries"] = new JArray(),
                ["method"] = "Complete original HeroInventory View and actual FitEquipmentLayout. manageComposition is the explicit2217.6x1080 reference boundary; only its own original HeroInventory RectTransform descendants qualify. All nested prefab branches, native/custom layout drivers and descendants, scroll/input/raw images, GameButton.pressedContent, explicit business Rect bindings, resource-only sprite pools are excluded by actual components/bindings/identity, not leaf names.",
                ["limits"] = "Only this management scope: no Binder/API, account, interactive/filter/pressed states, newfont/content, PNG/audio/raycast. Inactive conditional static geometry stays labelled inactive. The outer composition is runtime-owned and is never a conversion candidate. WholeHero SHA can change through a separately approved sibling scope; its raw union is verified by Root." };
            Save(file,result);
            var reference = new Dictionary<string,JObject>();
            foreach (var size in Sizes)
            {
                using var scope = new AnchorRenderScope(size); scope.Camera.enabled = false;
                var root = (GameObject)PrefabUtility.InstantiatePrefab(source,scope.Root.transform);
                try
                {
                    var view = new HeroInventory(); typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[] { root });
                    var map = root.GetComponent<BindingMap>(); var liveBrowser = map.Require<BindingMap>("gearBrowser");
                    var frame = liveBrowser.Require<RectTransform>("manageComposition"); Activate(frame,root.transform);
                    Canvas.ForceUpdateCanvases(); Call(view,"FitEquipmentLayout");
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform); yield return null; Canvas.ForceUpdateCanvases();
                    Call(view,"FitEquipmentLayout"); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform); yield return null; Canvas.ForceUpdateCanvases();
                    var liveSelection = Select(root,frame,liveBrowser,guid);
                    Assert.That(liveSelection.Nodes.Select(n => n.Id).OrderBy(id => id), Is.EqualTo(selection.Nodes.Select(n => n.Id).OrderBy(id => id)),"Selection must survive real View/layout instantiation.");
                    ((JArray)result["frames"]).Add(new JObject { ["width"] = size.x,["height"] = size.y,["bounds"] = Rect(scope,(RectTransform)liveBrowser.transform),
                        ["designFrame"] = Rect(scope,frame),["fitScale"] = frame.localScale.x }); Save(file,result);
                    Assert.That(frame.rect.width, Is.EqualTo(2217.6f).Within(.003f)); Assert.That(frame.rect.height, Is.EqualTo(1080).Within(.003f));
                    Assert.That(frame.localScale.x, Is.EqualTo(frame.localScale.y));
                    try
                    {
                        foreach (var node in selection.Nodes)
                        {
                            var rect = frame.Find(node.Path) as RectTransform; Assert.That(rect, Is.Not.Null,node.Path);
                            Assert.That(JToken.DeepEquals(Identity(rect),node.Identity), Is.True,node.Path+" original source identity");
                            var parent = rect.parent as RectTransform; Assert.That(parent, Is.Not.Null);
                            var entry = new JObject { ["fileID"] = node.Id,["path"] = node.Path,["width"] = size.x,["height"] = size.y,
                                ["root"] = Rect(scope,rect),["parent"] = Rect(scope,parent),["activeSelf"] = rect.gameObject.activeSelf,["activeInHierarchy"] = rect.gameObject.activeInHierarchy };
                            ((JArray)result["entries"]).Add(entry);
                            Assert.That(parent.rect.width, Is.GreaterThan(0),node.Path+" actual parent width"); Assert.That(parent.rect.height, Is.GreaterThan(0),node.Path+" actual parent height");
                            Assert.That(rect.rect.width, Is.GreaterThan(0),node.Path+" width"); Assert.That(rect.rect.height, Is.GreaterThan(0),node.Path+" height");
                            if (reference.TryGetValue(node.Id,out var first))
                                foreach (string owner in new[] { "root","parent" }) foreach (string axis in new[] { "x","y" })
                                    Assert.That(Mathf.Abs((float)entry[owner]["size"][axis]-(float)first[owner]["size"][axis]), Is.LessThanOrEqualTo(.003f),node.Path+" "+owner+" must have viewport-independent design dimensions");
                            else reference.Add(node.Id,entry);
                        }
                    }
                    finally { Save(file,result); }
                    Assert.That(root.GetComponentsInChildren<AudioSource>(true).All(audio => !audio.isPlaying), Is.True);
                }
                finally { Object.DestroyImmediate(root); }
            }
            Assert.That(((JArray)result["entries"]).Count, Is.EqualTo(selection.Nodes.Count*4));
            Assert.That(Hash(Page), Is.EqualTo((string)result["sourceSha256"])); Assert.That(Hash(Page+".meta"), Is.EqualTo((string)result["sourceMetaSha256"]));
            VerifyStyles(output,guid);
            if (converted) Compare(JObject.Parse(File.ReadAllText(Path.Combine(output,"Before","Geometry.json"))),result);
            result["positiveStableParents"] = true; result["complete"] = true; Save(file,result);
        }

        static void VerifyStyles(string output,string guid)
        {
            string path = Path.Combine(output,"BeforeStyles.json");
            Assert.That(File.Exists(path), Is.True,"Preserve the original scope's style supplement; never regenerate it from an After.");
            var expected = JObject.Parse(File.ReadAllText(path)); Assert.That((string)expected["sourceGuid"], Is.EqualTo(guid));
            var before = JObject.Parse(File.ReadAllText(Path.Combine(output,"Before","Geometry.json")));
            Assert.That((string)expected["sourceSha256"], Is.EqualTo((string)before["sourceSha256"]),"The supplement must be tied to the unchanged original Before.");
            string text = File.ReadAllText(Path.Combine(Application.dataPath,"..",Page));
            var starts = Regex.Matches(text,@"(?m)^--- !u!(\d+) &(-?\d+)( stripped)?\r?\n").Cast<Match>().ToArray();
            var docs = new Dictionary<string,string>();
            for (int i = 0; i < starts.Length; i++) docs.Add(starts[i].Groups[2].Value,text.Substring(starts[i].Index,(i+1 < starts.Length ? starts[i+1].Index : text.Length)-starts[i].Index));
            foreach (var property in ((JObject)expected["documents"]).Properties())
            {
                Assert.That(docs.ContainsKey(property.Name), Is.True,"Style/source component identity missing: "+property.Name);
                using var sha = SHA256.Create();
                string hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(docs[property.Name]))).Replace("-","").ToLowerInvariant();
                Assert.That(hash, Is.EqualTo((string)property.Value),"Original scope style/Map/GO raw changed: "+property.Name);
            }
        }

        static void Compare(JObject before,JObject after)
        {
            Assert.That((bool)before["complete"], Is.True);
            Assert.That(JToken.DeepEquals(before["containerIdentity"],after["containerIdentity"]), Is.True);
            var oldSelected = ((JArray)before["selected"]).ToDictionary(node => (string)node["identity"]["fileID"]);
            foreach (var node in (JArray)after["selected"])
            {
                string id = (string)node["identity"]["fileID"];
                Assert.That(oldSelected.ContainsKey(id), Is.True); Assert.That((string)node["path"], Is.EqualTo((string)oldSelected[id]["path"]));
                Assert.That(JToken.DeepEquals(node["identity"],oldSelected[id]["identity"]), Is.True);
                Assert.That(JToken.DeepEquals(node["bindings"],oldSelected[id]["bindings"]), Is.True,"Exact/ancestor binding targets changed: "+id);
            }
            Assert.That(((JArray)after["selected"]).Count, Is.EqualTo(oldSelected.Count));
            var old = ((JArray)before["entries"]).ToDictionary(Key);
            foreach (var entry in (JArray)after["entries"])
            {
                var previous = old[Key(entry)];
                foreach (string field in new[] { "root","parent" })
                {
                    Assert.That(JToken.DeepEquals(entry[field]["identity"],previous[field]["identity"]), Is.True);
                    for (int i = 0; i < 4; i++) Assert.That(Vector2.Distance(new Vector2((float)entry[field]["corners"][i]["x"],(float)entry[field]["corners"][i]["y"]),
                        new Vector2((float)previous[field]["corners"][i]["x"],(float)previous[field]["corners"][i]["y"])), Is.LessThanOrEqualTo(.003f),Key(entry)+"/"+field+"/"+i);
                    foreach (string axis in new[] { "x","y" }) Assert.That(entry[field]["pivot"][axis].Value<float>() == previous[field]["pivot"][axis].Value<float>(), Is.True);
                }
            }
            Assert.That(((JArray)after["entries"]).Count, Is.EqualTo(old.Count)); after["comparisonPassed"] = true; after["maxAllowedCornerDeltaPixels"] = .003f;
        }
        static string Key(JToken entry) => entry["fileID"]+"/"+entry["width"]+"x"+entry["height"];

        static Selection Select(GameObject page,RectTransform composition,BindingMap browser,string guid)
        {
            var selection = new Selection(); var blocked = new Dictionary<Transform,string>();
            void Block(Transform node,string reason) { if (node && !blocked.ContainsKey(node)) blocked.Add(node,reason); }
            foreach (var rect in composition.GetComponentsInChildren<RectTransform>(true))
            {
                foreach (var component in rect.GetComponents<Component>())
                {
                    if (component is ILayoutController) Block(rect,"LayoutController:"+component.GetType().Name);
                    else if (component is ScrollRect || component is Scrollbar || component is InputField || component is TMPro.TMP_InputField || component is RawImage)
                        Block(rect,"ScrollInputRaw:"+component.GetType().Name);
                    else if (component is MonoBehaviour && component.GetType().Assembly.GetName().Name.StartsWith("AstralOath",StringComparison.Ordinal) &&
                        !(component is BindingMap) && !(component is GameText) && !(component is GameButton)) Block(rect,"OtherProjectBehaviour:"+component.GetType().Name);
                }
                var text = rect.GetComponent<GameText>(); if (text && text.autoSizeTextContainer) Block(rect,"TMPAutoSizeTextContainer");
            }
            foreach (var button in page.GetComponentsInChildren<GameButton>(true))
            {
                var pressed = new SerializedObject(button).FindProperty("pressedContent").objectReferenceValue as RectTransform;
                if (!pressed || !pressed.IsChildOf(composition)) continue;
                Block(pressed,"RuntimeRect:GameButton.pressedContent"); selection.BoundRuntime.Add(new JObject { ["reason"] = "GameButton.pressedContent",["identity"] = Identity(pressed),["path"] = PathOf(pressed,composition) });
            }
            var arrow = browser.Require<Image>("manageQuoteDeltaArrow").rectTransform;
            Block(arrow,"RuntimeRect:manageQuoteDeltaArrow.localEulerAngles"); selection.BoundRuntime.Add(new JObject { ["reason"] = "EquipmentInventoryBinder.Management PaintManagementQuote rotation",["binding"] = "manageQuoteDeltaArrow",["identity"] = Identity(arrow),["insideComposition"] = arrow.IsChildOf(composition) });
            foreach (string key in new[] { "manageDetail_normal","manageDetail_good","manageDetail_rare","manageDetail_heroic","manageDetail_epic","manageFilterBlackArt","manageFilterWhiteArt","manageFilterAllArt" })
            {
                var target = browser.Require<Image>(key).transform;
                Assert.That(target.parent.gameObject.activeSelf, Is.False,"Resource-pool classification must follow the actual hidden bound source.");
                Block(target.parent,"BoundSpriteResourcePool:"+key);
            }
            var references = References(page);
            foreach (var rect in composition.GetComponentsInChildren<RectTransform>(true))
            {
                string reason = rect == composition ? "RuntimeDesignBoundary:HeroInventory.FitEquipmentLayout" : null;
                var identity = Identity(rect); string path = PathOf(rect,composition);
                for (Transform node = rect; reason == null && node; node = node.parent)
                {
                    if (node != composition && (string)Identity(node)["guid"] != guid) reason = "NestedOrNonPersistentSource";
                    if (blocked.TryGetValue(node,out string blockedReason)) reason = blockedReason;
                    if (node == composition) break;
                }
                if (reason != null)
                { selection.Excluded.Add(new JObject { ["path"] = path,["identity"] = identity,["reason"] = reason }); continue; }
                Assert.That((string)identity["guid"], Is.EqualTo(guid));
                var bindings = new JArray();
                if (references.TryGetValue(rect,out var direct)) foreach (var value in direct) bindings.Add(value.DeepClone());
                for (Transform parent = rect.parent; parent && bindings.Count == 0; parent = parent.parent)
                {
                    if (references.TryGetValue(parent,out var inherited)) foreach (var value in inherited)
                    { var data = (JObject)value.DeepClone(); data["relation"] = "NearestBoundAncestor"; bindings.Add(data); }
                    if (parent == composition) break;
                }
                selection.Nodes.Add(new Node { Id = (string)identity["fileID"],Path = path,Identity = identity,Nonstandard = !Semantic(rect),Bindings = bindings });
            }
            Assert.That(selection.Nodes.Select(n => n.Id).Distinct().Count(), Is.EqualTo(selection.Nodes.Count));
            return selection;
        }

        static Dictionary<Transform,List<JObject>> References(GameObject root)
        {
            var result = new Dictionary<Transform,List<JObject>>();
            foreach (var map in root.GetComponentsInChildren<BindingMap>(true))
            {
                var entries = new SerializedObject(map).FindProperty("entries");
                for (int i = 0; i < entries.arraySize; i++)
                {
                    var entry = entries.GetArrayElementAtIndex(i); var target = entry.FindPropertyRelative("component").objectReferenceValue;
                    var transform = target is GameObject go ? go.transform : target is Component component ? component.transform : null;
                    if (!transform) continue;
                    if (!result.TryGetValue(transform,out var list)) result.Add(transform,list = new List<JObject>());
                    list.Add(new JObject { ["key"] = entry.FindPropertyRelative("key").stringValue,["mapIdentity"] = Identity(map),["targetIdentity"] = Identity(target),["relation"] = "ExactTargetTransform" });
                }
            }
            return result;
        }
        static JObject Identity(UnityEngine.Object value)
        {
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original ? original : value,out string guid,out long id)) return new JObject { ["guid"] = "",["fileID"] = "" };
            return new JObject { ["guid"] = guid,["fileID"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }
        static string PathOf(Transform node,Transform root)
        {
            if (node == root) return ""; var names = new List<string>();
            while (node && node != root) { names.Add(node.name); node = node.parent; }
            names.Reverse(); return string.Join("/",names);
        }
        static bool Semantic(RectTransform rect) => new[] { rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y }.All(v => v == 0 || v == .5f || v == 1);
        static void Activate(Transform node,Transform root) { while (node) { node.gameObject.SetActive(true); if (node == root) break; node = node.parent; } }
        static void Call(object target,string name) => target.GetType().GetMethod(name,Hidden).Invoke(target,null);
        static JObject V(Vector2 value) => new JObject { ["x"] = value.x,["y"] = value.y };
        static JObject Rect(AnchorRenderScope scope,RectTransform rect) => new JObject { ["identity"] = Identity(rect),["size"] = V(rect.rect.size),["anchorMin"] = V(rect.anchorMin),["anchorMax"] = V(rect.anchorMax),
            ["sizeDelta"] = V(rect.sizeDelta),["pivot"] = V(rect.pivot),["scale"] = new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["corners"] = new JArray(scope.Corners(rect).Select(V)) };
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath,"..",path)))).Replace("-","").ToLowerInvariant(); }
        static void Save(string path,JObject data) => File.WriteAllText(path,data.ToString());
    }
}
#endif
