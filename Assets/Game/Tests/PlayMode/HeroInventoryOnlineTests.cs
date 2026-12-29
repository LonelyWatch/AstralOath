#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using EditorSceneManager = global::AstralOath.Editor.NameScenes;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using AstralOath.Client.Home;
using UnityEditor;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using TMPro;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace AstralOath.Client.Tests
{
    public sealed partial class HeroInventoryOnlineTests
    {
        [Test]
        public void CanonicalRowsResolveOnlyUniqueRawDtoInstanceIds()
        {
            const string first = "ac3f4c3d50ad432b95ed430a76a65001";
            const string second = "ac3f4c3d50ad432b95ed430a76a65002";
            var ids = new[] { first, second };
            string label = NodeLabel.Format(first);
            Assert.That(label, Is.Not.EqualTo(first));
            Assert.That(NodeLabel.Original(label), Is.Not.EqualTo(first),
                "A runtime GUID is not an authored reverse-map entry; test the actual non-invertible case.");
            var method = typeof(HeroInventoryOnlineTests).GetMethod("InstanceIdForRow",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(method, Is.Not.Null, "Rows must recover the real ID from authoritative DTOs, not from a display-name substring.");
            Assert.That(method.Invoke(null, new object[] { label, ids }), Is.EqualTo(first));
            CollectionAssert.AreEqual(new[] { first, second }, ids, "Resolving display labels must never rewrite protocol IDs.");
            foreach (var candidates in new[] { new[] { second }, new[] { first, first }, Array.Empty<string>() })
            {
                var error = Assert.Throws<System.Reflection.TargetInvocationException>(() =>
                    method.Invoke(null, new object[] { label, candidates }));
                Assert.That(error.InnerException, Is.TypeOf<AssertionException>(),
                    "Missing or ambiguous DTO matches must fail; an empty candidate set must never imply successful consumption.");
            }
        }

        private const string HomePath = "Assets/Game/Modules/Home/Scenes/GameHome.unity";
        private static readonly string[] StarterNames = { "拉斯", "梅赛德丝", "安洁莉卡" };
        private static string InstanceIdForRow(string rowName, IEnumerable<string> instanceIds)
        {
            Assert.That(rowName, Is.Not.Null.And.Not.Empty);
            Assert.That(instanceIds, Is.Not.Null);
            var matches = instanceIds.Where(id => !string.IsNullOrEmpty(id) &&
                string.Equals(NodeLabel.Format(id), rowName, StringComparison.Ordinal)).ToArray();
            Assert.That(matches, Has.Length.EqualTo(1),
                "A displayed row must match exactly one raw authoritative DTO ID; never reverse a runtime name hash.");
            return matches[0];
        }

        private Scene home, priorScene;
        private string priorEndpoint, priorSkipEntry;
        private bool settingsChanged;

        private sealed class InventoryPrefab : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
            {
                if (address == AstralOath.Client.Arena.ArenaLabels.Address)
                    return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Arena/Configs/arena-zh-hans.json"));
                Assert.That(address, Is.EqualTo(HeroInventory.Address));
                return Task.FromResult(AssetDatabase.LoadAssetAtPath<T>("Assets/Game/Modules/Home/Res/Prefab/HeroInventory.prefab"));
            }
        }

        private sealed class InventoryText : ILocaleService
        {
            public string TextLocale => "zh-Hans";
            public string VoiceLocale => "ja";
            public event Action TextChanged { add {} remove {} }
            public void SelectText(string locale) { }
            public void SelectVoice(string locale) { }
            public string Resolve(string key) => key;
        }

        [UnityTest]
        public IEnumerator FocusedRosterSkipsUnavailableRowsAndHandlesEmptyLayout()
        {
            var panel = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Focused roster"), typeof(RectTransform), typeof(ScrollRect));
            try
            {
                using var scope = new BindingScope(CancellationToken.None);
                var scroll = panel.GetComponent<ScrollRect>();
                scroll.viewport = (RectTransform)panel.transform;
                scroll.content = (RectTransform)new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Content"), typeof(RectTransform)).transform;
                scroll.content.SetParent(scroll.viewport, false);
                scroll.content.anchorMin = scroll.content.anchorMax = scroll.content.pivot = Vector2.up;
                scroll.horizontal = false;
                scroll.movementType = ScrollRect.MovementType.Clamped;
                int choice = -1;
                bool allowLast = true;
                var list = FocusedRosterScroll.Bind(scroll, scope, index => allowLast && index == 2, index => choice = index);
                Assert.That(list.Nearest, Is.EqualTo(-1));
                list.Layout(3, 0f);
                Assert.That(list.Nearest, Is.EqualTo(-1));
                list.Layout(3, 80f);
                scroll.content.anchoredPosition = new Vector2(0f, 80f);
                yield return Wait(() => choice == 2, "The focused list did not skip the unavailable row.");
                Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(160f).Within(1f));
                allowLast = false;
                choice = -1;
                scroll.content.anchoredPosition = new Vector2(0f, 80f);
                yield return new WaitForSecondsRealtime(.5f);
                Assert.That(choice, Is.EqualTo(-1), "Unavailable items must never become the selection.");
                list.Layout(0, 80f);
                Assert.That(list.Nearest, Is.EqualTo(-1));
            }
            finally { UnityEngine.Object.Destroy(panel); }
        }

        [UnityTest]
        public IEnumerator ResizingHeroDetailKeepsEquipmentAndRosterInProportion()
        {
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Hero detail resize"), typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var frame = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Window"), typeof(RectTransform)).GetComponent<RectTransform>();
            frame.SetParent(canvas.transform, false);
            frame.sizeDelta = new Vector2(1920, 1080);
            using var scope = new BindingScope(CancellationToken.None);
            try
            {
                var registry = new UIViewRegistry();
                registry.Register<HeroInventory>();
                var view = registry.CreateAsync<HeroInventory>(new InventoryPrefab(), frame, scope).GetAwaiter().GetResult();
                var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
                var heroes = new HeroInventorySnapshot { capacity = 1000, used = 3, heroes = Enumerable.Range(0, 3)
                    .Select(i => new HeroInventoryItem { instanceId = "resize-" + i, templateId = "c1001", level = 3 - i, stars = 3 }).ToArray() };
                var binder = new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), new InventoryText(), _ => Task.FromResult(heroes), () => Task.CompletedTask);
                binder.OpenAsync(true, scope, heroes, null).GetAwaiter().GetResult();
                var map = view.Root.GetComponent<BindingMap>();
                var detail = map.Require<RectTransform>("rosterDetail");
                var list = map.Require<ScrollRect>("rosterScroll");
                var corners = new Vector3[4];
                Rect InWindow(RectTransform rect)
                {
                    rect.GetWorldCorners(corners);
                    Vector2 min = frame.InverseTransformPoint(corners[0]), max = frame.InverseTransformPoint(corners[2]);
                    return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
                }
                foreach (var size in new[] { new Vector2(1040, 1108), new Vector2(1600, 1000), new Vector2(2520, 1080) })
                {
                    frame.sizeDelta = size;
                    yield return null;
                    Canvas.ForceUpdateCanvases();
                    Assert.That(InWindow(detail).yMin, Is.EqualTo(frame.rect.yMin).Within(1f),
                        "The hero section and its vignette must reach the bottom of the window at " + size);
                    foreach (var name in new[] { "weapon", "helm", "armor", "neck", "ring", "boots", "artifact" })
                    {
                        bool artifact = name == "artifact";
                        var slot = map.Require<BindingMap>(artifact ? "artifactEquipmentSlot" : "equipmentSlot_" + name);
                        var plate = (RectTransform)slot.transform;
                        Rect outer = InWindow(plate);
                        float width = artifact ? 123 : 98, height = artifact ? 137 : 99;
                        Assert.That(outer.width / outer.height, Is.EqualTo(width / height).Within(.01f), name + " plate " + size);
                        Assert.That(slot, Is.Not.Null, name + " must use the shared equipment slot.");
                        Rect icon = InWindow(slot.Require<Image>("placeholder").rectTransform);
                        Assert.That(icon.width / icon.height, Is.EqualTo(1f).Within(.01f), name + " icon " + size);
                        Assert.That(icon.width / outer.width, Is.EqualTo(33f / width).Within(.01f), name);
                        float x = artifact ? 61 : name is "weapon" or "helm" or "armor" ? 23 : 71;
                        Assert.That((icon.center.x - outer.xMin) / outer.width, Is.EqualTo(x / width).Within(.01f), name);
                        Assert.That((icon.center.y - outer.yMin) / outer.height,
                            Is.EqualTo((artifact ? 32f : 28f) / height).Within(.01f), name);
                    }
                    var manage = map.Require<GameButton>("gearManage");
                    var caption = manage.GetComponent<BindingMap>().Require<GameText>("caption");
                    Assert.That(caption.transform.IsChildOf(manage.transform), Is.True, "Caption must follow the equipment control at " + size);
                    Rect focused = InWindow((RectTransform)list.content.Find(global::AstralOath.Client.Core.NodeLabel.Path("resize-0")));
                    Rect necklace = InWindow((RectTransform)map.Require<BindingMap>("equipmentSlot_neck").transform);
                    Assert.That(focused.xMin, Is.GreaterThan(necklace.xMax - necklace.width * .15f),
                        "The roster obscured the right equipment column at " + size);
                    Assert.That(InWindow(map.Require<GameText>("title").rectTransform).center.y,
                        Is.GreaterThan(frame.rect.yMax - .10f * size.y), "Header must stay at the top at " + size);
                }
            }
            finally { UnityEngine.Object.Destroy(canvas); }
        }

        [UnityTest]
        public IEnumerator OwnedRosterScrollsShortListsAndSelectsEachInstanceOnRelease()
        {
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var snapshot = new HeroInventorySnapshot { capacity = 1000, used = 3,
                heroes = Enumerable.Range(0,3).Select(i => new HeroInventoryItem { instanceId = "copy-" + i,
                    templateId = "c1001", level = 3 - i, stars = 3 + i }).ToArray() };
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Owned roster pointer canvas"),typeof(RectTransform),typeof(Canvas),typeof(GraphicRaycaster));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var events = EventSystem.current;
            var eventObject = events ? null : new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Roster input"),typeof(EventSystem));
            if (!events) events = eventObject.GetComponent<EventSystem>();
            try
            {
                using var scope = new BindingScope(CancellationToken.None);
                var registry = new UIViewRegistry();
                registry.Register<HeroInventory>();
                var load = registry.CreateAsync<HeroInventory>(new InventoryPrefab(),canvas.transform,scope);
                yield return new WaitUntil(() => load.IsCompleted);
                var view = load.GetAwaiter().GetResult();
                var binder = new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root),new InventoryText(),_ => Task.FromResult(snapshot),() => Task.CompletedTask);
                var open = binder.OpenAsync(true,scope);
                yield return new WaitUntil(() => open.IsCompleted);
                open.GetAwaiter().GetResult();
                Canvas.ForceUpdateCanvases();
                var map = view.Root.GetComponent<BindingMap>();
                var scroll = map.Require<ScrollRect>("rosterScroll");
                var row = (RectTransform)scroll.content.Find(global::AstralOath.Client.Core.NodeLabel.Path("copy-0"));
                var pointer = new PointerEventData(events) {
                    position = RectTransformUtility.WorldToScreenPoint(null,row.TransformPoint(row.rect.center)),
                    button = PointerEventData.InputButton.Left, scrollDelta = Vector2.down };
                var hits = new List<RaycastResult>();
                events.RaycastAll(pointer,hits);
                var target = hits.First().gameObject;
                Assert.That(ExecuteEvents.GetEventHandler<IScrollHandler>(target),
                    Is.EqualTo(scroll.gameObject), "The visible hero card must deliver wheel input to its roster.");
                ExecuteEvents.ExecuteHierarchy(target,pointer,ExecuteEvents.scrollHandler);
                yield return null;
                Assert.That(scroll.content.anchoredPosition.y, Is.GreaterThan(0f), "Even three owned heroes must be scrollable.");
                yield return Wait(() => VisibleStarCount(map) == 4,"Wheel input did not focus the second instance.");
                var drag = ExecuteEvents.GetEventHandler<IDragHandler>(target);
                ExecuteEvents.Execute(drag,pointer,ExecuteEvents.initializePotentialDrag);
                ExecuteEvents.Execute(drag,pointer,ExecuteEvents.beginDragHandler);
                pointer.position += Vector2.up * 300f;
                ExecuteEvents.Execute(drag,pointer,ExecuteEvents.dragHandler);
                yield return new WaitForSecondsRealtime(.3f);
                Assert.That(VisibleStarCount(map),Is.EqualTo(4),"A held drag cannot commit the next instance.");
                ExecuteEvents.Execute(drag,pointer,ExecuteEvents.endDragHandler);
                yield return Wait(() => VisibleStarCount(map) == 5,"Release did not select the last owned instance.");
                Assert.That(scroll.content.anchoredPosition.y,Is.EqualTo(scroll.content.rect.height - scroll.viewport.rect.height).Within(1f));
                AssertThreeCardStack(scroll);
                var list = scroll.GetComponent<FocusedRosterScroll>();
                list.OnBeginDrag(pointer);
                scroll.content.anchoredPosition = new Vector2(0, scroll.scrollSensitivity * .8f);
                yield return null;
                yield return null;
                list.OnEndDrag(pointer);
                var panel = (RectTransform)view.Root.transform;
                panel.offsetMin += Vector2.up * 32f;
                yield return Wait(() => VisibleStarCount(map) == 4, "Resizing while the roster settles must finish the pending selection.");
            }
            finally
            {
                if (eventObject) UnityEngine.Object.Destroy(eventObject);
                UnityEngine.Object.Destroy(canvas);
            }
        }

        [UnityTest]
        public IEnumerator RosterCardsShowOwnedCombatPowerAndKeepLongNamesInsideTheirPlate()
        {
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var snapshot = new HeroInventorySnapshot { capacity = 1000, used = 3, heroes = new[] {
                new HeroInventoryItem { instanceId = "first-level", templateId = "c1001", level = 1, stars = 3 },
                new HeroInventoryItem { instanceId = "same-level", templateId = "c1005", level = 1, stars = 4, awakenings = 1 },
                new HeroInventoryItem { instanceId = "max-level", templateId = "c1062", level = 60, stars = 6 }
            }};
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Roster card samples"), typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            try
            {
                using var scope = new BindingScope(CancellationToken.None);
                var registry = new UIViewRegistry();
                registry.Register<HeroInventory>();
                var load = registry.CreateAsync<HeroInventory>(new InventoryPrefab(), canvas.transform, scope);
                yield return new WaitUntil(() => load.IsCompleted);
                var view = load.GetAwaiter().GetResult();
                var binder = new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), new InventoryText(), _ => Task.FromResult(snapshot), () => Task.CompletedTask);
                var open = binder.OpenAsync(true, scope);
                yield return new WaitUntil(() => open.IsCompleted);
                open.GetAwaiter().GetResult();
                Canvas.ForceUpdateCanvases();
                var rows = view.Root.GetComponent<BindingMap>().Require<ScrollRect>("rosterScroll").content;
                var first = rows.Find(global::AstralOath.Client.Core.NodeLabel.Path("first-level")).GetComponent<BindingMap>();
                var name = first.Require<GameText>("name");
                name.text = "永劫漂流者鲁特比";
                name.ForceMeshUpdate();
                Assert.That(name.fontStyle.HasFlag(FontStyles.Bold), Is.False, "The roster name uses the regular face.");
                Assert.That(name.fontSize, Is.EqualTo(20.4f).Within(.1f));
                Assert.That(name.isTextTruncated, Is.False);
                Assert.That(name.textInfo.characterCount, Is.EqualTo(name.text.Length));
                var portrait = first.Require<Image>("portrait");
                var expectedPortrait = global::AstralOath.Editor.TestCharacterArt.Sprite("c1001",
                    global::AstralOath.Client.CharacterPresentation.CharacterSpriteUse.Card);
                yield return Wait(() => portrait.isActiveAndEnabled && portrait.sprite == expectedPortrait,
                    "The first visible row did not bind its indexed card portrait.");
                Canvas.ForceUpdateCanvases();
                var faceBounds = NormalizedBounds(portrait.rectTransform,(RectTransform)first.transform);
                Assert.That(faceBounds.yMax, Is.EqualTo(1f - 10f / 112f).Within(.001f));
                Assert.That(faceBounds.yMin, Is.EqualTo(1f - 99f / 112f).Within(.001f));
                var observed = new List<string>();
                foreach (var hero in snapshot.heroes)
                {
                    var row = rows.Find(global::AstralOath.Client.Core.NodeLabel.Path(hero.instanceId)).GetComponent<BindingMap>();
                    var template = art.heroes.Single(source => source.id == hero.templateId);
                    var basis = OwnedHeroStats.BaseStats(hero, template.growth, template.awakeningSteps,
                        art.GetSpecialty(hero.templateId));
                    var expected = OwnedHeroStats.CombatPower(basis, 0, 0).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var power=row.Require<GameText>("power");
                    string actual=power.text;
                    Assert.That(actual, Is.EqualTo(expected), hero.instanceId);
                    observed.Add(actual);
                    Assert.That(row.Require<GameText>("rosterLevel").enabled, Is.False, "Level and MAX must not cover combat power.");
                    Assert.That(power.font.material.shader.name,Is.EqualTo("AstralOath/UI/SourceBitmapNumber"));
                    Assert.That(row.Require<Image>("star0").sprite, Is.SameAs(hero.awakenings > 0 ? art.awakenedStar : art.star));
                }
                Assert.That(observed[0], Is.Not.EqualTo(observed[1]), "Same-level heroes have distinct combat power.");
            }
            finally { UnityEngine.Object.Destroy(canvas); }
        }

        private static void AssertThreeCardStack(ScrollRect scroll)
        {
            var rows = scroll.content.Cast<RectTransform>().Where(row => row.gameObject.activeInHierarchy)
                .OrderByDescending(row => row.anchoredPosition.y).ToArray();
            Assert.That(rows.Length, Is.EqualTo(3));
            float previousBottom = float.PositiveInfinity;
            for (int i = 0; i < rows.Length; ++i)
            {
                var row = rows[i];
                // The solid part of hero_bg_normal is y=10..98 from the top of its 361 x 112 image.
                float Edge(float fromTop) => scroll.viewport.InverseTransformPoint(row.TransformPoint(
                    new Vector3(row.rect.center.x, row.rect.yMax - fromTop))).y;
                float top = Edge(10f);
                Assert.That(top, Is.LessThanOrEqualTo(scroll.viewport.rect.yMax + .5f),
                    "Even the second card above the focus must show its name and plate below the mask.");
                Assert.That(Edge(99f), Is.GreaterThanOrEqualTo(scroll.viewport.rect.yMin - .5f));
                if (i > 0) Assert.That(top, Is.GreaterThanOrEqualTo(previousBottom - .5f),
                    "The opaque plates of adjacent heroes must meet after scaling.");
                previousBottom = Edge(99f);
            }
            Assert.That(rows[2].GetSiblingIndex(), Is.GreaterThan(rows[1].GetSiblingIndex()));
        }

        [UnityTest]
        public IEnumerator NewOwnedHeroesOpenInTheInventoryDetail()
        {
            var art = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            string[] ids = {"c1043","c1044","c1046","c1047","c1048","c1049","c1050","c1053","c1054","c1055",
                "c1060","c1065","c1066","c1067","c1069","c1070","c1071","c1072","c1073","c1074",
                "c1076","c1079","c1080","c1081","c1082","c1083","c1085","c1086","c1087","c1088"};
            var snapshot = new HeroInventorySnapshot { capacity = 50, used = ids.Length,
                heroes = ids.Select(id => new HeroInventoryItem { instanceId = "owned-" + id, templateId = id, level = 1, stars = 4 }).ToArray() };
            var registry = new UIViewRegistry();
            registry.Register<HeroInventory>();
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Inventory catalog test"), typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            try
            {
                using var scope = new BindingScope(CancellationToken.None);
                var load = registry.CreateAsync<HeroInventory>(new InventoryPrefab(), canvas.transform, scope);
                yield return new WaitUntil(() => load.IsCompleted);
                var view = load.GetAwaiter().GetResult();
                var binder = new HeroInventoryBinder(view, art, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), new InventoryText(), _ => Task.FromResult(snapshot), () => Task.CompletedTask);
                var open = binder.OpenAsync(true, scope);
                yield return new WaitUntil(() => open.IsCompleted);
                open.GetAwaiter().GetResult();
                var screen = view.Root.GetComponent<BindingMap>();
                foreach (var id in ids)
                {
                    var expected = art.heroes.Single(hero => hero.id == id);
                    screen.Require<TMP_InputField>("search").text = expected.name;
                    yield return null;
                    Assert.That(VisibleRows(screen, "rosterScroll").Length, Is.EqualTo(1), id);
                    Assert.That(screen.Require<GameText>("detailName").text, Is.EqualTo(expected.name), id);
                    var portrait = screen.Require<RawImage>("detailPortrait");
                    Assert.That(portrait.gameObject.activeInHierarchy && portrait.texture is RenderTexture, Is.True, id);
                }
            }
            finally { UnityEngine.Object.Destroy(canvas); }
        }

        [UnityTest, Timeout(165000)]
        public IEnumerator HomeRoutesToOwnedHeroesAndDistinctEmptyBagPages()
        {
            string endpoint = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TEST_URL");
            if (string.IsNullOrWhiteSpace(endpoint))
                Assert.Ignore("Set ASTRAL_INVENTORY_TEST_URL to an isolated local server with migration 010 and developer guests enabled.");
            Assert.That(new Uri(endpoint).IsLoopback, Is.True, "Use a local development test database.");

            priorEndpoint = Environment.GetEnvironmentVariable("ASTRAL_FOUNDATION_URL");
            priorSkipEntry = Environment.GetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY");
            settingsChanged = true;
            Environment.SetEnvironmentVariable("ASTRAL_FOUNDATION_URL", endpoint);
            Environment.SetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY", "1");
            priorScene = SceneManager.GetActiveScene();
            home = EditorSceneManager.LoadSceneInPlayMode(HomePath, new LoadSceneParameters(LoadSceneMode.Additive));
            yield return Wait(() => home.IsValid() && home.isLoaded && FindWindow("HomeWindow"), "Home did not load.");
            Assert.That(SceneManager.SetActiveScene(home), Is.True);

            Click(FindWindow("HomeWindow"), "more");
            yield return Wait(() => FindWindow("HomeMoreMenu"), "The More menu did not open.");
            yield return new WaitForSecondsRealtime(.20f);
            yield return Capture("inventory-more", 1478, 720);
            Click(FindWindow("HomeMoreMenu"), "heroes");
            yield return Wait(() =>
            {
                var screen = FindWindow("HeroInventory");
                return screen && screen.Require<GameObject>("roster").activeInHierarchy &&
                    VisibleRows(screen, "rosterScroll").Length == StarterNames.Length;
            }, "The hero page did not show the three initial owned hero records.");
            Assert.That(FindWindow("HomeMoreMenu"), Is.Null, "Opening the hero page should dismiss its menu.");
            var roster = FindWindow("HeroInventory");
            Assert.That(roster.Require<GameObject>("bag").activeInHierarchy, Is.False);
            AssertOwnedHeroes(roster, "rosterScroll");
            Assert.That(roster.Require<Image>("detailIllustration").sprite, Is.Not.Null);
            Assert.That(StarterNames, Does.Contain(roster.Require<GameText>("detailName").text));
            Assert.That(int.TryParse(roster.Require<GameText>("detailStat_attack").text, out var attack) && attack > 0);
            Assert.That(roster.Require<Image>("detailStar0").sprite, Is.Not.Null);
            yield return Capture("inventory-hero-detail", 1478, 720);
            yield return Capture("inventory-hero-detail-16x9", 1920, 1080);
            yield return Capture("inventory-hero-detail-narrow", 1040, 1108);
            yield return Capture("inventory-hero-detail-16x10", 1600, 1000);
            yield return Capture("inventory-hero-detail-ultrawide", 2520, 1080);

            var compactScroll = roster.Require<ScrollRect>("rosterScroll");
            var third = VisibleRows(roster, "rosterScroll").OrderByDescending(
                row => ((RectTransform)row.transform).anchoredPosition.y).Last();
            Click(third.GetComponent<GameButton>(), "last owned hero");
            yield return null;
            yield return Capture("inventory-hero-last-16x10", 1560, 960);
            yield return Capture("inventory-hero-last-16x9", 1920, 1080);
            AssertThreeCardStack(compactScroll);

            var search = roster.Require<TMP_InputField>("search");
            search.text = StarterNames[2];
            yield return Wait(() => VisibleRows(roster, "rosterScroll").Length == 1, "Search did not reduce the owned roster.");
            Assert.That(VisibleRows(roster, "rosterScroll").Single().Require<GameText>("name").text, Is.EqualTo(StarterNames[2]));
            search.text = "";
            yield return Wait(() => VisibleRows(roster, "rosterScroll").Length == StarterNames.Length, "Clearing search did not restore the roster.");
            Click(roster, "expand");
            yield return Wait(() => !roster.Require<RectTransform>("rosterDetail").gameObject.activeInHierarchy,
                "The expanded grid did not replace the detailed panel.");
            Assert.That(compactScroll.scrollSensitivity, Is.EqualTo(68f), "Restore the grid's own wheel sensitivity.");
            AssertOwnedHeroes(roster, "rosterScroll");
            var grid = VisibleRows(roster, "rosterScroll").Select(row => (RectTransform)row.transform).ToArray();
            Assert.That(grid.Select(card => card.anchorMax.x), Is.EquivalentTo(new[] { .25f, .5f, .75f }));
            Assert.That(VisibleRows(roster, "rosterScroll").All(row => !row.Require<Image>("selection").enabled));
            yield return Capture("inventory-hero-grid", 1478, 720);
            string otherHero = StarterNames.First(hero => hero != roster.Require<GameText>("detailName").text);
            var other = VisibleRows(roster, "rosterScroll").Single(row =>
                row.Require<GameText>("name").text == otherHero);
            Click(other.GetComponent<GameButton>(), otherHero);
            yield return Wait(() => roster.Require<RectTransform>("rosterDetail").gameObject.activeInHierarchy,
                "Selecting a hero in the expanded grid did not return to that hero's detail page.");
            Assert.That(roster.Require<GameText>("detailName").text, Is.EqualTo(otherHero));
            Click(roster, "expand");
            yield return Wait(() => !roster.Require<RectTransform>("rosterDetail").gameObject.activeInHierarchy,
                "The expanded grid did not reopen.");
            Click(roster, "back");
            yield return Wait(() => roster.Require<RectTransform>("rosterDetail").gameObject.activeInHierarchy,
                "Back from the expanded grid should return to the detail page.");
            Click(roster, "back");

            yield return Wait(() => FindWindow("HomeWindow") && !FindWindow("HeroInventory"), "Back did not return to Home.");
            Click(FindWindow("HomeWindow"), "bag");
            yield return Wait(() =>
            {
                var screen = FindWindow("HeroInventory");
                return screen && screen.Require<GameObject>("bag").activeInHierarchy &&
                    VisibleRows(screen, "bagScroll").Length == StarterNames.Length;
            }, "The Bag entry did not show the hero rows.");
            var bag = FindWindow("HeroInventory");
            Assert.That(bag.Require<GameObject>("roster").activeInHierarchy, Is.False);
            AssertOwnedHeroes(bag, "bagScroll");
            foreach (var row in VisibleRows(bag, "bagScroll"))
            {
                for (int slot = 0; slot < 6; ++slot)
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(row.Require<Image>("emptyGear" + slot).sprite), Is.EqualTo("cm_item_slot"));
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(row.Require<Image>("emptyArtifact").sprite), Is.EqualTo("cm_item_slot_arti"));
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(row.Require<Image>("emptyExclusive").sprite), Is.EqualTo("cm_item_slot_private"));
                Assert.That(row.Require<GameText>("bagLevel").text, Is.EqualTo("1"));
            }
            yield return Capture("inventory-bag-heroes", 1478, 720);
            yield return Capture("inventory-bag-heroes-16x9", 1920, 1080);
            Click(bag, "filter_knight");
            yield return Wait(() => VisibleRows(bag, "bagScroll").Length == 1, "The knight filter should show one starter.");
            Assert.That(VisibleRows(bag, "bagScroll").Single().Require<GameText>("name").text, Is.EqualTo(StarterNames[0]));
            Click(bag, "filter_all");

            Click(bag, "tabEquipment");
            yield return Wait(() => ShowsEmptyTab(bag, "emptyEquipmentChrome"), "The equipment tab did not display its empty state.");
            yield return Capture("inventory-bag-equipment-empty", 1478, 720);
            Click(bag, "tabArtifacts");
            yield return Wait(() => ShowsEmptyTab(bag, "emptyArtifactChrome"), "The artifact tab did not display its empty state.");
            yield return Capture("inventory-bag-artifacts-empty", 1478, 720);
            Click(bag, "tabHeroes");
            yield return Wait(() => VisibleRows(bag, "bagScroll").Length == StarterNames.Length,
                "Switching back to Heroes did not restore the owned records.");
            AssertOwnedHeroes(bag, "bagScroll");
        }

        [UnityTest, Timeout(100000)]
        public IEnumerator MaxLevelOwnedHeroPromotesWithSpiritBloomsAndGold()
        {
            string bearer=Environment.GetEnvironmentVariable("ASTRAL_FLOWER_FIXTURE");
            string url=Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TEST_URL");
            if(!Uri.TryCreate(url,UriKind.Absolute,out var endpoint) || !endpoint.IsLoopback || string.IsNullOrWhiteSpace(bearer))
                Assert.Ignore("Requires a disposable loopback account with a capped three-star Ras and Spirit Blooms.");
            using var scope=new BindingScope(CancellationToken.None);
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes=new HeroInventoryApi(new Uri(url),Token,scope.Token);
            var owned=heroes.FetchAsync(scope.Token);
            yield return Wait(()=>owned.IsCompleted,"Failed to read fixture heroes.");
            string id=owned.GetAwaiter().GetResult().heroes.Single(h=>h.level==30 && h.stars==3).instanceId;
            var read=heroes.FetchGrowthAsync(id,scope.Token);
            yield return Wait(()=>read.IsCompleted,"Failed to read starting costs.");
            var before=read.GetAwaiter().GetResult();
            var cost=before.promotion;
            Assert.That(before.level,Is.EqualTo(before.levelCap));
            HeroInventoryBinder binder=null;
            var open=OpenArtifactWindow(true,scope,heroes,null,null,onCreated:value=>binder=value);
            yield return Wait(()=>open.IsCompleted,"Hero window did not open.");
            var roster=open.GetAwaiter().GetResult();
            ClickVisibleCenter(roster,"growthHeroTab");
            yield return Wait(()=>roster.Require<GameText>("heroGrowthXp").text=="MAX","The capped hero overview did not finish loading.");
            yield return PopulateCaptureWallet(roster,new Uri(url),Token,scope);
            yield return null;
            ClickVisibleCenter(roster,"growthOpenlevel");
            var growth=roster.Require<BindingMap>("growth");
            yield return Wait(()=>growth.Require<GameObject>("promote").activeInHierarchy &&
                growth.Require<GameButton>("submit").IsInteractable(),"Flower promotion page did not load.");
            Assert.That(growth.Require<GameText>("cap").text,Is.EqualTo(before.levelCap.ToString()));
            Assert.That(growth.Require<GameText>("capAfter").text,Is.EqualTo(before.starLevelCaps[before.stars].ToString()));
            Assert.That(growth.Require<GameText>("statBefore9").text,
                Is.EqualTo((before.baseDualAttackChanceBp/100m).ToString("0.0#",System.Globalization.CultureInfo.InvariantCulture)+"%"));
            Assert.That(growth.Require<GameText>("promotionCost").text,Does.EndWith(cost.quantity+"/"+cost.quantity));
            var selectedBloom=before.items.Single(i=>i.itemId==cost.itemId);
            int flowerRow=Enumerable.Range(0,4).First(i=>growth.Require<GameText>("materialName"+i).text.Contains(selectedBloom.name));
            var stockLabel=growth.Require<GameText>("stock"+flowerRow);
            stockLabel.ForceMeshUpdate();
            Assert.That(stockLabel.GetParsedText(),
                Does.Contain((selectedBloom.quantity-cost.quantity).ToString("N0")+"(-"+cost.quantity+")"));
            yield return new WaitForSecondsRealtime(1f);
            var effectSurface=growth.Require<RawImage>("promotionLight");
            Assert.That(effectSurface.enabled,Is.True);
            Assert.That(effectSurface.texture,Is.InstanceOf<RenderTexture>());
            yield return Capture("08-bloom-preview",2464,1200);
            var circle=GameObject.Find(global::AstralOath.Client.Core.NodeLabel.Path("hero_enchant_circle")).transform;
            float previewRadius=circle.localScale.x;
            ClickVisibleCenter(growth,"submit");
            yield return Wait(()=>GameObject.Find(global::AstralOath.Client.Core.NodeLabel.Path("UI audio: HeroLevelUp")),"Flower settlement did not start its native presentation.");
            double started=Time.realtimeSinceStartupAsDouble-GameObject.Find(global::AstralOath.Client.Core.NodeLabel.Path("UI audio: HeroLevelUp")).GetComponent<AudioSource>().time;
            var frames=new Dictionary<string,Texture2D>();
            try
            {
                // Keep GPU readbacks in memory through the expanding inner
                // seal, contracting dotted orbit, and held result transition.
                var timings=new List<string>{"requested_ms,actual_ms,circle1,circle2"};
                var portraitForPhase=typeof(HeroInventoryBinder).GetField("trainingPortrait",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(binder);
                var circleForPhase=portraitForPhase.GetType().GetField("circlePlayer",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(portraitForPhase);
                var sourceForPhase=(AstralOath.Client.Skeletons.ISkeletonPlayer)circleForPhase.GetType().GetField("skeleton",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(circleForPhase);
                foreach(int ms in new[]{160,201,242,284,325,366,407,448,489,571,654,777,930,1100})
                {
                    while(Time.realtimeSinceStartupAsDouble<started+ms/1000.0)yield return null;
                    int actual=Mathf.RoundToInt((float)((Time.realtimeSinceStartupAsDouble-started)*1000));
                    if(actual>=1250) break;
                    sourceForPhase.TryGetBonePose("circle1",out var phase1);
                    sourceForPhase.TryGetBonePose("circle2",out var phase2);
                    timings.Add(ms+","+actual+","+phase1.LocalScale.x.ToString("F5",System.Globalization.CultureInfo.InvariantCulture)+","+phase2.LocalScale.x.ToString("F5",System.Globalization.CultureInfo.InvariantCulture));
                    string name=ms==366?"08a-bloom-flash":ms==489?"08b-bloom-rays":"08-frame-"+ms;
                    var capture=Capture(name,2464,1200,frames);
                    while(capture.MoveNext())yield return capture.Current;
                }
                float heldRadius=circle.localScale.x;
                var resultOpacity=new List<string>{"requested_ms,actual_ms,visible_alpha,backdrop_alpha"};
                var samples=new Dictionary<int,(float content,float backdrop)>();
                bool playingTitleLight=false,independentTitleLight=false;
                var resultPanel=growth.Require<GameObject>("result");
                var backdropPanel=growth.Require<GameObject>("resultBackdrop");
                foreach(int ms in new[]{1229,1270,1311,1352,1393,1434,1475,1516,1557,1598,1639,1680,1723,1764})
                {
                    while(Time.realtimeSinceStartupAsDouble<started+ms/1000.0)yield return null;
                    int actual=Mathf.RoundToInt((float)((Time.realtimeSinceStartupAsDouble-started)*1000));
                    float opacity=resultPanel.activeInHierarchy?resultPanel.GetComponent<CanvasGroup>().alpha:0;
                    float backdrop=backdropPanel.activeInHierarchy?backdropPanel.GetComponent<CanvasGroup>().alpha:0;
                    samples.Add(ms,(opacity,backdrop));
                    resultOpacity.Add(FormattableString.Invariant($"{ms},{actual},{opacity:F4},{backdrop:F4}"));
                    if(ms==1434)
                    {
                        var sparkle=growth.Require<MerurinClaimEffect>("resultLight");
                        playingTitleLight=sparkle.isActiveAndEnabled;
                        independentTitleLight=!sparkle.transform.IsChildOf(resultPanel.transform);
                    }
                    if(ms!=1311 && ms!=1352 && ms!=1434 && ms!=1723)continue;
                    var capture=Capture("09-result-"+ms,2464,1200,frames);
                    while(capture.MoveNext())yield return capture.Current;
                }
                if(frames.Count!=0)
                {
                    string folder=Path.GetDirectoryName(frames.Keys.First());
                    File.WriteAllLines(Path.Combine(folder,"08-phase-times.csv"),timings);
                    File.WriteAllLines(Path.Combine(folder,"09-result-times.csv"),resultOpacity);
                    foreach(var frame in frames) File.WriteAllBytes(frame.Key,frame.Value.EncodeToPNG());
                var outerFrame=frames.Single(f=>f.Key.EndsWith("08a-bloom-flash.png",StringComparison.Ordinal)).Value;
                var outerPeaks=new List<float>();
                foreach(int side in new[]{-1,1})for(int degrees=40;degrees<=70;degrees++)
                {
                    float angle=side*degrees*Mathf.Deg2Rad,peak=0;
                    for(float radius=257;radius<=269;radius+=.5f)
                    {
                        int x=Mathf.RoundToInt((623.5f+Mathf.Sin(angle)*radius)*outerFrame.width/1232f);
                        int y=outerFrame.height-1-Mathf.RoundToInt((297f-Mathf.Cos(angle)*radius)*outerFrame.height/600f);
                        var ink=outerFrame.GetPixel(x,y);
                        peak=Mathf.Max(peak,ink.r*.2126f+ink.g*.7152f+ink.b*.0722f);
                    }
                    outerPeaks.Add(peak);
                }
                outerPeaks.Sort();
                Assert.That(outerPeaks[outerPeaks.Count/2],Is.GreaterThan(.8f),
                    "At the recorded +366ms phase the contracting outer circle must be bright near radius263, independently of the expanding inner seal.");
                    // Original 164.119s: the horizontal cyan strip crosses the
                    // right side at y=193 in a 600px picture; compare to the
                    // neighboring rows on the same rendered background.
                    float strength=0;
                    foreach(int ms in new[]{1311,1352,1434})
                    {
                        var image=frames[Path.Combine(folder,"09-result-"+ms+".png")];
                        int y=Mathf.RoundToInt(image.height*(1-193f/600));
                        float Row(int at)
                        {
                            float sum=0;
                            for(int i=0;i<80;i++)
                            {
                                int x=Mathf.RoundToInt(image.width*(.65f+.25f*i/79));
                                var c=image.GetPixel(x,at);
                                sum+=.5f*(c.g+c.b)-c.r;
                            }
                            return sum/80;
                        }
                        float nearby=.5f*(Row(y-16)+Row(y+16));
                        for(int dy=-3;dy<=3;dy++)strength=Mathf.Max(strength,Row(y+dy)-nearby);
                    }
                    Assert.That(strength,Is.GreaterThan(.012f),"The recorded cyan title beam must be visible in the capture.");
                }
                Assert.That(heldRadius,Is.GreaterThan(previewRadius),"The source promotion seal must hold its framing until the result opens.");
                Assert.That(playingTitleLight,Is.True,"Success must start the original blue title light.");
                Assert.That(independentTitleLight,Is.True,"Its 67ms highlight must remain visible while the result content fades in.");
                Assert.That(samples[1352].content,Is.GreaterThan(.01f),"The recorded result has already started appearing by 1.35 seconds.");
                Assert.That(samples[1352].backdrop,Is.GreaterThan(.55f),"The previous page must darken independently of the slowly appearing result content.");
                Assert.That(samples[1434].content,Is.LessThan(.8f),"Promotion must retain its gradual result entrance, rather than finish a generic short fade.");
                Assert.That(samples[1723].content,Is.GreaterThan(.95f),"The promotion result must be fully visible by the recorded 1.72-second phase.");
            }
            finally
            {
                foreach(var frame in frames.Values) UnityEngine.Object.Destroy(frame);
            }
            yield return Wait(()=>growth.Require<GameObject>("result").activeInHierarchy &&
                growth.Require<GameObject>("result").GetComponent<CanvasGroup>()?.alpha>=.999f,"Bloom result did not open.");
            Assert.That(growth.Require<GameText>("resultRankGain").text,Is.EqualTo("10"));
            Assert.That(growth.Require<GameText>("resultRank").text,Does.Contain("<color=#FFFFFF>"),"Promotion keeps the previous cap white.");
            Assert.That(growth.Require<Image>("resultRankArrow").enabled,Is.True);
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(growth.Require<Image>("resultDeltaArrow0").sprite),Is.EqualTo("cm_icon_etccompu"));
            yield return Capture("09-bloom-success",2464,1200);
            read=heroes.FetchGrowthAsync(id,scope.Token);
            yield return Wait(()=>read.IsCompleted,"Failed to read committed promotion.");
            var after=read.GetAwaiter().GetResult();
            Assert.That(after.stars,Is.EqualTo(before.stars+1));
            Assert.That(after.levelCap,Is.EqualTo(before.starLevelCaps[before.stars]));
            Assert.That(after.level,Is.EqualTo(before.level));
            Assert.That(after.gold,Is.EqualTo(before.gold-cost.gold));
            long Stock(HeroGrowthState s)=>s.items.Single(i=>i.itemId==cost.itemId).quantity;
            Assert.That(Stock(after),Is.EqualTo(Stock(before)-cost.quantity));
            Click(growth,"closeResult");
            yield return Wait(()=>!growth.Require<GameObject>("result").activeSelf,"Result did not dismiss.");
            Assert.That(growth.Require<MerurinClaimEffect>("resultLight").enabled,Is.False);
        }

        [UnityTest, Timeout(100000)]
        public IEnumerator GrowthPagesOpenForTheSameOwnedHeroAndPersistPenguinAndSkillCosts()
        {
            string bearer=Environment.GetEnvironmentVariable("ASTRAL_GROWTH_FIXTURE");
            string url=Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TEST_URL");
            if(string.IsNullOrWhiteSpace(bearer) || !Uri.TryCreate(url,UriKind.Absolute,out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires a disposable loopback growth account with penguins, MolaGora and gold.");
            using var scope=new BindingScope(CancellationToken.None);
            bool rejectNext=false;
            Task<string> Token(CancellationToken _)
            {
                if(!rejectNext)return Task.FromResult(bearer);
                rejectNext=false;
                return Task.FromResult("test-expired-session");
            }
            using var heroes=new HeroInventoryApi(new Uri(url),Token,scope.Token);
            var open=OpenArtifactWindow(true,scope,heroes,null,null);
            yield return Wait(()=>open.IsCompleted,"Owned hero window did not open.");
            var roster=open.GetAwaiter().GetResult();
            yield return PopulateCaptureWallet(roster,new Uri(url),Token,scope);
            ClickVisibleCenter(roster,"growthHeroTab");
            yield return Wait(()=>roster.Require<GameText>("heroGrowthXp").text.Length>0,"Hero progress did not load.");
            string heroName=roster.Require<GameText>("detailName").text;
            var growth=roster.Require<BindingMap>("growth");
            IEnumerator Settled(string key) => Wait(() => growth.Require<GameObject>(key).GetComponent<CanvasGroup>()?.alpha >= .999f, "Growth surface did not finish fading in.");
            yield return Capture("01-owned-growth",2464,1200);
            ClickVisibleCenter(roster,"growthInspectImprint");
            yield return Settled("imprintModal");
            Assert.That(growth.Require<GameObject>("imprintModal").activeInHierarchy,Is.True);
            Assert.That(roster.Require<GameObject>("growthOverview").activeSelf,Is.True,
                "The imprint explanation preserves the growth tab underneath it.");
            Assert.That(roster.Require<GameObject>("growthEquipmentHighlight").activeSelf,Is.False);
            Assert.That(growth.Require<Image>("releaseMark").color.maxColorComponent,Is.LessThan(.65f));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(growth.Require<Image>("releaseStat0").sprite),Does.StartWith("cm_icon_stat_"));
            yield return Capture("02-imprint",2464,1200);
            Click(growth,"closeImprint");
            yield return Wait(()=>!growth.Require<GameObject>("imprintModal").activeSelf,"Imprint panel stayed open.");
            Assert.That(roster.Require<GameObject>("growthOverview").activeSelf,Is.True);
            ClickVisibleCenter(roster,"growthOpenlevel");
            yield return Wait(()=>growth.Require<GameButton>("row0").gameObject.activeInHierarchy && growth.Require<GameButton>("row0").IsInteractable(),"An owned penguin must be available.");
            Assert.That(growth.Require<GameText>("title").text,Is.EqualTo(heroName));
            yield return CaptureTrainingEntry(growth);
            ClickVisibleCenter(growth,"nextTrainingHero");
            yield return Wait(()=>growth.Require<GameText>("title").text!=heroName,"Next did not load the adjacent owned hero.");
            ClickVisibleCenter(growth,"previousTrainingHero");
            yield return Wait(()=>growth.Require<GameText>("title").text==heroName,"Previous did not restore the original hero.");
            Assert.That(growth.Require<GameText>("trainingHint").text,Does.Contain("经验"));
            ClickVisibleCenter(growth,"row0");
            Assert.That(growth.Require<GameText>("chosenCount0").text,Is.EqualTo("1"));
            Assert.That(growth.Require<GameText>("gainedExperience").text,Does.StartWith("EXP +"));
            Assert.That(growth.Require<UnityEngine.UI.Image>("progressRail").type,Is.EqualTo(UnityEngine.UI.Image.Type.Filled));
            yield return Settled("page");
            yield return new WaitForSecondsRealtime(1f);
            yield return Capture("03-level-preview",2464,1200);
            ClickVisibleCenter(growth,"submit");
            yield return Wait(()=>growth.Require<GameObject>("result").activeInHierarchy,"Level completion did not open.");
            yield return Settled("result");
            Assert.That(growth.Require<GameText>("resultRank").text,Does.Not.Contain("<color=#FFFFFF>"),"Level-up colors both old and new levels orange.");
            Assert.That(growth.Require<GameObject>("resultLevelArt").activeInHierarchy,Is.True);
            Assert.That(growth.Require<GameText>("resultRank").gameObject.activeSelf,Is.False);
            Assert.That(growth.Require<GameText>("resultLevelAfter").text,Does.Match("^[0-9]+$"));
            var levelDigits=growth.Require<GameText>("resultLevelAfter");
            levelDigits.ForceMeshUpdate();
            if(levelDigits.text.Length>1)
                Assert.That(levelDigits.textInfo.characterInfo[1].origin-levelDigits.textInfo.characterInfo[0].origin,
                    Is.EqualTo(19*.8f*1.5f).Within(.001f),"Actual result numerals must retain the source19px pitch.");
            yield return Capture("04-level-success",2464,1200);
            ClickVisibleCenter(growth,"closeResult");
            yield return Wait(()=>!growth.Require<GameObject>("result").activeSelf,"Result stayed open.");
            Assert.That(growth.Require<MerurinClaimEffect>("resultLight").enabled,Is.False);
            Click(growth,"back");
            yield return Wait(()=>!growth.Require<GameObject>("page").activeSelf,"Training page stayed open.");
            ClickVisibleCenter(roster,"growthOpenawakening");
            yield return Wait(()=>growth.Require<GameObject>("awakeningPage").activeInHierarchy,"Awakening nodes did not load.");
            ClickVisibleCenter(growth,"node2");
            yield return Settled("page");
            yield return Capture("05-awakening",2464,1200);
            Click(growth,"back");
            yield return Wait(()=>!growth.Require<GameObject>("page").activeSelf,"Awakening page stayed open.");
            ClickVisibleCenter(roster,"growthOpenskill");
            yield return Wait(()=>growth.Require<GameButton>("skillSubmit").gameObject.activeInHierarchy && growth.Require<GameButton>("skillSubmit").IsInteractable(),"Expected sufficient MolaGora and gold.");
            yield return Settled("page");
            yield return new WaitForSecondsRealtime(1f);
            yield return Capture("06-skill-upgrade",2464,1200);
            ClickVisibleCenter(growth,"skill2");
            yield return Wait(()=>growth.Require<Image>("skillSelection2").enabled,"Third skill did not become selected.");
            yield return Capture("06b-skill-third",2464,1200);
            ClickVisibleCenter(growth,"skill0");
            yield return Wait(()=>growth.Require<Image>("skillSelection0").enabled,"First skill did not become selected again.");
            Click(growth,"skillDetails");
            yield return Wait(()=>growth.Require<GameButton>("skillDetails").IsInteractable() &&
                growth.Require<GameObject>("costRow0").activeInHierarchy,"Cost panel did not finish opening.");
            var boundary=growth.Require<RectTransform>("skillFooterRule");
            foreach(int i in Enumerable.Range(0,7).Where(i=>growth.Require<GameObject>("costRow"+i).activeSelf))
            {
                var row=(RectTransform)growth.Require<GameObject>("costRow"+i).transform;
                Assert.That(row.TransformPoint(row.rect.min).y,Is.GreaterThan(boundary.TransformPoint(boundary.rect.max).y));
            }
            yield return Capture("07-skill-costs",2464,1200);
            string nameBefore=growth.Require<GameText>("skillName").text;
            var currentRank=growth.Require<BindingMap>("currentRank").Require<GameText>("label");
            string beforeLabel=currentRank.text;
            int before=currentRank.isActiveAndEnabled?int.Parse(beforeLabel.Substring(1)):0;
            string expectedRank="+"+(before+1);
            int SkillSounds()=>UnityEngine.Object.FindObjectsOfType<UiAudioPlayback>().Count(x=>x.name==global::AstralOath.Client.Core.NodeLabel.Format("UI audio: UiAccept"));
            Assert.That(growth.Require<GameButton>("skillSubmit").FeedbackSound,Is.EqualTo(GameUiFeedback.Sound.Silent));
            Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(growth.Require<AudioSource>("skillSuccessSound").clip),Is.EqualTo("UiAccept"));
            rejectNext=true;
            ClickVisibleCenter(growth,"skillSubmit");
            yield return Wait(()=>growth.Require<GameText>("status").text.Length>0 && growth.Require<GameButton>("skillSubmit").IsInteractable(),"Rejected skill was not refreshed.");
            Assert.That(SkillSounds(),Is.Zero);
            Assert.That(growth.Require<GameText>("skillName").text,Is.EqualTo(nameBefore));
            Assert.That(currentRank.text,Is.EqualTo(beforeLabel));
            ClickVisibleCenter(growth,"skillSubmit");
            yield return Wait(()=>currentRank.isActiveAndEnabled && currentRank.text==expectedRank && growth.Require<GameButton>("back").IsInteractable(),"Skill rank did not increment from its opening balance.");
            Assert.That(growth.Require<GameText>("skillName").text,Is.EqualTo(nameBefore));
            var skillFx=growth.Require<MerurinClaimEffect>("skillLight");
            Assert.That(skillFx.isActiveAndEnabled,Is.True,"Successful skill upgrade starts the native light on that skill.");
            Assert.That(SkillSounds(),Is.EqualTo(1),"Play one shared confirmation only on the accepted skill change.");
            yield return new WaitForSecondsRealtime(.22f);
            yield return Capture("07a-skill-confirm",2464,1200);
            Click(growth,"back");
            yield return Wait(()=>!growth.Require<GameObject>("page").activeSelf,"Skill page stayed open.");
            Assert.That(roster.Require<GameText>("detailName").text,Is.EqualTo(heroName));
            var displayed = VisibleRows(roster,"rosterScroll")
                .OrderByDescending(card => ((RectTransform)card.transform).anchoredPosition.y).ToArray();
            Assert.That(displayed.Length, Is.GreaterThanOrEqualTo(3));
            string thirdHero = displayed[2].Require<GameText>("name").text;
            ClickVisibleCenter(displayed[2], "button");
            yield return Wait(() => roster.Require<GameText>("detailName").text == thirdHero,
                "The third card did not become the active hero.");
            Assert.That(displayed[0].Require<Image>("focusShade").color.a, Is.EqualTo(.78f).Within(.01f));
            Assert.That(displayed[1].Require<Image>("focusShade").color.a, Is.EqualTo(.10f).Within(.01f));
            Assert.That(displayed[2].Require<Image>("focusShade").enabled, Is.False);
            yield return Capture("01b-owned-growth-third-card",2464,1200);
        }

        [UnityTest, Timeout(100000)]
        public IEnumerator OwnedArtifactsUseTwoBannersAndTheSelectedFullCard()
        {
            string bearer = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_LAYOUT_FIXTURE");
            string url = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TEST_URL");
            if (string.IsNullOrEmpty(bearer) || !Uri.TryCreate(url, UriKind.Absolute, out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires a disposable loopback inventory with at least three unequipped artifacts.");
            using var scope = new BindingScope(CancellationToken.None);
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(new Uri(url), Token, scope.Token);
            using var api = new ArtifactInventoryApi(new Uri(url), Token, scope.Token);
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var open = OpenArtifactWindow(false, scope, heroes, api, art);
            yield return Wait(() => open.IsCompleted, "Inventory did not open.");
            var map = open.GetAwaiter().GetResult();
            Click(map, "tabArtifacts");
            BindingMap[] Cards() => VisibleRows(map, "artifactItems");
            yield return Wait(() => Cards().Length >= 3, "The populated artifact tab did not open.");
            var get = api.FetchAsync(scope.Token);
            yield return Wait(() => get.IsCompleted, "The server did not return the owned inventory.");
            var items = get.Result.artifacts.ToDictionary(item => item.instanceId);
            var cards = Cards();
            var first = (RectTransform)cards[0].transform;
            var second = (RectTransform)cards[1].transform;
            var third = (RectTransform)cards[2].transform;
            Assert.That(first.anchoredPosition.y, Is.EqualTo(second.anchoredPosition.y));
            Assert.That(third.anchoredPosition.y, Is.LessThan(first.anchoredPosition.y));
            foreach (var row in cards.Take(3))
            {
                Click(row, "artifactCardButton");
                var instance = items[InstanceIdForRow(row.name, items.Keys)];
                var entry = art.Find(instance.templateId);
                Assert.That(row.Require<Image>("artifactCardPortrait").sprite, Is.SameAs(entry.combatIcon));
                Assert.That(row.Require<Image>("artifactCardBanner").sprite, Is.SameAs(entry.portrait));
                Assert.That(row.Require<GameText>("artifactCardName").text, Is.EqualTo(entry.template.Name));
                int rank = 1 + instance.level / 3, maximum = 6 + instance.limitBreaks;
                Assert.That(row.Require<GameText>("artifactCardLimit").text,
                    Is.EqualTo(rank == maximum ? $"Lv. Max / {maximum}" : $"Lv. {rank} / {maximum}"));
                Assert.That(row.Require<BindingMap>("artifactCardBadge").gameObject.activeSelf, Is.EqualTo(instance.level > 0));
                Assert.That(map.Require<Image>("artifactPortrait").sprite, Is.SameAs(entry.card));
                Assert.That(map.Require<GameText>("artifactAttack").text, Does.Contain(entry.template.AttackAt(instance.level).ToString()));
                Assert.That(map.Require<GameText>("artifactHealth").text, Does.Contain(entry.template.HealthAt(instance.level).ToString()));
                Assert.That(map.Require<GameText>("artifactSkill").text, Is.EqualTo(entry.template.DescriptionAt(instance.level)));
                Click(map, "artifactDetailStoryTab");
                Assert.That(map.Require<Image>("artifactDetailStoryActive").enabled, Is.True);
                Assert.That(map.Require<GameText>("artifactSkill").text, Is.Not.Empty.And.Not.EqualTo(entry.template.Description));
                Assert.That(map.Require<GameText>("artifactSkill").text, Does.Not.StartWith("home.artifacts."));
                Click(map, "artifactDetailSkillTab");
                Assert.That(map.Require<GameText>("artifactSkill").text, Is.EqualTo(entry.template.DescriptionAt(instance.level)));
            }
            yield return Capture("owned-artifact-bag", 1478, 720);
            yield return Capture("owned-artifact-bag-16x10", 1536, 960);
            var selectedBeforeNotice = map.Require<GameText>("artifactTitle").text;
            var listBeforeNotice = map.Require<ScrollRect>("artifactItems").content.anchoredPosition;
            ClickVisibleCenter(map,"artifactCapacityClick");
            Assert.That(map.Require<GameObject>("artifactCapacityNotice").activeInHierarchy, Is.True);
            yield return Wait(() => map.Require<GameButton>("artifactCapacityOk").IsInteractable(), "Capacity panel did not finish opening.");
            ClickVisibleCenter(map,"artifactCapacityOk");
            yield return Wait(() => !map.Require<GameObject>("artifactCapacityNotice").activeSelf, "Capacity panel did not finish closing.");
            Assert.That(map.Require<GameText>("artifactTitle").text, Is.EqualTo(selectedBeforeNotice));
            Assert.That(map.Require<ScrollRect>("artifactItems").content.anchoredPosition, Is.EqualTo(listBeforeNotice));
            ClickVisibleCenter(map,"artifactSort");
            var options = map.Require<BindingMap>("artifactListOptions");
            Assert.That(options.gameObject.activeInHierarchy, Is.True);
            yield return Wait(() => options.Require<GameButton>("order4").IsInteractable(), "Artifact sort did not finish opening.");
            Click(options, "order4");
            Assert.That(map.Require<GameText>("artifactSortLabel").text, Is.EqualTo("名称"));
            Click(options, "order0");
            Click(options, "dismiss");
            yield return Wait(() => !options.gameObject.activeSelf, "Artifact sort did not finish closing.");
            // Restore the same item before exercising its lock and sale actions.
            Click(Cards().Single(row => row.name == cards[2].name), "artifactCardButton");
            Click(map, "artifactAction_lock");
            Assert.That(map.Require<GameObject>("artifactConfirmation").activeSelf, Is.False);
            yield return Wait(() => map.Require<Image>("artifactLockOn").enabled, "Lock did not complete.");
            Assert.That(map.Require<GameButton>("artifactAction_sell").interactable, Is.False);
            Click(map, "artifactAction_lock");
            Assert.That(map.Require<GameObject>("artifactConfirmation").activeSelf, Is.False);
            yield return Wait(() => map.Require<Image>("artifactLockOff").enabled, "Unlock did not complete.");
            Assert.That(map.Require<GameButton>("artifactAction_sell").interactable, Is.True);
            string targetName = map.Require<GameText>("artifactTitle").text;
            Click(map, "artifactAction_enhance");
            var enhancement = map.Require<BindingMap>("artifactEnhancement");
            BindingMap[] Materials() => VisibleRows(enhancement, "candidates");
            yield return Wait(() => enhancement.gameObject.activeInHierarchy && Materials().Length > 0,
                "The enhancement page did not open with its own material list.");
            Click(enhancement, "submit");
            Assert.That(enhancement.Require<GameText>("status").text, Is.Not.Empty);
            Click(Materials()[0], "artifactCardButton");
            Assert.That(enhancement.Require<Image>("material0").sprite, Is.Not.Null);
            yield return Capture("artifact-enhancement", 1478, 720);
            Click(enhancement, "remove0");
            Assert.That(enhancement.Require<Image>("material0").enabled, Is.False);
            Click(enhancement, "back");
            yield return Wait(() => !enhancement.gameObject.activeSelf, "Enhancement did not finish closing.");
            Assert.That(map.Require<GameText>("artifactTitle").text, Is.EqualTo(targetName));
            int beforeSale = Cards().Length;
            var sale = map.Require<BindingMap>("artifactSaleConfirm");
            Click(map, "artifactAction_sell");
            yield return Wait(() => sale.Require<GameButton>("confirm").IsInteractable(), "Sale did not open.");
            Click(sale, "confirm");
            yield return Wait(() => Cards().Length < beforeSale && !map.Require<GameObject>("artifactConfirmation").activeSelf,
                "Sale did not refresh the owned cards and close its confirmation.");
            var balance = api.FetchAsync(scope.Token);
            yield return Wait(() => balance.IsCompleted, "Could not read the sale proceeds.");
            while (balance.Result.materials.gold < art.Catalog.EnhancementCost(
                balance.Result.artifacts.Max(item => art.Catalog.MaterialExperience(art.Find(item.templateId).template.Stars, item.experience))))
            {
                int remaining = Cards().Length;
                Assert.That(remaining, Is.GreaterThan(2), "The disposable fixture needs enough sale proceeds for one enhancement.");
                Click(map, "artifactAction_sell");
                yield return Wait(() => sale.Require<GameButton>("confirm").IsInteractable(), "Sale did not reopen.");
                Click(sale, "confirm");
                yield return Wait(() => Cards().Length < remaining && !map.Require<GameObject>("artifactConfirmation").activeSelf,
                    "The second sale did not refresh inventory and close its confirmation.");
                balance = api.FetchAsync(scope.Token);
                yield return Wait(() => balance.IsCompleted, "Could not read the sale proceeds.");
            }
            int beforeUpgrade = Cards().Length;
            Click(map, "artifactAction_enhance");
            yield return Wait(() => enhancement.gameObject.activeInHierarchy && Materials().Any(row => items.Keys.Any(id => NodeLabel.Format(id) == row.name)),
                "The enhancement page must include a consumable artifact.");
            var material = Materials().First(row => items.Keys.Any(id => NodeLabel.Format(id) == row.name));
            string fodder = InstanceIdForRow(material.name, items.Keys);
            Assert.That(balance.Result.artifacts.Any(item => item.instanceId == fodder), Is.True,
                "The selected material must exist in the authoritative inventory before testing its consumption.");
            Click(material, "artifactCardButton");
            var quote = enhancement.Require<GameText>("cost").text;
            Assert.That(quote, Is.Not.EqualTo("0"));
            Click(enhancement, "submit");
            yield return Wait(() => enhancement.gameObject.activeInHierarchy && !enhancement.Require<Image>("material0").enabled &&
                enhancement.Require<GameText>("cost").text == "0", "The server did not settle enhancement on its page.");
            Assert.That(map.Require<GameObject>("artifactConfirmation").activeSelf, Is.False);
            Click(enhancement, "back");
            yield return Wait(() => Cards().Length == beforeUpgrade - 1, "Enhancement did not consume exactly one material.");
            var upgraded = api.FetchAsync(scope.Token);
            yield return Wait(() => upgraded.IsCompleted, "Could not verify the enhanced artifact.");
            Assert.That(upgraded.Result.artifacts.Any(item => item.instanceId == fodder), Is.False);
            Assert.That(upgraded.Result.artifacts.Length, Is.EqualTo(balance.Result.artifacts.Length - 1),
                "The server receipt must consume exactly the selected one material, not merely return an empty/unknown list.");
            Assert.That(upgraded.Result.artifacts.Any(item => item.experience > 0 || item.limitBreaks > 0), Is.True);
            Assert.That(upgraded.Result.materials.gold, Is.EqualTo(balance.Result.materials.gold -
                int.Parse(quote, System.Globalization.NumberStyles.AllowThousands, System.Globalization.CultureInfo.CurrentCulture)));
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ArtifactPickerEquipsAndUnequipsAServerOwnedInstance()
        {
            string bearer = Environment.GetEnvironmentVariable("ASTRAL_ARTIFACT_LAYOUT_FIXTURE");
            string url = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TEST_URL");
            if (string.IsNullOrEmpty(bearer) || !Uri.TryCreate(url, UriKind.Absolute, out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires a disposable loopback inventory with an artifact usable by its starter hero.");
            using var scope = new BindingScope(CancellationToken.None);
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(new Uri(url), Token, scope.Token);
            using var api = new ArtifactInventoryApi(new Uri(url), Token, scope.Token);
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var open = OpenArtifactWindow(true, scope, heroes, api, art);
            yield return Wait(() => open.IsCompleted, "Hero inventory did not open.");
            var map = open.GetAwaiter().GetResult();
            var page = map.Require<BindingMap>("artifactHeroEquipment");
            Click(map, "artifactSlot");
            if (page.Require<GameObject>("popup").activeInHierarchy) Click(page, "change");
            yield return Wait(() => VisibleRows(page, "list").Length > 0, "No compatible artifacts in the equipment picker.");
            ClickVisibleCenter(page,"capacityClick");
            Assert.That(map.Require<GameObject>("artifactCapacityNotice").activeInHierarchy,Is.True);
            yield return null;
            ClickVisibleCenter(map,"artifactCapacityOk");
            yield return null;
            ClickVisibleCenter(page,"sort");
            var options = map.Require<BindingMap>("artifactListOptions");
            Assert.That(options.gameObject.activeInHierarchy,Is.True);
            Click(options,"dismiss");
            var identitySnapshot = api.FetchAsync(scope.Token);
            yield return Wait(() => identitySnapshot.IsCompleted, "Could not read the picker identities from the server.");
            var row = VisibleRows(page, "list")[0];
            Click(row, "artifactCardButton");
            string instanceId = InstanceIdForRow(row.name, identitySnapshot.Result.artifacts.Select(item => item.instanceId));
            var emblem = row.Require<Image>("artifactCardPortrait").sprite;
            yield return Capture("artifact-equip-picker", 1478, 720);
            if (page.Require<GameButton>("equip").gameObject.activeInHierarchy)
                Click(page, "equip");
            if (map.Require<GameObject>("artifactConfirmation").activeInHierarchy)
                Click(map.Require<BindingMap>("artifactSaleConfirm"),"confirm");
            yield return Wait(() => map.Require<Image>("artifactSlotImage").sprite == emblem, "Equipped slot must show the newly equipped emblem.");
            if (page.gameObject.activeInHierarchy) Click(page,"back");
            Click(map,"artifactSlot");
            yield return Wait(() => page.Require<GameObject>("popup").activeInHierarchy, "Worn artifact must open its detail panel first.");
            Click(page,"storyTab");
            Assert.That(page.Require<GameText>("popupBody").text, Is.Not.Empty);
            yield return Capture("artifact-worn-detail", 1478, 720);
            Click(page,"popupZoom");
            Assert.That(page.Require<GameObject>("painting").activeInHierarchy,Is.True);
            Click(page,"paintBack");
            Click(page,"remove");
            yield return Wait(() => !map.Require<Image>("artifactSlotImage").enabled, "Unequipped artifact still occupies the hero slot.");
            var persisted = api.FetchAsync(scope.Token);
            yield return Wait(() => persisted.IsCompleted, "Could not read the updated inventory.");
            Assert.That(string.IsNullOrEmpty(persisted.Result.artifacts.Single(item => item.instanceId == instanceId).heroInstanceId), Is.True);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator ArtifactBagWithNoOwnedItemsShowsOnlyTheEmptyDetail()
        {
            string url = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_TEST_URL");
            if (!Uri.TryCreate(url, UriKind.Absolute, out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires a loopback service with fresh, empty guest inventories.");
            using var scope = new BindingScope(CancellationToken.None);
            using var arena = new AstralOath.Client.Arena.ArenaApi(new Uri(url), scope.Token);
            var login = arena.GetSessionTokenAsync("Artifact empty layout", scope.Token);
            yield return Wait(() => login.IsCompleted, "A fresh guest session is required.");
            string bearer = login.GetAwaiter().GetResult();
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(new Uri(url), Token, scope.Token);
            using var api = new ArtifactInventoryApi(new Uri(url), Token, scope.Token);
            var art = AssetDatabase.LoadAssetAtPath<ArtifactArtCatalog>("Assets/Game/Modules/Home/Configs/ArtifactArtCatalog.asset");
            var open = OpenArtifactWindow(false, scope, heroes, api, art);
            yield return Wait(() => open.IsCompleted, "The empty inventory did not open.");
            var map = open.GetAwaiter().GetResult();
            Click(map, "tabArtifacts");
            yield return Wait(() => map.Require<GameObject>("artifactEmptyMessage").activeInHierarchy &&
                !map.Require<GameText>("artifactStatus").gameObject.activeInHierarchy, "The empty tab must finish loading.");
            Assert.That(VisibleRows(map, "artifactItems"), Is.Empty);
            Assert.That(map.Require<Image>("artifactEmptyPlate").isActiveAndEnabled, Is.True);
            Assert.That(map.Require<GameObject>("artifactDetail").activeSelf, Is.False);
            yield return Capture("artifact-bag-empty", 1478, 720);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TrainingBagChoosesARecipientAndPersistsThePiece()
        {
            yield return ExerciseTrainingGear(false);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator TrainingHeroReplacesAndRemovesOneWeaponAndRestoresStats()
        {
            yield return ExerciseTrainingGear(true);
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator EquipmentReadFailureLeavesHeroesAvailableAndRetriesInTheBag()
        {
            if (!Uri.TryCreate(Environment.GetEnvironmentVariable("ASTRAL_EQUIPMENT_TEST_URL"),UriKind.Absolute,out var endpoint) ||
                !endpoint.IsLoopback) Assert.Ignore("Requires the local training equipment fixture.");
            using var scope = new BindingScope(CancellationToken.None);
            using var arena = new AstralOath.Client.Arena.ArenaApi(endpoint,scope.Token);
            var admission = arena.GetSessionTokenAsync("Gear retry",scope.Token);
            yield return Wait(() => admission.IsCompleted,"Test guest could not sign in.");
            string bearer = admission.GetAwaiter().GetResult();
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(endpoint,Token,scope.Token);
            using var equipment = new EquipmentInventoryApi(endpoint,Token,scope.Token);
            int reads = 0;
            Task<EquipmentInventorySnapshot> Read(CancellationToken ct) => ++reads == 1
                ? Task.FromException<EquipmentInventorySnapshot>(new IOException("Test error")) : equipment.FetchAsync(ct);
            var open = OpenArtifactWindow(false,scope,heroes,null,null,equipment,Read);
            yield return Wait(() => open.IsCompleted,"A failed equipment read blocked the hero bag.");
            var page = open.GetAwaiter().GetResult();
            Assert.That(VisibleRows(page,"bagScroll"),Is.Not.Empty);
            Click(page,"tabEquipment");
            var browser = page.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
            Assert.That(browser.Require<GameText>("status").text,Is.EqualTo("装备数据加载失败。"));
            Click(browser,"retry");
            yield return Wait(() => VisibleRows(browser,"items").Length == 7,"Equipment retry did not render the inventory.");
            Assert.That(browser.Require<GameButton>("retry").gameObject.activeSelf,Is.False);
        }

        private IEnumerator ExerciseTrainingGear(bool roster)
        {
            string url = Environment.GetEnvironmentVariable("ASTRAL_EQUIPMENT_TEST_URL");
            if (!Uri.TryCreate(url,UriKind.Absolute,out var endpoint) || !endpoint.IsLoopback)
                Assert.Ignore("Requires a loopback service with training equipment enabled.");
            using var scope = new BindingScope(CancellationToken.None);
            using var arena = new AstralOath.Client.Arena.ArenaApi(endpoint,scope.Token);
            var admission = arena.GetSessionTokenAsync("Gear QA",scope.Token);
            yield return Wait(() => admission.IsCompleted,"Test guest could not sign in.");
            string bearer = admission.GetAwaiter().GetResult();
            Task<string> Token(CancellationToken _) => Task.FromResult(bearer);
            using var heroes = new HeroInventoryApi(endpoint,Token,scope.Token);
            using var equipment = new EquipmentInventoryApi(endpoint,Token,scope.Token);
            var opening = OpenArtifactWindow(roster,scope,heroes,null,null,equipment);
            yield return Wait(() => opening.IsCompleted,"Equipment inventory did not open.");
            var page = opening.GetAwaiter().GetResult();
            var browser = page.Require<BindingMap>("gearBrowser");
            var bag = browser.Require<BindingMap>("bagPane");
            var single = browser.Require<BindingMap>("singleSlot");
            var load = equipment.FetchAsync(scope.Token);
            yield return Wait(() => load.IsCompleted,"Could not verify the fixture.");
            var items = load.GetAwaiter().GetResult().items;
            Assert.That(items.Length,Is.EqualTo(7));
            var weapons = items.Where(i => i.slot == "weapon").OrderBy(i => i.mainStat.value).ToArray();
            Assert.That(weapons.Length,Is.EqualTo(2));
            var trainingWeaponIcons = new[] { "icon_eq_weapon_orb001", "icon_eq_weapon_insect006" };
            var weaponSlot = page.Require<BindingMap>("equipmentSlot_weapon").Require<Image>("item");
            string initialAttack = page.Require<GameText>("detailStat_attack").text;
            if (!roster)
            {
                Click(page,"tabEquipment");
                Assert.That(VisibleRows(bag,"items").Length,Is.EqualTo(7));
                Assert.That(page.Require<GameObject>("emptyEquipmentChrome").activeInHierarchy,Is.False);
                Assert.That(VisibleRows(bag,"items").All(row => row.Require<Image>("icon").isActiveAndEnabled &&
                    row.Require<Image>("icon").sprite && row.Require<Image>("icon").color.a >= .99f), Is.True);
                Assert.That(bag.Require<Image>("portrait").isActiveAndEnabled,Is.True);
                Assert.That(bag.Require<GameText>("description").text,Is.Not.Empty);
                Assert.That(bag.Require<GameText>("description").text,Does.Not.StartWith("home."));
                Assert.That(int.TryParse(browser.Require<BindingMap>("bagScore").Require<GameText>("value").text,out _),Is.True);
                yield return Capture("equipment-bag",1478,720);
                yield return Capture("equipment-bag-2464",2464,1200);
                yield return Capture("equipment-bag-narrow",1040,960);
                Click(bag,"filter_weapon");
                Assert.That(VisibleRows(bag,"items").Length,Is.EqualTo(2));
            }
            string wearer = null;
            for (int index = 0; index < (roster ? 2 : 1); ++index)
            {
                var item = weapons[index];
                if (roster)
                {
                    Click(page,"gearOpen_weapon");
                    if (index > 0)
                    {
                        Assert.That(single.Require<GameObject>("popup").activeInHierarchy, Is.True);
                        Click(single,"change");
                    }
                    Assert.That(single.Require<BindingMap>("candidate").Require<GameObject>("empty").activeInHierarchy, Is.True);
                    if (index == 0) yield return Capture("equipment-slot-empty",1478,720);
                    var candidate = VisibleRows(single,"candidates").Single(m => m.name == global::AstralOath.Client.Core.NodeLabel.Format(item.instanceId));
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(candidate.Require<BindingMap>("card").Require<Image>("icon").sprite),
                        Is.EqualTo(trainingWeaponIcons[index]));
                    Click(candidate,"select");
                    Assert.That(single.Require<BindingMap>("candidate").Require<GameObject>("detail").activeInHierarchy, Is.True);
                    if (index == 0) yield return Capture("equipment-slot-candidate",1478,720);
                    if (index > 0)
                    {
                        yield return Capture("equipment-slot-compare",1478,720);
                        yield return Capture("equipment-slot-compare-narrow",1040,960);
                    }
                    Click(single,"equip");
                    yield return Wait(() => !browser.gameObject.activeSelf, "Single-slot equip did not return to the hero.");
                    if (index == 0) yield return Capture("equipment-first-equip-applied",1478,720);
                }
                else
                {
                    Click(VisibleRows(bag,"items").Single(m => m.name == global::AstralOath.Client.Core.NodeLabel.Format(item.instanceId)),"select");
                    Click(bag,"apply");
                    Click(VisibleRows(browser,"targets")[0],"select");
                    Assert.That(browser.Require<GameText>("change").text,Does.Contain("→"));
                    Click(browser,"confirm");
                    yield return Wait(() => !browser.Require<GameObject>("dialog").activeSelf,"The server did not confirm equipment.");
                }
                var read = equipment.FetchAsync(scope.Token);
                yield return Wait(() => read.IsCompleted,"Could not read server equipment after the change.");
                var saved = read.GetAwaiter().GetResult().items;
                string nextWearer = saved.Single(value => value.instanceId == item.instanceId).equippedHeroId;
                Assert.That(nextWearer,Is.Not.Null.And.Not.Empty);
                if (wearer != null) Assert.That(nextWearer,Is.EqualTo(wearer));
                wearer = nextWearer;
                Assert.That(saved.Count(value => value.slot == "weapon" && value.equippedHeroId == wearer),Is.EqualTo(1));
                if (roster)
                {
                    Assert.That(weaponSlot.enabled,Is.True);
                    Assert.That(page.Require<GameText>("detailStat_attack").text,Is.Not.EqualTo(initialAttack));
                    Assert.That(page.Require<GameText>("detailBonus_attack").text,
                        Is.EqualTo((int.Parse(page.Require<GameText>("detailStat_attack").text) - int.Parse(initialAttack)).ToString()),
                        "The hero page must show the complete current bonus, including after replacing a weapon.");
                    Assert.That(page.Require<Image>("detailBonusArrow_attack").gameObject.activeInHierarchy,Is.True);
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(weaponSlot.sprite),Is.EqualTo(trainingWeaponIcons[index]));
                }
            }
            if (roster)
            {
                yield return Capture("equipment-equipped-hero",1478,720);
                yield return Capture("equipment-equipped-hero-narrow",1040,960);
                Click(page,"gearOpen_weapon");
                Assert.That(single.Require<GameObject>("popup").activeInHierarchy, Is.True);
                Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(single.Require<Image>("popupPlate").sprite),Is.EqualTo("_box_equip_2"),
                    "The worn good-quality item must use its full native quality frame.");
                yield return new WaitForSecondsRealtime(.4f);
                yield return Capture("equipment-equipped-detail",1478,720);
                yield return Capture("equipment-equipped-detail-2464",2464,1200);
                Click(single,"popupRemove");
                yield return Wait(() => !weaponSlot.enabled,"Unequipping the weapon must clear its icon.");
                Assert.That(page.Require<GameText>("detailStat_attack").text,Is.EqualTo(initialAttack));
                Assert.That(page.Require<GameText>("detailBonus_attack").gameObject.activeSelf,Is.False);
                Assert.That(page.Require<Image>("detailBonusArrow_attack").gameObject.activeSelf,Is.False);
                yield return Capture("equipment-removed",1478,720);
            }
            else
            {
                Click(bag,"remove");
                Assert.That(browser.Require<GameObject>("dialog").activeSelf,Is.True);
                using var otherClient = new EquipmentInventoryApi(endpoint,Token,scope.Token);
                var pending = otherClient.FetchAsync(scope.Token);
                yield return Wait(() => pending.IsCompleted,"Second client could not read the equipped weapon.");
                long previous = pending.GetAwaiter().GetResult().version;
                var remove = otherClient.ChangeAsync("unequip",Guid.NewGuid().ToString("N"),wearer,weapons[0].instanceId,"weapon",previous,scope.Token);
                yield return Wait(() => remove.IsCompleted,"Second client did not finish unequipping.");
                remove.GetAwaiter().GetResult();
                var refresh = equipment.RefreshIfChangedAsync(previous,scope.Token);
                yield return Wait(() => refresh.IsCompleted,"HUD inventory did not refresh on returning to the foreground.");
                refresh.GetAwaiter().GetResult();
                var expired = browser.Require<GameObject>("dialog");
                Assert.That(expired.GetComponent<CanvasGroup>().interactable,Is.False);
                yield return Wait(() => !expired.activeSelf,"The old confirmation stayed open after a remote mutation.",2f);
                Assert.That(bag.Require<GameText>("wearer").text,Is.EqualTo("未佩戴"));
            }
        }

        // roster（bool）选择入口，scope（BindingScope）管理生命周期，heroes、api、equipment 为英雄、神器和装备接口。
        // art 为 ArtifactArtCatalog，readEquipment 为装备读取委托，initialHeroes、initialArtifacts 为库存快照。
        // onCreated 为 Binder 检查委托。返回 Task<BindingMap>，等待实际导航装配图标与库存后提供绑定表。
        private async Task<BindingMap> OpenArtifactWindow(bool roster, BindingScope scope, HeroInventoryApi heroes,
            ArtifactInventoryApi api, ArtifactArtCatalog art, EquipmentInventoryApi equipment = null,
            Func<CancellationToken,Task<EquipmentInventorySnapshot>> readEquipment = null,
            HeroInventorySnapshot initialHeroes = null, ArtifactInventorySnapshot initialArtifacts = null,
            Action<HeroInventoryBinder> onCreated = null)
        {
            priorScene = SceneManager.GetActiveScene();
            home = SceneManager.CreateScene("Artifact inventory test");
            SceneManager.SetActiveScene(home);
            new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Inventory camera"), typeof(Camera));
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Inventory canvas"), typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            if (!EventSystem.current) new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Inventory events"),typeof(EventSystem));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 1;
            var assets = new InventoryPrefab();
            var registry = new UIViewRegistry();
            registry.Register<HeroInventory>();
            var view = await registry.CreateAsync<HeroInventory>(assets, canvas.transform, scope);
            var locale = await AstralOath.Client.Arena.ArenaLabels.LoadAsync(assets, scope, "zh-Hans", "ja");
            var heroArt = AssetDatabase.LoadAssetAtPath<HomeHeroArt>("Assets/Game/Modules/Home/Configs/HomeHeroArt.asset");
            var binder = new HeroInventoryBinder(view, heroArt, global::AstralOath.Editor.TestCharacterArt.Open(view.Root), locale, heroes.FetchAsync, () => Task.CompletedTask, art, api,
                equipmentApi: equipment,readEquipment: readEquipment,growthApi: heroes);
            onCreated?.Invoke(binder);
            var rewards = AssetDatabase.LoadAssetAtPath<RookieRewardArt>("Assets/Game/Modules/Home/Res/Attendance/RookieRewardArt.asset");
            await FoundationDemo.StartupNavigation.OpenInventoryPage(binder, roster, scope, rewards, initialHeroes, initialArtifacts, null);
            return view.Root.GetComponent<BindingMap>();
        }

        private static bool ShowsEmptyTab(BindingMap bag, string chrome)
        {
            if (chrome == "emptyEquipmentChrome")
            {
                var browser = bag.Require<BindingMap>("gearBrowser").Require<BindingMap>("bagPane");
                if (browser.gameObject.activeInHierarchy)
                    return !browser.Require<GameObject>("detail").activeSelf && VisibleRows(browser,"items").Length == 0 &&
                        !browser.Require<GameButton>("retry").gameObject.activeSelf;
            }
            return bag.Require<GameObject>(chrome).activeInHierarchy && !bag.Require<GameText>("status").gameObject.activeInHierarchy &&
                VisibleRows(bag, "bagScroll").Length == 0;
        }

        private static void AssertOwnedHeroes(BindingMap screen, string scroll)
        {
            var rows = VisibleRows(screen, scroll);
            var names = rows.Select(row => row.Require<GameText>("name").text).ToArray();
            Assert.That(names, Is.EquivalentTo(StarterNames));
            Assert.That(rows.Select(row => row.gameObject.name), Is.Unique, "Hero rows use unique instance IDs.");
            Assert.That(rows.All(row => row.Require<Image>("portrait").sprite), Is.True, "All three heroes require actual portraits.");
            string capacity = string.Concat(screen.Require<GameText>(scroll == "rosterScroll" ? "rosterCapacity" : "capacity").text.Where(c => !char.IsWhiteSpace(c)));
            Assert.That(capacity, Is.EqualTo("3/1000"));
        }

        private static int VisibleStarCount(BindingMap page) =>
            Enumerable.Range(0,6).Count(i => page.Require<Image>("detailStar"+i).isActiveAndEnabled);

        private static BindingMap[] VisibleRows(BindingMap screen, string scroll)
        {
            var content = screen.Require<ScrollRect>(scroll).content;
            return content.GetComponentsInChildren<BindingMap>()
                .Where(map => map.transform.parent == content).ToArray();
        }

        private BindingMap FindWindow(string name) => !home.IsValid() || !home.isLoaded ? null : home.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<BindingMap>()).FirstOrDefault(map =>
                map.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format(name) || map.gameObject.name == global::AstralOath.Client.Core.NodeLabel.Format(name + "(Clone)"));

        private static void Click(BindingMap window, string key) => Click(window.Require<GameButton>(key), key);

        private static void ClickVisibleCenter(BindingMap window, string key)
        {
            Canvas.ForceUpdateCanvases();
            var button = window.Require<GameButton>(key);
            var rect = (RectTransform)button.transform;
            var point = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            rect.GetComponentInParent<GraphicRaycaster>().Raycast(point,hits);
            var hit = hits.FirstOrDefault().gameObject;
            Assert.That(hit,Is.Not.Null,key);
            Assert.That(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit),Is.EqualTo(button.gameObject),
                key + " at " + point.position + " on " + Screen.width + "x" + Screen.height + ", hits " +
                string.Join(", ", hits.Take(6).Select(result => result.gameObject.name)));
            ExecuteEvents.ExecuteHierarchy(hit,point,ExecuteEvents.pointerClickHandler);
        }

        private static void Click(GameButton button, string key)
        {
            Assert.That(button, Is.Not.Null, key);
            Assert.That(button.gameObject.activeInHierarchy && button.IsInteractable(), Is.True, key);
            button.onClick.Invoke();
        }

        private static IEnumerator Wait(Func<bool> condition, string message, float seconds = 15f)
        {
            float expiry = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < expiry)
                yield return null;
            Assert.That(condition(), Is.True, message);
        }

        private IEnumerator Capture(string name, int width, int height, Dictionary<string,Texture2D> deferEncoding=null)
        {
            string path = Environment.GetEnvironmentVariable("ASTRAL_INVENTORY_CAPTURE_DIR");
            if (string.IsNullOrWhiteSpace(path)) yield break;
            Directory.CreateDirectory(path);
            var roots = home.GetRootGameObjects();
            var camera = roots.SelectMany(root => root.GetComponentsInChildren<Camera>()).First(item => item.enabled);
            var canvas = roots.SelectMany(root => root.GetComponentsInChildren<Canvas>()).First(item => item.isRootCanvas);
            var target = RenderTexture.GetTemporary(width, height, 24);
            var image = new Texture2D(width, height, TextureFormat.RGB24, false);
            var priorTarget = camera.targetTexture;
            var priorActive = RenderTexture.active;
            var priorMask = camera.cullingMask;
            var priorMode = canvas.renderMode;
            var priorCamera = canvas.worldCamera;
            var priorDistance = canvas.planeDistance;
            try
            {
                camera.targetTexture = target;
                camera.cullingMask = ~0;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
                Canvas.ForceUpdateCanvases();
                if(deferEncoding==null)yield return null;
                camera.Render();
                if (name.StartsWith("inventory-hero-last-", StringComparison.Ordinal))
                {
                    var scroll = FindWindow("HeroInventory").Require<ScrollRect>("rosterScroll");
                    AssertThreeCardStack(scroll);
                    var last = scroll.content.Cast<RectTransform>().Where(row => row.gameObject.activeInHierarchy)
                        .OrderBy(row => row.anchoredPosition.y).First();
                    Assert.That(last.GetComponent<BindingMap>().Require<Image>("selection").enabled, Is.True);
                    float PixelY(float y) => RectTransformUtility.WorldToScreenPoint(camera,
                        last.TransformPoint(new Vector3(last.rect.center.x, last.rect.yMax - y))).y;
                    Assert.That((PixelY(10f) - PixelY(99f)) * 720f / height, Is.EqualTo(89f).Within(2f),
                        "The selected hero must be the full-height native plate in both window shapes.");
                }
                RenderTexture.active = target;
                image.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                image.Apply();
                string filename=Path.Combine(path,name+".png");
                if(deferEncoding==null) File.WriteAllBytes(filename,image.EncodeToPNG());
                else {deferEncoding.Add(filename,image);image=null;}
            }
            finally
            {
                camera.targetTexture = priorTarget;
                camera.cullingMask = priorMask;
                canvas.renderMode = priorMode;
                canvas.worldCamera = priorCamera;
                canvas.planeDistance = priorDistance;
                // The following real pointer action must use the restored overlay
                // geometry, not the previous off-screen camera's canvas dimensions.
                Canvas.ForceUpdateCanvases();
                RenderTexture.active = priorActive;
                RenderTexture.ReleaseTemporary(target);
                if(image)UnityEngine.Object.Destroy(image);
            }
        }

        [UnityTearDown]
        public IEnumerator CleanUp()
        {
            if (BattleOnlineLaunch.IsActive && SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath).isLoaded)
            {
                var exit = BattleOnlineLaunch.ExitAsync();
                while (!exit.IsCompleted) yield return null;
            }
            if (priorScene.IsValid() && priorScene.isLoaded)
                SceneManager.SetActiveScene(priorScene);
            if (home.IsValid() && home.isLoaded)
                yield return SceneManager.UnloadSceneAsync(home);
            if (settingsChanged)
            {
                Environment.SetEnvironmentVariable("ASTRAL_FOUNDATION_URL", priorEndpoint);
                Environment.SetEnvironmentVariable("ASTRAL_TEST_SKIP_ENTRY", priorSkipEntry);
            }
        }
    }
}
#endif
