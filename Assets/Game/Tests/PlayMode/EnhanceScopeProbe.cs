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
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class EnhanceScopeProbe
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] Fixed = { "905306648869308690", "1307821283268972388", "1568104031007597991", "3565661223014165383", "2050625249701751615" };
        static readonly string[] Rails = { "387640089265407725", "8632279173355867364", "954133605393673430", "598242383370141221" };
        static readonly string[] WidthFill = { "3211521482145619849", "4154205893987846149", "7547844087389262590", "1102742826560959534", "7473539088587077893", "5264751307126906616", "3135976517867801674", "685468456581688821", "6939299011058864371", "5894593867640379172", "2170862667502545658" };
        static readonly string[] Boundaries = { "7821649513994051939", "6949804634616272550", "5588311279811504144", "8510986448195464305" };
        static readonly string[] Ids = Fixed.Concat(Rails).Concat(WidthFill).Concat(Boundaries).ToArray();
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(2464,1200), new Vector2Int(3440,1440), new Vector2Int(1280,1080) };

        [UnityTest, Timeout(180000)]
        public IEnumerator NativeRolesKeepAxisParentsInBothRealEntries()
        {
            Assert.That(Application.isPlaying, Is.True);
            string output = Environment.GetEnvironmentVariable("ASTRAL_ENHANCE_SCOPE_QA"); Assert.That(output, Is.Not.Null.And.Not.Empty);
            string phase = Environment.GetEnvironmentVariable("ASTRAL_ENHANCE_SCOPE_PHASE") ?? "Before";
            Assert.That(phase, Is.EqualTo("Before").Or.EqualTo("After"));
            string file = Path.Combine(output, phase, "Geometry.json");
            Assert.That(File.Exists(file), Is.False, "Independent Native24 probe never overwrites old evidence.");
            string beforeFile = Path.Combine(output, "Before", "Geometry.json");
            byte[] beforeBytes = phase == "After" ? File.ReadAllBytes(beforeFile) : null;
            JObject before = beforeBytes == null ? null : JObject.Parse(System.Text.Encoding.UTF8.GetString(beforeBytes).TrimStart('\uFEFF'));
            if (before != null) Assert.That((bool)before["complete"], Is.True);
            Directory.CreateDirectory(Path.GetDirectoryName(file)); Assert.That(Ids.Distinct().Count(), Is.EqualTo(24));
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Page); var heroAsset = AssetDatabase.LoadAssetAtPath<GameObject>(Hero);
            Assert.That(source, Is.Not.Null); Assert.That(heroAsset, Is.Not.Null);
            string guid = AssetDatabase.AssetPathToGUID(Page);
            var hashes = new[] { Page, Page + ".meta", Hero, Hero + ".meta" }.ToDictionary(path => path, Hash);
            var reference = new Dictionary<string, JObject>();
            var result = new JObject { ["complete"] = false, ["phase"] = phase, ["sourceGuid"] = guid, ["sourceHashes"] = JObject.FromObject(hashes), ["targetFileIDs"] = JArray.FromObject(Ids),
                ["frames"] = new JArray(), ["entries"] = new JArray(), ["sliderStates"] = new JArray(),
                ["fit"] = "None: actual full-fill EquipmentEnhancement and Hero.gearEnhancement Views. Variable root widths are retained.",
                ["scope"] = "24 source roles, two real entrances, four viewports. Fixed5; authored zero-width rail ornaments4 (only positiveY changes); native width-fill/fixedY11; box/header/body boundaries4. No business Binder, API, cost, XP/rune animation, render or audio.",
                ["zeroAxisBoundary"] = "Four rail ornaments have an explicit zero-width parent. OriginalX is already center and remains unchanged; only positive stable parentY=918 is a proposed conversion axis. No fabricated positive width or zero-parent size estimate.",
                ["remaining"] = "95 nonstandard source definitions remain outside this native scope; no whole119/238 completion claim." };
            Save(file, result);
            foreach (var size in Sizes)
            {
                using var scope = new AnchorRenderScope(size); scope.Camera.enabled = false;
                foreach (bool embedded in new[] { false, true })
                {
                    var root = (GameObject)PrefabUtility.InstantiatePrefab(embedded ? heroAsset : source, scope.Root.transform);
                    try
                    {
                        BindingMap map;
                        if (embedded) { Attach(new HeroInventory(), root); map = root.GetComponent<BindingMap>().Require<BindingMap>("gearEnhancement"); }
                        else map = root.GetComponent<BindingMap>();
                        Attach(new EquipmentEnhancement(), map.gameObject); Activate(map.transform, root.transform);
                        var popup = map.Require<GameObject>("quantityPopup"); popup.SetActive(true);
                        var box = (RectTransform)map.Require<GameText>("quantityTitle").transform.parent;
                        var slider = map.Require<Slider>("quantitySlider"); slider.minValue = 0; slider.maxValue = 100; slider.SetValueWithoutNotify(0);
                        Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform);
                        yield return null; Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                        string host = embedded ? "Hero" : "Standalone";
                        ((JArray)result["frames"]).Add(new JObject { ["host"] = host, ["width"] = size.x, ["height"] = size.y,
                            ["root"] = Rect(scope, (RectTransform)map.transform), ["quantityPopup"] = Rect(scope, (RectTransform)popup.transform), ["fixedBox"] = Rect(scope, box) });
                        Save(file, result);
                        Assert.That(((RectTransform)map.transform).rect.width, Is.EqualTo(size.x * 1080f / size.y).Within(.003f));
                        Assert.That(((RectTransform)map.transform).rect.height, Is.EqualTo(1080).Within(.003f));
                        Assert.That(box.rect.width, Is.EqualTo(1135.5f).Within(.003f)); Assert.That(box.rect.height, Is.EqualTo(615).Within(.003f));
                        var candidates = map.GetComponentsInChildren<RectTransform>(true).Select(rect => new { Rect = rect, Id = Identity(rect) })
                            .Where(value => (string)value.Id["guid"] == guid).ToArray();
                        var selected = new Dictionary<string, RectTransform>();
                        foreach (string id in Ids)
                        {
                            var matches = candidates.Where(value => (string)value.Id["fileID"] == id).ToArray();
                            Assert.That(matches.Length, Is.EqualTo(1), "Original sourceGUID/fileID must identify one node, including duplicate Ornament paths: " + id);
                            var rect = matches[0].Rect; var parent = rect.parent as RectTransform; Assert.That(parent, Is.Not.Null); selected.Add(id, rect);
                            var entry = new JObject { ["host"] = host, ["width"] = size.x, ["height"] = size.y, ["identity"] = Identity(rect), ["path"] = PathOf(rect, map.transform),
                                ["root"] = Rect(scope, rect), ["parent"] = Rect(scope, parent), ["style"] = Style(rect), ["active"] = rect.gameObject.activeInHierarchy,
                                ["requiredStableAxes"] = Fixed.Contains(id) ? "XY" : "Y", ["zeroWidthRail"] = Rails.Contains(id) };
                            ((JArray)result["entries"]).Add(entry);
                            Assert.That(rect.rect.width, Is.GreaterThan(0)); Assert.That(rect.rect.height, Is.GreaterThan(0));
                            Assert.That(parent.rect.height, Is.GreaterThan(0));
                            if (Rails.Contains(id))
                            {
                                Assert.That(parent.rect.width, Is.EqualTo(0)); Assert.That(parent.rect.height, Is.EqualTo(918).Within(.003f));
                                Assert.That(rect.anchorMin.x, Is.EqualTo(.5f)); Assert.That(rect.anchorMax.x, Is.EqualTo(.5f));
                                Assert.That(rect.sizeDelta.x, Is.EqualTo(459)); Assert.That(rect.sizeDelta.y, Is.EqualTo(25.5f));
                            }
                            else Assert.That(parent.rect.width, Is.GreaterThan(0));
                            if (WidthFill.Contains(id)) { Assert.That(rect.anchorMin.x, Is.EqualTo(0)); Assert.That(rect.anchorMax.x, Is.EqualTo(1)); }
                            if (reference.TryGetValue(id, out var prior))
                            {
                                Near((float)entry["parent"]["size"]["y"], (float)prior["parent"]["size"]["y"], id + " actual stable parentY");
                                Near(rect.rect.height, (float)prior["root"]["size"]["y"], id + " actual stable ownY");
                                if (Fixed.Contains(id))
                                {
                                    Near(parent.rect.width, (float)prior["parent"]["size"]["x"], id + " fixed parentX");
                                    Near(rect.rect.width, (float)prior["root"]["size"]["x"], id + " fixed ownX");
                                }
                            }
                            else reference.Add(id, entry);
                        }
                        Save(file, result);
                        Assert.That(slider.handleRect, Is.Not.Null);
                        Assert.That((string)Identity(slider.handleRect)["guid"], Is.EqualTo(guid));
                        Assert.That((string)Identity(slider.handleRect)["fileID"], Is.EqualTo("3876974354638365520"));
                        var handles = new List<Vector2>();
                        foreach (float value in new[] { 0f, 50f, 100f })
                        {
                            slider.SetValueWithoutNotify(value); Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                            var corners = scope.Corners(slider.handleRect); handles.Add(corners.Aggregate(Vector2.zero, (sum, point) => sum + point) / 4f);
                            ((JArray)result["sliderStates"]).Add(new JObject { ["host"] = host, ["width"] = size.x, ["height"] = size.y, ["value"] = slider.value,
                                ["slider"] = Rect(scope, (RectTransform)slider.transform), ["track"] = Rect(scope, selected["7547844087389262590"]), ["handle"] = Rect(scope, slider.handleRect),
                                ["handleStyle"] = Style(slider.handleRect) });
                            Save(file, result);
                            Assert.That(slider.value, Is.EqualTo(value)); Assert.That(slider.handleRect.rect.width, Is.GreaterThan(0)); Assert.That(slider.handleRect.rect.height, Is.GreaterThan(0));
                        }
                        Assert.That(handles[1].x, Is.GreaterThan(handles[0].x)); Assert.That(handles[2].x, Is.GreaterThan(handles[1].x));
                        Near(handles[0].y, handles[1].y, "native Slider handle constantY"); Near(handles[1].y, handles[2].y, "native Slider handle constantY");
                        Assert.That(root.GetComponentsInChildren<AudioSource>(true).All(audio => !audio.isPlaying), Is.True);
                    }
                    finally { Object.DestroyImmediate(root); }
                }
            }
            Assert.That(((JArray)result["frames"]).Count, Is.EqualTo(8)); Assert.That(((JArray)result["entries"]).Count, Is.EqualTo(192));
            Assert.That(((JArray)result["sliderStates"]).Count, Is.EqualTo(24));
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value), "Probe never saves source assets.");
            if (before != null)
            {
                Compare(before, result);
                Assert.That(File.ReadAllBytes(beforeFile), Is.EqualTo(beforeBytes), "Original Native24 Before must stay byte-identical.");
                result["beforeCompared"] = true;
            }
            result["complete"] = true; result["stableAxisParents"] = true; Save(file, result);
        }
        static void Compare(JObject before, JObject after)
        {
            Assert.That(JToken.DeepEquals(before["targetFileIDs"], after["targetFileIDs"]), Is.True);
            foreach (string group in new[] { "frames", "entries", "sliderStates" })
            {
                var a = (JArray)before[group]; var b = (JArray)after[group]; Assert.That(b.Count, Is.EqualTo(a.Count), group);
                for (int i = 0; i < a.Count; i++)
                {
                    string key = group + "/" + i;
                    foreach (string value in new[] { "host", "width", "height", "value", "identity", "path", "active", "requiredStableAxes", "zeroWidthRail" })
                        Assert.That(JToken.DeepEquals(a[i][value], b[i][value]), Is.True, key + "/" + value);
                    foreach (string rect in group == "frames" ? new[] { "root", "quantityPopup", "fixedBox" } : group == "entries" ? new[] { "root", "parent" } : new[] { "slider", "track", "handle" })
                        CompareRect((JObject)a[i][rect], (JObject)b[i][rect], key + "/" + rect);
                    foreach (string style in new[] { "style", "handleStyle" }) if (a[i][style] != null) CompareStyle((JObject)a[i][style], (JObject)b[i][style], key + "/" + style);
                    if (group == "entries") Canonical((JObject)b[i]);
                }
            }
        }
        static void CompareStyle(JObject before, JObject after, string key)
        {
            var a = (JObject)before.DeepClone(); var b = (JObject)after.DeepClone();
            // The serialized source is Single. Compare exact Single values after JSON parsing,
            // avoiding the known Double-vs-Single JValue equality mismatch from Card235.
            if (a["text"] is JObject at && b["text"] is JObject bt)
            {
                Assert.That(bt["fontSize"].Value<float>(), Is.EqualTo(at["fontSize"].Value<float>()), key + "/fontSize");
                at.Remove("fontSize"); bt.Remove("fontSize");
            }
            Assert.That(JToken.DeepEquals(a, b), Is.True, key);
        }
        static void CompareRect(JObject before, JObject after, string key)
        {
            Assert.That(JToken.DeepEquals(before["identity"], after["identity"]), Is.True, key + "/identity");
            foreach (string field in new[] { "pivot", "scale", "rotation" })
            {
                var a = before[field] is JObject av ? av.Properties().Select(property => property.Value.Value<float>()).ToArray() : before[field].Values<float>().ToArray();
                var b = after[field] is JObject bv ? bv.Properties().Select(property => property.Value.Value<float>()).ToArray() : after[field].Values<float>().ToArray();
                Assert.That(b, Is.EqualTo(a), key + "/" + field);
            }
            foreach (string axis in new[] { "x", "y" }) Near(after["size"][axis].Value<float>(), before["size"][axis].Value<float>(), key + "/size" + axis);
            for (int point = 0; point < 4; point++)
            {
                var a = new Vector2(before["corners"][point]["x"].Value<float>(), before["corners"][point]["y"].Value<float>());
                var b = new Vector2(after["corners"][point]["x"].Value<float>(), after["corners"][point]["y"].Value<float>());
                Assert.That(Vector2.Distance(a, b), Is.LessThanOrEqualTo(.003f), key + "/quad" + point);
            }
        }
        static void Canonical(JObject entry)
        {
            string id = (string)entry["identity"]["fileID"]; Vector2 min, max;
            if (Fixed.Contains(id) || Rails.Contains(id) || id == "7821649513994051939") min = max = Vector2.one * .5f;
            else if (WidthFill.Contains(id)) { min = new Vector2(0, .5f); max = new Vector2(1, .5f); }
            else if (id == "6949804634616272550") { min = new Vector2(0, 1); max = Vector2.one; }
            else { min = Vector2.zero; max = Vector2.one; }
            foreach (string axis in new[] { "x", "y" })
            {
                Assert.That(entry["root"]["anchorMin"][axis].Value<float>(), Is.EqualTo(axis == "x" ? min.x : min.y), id + "/canonicalMin" + axis);
                Assert.That(entry["root"]["anchorMax"][axis].Value<float>(), Is.EqualTo(axis == "x" ? max.x : max.y), id + "/canonicalMax" + axis);
            }
        }
        static void Near(float a, float b, string reason) => Assert.That(Mathf.Abs(a - b), Is.LessThanOrEqualTo(.003f), reason);
        static void Attach(UIBaseView view, GameObject root) => typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(view, new object[] { root });
        static void Activate(Transform node, Transform root) { while (node) { node.gameObject.SetActive(true); if (node == root) break; node = node.parent; } }
        static string PathOf(Transform value, Transform root) => value == root ? value.name : PathOf(value.parent, root) + "/" + value.name;
        static JObject Identity(Object value)
        {
            if (!value) return new JObject { ["guid"] = "", ["fileID"] = "" };
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original ? original : value, out string guid, out long id)) return new JObject { ["guid"] = "", ["fileID"] = "" };
            return new JObject { ["guid"] = guid, ["fileID"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }
        static JObject Style(RectTransform rect)
        {
            var text = rect.GetComponent<TMP_Text>(); var image = rect.GetComponent<Image>();
            return new JObject { ["components"] = new JArray(rect.GetComponents<Component>().Where(component => component).Select(component => new JObject { ["type"] = component.GetType().FullName, ["identity"] = Identity(component) })),
                ["text"] = text ? new JObject { ["fontSize"] = text.fontSize, ["font"] = Identity(text.font), ["material"] = Identity(text.fontSharedMaterial), ["style"] = (int)text.fontStyle,
                    ["autoSize"] = text.enableAutoSizing, ["text"] = text.text } : null,
                ["image"] = image ? new JObject { ["sprite"] = Identity(image.sprite), ["material"] = Identity(image.material), ["preserveAspect"] = image.preserveAspect, ["type"] = (int)image.type, ["raycast"] = image.raycastTarget } : null };
        }
        static JObject V(Vector2 value) => new JObject { ["x"] = value.x, ["y"] = value.y };
        static JObject Rect(AnchorRenderScope scope, RectTransform rect) => new JObject { ["identity"] = Identity(rect), ["size"] = V(rect.rect.size), ["anchorMin"] = V(rect.anchorMin), ["anchorMax"] = V(rect.anchorMax),
            ["position"] = V(rect.anchoredPosition), ["sizeDelta"] = V(rect.sizeDelta), ["pivot"] = V(rect.pivot), ["scale"] = new JArray(rect.localScale.x, rect.localScale.y, rect.localScale.z),
            ["rotation"] = new JArray(rect.localRotation.x, rect.localRotation.y, rect.localRotation.z, rect.localRotation.w), ["corners"] = new JArray(scope.Corners(rect).Select(V)) };
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath, "..", path)))).Replace("-", "").ToLowerInvariant(); }
        static void Save(string path, JObject data) => File.WriteAllText(path, data.ToString());
    }
}
#endif
