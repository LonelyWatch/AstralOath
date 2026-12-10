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
using AstralOath.Client.Arena;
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
    public sealed class ArtifactUpProbe
    {
        const string Hero = "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        const string Card = "Assets/Game/Modules/Home/Res/Prefab/ArtifactInventoryCard.prefab";
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static readonly Type Shared = typeof(EnhanceMatProbe);
        static readonly Dictionary<int, Object> Sources = new Dictionary<int, Object>();
        static readonly string[] Ids = {
            "548203341499764139", "850201797546322163", "8478087518914815646", "8252501634180105539", "3146086244870864148", "6335551005084702129", "9072167214405340828", "9110438428500825782", "4781785082785401730", "5122773543883815609", "823864397174594321", "4552770437124043913", "3741999884547303136", "2701200048073041884", "5666901468305815536", "6362385286894807635", "496084824732635000", "593878960131186336", "5255397976518728861", "5908647787691490357", "1155274117464966496", "4729184035267836335", "6972116801641721483", "3073756949150547546", "8955425493507171404", "2390249582434388898", "8081740697512924388", "46995502471102294", "3981528198048519658", "2405986482495006015", "2215412186783457180", "8545442811985270165", "95603409803354378", "9187466700597895276", "6010560659982557843", "1992509327412364100", "529126618984069349", "8293220993957073881", "33292535487946503", "7766312604049685962", "5681217680832781576", "7313032857881441465", "1770122433923931624", "7578643260372726424", "594137399134296495", "4308148170431784018", "3299297661475585240", "8316977662589133744", "7878398767111599452", "1987765246344246021", "7219449543838835024", "8821244111212958865", "6999961758666032468", "8724247056908813864", "3802154782475507602", "3483206911278178025", "5963027072037565970", "2681590750996915438", "2877348320339983817", "5242971025847881781", "4764794908715939042", "7076440921234349764", "448886800709795649", "7161200024811043379", "2765683916005884789", "3537211210593809566", "8265697326709082784", "3659111226060025221", "873545428540678987", "4204676432855308642", "2078804337016423943", "3562069041443774995", "1957664911593307857", "7455981040180254913", "8169661648971054262", "5655014488392235961"
        };
        static readonly string[] CardIds = {
            "8460181725071220463", "5817054145204919989", "3841520509544518159", "2566006554777833743", "5786059661843842025", "2466908548739232341", "7468003830332831198", "6844463060116178098", "3244853527493036562", "6854222783697687815", "9110523444194971628", "4236829848048789630", "8694863756156816814", "5442673372792283201", "234977357106015790", "3864315721708839290", "278171336986215359", "6897199113021175608", "4521463990125961075", "8626400767989037104", "5552194007680146467", "4911704724228046257", "8307292945229784394", "1045905164518877187", "564183081279032412"
        };
        static readonly Vector2Int[] Sizes = { new Vector2Int(1920,1080), new Vector2Int(2464,1200), new Vector2Int(3440,1440), new Vector2Int(1280,1080) };

        [UnityTest, Timeout(180000)]
        public IEnumerator RealArtifactEnhancementMaterialsAndPreviewAcrossRatios()
        {
            string output = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_UP_QA"); Assert.That(output, Is.Not.Null.And.Not.Empty);
            Sources.Clear();
            string phase = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_UP_PHASE") ?? "Before"; Assert.That(phase, Is.EqualTo("Before").Or.EqualTo("After"));
            string file = Path.Combine(output, phase, "Geometry.json"); Assert.That(File.Exists(file), Is.False); Directory.CreateDirectory(Path.GetDirectoryName(file));
            string beforeFile = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_UP_BEFORE") ?? Path.Combine(output, "Before", "Geometry.json"); byte[] beforeBytes = phase == "After" ? File.ReadAllBytes(beforeFile) : null;
            var before = beforeBytes == null ? null : JObject.Parse(System.Text.Encoding.UTF8.GetString(beforeBytes).TrimStart('\uFEFF'));
            if (before != null) Assert.That((bool)before["complete"], Is.True);
            Assert.That(Ids.Distinct().Count(), Is.EqualTo(76)); Assert.That(CardIds.Distinct().Count(), Is.EqualTo(25));
            var hashes = new[] { Hero, Hero + ".meta", Card, Card + ".meta" }.ToDictionary(path => path, Hash);
            var result = new JObject { ["complete"] = false, ["phase"] = phase, ["sourceHashes"] = JObject.FromObject(hashes), ["frames"] = new JArray(), ["entries"] = new JArray(), ["bagCards"] = new JArray(),
                ["scope"] = "Actual full HeroInventory and ArtifactInventoryBinder enhancement entrance. Inline page only; no invented standalone prefab.76 own source definitions: material37/stats22/adjacent17.",
                ["states"] = JArray.FromObject(new[] { "Empty", "One", "Eleven", "TwentyBottom", "TwentyTop", "Bottle", "CopySorted" }),
                ["boundary"] = "All additions/removals/sort use real callbacks and current cap policy. In-memory read delegates and throwing API bearer ensure0requests; no submit/economy, PNG or sound. Actual dynamic card25/outer-wearer are additional context only. Existing Mat measurement helpers and ArtifactCap asset loader reused." };
            Save(file, result);
            foreach (var size in Sizes)
            {
                using var render = new AnchorRenderScope(size); render.Camera.enabled = false;
                using var fixture = new Fixture();
                var open = fixture.Open(render.Root.transform); float deadline = Time.realtimeSinceStartup + 20;
                while (!open.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;
                Assert.That(open.IsCompleted, Is.True); open.GetAwaiter().GetResult();
                yield return null; Canvas.ForceUpdateCanvases();
                ((JArray)result["bagCards"]).Add(new JObject { ["width"] = size.x, ["height"] = size.y, ["context"] = Cards(render, fixture, fixture.BagContent, true) }); Save(file, result);
                fixture.Enter(); Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                var page = fixture.Page; string sourceGuid = AssetDatabase.AssetPathToGUID(Hero);
                var candidates = page.GetComponentsInChildren<RectTransform>(true).Select(rect => new { Rect = rect, Id = Identity(rect) }).Where(value => (string)value.Id["guid"] == sourceGuid).ToArray();
                var targets = Ids.ToDictionary(id => id, id => { var matches = candidates.Where(value => (string)value.Id["fileID"] == id).ToArray(); Assert.That(matches.Length, Is.EqualTo(1), id); return matches[0].Rect; });
                foreach (string state in new[] { "Empty", "One", "Eleven", "TwentyBottom", "TwentyTop", "Bottle", "CopySorted" })
                {
                    if (state == "One") fixture.Add("lesserCharm");
                    if (state == "Eleven") for (int i = 1; i < 11; i++) fixture.Add("lesserCharm");
                    if (state == "TwentyBottom") for (int i = 11; i < 20; i++) fixture.Add("lesserCharm");
                    if (state == "TwentyTop") page.Require<ScrollRect>("tray").verticalNormalizedPosition = 1;
                    if (state == "Bottle") { page.Require<GameButton>("remove19").onClick.Invoke(); fixture.Add("bottle"); }
                    if (state == "CopySorted") { page.Require<GameButton>("remove18").onClick.Invoke(); fixture.Add("Copy"); page.Require<GameButton>("sort").onClick.Invoke(); }
                    Canvas.ForceUpdateCanvases(); LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)page.transform);
                    yield return null; Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                    fixture.Sample(state == "Empty" ? 0 : state == "One" ? 2 : state == "Eleven" ? 4 : 8);
                    int expected = state == "Empty" ? 0 : state == "One" ? 1 : state == "Eleven" ? 11 : 20;
                    int selected = Enumerable.Range(0, 20).Count(i => page.Require<Image>("material" + i).enabled); Assert.That(selected, Is.EqualTo(expected));
                    Assert.That(fixture.Requests, Is.EqualTo(0));
                    var tray = page.Require<ScrollRect>("tray"); int rowCount = Mathf.Max(2, (selected + 4) / 5);
                    Assert.That(tray.vertical, Is.EqualTo(rowCount > 2));
                    Assert.That(tray.content.rect.height, Is.EqualTo(rowCount * tray.viewport.rect.height / 2).Within(.003f));
                    var frame = new JObject { ["width"] = size.x, ["height"] = size.y, ["state"] = state, ["selected"] = selected,
                        ["root"] = Rect(render, (RectTransform)page.transform), ["tray"] = Rect(render, (RectTransform)tray.transform), ["viewport"] = Rect(render, tray.viewport), ["content"] = Rect(render, tray.content),
                        ["scroll"] = tray.verticalNormalizedPosition, ["vertical"] = tray.vertical, ["clip"] = Rect(render, tray.viewport), ["fillScale"] = page.Require<RectTransform>("fill").localScale.x,
                        ["labels"] = new JObject(), ["cards"] = Cards(render, fixture, page.Require<ScrollRect>("candidates").content, false), ["runes"] = new JArray() };
                    foreach (string key in new[] { "attack", "attackGain", "health", "healthGain", "cap", "capGain", "skill", "nextSkill", "rank", "nextRank", "exp", "gain", "cost", "sortLabel", "status" })
                        ((JObject)frame["labels"])[key] = page.Require<GameText>(key).text;
                    var dial = page.Require<RectTransform>("stone").parent;
                    foreach (var image in dial.GetComponentsInChildren<Image>(true)) ((JArray)frame["runes"]).Add(new JObject { ["identity"] = Identity(image), ["root"] = Rect(render, image.rectTransform), ["style"] = Style(render, image.rectTransform) });
                    ((JArray)result["frames"]).Add(frame);
                    foreach (var target in targets)
                    {
                        var rect = target.Value; var parent = (RectTransform)rect.parent;
                        Assert.That(parent.rect.height, Is.GreaterThan(0));
                        var masks = rect.GetComponentsInParent<RectMask2D>(true);
                        ((JArray)result["entries"]).Add(new JObject { ["width"] = size.x, ["height"] = size.y, ["state"] = state, ["identity"] = Identity(rect), ["active"] = rect.gameObject.activeInHierarchy,
                            ["graphicEnabled"] = rect.TryGetComponent<Graphic>(out var graphic) ? (JToken)new JValue(graphic.enabled) : JValue.CreateNull(),
                            ["root"] = Rect(render, rect), ["parent"] = Rect(render, parent), ["style"] = Style(render, rect), ["masks"] = new JArray(masks.Select(mask => Rect(render, mask.rectTransform))) });
                    }
                    Assert.That(fixture.Root.GetComponentsInChildren<AudioSource>(true).All(audio => !audio.isPlaying), Is.True); Save(file, result);
                }
            }
            Assert.That(((JArray)result["frames"]).Count, Is.EqualTo(28)); Assert.That(((JArray)result["entries"]).Count, Is.EqualTo(2128));
            foreach (var hash in hashes) Assert.That(Hash(hash.Key), Is.EqualTo(hash.Value));
            if (before != null)
            {
                Compare(before, result);
                Assert.That(File.ReadAllBytes(beforeFile), Is.EqualTo(beforeBytes), "The complete real V3 Before is immutable.");
                result["beforeCompared"] = true;
            }
            result["complete"] = true; Save(file, result);
        }
        static void Compare(JObject before, JObject after)
        {
            var a = (JArray)before["entries"]; var b = (JArray)after["entries"]; Assert.That(b.Count, Is.EqualTo(a.Count));
            for (int i = 0; i < a.Count; i++)
            {
                string key = "entry/" + i + "/" + (string)a[i]["identity"]["fileID"];
                foreach (string field in new[] { "width", "height", "state", "identity", "active", "graphicEnabled" }) Equal(a[i][field], b[i][field], key + "/" + field);
                CompareRect((JObject)a[i]["root"], (JObject)b[i]["root"], key + "/root"); CompareRect((JObject)a[i]["parent"], (JObject)b[i]["parent"], key + "/parent");
                CompareStyle((JObject)a[i]["style"], (JObject)b[i]["style"], key, false);
                var masks = (JArray)a[i]["masks"]; var actualMasks = (JArray)b[i]["masks"]; Assert.That(actualMasks.Count, Is.EqualTo(masks.Count));
                for (int m = 0; m < masks.Count; m++) CompareRect((JObject)masks[m], (JObject)actualMasks[m], key + "/mask" + m);
                Canonical((string)b[i]["identity"]["fileID"], (JObject)b[i]["root"]);
            }
            a = (JArray)before["frames"]; b = (JArray)after["frames"]; Assert.That(b.Count, Is.EqualTo(a.Count));
            var emptyScroll = new JArray(); after["emptyScrollObservations"] = emptyScroll;
            for (int i = 0; i < a.Count; i++)
            {
                string key = "frame/" + i;
                foreach (string field in new[] { "width", "height", "state", "selected", "vertical", "fillScale", "labels" }) Equal(a[i][field], b[i][field], key + "/" + field);
                float beforeSpan = a[i]["content"]["size"]["y"].Value<float>() - a[i]["viewport"]["size"]["y"].Value<float>();
                float afterSpan = b[i]["content"]["size"]["y"].Value<float>() - b[i]["viewport"]["size"]["y"].Value<float>();
                if (beforeSpan > .003f || afterSpan > .003f)
                    Assert.That(Mathf.Abs(a[i]["scroll"].Value<float>() - b[i]["scroll"].Value<float>()), Is.LessThanOrEqualTo(.00001f), key + "/normalizedScroll");
                else
                    // UGUI may return either endpoint when world-bound roundoff makes an
                    // empty range microscopically positive/negative. All actual quads still compare.
                    emptyScroll.Add(new JObject { ["frame"] = i, ["before"] = a[i]["scroll"].DeepClone(), ["after"] = b[i]["scroll"].DeepClone(), ["beforeSpan"] = beforeSpan, ["afterSpan"] = afterSpan });
                foreach (string field in new[] { "root", "tray", "viewport", "content", "clip" }) CompareRect((JObject)a[i][field], (JObject)b[i][field], key + "/" + field);
                CompareCards((JArray)a[i]["cards"], (JArray)b[i]["cards"], key + "/cards");
                var runes = (JArray)a[i]["runes"]; var actualRunes = (JArray)b[i]["runes"]; Assert.That(actualRunes.Count, Is.EqualTo(runes.Count));
                for (int n = 0; n < runes.Count; n++)
                {
                    Equal(runes[n]["identity"], actualRunes[n]["identity"], key + "/rune" + n);
                    CompareRect((JObject)runes[n]["root"], (JObject)actualRunes[n]["root"], key + "/rune" + n);
                    CompareStyle((JObject)runes[n]["style"], (JObject)actualRunes[n]["style"], key + "/rune" + n, true);
                }
            }
            a = (JArray)before["bagCards"]; b = (JArray)after["bagCards"]; Assert.That(b.Count, Is.EqualTo(a.Count));
            for (int i = 0; i < a.Count; i++)
            {
                Equal(a[i]["width"], b[i]["width"], "bag/width"); Equal(a[i]["height"], b[i]["height"], "bag/height");
                CompareCards((JArray)a[i]["context"], (JArray)b[i]["context"], "bag/" + i);
            }
        }
        static void CompareCards(JArray before, JArray after, string reason)
        {
            Assert.That(after.Count, Is.EqualTo(before.Count), reason + "/count");
            for (int i = 0; i < before.Count; i++)
            {
                string key = reason + "/" + i;
                foreach (string field in new[] { "name", "active", "prototype", "viewContract", "wearerActive" }) Equal(before[i][field], after[i][field], key + "/" + field);
                foreach (string field in new[] { "root", "wearer" }) CompareRect((JObject)before[i][field], (JObject)after[i][field], key + "/" + field);
                var a = (JArray)before[i]["roles"]; var b = (JArray)after[i]["roles"]; Assert.That(b.Count, Is.EqualTo(a.Count)); Assert.That(b.Count, Is.EqualTo(25));
                for (int n = 0; n < a.Count; n++)
                {
                    foreach (string field in new[] { "identity", "active", "graphicEnabled" }) Equal(a[n][field], b[n][field], key + "/" + n + "/" + field);
                    foreach (string field in new[] { "root", "parent" }) CompareRect((JObject)a[n][field], (JObject)b[n][field], key + "/" + n + "/" + field);
                    CompareStyle((JObject)a[n]["style"], (JObject)b[n]["style"], key + "/" + n, false);
                }
            }
        }
        static void CompareStyle(JObject before, JObject after, string reason, bool animated)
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
                Quad((JArray)ai["drawQuad"], (JArray)bi["drawQuad"], reason + "/imageDrawQuad"); ai.Remove("drawQuad"); bi.Remove("drawQuad");
                if (animated)
                {
                    Assert.That(Mathf.Abs(ai["color"][3].Value<float>() - bi["color"][3].Value<float>()), Is.LessThanOrEqualTo(.00001f), reason + "/nativeTimedAlpha");
                    bi["color"][3] = ai["color"][3].DeepClone();
                }
            }
            Equal(a, b, reason + "/styles");
        }
        static void Canonical(string id, JObject rect)
        {
            string[] left = { "8265697326709082784", "8478087518914815646" };
            string[] right = { "3299297661475585240", "33292535487946503", "5666901468305815536", "8955425493507171404", "496084824732635000" };
            string[] tiles = { "548203341499764139", "8252501634180105539", "6335551005084702129", "9072167214405340828", "9110438428500825782", "5122773543883815609", "3741999884547303136", "3981528198048519658", "2215412186783457180", "8545442811985270165", "7313032857881441465", "7878398767111599452", "8821244111212958865", "8724247056908813864", "3802154782475507602", "5963027072037565970", "3659111226060025221", "4204676432855308642", "8169661648971054262", "5655014488392235961" };
            Vector2 min = new Vector2(left.Contains(id) ? 0 : right.Contains(id) ? 1 : .5f, tiles.Contains(id) ? 1 : .5f), max = min;
            if (id == "448886800709795649") { min = new Vector2(0,1); max = Vector2.one; }
            foreach (string axis in new[] { "x", "y" })
            {
                Assert.That(rect["anchorMin"][axis].Value<float>(), Is.EqualTo(axis == "x" ? min.x : min.y), id + "/canonicalMin" + axis);
                Assert.That(rect["anchorMax"][axis].Value<float>(), Is.EqualTo(axis == "x" ? max.x : max.y), id + "/canonicalMax" + axis);
            }
        }
        static void Equal(JToken a, JToken b, string reason) => Shared.GetMethod("Equal", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { a, b, reason });
        static void Quad(JArray a, JArray b, string reason) => Shared.GetMethod("Quad", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { a, b, reason });
        static void CompareRect(JObject a, JObject b, string reason) => Shared.GetMethod("CompareRect", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { a, b, reason });
        sealed class Fixture : IDisposable
        {
            readonly BindingScope scope = new BindingScope(CancellationToken.None);
            ArtifactInventoryApi api; HeroInventory view; HeroInventoryBinder binder; object artifacts; Type type;
            HomeHeroArt heroOverride; ArtifactArtCatalog artifactOverride;
            internal int Requests; internal GameObject Root => view.Root;
            internal BindingMap Page { get; private set; }
            internal RectTransform BagContent => Root.GetComponent<BindingMap>().Require<ScrollRect>("artifactItems").content;
            internal Task OpenWithArt(Transform parent, HomeHeroArt heroes, ArtifactArtCatalog artifacts)
            {
                Assert.That(heroes, Is.Not.Null); Assert.That(artifacts, Is.Not.Null);
                heroOverride = heroes; artifactOverride = artifacts; return Open(parent);
            }
            internal async Task Open(Transform parent)
            {
                var assets = (IAssetService)Activator.CreateInstance(typeof(ArtifactCapTests).GetNestedType("Assets", BindingFlags.NonPublic), true);
                var registry = new UIViewRegistry(); registry.Register<HeroInventory>(); view = await registry.CreateAsync<HeroInventory>(assets, parent, scope);
                // UIViewRegistry uses Object.Instantiate, which does not promise editor
                // prefab provenance for the live clone. Match its static hierarchy before
                // business creates pooled children, validating every BindingMap contract.
                MapSource(global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<GameObject>(Hero), Root);
                var locale = await ArenaLabels.LoadAsync(assets, scope, "zh-Hans", "ja");
                var art = artifactOverride ? artifactOverride : global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
                var target = art.Catalog.Templates.First(template => template.CanUseBottle); var foreign = art.Catalog.Templates.First(template => template.Stars == 3);
                var items = new List<ArtifactInventoryItem> { new ArtifactInventoryItem { instanceId = "Target", templateId = target.Id, heroInstanceId = "Hero", level = 0 }, new ArtifactInventoryItem { instanceId = "Copy", templateId = target.Id } };
                for (int i = 0; i < 24; i++) items.Add(new ArtifactInventoryItem { instanceId = "Spare" + i, templateId = foreign.Id, level = i % 8, experience = art.Catalog.ExperienceForLevel(i % 8) });
                var account = new HeroInventorySnapshot { capacity = 1000, used = 1, heroes = new[] { new HeroInventoryItem { instanceId = "Hero", templateId = "c1001", level = 1, stars = 3 } } };
                var inventory = new ArtifactInventorySnapshot { capacity = 400, used = items.Count, artifacts = items.ToArray(), materials = new ArtifactInventoryMaterials { gold = 10000000, lesserCharm = 99, greaterCharm = 99, epicCharm = 99, bottle = 2 } };
                Task<string> NoRequest(CancellationToken token) { Requests++; return Task.FromException<string>(new IOException("Artifact anchor probe forbids network requests.")); }
                api = new ArtifactInventoryApi(new Uri("http://artifact-anchor.invalid"), NoRequest, scope.Token);
                var heroArt = heroOverride ? heroOverride : global::AstralOath.Editor.NameAssetDb.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                binder = new HeroInventoryBinder(view, heroArt, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), locale, _ => Task.FromResult(account), () => Task.CompletedTask, art, api, fetchArtifacts: _ => Task.FromResult(inventory));
                await binder.OpenAsync(false, scope, account, inventory);
                Root.GetComponent<BindingMap>().Require<GameButton>("tabArtifacts").onClick.Invoke();
                artifacts = typeof(HeroInventoryBinder).GetField("artifacts", Hidden).GetValue(binder); type = artifacts.GetType();
                FocusTarget();
            }
            void FocusTarget()
            {
                // The native default order is level descending: 21 higher-level Spare
                // items precede Target. Real scrolling must materialize that pooled row.
                Canvas.ForceUpdateCanvases();
                var scroll = Root.GetComponent<BindingMap>().Require<ScrollRect>("artifactItems");
                scroll.StopMovement(); scroll.verticalNormalizedPosition = 0;
                type.GetMethod("DrawCards", Hidden).Invoke(artifacts, null);
                TargetCard();
            }
            RectTransform TargetCard()
            {
                var cards = ((IEnumerable)type.GetField("cards", Hidden).GetValue(artifacts)).Cast<object>().ToArray();
                ArtifactInventoryItem Item(object owner) => (ArtifactInventoryItem)owner.GetType().GetProperty("Item", Hidden).GetValue(owner);
                RectTransform CardRoot(object owner) => (RectTransform)owner.GetType().GetProperty("Root", Hidden).GetValue(owner);
                var matches = cards.Where(owner => Item(owner)?.instanceId == "Target" && CardRoot(owner).gameObject.activeInHierarchy).ToArray();
                Assert.That(matches.Length, Is.EqualTo(1), "Actual pooled Target must be visible after native scroll. Pool: " + string.Join(",", cards.Select(owner => (Item(owner)?.instanceId ?? "null") + ":" + CardRoot(owner).gameObject.activeInHierarchy)));
                var target = CardRoot(matches[0]); Assert.That(target.name, Is.EqualTo(NodeLabel.Format("Target"))); return target;
            }
            internal void Enter()
            {
                var target = TargetCard();
                target.GetComponent<BindingMap>().Require<GameButton>("artifactCardButton").onClick.Invoke();
                Root.GetComponent<BindingMap>().Require<GameButton>("artifactAction_enhance").onClick.Invoke();
                Page = Root.GetComponent<BindingMap>().Require<BindingMap>("artifactEnhancement"); Assert.That(Page.gameObject.activeInHierarchy, Is.True);
                Canvas.willRenderCanvases -= (Canvas.WillRenderCanvases)Delegate.CreateDelegate(typeof(Canvas.WillRenderCanvases), artifacts, type.GetMethod("AnimateEnhancement", Hidden));
            }
            internal void Add(string id)
            {
                var list = Page.Require<ScrollRect>("candidates");
                foreach (float position in new[] { 1f, 0f })
                {
                    list.verticalNormalizedPosition = position; Canvas.ForceUpdateCanvases(); type.GetMethod("DrawMaterialRows", Hidden).Invoke(artifacts, null);
                    var row = list.content.Cast<Transform>().SingleOrDefault(child => child.gameObject.activeSelf && child.name == NodeLabel.Format(id));
                    if (!row) continue; var button = row.GetComponent<BindingMap>().Require<GameButton>("artifactCardButton"); Assert.That(button.IsInteractable(), Is.True, id); button.onClick.Invoke(); return;
                }
                Assert.Fail("Real pooled candidate not found: " + id);
            }
            internal void Sample(float seconds)
            {
                type.GetField("enhancementStart", Hidden).SetValue(artifacts, Time.unscaledTime - seconds);
                type.GetMethod("AnimateEnhancement", Hidden).Invoke(artifacts, null);
            }
            internal GameObject Prototype => Root.GetComponent<BindingMap>().Require<GameObject>("artifactCard");
            internal object CardOwner(Transform child, bool bag)
            {
                var list = (IEnumerable)type.GetField(bag ? "cards" : "materialRows", Hidden).GetValue(artifacts);
                var owners = list.Cast<object>().Where(owner => (RectTransform)owner.GetType().GetProperty("Root", Hidden).GetValue(owner) == child).ToArray();
                Assert.That(owners.Length, Is.EqualTo(1), "The measured row must be an actual ArtifactInventoryCardBinder instance."); return owners[0];
            }
            public void Dispose() { scope.Dispose(); api?.Dispose(); if (view != null && view.Root) Object.DestroyImmediate(view.Root); }
        }
        static JArray Cards(AnchorRenderScope render, Fixture fixture, RectTransform content, bool bag)
        {
            string guid = AssetDatabase.AssetPathToGUID(Card); var result = new JArray();
            foreach (Transform child in content)
            {
                if (!child.gameObject.activeSelf || !child.TryGetComponent<BindingMap>(out var map)) continue;
                var owner = fixture.CardOwner(child, bag);
                var actualView = (UIBaseView)owner.GetType().GetField("view", Hidden).GetValue(owner);
                Assert.That(actualView.GetType(), Is.EqualTo(typeof(ArtifactInventoryCard))); Assert.That(actualView.Root, Is.SameAs(child.gameObject));
                Assert.That(typeof(UIBaseView).GetProperty("Bindings", Hidden).GetValue(actualView), Is.SameAs(map));
                Assert.That(Sources.TryGetValue(fixture.Prototype.GetInstanceID(), out var prototype), Is.True, "The exact live Card prototype must already map to its persistent Hero source.");
                MapSource((GameObject)prototype, child.gameObject);
                var roles = child.GetComponentsInChildren<RectTransform>(true).Select(rect => new { Rect = rect, Id = Identity(rect) }).Where(value => (string)value.Id["guid"] == guid && CardIds.Contains((string)value.Id["fileID"])).ToArray();
                Assert.That(roles.Length, Is.EqualTo(25));
                result.Add(new JObject { ["name"] = child.name, ["active"] = child.gameObject.activeInHierarchy, ["root"] = Rect(render, (RectTransform)child), ["prototype"] = RawIdentity(prototype), ["viewContract"] = true,
                    ["roles"] = new JArray(roles.Select(value => new JObject { ["identity"] = value.Id, ["active"] = value.Rect.gameObject.activeInHierarchy,
                        ["graphicEnabled"] = value.Rect.TryGetComponent<Graphic>(out var graphic) ? (JToken)new JValue(graphic.enabled) : JValue.CreateNull(),
                        ["root"] = Rect(render, value.Rect), ["parent"] = Rect(render, (RectTransform)value.Rect.parent), ["style"] = Style(render, value.Rect) })),
                    ["wearer"] = Rect(render, (RectTransform)map.Require<BindingMap>("artifactCardWearer").transform), ["wearerActive"] = map.Require<BindingMap>("artifactCardWearer").gameObject.activeInHierarchy });
            }
            return result;
        }
        // Static source path + sibling occurrence, exact component type/order and every
        // BindingMap key/type/reference close the mapping. Live count is never substituted.
        static void MapSource(GameObject prototype, GameObject actual)
        {
            var pairs = new List<(Transform Source, Transform Actual)>();
            void Walk(Transform source, Transform live)
            {
                pairs.Add((source, live)); Sources[live.gameObject.GetInstanceID()] = source.gameObject;
                var sourceComponents = source.GetComponents<Component>(); var liveComponents = live.GetComponents<Component>();
                int previousIndex = -1;
                for (int c = 0; c < sourceComponents.Length; c++)
                {
                    var component = sourceComponents[c]; Assert.That(component, Is.Not.Null, "Source component must resolve.");
                    int ordinal = sourceComponents.Take(c).Count(other => other.GetType() == component.GetType());
                    var matches = liveComponents.Select((value, index) => new { Value = value, Index = index }).Where(value => value.Value && value.Value.GetType() == component.GetType()).ToArray();
                    Assert.That(matches.Length, Is.GreaterThan(ordinal), source.name + "/" + component.GetType().Name);
                    Assert.That(matches[ordinal].Index, Is.GreaterThan(previousIndex), "Original component order must be preserved."); previousIndex = matches[ordinal].Index;
                    Sources[matches[ordinal].Value.GetInstanceID()] = component;
                }
                var children = source.Cast<Transform>().ToArray();
                for (int c = 0; c < children.Length; c++)
                {
                    int ordinal = children.Take(c).Count(other => other.name == children[c].name);
                    var matches = live.Cast<Transform>().Where(child => child.name == children[c].name).ToArray();
                    Assert.That(matches.Length, Is.GreaterThan(ordinal), "Full original relative path must resolve: " + source.name + "/" + children[c].name + "#" + ordinal);
                    Walk(children[c], matches[ordinal]);
                }
            }
            Walk(prototype.transform, actual.transform);
            foreach (var pair in pairs)
            {
                var source = pair.Source.GetComponent<BindingMap>(); if (!source) continue;
                var live = pair.Actual.GetComponent<BindingMap>(); source.Validate(); live.Validate();
                var field = typeof(BindingMap).GetField("entries", Hidden);
                Dictionary<string, Object> Entries(BindingMap map) => ((Array)field.GetValue(map)).Cast<object>().ToDictionary(entry => (string)entry.GetType().GetField("key").GetValue(entry), entry => (Object)entry.GetType().GetField("component").GetValue(entry));
                var a = Entries(source); var b = Entries(live); Assert.That(b.Keys, Is.EquivalentTo(a.Keys));
                foreach (var entry in a)
                {
                    var target = b[entry.Key]; Assert.That(target.GetType(), Is.EqualTo(entry.Value.GetType()), entry.Key);
                    Assert.That(Sources.TryGetValue(target.GetInstanceID(), out var mapped), Is.True, "Binding target must have the same structural source: " + entry.Key);
                    Assert.That(mapped, Is.SameAs(entry.Value), "Binding key must reference the exact mapped source object: " + entry.Key);
                }
            }
        }
        static JObject RawIdentity(Object value) => (JObject)Shared.GetMethod("Identity", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { value });
        static JObject Identity(Object value) => RawIdentity(value && Sources.TryGetValue(value.GetInstanceID(), out var source) ? source : value);
        static JObject Rect(AnchorRenderScope render, RectTransform rect)
        {
            var result = (JObject)Shared.GetMethod("Rect", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { render, rect }); result["identity"] = Identity(rect); return result;
        }
        static JObject Style(AnchorRenderScope render, RectTransform rect) => (JObject)Shared.GetMethod("Style", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { render, rect });
        static string Hash(string path) { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(Path.Combine(Application.dataPath, "..", path)))).Replace("-", "").ToLowerInvariant(); }
        static void Save(string path, JObject data) => File.WriteAllText(path, data.ToString());
    }
}
#endif
