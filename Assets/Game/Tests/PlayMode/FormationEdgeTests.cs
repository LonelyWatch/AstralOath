#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Dungeons;
using Newtonsoft.Json;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets = AstralOath.Editor.NameAssetDb;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    // Measure the synchronous path on the main thread. Keep test setup, frame waits,
    // assertions and the cost of locating the input button outside the measurement.
    internal sealed class SquadSwitchSample : IDisposable
    {
        readonly UnityEngine.Profiling.Recorder alloc = UnityEngine.Profiling.Recorder.Get("GC.Alloc");
        readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
        readonly List<double> elapsed = new List<double>();
        readonly List<int> counts = new List<int>();
        internal SquadSwitchSample()
        {
            if (alloc.isValid) { alloc.enabled = false; alloc.FilterToCurrentThread(); }
        }
        internal void Measure(Action action)
        {
            if (alloc.isValid) alloc.enabled = true;
            watch.Restart();
            try { action(); }
            finally
            {
                watch.Stop();
                if (alloc.isValid) { alloc.enabled = false; counts.Add(alloc.sampleBlockCount); }
                elapsed.Add(watch.Elapsed.TotalMilliseconds);
            }
        }
        internal void Report(string scope)
        {
            elapsed.Sort(); counts.Sort();
            Debug.Log($"ASTRAL_SQUAD_SWITCH scope={scope} n={elapsed.Count} medianMs={elapsed[elapsed.Count/2]:F3} maxMs={elapsed.Last():F3} allocSamples={(counts.Count > 0 ? counts[counts.Count/2] : -1)}");
        }
        internal void AssertAllocationBudget(int limit)
        {
            if (counts.Count > 0 && counts.Last() > 0)
                Assert.That(counts[counts.Count/2], Is.LessThan(limit), "Avoid rescanning the entire formation BindingMap on each switch.");
        }
        public void Dispose() { if (alloc.isValid) { alloc.enabled = false; alloc.CollectFromAllThreads(); } }
    }

    public sealed class FormationEdgeTests
    {
        sealed class SourceAssets : IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope owner) where T : Object
            {
                owner.Token.ThrowIfCancellationRequested();
                if (address != DungeonReady.Address) throw new InvalidDataException("Unexpected formation edge asset.");
                var source = Assets.LoadAssetAtPath<T>("Assets/Game/Modules/Dungeons/Res/Prefab/DungeonReady.prefab");
                if (!source) throw new InvalidDataException("Missing real DungeonReady prefab.");
                return Task.FromResult(source);
            }
        }

        static Rect Bounds(RectTransform item, RectTransform viewport)
        {
            var corners = new Vector3[4];
            item.GetWorldCorners(corners);
            var low = viewport.InverseTransformPoint(corners[0]);
            var high = viewport.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(low.x, low.y, high.x, high.y);
        }

        // 无参数，返回 void。验证竞技场共用配队预制在录屏和窄屏比例下的分隔线、筛选和搜索按钮。
        [Test]
        public void ArenaRosterEdgeAndSearchTrackActualPanelWidth()
        {
            var host = new GameObject("ArenaRosterFit",typeof(RectTransform),typeof(Canvas));
            try
            {
                host.GetComponent<Canvas>().renderMode=RenderMode.WorldSpace;
                var viewport=(RectTransform)host.transform;
                var asset=Assets.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/TeamFormation.prefab");
                var shared=Object.Instantiate(asset,viewport,false).GetComponent<BindingMap>();
                shared.gameObject.SetActive(true);
                var panel=(RectTransform)shared.Require<ScrollRect>("list").transform.parent;
                var search=shared.Require<GameButton>("search");
                var sort=shared.Require<GameButton>("sort");
                foreach(float width in new[]{2217.6f,1440f,2560f})
                {
                    viewport.sizeDelta=new Vector2(width,1080);
                    var root=(RectTransform)shared.transform;
                    root.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,width);
                    root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,1080);
                    shared.GetComponent<FormationLayout>().Arrange();
                    Canvas.ForceUpdateCanvases();
                    foreach(string name in new[]{"Upper roster edge","Lower roster edge"})
                    {
                        var edge=(RectTransform)panel.Find(NodeLabel.Path(name));
                        Assert.That(Bounds(edge,panel).center.x,Is.EqualTo(panel.rect.xMin).Within(.1f),name);
                    }
                    var searchBounds=Bounds((RectTransform)search.transform,panel);
                    var sortBounds=Bounds((RectTransform)sort.transform,panel);
                    Assert.That(sortBounds.xMax,Is.LessThan(searchBounds.xMin));
                    Assert.That(searchBounds.xMax,Is.LessThan(panel.rect.xMax));
                    Assert.That(searchBounds.center.y,Is.EqualTo(sortBounds.center.y).Within(.5f));
                }
                Assert.That(search.targetGraphic.color.maxColorComponent,Is.LessThan(.5f));
                Assert.That(search.transform.Find(NodeLabel.Path("Magnifier")).GetComponent<Image>().color.maxColorComponent,Is.LessThan(.6f));
                foreach(string caption in new[]{"searchCaption","order"})
                    Assert.That(shared.Require<GameText>(caption).color.maxColorComponent,Is.InRange(.69f,.80f));
            }
            finally {Object.DestroyImmediate(host);}
        }

        [TestCase(2348, 1320)]
        [TestCase(2560, 1080)]
        [TestCase(1280, 960)]
        public void DungeonRosterEdgeFollowsItsActualPanelAfterPveWidening(int width, int height)
        {
            var host = new GameObject("FormationEdge", typeof(RectTransform), typeof(Canvas));
            try
            {
                host.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                var viewport = (RectTransform)host.transform;
                viewport.sizeDelta = new Vector2(width, height);
                using var scope = new BindingScope(default);
                var registry = new UIViewRegistry();
                registry.Register<DungeonReady>();
                var open = registry.CreateAsync<DungeonReady>(new SourceAssets(), host.transform, scope);
                Assert.That(open.IsCompleted, Is.True, "The source-prefab asset bridge is synchronous.");
                var view = open.GetAwaiter().GetResult();
                view.Show();
                var map = view.Root.GetComponent<BindingMap>();
                var fit = typeof(DungeonReady).Assembly.GetType("AstralOath.Client.Dungeons.DungeonUiBits", true)
                    .GetMethod("Fit", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(fit, Is.Not.Null);
                fit.Invoke(null, new object[] { view, map.Require<RectTransform>("layout"), scope });
                var shared = map.Require<BindingMap>("formation");
                shared.GetComponent<FormationLayout>().ConfigurePve();
                Canvas.ForceUpdateCanvases();
                var roster = (RectTransform)shared.Require<ScrollRect>("list").transform.parent;
                var rosterBounds = Bounds(roster, viewport);
                var start = Bounds((RectTransform)shared.Require<GameButton>("confirm").transform.parent, viewport);
                // The button is already inside the real PvE roster column. The stale Arena
                // divider is what makes it appear to extend across that column boundary.
                Assert.That(start.xMin, Is.GreaterThanOrEqualTo(rosterBounds.xMin - .1f));
                Assert.That(start.xMax, Is.LessThanOrEqualTo(rosterBounds.xMax + .1f));
                var records = new List<object>();
                var failures = new List<string>();
                foreach (string name in new[] { "Upper roster edge", "Lower roster edge" })
                {
                    var edge = (RectTransform)roster.Find(NodeLabel.Path(name));
                    Assert.That(edge, Is.Not.Null, "The actual shared divider must be present.");
                    var rect = Bounds(edge, viewport);
                    float delta = rect.center.x - rosterBounds.xMin;
                    records.Add(new { name = edge.name, edgeX = rect.center.x, rosterLeft = rosterBounds.xMin, delta });
                    if (Mathf.Abs(delta) > .1f) failures.Add(edge.name + " is inside the roster by " + delta + " viewport pixels.");
                }
                TestContext.Out.WriteLine(JsonConvert.SerializeObject(new
                {
                    fixture = "Actual DungeonReady prefab, shared FormationLayout and production design fit",
                    native = false, width, height,
                    roster = new { left = rosterBounds.xMin, right = rosterBounds.xMax, bottom = rosterBounds.yMin, top = rosterBounds.yMax },
                    start = new { left = start.xMin, right = start.xMax, bottom = start.yMin, top = start.yMax }, records
                }, Formatting.Indented));
                Assert.That(failures, Is.Empty, "The divider belongs to the PvE roster's left edge, not the old Arena half-width.");
            }
            finally { Object.DestroyImmediate(host); }
        }

        [UnityTest]
        public IEnumerator PreparationSearchGlyphStaysInsideTheButtonAtEveryWidth()
        {
            using var f = new ReadyFixture();
            var open = f.Open(); while (!open.IsCompleted) yield return null; open.GetAwaiter().GetResult();
            f.Page.Require<GameButton>("rosterToggle").onClick.Invoke();
            foreach (var size in new[] { new Vector2(2348,1320), new Vector2(2560,1080), new Vector2(1280,960) })
            {
                f.Resize(size);
                Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                var search = (RectTransform)f.Shared.Require<GameButton>("search").transform;
                var sort = (RectTransform)f.Shared.Require<GameButton>("sort").transform;
                var lens = (RectTransform)search.Find(NodeLabel.Path("Magnifier"));
                var glyph = Bounds(lens, search);
                Assert.That(glyph.xMin, Is.GreaterThanOrEqualTo(search.rect.xMin + 4));
                Assert.That(glyph.yMin, Is.GreaterThanOrEqualTo(search.rect.yMin + 4));
                Assert.That(glyph.yMax, Is.LessThanOrEqualTo(search.rect.yMax - 4));
                Assert.That(glyph.width, Is.EqualTo(glyph.height).Within(.1f));
                Assert.That(glyph.width, Is.LessThanOrEqualTo(search.rect.height * .7f));
                Assert.That(Bounds(sort, search).center.y, Is.EqualTo(search.rect.center.y).Within(.5f));
                Assert.That(Bounds(sort, search).xMax, Is.LessThan(search.rect.xMin));
                Assert.That(Bounds((RectTransform)f.Page.Require<GameButton>("rosterToggle").transform, search).xMax,
                    Is.LessThan(Bounds(sort, search).xMin));
            }
        }

        [UnityTest]
        public IEnumerator ActualReadyUsesSourceFloorRectsAndCalibratedSquadRailAcrossViewports()
        {
            using var f = new ReadyFixture();
            var open = f.Open(); while (!open.IsCompleted) yield return null; open.GetAwaiter().GetResult();
            foreach (var size in new[] { new Vector2(2348, 1320), new Vector2(2560, 1080), new Vector2(1280, 960) })
            {
                f.Resize(size);
                f.Shared.GetComponent<FormationLayout>().Arrange();
                Canvas.ForceUpdateCanvases(); yield return null; Canvas.ForceUpdateCanvases();
                f.AssertSourceRects();
            }
        }

        [UnityTest]
        public IEnumerator ActualSquadChangesAndSeatSwapsKeepTheirMotionWithoutCalibrationDrift()
        {
            using var f = new ReadyFixture();
            var open = f.Open(); while (!open.IsCompleted) yield return null; open.GetAwaiter().GetResult();
            f.AssertSourceRects();
            var seats = Enumerable.Range(0, 4).Select(i => f.Shared.Require<RectTransform>("seat" + i)).ToArray();
            var origins = seats.Select(seat => seat.anchoredPosition).ToArray();
            for (int repeat = 0; repeat < 3; repeat++)
            {
                f.Click("position0"); f.Click("position1");
                Assert.That(Vector2.Distance(seats[0].anchoredPosition, origins[0]), Is.GreaterThan(1),
                    "A real common-binder seat swap must start its movement before the Ready profile is reapplied.");
                var moving = seats[0].anchoredPosition;
                f.Resize(repeat % 2 == 0 ? new Vector2(1280, 960) : new Vector2(2348, 1320));
                f.Shared.GetComponent<FormationLayout>().Arrange(); Canvas.ForceUpdateCanvases();
                Assert.That(Vector2.Distance(seats[0].anchoredPosition, moving), Is.LessThan(.01f),
                    "The Ready profile owns floor/command parents, never the animated seat offsets.");
                float until = Time.realtimeSinceStartup + .45f;
                while (Time.realtimeSinceStartup < until) { Canvas.ForceUpdateCanvases(); yield return null; }
                Canvas.ForceUpdateCanvases();
                for (int i = 0; i < 4; i++) Assert.That(Vector2.Distance(seats[i].anchoredPosition, origins[i]), Is.LessThan(.01f));
                f.Choose(repeat % 2 == 0 ? 2 : 1); yield return null; Canvas.ForceUpdateCanvases();
                f.AssertSourceRects();
                for (int i = 0; i < 4; i++) Assert.That(Vector2.Distance(seats[i].anchoredPosition, origins[i]), Is.LessThan(.01f));
            }
            Assert.That(f.Saves, Is.EqualTo(3), "Only the actual swaps save a squad; recalibration must not submit writes.");
        }

        /// <summary>打开副本配队并切队，核对隐藏名册首次展开前后的排序、克隆和头像读取次数。无参数。</summary>
        /// <returns>IEnumerator，等待页面打开、切队和尺寸变化后的布局帧。</returns>
        [UnityTest, Timeout(20000)]
        public IEnumerator HiddenReadyRosterBuildsOnlyOnFirstReveal()
        {
            using var f = new ReadyFixture { ExtraHeroes = 508 };
            string[] shown = null;
            f.Rendering.ShowTeam = ids => shown = ids;
            var open = f.Open();
            while (!open.IsCompleted) yield return null;
            open.GetAwaiter().GetResult();
            var content = f.Shared.Require<ScrollRect>("list").content;
            var toggle = f.Page.Require<GameButton>("rosterToggle");
            f.Resize(new Vector2(2560, 1080));
            f.Choose(2);
            yield return null;
            Canvas.ForceUpdateCanvases();
            Assert.That(shown[0], Is.EqualTo("d"));
            int hiddenCards = content.Cast<Transform>().Count(row => row.name.StartsWith("RosterCard", StringComparison.Ordinal));
            Debug.Log($"ASTRAL_HIDDEN_ROSTER heroes={4 + f.ExtraHeroes} filters={f.FilterBinds} passes={f.FilterPasses} cards={hiddenCards} portraits={f.PortraitRequests}");
            Assert.That(f.FilterBinds, Is.Zero, "收起时无需创建筛选和排序工具。");
            Assert.That(f.FilterPasses, Is.Zero);
            Assert.That(hiddenCards, Is.Zero);
            Assert.That(f.PortraitRequests, Is.Zero);

            toggle.onClick.Invoke();
            yield return null;
            Canvas.ForceUpdateCanvases();
            int portraits = f.PortraitRequests;
            Assert.That(portraits, Is.InRange(1, 30), "首次展开只绑定视口附近的卡片。");
            Assert.That(f.FilterPasses, Is.EqualTo(1));
            toggle.onClick.Invoke();
            f.Choose(1);
            yield return null;
            toggle.onClick.Invoke();
            yield return null;
            Assert.That(shown[0], Is.EqualTo("a"));
            Assert.That(f.FilterBinds, Is.EqualTo(1));
            Assert.That(f.FilterPasses, Is.EqualTo(1));
            Assert.That(f.PortraitRequests, Is.EqualTo(portraits), "重复展开应复用已有头像。");
        }

        [UnityTest, Timeout(20000)]
        public IEnumerator RepeatedReadySquadsOnlyRefreshChangedControls()
        {
            using var f = new ReadyFixture();
            string[] shown = null;
            f.Rendering.ShowTeam = ids => shown = ids;
            var open = f.Open(); while (!open.IsCompleted) yield return null; open.GetAwaiter().GetResult();
            var first = f.Choice(1); var second = f.Choice(2);
            second.onClick.Invoke(); first.onClick.Invoke();
            yield return null;
            using var sample = new SquadSwitchSample();
            for (int i = 0; i < 16; ++i)
            {
                var button = i % 2 == 0 ? second : first;
                sample.Measure(button.onClick.Invoke);
                Assert.That(shown[0], Is.EqualTo(i % 2 == 0 ? "d" : "a"));
                yield return null;
            }
            sample.Report("controls");
            Assert.That(f.Saves, Is.Zero);
            sample.AssertAllocationBudget(160);
        }

        [UnityTest, Timeout(20000)]
        public IEnumerator SelectionPrefetchStartsWhileAcknowledgementIsPending()
        {
            using var f = new ReadyFixture();
            string[] shown = null, prepared = null;
            f.Rendering.ShowTeam = ids => shown = ids;
            bool cancelled = false;
            f.Rendering.PreloadTeam = ids => prepared = ids;
            f.Rendering.CancelPreload = () => cancelled = true;
            var open = f.Open(); while (!open.IsCompleted) yield return null; open.GetAwaiter().GetResult();
            f.SelectGate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Choose(2);
            CollectionAssert.AreEqual(new[] { "d", "c", "b", "a" }, prepared);
            CollectionAssert.AreEqual(new[] { "a", "b", "c", "d" }, shown);
            f.SelectGate.SetException(new IOException("Team selection rejected."));
            while (!cancelled) yield return null;
            CollectionAssert.AreEqual(new[] { "a", "b", "c", "d" }, shown);
            f.SelectGate = null;
            f.Choose(2);
            while (shown[0] != "d") yield return null;
            CollectionAssert.AreEqual(new[] { "d", "c", "b", "a" }, shown);
        }

        // 无入参。返回 IEnumerator，服务器尚未确认切队时仍要接受最后一次选择。
        [UnityTest,Timeout(10000)]
        public IEnumerator RapidSquadTapsPreserveLastRequest()
        {
            using var f=new ReadyFixture();
            string[] shown=null;
            f.Rendering.ShowTeam=ids=>shown=ids;
            var open=f.Open();while(!open.IsCompleted)yield return null;
            open.GetAwaiter().GetResult();
            f.SelectGate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Choose(2);f.Choose(1);
            f.SelectGate.SetResult(true);
            for(int i=0;i<8;i++)yield return null;
            Assert.AreEqual("a",shown[0]);
            Assert.AreEqual(1,f.ServerSquad);
            f.SelectGate=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            f.Choose(2);f.Choose(1);f.Choose(2);
            f.SelectGate.SetResult(true);
            for(int i=0;i<8;i++)yield return null;
            Assert.AreEqual("d",shown[0]);
            Assert.AreEqual(2,f.ServerSquad);
        }

        // 无参数。返回 IEnumerator，验证空闲时只为下一组不同成员做低优先级准备，第三队无需再次等待完整解析。
        [UnityTest, Timeout(15000)]
        public IEnumerator IdlePreviewIncludesTheNextDistinctSquad()
        {
            using var f=new ReadyFixture{ExtraHeroes=4};
            var decoded=new List<string>();
            var open=f.Open((ui,heroes,scope)=>
            {
                var rendering=f.Rendering;
                rendering.OwnsSeatVisibility=true;
                rendering.PreloadTeam=ids=>{};
                rendering.WarmSources=ids=>{decoded.AddRange(ids);return Task.CompletedTask;};
                return Task.FromResult(rendering);
            });
            while(!open.IsCompleted)yield return null;
            open.GetAwaiter().GetResult();
            for(int i=0;i<4;i++)
            {
                var output=f.Shared.Require<RawImage>("allyModel"+i);
                output.texture=Texture2D.whiteTexture;output.enabled=true;
            }
            yield return new WaitForSecondsRealtime(.55f);
            CollectionAssert.AreEquivalent(new[]{"reserve0","reserve1","reserve2","reserve3"},decoded);
        }

        internal sealed class ReadyFixture : IDisposable
        {
            readonly GameObject host = new GameObject("ReadyFit", typeof(RectTransform), typeof(Canvas));
            readonly BindingScope scope = new BindingScope(default);
            readonly DungeonSquadsDto squads = new DungeonSquadsDto { selectedSquad = 1, squads = new[] {
                new DungeonSquadDto { number = 1, name = "One", heroInstanceIds = new[] { "a", "b", "c", "d" } },
                new DungeonSquadDto { number = 2, name = "Two", heroInstanceIds = new[] { "d", "c", "b", "a" } }
            } };
            internal BindingMap Shared, Page;
            internal int ServerSquad=>squads.selectedSquad;
            internal int Saves;
            internal readonly FormationRendering Rendering = new FormationRendering();
            internal TaskCompletionSource<bool> SelectGate;
            internal int ExtraHeroes, FilterBinds, FilterPasses, PortraitRequests;

            /// <summary>搭建真实副本准备页，扩展名册时记录筛选和头像的请求次数。</summary>
            /// <param name="renderModels">Func，按映射、英雄和作用域配置角色渲染，为空时使用测试提供的渲染接口。</param>
            /// <returns>Task，在页面绑定和首次布局完成后结束。</returns>
            internal async Task Open(Func<BindingMap,FormationHero[],BindingScope,Task<FormationRendering>> renderModels = null)
            {
                host.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace; Resize(new Vector2(2348, 1320));
                var registry = new UIViewRegistry(); registry.Register<DungeonReady>();
                var view = await registry.CreateAsync<DungeonReady>(new SourceAssets(), host.transform, scope);
                Page = view.Root.GetComponent<BindingMap>();
                Shared = Page.Require<BindingMap>("formation");
                var stage = new DungeonStageDto { id = "fit", typeId = "gold", displayName = "Fit", energyCost = 4, unlocked = true, battleAvailable = true, unlockRank = 1 };
                var ids = new[] { "a", "b", "c", "d" };
                if(renderModels != null)
                {
                    squads.squads[1].heroInstanceIds = new[] { "e", "f", "g", "h" };
                    ids = ids.Concat(squads.squads[1].heroInstanceIds).ToArray();
                    if(ExtraHeroes==4)
                        squads.squads=squads.squads.Append(new DungeonSquadDto{number=3,name="Three",
                            heroInstanceIds=new[]{"reserve0","reserve1","reserve2","reserve3"}}).ToArray();
                }
                if (ExtraHeroes > 0)
                    ids = ids.Concat(Enumerable.Range(0, ExtraHeroes).Select(i => "reserve" + i)).ToArray();
                var heroes = ids.Select((id, i) => new DungeonHeroDto { instanceId = id, templateId = "c100" + (i + 1), name = id, level = 1, stars = 3, elementId = "fire" }).ToArray();
                var services = new DungeonUiServices
                {
                    Art = Assets.LoadAssetAtPath<DungeonUiArt>("Assets/Game/Modules/Dungeons/Res/DungeonArt.asset"),
                    ReadHeroes = _ => Task.FromResult(heroes), ReadSquads = _ => Task.FromResult(squads),
                    ReadPage = _ => Task.FromResult(new DungeonPageDto { rank = 20, energy = 100, stages = new[] { stage } }),
                    ReadEnemies = (_, __) => Task.FromResult(Array.Empty<DungeonEnemyDto>()),
                    CreateFormationRendering = renderModels ?? ((_, __, ___) => Task.FromResult(Rendering)),
                    SaveSquad = (row, _) => { Saves++; squads.squads[row.number - 1] = row; return Task.FromResult(squads); },
                    SelectSquad = async (number, _) => { if (SelectGate != null) await SelectGate.Task; squads.selectedSquad = number; return squads; },
                    Start = (_, __, ___) => Task.CompletedTask
                };
                if (ExtraHeroes > 0)
                {
                    services.BindFormationFilter = (_, __, ___, ____) =>
                    {
                        ++FilterBinds;
                        return new FormationFilter { Apply = rows => { ++FilterPasses; return rows; } };
                    };
                    services.BindFormationPortrait = (_, __, ___) => { ++PortraitRequests; return Task.CompletedTask; };
                }
                Assert.That(services.Art, Is.Not.Null);
                await new DungeonReadyBinder(view, new ReadyCopy(), services, () => Task.CompletedTask).OpenAsync(scope, stage);
                Canvas.ForceUpdateCanvases();
            }
            internal void Resize(Vector2 size) => ((RectTransform)host.transform).sizeDelta = size;
            internal void Click(string key) => Shared.Require<GameButton>(key).onClick.Invoke();
            internal GameButton Choice(int number) => Shared.Require<ScrollRect>("squads").content.Cast<Transform>()
                .Single(row => row.gameObject.activeSelf && row.name == "Squad" + number).GetComponent<BindingMap>().Require<GameButton>("choose");
            internal void Choose(int number) => Choice(number).onClick.Invoke();
            internal void AssertSourceRects()
            {
                float[] x = { 545, 401, 376, 232 }, y = { 389, 294, 473, 376 };
                for (int i = 0; i < 4; i++)
                {
                    var pad = (RectTransform)Shared.Require<GameButton>("position" + i).transform.parent;
                    var source = new Vector2((91.77f + .9f * .98f * x[i] - 640) * 1.5f, (-62.41f + .9f * .98f * y[i] - 360) * 1.5f - 3.75f);
                    Assert.That(Vector2.Distance(pad.anchoredPosition, source), Is.LessThan(.01f), "The actual bound PvE floor must follow the original authored matrix plus the separately documented Y calibration.");
                    Assert.That(Vector2.Distance(pad.sizeDelta, new Vector2(258, 122) * (.9f * .98f * 1.5f)), Is.LessThan(.01f));
                    Assert.That(pad.anchorMin, Is.EqualTo(Vector2.one * .5f)); Assert.That(pad.anchorMax, Is.EqualTo(Vector2.one * .5f));
                }
                var scroll = Shared.Require<ScrollRect>("squads"); var nav = (RectTransform)scroll.transform.parent;
                Assert.That(nav.rect.width, Is.EqualTo(225).Within(.01f));
                var area = (RectTransform)Shared.transform;
                var corners = new Vector3[4]; nav.GetWorldCorners(corners);
                Assert.That(area.rect.yMax - area.InverseTransformPoint(corners[1]).y, Is.EqualTo(108).Within(.01f));
                Assert.That(((RectTransform)scroll.transform).rect.width, Is.EqualTo(225).Within(.01f));
            }
            public void Dispose() { scope.Dispose(); Object.DestroyImmediate(host); }
        }

        sealed class ReadyCopy : ILocaleService
        {
            readonly Dictionary<string, string> labels = new Dictionary<string, string>();
            internal ReadyCopy()
            {
                foreach (string path in new[] { "Assets/Game/Modules/Arena/Configs/ArenaZhHans.json", "Assets/Game/Modules/Dungeons/Configs/Labels.json" })
                    foreach (var row in Newtonsoft.Json.Linq.JObject.Parse(Assets.LoadAssetAtPath<TextAsset>(path).text)["rows"])
                        labels[(string)row["key"]] = (string)row["text"];
            }
            public string TextLocale => "zh-CN"; public string VoiceLocale => "ja-JP";
            public event Action TextChanged { add { } remove { } }
            public void SelectText(string value) { } public void SelectVoice(string value) { }
            public string Resolve(string key) => string.IsNullOrEmpty(key) ? "" : labels.TryGetValue(key, out var value) ? value : throw new KeyNotFoundException(key);
        }
    }
}
#endif
