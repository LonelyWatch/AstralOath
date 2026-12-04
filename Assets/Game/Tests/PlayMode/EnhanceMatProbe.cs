#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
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
    public sealed class EnhanceMatProbe
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "13c818b709820cb40b851e0c3ff4887d";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        sealed class Target
        {
            internal readonly string Id, Role;
            internal readonly int Index;
            internal readonly bool Row;
            internal Target(string id, bool row, int index, string role) { Id = id; Row = row; Index = index; Role = role; }
        }
        static readonly Target[] Targets = {
            new Target("8440034482473419326", true, 0, "Experience"),
            new Target("66073834239137630", true, 0, "Icon"),
            new Target("1074268927325094241", true, 0, "Name"),
            new Target("7947539102134602", true, 0, "Quality"),
            new Target("5387711773704709958", true, 0, "Quantity"),
            new Target("27759555639137376", true, 0, "QuantityLabel"),
            new Target("2841975131737314761", true, 0, "Root"),
            new Target("5524184898269388802", true, 1, "Experience"),
            new Target("4006272561198717409", true, 1, "Icon"),
            new Target("4027993608999787289", true, 1, "Name"),
            new Target("6335271532131392665", true, 1, "Quality"),
            new Target("4990124275664958237", true, 1, "Quantity"),
            new Target("1064823705991285497", true, 1, "QuantityLabel"),
            new Target("994307098430036403", true, 1, "Root"),
            new Target("1902325890310366015", true, 2, "Experience"),
            new Target("5038150753714482037", true, 2, "Icon"),
            new Target("7997478789518908546", true, 2, "Name"),
            new Target("2179902136728010684", true, 2, "Quality"),
            new Target("11535727101677872", true, 2, "Quantity"),
            new Target("3857567804986743778", true, 2, "QuantityLabel"),
            new Target("2771503560579029271", true, 2, "Root"),
            new Target("2915101170662933005", true, 3, "Experience"),
            new Target("8319012653458046882", true, 3, "Icon"),
            new Target("6085128032194323285", true, 3, "Name"),
            new Target("4824631665802673063", true, 3, "Quality"),
            new Target("5822605238484322100", true, 3, "Quantity"),
            new Target("3090819683434389493", true, 3, "QuantityLabel"),
            new Target("7266515067775207762", true, 3, "Root"),
            new Target("948747917930503054", false, 0, "Flash"),
            new Target("3428099821358497355", false, 0, "Icon"),
            new Target("1668147050488426631", false, 0, "Quality"),
            new Target("5348310489913144742", false, 0, "Root"),
            new Target("6332217232066440304", false, 1, "Flash"),
            new Target("6010401297472720482", false, 1, "Icon"),
            new Target("322108078846775107", false, 1, "Quality"),
            new Target("3998081787753481440", false, 1, "Root"),
            new Target("171283478042558381", false, 2, "Flash"),
            new Target("1252871896835216889", false, 2, "Icon"),
            new Target("4426641353285859059", false, 2, "Quality"),
            new Target("4651409136434007471", false, 2, "Root"),
            new Target("8064249365949252539", false, 3, "Flash"),
            new Target("3515217125478448669", false, 3, "Icon"),
            new Target("6852877870778714485", false, 3, "Quality"),
            new Target("2816634124138772654", false, 3, "Root"),
            new Target("4139125975573405127", false, 4, "Flash"),
            new Target("9204444638428069798", false, 4, "Icon"),
            new Target("5233779096877229183", false, 4, "Quality"),
            new Target("6790538822931501859", false, 4, "Root"),
        };
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(2464,1200), new Vector2Int(3440,1440), new Vector2Int(1280,1080) };

        [UnityTest, Timeout(180000)]
        public IEnumerator RealMaterialRowsAndSelectedSlotsAcrossBothEntries()
        {
            Assert.That(Application.isPlaying, Is.True);
            string output = Environment.GetEnvironmentVariable("ASTRAL_ENHANCE_MAT_QA"); Assert.That(output, Is.Not.Null.And.Not.Empty);
            string phase = Environment.GetEnvironmentVariable("ASTRAL_ENHANCE_MAT_PHASE") ?? "Before";
            Assert.That(phase, Is.EqualTo("Before").Or.EqualTo("After"));
            string file = Path.Combine(output, phase, "Geometry.json"); Assert.That(File.Exists(file), Is.False, "Evidence is immutable.");
            string beforeFile = Path.Combine(output, "Before", "Geometry.json");
            byte[] beforeBytes = phase == "After" ? File.ReadAllBytes(beforeFile) : null;
            var before = beforeBytes == null ? null : JObject.Parse(System.Text.Encoding.UTF8.GetString(beforeBytes).TrimStart('\uFEFF'));
            if (before != null) Assert.That((bool)before["complete"], Is.True);
            Directory.CreateDirectory(Path.GetDirectoryName(file)); Assert.That(Targets.Length, Is.EqualTo(48)); Assert.That(Targets.Select(target => target.Id).Distinct().Count(), Is.EqualTo(48));
            var hashes = new[] { Page, Page + ".meta", Hero, Hero + ".meta" }.ToDictionary(path => path, Hash);
            var result = new JObject { ["complete"] = false, ["phase"] = phase, ["sourceGuid"] = Guid, ["sourceHashes"] = JObject.FromObject(hashes), ["frames"] = new JArray(), ["entries"] = new JArray(),
                ["scope"] = "Material4x7=28 own roles plus Selected5x4=20. The five ingredientCount Rects belong to adopted Native24 and are excluded. No quantity popup/slider/header/static24 overlap.",
                ["fixture"] = "Actual EquipmentEnhancementBinder.Refresh with preloaded authority-shaped item/profile/material fields, following existing MailExternalStateEnhancementTests. No ShowAsync, API/HTTP, authority write, click or submit. Card callback outside scope is a no-op. One idle Animate evaluation per state initializes real flash alpha; its canvas callback is detached, so no time animation or sound sequence runs.",
                ["fifthSlot"] = "Actual ordinary branch supports at most4 material rules. The fifth slot is measured but correctly remains empty/disabled in all states; no invented fifth material.",
                ["states"] = JArray.FromObject(new[] { "Empty", "One", "FourLarge", "PartialRules" }), ["families"] = JArray.FromObject(new[] { "Equipment", "Accessory" }) };
            Save(file, result);
            foreach (var size in Sizes)
            {
                using var render = new AnchorRenderScope(size); render.Camera.enabled = false;
                foreach (bool embedded in new[] { false, true })
                {
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(embedded ? Hero : Page); Assert.That(asset, Is.Not.Null);
                    var root = (GameObject)PrefabUtility.InstantiatePrefab(asset, render.Root.transform); BinderState binder = null;
                    try
                    {
                        BindingMap map;
                        if (embedded) { Attach(new HeroInventory(), root); map = root.GetComponent<BindingMap>().Require<BindingMap>("gearEnhancement"); }
                        else map = root.GetComponent<BindingMap>();
                        Activate(map.transform, root.transform); binder = new BinderState(map);
                        var found = Resolve(map); VerifyBindings(map, found);
                        foreach (string family in new[] { "Equipment", "Accessory" }) foreach (string state in new[] { "Empty", "One", "FourLarge", "PartialRules" })
                        {
                            binder.Render(family, state);
                            Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform);
                            yield return null; Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                            string host = embedded ? "Hero" : "Standalone";
                            var frame = new JObject { ["host"] = host, ["width"] = size.x, ["height"] = size.y, ["family"] = family, ["state"] = state,
                                ["root"] = Rect(render, (RectTransform)map.transform), ["visibleRows"] = new JArray(), ["selectedSlots"] = new JArray() };
                            for (int i = 0; i < 4; i++)
                            {
                                var row = map.Require<BindingMap>("row" + i); bool expected = state != "PartialRules" || i < 2;
                                Assert.That(row.gameObject.activeSelf, Is.EqualTo(expected));
                                var count = row.Require<GameText>("quantity"); Assert.That(count.enableAutoSizing, Is.True);
                                if (expected) { Assert.That(count.text, Is.Not.Empty); Assert.That(row.Require<GameText>("name").text, Is.Not.Empty); }
                                ((JArray)frame["visibleRows"]).Add(new JObject { ["index"] = i, ["active"] = row.gameObject.activeInHierarchy, ["name"] = row.Require<GameText>("name").text, ["quantity"] = count.text });
                            }
                            for (int i = 0; i < 5; i++)
                            {
                                bool enabled = map.Require<Image>("ingredient" + i).enabled;
                                bool expected = state == "FourLarge" ? i < 4 : state == "Empty" ? false : i == 0;
                                Assert.That(enabled, Is.EqualTo(expected), "Actual sorted material occupancy");
                                Assert.That(map.Require<GameButton>("remove" + i).interactable, Is.EqualTo(expected));
                                if (expected) Assert.That(map.Require<Image>("ingredient" + i).sprite, Is.Not.Null);
                                ((JArray)frame["selectedSlots"]).Add(new JObject { ["index"] = i, ["enabled"] = enabled, ["sprite"] = Identity(map.Require<Image>("ingredient" + i).sprite) });
                            }
                            ((JArray)result["frames"]).Add(frame);
                            foreach (var target in Targets)
                            {
                                var rect = found[target.Id]; var parent = rect.parent as RectTransform;
                                Assert.That(parent, Is.Not.Null); Assert.That(parent.rect.width, Is.GreaterThan(0)); Assert.That(parent.rect.height, Is.GreaterThan(0));
                                Assert.That(rect.rect.width, Is.GreaterThan(0)); Assert.That(rect.rect.height, Is.GreaterThan(0));
                                ((JArray)result["entries"]).Add(new JObject { ["host"] = host, ["width"] = size.x, ["height"] = size.y, ["family"] = family, ["state"] = state,
                                    ["identity"] = Identity(rect), ["row"] = target.Row, ["index"] = target.Index, ["role"] = target.Role, ["active"] = rect.gameObject.activeInHierarchy,
                                    ["root"] = Rect(render, rect), ["parent"] = Rect(render, parent), ["style"] = Style(render, rect) });
                            }
                            Assert.That(root.GetComponentsInChildren<AudioSource>(true).All(audio => !audio.isPlaying), Is.True);
                            Save(file, result);
                        }
                    }
                    finally { binder?.Dispose(); Object.DestroyImmediate(root); }
                }
            }
            Assert.That(((JArray)result["frames"]).Count, Is.EqualTo(64)); Assert.That(((JArray)result["entries"]).Count, Is.EqualTo(3072));
            Assert.That(((JArray)result["entries"]).Where(entry => (bool)entry["active"]).Any(entry => ((JArray)entry["style"]["glyphs"]).Count > 0), Is.True, "Visible real material labels must generate nonempty glyph geometry.");
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value), "Probe never saves source assets.");
            if (before != null)
            {
                Compare(before, result);
                Assert.That(File.ReadAllBytes(beforeFile), Is.EqualTo(beforeBytes), "Original real Binder Before remains byte-identical.");
                result["beforeCompared"] = true;
            }
            result["complete"] = true; Save(file, result);
        }
        static void Compare(JObject before, JObject after)
        {
            var frames = (JArray)before["frames"]; var actualFrames = (JArray)after["frames"]; Assert.That(actualFrames.Count, Is.EqualTo(frames.Count));
            for (int i = 0; i < frames.Count; i++)
            {
                foreach (string key in new[] { "host", "width", "height", "family", "state", "visibleRows", "selectedSlots" }) Equal(frames[i][key], actualFrames[i][key], "frame/" + i + "/" + key);
                CompareRect((JObject)frames[i]["root"], (JObject)actualFrames[i]["root"], "frame/" + i);
            }
            var entries = (JArray)before["entries"]; var actual = (JArray)after["entries"]; Assert.That(actual.Count, Is.EqualTo(entries.Count));
            for (int i = 0; i < entries.Count; i++)
            {
                string reason = "entry/" + i;
                foreach (string key in new[] { "host", "width", "height", "family", "state", "identity", "row", "index", "role", "active" }) Equal(entries[i][key], actual[i][key], reason + "/" + key);
                CompareRect((JObject)entries[i]["root"], (JObject)actual[i]["root"], reason + "/root");
                CompareRect((JObject)entries[i]["parent"], (JObject)actual[i]["parent"], reason + "/parent");
                var a = (JObject)entries[i]["style"].DeepClone(); var b = (JObject)actual[i]["style"].DeepClone();
                var glyphs = (JArray)a["glyphs"]; var actualGlyphs = (JArray)b["glyphs"]; Assert.That(actualGlyphs.Count, Is.EqualTo(glyphs.Count), reason + "/glyphCount");
                for (int g = 0; g < glyphs.Count; g++)
                {
                    foreach (string field in new[] { "index", "character", "font" }) Equal(glyphs[g][field], actualGlyphs[g][field], reason + "/glyph" + g + "/" + field);
                    Quad((JArray)glyphs[g]["corners"], (JArray)actualGlyphs[g]["corners"], reason + "/glyph" + g);
                }
                a.Remove("glyphs"); b.Remove("glyphs");
                if (a["image"] is JObject ai && b["image"] is JObject bi)
                {
                    Quad((JArray)ai["drawQuad"], (JArray)bi["drawQuad"], reason + "/imageDrawRect"); ai.Remove("drawQuad"); bi.Remove("drawQuad");
                }
                Equal(a, b, reason + "/styles");
                Vector2 anchor = new Vector2((bool)actual[i]["row"] && (string)actual[i]["role"] == "Root" ? 1 : .5f, .5f);
                foreach (string axis in new[] { "x", "y" }) foreach (string field in new[] { "anchorMin", "anchorMax" })
                    Assert.That(actual[i]["root"][field][axis].Value<float>(), Is.EqualTo(axis == "x" ? anchor.x : anchor.y), reason + "/canonical" + field + axis);
            }
        }
        static void CompareRect(JObject before, JObject after, string reason)
        {
            foreach (string field in new[] { "identity", "pivot", "scale", "rotation" }) Equal(before[field], after[field], reason + "/" + field);
            foreach (string axis in new[] { "x", "y" }) Assert.That(Mathf.Abs(before["size"][axis].Value<float>() - after["size"][axis].Value<float>()), Is.LessThanOrEqualTo(.003f), reason + "/size" + axis);
            Quad((JArray)before["corners"], (JArray)after["corners"], reason);
        }
        static void Quad(JArray before, JArray after, string reason)
        {
            Assert.That(after.Count, Is.EqualTo(before.Count), reason + "/quadCount");
            for (int i = 0; i < before.Count; i++)
            {
                var a = new Vector2(before[i]["x"].Value<float>(), before[i]["y"].Value<float>());
                var b = new Vector2(after[i]["x"].Value<float>(), after[i]["y"].Value<float>());
                Assert.That(Vector2.Distance(a, b), Is.LessThanOrEqualTo(.003f), reason + "/corner" + i);
            }
        }
        // JSON loads Single as Double. Normalize numeric float fields back to the exact
        // source Single representation; this changes no geometric or font tolerance.
        static JToken Normalize(JToken value)
        {
            if (value is JObject obj) { var result = new JObject(); foreach (var property in obj.Properties()) result[property.Name] = Normalize(property.Value); return result; }
            if (value is JArray array) return new JArray(array.Select(Normalize));
            return value.Type == JTokenType.Float ? new JValue((double)value.Value<float>()) : value.DeepClone();
        }
        static void Equal(JToken a, JToken b, string reason) => Assert.That(JToken.DeepEquals(Normalize(a), Normalize(b)), Is.True, reason);
        static Dictionary<string, RectTransform> Resolve(BindingMap map)
        {
            var values = map.GetComponentsInChildren<RectTransform>(true).Select(rect => new { Rect = rect, Id = Identity(rect) }).Where(value => (string)value.Id["guid"] == Guid).ToArray();
            return Targets.ToDictionary(target => target.Id, target => { var matches = values.Where(value => (string)value.Id["fileID"] == target.Id).ToArray(); Assert.That(matches.Length, Is.EqualTo(1), target.Id); return matches[0].Rect; });
        }
        static void VerifyBindings(BindingMap map, Dictionary<string, RectTransform> found)
        {
            foreach (var target in Targets)
            {
                Object value;
                if (target.Row)
                {
                    var row = map.Require<BindingMap>("row" + target.Index);
                    value = target.Role == "Root" ? row.transform : target.Role == "Icon" ? row.Require<Image>("icon").transform :
                        target.Role == "Quality" ? found[target.Id] : row.Require<GameText>(target.Role == "Name" ? "name" : target.Role == "Experience" ? "experience" : target.Role == "Quantity" ? "quantity" : "quantityLabel").transform;
                    Assert.That(target.Role == "Root" || found[target.Id].parent == row.transform, Is.True);
                }
                else value = target.Role == "Root" ? map.Require<GameButton>("remove" + target.Index).transform : map.Require<Image>((target.Role == "Icon" ? "ingredient" : target.Role == "Quality" ? "ingredientQuality" : "ingredientFlash") + target.Index).transform;
                Assert.That(Identity(value)["fileID"].Value<string>(), Is.EqualTo(target.Id), "Actual binding must resolve the exact original native source identity.");
            }
        }
        sealed class BinderState : IDisposable
        {
            readonly BindingScope scope = new BindingScope(CancellationToken.None);
            readonly object binder; readonly Type type;
            internal BinderState(BindingMap map)
            {
                var view = (EquipmentEnhancement)Activator.CreateInstance(typeof(EquipmentEnhancement), Hidden, null, new object[] { map }, null);
                type = typeof(EquipmentEnhancement).Assembly.GetType("AstralOath.Client.Home.EquipmentEnhancementBinder", true);
                binder = Activator.CreateInstance(type, Hidden, null, new object[] { view, scope, new Labels(), null,
                    (Action)(() => { }), (Action<EquipmentInventorySnapshot>)(_ => { }), (Action<EquipmentItemCardBinder, EquipmentInventoryItem>)((_, __) => { }),
                    (Func<EquipmentInventoryItem, string>)(_ => "Fixture"), (Func<EquipmentStatValue, Sprite>)(_ => null), (Func<EquipmentStatValue, string>)(stat => stat.value.ToString()),
                    (Func<EquipmentInventoryItem, string>)(_ => "Fixture"), (Func<EquipmentInventoryItem, string>)(_ => "Fixture") }, null);
                Canvas.willRenderCanvases -= (Canvas.WillRenderCanvases)Delegate.CreateDelegate(typeof(Canvas.WillRenderCanvases), binder, type.GetMethod("Animate", Hidden));
            }
            void Set(string name, object value) => type.GetField(name, Hidden).SetValue(binder, value);
            internal void Render(string family, string state)
            {
                string suffix = family == "Equipment" ? "e" : "j", slot = family == "Equipment" ? "boots" : "ring";
                var rules = new[] { "1", "2", "4", "6" }.Select((tier, i) => new EquipmentEnhancementMaterialRule { id = "ma_est" + tier + suffix, slots = new[] { slot }, experience = (i + 1) * 100, goldPerUnit = 10 }).ToArray();
                var item = new EquipmentInventoryItem { instanceId = "MaterialGeometry", slot = slot, setId = "critical", grade = "epic", itemLevel = 85, enhancementSupported = true,
                    mainStat = new EquipmentStatValue { kind = "healthPct", value = 1200 }, substats = Array.Empty<EquipmentStatValue>() };
                var snapshot = new EquipmentInventorySnapshot { version = 1, items = new[] { item }, materials = new EquipmentEnhancementBalances { gold = 1000000000000,
                    items = rules.Select(rule => new EquipmentEnhancementBalance { kind = rule.id, quantity = state == "Empty" ? 0 : state == "FourLarge" ? 1234567 : 40 }).ToArray() } };
                Set("target", item); Set("inventory", snapshot);
                Set("profile", new EquipmentEnhancementProfile { supported = true, slot = slot, grade = "epic", itemLevel = 85, mainKind = "healthPct",
                    mainValues = Enumerable.Range(0, 16).Select(i => 1200 + i * 200).ToArray(), xpThresholds = Enumerable.Range(0, 16).Select(i => (long)i * 1000000000000).ToArray() });
                Set("materials", state == "PartialRules" ? rules.Take(2).ToArray() : rules);
                var selected = (Dictionary<string, int>)type.GetField("selected", Hidden).GetValue(binder); selected.Clear();
                if (state == "One") selected[rules[0].id] = 1;
                if (state == "PartialRules") selected[rules[1].id] = 1;
                if (state == "FourLarge") foreach (var rule in rules) selected[rule.id] = 99999;
                type.GetMethod("Refresh", Hidden).Invoke(binder, null);
                Set("idleStart", Time.unscaledTime); type.GetMethod("Animate", Hidden).Invoke(binder, null);
            }
            public void Dispose() => scope.Dispose();
        }
        sealed class Labels : ILocaleService
        {
            [Serializable] sealed class Row { public string key, text; }
            [Serializable] sealed class Data { public Row[] rows; }
            readonly Dictionary<string, string> values = JsonUtility.FromJson<Data>(global::AstralOath.Editor.NameFiles.ReadAllText("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json")).rows.ToDictionary(row => row.key, row => row.text);
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => values.TryGetValue(key, out string value) ? value : key;
        }
        static void Attach(UIBaseView view, GameObject root) => typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(view, new object[] { root });
        static void Activate(Transform node, Transform root) { while (node) { node.gameObject.SetActive(true); if (node == root) break; node = node.parent; } }
        static JObject Identity(Object value)
        {
            if (!value) return new JObject { ["guid"] = "", ["fileID"] = "" };
            var original = PrefabUtility.GetCorrespondingObjectFromOriginalSource(value);
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original ? original : value, out string guid, out long id)) return new JObject { ["guid"] = "", ["fileID"] = "" };
            return new JObject { ["guid"] = guid, ["fileID"] = id.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }
        static JObject V(Vector2 value) => new JObject { ["x"] = value.x, ["y"] = value.y };
        static JObject Rect(AnchorRenderScope scope, RectTransform rect) => new JObject { ["identity"] = Identity(rect), ["size"] = V(rect.rect.size), ["anchorMin"] = V(rect.anchorMin), ["anchorMax"] = V(rect.anchorMax),
            ["position"] = V(rect.anchoredPosition), ["sizeDelta"] = V(rect.sizeDelta), ["pivot"] = V(rect.pivot), ["scale"] = new JArray(rect.localScale.x, rect.localScale.y, rect.localScale.z),
            ["rotation"] = new JArray(rect.localRotation.x, rect.localRotation.y, rect.localRotation.z, rect.localRotation.w), ["corners"] = new JArray(scope.Corners(rect).Select(V)) };
        static JObject Style(AnchorRenderScope scope, RectTransform rect)
        {
            var text = rect.GetComponent<TMP_Text>(); var image = rect.GetComponent<Image>(); var glyphs = new JArray();
            if (text && text.gameObject.activeInHierarchy)
            {
                text.ForceMeshUpdate();
                for (int i = 0; i < text.textInfo.characterCount; i++)
                {
                    var c = text.textInfo.characterInfo[i]; if (!c.isVisible) continue;
                    glyphs.Add(new JObject { ["index"] = i, ["character"] = c.character.ToString(), ["font"] = Identity(c.fontAsset), ["corners"] = new JArray(new[] { c.vertex_BL.position, c.vertex_TL.position, c.vertex_TR.position, c.vertex_BR.position }
                        .Select(point => V(RectTransformUtility.WorldToScreenPoint(scope.Camera, text.transform.TransformPoint(point))))) });
                }
            }
            return new JObject { ["glyphs"] = glyphs,
                ["text"] = text ? new JObject { ["content"] = text.text, ["fontSize"] = text.fontSize, ["autoSize"] = text.enableAutoSizing, ["fontSizeMin"] = text.fontSizeMin, ["fontSizeMax"] = text.fontSizeMax,
                    ["font"] = Identity(text.font), ["material"] = Identity(text.fontSharedMaterial), ["style"] = (int)text.fontStyle, ["color"] = Color(text.color) } : null,
                ["image"] = image ? new JObject { ["sprite"] = Identity(image.sprite), ["enabled"] = image.enabled, ["preserveAspect"] = image.preserveAspect, ["type"] = (int)image.type,
                    ["material"] = Identity(image.material), ["color"] = Color(image.color), ["raycast"] = image.raycastTarget, ["pixelsPerUnitMultiplier"] = image.pixelsPerUnitMultiplier, ["drawQuad"] = DrawQuad(scope, image) } : null };
        }
        static JArray Color(UnityEngine.Color value) => new JArray(value.r, value.g, value.b, value.a);
        static JArray DrawQuad(AnchorRenderScope scope, Image image)
        {
            if (!image.enabled || !image.gameObject.activeInHierarchy || !image.sprite) return new JArray();
            var r = image.GetPixelAdjustedRect();
            if (image.type == Image.Type.Simple && image.preserveAspect)
            {
                float aspect = image.sprite.rect.width / image.sprite.rect.height;
                if (aspect > r.width / r.height) { float h = r.width / aspect; r.y += (r.height - h) * image.rectTransform.pivot.y; r.height = h; }
                else { float w = r.height * aspect; r.x += (r.width - w) * image.rectTransform.pivot.x; r.width = w; }
            }
            return new JArray(new[] { new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax), new Vector2(r.xMax, r.yMax), new Vector2(r.xMax, r.yMin) }
                .Select(point => V(RectTransformUtility.WorldToScreenPoint(scope.Camera, image.transform.TransformPoint(point)))));
        }
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath, "..", path)))).Replace("-", "").ToLowerInvariant(); }
        static void Save(string path, JObject data) => File.WriteAllText(path, data.ToString());
    }
}
#endif
