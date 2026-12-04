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
    public sealed class EnhanceAnchorProbe
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] Ids = { "905306648869308690","1307821283268972388","1568104031007597991" };
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080),new Vector2Int(2464,1200),new Vector2Int(3440,1440),new Vector2Int(1280,1080) };

        [UnityTest, Timeout(180000)]
        public IEnumerator StaticQuantityHeadingsKeepFixedParentsInBothRealEntries()
        {
            Assert.That(Application.isPlaying, Is.True);
            string output = Environment.GetEnvironmentVariable("ASTRAL_ENHANCE_QA"); Assert.That(output, Is.Not.Null.And.Not.Empty);
            string file = Path.Combine(output,"Before","Geometry.json");
            Assert.That(File.Exists(file), Is.False,"This Before probe never overwrites an existing measurement."); Directory.CreateDirectory(Path.GetDirectoryName(file));
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Page); var heroAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Hero);
            Assert.That(source, Is.Not.Null); Assert.That(heroAsset, Is.Not.Null);
            string guid = AssetDatabase.AssetPathToGUID(Page);
            var reference = new Dictionary<string,JObject>();
            var hashes = new[] { Page,Page+".meta",Hero,Hero+".meta" }.ToDictionary(path => path,Hash);
            var result = new JObject { ["complete"] = false,["sourceGuid"] = guid,["targetFileIDs"] = JArray.FromObject(Ids),
                ["sourceHashes"] = JObject.FromObject(hashes),["frames"] = new JArray(),["entries"] = new JArray(),
                ["fit"] = "None. Original full-fill enhancement root, both standalone and Hero.gearEnhancement. No invented FitEquipmentLayout application.",
                ["scope"] = "3static ownsource nodes: quantity title/rule/instruction under the1135.5x615 RegisterMaterial box.6effective appearances across2actualViews. No quantityCount, Slider/XP/rune/material/Binder/API/audio/PNG/raycast flow. Fullscreenroot/quantitypopup/box are recorded boundaries, not conversion candidates.",
                ["remaining116Reason"] = "Other119minus3 source definitions are not a fixed batch: the fullscreenroot has no designFit and widths vary by viewport; dynamicselection/autoSize/scroll/rawsweep/rotatingrunes/fill require their own semantic responsive/state layout; several fixedimages have explicitzero-sized parents. No deduction or migration of those nodes." };
            Save(file,result);
            foreach (var size in Sizes)
            {
                using var scope = new AnchorRenderScope(size); scope.Camera.enabled = false;
                foreach (bool embedded in new[] { false,true })
                {
                    var root = (GameObject)PrefabUtility.InstantiatePrefab(embedded ? heroAsset : source,scope.Root.transform);
                    try
                    {
                        BindingMap map;
                        if (embedded)
                        {
                            Attach(new HeroInventory(),root);
                            map = root.GetComponent<BindingMap>().Require<BindingMap>("gearEnhancement");
                        }
                        else map = root.GetComponent<BindingMap>();
                        Attach(new EquipmentEnhancement(),map.gameObject);
                        Activate(map.transform,root.transform);
                        var popup = map.Require<GameObject>("quantityPopup"); popup.SetActive(true);
                        var box = (RectTransform)map.Require<GameText>("quantityTitle").transform.parent;
                        Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform);
                        yield return null; Canvas.ForceUpdateCanvases();
                        LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform); yield return null; Canvas.ForceUpdateCanvases();
                        string host = embedded ? "Hero" : "Standalone";
                        ((JArray)result["frames"]).Add(new JObject { ["host"] = host,["width"] = size.x,["height"] = size.y,
                            ["root"] = Rect(scope,(RectTransform)map.transform),["quantityPopup"] = Rect(scope,(RectTransform)popup.transform),["fixedBox"] = Rect(scope,box) });
                        Save(file,result);
                        Assert.That(((RectTransform)map.transform).rect.width, Is.EqualTo(size.x*1080f/size.y).Within(.003f),"Record the real variable full-fill width; do not invent a fixed design fit.");
                        Assert.That(((RectTransform)map.transform).rect.height, Is.EqualTo(1080).Within(.003f));
                        Assert.That(box.rect.width, Is.EqualTo(1135.5f).Within(.003f)); Assert.That(box.rect.height, Is.EqualTo(615).Within(.003f));
                        var candidates = map.GetComponentsInChildren<RectTransform>(true).Select(rect => new { Rect = rect,Id = Identity(rect) })
                            .Where(value => (string)value.Id["guid"] == guid).ToArray();
                        foreach (string id in Ids)
                        {
                            var matching = candidates.Where(value => (string)value.Id["fileID"] == id).Select(value => value.Rect).ToArray();
                            Assert.That(matching.Length, Is.EqualTo(1),"Resolve exact sourceGUID/fileID, never the duplicated leaf name: "+id);
                            var rect = matching[0]; Assert.That(rect.parent, Is.SameAs(box));
                            var entry = new JObject { ["host"] = host,["width"] = size.x,["height"] = size.y,["identity"] = Identity(rect),["root"] = Rect(scope,rect),["parent"] = Rect(scope,box),["active"] = rect.gameObject.activeInHierarchy };
                            ((JArray)result["entries"]).Add(entry);
                            Assert.That(rect.rect.width, Is.GreaterThan(0)); Assert.That(rect.rect.height, Is.GreaterThan(0));
                            if (reference.TryGetValue(id,out var prior))
                                foreach (string field in new[] { "root","parent" }) foreach (string axis in new[] { "x","y" })
                                    Assert.That(Mathf.Abs((float)entry[field]["size"][axis]-(float)prior[field]["size"][axis]), Is.LessThanOrEqualTo(.003f),id+" stablelocal"+field+"/"+axis);
                            else reference.Add(id,entry);
                        }
                        Save(file,result);
                        Assert.That(root.GetComponentsInChildren<AudioSource>(true).All(audio => !audio.isPlaying), Is.True);
                    }
                    finally { Object.DestroyImmediate(root); }
                }
            }
            Assert.That(((JArray)result["frames"]).Count, Is.EqualTo(8)); Assert.That(((JArray)result["entries"]).Count, Is.EqualTo(24));
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value),"Never save source assets in a geometry probe.");
            result["complete"] = true; result["positiveStableParents"] = true; Save(file,result);
        }
        static void Attach(UIBaseView view,GameObject root) => typeof(UIBaseView).GetMethod("Attach",Hidden).Invoke(view,new object[] { root });
        static void Activate(Transform node,Transform root) { while (node) { node.gameObject.SetActive(true); if (node == root) break; node = node.parent; } }
        static JObject Identity(UnityEngine.Object value)
        {
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original ? original : value,out string guid,out long id)) return new JObject { ["guid"] = "",["fileID"] = "" };
            return new JObject { ["guid"] = guid,["fileID"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }
        static JObject V(Vector2 value) => new JObject { ["x"] = value.x,["y"] = value.y };
        static JObject Rect(AnchorRenderScope scope,RectTransform rect) => new JObject { ["identity"] = Identity(rect),["size"] = V(rect.rect.size),["anchorMin"] = V(rect.anchorMin),["anchorMax"] = V(rect.anchorMax),
            ["position"] = V(rect.anchoredPosition),["sizeDelta"] = V(rect.sizeDelta),["pivot"] = V(rect.pivot),["corners"] = new JArray(scope.Corners(rect).Select(V)) };
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath,"..",path)))).Replace("-","").ToLowerInvariant(); }
        static void Save(string path,JObject data) => File.WriteAllText(path,data.ToString());
    }
}
#endif
