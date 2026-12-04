#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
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
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class CardAnchorProbe
    {
        const string CardPath = "Assets/Game/Common/Res/Prefab/EquipmentItemCard.prefab";
        const string CardGuid = "75cf87a677ef6274ab9860c81ea0645a";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(2464,1200),
            new Vector2Int(3440,1440), new Vector2Int(1280,1080), new Vector2Int(2464,1080) };

        [UnityTest, Timeout(300000)]
        public IEnumerator Measure33ActualOwnersAtFiveRatiosBeforeTheAnchorContract()
        {
            Assert.That(Application.isPlaying, Is.True, "Run this real runtime Binder probe in PlayMode; its ClearList uses Object.Destroy.");
            string output = Environment.GetEnvironmentVariable("ASTRAL_CARD257_QA");
            Assert.That(output, Is.Not.Null.And.Not.Empty, "Set an explicit D evidence directory containing Contract.json.");
            var contract = JObject.Parse(File.ReadAllText(Path.Combine(output,"Contract.json")));
            var cases = ((JArray)contract["cases"]).Where(c => (string)c["category"] == "SquareThumbnail" || (string)c["path"] == "").ToArray();
            Assert.That(cases.Length, Is.EqualTo(33));
            bool converted = Canonical(AssetDatabase.LoadAssetAtPath<GameObject>(CardPath).GetComponent<BindingMap>());
            string phase = converted ? "After" : "Before";
            string file = Path.Combine(output,phase,"Geometry.json");
            Assert.That(File.Exists(file), Is.False, "Never overwrite genuine Before/After evidence; use a fresh output root for a rerun.");
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var hashes = ((JArray)contract["checks"]).ToDictionary(c => (string)c["path"], c => Hash((string)c["path"]));
            if (!converted) foreach (var check in (JArray)contract["checks"])
                Assert.That(hashes[(string)check["path"]], Is.EqualTo((string)check["mainSha256"]), "Frozen Main/mirror RED baseline: " + check["path"]);
            var result = new JObject { ["phase"] = phase, ["complete"] = false, ["testPlatform"] = "PlayMode",
                ["method"] = "Actual33 source-linked owners and actual parent layouts at5 ratios. Common default plus32 Square; two candidate instances use real SingleSlotEquipmentBinder.ShowList and its callback. Set through EquipmentItemCardBinder. No diagnostic relocation, screenshots, account, network, audio or whole-page behavior acceptance.",
                ["pending"] = "Management Ordinary1, Review6, NativeHeroWorn6, Growth1 remain pending. No257/full47 conversion claim.",
                ["sourceHashes"] = JObject.FromObject(hashes), ["owners"] = new JArray() };
            File.WriteAllText(file,result.ToString());
            foreach (var size in Sizes)
            {
                using var scope = new ProbeScope(size);
                foreach (var group in cases.GroupBy(c => (string)c["asset"]))
                {
                    var host = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(group.Key),scope.Root.transform);
                    try
                    {
                        var saved = host.GetComponentsInChildren<Transform>(true).ToDictionary(t => t.gameObject,t => t.gameObject.activeSelf);
                        HeroInventory view = null;
                        if (group.Key.EndsWith("/HeroInventory.prefab",StringComparison.Ordinal))
                        { view = new HeroInventory(); typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[] { host }); }
                        foreach (var owner in group)
                        {
                            foreach (var item in saved) item.Key.SetActive(item.Value);
                            Transform original = string.IsNullOrEmpty((string)owner["path"]) ? host.transform : host.transform.Find((string)owner["path"]);
                            Assert.That(original, Is.Not.Null, owner.ToString());
                            var sourceMap = original.GetComponent<BindingMap>(); sourceMap.Validate();
                            Source((RectTransform)original,4920291520471238964L);
                            ActivatePath(original,host.transform);
                            if (view != null) Call(view,"FitInventoryLayout",((string)owner["path"]).StartsWith("HeroRoster/",StringComparison.Ordinal));
                            object listBinder = null;
                            var map = ((string)owner["path"]).Contains("SingSCandidTempl35A2") ? LiveCandidate(sourceMap,out listBinder) : sourceMap;
                            Bind(new EquipmentItemCardBinder(map));
                            Canvas.ForceUpdateCanvases();
                            if (view != null) Call(view,"FitEquipmentLayout");
                            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)host.transform);
                            yield return null; Canvas.ForceUpdateCanvases();
                            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)host.transform); Canvas.ForceUpdateCanvases();
                            var rect = (RectTransform)map.transform; var parent = (RectTransform)rect.parent;
                            var data = new JObject { ["key"] = (string)owner["key"], ["asset"] = group.Key,["path"] = (string)owner["path"],
                                ["width"] = size.x,["height"] = size.y,["category"] = (string)owner["category"],
                                ["sourceGuid"] = CardGuid,["sourceRootFileID"] = "4920291520471238964",
                                ["runtimeFactory"] = listBinder == null ? "Actual host+parent layout+EquipmentItemCardBinder" : "SingleSlotEquipmentBinder.ShowList",
                                ["root"] = Geometry(scope,rect),["parent"] = Geometry(scope,parent),["ancestors"] = new JArray(),
                                ["rects"] = new JObject(),["texts"] = new JObject() };
                            ((JArray)result["owners"]).Add(data);
                            for (Transform node = rect.parent; node; node = node.parent)
                            { if (node is RectTransform rt) ((JArray)data["ancestors"]).Add(Geometry(scope,rt)); if (node == host.transform) break; }
                            foreach (string key in new[] { "art","icon","gradeFrame","setIcon","wearer","badge","level","statIcon","stat","selectedPlate","highlight" })
                                ((JObject)data["rects"])[key] = Geometry(scope,Rect(map,key));
                            foreach (string key in new[] { "level","stat","enhancement" }) ((JObject)data["texts"])[key] = Text(scope,map.Require<GameText>(key));
                            File.WriteAllText(file,result.ToString());
                            Assert.That(rect.rect.width, Is.GreaterThan(20), owner["key"] + " actual root width");
                            Assert.That(rect.rect.height, Is.GreaterThan(20), owner["key"] + " actual root height");
                            Assert.That(parent.rect.width, Is.GreaterThan(20), owner["key"] + " actual parent width");
                            Assert.That(parent.rect.height, Is.GreaterThan(20), owner["key"] + " actual parent height");
                            Assert.That(map.Require<GameText>("level").fontSize, Is.EqualTo(22), "Never height-scale the fixed level font.");
                            Assert.That(((JArray)data["texts"]["level"]["glyphs"]).Count, Is.EqualTo(2), "Measure real85 glyphs, not empty text bounds.");
                            if ((string)owner["category"] == "SquareThumbnail")
                            {
                                Assert.That(parent.GetComponent<AspectRatioFitter>(), Is.Not.Null);
                                Assert.That(rect.rect.width, Is.EqualTo(rect.rect.height).Within(.003f), owner["key"] + " actual driven Square");
                                Assert.That(map.Require<GameText>("stat").transform.parent.gameObject.activeSelf, Is.False);
                            }
                            if (listBinder != null) Call(listBinder,"ClearList");
                        }
                    }
                    finally { Object.DestroyImmediate(host); }
                }
            }
            Assert.That(((JArray)result["owners"]).Count, Is.EqualTo(165));
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value), "Probe must not save source assets.");
            result["complete"] = true;
            if (converted) Compare(JObject.Parse(File.ReadAllText(Path.Combine(output,"Before","Geometry.json"))),result);
            File.WriteAllText(file,result.ToString());
            Assert.That(converted, Is.True, "Genuine165 owner measurements and glyphs are saved. Existing fractional card anchors must fail this final contract.");
        }

        static BindingMap LiveCandidate(BindingMap templateCard, out object binder)
        {
            BindingMap map = null;
            for (Transform node = templateCard.transform; node; node = node.parent)
            {
                var candidate = node.GetComponent<BindingMap>(); if (!candidate) continue;
                var entries = new SerializedObject(candidate).FindProperty("entries");
                if (Enumerable.Range(0,entries.arraySize).Select(i => entries.GetArrayElementAtIndex(i).FindPropertyRelative("key").stringValue).Contains("candidates"))
                { map = candidate; break; }
            }
            Assert.That(map, Is.Not.Null, "Resolve the real SingleSlot owner by its unique BindingMap.");
            map.Require<GameObject>("row").SetActive(false);
            var view = Activator.CreateInstance(typeof(SingleSlotEquipment),Hidden,null,new object[] { map },null);
            var type = typeof(HeroInventoryBinder).Assembly.GetType("AstralOath.Client.Home.SingleSlotEquipmentBinder",true);
            string selected = null;
            binder = Activator.CreateInstance(type,Hidden,null,new object[] { view,
                (Action<EquipmentItemCardBinder,EquipmentInventoryItem>)((card,item) => Bind(card)),
                (Func<EquipmentInventoryItem,string>)(_ => "Card candidate"),
                (Func<EquipmentStatValue,Sprite>)(_ => Art("cm_icon_stat_att")),
                (Func<EquipmentStatValue,string>)(_ => "42") },null);
            var item = new EquipmentInventoryItem { instanceId = "CardCandidate",templateId = "training_critical_boots",slot = "boots",itemLevel = 85,enhanceLevel = 15,
                mainStat = new EquipmentStatValue { kind = "healthPct",value = 1900 } };
            Call(binder,"ShowList",new EquipmentInventorySnapshot { capacity = 500,version = 1,items = new[] { item } },
                "boots","CardWearer",item.instanceId,(Action<string>)(value => selected = value));
            var rows = map.Require<ScrollRect>("candidates").content.GetComponentsInChildren<BindingMap>(true).Where(row => row.name == NodeLabel.Format(item.instanceId)).ToArray();
            Assert.That(rows.Length, Is.EqualTo(1)); rows[0].Require<GameButton>("select").onClick.Invoke();
            Assert.That(selected, Is.EqualTo(item.instanceId));
            return rows[0].Require<BindingMap>("card");
        }
        static void Bind(EquipmentItemCardBinder binder) => binder.Set(Art("icon_eq_weapon_arena026"),Art("_itembg_equip_2"),
            Art("icon_set_speed"),Art("cm_icon_stat_att"),AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath("9202a49f69995d947b4cd2718f213774")),85,15,"42");
        static Sprite Art(string name)
        {
            var sprite = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/" + name + ".png");
            Assert.That(sprite, Is.Not.Null,name); return sprite;
        }
        static void ActivatePath(Transform node, Transform root)
        { while (node) { node.gameObject.SetActive(true); if (node == root) break; node = node.parent; } }
        static object Call(object target, string name, params object[] args)
        {
            var method = target.GetType().GetMethod(name,Hidden); Assert.That(method, Is.Not.Null,name); return method.Invoke(target,args);
        }
        static RectTransform Rect(BindingMap map,string key) => key == "art" ? map.Require<RectTransform>(key) : key == "wearer" || key == "badge"
            ? (RectTransform)map.Require<BindingMap>(key).transform : key == "level" || key == "stat" ? map.Require<GameText>(key).rectTransform : map.Require<Image>(key).rectTransform;
        static void Source(RectTransform rect,long id)
        {
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(rect);
            Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original ? original : rect,out string guid,out long actual), Is.True);
            Assert.That(guid, Is.EqualTo(CardGuid)); Assert.That(actual, Is.EqualTo(id));
        }
        static JObject V(Vector2 p) => new JObject { ["x"] = p.x,["y"] = p.y };
        static JArray Q(IEnumerable<Vector2> points) => new JArray(points.Select(V));
        static JObject Geometry(ProbeScope scope,RectTransform rect) => new JObject { ["name"] = rect.name,["size"] = V(rect.rect.size),
            ["anchorMin"] = V(rect.anchorMin),["anchorMax"] = V(rect.anchorMax),["sizeDelta"] = V(rect.sizeDelta),["pivot"] = V(rect.pivot),
            ["corners"] = Q(scope.Corners(rect)) };
        static JObject Text(ProbeScope scope,GameText text)
        {
            var glyphs = new JArray();
            if (text.gameObject.activeInHierarchy)
            {
                text.ForceMeshUpdate();
                for (int i = 0; i < text.textInfo.characterCount; i++)
                {
                    var c = text.textInfo.characterInfo[i]; if (!c.isVisible) continue;
                    glyphs.Add(new JObject { ["character"] = (int)c.character,["font"] = AssetDatabase.GetAssetPath(c.fontAsset),
                        ["corners"] = Q(new[] { c.vertex_BL.position,c.vertex_TL.position,c.vertex_TR.position,c.vertex_BR.position }
                            .Select(p => RectTransformUtility.WorldToScreenPoint(scope.Camera,text.transform.TransformPoint(p)))) });
                }
            }
            return new JObject { ["text"] = text.text,["font"] = AssetDatabase.GetAssetPath(text.font),["material"] = AssetDatabase.GetAssetPath(text.fontSharedMaterial),
                ["fontSize"] = text.fontSize,["fontStyle"] = text.fontStyle.ToString(),["color"] = text.color.ToString(),["glyphs"] = glyphs };
        }
        static bool Canonical(BindingMap map) => new[] { map.Require<RectTransform>("art"),map.Require<Image>("icon").rectTransform,
            map.Require<Image>("setIcon").rectTransform,map.Require<GameText>("level").rectTransform,map.Require<Image>("highlight").rectTransform }
            .All(rt => new[] { rt.anchorMin.x,rt.anchorMin.y,rt.anchorMax.x,rt.anchorMax.y }.All(v => v == 0 || v == .5f || v == 1));
        static string Hash(string path)
        { using var hash = SHA256.Create(); return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath,"..",path)))).Replace("-","").ToLowerInvariant(); }
        static void Compare(JObject before,JObject after)
        {
            Assert.That((bool)before["complete"], Is.True,"Before must finish all165 actual measurements.");
            var old = ((JArray)before["owners"]).ToDictionary(Key);
            foreach (var owner in (JArray)after["owners"])
            {
                var prior = old[Key(owner)];
                foreach (string key in new[] { "root","parent" }) Quad(owner[key]["corners"],prior[key]["corners"],Key(owner) + "/" + key);
                foreach (var rect in ((JObject)owner["rects"]).Properties()) Quad(rect.Value["corners"],prior["rects"][rect.Name]["corners"],Key(owner) + "/" + rect.Name);
                foreach (var text in ((JObject)owner["texts"]).Properties())
                {
                    var previous = prior["texts"][text.Name];
                    foreach (string key in new[] { "text","font","material","fontStyle","color" }) Assert.That(JToken.DeepEquals(text.Value[key],previous[key]), Is.True,text.Name + "/" + key);
                    Assert.That(text.Value["fontSize"].Value<float>() == previous["fontSize"].Value<float>(), Is.True,text.Name + "/fontSize");
                    var a = (JArray)text.Value["glyphs"]; var b = (JArray)previous["glyphs"]; Assert.That(a.Count, Is.EqualTo(b.Count));
                    for (int i = 0; i < a.Count; i++)
                    {
                        Assert.That((int)a[i]["character"], Is.EqualTo((int)b[i]["character"])); Assert.That((string)a[i]["font"], Is.EqualTo((string)b[i]["font"]));
                        Quad(a[i]["corners"],b[i]["corners"],Key(owner) + "/" + text.Name + "/glyph" + i);
                    }
                }
            }
            after["maxAllowedCornerDeltaPixels"] = .003f; after["comparisonPassed"] = true;
        }
        static string Key(JToken owner) => owner["key"] + "/" + owner["width"] + "x" + owner["height"];
        static void Quad(JToken current,JToken before,string key)
        {
            for (int i = 0; i < 4; i++) Assert.That(Vector2.Distance(new Vector2((float)current[i]["x"],(float)current[i]["y"]),
                new Vector2((float)before[i]["x"],(float)before[i]["y"])), Is.LessThanOrEqualTo(.003f),key + "/corner" + i);
        }
        sealed class ProbeScope : IDisposable
        {
            internal readonly GameObject Root; internal readonly Camera Camera;
            readonly GameObject cameraRoot; readonly RenderTexture target;
            internal ProbeScope(Vector2Int size)
            {
                target = RenderTexture.GetTemporary(size.x,size.y,24);
                cameraRoot = new GameObject("CardProbeCamera",typeof(Camera)); Camera = cameraRoot.GetComponent<Camera>(); Camera.enabled = false;
                Camera.targetTexture = target;
                Root = new GameObject("CardProbeCanvas",typeof(RectTransform),typeof(Canvas));
                var canvas = Root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = Camera; canvas.planeDistance = 1;
                canvas.scaleFactor = size.y / 1080f; Canvas.ForceUpdateCanvases();
            }
            internal Vector2[] Corners(RectTransform rect)
            { var points = new Vector3[4]; rect.GetWorldCorners(points); return points.Select(p => RectTransformUtility.WorldToScreenPoint(Camera,p)).ToArray(); }
            public void Dispose()
            { if (Root) Object.DestroyImmediate(Root); if (cameraRoot) { Camera.targetTexture = null; Object.DestroyImmediate(cameraRoot); } RenderTexture.ReleaseTemporary(target); }
        }
    }
}
#endif
