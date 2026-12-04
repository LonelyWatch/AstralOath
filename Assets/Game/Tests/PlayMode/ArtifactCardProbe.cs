#if UNITY_EDITOR
using System;
using System.Collections;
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
    public sealed class ArtifactCardProbe
    {
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Card = "Assets/Game/Modules/Home/Res/Prefab/ArtifactInventoryCard.prefab";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly Type Up = typeof(ArtifactUpProbe), Mat = typeof(EnhanceMatProbe);
        static readonly string[] Ids = (string[])Up.GetField("CardIds", Static).GetValue(null);
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(2464,1200), new Vector2Int(3440,1440), new Vector2Int(1280,1080) };

        [UnityTest, Timeout(180000)]
        public IEnumerator NativeCardContextsReuseV3AndAddWearerAndHeroPicker()
        {
            string folder = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_CARD_QA"), referencePath = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_CARD_REF");
            Assert.That(folder, Is.Not.Null.And.Not.Empty); Assert.That(referencePath, Is.Not.Null.And.Not.Empty);
            string dataPath = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_CARD_DATA"); Assert.That(dataPath, Is.Not.Null.And.Not.Empty);
            using var data = new NarrowAssets(dataPath); Assert.That(Path.GetFullPath(referencePath), Is.EqualTo(data.ReferencePath).IgnoreCase);
            Assert.That(Hash(referencePath), Is.EqualTo(data.ReferenceHash));
            string single = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_CARD_SIZE");
            var sizes = string.IsNullOrEmpty(single) ? Sizes : Sizes.Where(size => size.x + "x" + size.y == single).ToArray();
            Assert.That(sizes.Length, Is.EqualTo(string.IsNullOrEmpty(single) ? 4 : 1), "Use an original declared ratio, never a fabricated substitute.");
            string phase = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_CARD_PHASE") ?? "Before"; Assert.That(phase, Is.EqualTo("Before").Or.EqualTo("After"));
            string file = Path.Combine(folder, phase, "Geometry.json"); Assert.That(File.Exists(file), Is.False); Directory.CreateDirectory(Path.GetDirectoryName(file));
            string beforeFile = Path.Combine(folder, "Before", "Geometry.json"); byte[] beforeBytes = phase == "After" ? File.ReadAllBytes(beforeFile) : null;
            var before = beforeBytes == null ? null : JObject.Parse(System.Text.Encoding.UTF8.GetString(beforeBytes).TrimStart('\uFEFF'));
            var reference = JObject.Parse(File.ReadAllText(referencePath)); Assert.That((bool)reference["complete"], Is.True); Assert.That(((JArray)reference["bagCards"]).Count, Is.EqualTo(4)); Assert.That(((JArray)reference["frames"]).Count, Is.EqualTo(28));
            string referenceHash = Hash(referencePath); Assert.That(data.OriginHash, Is.EqualTo("810f9e02e114cd2a27a72d534bf1713f540b7cf2bf5d46090e6b06a1959a343f"));
            ValidateScope(phase);
            if (before != null) Assert.That((bool)before["complete"], Is.True);
            ((IDictionary)Up.GetField("Sources", Static).GetValue(null)).Clear();
            var hashes = new[] { Hero, Hero + ".meta", Card, Card + ".meta" }.ToDictionary(path => path, Hash);
            var result = new JObject { ["phase"] = phase, ["complete"] = false, ["sourceHashes"] = JObject.FromObject(hashes), ["referencePath"] = referencePath, ["referenceSHA256"] = referenceHash, ["originalReferenceSHA256"] = data.OriginHash, ["metadataSHA256"] = Hash(dataPath), ["metadataBoundary"] = "Exact c1001 name/class/portrait/element/role/star sprites;2 originalartifact templates and identical XP/gold policy. No hero illustration/skeleton/model/GPU or growth visual acceptance.", ["sizes"] = JArray.FromObject(sizes.Select(size => new[] { size.x, size.y })), ["contexts"] = new JArray(), ["referenceChecks"] = new JArray(),
                ["boundary"] = "Geometry-only25 original own Rects. Source prototype is authoring context, not an extra natural page. Real bag and actual HeroEquipment row factories retain their own parents and sizes. Reuse original V3 bag/material geometry; add sameTarget wearerOff/On through actual local snapshot+Refresh. No new font/mesh, audio, PNG, network or economy checks; zero API requests. Existing Avatar/Badge roots are measured context, outside75 own-node migration." };
            Save(file, result);
            foreach (var size in sizes)
            {
                using var render = new AnchorRenderScope(size); render.Camera.enabled = false;
                var fixtureType = Up.GetNestedType("Fixture", BindingFlags.NonPublic); var fixture = Activator.CreateInstance(fixtureType, true);
                try
                {
                    var opening = (System.Threading.Tasks.Task)fixtureType.GetMethod("OpenWithArt", Hidden).Invoke(fixture, new object[] { render.Root.transform, data.Heroes, data.Artifacts });
                    while (!opening.IsCompleted) yield return null; opening.GetAwaiter().GetResult(); yield return Settle();
                    var root = (GameObject)fixtureType.GetProperty("Root", Hidden).GetValue(fixture); var map = root.GetComponent<BindingMap>(); var artifacts = Field(fixture, "artifacts"); var type = artifacts.GetType();
                    var bagPrototype = map.Require<GameObject>("artifactCard");
                    JArray Bag() => MeasurePool(render, artifacts, "cards", bagPrototype);
                    var originalBag = ((JArray)reference["bagCards"]).Single(value => (int)value["width"] == size.x && (int)value["height"] == size.y);
                    CompareCards((JArray)originalBag["context"], Bag(), "V3/bag/" + size); Checked("Bag", null);

                    var snapshot = (ArtifactInventorySnapshot)Field(artifacts, "snapshot"); var target = snapshot.artifacts.Single(item => item.instanceId == "Target"); string wearer = target.heroInstanceId; Assert.That(wearer, Is.Not.Null.And.Not.Empty);
                    foreach (bool on in new[] { false, true })
                    {
                        target.heroInstanceId = on ? wearer : null; type.GetMethod("Refresh", Hidden).Invoke(artifacts, new object[] { false }); yield return Settle();
                        var actual = Bag().Single(value => (string)value["name"] == NodeLabel.Format("Target")); Assert.That((bool)actual["wearerActive"], Is.EqualTo(on));
                        Capture(on ? "WearerOn" : "WearerOff", new JArray(actual));
                    }
                    var source = global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(Card); var prototype = Object.Instantiate(source, render.Root.transform, false);
                    try
                    {
                        var cardType = typeof(ArtifactInventoryCard).Assembly.GetType("AstralOath.Client.Home.ArtifactInventoryCardBinder", true);
                        var card = Activator.CreateInstance(cardType, Hidden, null, new object[] { prototype }, null);
                        var art = data.Artifacts;
                        string level = (string)type.GetMethod("ArtifactSkillLevel", Hidden).Invoke(artifacts, new object[] { target });
                        cardType.GetMethod("Display", Hidden).Invoke(card, new object[] { target, art.Find(target.templateId), null, level, false, null });
                        yield return Settle(); Capture("SourcePrototype", new JArray(Measure(render, card, source)));
                    }
                    finally { Object.DestroyImmediate(prototype); }

                    if (phase == "After")
                    {
                        fixtureType.GetMethod("Enter", Hidden).Invoke(fixture, null); yield return Settle();
                        var page = (BindingMap)fixtureType.GetProperty("Page", Hidden).GetValue(fixture);
                        foreach (string state in new[] { "Empty", "One", "Eleven", "TwentyBottom", "TwentyTop", "Bottle", "CopySorted" })
                        {
                            void Add(string id) => fixtureType.GetMethod("Add", Hidden).Invoke(fixture, new object[] { id });
                            if (state == "One") Add("lesserCharm"); if (state == "Eleven") for (int i = 1; i < 11; i++) Add("lesserCharm");
                            if (state == "TwentyBottom") for (int i = 11; i < 20; i++) Add("lesserCharm");
                            if (state == "TwentyTop") page.Require<ScrollRect>("tray").verticalNormalizedPosition = 1;
                            if (state == "Bottle") { page.Require<GameButton>("remove19").onClick.Invoke(); Add("bottle"); }
                            if (state == "CopySorted") { page.Require<GameButton>("remove18").onClick.Invoke(); Add("Copy"); page.Require<GameButton>("sort").onClick.Invoke(); }
                            yield return Settle();
                            var old = ((JArray)reference["frames"]).Single(value => (int)value["width"] == size.x && (int)value["height"] == size.y && (string)value["state"] == state);
                            CompareCards((JArray)old["cards"], MeasurePool(render, artifacts, "materialRows", bagPrototype), "V3/material/" + size + "/" + state); Checked("Materials", state);
                        }
                        page.Require<GameButton>("back").onClick.Invoke(); yield return Settle();
                    }
                    var targetRoot = (RectTransform)fixtureType.GetMethod("TargetCard", Hidden).Invoke(fixture, null);
                    targetRoot.GetComponent<BindingMap>().Require<GameButton>("artifactCardButton").onClick.Invoke();
                    var change = map.Require<GameButton>("artifactChange"); Assert.That(change.isActiveAndEnabled && change.IsInteractable(), Is.True); change.onClick.Invoke(); yield return Settle();
                    var heroPage = (BindingMap)Field(artifacts, "heroPage"); var list = (ScrollRect)Field(artifacts, "heroList");
                    Assert.That(heroPage.Require<GameObject>("picker").activeInHierarchy, Is.True); Assert.That(((Array)Field(artifacts, "heroChoices")).Length, Is.GreaterThan(0));
                    foreach (float position in new[] { 1f, 0f })
                    {
                        list.StopMovement(); list.verticalNormalizedPosition = position; type.GetMethod("DrawHeroRows", Hidden).Invoke(artifacts, null); yield return Settle();
                        var cards = MeasurePool(render, artifacts, "heroRows", heroPage.Require<GameObject>("row")); Assert.That(cards.Count, Is.GreaterThan(0));
                        foreach (var card in cards)
                        {
                            float width = list.viewport.rect.width * .944f; Assert.That(card["root"]["size"]["x"].Value<float>(), Is.EqualTo(width).Within(.003f)); Assert.That(card["root"]["size"]["y"].Value<float>(), Is.EqualTo(width * 135f / 358f).Within(.003f));
                        }
                        Capture(position == 1 ? "HeroPickerTop" : "HeroPickerBottom", cards);
                    }
                    Assert.That((int)Field(fixture, "Requests"), Is.Zero);
                    void Capture(string state, JArray cards)
                    {
                        ((JArray)result["contexts"]).Add(new JObject { ["width"] = size.x, ["height"] = size.y, ["state"] = state, ["cards"] = cards }); Save(file, result);
                    }
                    void Checked(string family, string state) => ((JArray)result["referenceChecks"]).Add(new JObject { ["width"] = size.x, ["height"] = size.y, ["family"] = family, ["state"] = state });
                }
                finally { ((IDisposable)fixture).Dispose(); }
            }
            Assert.That(((JArray)result["contexts"]).Count, Is.EqualTo(sizes.Length * 5)); Assert.That(((JArray)result["referenceChecks"]).Count, Is.EqualTo(sizes.Length * (phase == "After" ? 8 : 1)));
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value)); Assert.That(Hash(referencePath), Is.EqualTo(referenceHash));
            if (before != null)
            {
                var a = (JArray)before["contexts"]; var b = (JArray)result["contexts"]; Assert.That(b.Count, Is.EqualTo(a.Count));
                for (int i = 0; i < a.Count; i++) { foreach (string field in new[] { "width", "height", "state" }) Equal(a[i][field], b[i][field], "context/" + i + "/" + field); CompareCards((JArray)a[i]["cards"], (JArray)b[i]["cards"], "context/" + i); }
                Assert.That(File.ReadAllBytes(beforeFile), Is.EqualTo(beforeBytes)); result["beforeCompared"] = true;
            }
            result["complete"] = true; Save(file, result);
        }
        sealed class NarrowAssets : IDisposable
        {
            internal readonly HomeHeroArt Heroes;
            internal readonly ArtifactArtCatalog Artifacts;
            readonly TextAsset catalog;
            internal readonly string ReferencePath, ReferenceHash, OriginHash;
            public NarrowAssets(string file)
            {
                Assert.That(Hash(file), Is.EqualTo("3488bad6d5c952a1b1dd23c3ea1cb98da661f527ea6a2c32e73dc285184447c3"));
                var metadata = JObject.Parse(File.ReadAllText(file));
                foreach (var source in metadata["sources"]) Assert.That(Hash((string)source["path"]), Is.EqualTo((string)source["sha256"]), "The current source metadata must match its exact extracted fields.");
                ReferencePath = Path.GetFullPath((string)metadata["reference"]["path"]); ReferenceHash = (string)metadata["reference"]["sha256"];
                OriginHash = Hash((string)metadata["reference"]["originPath"]); Assert.That(OriginHash, Is.EqualTo((string)metadata["reference"]["originSHA256"]));
                Heroes = ScriptableObject.CreateInstance<HomeHeroArt>(); Heroes.name = "CardHeroData";
                var hero = metadata["hero"]["fields"].ToObject<HomeHeroArt.Hero>();
                foreach (var sprite in ((JObject)metadata["hero"]["sprites"]).Properties()) typeof(HomeHeroArt.Hero).GetField(sprite.Name).SetValue(hero, Sprite(sprite.Value));
                Heroes.heroes = new[] { hero }; Heroes.star = Sprite(metadata["hero"]["star"]); Heroes.awakenedStar = Sprite(metadata["hero"]["awakenedStar"]);
                Artifacts = ScriptableObject.CreateInstance<ArtifactArtCatalog>(); Artifacts.name = "CardArtifactData";
                catalog = new TextAsset(metadata["artifact"]["catalog"].ToString(Newtonsoft.Json.Formatting.None));
                Sprite[] Array(string name) => metadata["artifact"]["sprites"][name].Select(Sprite).ToArray();
                Artifacts.Configure(catalog, Array("portraits"), Array("cards"), Array("combatIcons"));
            }
            static Sprite Sprite(JToken source)
            {
                string guid = (string)source["guid"]; var value = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(guid)); Assert.That(value, Is.Not.Null);
                Assert.That(AssetDatabase.TryGetGUIDAndLocalFileIdentifier(value, out string actual, out long id), Is.True); Assert.That(actual, Is.EqualTo(guid)); Assert.That(id, Is.EqualTo(source["fileID"].Value<long>())); return value;
            }
            public void Dispose() { Object.DestroyImmediate(Artifacts); Object.DestroyImmediate(Heroes); Object.DestroyImmediate(catalog); }
        }
        static void ValidateScope(string phase)
        {
            string file = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_CARD_SCOPE"); Assert.That(file, Is.Not.Null.And.Not.Empty);
            Assert.That(Hash(file), Is.EqualTo("52fd9fa4fc3fd1db656f2fecba74f18d5199ea108296ba7b7a181edff6941787")); var scope = JObject.Parse(File.ReadAllText(file));
            Assert.That(AssetDatabase.AssetPathToGUID(Card), Is.EqualTo((string)scope["sourceGuid"])); Assert.That(Hash(Card + ".meta"), Is.EqualTo((string)scope["metaSHA256"]));
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "..", Card));
            foreach (var row in scope["documents"])
            {
                string id = (string)row["id"], kind = (string)row["kind"];
                var matches = System.Text.RegularExpressions.Regex.Matches(text, @"(?ms)^--- !u!" + (string)row["type"] + " &" + System.Text.RegularExpressions.Regex.Escape(id) + @"\r?\n.*?(?=^---|\z)");
                Assert.That(matches.Count, Is.EqualTo(1), "Exact scoped source document: " + id); string document = matches[0].Value;
                if (kind == "RootGo") document = System.Text.RegularExpressions.Regex.Replace(document, @"(?m)^  m_Component:\r?\n(?:  - component: \{fileID: -?\d+\}\r?\n)+", "");
                if (phase == "After" && kind == "OwnedRect") document = System.Text.RegularExpressions.Regex.Replace(document, @"(?m)^  m_(?:AnchorMin|AnchorMax|AnchoredPosition|SizeDelta): [^\r\n]*(?:\r?\n|$)", "");
                using var hash = SHA256.Create(); string actual = BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(document))).Replace("-", "").ToLowerInvariant();
                Assert.That(actual, Is.EqualTo((string)row[phase == "After" ? "afterSHA256" : "beforeSHA256"]), "Scoped25 style/Map/raw changed: " + id);
            }
        }
        static IEnumerator Settle() { Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases(); }
        static object Field(object value, string name) => value.GetType().GetField(name, Hidden).GetValue(value);
        static JArray MeasurePool(AnchorRenderScope render, object owner, string field, GameObject prototype)
        {
            var result = new JArray(); var source = (GameObject)((IDictionary)Up.GetField("Sources", Static).GetValue(null))[prototype.GetInstanceID()]; Assert.That(source, Is.Not.Null);
            foreach (object card in (IEnumerable)Field(owner, field)) if (((RectTransform)card.GetType().GetProperty("Root", Hidden).GetValue(card)).gameObject.activeInHierarchy) result.Add(Measure(render, card, source));
            return result;
        }
        static JObject Measure(AnchorRenderScope render, object owner, GameObject prototype)
        {
            var root = (RectTransform)owner.GetType().GetProperty("Root", Hidden).GetValue(owner); var view = (UIBaseView)Field(owner, "view"); var map = root.GetComponent<BindingMap>();
            Assert.That(view.GetType(), Is.EqualTo(typeof(ArtifactInventoryCard))); Assert.That(view.Root, Is.SameAs(root.gameObject)); Assert.That(typeof(UIBaseView).GetProperty("Bindings", Hidden).GetValue(view), Is.SameAs(map));
            Up.GetMethod("MapSource", Static).Invoke(null, new object[] { prototype, root.gameObject });
            var roles = root.GetComponentsInChildren<RectTransform>(true).Where(rect => (string)Identity(rect)["guid"] == "35f96ec1b8b148a09f00b0b41639f72b" && Ids.Contains((string)Identity(rect)["fileID"])).ToArray(); Assert.That(roles.Length, Is.EqualTo(25));
            if (Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_CARD_PHASE") == "After")
                foreach (var rect in roles)
                {
                    bool selection = (string)Identity(rect)["fileID"] == "3864315721708839290";
                    Assert.That(rect.anchorMin, Is.EqualTo(selection ? Vector2.zero : Vector2.one * .5f)); Assert.That(rect.anchorMax, Is.EqualTo(selection ? Vector2.one : Vector2.one * .5f));
                }

            return new JObject { ["name"] = root.name, ["active"] = root.gameObject.activeInHierarchy, ["root"] = Rect(render, root), ["prototype"] = (JObject)Up.GetMethod("RawIdentity", Static).Invoke(null, new object[] { prototype }), ["viewContract"] = true,
                ["roles"] = new JArray(roles.Select(rect => new JObject { ["identity"] = Identity(rect), ["active"] = rect.gameObject.activeInHierarchy, ["graphicEnabled"] = rect.TryGetComponent<Graphic>(out var graphic) ? (JToken)new JValue(graphic.enabled) : JValue.CreateNull(), ["root"] = Rect(render, rect), ["parent"] = Rect(render, (RectTransform)rect.parent),
                    ["image"] = rect.TryGetComponent<Image>(out var image) ? Image(render, image) : null })),
                ["wearer"] = Rect(render, (RectTransform)map.Require<BindingMap>("artifactCardWearer").transform), ["wearerActive"] = map.Require<BindingMap>("artifactCardWearer").gameObject.activeInHierarchy,
                ["badge"] = Rect(render, (RectTransform)map.Require<BindingMap>("artifactCardBadge").transform) };
        }
        static JObject Image(AnchorRenderScope render, Image image) => new JObject { ["sprite"] = Identity(image.sprite), ["enabled"] = image.enabled, ["preserveAspect"] = image.preserveAspect, ["type"] = (int)image.type, ["material"] = Identity(image.material), ["raycast"] = image.raycastTarget, ["pixelsPerUnitMultiplier"] = image.pixelsPerUnitMultiplier,
            ["drawQuad"] = (JArray)Mat.GetMethod("DrawQuad", Static).Invoke(null, new object[] { render, image }) };
        static void CompareCards(JArray before, JArray after, string reason)
        {
            Assert.That(after.Count, Is.EqualTo(before.Count), reason + "/poolCount");
            for (int i = 0; i < before.Count; i++)
            {
                var a = before[i]; var b = after[i]; string key = reason + "/" + i;
                foreach (string field in new[] { "name", "active", "prototype", "viewContract", "wearerActive" }) Equal(a[field], b[field], key + "/" + field);
                foreach (string field in new[] { "root", "wearer", "badge" }) if (a[field] != null) CompareRect((JObject)a[field], (JObject)b[field], key + "/" + field);
                var old = (JArray)a["roles"]; var actual = (JArray)b["roles"]; Assert.That(actual.Count, Is.EqualTo(old.Count)); Assert.That(actual.Count, Is.EqualTo(25));
                for (int n = 0; n < old.Count; n++)
                {
                    foreach (string field in new[] { "identity", "active", "graphicEnabled" }) Equal(old[n][field], actual[n][field], key + "/" + n + "/" + field);
                    foreach (string field in new[] { "root", "parent" }) CompareRect((JObject)old[n][field], (JObject)actual[n][field], key + "/" + n + "/" + field);
                    var oldImage = old[n]["style"]?["image"] ?? old[n]["image"]; var newImage = actual[n]["image"];
                    if (oldImage == null || oldImage.Type == JTokenType.Null) Assert.That(newImage == null || newImage.Type == JTokenType.Null, Is.True);
                    else
                    {
                        foreach (string field in new[] { "sprite", "enabled", "preserveAspect", "type", "material", "raycast", "pixelsPerUnitMultiplier" }) Equal(oldImage[field], newImage[field], key + "/" + n + "/image/" + field);
                        Mat.GetMethod("Quad", Static).Invoke(null, new object[] { oldImage["drawQuad"], newImage["drawQuad"], key + "/" + n + "/drawQuad" });
                    }
                }
            }
        }
        static JObject Identity(Object value) => (JObject)Up.GetMethod("Identity", Static).Invoke(null, new object[] { value });
        static JObject Rect(AnchorRenderScope render, RectTransform value) => (JObject)Up.GetMethod("Rect", Static).Invoke(null, new object[] { render, value });
        static void Equal(JToken a, JToken b, string key) => Mat.GetMethod("Equal", Static).Invoke(null, new object[] { a, b, key });
        static void CompareRect(JObject a, JObject b, string key) => Mat.GetMethod("CompareRect", Static).Invoke(null, new object[] { a, b, key });
        static string Hash(string path) { using var sha = SHA256.Create(); using var file = File.OpenRead(Path.IsPathRooted(path) ? path : Path.Combine(Application.dataPath, "..", path)); return BitConverter.ToString(sha.ComputeHash(file)).Replace("-", "").ToLowerInvariant(); }
        static void Save(string path, JObject data) => File.WriteAllText(path, data.ToString());
    }
}
#endif
