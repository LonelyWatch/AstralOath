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
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class AttendanceDayProbe
    {
        const string Folder = "Assets/Game/Modules/Home/Res/Prefab/";
        const string DayPath = Folder+"MerurinAttendanceDay.prefab";
        const string PagePath = Folder+"MerurinAttendance.prefab";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080),new Vector2Int(2464,1200),
            new Vector2Int(3440,1440),new Vector2Int(1280,1080) };

        [UnityTest, Timeout(180000)]
        public IEnumerator MeasureFiveRolesOnTheRealCalendarAndAnIndependentPrototype()
        {
            Assert.That(Application.isPlaying, Is.True);
            string output = Environment.GetEnvironmentVariable("ASTRAL_ATTEND_DAY_QA");
            Assert.That(output, Is.Not.Null.And.Not.Empty,"Set an explicit fresh D evidence directory.");
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(DayPath); var pageAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PagePath);
            Assert.That(source, Is.Not.Null); Assert.That(pageAsset, Is.Not.Null);
            string guid = AssetDatabase.AssetPathToGUID(DayPath);
            var definition = Roles(source.GetComponent<BindingMap>()).ToDictionary(pair => pair.Key,pair => Identity(pair.Value));
            Assert.That(definition.Count, Is.EqualTo(5));
            Assert.That(definition.Values.All(id => (string)id["guid"] == guid), Is.True);
            bool converted = Roles(source.GetComponent<BindingMap>()).Values.All(Semantic);
            string phase = converted ? "After" : "Before", file = Path.Combine(output,phase,"Geometry.json");
            Assert.That(File.Exists(file), Is.False,"Keep previous Before/After evidence; choose another output for a rerun.");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var hashes = new[] { DayPath,DayPath+".meta",PagePath,PagePath+".meta" }.ToDictionary(path => path,Hash);
            var result = new JObject { ["phase"] = phase,["complete"] = false,["entries"] = new JArray(),["frames"] = new JArray(),
                ["sourceGuid"] = guid,["sourceRoot"] = Identity((RectTransform)source.transform),["roles"] = JObject.FromObject(definition),
                ["sourceHashes"] = JObject.FromObject(hashes),
                ["method"] = "Actual MerurinAttendance View/BindingMap and all28 original source-linked day instances. FitInParent16:9 and the original860/1280 by691/720 paper are measured after real Canvas/layout updates. The independent prototype sits in a dedicated owner sized from that viewport's measured day1, never in a naked1920 source root.",
                ["boundary"] = "No Binder.Open/courier/claim effect/audio/server: Open writes sprite/text/active and event bindings, not day Rects. The claim effect is a separate animated state. Five roles only; the28 calendar outer roots remain pending. NoPNG/glyph/audio/raycast acceptance." };
            Save(file,result);
            foreach (var size in Sizes)
            {
                using var scope = new AnchorRenderScope(size);
                scope.Camera.enabled = false;
                var page = (GameObject)PrefabUtility.InstantiatePrefab(pageAsset,scope.Root.transform);
                try
                {
                    var view = new MerurinAttendance(); typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[] { page });
                    page.SetActive(true);
                    var map = page.GetComponent<BindingMap>(); var day1 = map.Require<BindingMap>("day1");
                    var paper = (RectTransform)day1.transform.parent; var composition = (RectTransform)paper.parent;
                    var fitter = composition.GetComponent<AspectRatioFitter>();
                    Assert.That(fitter, Is.Not.Null); Assert.That(fitter.enabled, Is.True);
                    Assert.That(fitter.aspectMode, Is.EqualTo(AspectRatioFitter.AspectMode.FitInParent));
                    Assert.That(fitter.aspectRatio, Is.EqualTo(16f/9f));
                    Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)page.transform);
                    yield return null; Canvas.ForceUpdateCanvases();
                    LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)page.transform); yield return null; Canvas.ForceUpdateCanvases();
                    var frame = new JObject { ["width"] = size.x,["height"] = size.y,["page"] = Rect(scope,(RectTransform)page.transform),
                        ["composition"] = Rect(scope,composition),["paper"] = Rect(scope,paper),["calendarCells"] = 28 };
                    ((JArray)result["frames"]).Add(frame); Save(file,result);
                    var window = ((RectTransform)page.transform).rect.size;
                    float fitWidth = Mathf.Min(window.x,window.y*16f/9f);
                    Assert.That(composition.rect.width, Is.EqualTo(fitWidth).Within(.003f));
                    Assert.That(composition.rect.height, Is.EqualTo(fitWidth*9f/16f).Within(.003f));
                    Assert.That(paper.rect.width, Is.EqualTo(composition.rect.width*860f/1280f).Within(.003f));
                    Assert.That(paper.rect.height, Is.EqualTo(composition.rect.height*691f/720f).Within(.003f));
                    var distinct = new HashSet<BindingMap>();
                    for (int i = 1; i <= 28; i++)
                    {
                        var cell = map.Require<BindingMap>("day"+i); Assert.That(distinct.Add(cell), Is.True);
                        Assert.That(cell.transform.parent, Is.SameAs(paper));
                        Measure(result,scope,cell,"Day"+i,"ActualCalendarInstance",size,definition,guid);
                    }
                    // The source prototype has no design bounds by itself. Give it a declared isolated
                    // owner using a real measured cell size, independently of the page's root anchors.
                    var owner = AnchorRenderScope.Box(scope.Root.transform,"PrototypeOwner",((RectTransform)day1.transform).rect.size,Vector2.zero);
                    var prototype = (GameObject)PrefabUtility.InstantiatePrefab(source,owner);
                    var prototypeView = new MerurinAttendanceDay(); typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(prototypeView,new object[] { prototype });
                    Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate(owner); yield return null; Canvas.ForceUpdateCanvases();
                    Measure(result,scope,prototype.GetComponent<BindingMap>(),"Prototype","IndependentAtMeasuredDay1Bounds",size,definition,guid);
                    Assert.That(((RectTransform)prototype.transform).rect.size.x, Is.EqualTo(((RectTransform)day1.transform).rect.width).Within(.003f));
                    Assert.That(((RectTransform)prototype.transform).rect.size.y, Is.EqualTo(((RectTransform)day1.transform).rect.height).Within(.003f));
                    Assert.That(page.GetComponentsInChildren<AudioSource>(true).All(audio => !audio.isPlaying), Is.True,"The geometry probe must not open/play attendance audio.");
                    Save(file,result);
                }
                finally { Object.DestroyImmediate(page); }
            }
            Assert.That(((JArray)result["entries"]).Count, Is.EqualTo(116));
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value),"Never save/regenerate a source while measuring.");
            result["complete"] = true;
            if (converted) Compare(JObject.Parse(File.ReadAllText(Path.Combine(output,"Before","Geometry.json"))),result);
            Save(file,result);
        }

        static Dictionary<string,RectTransform> Roles(BindingMap map)
        {
            var stamp = map.Require<GameObject>("stamp");
            var check = stamp.GetComponentsInChildren<Image>(true).Single(image => image.transform != stamp.transform);
            return new Dictionary<string,RectTransform> { { "DatePill",(RectTransform)map.Require<GameText>("day").transform.parent },
                { "Reward",(RectTransform)map.Require<GameButton>("inspect").transform },{ "Icon",map.Require<Image>("rewardIcon").rectTransform },
                { "Quantity",map.Require<GameText>("quantity").rectTransform },{ "Check",check.rectTransform } };
        }
        static void Measure(JObject result,AnchorRenderScope scope,BindingMap map,string key,string kind,Vector2Int size,
            Dictionary<string,JObject> definition,string guid)
        {
            var root = (RectTransform)map.transform; var identity = Identity(root);
            Assert.That((string)identity["guid"], Is.EqualTo(guid));
            Assert.That(JToken.DeepEquals(identity,result["sourceRoot"]), Is.True,key+" original root identity");
            Assert.That(root.rect.width, Is.GreaterThan(0)); Assert.That(root.rect.height, Is.GreaterThan(0));
            var entry = new JObject { ["key"] = key,["kind"] = kind,["width"] = size.x,["height"] = size.y,
                ["identity"] = identity,["root"] = Rect(scope,root),["parent"] = Rect(scope,(RectTransform)root.parent),["roles"] = new JObject(),
                ["dayFontSize"] = map.Require<GameText>("day").fontSize,["quantityFontSize"] = map.Require<GameText>("quantity").fontSize,
                ["dayFontWorldScale"] = V(map.Require<GameText>("day").transform.lossyScale),
                ["quantityFontWorldScale"] = V(map.Require<GameText>("quantity").transform.lossyScale) };
            foreach (var role in Roles(map))
            {
                var data = Rect(scope,role.Value); var sourceId = Identity(role.Value);
                Assert.That(JToken.DeepEquals(sourceId,definition[role.Key]), Is.True,key+"/"+role.Key+" exact original source identity");
                data["identity"] = sourceId; ((JObject)entry["roles"])[role.Key] = data;
            }
            ((JArray)result["entries"]).Add(entry);
        }
        static JObject Identity(UnityEngine.Object value)
        {
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original ? original : value,out string guid,out long id), Is.True);
            return new JObject { ["guid"] = guid,["fileID"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }
        static JObject V(Vector2 value) => new JObject { ["x"] = value.x,["y"] = value.y };
        static JObject Rect(AnchorRenderScope scope,RectTransform rect) => new JObject { ["name"] = rect.name,["size"] = V(rect.rect.size),
            ["anchorMin"] = V(rect.anchorMin),["anchorMax"] = V(rect.anchorMax),["sizeDelta"] = V(rect.sizeDelta),["pivot"] = V(rect.pivot),
            ["scale"] = new JArray(rect.localScale.x,rect.localScale.y,rect.localScale.z),["worldScale"] = V(rect.lossyScale),["corners"] = new JArray(scope.Corners(rect).Select(V)) };
        static bool Semantic(RectTransform rect) => new[] { rect.anchorMin.x,rect.anchorMin.y,rect.anchorMax.x,rect.anchorMax.y }.All(v => v == 0 || v == .5f || v == 1);
        static void Compare(JObject before,JObject after)
        {
            Assert.That((bool)before["complete"], Is.True);
            Assert.That(JToken.DeepEquals(before["sourceRoot"],after["sourceRoot"]), Is.True);
            Assert.That(JToken.DeepEquals(before["roles"],after["roles"]), Is.True,"All five original fileIDs/GUIDs must remain stable.");
            var old = ((JArray)before["entries"]).ToDictionary(Key);
            foreach (var entry in (JArray)after["entries"])
            {
                var prior = old[Key(entry)];
                foreach (string field in new[] { "root","parent" }) Quad(entry[field]["corners"],prior[field]["corners"],Key(entry)+"/"+field);
                foreach (var role in ((JObject)entry["roles"]).Properties()) Quad(role.Value["corners"],prior["roles"][role.Name]["corners"],Key(entry)+"/"+role.Name);
                foreach (string field in new[] { "dayFontSize","quantityFontSize" }) Assert.That(entry[field].Value<float>() == prior[field].Value<float>(), Is.True,field);
                foreach (string field in new[] { "dayFontWorldScale","quantityFontWorldScale" }) foreach (string axis in new[] { "x","y" })
                    Assert.That(entry[field][axis].Value<float>() == prior[field][axis].Value<float>(), Is.True,field+"/"+axis);
            }
            after["comparisonPassed"] = true; after["maxAllowedCornerDeltaPixels"] = .003f;
        }
        static string Key(JToken entry) => entry["key"]+"/"+entry["width"]+"x"+entry["height"];
        static void Quad(JToken current,JToken previous,string key)
        {
            for (int i = 0; i < 4; i++) Assert.That(Vector2.Distance(new Vector2((float)current[i]["x"],(float)current[i]["y"]),
                new Vector2((float)previous[i]["x"],(float)previous[i]["y"])), Is.LessThanOrEqualTo(.003f),key+"/corner"+i);
        }
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath,"..",path)))).Replace("-","").ToLowerInvariant(); }
        static void Save(string path,JObject data) => File.WriteAllText(path,data.ToString());
    }
}
#endif
