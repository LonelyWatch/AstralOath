#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Arena;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using PrefabUtility = global::AstralOath.Editor.NamePrefabs;

namespace AstralOath.Client.Tests
{
    public sealed class FilterTraitLife
    {
        const string Source = "Assets/Game/Modules/Arena/Res/Prefab/HeroRosterFilter.prefab";
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] Kinds = { "Source", "Draft", "Tower", "Home", "Promotion", "Awakening" };
        static readonly string[] Groups = { "element", "class", "rarity" };
        static readonly string[] Selected = { "fire", "warrior", "3" };
        static readonly string[][] OptionKeys = {
            new[] { "all", "fire", "ice", "wind", "light", "dark" },
            new[] { "all", "warrior", "knight", "thief", "ranger", "mage", "soul_weaver" },
            new[] { "all", "6", "5", "4", "3", "2" } };
        [Serializable] sealed class Part
        {
            public string group, option, name, text, sprite; public bool active;
            public Vector2 groupSize, optionsSize, cellSize, size, center, min, max;
        }
        [Serializable] sealed class Owner
        {
            public string kind, host, method; public int width, height; public Vector2 panelSize, parentSize;
            public Vector3 parentScale; public bool rarityReachable, disabledReachable;
            public List<Part> parts = new List<Part>();
        }
        [Serializable] sealed class Picture
        {
            public string kind, state, image, sha256; public int width, height; public Rect crop; public float nonUniformRatio;
            public bool referenceGeometry; public float meanRgbDifference = -1;
        }
        [Serializable] sealed class Receipt
        {
            public string runId, phase, utc, currentKind, currentStage;
            public int currentWidth, currentHeight; public bool complete;
            public string method = "Actual six saved filter instances, View.Validate and real Home/Potion/Arena control constructors; read-only local snapshots, no HTTP. Four match-height camera canvases, zero safe-area inset. All35 latent Rects measured; callbacks only on actually active options. Unrelated host Graphics are hidden only during capture and restored. Controlled panel evidence, not full-page/native acceptance.";
            public List<Owner> owners = new List<Owner>(); public List<Picture> pictures = new List<Picture>();
        }
        sealed class Toolbar { public BindingMap Filter; public GameButton Toggle; public GameText Caption; public Image Power; }
        sealed class Texts : ILocaleService
        {
            readonly Dictionary<string, string> rows = Newtonsoft.Json.Linq.JObject.Parse(
                AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/Arena/Configs/ArenaZhHans.json").text)["rows"]
                .ToDictionary(row => (string)row["key"], row => (string)row["text"]);
            public string TextLocale => "zh-Hans"; public string VoiceLocale => "ja";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => rows.TryGetValue(key, out string value) ? value : key;
        }

