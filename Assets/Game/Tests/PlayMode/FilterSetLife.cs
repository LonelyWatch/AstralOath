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
    public sealed class FilterSetLife
    {
        const string FilterPath = "Assets/Game/Common/Res/Prefab/HeroRosterFilter.prefab";
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] Sets = { "attack", "defense", "health", "speed", "critical", "destruction", "hit", "resistance",
            "lifesteal", "counter", "unity", "immunity", "rage", "penetration", "revenge", "injury", "protection", "torrent", "riposte", "revenant" };
        [Serializable] sealed class Part
        {
            public string set, name; public Vector2 size, centerFromLeft, min, max; public float left, right;
        }
        [Serializable] sealed class Owner
        {
            public string kind, host, fitMethod; public int width, height; public bool setsReachable;
            public Vector2 canvasSize, filterParentSize, panelSize, popupSize, viewportSize, contentSize, cellSize;
            public Vector3 parentScale; public List<Part> parts = new List<Part>();
        }
        [Serializable] sealed class Picture
        {
            public string kind, state, image, sha256; public int width, height; public Rect crop; public float nonUniformRatio;
            public bool referenceGeometry; public float meanRgbDifference = -1;
        }
        [Serializable] sealed class Receipt
        {
            public string phase, currentKind, currentStage, runId, startedUtc;
            public bool complete;
            public int currentWidth, currentHeight;
            public string method = "Actual saved six filter instances in their saved host hierarchies, actual View/Binder routes with controlled read-only inventory snapshots and no HTTP. Existing HeroInventory.FitInventoryLayout and ArenaDraft.FitLayout own fitted containers. Match-height camera Canvas, zero safe-area insets. Actual RosterFilterControls callbacks where chooseSet is available; hidden variants use a marked layout-only probe. Capture temporarily hides and restores unrelated host Graphics without changing parents, callbacks or filter Graphics. No battle/full-page/native acceptance.";
            public List<Owner> owners = new List<Owner>(); public List<Picture> pictures = new List<Picture>();
            public List<ToolbarRecord> toolbars = new List<ToolbarRecord>();
        }
        [Serializable] sealed class ToolbarRecord { public string kind, host, route, filter, toggle, caption, power; }
        sealed class MappedToolbar
        {
            public string Kind, Route; public BindingMap Filter; public GameButton Toggle; public GameText Caption; public Image Power;
        }
        static readonly string[] Hosts = { FilterPath, "Assets/Game/Modules/Arena/Res/Prefab/ArenaDraft.prefab",
            "Assets/Game/Modules/Arena/Res/Prefab/ArenaTower.prefab", "Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab" };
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
        public IEnumerator SavedOwnersDeclareFixedSetArtworkAcrossWidthsWithoutChangingAvailabilityOrSelection()
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(FilterPath);
            var first = source.GetComponent<BindingMap>().Require<Image>("setCheck.speed").rectTransform;
            bool converted = first.anchorMin == first.anchorMax;
            string folder = Environment.GetEnvironmentVariable("ASTRAL_FILTER_SET_QA");
            if (string.IsNullOrWhiteSpace(folder)) folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/filter-anchor-review/Sets"));
            string output = Path.Combine(folder, converted ? "After" : "Before"); Directory.CreateDirectory(output);
            Receipt before = null;
            if (converted)
            {
                string baseline = Path.Combine(folder, "Before", "Owners.json");
                Assert.That(File.Exists(baseline), Is.True, "The actual nonblank SetRed6 baseline is required.");
                before = JsonUtility.FromJson<Receipt>(File.ReadAllText(baseline));
                Assert.That(before.runId, Is.EqualTo("fc715436459c4890a29fb243b34c21d3"));
                Assert.That(before.complete && before.owners.Count == 24 && before.pictures.Count == 36, Is.True);
                foreach (var picture in before.pictures)
                {
                    Assert.That(picture.nonUniformRatio, Is.GreaterThan(.01f));
                    using var sha = System.Security.Cryptography.SHA256.Create();
                    Assert.That(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(picture.image))).Replace("-", "").ToLowerInvariant(), Is.EqualTo(picture.sha256));
                }
            }
            var receipt = new Receipt { phase = converted ? "FixedSetInterior" : "FractionalSetInterior", runId = Guid.NewGuid().ToString("N"), startedUtc = DateTime.UtcNow.ToString("O") };
            void Checkpoint() => File.WriteAllText(Path.Combine(output, "Owners.json"), JsonUtility.ToJson(receipt, true));
            Checkpoint();
            // Resolve all six source routes before any owner setup or asynchronous click.
            // These are the explicit View/Binder bindings, never hierarchy guesses.
            var setupErrors = new List<string>();
            foreach (string path in Hosts)
            {
                try
                {
                    var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    foreach (var toolbar in GetMappedToolbars(prefab, path))
                    {
                        var expected = toolbar.Kind == "Tower"
                            ? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab")
                                .GetComponent<BindingMap>().Require<BindingMap>("filters").gameObject
                            : source;
                        Assert.That(path == FilterPath || PrefabUtility.GetCorrespondingObjectFromOriginalSource(toolbar.Filter.gameObject) == expected, Is.True);
                        toolbar.Filter.Validate();
                        foreach (string key in Sets) { _ = toolbar.Filter.Require<GameButton>("set." + key); _ = toolbar.Filter.Require<Image>("setCheck." + key); }
                        receipt.toolbars.Add(new ToolbarRecord { kind = toolbar.Kind, host = path, route = toolbar.Route, filter = toolbar.Filter.name,
                            toggle = toolbar.Toggle ? toolbar.Toggle.name : "Standalone fixture", caption = toolbar.Caption ? toolbar.Caption.name : "Standalone fixture",
                            power = toolbar.Power ? toolbar.Power.name : "None" });
                    }
                }
                catch (Exception error) { setupErrors.Add(path + ": " + error.Message); }
            }
            receipt.currentStage = "All source toolbar routes preflighted"; Checkpoint();
            Assert.That(setupErrors, Is.Empty, string.Join("\n", setupErrors));
            Assert.That(receipt.toolbars.Count, Is.EqualTo(6));
            var canonical = true; var glyphStable = true; var textEdgesStable = true;
            var firstParts = new Dictionary<string, Part>();
            try
            {
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2464, 1200), new Vector2Int(3440, 1440), new Vector2Int(1280, 1024) })
                {
                    GameObject canvasObject = null, cameraObject = null, events = null; RenderTexture target = null;
                    try
                    {
                        target = RenderTexture.GetTemporary(size.x, size.y, 24, RenderTextureFormat.ARGB32);
                        cameraObject = new GameObject("SetCamera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
                        camera.targetTexture = target; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(10, 18, 32, 255);
                        camera.cullingMask = 1 << 31; camera.nearClipPlane = .1f; camera.farClipPlane = 10;
                        canvasObject = new GameObject("SetCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
                        canvasObject.layer = 31; // The screen-space Canvas itself must pass the capture camera's culling mask.
                        var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = camera; canvas.planeDistance = 1; canvas.scaleFactor = size.y / 1080f;
                        if (!EventSystem.current) events = new GameObject("SetEvents", typeof(EventSystem), typeof(StandaloneInputModule));
                        foreach (string path in Hosts)
                        {
                            GameObject host = null;
                            try
                            {
                                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                                host = Object.Instantiate(prefab, canvasObject.transform, false); host.SetActive(false);
                                var mapped = GetMappedToolbars(host, path); var filters = mapped.Select(item => item.Filter).ToArray();
                                Assert.That(filters.Length, Is.EqualTo(path.Contains("HeroInventory") ? 3 : 1));
                                var page = host.GetComponent<BindingMap>(); UIBaseView view = null; string fit = "Saved host; no extra fit owner";
                                if (path.Contains("HeroInventory")) view = new HeroInventory();
                                else if (path.Contains("ArenaDraft")) view = new ArenaDraft();
                                else if (path.Contains("ArenaTower")) view = new ArenaTower();
                                if (view != null) typeof(UIBaseView).GetMethod("Attach", Members).Invoke(view, new object[] { host });
                                host.SetActive(true); Canvas.ForceUpdateCanvases();
                                if (view is HeroInventory) { typeof(HeroInventory).GetMethod("FitInventoryLayout", Members).Invoke(view, new object[] { true }); fit = "HeroInventory.FitInventoryLayout(true)"; }
                                if (view is ArenaDraft) { typeof(ArenaDraft).GetMethod("FitLayout", Members).Invoke(view, null); fit = "ArenaDraft.FitLayout()"; }
                                foreach (var toolbar in mapped)
                                {
                                    var filter = toolbar.Filter;
                                    using var scope = new BindingScope(CancellationToken.None);
                                    foreach (var other in filters) other.gameObject.SetActive(false);
                                    if (!path.Contains("HeroInventory"))
                                        for (var parent = filter.transform.parent; parent && parent != canvasObject.transform; parent = parent.parent) parent.gameObject.SetActive(true);
                                    string kind = toolbar.Kind;
                                    bool potion = kind == "Promotion" || kind == "Awakening";
                                    receipt.currentKind = kind; receipt.currentWidth = size.x; receipt.currentHeight = size.y;
                                    receipt.currentStage = "Initializing actual owner Binder"; Checkpoint();
                                    var toggleObject = new GameObject("SetToggle", typeof(RectTransform), typeof(Image), typeof(GameButton));
                                    toggleObject.transform.SetParent(canvasObject.transform, false);
                                    var toggleRect = (RectTransform)toggleObject.transform;
                                    toggleRect.anchorMin = toggleRect.anchorMax = Vector2.one * .5f;
                                    toggleRect.sizeDelta = Vector2.one; toggleRect.anchoredPosition = new Vector2(-10000, -10000);
                                    var toggle = toggleObject.GetComponent<GameButton>(); toggle.targetGraphic = toggleObject.GetComponent<Image>();
                                    var caption = new GameObject("SetCaption", typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
                                    caption.transform.SetParent(toggleObject.transform, false); caption.font = filter.Require<GameText>("sort_name_label").font;
                                    caption.fontSharedMaterial = caption.font.material;
                                    int changes = 0; var windows = new WindowCoordinator(scope.Token); scope.Add(windows.Dispose);
                                    windows.ShowPageAsync(_ => Task.CompletedTask).GetAwaiter().GetResult();
                                    RosterFilterControls controls;
                                    if (view is HeroInventory inventory)
                                    {
                                        var account = new HeroInventorySnapshot { capacity = 10, used = 0, heroes = Array.Empty<HeroInventoryItem>() };
                                        // The archived pixel baseline covers the original 20 authored cells without a set catalog.
                                        // GearSetViewTests separately opens the same production page with all 24 sets.
                                        var art = Object.Instantiate(AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset"));
                                        scope.Add(() => Object.Destroy(art));
                                        art.gearCards = null;
                                        var binder = new HeroInventoryBinder(inventory, art, global::AstralOath.Editor.TestCharacterArt.Open(inventory.Root), new Texts(), _ => Task.FromResult(account), () => Task.CompletedTask);
                                        var opening = binder.OpenAsync(!potion, scope, account, null);
                                        while (!opening.IsCompleted) yield return null;
                                        opening.GetAwaiter().GetResult();
                                        if (potion)
                                        {
                                            SeedPotion(binder, page, kind == "Awakening");
                                            page.Require<BindingMap>("bagGrowth").Require<GameButton>("use").onClick.Invoke();
                                            yield return new WaitForSecondsRealtime(.4f);
                                        }
                                        controls = (RosterFilterControls)typeof(HeroInventoryBinder).GetField(potion ? "potionFilters" : "rosterFilters", Members).GetValue(binder);
                                        Assert.That(controls, Is.Not.Null, kind + " must use the actual HeroInventoryBinder control.");
                                        toggle = (GameButton)typeof(RosterFilterControls).GetField("toggle", Members).GetValue(controls);
                                        fit = "HeroInventoryBinder.OpenAsync(" + (!potion) + ")" + (potion ? "+real GrowthBag.Use/OpenPotionPicker" : "+BindRosterTools");
                                    }
                                    else if (view is ArenaDraft || view is ArenaTower)
                                    {
                                        var wrapper = typeof(ArenaDraft).Assembly.GetType("AstralOath.Client.Arena.ArenaDraftRosterFilter", true);
                                        if (view is ArenaDraft)
                                            controls = (RosterFilterControls)Activator.CreateInstance(wrapper, BindingFlags.Instance | BindingFlags.NonPublic, null,
                                                new object[] { view, new Texts(), windows, (Action)(() => changes++), false }, null);
                                        else
                                        {
                                            controls = (RosterFilterControls)Activator.CreateInstance(wrapper, BindingFlags.Instance | BindingFlags.NonPublic, null,
                                                new object[] { filter, toolbar.Toggle, toolbar.Caption, new Texts(), windows,
                                                    (Action)(() => changes++), true, false, toolbar.Power }, null);
                                        }
                                        controls.Bind(scope);
                                        toggle = (GameButton)typeof(RosterFilterControls).GetField("toggle", Members).GetValue(controls);
                                    }
                                    else
                                    {
                                        controls = new RosterFilterControls(filter, toggle, caption, new Texts(), windows, () => changes++,
                                            "test/set-Source", "level", new[] { "stars", "level", "name", "acquired", "power" });
                                        controls.Bind(scope);
                                    }
                                    Assert.That(typeof(RosterFilterControls).GetField("panel", Members).GetValue(controls), Is.SameAs(toolbar.Filter));
                                    if (toolbar.Toggle)
                                    {
                                        Assert.That(toggle, Is.SameAs(toolbar.Toggle), kind + " actual Binder toggle must match its mapped toolbar.");
                                        Assert.That(typeof(RosterFilterControls).GetField("caption", Members).GetValue(controls), Is.SameAs(toolbar.Caption));
                                        Assert.That(typeof(RosterFilterControls).GetField("toolbarPower", Members).GetValue(controls), Is.SameAs(toolbar.Power));
                                    }
                                    receipt.currentKind = kind; receipt.currentWidth = size.x; receipt.currentHeight = size.y;
                                    receipt.currentStage = "Opening actual filter callback"; Checkpoint();
                                    toggle.onClick.Invoke(); yield return new WaitForSecondsRealtime(.35f);
                                    var popup = (RectTransform)filter.Require<GameObject>("sets").transform;
                                    bool reachable = filter.Require<GameButton>("chooseSet").gameObject.activeSelf;
                                    if (reachable) filter.Require<GameButton>("chooseSet").onClick.Invoke();
                                    else popup.gameObject.SetActive(true); // Layout-only probe; never claim an unavailable UI path is reachable.
                                    yield return new WaitForSecondsRealtime(.35f);
                                    var scroll = popup.GetComponentInChildren<ScrollRect>(true); scroll.inertia = false; scroll.velocity = Vector2.zero;
                                    LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content); Canvas.ForceUpdateCanvases(); yield return null;
                                    scroll.verticalNormalizedPosition = 1; Canvas.ForceUpdateCanvases();
                                    var owner = new Owner { kind = kind, host = path, width = size.x, height = size.y, fitMethod = fit, setsReachable = reachable,
                                        canvasSize = ((RectTransform)canvasObject.transform).rect.size, filterParentSize = ((RectTransform)filter.transform.parent).rect.size,
                                        parentScale = filter.transform.parent.localScale, panelSize = filter.Require<RectTransform>("panel").rect.size,
                                        popupSize = popup.rect.size, viewportSize = scroll.viewport.rect.size, contentSize = scroll.content.rect.size };
                                    receipt.owners.Add(owner);
                                    receipt.currentStage = "Reading actual layout"; Checkpoint();
                                    foreach (string set in Sets)
                                    {
                                        var row = filter.Require<GameButton>("set." + set).GetComponent<RectTransform>(); owner.cellSize = row.rect.size;
                                        Assert.That(row.rect.height, Is.EqualTo(72).Within(.01f));
                                        foreach (string name in new[] { "Set checkbox", "Set selected", "Set icon", "Set name" })
                                        {
                                            var part = row.GetComponentsInChildren<RectTransform>(true).Single(rect => rect.name == NodeLabel.Path(name));
                                            var bounds = LocalBounds(part, row);
                                            var record = new Part { set = set, name = name, size = bounds.size, centerFromLeft = bounds.center - new Vector2(row.rect.xMin, row.rect.center.y),
                                                min = part.anchorMin, max = part.anchorMax, left = bounds.xMin - row.rect.xMin, right = row.rect.xMax - bounds.xMax };
                                            owner.parts.Add(record);
                                            canonical &= Canonical(part.anchorMin) && Canonical(part.anchorMax);
                                            string key = set + "/" + name;
                                            if (!firstParts.TryGetValue(key, out var prior)) firstParts.Add(key, record);
                                            else if (name == "Set name") textEdgesStable &= Mathf.Abs(record.left - prior.left) < .01f && Mathf.Abs(record.right - prior.right) < .01f;
                                            else glyphStable &= Vector2.Distance(record.size, prior.size) < .01f && Vector2.Distance(record.centerFromLeft, prior.centerFromLeft) < .01f;
                                        }
                                    }
                                    Checkpoint();
                                    if (before != null) CompareOwner(owner, before.owners.Single(prior => prior.kind == kind && prior.width == size.x && prior.height == size.y));
                                    if (reachable)
                                    {
                                        Save("Default");
                                        filter.Require<GameButton>("set.speed").onClick.Invoke(); Assert.That(controls.SelectedSets.Contains("speed"), Is.True);
                                        Assert.That(filter.Require<Image>("setCheck.speed").enabled, Is.True); Assert.That(filter.Require<Image>("setAllSelected").enabled, Is.False);
                                        string prior = string.Join("|", controls.SelectedSets.OrderBy(value => value, StringComparer.Ordinal));
                                        filter.Require<GameButton>("set.attack").OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                                        Assert.That(string.Join("|", controls.SelectedSets.OrderBy(value => value, StringComparer.Ordinal)), Is.EqualTo(prior));
                                        Assert.That(controls.SelectedSets.Contains("attack"), Is.False);
                                        Canvas.ForceUpdateCanvases(); yield return null; Save("Selected");
                                        scroll.verticalNormalizedPosition = 0; Canvas.ForceUpdateCanvases(); yield return null; Save("Bottom");
                                        filter.Require<GameButton>("resetSet").onClick.Invoke(); Assert.That(controls.SelectedSets.Count, Is.Zero);
                                    }
                                    else { Assert.That(filter.Require<GameButton>("chooseSet").gameObject.activeSelf, Is.False); popup.gameObject.SetActive(false); }
                                    controls.Close(); yield return new WaitForSecondsRealtime(.35f); Assert.That(filter.gameObject.activeSelf, Is.False);
                                    receipt.currentStage = "Closed actual filter"; Checkpoint();
                                    Object.DestroyImmediate(toggleObject);

                                    void Save(string state)
                                    {
                                        foreach (var child in host.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 31;
                                        Canvas.ForceUpdateCanvases(); var crop = Crop(Corners(popup, camera), size);
                                        string file = Path.Combine(output, kind.Substring(0, 1) + state.Substring(0, 1) + size.x + "X" + size.y + ".png");
                                        // The host keeps its real fitting/parent geometry. This is a control
                                        // capture, not a fully initialized page: unrelated saved modal art
                                        // may otherwise cover the filter even while its real Binder is open.
                                        var unrelated = host.GetComponentsInChildren<Graphic>(true)
                                            .Where(graphic => !graphic.transform.IsChildOf(filter.transform))
                                            .Select(graphic => (graphic, graphic.enabled)).ToArray();
                                        float nonUniformRatio;
                                        try
                                        {
                                            foreach (var item in unrelated) item.graphic.enabled = false;
                                            Canvas.ForceUpdateCanvases();
                                            nonUniformRatio = Capture(camera, target, crop, file);
                                        }
                                        finally
                                        {
                                            foreach (var item in unrelated) if (item.graphic) item.graphic.enabled = item.enabled;
                                            Canvas.ForceUpdateCanvases();
                                        }
                                        using var sha = System.Security.Cryptography.SHA256.Create();
                                        string fingerprint = BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
                                        var picture = new Picture { kind = kind, state = state, width = size.x, height = size.y, image = file, crop = crop, sha256 = fingerprint, nonUniformRatio = nonUniformRatio,
                                            referenceGeometry = size.x == 2464 && (kind == "Home" || kind == "Tower") };
                                        receipt.pictures.Add(picture);
                                        if (before != null)
                                        {
                                            var prior = before.pictures.Single(item => item.kind == kind && item.state == state && item.width == size.x && item.height == size.y);
                                            Assert.That(crop, Is.EqualTo(prior.crop), "The outer popup crop must stay unchanged.");
                                            picture.meanRgbDifference = PixelDifference(prior.image, file);
                                        }
                                        receipt.currentStage = "Captured " + state; Checkpoint();
                                        Assert.That(nonUniformRatio, Is.GreaterThan(.01f), kind + "/" + state + " must contain rendered UI; a uniform clear-color frame is not a valid visual baseline.");
                                        if (before != null && picture.referenceGeometry)
                                            Assert.That(picture.meanRgbDifference, Is.LessThanOrEqualTo(1.5f), "Home/Tower2464 reference artwork must keep its accepted pixels; other widths intentionally replace proportional glyph stretching with fixed units.");
                                    }
                                }
                            }
                            finally { if (host) Object.DestroyImmediate(host); }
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
            receipt.complete = receipt.owners.Count == 24 && receipt.pictures.Count == 36;
            receipt.currentStage = "All owners captured; checking business geometry contract"; Checkpoint();
            Assert.That(receipt.owners.Count, Is.EqualTo(24));
            Assert.That(receipt.pictures.Count, Is.EqualTo(36));
            Assert.That(canonical && glyphStable && textEdgesStable, Is.True,
                "Before owners/pixels were saved. Set artwork must keep fixed local size/left-edge spacing while the two columns resize; text consumes the remaining width with fixed margins. canonical=" + canonical + " glyphStable=" + glyphStable + " textEdgesStable=" + textEdgesStable);
        }

        static void SeedPotion(HeroInventoryBinder binder, BindingMap page, bool awakening)
        {
            var tab = typeof(HeroInventoryBinder).GetField("tab", Members); tab.SetValue(binder, Enum.Parse(tab.FieldType, "Tools"));
            typeof(HeroInventoryBinder).GetField("growthBagState", Members).SetValue(binder, new HeroGrowthBagState { items = new[] {
                new HeroGrowthItem { itemId = "SetPotion", category = "tool", subcategory = "all", action = awakening ? "awaken" : "ascend",
                    name = "测量药水", value = 6, rarity = 4, quantity = 1 } } });
            typeof(HeroInventoryBinder).GetMethod("PaintGrowthTabVisibility", Members).Invoke(binder, null);
            typeof(HeroInventoryBinder).GetMethod("PaintGrowthBag", Members).Invoke(binder, null);
        }

        static MappedToolbar[] GetMappedToolbars(GameObject host, string path)
        {
            var page = host.GetComponent<BindingMap>(); page.Validate();
            if (path == FilterPath) return new[] { new MappedToolbar { Kind = "Source", Route = "Standalone shared filter", Filter = page } };
            if (path.Contains("ArenaDraft")) return new[] { new MappedToolbar { Kind = "Draft", Route = "ArenaDraftRosterFilter(ArenaDraft): root rosterFilters/openRosterFilters/rosterFilterLabel",
                Filter = page.Require<GameObject>("rosterFilters").GetComponent<BindingMap>(), Toggle = page.Require<GameButton>("openRosterFilters"), Caption = page.Require<GameText>("rosterFilterLabel") } };
            if (path.Contains("ArenaTower"))
            {
                var ui = page.Require<GameObject>("overlay").GetComponent<BindingMap>().Require<BindingMap>("formation");
                Assert.That(ui, Is.Not.Null, "ArenaTower.Overlay requires its actual toolbar BindingMap.");
                return new[] { new MappedToolbar { Kind = "Tower", Route = "ArenaTower.Overlay -> formation -> FormationPresenter.BindFilter: filters/sort/order/orderPowerIcon",
                    Filter = ui.Require<BindingMap>("filters"), Toggle = ui.Require<GameButton>("sort"), Caption = ui.Require<GameText>("order"), Power = ui.Require<Image>("orderPowerIcon") } };
            }
            var tools = page.Require<BindingMap>("rosterTools"); var picker = page.Require<BindingMap>("bagPotionPicker");
            return new[] {
                new MappedToolbar { Kind = "Home", Route = "HeroInventoryBinder.BindRosterTools: root rosterTools.filters/rosterFilterButton/rosterSortCaption/rosterPowerIcon",
                    Filter = tools.Require<GameObject>("filters").GetComponent<BindingMap>(), Toggle = page.Require<GameButton>("rosterFilterButton"), Caption = page.Require<GameText>("rosterSortCaption"), Power = page.Require<Image>("rosterPowerIcon") },
                new MappedToolbar { Kind = "Promotion", Route = "HeroInventoryBinder.OpenPotionPicker: bagPotionPicker.filter/sort/order", Filter = picker.Require<BindingMap>("filter"), Toggle = picker.Require<GameButton>("sort"), Caption = picker.Require<GameText>("order") },
                new MappedToolbar { Kind = "Awakening", Route = "HeroInventoryBinder.OpenPotionPicker: bagPotionPicker.awakeningFilter/sort/order", Filter = picker.Require<BindingMap>("awakeningFilter"), Toggle = picker.Require<GameButton>("sort"), Caption = picker.Require<GameText>("order") }
            };
        }

        static bool Canonical(Vector2 value) => new[] { 0f, .5f, 1f }.Contains(value.x) && new[] { 0f, .5f, 1f }.Contains(value.y);
        static void CompareOwner(Owner current, Owner before)
        {
            Assert.That(current.setsReachable, Is.EqualTo(before.setsReachable));
            var actualSizes = new[] { current.canvasSize, current.filterParentSize, current.panelSize, current.popupSize, current.viewportSize, current.contentSize, current.cellSize };
            var priorSizes = new[] { before.canvasSize, before.filterParentSize, before.panelSize, before.popupSize, before.viewportSize, before.contentSize, before.cellSize };
            for (int i = 0; i < actualSizes.Length; i++) Assert.That(Vector2.Distance(actualSizes[i], priorSizes[i]), Is.LessThan(.01f), current.kind + " outer owner size " + i);
            Assert.That(Vector3.Distance(current.parentScale, before.parentScale), Is.LessThan(.001f));
            if (current.width != 2464 || (current.kind != "Home" && current.kind != "Tower")) return;
            foreach (var part in current.parts)
            {
                var prior = before.parts.Single(item => item.set == part.set && item.name == part.name);
                Assert.That(Vector2.Distance(part.size, prior.size), Is.LessThan(.01f), part.set + "/" + part.name + " reference size");
                Assert.That(Vector2.Distance(part.centerFromLeft, prior.centerFromLeft), Is.LessThan(.01f), part.set + "/" + part.name + " reference position");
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
        static Rect LocalBounds(RectTransform part, RectTransform owner)
        {
            var corners = new Vector3[4]; part.GetWorldCorners(corners); var local = corners.Select(point => owner.InverseTransformPoint(point)).ToArray();
            return new Rect(local.Min(point => point.x), local.Min(point => point.y), local.Max(point => point.x) - local.Min(point => point.x), local.Max(point => point.y) - local.Min(point => point.y));
        }
        static Vector2[] Corners(RectTransform rect, Camera camera) { var points = new Vector3[4]; rect.GetWorldCorners(points); return points.Select(point => RectTransformUtility.WorldToScreenPoint(camera, point)).ToArray(); }
        static Rect Crop(Vector2[] corners, Vector2Int size)
        {
            int x = Mathf.Clamp(Mathf.FloorToInt(corners.Min(point => point.x)) - 4, 0, size.x - 1), y = Mathf.Clamp(Mathf.FloorToInt(corners.Min(point => point.y)) - 4, 0, size.y - 1);
            return new Rect(x, y, Mathf.Clamp(Mathf.CeilToInt(corners.Max(point => point.x)) + 4, x + 1, size.x) - x, Mathf.Clamp(Mathf.CeilToInt(corners.Max(point => point.y)) + 4, y + 1, size.y) - y);
        }
        static float Capture(Camera camera, RenderTexture target, Rect crop, string file)
        {
            var prior = RenderTexture.active; var pixels = new Texture2D((int)crop.width, (int)crop.height, TextureFormat.RGB24, false);
            try
            {
                camera.Render(); RenderTexture.active = target; pixels.ReadPixels(crop, 0, 0); pixels.Apply();
                File.WriteAllBytes(file, pixels.EncodeToPNG());
                var colors = pixels.GetPixels32(); var first = colors[0]; int varied = 0;
                foreach (var color in colors)
                    if (Mathf.Abs(color.r - first.r) > 8 || Mathf.Abs(color.g - first.g) > 8 || Mathf.Abs(color.b - first.b) > 8) varied++;
                return (float)varied / colors.Length;
            }
            finally { RenderTexture.active = prior; Object.DestroyImmediate(pixels); }
        }
    }
}
#endif
