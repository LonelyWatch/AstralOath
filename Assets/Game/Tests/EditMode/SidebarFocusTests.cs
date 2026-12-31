using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class SidebarFocusTests
    {
        const string PrefabPath = "Assets/Game/Modules/Dungeons/Res/Prefab/DungeonMenu.prefab";
        GameObject canvas, root;
        BindingScope scope;
        BindingMap map;
        ScrollRect scroll;

        [TearDown]
        public void Close()
        {
            scope?.Dispose(); scope = null;
            if (canvas) Object.DestroyImmediate(canvas);
            canvas = root = null;
        }

        // 无参数。返回 IEnumerator，验证新旧目录切换时，强化石分类内容与可用入口一致。
        [UnityTest] public IEnumerator ArtifactStoneStaysVisibleOnlyOnSupportingServers() => Run(StoneDirectory());

        // 无参数。返回 Task，核对三个强化石入口在同一视口内可点击，旧服仅展示原有两个入口。
        async Task StoneDirectory()
        {
            foreach (bool supported in new[] { true, false })
            {
                CreatePage(2348, 1320);
                var catalog = Page();
                if (supported) catalog.stages = catalog.stages.Concat(new[] { Stage("artifact_stone") }).ToArray();
                var services = Services();
                services.ReadPage = _ => Task.FromResult(catalog);
                await Binder(services).OpenAsync(scope);
                var category = map.Require<BindingMap>("categoryTemplate").transform.parent.GetComponentsInChildren<BindingMap>(true)
                    .Single(row => row.gameObject.activeSelf && row.Require<GameText>("title").text == "dungeon.category.stone");
                category.Require<GameButton>("button").onClick.Invoke();
                Rebuild();
                var names = scroll.content.GetComponentsInChildren<BindingMap>(true).Where(r => r.gameObject.activeSelf)
                    .Select(r => r.Require<GameText>("title").text).Where(id => id.EndsWith("_stone", StringComparison.Ordinal)).ToArray();
                var expected = supported ? new[] { "equipment_stone", "accessory_stone", "artifact_stone" }
                    : new[] { "equipment_stone", "accessory_stone" };
                CollectionAssert.AreEqual(expected.Select(id => "dungeon.type." + id), names);
                foreach (var id in expected)
                {
                    var box = RowBounds(id);
                    Assert.That(box.yMin, Is.GreaterThanOrEqualTo(scroll.viewport.rect.yMin - .75f), id);
                    Assert.That(box.yMax, Is.LessThanOrEqualTo(scroll.viewport.rect.yMax + .75f), id);
                }
                if (supported)
                {
                    Row("artifact_stone").Require<GameButton>("button").onClick.Invoke();
                    Rebuild();
                    Assert.That(Row("artifact_stone").Require<GameObject>("selected").activeSelf, Is.True);
                    var stages = map.Require<ScrollRect>("stageScroll").content.GetComponentsInChildren<BindingMap>()
                        .Where(row => row.name == "Difficulty1").ToArray();
                    Assert.That(stages.Single().Require<GameText>("title").text, Does.Contain("artifact_stone"));
                }
                Close();
            }
        }

        // 无参数。返回 IEnumerator，验证目录插入神器卡后，返回的金币等后置卡不会被挤出视口。
        [UnityTest] public IEnumerator NewArtifactCardPreservesLaterEntriesAndManualScroll() => Run(LaterEntries());

        // 无参数。返回 Task，目录加载完成时修正未滚动的默认定位，保留玩家手动滚动。
        async Task LaterEntries()
        {
            foreach (var type in new[] { "gold", "penguin", "spirit_flower" })
            foreach (bool userScrolled in new[] { false, true })
            {
                CreatePage(2348, 1320);
                var pending = new TaskCompletionSource<DungeonPageDto>();
                var services = Services();
                services.ReadPage = _ => pending.Task;
                var opening = Binder(services).OpenAsync(scope, Stage(type));
                Rebuild();
                if (userScrolled) scroll.verticalNormalizedPosition = .87f;
                Canvas.ForceUpdateCanvases();
                float before = scroll.content.anchoredPosition.y;
                var page = Page();
                page.stages = page.stages.Concat(new[] { Stage("artifact_stone") }).ToArray();
                pending.SetResult(page);
                await opening;
                Rebuild();
                if (userScrolled)
                    Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(before).Within(.01f), type);
                else
                    Assert.That(RowBounds(type).yMin, Is.EqualTo(scroll.viewport.rect.yMin).Within(.75f), type);
                Close();
            }
        }

        [UnityTest] public IEnumerator LateSelectionIsFullyVisibleAtReferenceSize() => Run(LateSelections(2348, 1320));
        [UnityTest] public IEnumerator LateSelectionIsFullyVisibleOnWideWindow() => Run(LateSelections(2560, 1080));
        [UnityTest] public IEnumerator LateSelectionIsFullyVisibleOnNarrowWindow() => Run(LateSelections(1280, 960));

        async Task LateSelections(int width, int height)
        {
            foreach (string type in new[] { "accessory_stone", "gold", "penguin", "spirit_flower" })
            {
                CreatePage(width, height);
                await Binder(Services()).OpenAsync(scope, Stage(type));
                Rebuild();
                var bounds = RowBounds(type);
                Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(scroll.viewport.rect.yMin - .75f),
                    type + ": the complete selected card must enter the viewport when returning from Ready.");
                Assert.That(bounds.yMax, Is.LessThanOrEqualTo(scroll.viewport.rect.yMax + .75f), type);
                Assert.That(bounds.yMin, Is.EqualTo(scroll.viewport.rect.yMin).Within(.75f),
                    type + ": reveal only the missing lower portion, rather than centering or jumping to the list end.");
                Close();
            }
        }

        [UnityTest]
        public IEnumerator VisibleSelectionAndLaterTypePaintKeepTheCurrentOffset() => Run(KeepOffset());

        async Task KeepOffset()
        {
            CreatePage(2348, 1320);
            await Binder(Services()).OpenAsync(scope, Stage("equipment"));
            Rebuild();
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(0).Within(.01f),
                "An already visible selected row needs no scrolling.");
            scroll.verticalNormalizedPosition = .47f;
            Canvas.ForceUpdateCanvases();
            var offset = scroll.content.anchoredPosition;
            Row("penguin").Require<GameButton>("button").onClick.Invoke();
            Rebuild();
            Assert.That(scroll.content.anchoredPosition.x, Is.EqualTo(offset.x).Within(.01f));
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(offset.y).Within(.01f),
                "PaintStages must preserve the user's scroll after a type selection.");
        }

        [UnityTest]
        public IEnumerator ChoosingALateDirectoryCategoryRevealsItsFirstType() => Run(CategoryFocus());

        async Task CategoryFocus()
        {
            foreach (string type in new[] { "gold", "penguin", "spirit_flower" })
            {
                CreatePage(2348, 1320);
                await Binder(Services()).OpenAsync(scope);
                var category = map.Require<BindingMap>("categoryTemplate").transform.parent
                    .GetComponentsInChildren<BindingMap>(true).Single(row => row.gameObject.activeSelf &&
                        row.Require<GameText>("title").text == "dungeon.category." + type);
                category.Require<GameButton>("button").onClick.Invoke();
                Rebuild();
                var bounds = RowBounds(type);
                Assert.That(bounds.yMin, Is.GreaterThanOrEqualTo(scroll.viewport.rect.yMin - .75f),
                    type + ": opening a directory category must reveal its selected type, too.");
                Assert.That(bounds.yMax, Is.LessThanOrEqualTo(scroll.viewport.rect.yMax + .75f), type);
                Close();
            }
        }

        [UnityTest]
        public IEnumerator CompletingPageReadDoesNotRepeatTheInitialReveal() => Run(LateRead());

        async Task LateRead()
        {
            CreatePage(2348, 1320);
            var pending = new TaskCompletionSource<DungeonPageDto>();
            var services = Services(); services.ReadPage = _ => pending.Task;
            var opening = Binder(services).OpenAsync(scope, Stage("spirit_flower"));
            Rebuild();
            Assert.That(RowBounds("spirit_flower").yMin,
                Is.GreaterThanOrEqualTo(scroll.viewport.rect.yMin - .75f),
                "The selected card is an initial layout concern and must not wait for HTTP data.");
            scroll.verticalNormalizedPosition = .63f;
            Canvas.ForceUpdateCanvases();
            var offset = scroll.content.anchoredPosition;
            pending.SetResult(Page()); await opening;
            Rebuild();
            Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(offset.y).Within(.01f),
                "A late response must not undo scrolling performed while the page was loading.");
        }

        void CreatePage(int width, int height)
        {
            canvas = new GameObject("SidebarCanvas", typeof(RectTransform), typeof(Canvas));
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            ((RectTransform)canvas.transform).sizeDelta = new Vector2(width, height);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            Assert.That(prefab, Is.Not.Null, "The actual formally authored DungeonMenu is required.");
            root = Object.Instantiate(prefab, canvas.transform, false);
            var rect = (RectTransform)root.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.anchoredPosition = Vector2.zero; rect.sizeDelta = new Vector2(width, height);
            map = root.GetComponent<BindingMap>(); scroll = map.Require<ScrollRect>("typeScroll");
            scope = new BindingScope(CancellationToken.None);
        }

        DungeonMenuBinder Binder(DungeonUiServices services) => new DungeonMenuBinder(
            new DungeonMenu(map), new Locale(), services, (_, __) => Task.CompletedTask, () => Task.CompletedTask);

        static DungeonStageDto Stage(string type) => new DungeonStageDto { id = type + "_1", typeId = type,
            difficulty = 1, displayName = type, unlockRank = 1, unlocked = true, battleAvailable = true, equipmentAvailable = true };

        static DungeonPageDto Page() => new DungeonPageDto { revision = 1, rank = 20, energy = 100,
            stages = new[] { "equipment", "accessory", "equipment_stone", "accessory_stone", "gold", "penguin", "spirit_flower" }
                .Select(Stage).ToArray() };

        static DungeonUiServices Services() => new DungeonUiServices { ReadPage = _ => Task.FromResult(Page()) };

        BindingMap Row(string type) => scroll.content.GetComponentsInChildren<BindingMap>(true)
            .Single(row => row.gameObject.activeSelf && row.Require<GameText>("title").text == "dungeon.type." + type);

        Rect RowBounds(string type)
        {
            var corners = new Vector3[4]; Row(type).Require<Image>("art").rectTransform.GetWorldCorners(corners);
            var points = corners.Select(scroll.viewport.InverseTransformPoint).ToArray();
            return Rect.MinMaxRect(points.Min(point => point.x), points.Min(point => point.y),
                points.Max(point => point.x), points.Max(point => point.y));
        }

        void Rebuild()
        {
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            Canvas.ForceUpdateCanvases();
        }

        static IEnumerator Run(Task task)
        {
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(task.Exception.InnerException).Throw();
            if (task.IsCanceled) throw new OperationCanceledException();
        }

        sealed class Locale : ILocaleService
        {
            public string TextLocale => "zh-CN";
            public string VoiceLocale => "ja-JP";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string locale) { }
            public void SelectVoice(string locale) { }
            public string Resolve(string key) => key;
        }
    }
}
