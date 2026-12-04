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
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class EnhanceLastProbe
    {
        const string Page = "Assets/Game/Modules/Home/Res/Prefab/EquipmentEnhancement.prefab";
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Guid = "13c818b709820cb40b851e0c3ff4887d";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type Shared = typeof(EnhanceMatProbe);
        static readonly string[] Ids = {
            "2139637044976334424", "718520610315997743", "9104310966700193252", "6370937944370745035", "2388336219899633799", "8292324911011427510", "2957784414295888421", "2309132538713877125", "6562305349837774904", "165434760112089384", "2862061723329824967", "3225608858967773525", "1043336270685662683", "6274581377397168109", "7024782442627974393", "8802399423717708117", "40101625266021586", "8164618240823650295", "8334250297777287024", "1206750901419678384", "5115916994179720441", "7832259888194136857", "477522406023069201", "9074844048829087899", "8571710911777708476", "5659262165894428500", "1521254763687175116", "809953941430768265", "8213120492105644506", "4960244725969162988", "8917256887970016054", "276414556576753492", "7519264264790842662", "1296562491282711786", "6843276020176456175", "3928887903211368432", "7151642472362263898", "6700591267199786550", "7956310050070079033", "2468649879905570268", "4587779346283274129", "2530834678720898593", "3116258708698466943", "2309181940753960739", "5720964389099387963", "1511214919005952574", "4431017876185079346"
        };
        static readonly string[] ZeroWidth = { "40101625266021586", "2468649879905570268", "477522406023069201" };
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(2464,1200), new Vector2Int(3440,1440), new Vector2Int(1280,1080) };
        static readonly int[] Quantities = { 0, 5, 10, 0, 10 };
        static readonly float[] Idle = { 0, 3.5f, 10, 22.5f, 10 };
        static readonly float[] Sweep = { -1, .35f, .816f, 1.025f, 1.1f };

        [UnityTest, Timeout(180000)]
        public IEnumerator LastRolesAndNativeAnimationOwnersAcrossBothEntries()
        {
            Assert.That(Application.isPlaying, Is.True);
            string output = Environment.GetEnvironmentVariable("ASTRAL_ENHANCE_LAST_QA"); Assert.That(output, Is.Not.Null.And.Not.Empty);
            string phase = Environment.GetEnvironmentVariable("ASTRAL_ENHANCE_LAST_PHASE") ?? "Before"; Assert.That(phase, Is.EqualTo("Before").Or.EqualTo("After"));
            string file = Path.Combine(output, phase, "Geometry.json"); Assert.That(File.Exists(file), Is.False); Directory.CreateDirectory(Path.GetDirectoryName(file));
            string beforeFile = Path.Combine(output, "Before", "Geometry.json"); byte[] beforeBytes = phase == "After" ? File.ReadAllBytes(beforeFile) : null;
            var before = beforeBytes == null ? null : JObject.Parse(System.Text.Encoding.UTF8.GetString(beforeBytes).TrimStart('\uFEFF'));
            if (before != null) Assert.That((bool)before["complete"], Is.True);
            Assert.That(Ids.Distinct().Count(), Is.EqualTo(47));
            var hashes = new[] { Page, Page + ".meta", Hero, Hero + ".meta" }.ToDictionary(path => path, Hash);
            var result = new JObject { ["complete"] = false, ["phase"] = phase, ["sourceGuid"] = Guid, ["sourceHashes"] = JObject.FromObject(hashes), ["frames"] = new JArray(), ["entries"] = new JArray(),
                ["targets"] = JArray.FromObject(Ids), ["scope"] = "47 remaining own source Rects. Two authored zero-width divider origins and one zero-size rune origin are explicit cases. No resource-catalog nodes are counted as animation/layout exemptions.",
                ["fixture"] = "Actual Binder.Refresh, Animate and UpdateResultSweeps with authority-shaped local snapshot. Production static StatValue delegate and existing locale/measurement helpers reused. Real Panels fade is awaited. No ShowAsync/HTTP, submit, reward, sound or PNG. Time samples are manually evaluated, not a claim about rendered pixels or a full animation playback.",
                ["states"] = JArray.FromObject(new[] { "IdleEmpty", "HalfSweep10", "FullSweep24", "LastSweep30", "SweepClosed" }),
                ["pureCatalogProof"] = "Builder creates MaterialArtCatalog inactive, zero-size; Binder.MaterialIcon reads only its Image.sprite. Probe checks all12 resource references remain inactive under that same zero-size catalog. It is separate from active rune and RawSweep owners." };
            Save(file, result);
            // Real result sweeps start after the reveal. Their negative start sentinel
            // must not be fabricated by subtracting an elapsed sample from startup0.
            while (Time.unscaledTime < 1.2f) yield return null;
            foreach (var size in Sizes)
            {
                using var render = new AnchorRenderScope(size); render.Camera.enabled = false;
                foreach (bool embedded in new[] { false, true })
                {
                    var root = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(embedded ? Hero : Page), render.Root.transform);
                    State fixture = null;
                    try
                    {
                        BindingMap map;
                        if (embedded) { typeof(UIBaseView).GetMethod("Attach", Hidden).Invoke(new HeroInventory(), new object[] { root }); map = root.GetComponent<BindingMap>().Require<BindingMap>("gearEnhancement"); }
                        else map = root.GetComponent<BindingMap>();
                        for (Transform node = map.transform; node; node = node.parent) { node.gameObject.SetActive(true); if (node == root.transform) break; }
                        fixture = new State(map);
                        var candidates = map.GetComponentsInChildren<RectTransform>(true).Select(rect => new { Rect = rect, Id = Identity(rect) }).Where(value => (string)value.Id["guid"] == Guid).ToArray();
                        var targets = Ids.ToDictionary(id => id, id => { var found = candidates.Where(value => (string)value.Id["fileID"] == id).ToArray(); Assert.That(found.Length, Is.EqualTo(1), id); return found[0].Rect; });
                        var catalog = (RectTransform)map.Require<Image>("materialArt_equip_0").transform.parent;
                        Assert.That(catalog.gameObject.activeSelf, Is.False); Assert.That(catalog.rect.size, Is.EqualTo(Vector2.zero));
                        var catalogRefs = new JArray();
                        foreach (string key in new[] { "materialArt_equip_", "materialArt_acce_", "materialQuality" }) for (int i = 0; i < 4; i++)
                        {
                            var image = map.Require<Image>(key + i); Assert.That(image.transform.parent, Is.SameAs(catalog)); Assert.That(image.gameObject.activeInHierarchy, Is.False); Assert.That(image.sprite, Is.Not.Null);
                            catalogRefs.Add(new JObject { ["key"] = key + i, ["image"] = Identity(image), ["sprite"] = Identity(image.sprite) });
                        }
                        for (int state = 0; state < Quantities.Length; state++)
                        {
                            var visible = fixture.Auto(state == 2 || state == 3); float deadline = Time.realtimeSinceStartup + 3;
                            while (!visible.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                            Assert.That(visible.IsCompleted, Is.True); Assert.That(visible.GetAwaiter().GetResult(), Is.True);
                            Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)root.transform); yield return null; Canvas.ForceUpdateCanvases();
                            fixture.Render(state); Canvas.ForceUpdateCanvases();
                            string host = embedded ? "Hero" : "Standalone";
                            var fill = map.Require<RectTransform>("fill"); float expectedFill = Quantities[state] / 10f;
                            Assert.That(fill.localScale.x, Is.EqualTo(expectedFill)); Assert.That(fill.pivot, Is.EqualTo(new Vector2(0, .5f)));
                            var frame = new JObject { ["host"] = host, ["width"] = size.x, ["height"] = size.y, ["state"] = state, ["quantity"] = Quantities[state], ["fill"] = fill.localScale.x,
                                ["idleSample"] = Idle[state], ["sweepElapsed"] = Sweep[state], ["root"] = Rect(render, (RectTransform)map.transform), ["runes"] = new JArray(), ["sweeps"] = new JArray(), ["controls"] = new JArray(),
                                ["catalog"] = new JObject { ["rect"] = Rect(render, catalog), ["active"] = catalog.gameObject.activeInHierarchy, ["references"] = catalogRefs.DeepClone() } };
                            var dial = targets["477522406023069201"];
                            Assert.That(dial.rect.size, Is.EqualTo(Vector2.zero));
                            foreach (var pair in new[] { ("star_01", 8f), ("star_02", -7f), ("star_03", 10f), ("panta_in", -9f), ("stone", 23f) })
                            {
                                var pivot = map.Require<RectTransform>(pair.Item1); Assert.That(pivot.parent, Is.SameAs(dial)); Assert.That(pivot.rect.size, Is.EqualTo(Vector2.zero));
                                Assert.That(Mathf.Abs(Mathf.DeltaAngle(pivot.localEulerAngles.z, Idle[state] * pair.Item2)), Is.LessThan(.002f));
                            }
                            foreach (var image in dial.GetComponentsInChildren<Image>(true))
                            {
                                Assert.That(image.rectTransform.rect.width, Is.GreaterThan(0)); Assert.That(image.rectTransform.rect.height, Is.GreaterThan(0));
                                ((JArray)frame["runes"]).Add(new JObject { ["identity"] = Identity(image), ["pivot"] = Rect(render, (RectTransform)image.transform.parent), ["root"] = Rect(render, image.rectTransform), ["style"] = Style(render, image.rectTransform) });
                            }
                            for (int i = 0; i < 5; i++)
                            {
                                var image = map.Require<RawImage>(i < 4 ? "subSweep" + i : "scoreSweep"); bool expected = state > 0 && state < 4;
                                Assert.That(image.enabled, Is.EqualTo(expected)); Assert.That(image.rectTransform.pivot, Is.EqualTo(new Vector2(.5f, 1f / 3f)));
                                int cell = state == 1 ? 10 : state == 2 ? 24 : 30;
                                if (expected) Assert.That(image.uvRect, Is.EqualTo(new UnityEngine.Rect(cell % 8 / 8f, 1 - (cell / 8 + 1) / 4f, .125f, .25f)));
                                ((JArray)frame["sweeps"]).Add(new JObject { ["identity"] = Identity(image), ["enabled"] = image.enabled, ["root"] = Rect(render, image.rectTransform), ["texture"] = Identity(image.texture), ["material"] = Identity(image.material),
                                    ["uv"] = new JArray(image.uvRect.x, image.uvRect.y, image.uvRect.width, image.uvRect.height) });
                            }
                            foreach (string key in new[] { "back", "auto", "clear", "submit", "powderOnly", "auto3", "auto6", "auto9", "auto12", "auto15" })
                            {
                                var control = map.Require<GameButton>(key); ((JArray)frame["controls"]).Add(new JObject { ["key"] = key, ["identity"] = Identity(control), ["active"] = control.gameObject.activeInHierarchy,
                                    ["root"] = Rect(render, (RectTransform)control.transform), ["labels"] = new JArray(control.GetComponentsInChildren<GameText>(true).Select(text => new JObject { ["identity"] = Identity(text), ["style"] = Style(render, text.rectTransform) })) });
                            }
                            ((JArray)result["frames"]).Add(frame);
                            foreach (var target in targets)
                            {
                                var rect = target.Value; var parent = (RectTransform)rect.parent;
                                Assert.That(parent.rect.width, Is.GreaterThan(0)); Assert.That(parent.rect.height, Is.GreaterThan(0));
                                if (ZeroWidth.Contains(target.Key)) Assert.That(rect.rect.width, Is.EqualTo(0)); else { Assert.That(rect.rect.width, Is.GreaterThan(0)); Assert.That(rect.rect.height, Is.GreaterThan(0)); }
                                ((JArray)result["entries"]).Add(new JObject { ["host"] = host, ["width"] = size.x, ["height"] = size.y, ["state"] = state, ["identity"] = Identity(rect), ["active"] = rect.gameObject.activeInHierarchy,
                                    ["root"] = Rect(render, rect), ["parent"] = Rect(render, parent), ["style"] = Style(render, rect) });
                            }
                            Assert.That(root.GetComponentsInChildren<AudioSource>(true).All(audio => !audio.isPlaying), Is.True); Save(file, result);
                        }
                    }
                    finally { fixture?.Dispose(); Object.DestroyImmediate(root); }
                }
            }
            Assert.That(((JArray)result["frames"]).Count, Is.EqualTo(40)); Assert.That(((JArray)result["entries"]).Count, Is.EqualTo(1880));
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value));
            if (before != null)
            {
                Compare(before, result);
                Assert.That(File.ReadAllBytes(beforeFile), Is.EqualTo(beforeBytes), "Original47 Before is immutable.");
                result["beforeCompared"] = true;
            }
            result["complete"] = true; Save(file, result);
        }
        static void Compare(JObject before, JObject after)
        {
            var a = (JArray)before["entries"]; var b = (JArray)after["entries"]; Assert.That(b.Count, Is.EqualTo(a.Count));
            foreach (var pair in a.Zip(b, (old, actual) => new { Old = old, Actual = actual }))
            {
                string key = pair.Old["identity"]["fileID"].Value<string>();
                foreach (string field in new[] { "host", "width", "height", "state", "identity", "active" }) Equal(pair.Old[field], pair.Actual[field], key + "/" + field);
                CompareRect((JObject)pair.Old["root"], (JObject)pair.Actual["root"], key + "/root"); CompareRect((JObject)pair.Old["parent"], (JObject)pair.Actual["parent"], key + "/parent");
                CompareStyle((JObject)pair.Old["style"], (JObject)pair.Actual["style"], key, false);
                var left = new[] { "5659262165894428500", "6700591267199786550", "6562305349837774904" };
                var right = new[] { "7956310050070079033", "809953941430768265", "2957784414295888421", "6843276020176456175", "2309132538713877125", "5720964389099387963" };
                var min = new Vector2(left.Contains(key) ? 0 : right.Contains(key) ? 1 : .5f, .5f); var max = min;
                if (key == "3116258708698466943") { min = new Vector2(1, 0); max = Vector2.one; }
                foreach (string axis in new[] { "x", "y" })
                {
                    Assert.That(pair.Actual["root"]["anchorMin"][axis].Value<float>(), Is.EqualTo(axis == "x" ? min.x : min.y), key + "/canonicalMin" + axis);
                    Assert.That(pair.Actual["root"]["anchorMax"][axis].Value<float>(), Is.EqualTo(axis == "x" ? max.x : max.y), key + "/canonicalMax" + axis);
                }
            }
            a = (JArray)before["frames"]; b = (JArray)after["frames"]; Assert.That(b.Count, Is.EqualTo(a.Count));
            for (int i = 0; i < a.Count; i++)
            {
                string reason = "frame/" + i;
                foreach (string field in new[] { "host", "width", "height", "state", "quantity", "fill", "idleSample", "sweepElapsed" }) Equal(a[i][field], b[i][field], reason + "/" + field);
                CompareRect((JObject)a[i]["root"], (JObject)b[i]["root"], reason);
                foreach (string field in new[] { "active", "references" }) Equal(a[i]["catalog"][field], b[i]["catalog"][field], reason + "/catalog/" + field);
                CompareRect((JObject)a[i]["catalog"]["rect"], (JObject)b[i]["catalog"]["rect"], reason + "/catalog");
                foreach (string group in new[] { "runes", "sweeps", "controls" })
                {
                    var old = (JArray)a[i][group]; var actual = (JArray)b[i][group]; Assert.That(actual.Count, Is.EqualTo(old.Count), reason + "/" + group);
                    for (int n = 0; n < old.Count; n++)
                    {
                        string name = reason + "/" + group + n;
                        foreach (string field in new[] { "identity", "key", "active", "enabled", "texture", "material", "uv" }) if (old[n][field] != null) Equal(old[n][field], actual[n][field], name + "/" + field);
                        CompareRect((JObject)old[n]["root"], (JObject)actual[n]["root"], name);
                        if (group == "runes")
                        {
                            // Their Binder-owned parent rotation is already asserted against
                            // each native idle sample. Compare world geometry with the original
                            // .003 threshold rather than exact time-derived quaternion bits.
                            var p = (JObject)old[n]["pivot"].DeepClone(); var q = (JObject)actual[n]["pivot"].DeepClone();
                            q["rotation"] = p["rotation"].DeepClone(); CompareRect(p, q, name + "/pivot");
                            CompareStyle((JObject)old[n]["style"], (JObject)actual[n]["style"], name, true);
                        }
                        if (group == "controls")
                        {
                            var oldLabels = (JArray)old[n]["labels"]; var labels = (JArray)actual[n]["labels"]; Assert.That(labels.Count, Is.EqualTo(oldLabels.Count));
                            for (int label = 0; label < labels.Count; label++) { Equal(oldLabels[label]["identity"], labels[label]["identity"], name + "/labelIdentity"); CompareStyle((JObject)oldLabels[label]["style"], (JObject)labels[label]["style"], name + "/label" + label, false); }
                        }
                    }
                }
            }
        }
        static void CompareStyle(JObject before, JObject after, string reason, bool animatedAlpha)
        {
            var a = (JObject)before.DeepClone(); var b = (JObject)after.DeepClone(); var glyphs = (JArray)a["glyphs"]; var actual = (JArray)b["glyphs"];
            Assert.That(actual.Count, Is.EqualTo(glyphs.Count), reason + "/glyphCount");
            for (int i = 0; i < glyphs.Count; i++)
            {
                foreach (string field in new[] { "index", "character", "font" }) Equal(glyphs[i][field], actual[i][field], reason + "/glyph" + i + "/" + field);
                Quad((JArray)glyphs[i]["corners"], (JArray)actual[i]["corners"], reason + "/glyph" + i);
            }
            a.Remove("glyphs"); b.Remove("glyphs");
            if (a["image"] is JObject ai && b["image"] is JObject bi)
            {
                Quad((JArray)ai["drawQuad"], (JArray)bi["drawQuad"], reason + "/drawRect"); ai.Remove("drawQuad"); bi.Remove("drawQuad");
                if (animatedAlpha)
                {
                    Assert.That(Mathf.Abs(ai["color"][3].Value<float>() - bi["color"][3].Value<float>()), Is.LessThanOrEqualTo(.00001f), reason + "/nativeTimedAlpha");
                    bi["color"][3] = ai["color"][3].DeepClone();
                }
            }
            Equal(a, b, reason + "/styles");
        }
        static void Equal(JToken a, JToken b, string reason) => Shared.GetMethod("Equal", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { a, b, reason });
        static void Quad(JArray a, JArray b, string reason) => Shared.GetMethod("Quad", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { a, b, reason });
        static void CompareRect(JObject a, JObject b, string reason) => Shared.GetMethod("CompareRect", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { a, b, reason });
        sealed class State : IDisposable
        {
            readonly BindingScope scope = new BindingScope(CancellationToken.None);
            readonly BindingMap map; readonly object binder; readonly Type type;
            readonly Dictionary<string, int> selected;
            internal State(BindingMap map)
            {
                this.map = map;
                var locale = (ILocaleService)Activator.CreateInstance(Shared.GetNestedType("Labels", BindingFlags.NonPublic), true);
                var view = (EquipmentEnhancement)Activator.CreateInstance(typeof(EquipmentEnhancement), Hidden, null, new object[] { map }, null);
                type = typeof(EquipmentEnhancement).Assembly.GetType("AstralOath.Client.Home.EquipmentEnhancementBinder", true);
                var inventoryType = typeof(EquipmentEnhancement).Assembly.GetType("AstralOath.Client.Home.EquipmentInventoryBinder", true);
                var formatter = (Func<EquipmentStatValue, string>)Delegate.CreateDelegate(typeof(Func<EquipmentStatValue, string>), inventoryType.GetMethod("StatValue", BindingFlags.Static | BindingFlags.NonPublic));
                Sprite Art(string name) => global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<Sprite>("Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment/" + name + ".png");
                void Card(EquipmentItemCardBinder card, EquipmentInventoryItem item) => card.Set(Art("icon_eq_boot_arena026"), Art("_itembg_equip_5"), Art("icon_set_cri"), Art("cm_icon_stat_max_hp"), null, item.itemLevel, item.enhanceLevel, formatter(item.mainStat));
                binder = Activator.CreateInstance(type, Hidden, null, new object[] { view, scope, locale, null, (Action)(() => { }), (Action<EquipmentInventorySnapshot>)(_ => { }),
                    (Action<EquipmentItemCardBinder, EquipmentInventoryItem>)Card,
                    (Func<EquipmentInventoryItem, string>)(item => GameText.Format(locale, "home.gear.title", locale.Resolve("home.gear." + item.slot))),
                    (Func<EquipmentStatValue, Sprite>)(_ => Art("cm_icon_stat_max_hp")), formatter,
                    (Func<EquipmentInventoryItem, string>)(item => locale.Resolve("home.gear." + item.grade) + locale.Resolve("home.gear." + item.slot)),
                    (Func<EquipmentInventoryItem, string>)(_ => locale.Resolve("home.gear.criticalSet") + " (0/2)") }, null);
                Canvas.willRenderCanvases -= (Canvas.WillRenderCanvases)Delegate.CreateDelegate(typeof(Canvas.WillRenderCanvases), binder, type.GetMethod("Animate", Hidden));
                var item = new EquipmentInventoryItem { instanceId = "LastGeometry", slot = "boots", setId = "critical", grade = "epic", itemLevel = 85, enhancementSupported = true,
                    mainStat = new EquipmentStatValue { kind = "healthPct", value = 1200 }, substats = new[] { new EquipmentStatValue { kind = "attack", value = 34 }, new EquipmentStatValue { kind = "critChanceBp", value = 400 },
                        new EquipmentStatValue { kind = "defensePct", value = 500 }, new EquipmentStatValue { kind = "critDamageBp", value = 700 } } };
                Set("target", item); Set("inventory", new EquipmentInventorySnapshot { version = 1, items = new[] { item }, materials = new EquipmentEnhancementBalances { gold = 1000000,
                    items = new[] { new EquipmentEnhancementBalance { kind = "ma_est1e", quantity = 40 } } } });
                Set("profile", new EquipmentEnhancementProfile { supported = true, mainValues = Enumerable.Range(0, 16).Select(i => 1200 + i * 200).ToArray(), xpThresholds = Enumerable.Range(0, 16).Select(i => (long)i * 1000).ToArray() });
                Set("materials", new[] { new EquipmentEnhancementMaterialRule { id = "ma_est1e", slots = new[] { "boots" }, experience = 100, goldPerUnit = 10 } });
                selected = (Dictionary<string, int>)Get("selected");
            }
            object Get(string name) => type.GetField(name, Hidden).GetValue(binder);
            void Set(string name, object value) => type.GetField(name, Hidden).SetValue(binder, value);
            internal Task<bool> Auto(bool visible) => ((UIPanelBase.Panels)Get("panels")).SetVisibleAsync(map.Require<GameObject>("autoPopup"), visible);
            internal void Render(int state)
            {
                selected.Clear(); if (Quantities[state] > 0) selected["ma_est1e"] = Quantities[state];
                type.GetMethod("Refresh", Hidden).Invoke(binder, null);
                Set("idleStart", Time.unscaledTime - Idle[state]); Set("resultSweepStart", Sweep[state] < 0 ? -1f : Time.unscaledTime - Sweep[state]);
                var rows = (bool[])Get("resultSweepRows"); for (int i = 0; i < rows.Length; i++) rows[i] = true; Set("resultSweepScore", true);
                type.GetMethod("Animate", Hidden).Invoke(binder, null);
            }
            public void Dispose() => scope.Dispose();
        }
        static JObject Identity(Object value) => (JObject)Shared.GetMethod("Identity", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { value });
        static JObject Rect(AnchorRenderScope scope, RectTransform rect) => (JObject)Shared.GetMethod("Rect", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { scope, rect });
        static JObject Style(AnchorRenderScope scope, RectTransform rect) => (JObject)Shared.GetMethod("Style", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { scope, rect });
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath, "..", path)))).Replace("-", "").ToLowerInvariant(); }
        static void Save(string path, JObject data) => File.WriteAllText(path, data.ToString());
    }
}
#endif
