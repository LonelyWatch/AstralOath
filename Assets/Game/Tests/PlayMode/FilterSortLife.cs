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
    public sealed class FilterSortLife
    {
        const string Source = "Assets/Game/Common/Res/Prefab/HeroRosterFilter.prefab";
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly string[] Kinds = { "Source", "Draft", "Tower", "Home", "Promotion", "Awakening" };

        static readonly string[] Slots = { "stars", "level", "name", "bond", "imprint", "acquired", "power", "attack", "defense", "health", "speed", "critChance", "critDamage", "effectiveness", "resistance" };
        [Serializable] sealed class Part
        {
            public string slot, key, name, text, sprite; public bool active, graphicEnabled, buttonEnabled;
            public Vector2 rowSize, size, center, min, max; public float left, right;
        }
        [Serializable] sealed class Owner
        {
            public string kind, host, method, abilitySelectedKey; public int width, height;
            public Vector2 panelSize, parentSize, abilitySize; public Vector3 parentScale; public bool inlineAbility;
            public bool disabledPointerChecked, closeReleased, reopenSingleListener;
            public bool internalLayoutProbe, ancestorAndRowsPreserved;
            public List<Part> parts = new List<Part>();
        }
        [Serializable] sealed class Picture
        {
            public string kind, state, image, sha256, sortKey; public int width, height; public Rect crop;
            public bool ascending, referenceGeometry; public float nonUniformRatio, meanRgbDifference = -1;
        }
        [Serializable] sealed class Receipt
        {
            public string runId, phase, utc, currentKind, currentStage; public int currentWidth, currentHeight; public bool complete;
            public string method = "Geometry-only24 actual owners/1296 parts against genuine Before. Naturally visible Main and ability states checked before any probe. Inactive internal rails prewarmed with ancestor layout drivers paused, active restored, all outer/row bounds asserted unchanged. No PNG/contact generation, no HTTP. Controlled Canvas, not Native acceptance.";
            public List<Owner> owners = new List<Owner>(); public List<Picture> pictures = new List<Picture>();
        }
        [Serializable] sealed class RunPointer { public string runId, phase, receipt; }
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

        // 无参数。返回 IEnumerator，依次打开英雄、配队和选人名册，校验默认顺序、手选保持与重置。
        [UnityTest]
        public IEnumerator HeroListsKeepTheirPrimarySortAndBreakTiesByName()
        {
            var canvas = new GameObject("SortCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var events = EventSystem.current ? null : new GameObject("SortEvents", typeof(EventSystem), typeof(StandaloneInputModule));
            try
            {
                foreach (string kind in new[] { "Draft", "Tower", "Home" })
                {
                    using var fixture = new Fixture(kind, canvas.transform);
                    yield return fixture.Open();
                    string primary = kind == "Tower" ? "power" : "level";
                    var labels = new Texts();
                    string expected = kind == "Tower" ? labels.Resolve("arena.draft.filter.ability") + ":" : labels.Resolve("arena.draft.filter.level");
                    Assert.That(fixture.Controls.Sort, Is.EqualTo(primary), kind);
                    Assert.That(fixture.Controls.Ascending, Is.False, kind);
                    Assert.That(fixture.Toolbar.Caption.text, Is.EqualTo(expected), kind);
                    if (kind != "Home") CheckArenaOrder(fixture.Controls, kind, false);
                    fixture.Toolbar.Toggle.onClick.Invoke();
                    yield return new WaitForSecondsRealtime(.35f);
                    Assert.That(fixture.Filter.Require<Image>("sort_" + primary + "_down").enabled, Is.True, kind);
                    fixture.Filter.Require<GameButton>("sort_" + primary).onClick.Invoke();
                    Assert.That(fixture.Controls.Ascending, Is.True, kind);
                    if (kind != "Home") CheckArenaOrder(fixture.Controls, kind, true);
                    fixture.Filter.Require<GameButton>("sort_name").onClick.Invoke();
                    fixture.Controls.Close();
                    yield return new WaitForSecondsRealtime(.35f);
                    fixture.Toolbar.Toggle.onClick.Invoke();
                    yield return new WaitForSecondsRealtime(.35f);
                    Assert.That(fixture.Controls.Sort, Is.EqualTo("name"), kind);
                    Assert.That(fixture.Controls.Ascending, Is.True, kind);
                    Assert.That(fixture.Filter.Require<Image>("sort_name_up").enabled, Is.True, kind);
                    fixture.Filter.Require<GameButton>("sort_name").onClick.Invoke();
                    Assert.That(fixture.Controls.Ascending, Is.False, kind);
                    fixture.Controls.Close();
                    fixture.Controls.Reset();
                    Assert.That(fixture.Controls.Sort, Is.EqualTo(primary), kind);
                    Assert.That(fixture.Controls.Ascending, Is.False, kind);
                }
            }
            finally
            {
                Object.Destroy(canvas);
                if (events) Object.Destroy(events);
            }
        }

        // controls 为实际名册筛选器，kind 区分配队与模拟战，ascending 为主排序方向。返回 void。
        static void CheckArenaOrder(RosterFilterControls controls, string kind, bool ascending)
        {
            var names = new[] { "安洁莉卡", "拉斯" }.OrderBy(n => n, RosterFilterControls.HeroNameComparer).ToArray();
            var rows = new[]
            {
                new TowerHeroDto { instanceId = "a", displayName = names[1], combatPower = 100, level = 30 },
                new TowerHeroDto { instanceId = "c", displayName = names[0], combatPower = 100, level = 30 },
                new TowerHeroDto { instanceId = "b", displayName = names[0], combatPower = 100, level = 30 },
                new TowerHeroDto { instanceId = "d", displayName = names[1], combatPower = 200, level = 60 }
            };
            var type = controls.GetType();
            IEnumerable<TowerHeroDto> ordered;
            if (kind == "Tower")
                ordered = (IEnumerable<TowerHeroDto>)type.GetMethod("OrderOwned", Members).Invoke(controls, new object[] { rows });
            else
            {
                Func<TowerHeroDto, ArenaDraftArt.Hero> hero = row => new ArenaDraftArt.Hero
                    { Id = row.instanceId, Name = row.displayName, Level = row.level };
                ordered = (IEnumerable<TowerHeroDto>)type.GetMethod("Order", Members).MakeGenericMethod(typeof(TowerHeroDto))
                    .Invoke(controls, new object[] { rows, hero });
            }
            CollectionAssert.AreEqual(ascending ? new[] { "b", "c", "a", "d" } : new[] { "d", "b", "c", "a" },
                ordered.Select(h => h.instanceId), kind);
        }

        [UnityTest, Timeout(240000)]
        public IEnumerator RealSortRowsKeepEdgeGlyphsAndFlexibleTextThroughSelectionPopupAndReopen()
        {
            string folder = Environment.GetEnvironmentVariable("ASTRAL_FILTER_SORT_QA");
            if (string.IsNullOrWhiteSpace(folder)) folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../.artifacts/filter-anchor-review/Next/Sorts"));
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(Source);
            bool converted = true; // Geometry-only continuation always compares the genuine frozen Before, including failed Green1 candidates.
            Receipt before = null;
            if (converted)
            {
                string baseline = Path.Combine(folder, "Before", "Run21f91ce36a2b4c9e", "Owners.json");
                Assert.That(File.Exists(baseline), Is.True, "The actual complete Sort RED is required, never a regenerated baseline.");
                using var sha = System.Security.Cryptography.SHA256.Create();
                Assert.That(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(baseline))).Replace("-", "").ToLowerInvariant(), Is.EqualTo("d37ce03a7e6ea4bcec5de747c678fd4877ef7dcd6193b33219f59b4afec42948"));
                before = JsonUtility.FromJson<Receipt>(File.ReadAllText(baseline));
                Assert.That(before.runId, Is.EqualTo("21f91ce36a2b4c9e8b394c4584a8ca50"));
                Assert.That(before.complete && before.owners.Count == 24 && before.owners.All(owner => owner.parts.Count == 54) && before.pictures.Count == 96, Is.True);
                foreach (var picture in before.pictures)
                {
                    Assert.That(picture.nonUniformRatio, Is.GreaterThan(.01f));
                    Assert.That(BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(picture.image))).Replace("-", "").ToLowerInvariant(), Is.EqualTo(picture.sha256));
                }
            }
            var receipt = new Receipt { runId = Guid.NewGuid().ToString("N"), utc = DateTime.UtcNow.ToString("O"), phase = converted ? "After" : "Before" };
            string output = Path.Combine(folder, receipt.phase, "Run" + receipt.runId.Substring(0, 16));
            Assert.That(Directory.Exists(output), Is.False); Directory.CreateDirectory(output);
            string receiptPath = Path.Combine(output, "Owners.json");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Latest.json"), JsonUtility.ToJson(new RunPointer { runId = receipt.runId, phase = receipt.phase, receipt = receiptPath }, true));
            void Checkpoint() => File.WriteAllText(receiptPath, JsonUtility.ToJson(receipt, true));
            Checkpoint();
            // Static all-route preflight before entering the first owner. Awakening uses real element/class aliases.
            var errors = new List<string>();
            foreach (string kind in Kinds)
            {
                try
                {
                    var host = AssetDatabase.LoadAssetAtPath<GameObject>(HostPath(kind)); var toolbar = Map(host, kind); toolbar.Filter.Validate();
                    // 编队的筛选面板随 TeamFormation 一起嵌套，验证该预制实际绑定的节点。
                    var expected = kind == "Tower"
                        ? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab")
                            .GetComponent<BindingMap>().Require<BindingMap>("filters").gameObject
                        : source;
                    Assert.That(kind == "Source" || PrefabUtility.GetCorrespondingObjectFromOriginalSource(toolbar.Filter.gameObject) == expected, Is.True);
                    Assert.That(SortParts(toolbar.Filter, kind).Count(), Is.EqualTo(54));
                    foreach (string key in Slots.Select(slot => SlotKey(kind, slot)))
                    {
                        _ = toolbar.Filter.Require<GameButton>("sort_" + key);
                        _ = toolbar.Filter.Require<Image>("sort_" + key + "_on");
                    }
                    _ = toolbar.Filter.Require<GameButton>("showAbility"); _ = toolbar.Filter.Require<GameObject>("abilityList");
                }
                catch (Exception error) { errors.Add(kind + ": " + error.Message); }
            }
            receipt.currentStage = "All six actual routes and54 bindings preflighted"; Checkpoint();
            Assert.That(errors, Is.Empty, string.Join("\n", errors));
            var geometryErrors = new List<string>();
            try
            {
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(2464, 1200), new Vector2Int(3440, 1440), new Vector2Int(1280, 1024) })
                {
                    GameObject cameraObject = null, canvasObject = null, events = null; RenderTexture target = null;
                    try
                    {
                        target = RenderTexture.GetTemporary(size.x, size.y, 24, RenderTextureFormat.ARGB32);
                        cameraObject = new GameObject("SortCamera", typeof(Camera)); var camera = cameraObject.GetComponent<Camera>();
                        camera.targetTexture = target; camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color32(10, 18, 32, 255);
                        camera.cullingMask = 1 << 31; camera.nearClipPlane = .1f; camera.farClipPlane = 10;
                        canvasObject = new GameObject("SortCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster)); canvasObject.layer = 31;
                        var canvas = canvasObject.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = camera; canvas.planeDistance = 1; canvas.scaleFactor = size.y / 1080f;
                        if (!EventSystem.current) events = new GameObject("SortEvents", typeof(EventSystem), typeof(StandaloneInputModule));
                        foreach (string kind in Kinds)
                        {
                            receipt.currentKind = kind; receipt.currentWidth = size.x; receipt.currentHeight = size.y;
                            receipt.currentStage = "Initializing actual owner"; Checkpoint();
                            using var fixture = new Fixture(kind, canvasObject.transform);
                            yield return fixture.Open(); fixture.Toolbar.Toggle.onClick.Invoke(); yield return new WaitForSecondsRealtime(.35f);
                            Assert.That(fixture.Filter.gameObject.activeInHierarchy, Is.True);
                            Canvas.ForceUpdateCanvases(); yield return null;
                            var panel = fixture.Filter.Require<RectTransform>("panel");
                            var ability = fixture.Filter.Require<GameObject>("abilityList");
                            var showAbility = fixture.Filter.Require<GameButton>("showAbility");
                            var owner = new Owner { kind = kind, host = HostPath(kind), method = fixture.Method, width = size.x, height = size.y,
                                panelSize = panel.rect.size, parentSize = ((RectTransform)fixture.Filter.transform.parent).rect.size,
                                parentScale = fixture.Filter.transform.parent.localScale, abilitySize = ((RectTransform)ability.transform).rect.size,
                                inlineAbility = !showAbility.gameObject.activeSelf && ability.activeSelf };
                            receipt.owners.Add(owner);
                            var expectedOwner = before.owners.Single(prior => prior.kind == kind && prior.width == size.x && prior.height == size.y);
                            NaturalVisibleParity(fixture.Filter, kind, expectedOwner, geometryErrors, "Main");
                            PrewarmInternalRails(fixture.Filter, kind);
                            owner.internalLayoutProbe = owner.ancestorAndRowsPreserved = true;
                            foreach (var item in SortParts(fixture.Filter, kind))
                            {
                                var row = fixture.Filter.Require<GameButton>("sort_" + item.Key).GetComponent<RectTransform>();
                                Assert.That(row.rect.width > 0 && row.rect.height > 0, Is.True, item.Key + " actual responsive row cannot be a zero-parent estimate.");
                                var bounds = Bounds(item.Rect, row); var graphic = item.Rect.GetComponent<Graphic>();
                                var part = new Part { slot = item.Slot, key = item.Key, name = item.Name, active = item.Rect.gameObject.activeInHierarchy,
                                    graphicEnabled = graphic.enabled, buttonEnabled = row.GetComponent<GameButton>().interactable, rowSize = row.rect.size,
                                    size = bounds.size, center = bounds.center - row.rect.center, left = bounds.xMin - row.rect.xMin, right = row.rect.xMax - bounds.xMax,
                                    min = item.Rect.anchorMin, max = item.Rect.anchorMax,
                                    text = item.Rect.GetComponent<GameText>() ? item.Rect.GetComponent<GameText>().text : "",
                                    sprite = item.Rect.GetComponent<Image>() && item.Rect.GetComponent<Image>().sprite ? item.Rect.GetComponent<Image>().sprite.name : "" };
                                owner.parts.Add(part);
                            }
                            Assert.That(owner.parts.Count, Is.EqualTo(54));
                            CompareOwner(owner, expectedOwner, geometryErrors);
                            receipt.currentStage = "Measured54 actual sort interiors and15 responsive rows"; Checkpoint();
                            Save("Default");
                            var name = fixture.Filter.Require<GameButton>("sort_name");
                            Assert.That(name.gameObject.activeInHierarchy && name.interactable, Is.True);
                            if (fixture.Controls.Sort == "name")
                                fixture.Filter.Require<GameButton>("sort_stars").onClick.Invoke();
                            name.onClick.Invoke(); Assert.That(fixture.Controls.Sort, Is.EqualTo("name")); Assert.That(fixture.Controls.Ascending, Is.True);
                            Assert.That(fixture.Filter.Require<Image>("sort_name_up").enabled, Is.True);
                            Assert.That(fixture.Filter.Require<Image>("sort_name_down").enabled, Is.False); Save("NameUp");
                            name.onClick.Invoke(); Assert.That(fixture.Controls.Ascending, Is.False);
                            Assert.That(fixture.Filter.Require<Image>("sort_name_down").enabled, Is.True);
                            Assert.That(fixture.Filter.Require<Image>("sort_name_up").enabled, Is.False); Save("NameDown");
                            var disabled = fixture.Filter.Require<GameButton>("sort_bond");
                            Assert.That(disabled.interactable, Is.False);
                            if (disabled.gameObject.activeInHierarchy)
                            {
                                disabled.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left });
                                Assert.That(fixture.Controls.Sort, Is.EqualTo("name")); Assert.That(fixture.Controls.Ascending, Is.False);
                                owner.disabledPointerChecked = true;
                            }
                            if (!owner.inlineAbility)
                            {
                                Assert.That(showAbility.gameObject.activeInHierarchy, Is.True);
                                showAbility.onClick.Invoke(); yield return new WaitForSecondsRealtime(.35f);
                            }
                            Assert.That(ability.activeInHierarchy, Is.True, "Use the real ability callback or real inline potion list.");
                            owner.abilitySelectedKey = kind == "Draft" ? "attack" : "power";
                            var chosen = fixture.Filter.Require<GameButton>("sort_" + owner.abilitySelectedKey);
                            Assert.That(chosen.interactable && chosen.gameObject.activeInHierarchy, Is.True);
                            chosen.onClick.Invoke(); Assert.That(fixture.Controls.Sort, Is.EqualTo(owner.abilitySelectedKey));
                            yield return new WaitForSecondsRealtime(.35f);
                            if (!owner.inlineAbility)
                            {
                                Assert.That(fixture.Filter.gameObject.activeSelf, Is.False, "Choosing popup ability closes its scoped overlay.");
                                fixture.Toolbar.Toggle.onClick.Invoke(); yield return new WaitForSecondsRealtime(.35f);
                                showAbility.onClick.Invoke(); yield return new WaitForSecondsRealtime(.35f);
                            }
                            Assert.That(fixture.Filter.Require<Image>("sort_" + owner.abilitySelectedKey + "_on").enabled, Is.True);
                            Canvas.ForceUpdateCanvases(); yield return null;
                            NaturalVisibleParity(fixture.Filter, kind, expectedOwner, geometryErrors, "Ability");
                            Save("Ability");
                            fixture.Controls.Close(); yield return new WaitForSecondsRealtime(.35f);
                            string closedSort = fixture.Controls.Sort; bool closedAscending = fixture.Controls.Ascending;
                            name.onClick.Invoke();
                            Assert.That(fixture.Controls.Sort, Is.EqualTo(closedSort)); Assert.That(fixture.Controls.Ascending, Is.EqualTo(closedAscending)); owner.closeReleased = true;
                            fixture.Toolbar.Toggle.onClick.Invoke(); yield return new WaitForSecondsRealtime(.35f);
                            name.onClick.Invoke(); Assert.That(fixture.Controls.Sort, Is.EqualTo("name")); Assert.That(fixture.Controls.Ascending, Is.True, "One listener after reopen; duplicate listeners toggle the direction twice.");
                            owner.reopenSingleListener = true; fixture.Controls.Close(); yield return new WaitForSecondsRealtime(.35f);
                            receipt.currentStage = "Captured four states and verified sort/disabled/close/reopen callbacks"; Checkpoint();

                            void Save(string state)
                            {
                                receipt.pictures.Add(new Picture {kind=kind,state=state,width=size.x,height=size.y,sortKey=fixture.Controls.Sort,ascending=fixture.Controls.Ascending});
                                receipt.currentStage = "Recorded geometry-only state " + state; Checkpoint();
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
            receipt.complete = receipt.owners.Count == 24 && receipt.owners.All(owner => owner.parts.Count == 54) && receipt.pictures.Count == 96;
            receipt.currentStage = "All24 owners/1296 parts/96 state records; checking actual Before geometry parity"; Checkpoint();
            Assert.That(receipt.complete, Is.True);
            File.WriteAllText(Path.Combine(output,"Geometry.json"), Newtonsoft.Json.JsonConvert.SerializeObject(geometryErrors, Newtonsoft.Json.Formatting.Indented));
            Assert.That(geometryErrors, Is.Empty, "All1296 original parts and naturally visible states must preserve actual size/center/row/outer within0.003. " + string.Join("\n",geometryErrors.Take(16)));
        }

        static string SlotKey(string kind, string slot) => kind == "Awakening" ? slot == "stars" ? "element" : slot == "level" ? "class" : slot : slot;
        static IEnumerable<(string Slot, string Key, string Name, RectTransform Rect)> SortParts(BindingMap filter, string kind)
        {
            for (int index = 0; index < Slots.Length; index++)
            {
                string slot = Slots[index], key = SlotKey(kind, slot);
                yield return (slot, key, "Label", filter.Require<GameText>("sort_" + key + "_label").rectTransform);
                yield return (slot, key, "Up", filter.Require<Image>("sort_" + key + "_up").rectTransform);
                yield return (slot, key, "Down", filter.Require<Image>("sort_" + key + "_down").rectTransform);
                if (index >= 6) yield return (slot, key, "Icon", filter.Require<Image>("sort_" + key + "_icon").rectTransform);
            }
        }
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
                dummy = new GameObject("SortToggle", typeof(RectTransform), typeof(Image), typeof(GameButton)); dummy.transform.SetParent(canvas, false);
                var rect = (RectTransform)dummy.transform; rect.sizeDelta = Vector2.one; rect.anchoredPosition = new Vector2(-10000, -10000);
                Toolbar.Toggle = dummy.GetComponent<GameButton>(); Toolbar.Toggle.targetGraphic = dummy.GetComponent<Image>();
                Toolbar.Caption = new GameObject("SortCaption", typeof(RectTransform), typeof(GameText)).GetComponent<GameText>(); Toolbar.Caption.transform.SetParent(dummy.transform, false);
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
                            new HeroGrowthItem { itemId = "SortPotion", category = "tool", subcategory = "all", action = kind == "Awakening" ? "awaken" : "ascend", name = "测量药水", value = 6, rarity = 4, quantity = 1 } } });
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
        static void CompareOwner(Owner actual, Owner prior, List<string> errors)
        {
            string who=actual.kind+"/"+actual.width;
            void Near(Vector2 a,Vector2 b,string field){if(Vector2.Distance(a,b)>.003f)errors.Add(who+"/"+field+" delta="+Vector2.Distance(a,b));}
            Near(actual.panelSize,prior.panelSize,"panel");Near(actual.parentSize,prior.parentSize,"parent");Near(actual.abilitySize,prior.abilitySize,"ability");
            Assert.That(Vector3.Distance(actual.parentScale,prior.parentScale),Is.LessThanOrEqualTo(.003f));
            Assert.That(actual.inlineAbility,Is.EqualTo(prior.inlineAbility));
            foreach(var part in actual.parts)
            {
                var before=prior.parts.Single(item=>item.slot==part.slot&&item.name==part.name);
                Near(part.rowSize,before.rowSize,part.slot+"/row");Near(part.size,before.size,part.slot+"/"+part.name+"/size");
                Near(part.center,before.center,part.slot+"/"+part.name+"/center");
                Assert.That(part.active,Is.EqualTo(before.active));Assert.That(part.graphicEnabled,Is.EqualTo(before.graphicEnabled));
                Assert.That(part.buttonEnabled,Is.EqualTo(before.buttonEnabled));Assert.That(part.text??"",Is.EqualTo(before.text??""));
                Assert.That(part.sprite??"",Is.EqualTo(before.sprite??""));
            }
        }
        static void NaturalVisibleParity(BindingMap filter,string kind,Owner before,List<string> errors,string state)
        {
            foreach(var part in SortParts(filter,kind))
            {
                if(!part.Rect.gameObject.activeInHierarchy)continue;
                var row=filter.Require<GameButton>("sort_"+part.Key).GetComponent<RectTransform>();
                var bounds=Bounds(part.Rect,row);var prior=before.parts.Single(p=>p.slot==part.Slot&&p.name==part.Name);
                float size=Vector2.Distance(bounds.size,prior.size),center=Vector2.Distance(bounds.center-row.rect.center,prior.center);
                if(size>.003f||center>.003f)errors.Add(kind+"/"+before.width+"/"+state+"/"+part.Slot+"/"+part.Name+" natural size="+size+" center="+center);
            }
        }
        static void PrewarmInternalRails(BindingMap filter,string kind)
        {
            var rows=Slots.Select(slot=>filter.Require<GameButton>("sort_"+SlotKey(kind,slot)).GetComponent<RectTransform>()).ToArray();
            var ancestors=new HashSet<RectTransform>();var active=new Dictionary<GameObject,bool>();
            foreach(var row in rows)
            {
                for(var cursor=(Transform)row;cursor;cursor=cursor.parent)if(cursor is RectTransform rect)ancestors.Add(rect);
            }
            foreach(var part in SortParts(filter,kind))
                for(var cursor=part.Rect.parent;cursor&&cursor!=filter.transform;cursor=cursor.parent)
                    if(!active.ContainsKey(cursor.gameObject))active.Add(cursor.gameObject,cursor.gameObject.activeSelf);
            var coordinate=(RectTransform)filter.transform;
            var previous=ancestors.ToDictionary(rect=>rect,rect=>Bounds(rect,coordinate));
            var drivers=ancestors.SelectMany(rect=>rect.GetComponents<LayoutGroup>()).Where(group=>group.enabled).Distinct().ToArray();
            int Depth(Transform t){int depth=0;for(;t;t=t.parent)depth++;return depth;}
            var toggles=active.OrderBy(pair=>Depth(pair.Key.transform)).ToArray();
            try
            {
                foreach(var group in drivers)group.enabled=false;
                foreach(var item in toggles)if(!item.Value)item.Key.SetActive(true);
                foreach(var row in rows)
                    foreach(string name in new[]{"LabelRail","ArrowRail","IconRail"})
                        if(row.Find(name) is RectTransform rail)LayoutRebuilder.ForceRebuildLayoutImmediate(rail);
            }
            finally
            {
                foreach(var item in toggles.Reverse())if(item.Key)item.Key.SetActive(item.Value);
                foreach(var group in drivers)if(group)group.enabled=true;
            }
            foreach(var item in previous)
            {
                var current=Bounds(item.Key,coordinate);
                Assert.That(Vector2.Distance(current.size,item.Value.size),Is.LessThanOrEqualTo(.003f),"Internal layout probe changed ancestor/row size: "+item.Key.name);
                Assert.That(Vector2.Distance(current.center,item.Value.center),Is.LessThanOrEqualTo(.003f),"Internal layout probe moved ancestor/row: "+item.Key.name);
            }
        }
    }
}
#endif