        [UnityTest, Timeout(180000)]
        public IEnumerator ActualAttributeOwnersKeepFixedArtworkWhileTheirSlotsResizeAndCallbacksRemainScoped()
        {
            string folder = Environment.GetEnvironmentVariable("ASTRAL_FILTER_TRAIT_QA");
            if (string.IsNullOrWhiteSpace(folder)) folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/filter-anchor-review/Traits"));
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            var sample = Option(source.GetComponent<BindingMap>(), "element", "fire").transform.Find(NodeLabel.Path("Filter choice icon")) as RectTransform;
            bool converted = sample.anchorMin == sample.anchorMax;
            string output = Path.Combine(folder, converted ? "After" : "Before"); Directory.CreateDirectory(output);
            Receipt before = null;
            if (converted)
            {
                string baseline = Path.Combine(folder, "Before", "Owners.json");
                Assert.That(File.Exists(baseline), Is.True, "The actual complete Trait RED baseline is required.");
                before = JsonUtility.FromJson<Receipt>(File.ReadAllText(baseline));
                Assert.That(before.runId, Is.EqualTo("1da3dd750ed84a888de489c9b052f0e0"));
                Assert.That(before.complete && before.owners.Count == 24 && before.pictures.Count == 48, Is.True);
                foreach (var picture in before.pictures)
                {
                    Assert.That(picture.nonUniformRatio, Is.GreaterThan(.01f));
                    using var sha = System.Security.Cryptography.SHA256.Create();
                    Assert.That(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(picture.image))).Replace("-", "").ToLowerInvariant(), Is.EqualTo(picture.sha256));
                }
            }
            var receipt = new Receipt { runId = Guid.NewGuid().ToString("N"), utc = DateTime.UtcNow.ToString("O"), phase = converted ? "FixedTraitInterior" : "FractionalTraitInterior" };
            void Checkpoint() => File.WriteAllText(Path.Combine(output, "Owners.json"), JsonUtility.ToJson(receipt, true));
            Checkpoint();
            // Explicit routes are the same actual Binder routes already exercised by SetGreen.
            var errors = new List<string>();
            foreach (string kind in Kinds)
            {
                try
                {
                    var host = AssetDatabase.LoadAssetAtPath<GameObject>(HostPath(kind));
                    var toolbar = Map(host, kind); toolbar.Filter.Validate();
                    Assert.That(kind == "Source" || PrefabUtility.GetCorrespondingObjectFromOriginalSource(toolbar.Filter.gameObject) == source, Is.True);
                    Assert.That(TraitParts(toolbar.Filter).Count(), Is.EqualTo(35));
                    foreach (string group in Groups) { _ = Option(toolbar.Filter, group, "all"); _ = Option(toolbar.Filter, group, Selected[Array.IndexOf(Groups, group)]); }
                    _ = toolbar.Filter.Require<GameButton>("onlyLocked");
                }
                catch (Exception error) { errors.Add(kind + ": " + error.Message); }
            }
            receipt.currentStage = "All six source routes and35 parts preflighted"; Checkpoint();
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            bool canonical = true, stable = true;
            var firstParts = new Dictionary<string, Part>();
            try
            {
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2464, 1200), new Vector2Int(3440, 1440), new Vector2Int(1280, 1024) })
                {
                    GameObject cameraObject = null, canvasObject = null, events = null; RenderTexture target = null;
                    try
                    {
                        target = RenderTexture.GetTemporary(size.x, size.y, 24, RenderTextureFormat.ARGB32);
                        cameraObject = new GameObject("TraitCamera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
                        camera.targetTexture = target; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(10, 18, 32, 255);
                        camera.cullingMask = 1 << 31; camera.nearClipPlane = .1f; camera.farClipPlane = 10;
                        canvasObject = new GameObject("TraitCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)); canvasObject.layer = 31;
                        var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = camera; canvas.planeDistance = 1; canvas.scaleFactor = size.y / 1080f;
                        if (!EventSystem.current) events = new GameObject("TraitEvents", typeof(EventSystem), typeof(StandaloneInputModule));
                        foreach (string kind in Kinds)
                        {
                            receipt.currentKind = kind; receipt.currentWidth = size.x; receipt.currentHeight = size.y;
                            receipt.currentStage = "Initializing actual owner"; Checkpoint();
                            using var fixture = new Fixture(kind, canvasObject.transform);
                            yield return fixture.Open();
                            receipt.currentStage = "Opening actual filter callback"; Checkpoint();
                            fixture.Toolbar.Toggle.onClick.Invoke(); yield return new WaitForSecondsRealtime(.35f);
                            Assert.That(fixture.Filter.gameObject.activeInHierarchy, Is.True);
                            Canvas.ForceUpdateCanvases(); yield return null;
                            var panel = fixture.Filter.Require<RectTransform>("panel");
                            var disabled = fixture.Filter.Require<GameButton>("onlyLocked");
                            var owner = new Owner { kind = kind, host = HostPath(kind), method = fixture.Method, width = size.x, height = size.y,
                                panelSize = panel.rect.size, parentSize = ((RectTransform)fixture.Filter.transform.parent).rect.size, parentScale = fixture.Filter.transform.parent.localScale,
                                rarityReachable = fixture.Filter.Require<BindingMap>("rarity").gameObject.activeInHierarchy, disabledReachable = disabled.gameObject.activeInHierarchy };
                            receipt.owners.Add(owner);
                            foreach (var item in TraitParts(fixture.Filter))
                            {
                                var rect = item.Rect; var cell = (RectTransform)rect.parent; var bounds = Bounds(rect, cell);
                                var part = new Part { group = item.Group, option = item.Option, name = item.Name, active = rect.gameObject.activeInHierarchy,
                                    groupSize = fixture.Filter.Require<BindingMap>(item.Group).GetComponent<RectTransform>().rect.size,
                                    optionsSize = fixture.Filter.Require<BindingMap>(item.Group).Require<RectTransform>("options").rect.size,
                                    cellSize = cell.rect.size, size = bounds.size, center = bounds.center - cell.rect.center, min = rect.anchorMin, max = rect.anchorMax,
                                    text = rect.GetComponent<GameText>() ? rect.GetComponent<GameText>().text : null,
                                    sprite = rect.GetComponent<Image>() && rect.GetComponent<Image>().sprite ? rect.GetComponent<Image>().sprite.name : null };
                                owner.parts.Add(part);
                                bool fixedPart = item.Name == "Icon" || (item.Group == "rarity" && item.Option != "all");
                                canonical &= fixedPart ? rect.anchorMin == Vector2.one * .5f && rect.anchorMax == rect.anchorMin && rect.sizeDelta.x > 0 && rect.sizeDelta.y > 0 :
                                    rect.anchorMin == Vector2.zero && rect.anchorMax == Vector2.one && rect.offsetMin == Vector2.zero && rect.offsetMax == Vector2.zero;
                                if (!fixedPart) continue;
                                string key = item.Group + "/" + item.Option + "/" + item.Name;
                                if (!firstParts.TryGetValue(key, out var prior)) firstParts.Add(key, part);
                                else stable &= Vector2.Distance(part.size, prior.size) < .01f && Vector2.Distance(part.center, prior.center) < .01f;
                            }
                            Assert.That(owner.parts.Count, Is.EqualTo(35));
                            receipt.currentStage = "Read actual35 parts and responsive parents"; Checkpoint();
                            if (before != null) CompareOwner(owner, before.owners.Single(prior => prior.kind == kind && prior.width == size.x && prior.height == size.y));
                            Save("Default");
                            for (int index = 0; index < Groups.Length; index++)
                            {
                                string group = Groups[index];
                                if (!fixture.Filter.Require<BindingMap>(group).gameObject.activeInHierarchy) continue;
                                var option = Option(fixture.Filter, group, Selected[index]);
                                Assert.That(option.Require<GameButton>("button").gameObject.activeInHierarchy, Is.True);
                                option.Require<GameButton>("button").onClick.Invoke();
                                Assert.That(option.Require<Image>("on").enabled, Is.True);
                                Assert.That(Option(fixture.Filter, group, "all").Require<Image>("on").enabled, Is.False);
                            }
                            Assert.That(fixture.Controls.Matches("fire", "warrior", 1, 3, Array.Empty<string>()), Is.True);
                            Assert.That(fixture.Controls.Matches("ice", "warrior", 1, 3, Array.Empty<string>()), Is.False);
                            Assert.That(disabled.interactable, Is.False);
                            if (owner.disabledReachable) disabled.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                            Assert.That(fixture.Controls.Matches("ice", "warrior", 1, 3, Array.Empty<string>()), Is.False);
                            Canvas.ForceUpdateCanvases(); yield return null; Save("Selected");
                            fixture.Controls.Close(); yield return new WaitForSecondsRealtime(.35f);
                            Assert.That(fixture.Filter.gameObject.activeSelf, Is.False);
                            Option(fixture.Filter, "element", "fire").Require<GameButton>("button").onClick.Invoke();
                            Assert.That(fixture.Controls.Matches("ice", "warrior", 1, 3, Array.Empty<string>()), Is.False, "Closed filter releases its option callbacks.");
                            fixture.Toolbar.Toggle.onClick.Invoke(); yield return new WaitForSecondsRealtime(.35f);
                            Option(fixture.Filter, "element", "fire").Require<GameButton>("button").onClick.Invoke();
                            Assert.That(Option(fixture.Filter, "element", "all").Require<Image>("on").enabled, Is.True, "Reopen binds exactly one live option listener.");
                            fixture.Controls.Close(); yield return new WaitForSecondsRealtime(.35f);
                            receipt.currentStage = "Closed and reopened actual owner; scoped callbacks verified"; Checkpoint();

                            void Save(string state)
                            {
                                foreach (var child in fixture.Host.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
                                Canvas.ForceUpdateCanvases(); var crop = Crop(panel, camera, size);
                                string file = Path.Combine(output, kind.Substring(0, 1) + state.Substring(0, 1) + size.x + "X" + size.y + ".png");
                                var unrelated = fixture.Host.GetComponentsInChildren<Graphic>(true).Where(graphic => !graphic.transform.IsChildOf(fixture.Filter.transform))
                                    .Select(graphic => (graphic, graphic.enabled)).ToArray();
                                float ratio;
                                try { foreach (var item in unrelated) item.graphic.enabled = false; Canvas.ForceUpdateCanvases(); ratio = Capture(camera, target, crop, file); }
                                finally { foreach (var item in unrelated) if (item.graphic) item.graphic.enabled = item.enabled; Canvas.ForceUpdateCanvases(); }
                                using var sha = System.Security.Cryptography.SHA256.Create();
                                var picture = new Picture { kind = kind, state = state, width = size.x, height = size.y, image = file, crop = crop, nonUniformRatio = ratio,
                                    referenceGeometry = size.x == 2464 && (kind == "Home" || kind == "Tower"),
                                    sha256 = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant() };
                                receipt.pictures.Add(picture);
                                if (before != null)
                                {
                                    var prior = before.pictures.Single(item => item.kind == kind && item.state == state && item.width == size.x && item.height == size.y);
                                    Assert.That(crop, Is.EqualTo(prior.crop), "The existing responsive panel crop stays unchanged.");
                                    picture.meanRgbDifference = PixelDifference(prior.image, file);
                                }
                                receipt.currentStage = "Captured " + state; Checkpoint();
                                Assert.That(ratio, Is.GreaterThan(.01f), "Before requires rendered filter content, not a clear-color frame.");
                                if (before != null && picture.referenceGeometry)
                                    Assert.That(picture.meanRgbDifference, Is.LessThanOrEqualTo(1.5f), "The actual Home/Tower2464 reference pixels must stay stable; other widths intentionally replace proportional glyph stretching.");
                            }
                        }
                    }
                    finally
                    {
                        if (canvasObject) Object.DestroyImmediate(canvasObject); if (events) Object.DestroyImmediate(events);
                        if (cameraObject) { cameraObject.GetComponent<Camera>().targetTexture = null; Object.DestroyImmediate(cameraObject); }
                        if (target) RenderTexture.ReleaseTemporary(target);
                    }
                }
            }
            finally { Checkpoint(); }
            receipt.complete = receipt.owners.Count == 24 && receipt.pictures.Count == 48;
            receipt.currentStage = "All24 owners/48 frames captured; checking fixed-art contract"; Checkpoint();
            Assert.That(receipt.complete, Is.True);
            Assert.That(canonical && stable, Is.True, "Trait35 must use fixed glyph/numeric-label units and standard fill for All/empty labels while responsive slots keep resizing. canonical=" + canonical + " glyphStable=" + stable);
        }

        static IEnumerable<(string Group, string Option, string Name, RectTransform Rect)> TraitParts(BindingMap filter)
        {
            foreach (string group in Groups)
                foreach (Transform child in filter.Require<BindingMap>(group).Require<RectTransform>("options"))
                {
                    var map = child.GetComponent<BindingMap>();
                    string key = OptionKeys[Array.IndexOf(Groups, group)].Single(value => NodeLabel.Path(value) == child.name);
                    var icon = child.Find(NodeLabel.Path("Filter choice icon")) as RectTransform;
                    if (icon) yield return (group, key, "Icon", icon);
                    yield return (group, key, "Label", map.Require<GameText>("label").rectTransform);
                }
        }
        static BindingMap Option(BindingMap filter, string group, string key) => filter.Require<BindingMap>(group).Require<RectTransform>("options")
            .Find(NodeLabel.Path(key)).GetComponent<BindingMap>();
        static string HostPath(string kind) => kind == "Source" ? Source : kind == "Draft" ? "Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab" :
            kind == "Tower" ? "Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab" : "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab";
        static Toolbar Map(GameObject host, string kind)
        {
            var page = host.GetComponent<BindingMap>(); page.Validate();
            if (kind == "Source") return new Toolbar { Filter = page };
            if (kind == "Draft") return new Toolbar { Filter = page.Require<GameObject>("rosterFilters").GetComponent<BindingMap>(), Toggle = page.Require<GameButton>("openRosterFilters"), Caption = page.Require<GameText>("rosterFilterLabel") };
            if (kind == "Tower")
            {
                var ui = page.Require<GameObject>("overlay").GetComponent<BindingMap>();
                return new Toolbar { Filter = ui.Require<BindingMap>("filters"), Toggle = ui.Require<GameButton>("sort"), Caption = ui.Require<GameText>("order"), Power = ui.Require<Image>("orderPowerIcon") };
            }
            if (kind == "Home") return new Toolbar { Filter = page.Require<BindingMap>("rosterTools").Require<GameObject>("filters").GetComponent<BindingMap>(), Toggle = page.Require<GameButton>("rosterFilterButton"), Caption = page.Require<GameText>("rosterSortCaption"), Power = page.Require<Image>("rosterPowerIcon") };
            var picker = page.Require<BindingMap>("bagPotionPicker");
            return new Toolbar { Filter = picker.Require<BindingMap>(kind == "Awakening" ? "awakeningFilter" : "filter"), Toggle = picker.Require<GameButton>("sort"), Caption = picker.Require<GameText>("order") };
        }
        sealed class Fixture : IDisposable
        {
            readonly BindingScope scope = new BindingScope(CancellationToken.None); readonly string kind;
            readonly UIBaseView view; readonly BindingMap page; readonly WindowCoordinator windows;
            GameObject dummy;
            public readonly GameObject Host; public readonly Toolbar Toolbar;
            public BindingMap Filter => Toolbar.Filter; public RosterFilterControls Controls; public string Method;
            public Fixture(string kind, Transform canvas)
            {
                this.kind = kind;
                try
                {
                Host = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HostPath(kind)), canvas, false); Host.SetActive(false);
                page = Host.GetComponent<BindingMap>();
                if (kind == "Draft") view = new ArenaDraft(); else if (kind == "Tower") view = new ArenaTower(); else if (kind != "Source") view = new HeroInventory();
                if (view != null) typeof(UIBaseView).GetMethod("Attach", Members).Invoke(view, new object[] { Host });
                Host.SetActive(true); Canvas.ForceUpdateCanvases();
                if (view is HeroInventory) typeof(HeroInventory).GetMethod("FitInventoryLayout", Members).Invoke(view, new object[] { true });
                if (view is ArenaDraft) typeof(ArenaDraft).GetMethod("FitLayout", Members).Invoke(view, null);
                Toolbar = Map(Host, kind);
                if (!(view is HeroInventory)) for (var parent = Filter.transform.parent; parent && parent != canvas; parent = parent.parent) parent.gameObject.SetActive(true);
                windows = new WindowCoordinator(scope.Token); scope.Add(windows.Dispose);
                windows.ShowPageAsync(_ => Task.CompletedTask).GetAwaiter().GetResult();
                if (kind != "Source") return;
                dummy = new GameObject("TraitToggle", typeof(RectTransform), typeof(Image), typeof(GameButton)); dummy.transform.SetParent(canvas, false);
                var rect = (RectTransform)dummy.transform; rect.sizeDelta = Vector2.one; rect.anchoredPosition = new Vector2(-10000, -10000);
                Toolbar.Toggle = dummy.GetComponent<GameButton>(); Toolbar.Toggle.targetGraphic = dummy.GetComponent<Image>();
                Toolbar.Caption = new GameObject("TraitCaption", typeof(RectTransform), typeof(GameText)).GetComponent<GameText>(); Toolbar.Caption.transform.SetParent(dummy.transform, false);
                Toolbar.Caption.font = Filter.Require<GameText>("sort_name_label").font; Toolbar.Caption.fontSharedMaterial = Toolbar.Caption.font.material;
                }
                catch { Dispose(); throw; }
            }
            public IEnumerator Open()
            {
                var locale = new Texts(); Method = "Actual ArenaDraftRosterFilter wrapper or standalone shared control";
                if (view is HeroInventory inventory)
                {
                    bool potion = kind == "Promotion" || kind == "Awakening";
                    var account = new HeroInventorySnapshot { capacity = 10, used = 0, heroes = Array.Empty<HeroInventoryItem>() };
                    var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                    var binder = new HeroInventoryBinder(inventory, art, global::AstralOath.Editor.TestCharacterArt.Open(inventory.Root), locale, _ => Task.FromResult(account), () => Task.CompletedTask);
                    var opening = binder.OpenAsync(!potion, scope, account, null); while (!opening.IsCompleted) yield return null; opening.GetAwaiter().GetResult();
                    if (potion)
                    {
                        var tab = typeof(HeroInventoryBinder).GetField("tab", Members); tab.SetValue(binder, Enum.Parse(tab.FieldType, "Tools"));
                        typeof(HeroInventoryBinder).GetField("growthBagState", Members).SetValue(binder, new HeroGrowthBagState { items = new[] {
                            new HeroGrowthItem { itemId = "TraitPotion", category = "tool", subcategory = "all", action = kind == "Awakening" ? "awaken" : "ascend", name = "测量药水", value = 6, rarity = 4, quantity = 1 } } });
                        typeof(HeroInventoryBinder).GetMethod("PaintGrowthTabVisibility", Members).Invoke(binder, null);
                        typeof(HeroInventoryBinder).GetMethod("PaintGrowthBag", Members).Invoke(binder, null);
                        page.Require<BindingMap>("bagGrowth").Require<GameButton>("use").onClick.Invoke(); yield return new WaitForSecondsRealtime(.4f);
                    }
                    Controls = (RosterFilterControls)typeof(HeroInventoryBinder).GetField(potion ? "potionFilters" : "rosterFilters", Members).GetValue(binder);
                    Method = "HeroInventoryBinder.OpenAsync(" + (!potion) + ")" + (potion ? "+real GrowthBag.Use/OpenPotionPicker" : "+BindRosterTools");
                }
                else if (view != null)
                {
                    var wrapper = typeof(ArenaDraft).Assembly.GetType("AstralOath.Client.Arena.ArenaDraftRosterFilter", true);
                    Controls = (RosterFilterControls)Activator.CreateInstance(wrapper, BindingFlags.Instance | BindingFlags.NonPublic, null,
                        kind == "Draft" ? new object[] { view, locale, windows, (Action)(() => { }), false } :
                        new object[] { Filter, Toolbar.Toggle, Toolbar.Caption, locale, windows, (Action)(() => { }), true, false, Toolbar.Power }, null);
                    Controls.Bind(scope);
                }
                else
                {
                    Controls = new RosterFilterControls(Filter, Toolbar.Toggle, Toolbar.Caption, locale, windows, () => { }, "test/trait-Source", "level", new[] { "stars", "level", "name", "acquired", "power" });
                    Controls.Bind(scope);
                }
                Assert.That(Controls, Is.Not.Null);
                Assert.That(typeof(RosterFilterControls).GetField("panel", Members).GetValue(Controls), Is.SameAs(Filter));
                Assert.That(typeof(RosterFilterControls).GetField("toggle", Members).GetValue(Controls), Is.SameAs(Toolbar.Toggle));
                Assert.That(typeof(RosterFilterControls).GetField("caption", Members).GetValue(Controls), Is.SameAs(Toolbar.Caption));
                Assert.That(typeof(RosterFilterControls).GetField("toolbarPower", Members).GetValue(Controls), Is.SameAs(Toolbar.Power));
            }
            public void Dispose()
            {
                try { scope.Dispose(); }
                finally { if (dummy) Object.DestroyImmediate(dummy); if (Host) Object.DestroyImmediate(Host); }
            }
        }
        static Rect Bounds(RectTransform rect, RectTransform owner)
        {
            var corners = new Vector3[4]; rect.GetWorldCorners(corners); var points = corners.Select(owner.InverseTransformPoint).ToArray();
            return Rect.MinMaxRect(points.Min(point => point.x), points.Min(point => point.y), points.Max(point => point.x), points.Max(point => point.y));
        }
        static void CompareOwner(Owner actual, Owner before)
        {
            Assert.That(Vector2.Distance(actual.panelSize, before.panelSize), Is.LessThan(.01f));
            Assert.That(Vector2.Distance(actual.parentSize, before.parentSize), Is.LessThan(.01f));
            Assert.That(Vector3.Distance(actual.parentScale, before.parentScale), Is.LessThan(.001f));
            Assert.That(actual.rarityReachable, Is.EqualTo(before.rarityReachable));
            Assert.That(actual.disabledReachable, Is.EqualTo(before.disabledReachable));
            foreach (var part in actual.parts)
            {
                var prior = before.parts.Single(item => item.group == part.group && item.option == part.option && item.name == part.name);
                Assert.That(Vector2.Distance(part.groupSize, prior.groupSize), Is.LessThan(.01f));
                Assert.That(Vector2.Distance(part.optionsSize, prior.optionsSize), Is.LessThan(.01f));
                Assert.That(Vector2.Distance(part.cellSize, prior.cellSize), Is.LessThan(.01f), "The variable slot remains under its existing owner.");
                Assert.That(part.active, Is.EqualTo(prior.active));
                Assert.That(part.text ?? "", Is.EqualTo(prior.text ?? "")); Assert.That(part.sprite ?? "", Is.EqualTo(prior.sprite ?? ""));
                bool fixedPart = part.name == "Icon" || (part.group == "rarity" && part.option != "all");
                if (!fixedPart || actual.width != 2464 || (actual.kind != "Home" && actual.kind != "Tower")) continue;
                Assert.That(Vector2.Distance(part.size, prior.size), Is.LessThan(.01f));
                Assert.That(Vector2.Distance(part.center, prior.center), Is.LessThan(.01f));
            }
        }
        static float PixelDifference(string before, string after)
        {
            var first = new Texture2D(2, 2, TextureFormat.RGB24, false); var second = new Texture2D(2, 2, TextureFormat.RGB24, false);
            try
            {
                Assert.That(first.LoadImage(File.ReadAllBytes(before)) && second.LoadImage(File.ReadAllBytes(after)), Is.True);
                Assert.That(new Vector2Int(second.width, second.height), Is.EqualTo(new Vector2Int(first.width, first.height)));
                var a = first.GetPixels32(); var b = second.GetPixels32(); long difference = 0;
                for (int i = 0; i < a.Length; i++) difference += Mathf.Abs(a[i].r - b[i].r) + Mathf.Abs(a[i].g - b[i].g) + Mathf.Abs(a[i].b - b[i].b);
                return difference / (a.Length * 3f);
            }
            finally { Object.DestroyImmediate(first); Object.DestroyImmediate(second); }
        }
        static Rect Crop(RectTransform panel, Camera camera, Vector2Int size)
        {
            var corners = new Vector3[4]; panel.GetWorldCorners(corners); var points = corners.Select(point => RectTransformUtility.WorldToScreenPoint(camera, point)).ToArray();
            int left = Mathf.Clamp(Mathf.FloorToInt(points.Min(point => point.x)) - 4, 0, size.x - 1), bottom = Mathf.Clamp(Mathf.FloorToInt(points.Min(point => point.y)) - 4, 0, size.y - 1);
            return new Rect(left, bottom, Mathf.Clamp(Mathf.CeilToInt(points.Max(point => point.x)) + 4, left + 1, size.x) - left, Mathf.Clamp(Mathf.CeilToInt(points.Max(point => point.y)) + 4, bottom + 1, size.y) - bottom);
        }
        static float Capture(Camera camera, RenderTexture target, Rect crop, string file)
        {
            var previous = RenderTexture.active; var pixels = new Texture2D((int)crop.width, (int)crop.height, TextureFormat.RGB24, false);
            try
            {
                camera.Render(); RenderTexture.active = target; pixels.ReadPixels(crop, 0, 0); pixels.Apply(); File.WriteAllBytes(file, pixels.EncodeToPNG());
                var colors = pixels.GetPixels32(); var first = colors[0]; int varied = 0;
                foreach (var color in colors) if (Mathf.Abs(color.r - first.r) > 8 || Mathf.Abs(color.g - first.g) > 8 || Mathf.Abs(color.b - first.b) > 8) varied++;
                return (float)varied / colors.Length;
            }
            finally { RenderTexture.active = previous; Object.DestroyImmediate(pixels); }
        }
    }
}
#endif
