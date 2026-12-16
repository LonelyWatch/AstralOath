#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class BattleTurnHandoffPerformanceTests
    {
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
        private Scene scene;

        [UnityTest]
        public IEnumerator MeasureRenderedFramesAroundAcceptedTurnHandoffs()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var map = host.GetComponentInChildren<BindingMap>();
            var simulation = typeof(BattleHudPreview).GetField("simulation", Instance).GetValue(host);
            Assert.That(simulation, Is.Not.Null);
            var canAct = simulation.GetType().GetProperty("CanAct", Instance);
            var busy = simulation.GetType().GetProperty("Busy", Instance);
            var displayedActor = simulation.GetType().GetField("displayedActor", Instance);
            var refresh = Recorder.Get("Astral.Battle.Refresh");
            var frame = Recorder.Get("Astral.Battle.Frame");
            var submit = Recorder.Get("Astral.Battle.Submit");
            var gc = Recorder.Get("GC.Alloc");
            if (gc.isValid)
            {
                gc.enabled = false;
                gc.FilterToCurrentThread();
                gc.enabled = true;
            }
            if (submit.isValid) submit.enabled = true;
            frame.enabled = true;
            if (refresh.isValid) refresh.enabled = true;

            try
            {
                float deadline = Time.realtimeSinceStartup + 90f;
                int accepted = 0, observedHandoffs = 0, enemyCommands = 0;
                var intervals = new List<float>();
                var handoffs = new List<(float Frame, double Battle, double Refresh)>();
                var recent = new TurnSample[4];
                var diagnostics = new List<TurnSample>(12);
                int remaining = 0;
                int collections = GC.CollectionCount(0);
                long previousTime = Stopwatch.GetTimestamp();
                var priorActor = (BattleUnitSnapshot)displayedActor.GetValue(simulation);
                ulong lastSequence = host.SimulationSnapshot.LastCommandSequence;
                bool previouslyBusy = false;
                while (observedHandoffs < 8)
                {
                    double inputMs = 0;
                    if ((bool)canAct.GetValue(simulation) && accepted < 8)
                    {
                        var target = host.SimulationSnapshot.Units.FirstOrDefault(unit => unit.IsAlive && unit.Slot.Side == BattleSide.Enemy);
                        Assert.That(target, Is.Not.Null);
                        long inputStart = Stopwatch.GetTimestamp();
                        map.Require<GameButton>("skill1").onClick.Invoke();
                        Assert.That(host.TrySelectBattleTarget(target.InstanceId), Is.True);
                        inputMs = (Stopwatch.GetTimestamp() - inputStart) * 1000d / Stopwatch.Frequency;
                        accepted++;
                    }
                    yield return null;
                    Assert.That(Time.realtimeSinceStartup, Is.LessThan(deadline), "Eight actual turn transitions must occur.");
                    long now = Stopwatch.GetTimestamp();
                    float interval = (float)((now - previousTime) * 1000d / Stopwatch.Frequency);
                    previousTime = now;
                    intervals.Add(interval);
                    var currentActor = (BattleUnitSnapshot)displayedActor.GetValue(simulation);
                    bool isBusy = (bool)busy.GetValue(simulation);
                    bool handoff = (previouslyBusy && !isBusy) || priorActor?.InstanceId != currentActor?.InstanceId;
                    if (observedHandoffs == 0 || remaining > 0)
                    {
                        int collectionCount = GC.CollectionCount(0);
                        var sample = new TurnSample
                        {
                            Frame = Time.frameCount,
                            Actor = currentActor?.InstanceId,
                            Busy = isBusy,
                            Interval = interval,
                            Input = inputMs,
                            Loop = frame.elapsedNanoseconds,
                            LoopSamples = frame.sampleBlockCount,
                            Refresh = refresh.isValid ? refresh.elapsedNanoseconds : 0,
                            RefreshSamples = refresh.isValid ? refresh.sampleBlockCount : 0,
                            Submit = submit.isValid ? submit.elapsedNanoseconds : 0,
                            SubmitSamples = submit.isValid ? submit.sampleBlockCount : 0,
                            Allocations = gc.isValid ? gc.sampleBlockCount : -1,
                            Collections = collectionCount - collections
                        };
                        collections = collectionCount;
                        int index = intervals.Count - 1;
                        recent[index % recent.Length] = sample;
                        if (observedHandoffs == 0 && handoff)
                        {
                            for (int n = Math.Max(0, index - 3); n <= index; n++)
                                diagnostics.Add(recent[n % recent.Length]);
                            remaining = 3;
                        }
                        else if (remaining > 0 || inputMs > 0 || interval > 25f && diagnostics.Count < 5)
                        {
                            diagnostics.Add(sample);
                            if (remaining > 0) remaining--;
                        }
                    }
                    if (handoff)
                    {
                        handoffs.Add((interval, frame.elapsedNanoseconds / 1_000_000d,
                            refresh.isValid ? refresh.elapsedNanoseconds / 1_000_000d : 0d));
                        observedHandoffs++;
                    }
                    var current = host.SimulationSnapshot;
                    if (current.LastCommandSequence > lastSequence && currentActor?.Slot.Side == BattleSide.Enemy)
                        enemyCommands++;
                    lastSequence = current.LastCommandSequence;
                    previouslyBusy = isBusy;
                    priorActor = currentActor;
                }
                Assert.That(accepted, Is.GreaterThan(0));
                Assert.That(enemyCommands, Is.GreaterThan(0));
                foreach (var row in diagnostics)
                    UnityEngine.Debug.Log($"PERF TurnWindow f={row.Frame} actor={row.Actor} busy={row.Busy} " +
                        $"elapsedMs={row.Interval:F3} inputMs={row.Input:F3} " +
                        $"battleMs={row.Loop / 1e6:F3}x{row.LoopSamples} refreshMs={row.Refresh / 1e6:F3}x{row.RefreshSamples} " +
                        $"submitMs={row.Submit / 1e6:F3}x{row.SubmitSamples} gcAllocCount={row.Allocations} collections={row.Collections}");
                intervals.Sort();
                UnityEngine.Debug.Log($"PERF TurnHandoff Count={observedHandoffs} PlayerCommands={accepted} EnemyCommands={enemyCommands} " +
                    $"WholeFrames={intervals.Count} P95Ms={intervals[(int)((intervals.Count - 1) * .95f)]:F3} MaxMs={intervals.Last():F3} " +
                    $"Transitions={string.Join(";", handoffs.Select(value => $"{value.Frame:F3}/{value.Battle:F3}/{value.Refresh:F3}"))}");
            }
            finally
            {
                frame.enabled = false;
                if (refresh.isValid) refresh.enabled = false;
                if (submit.isValid) submit.enabled = false;
                if (gc.isValid)
                {
                    gc.enabled = false;
                    gc.CollectFromAllThreads();
                }
            }
        }

        private struct TurnSample
        {
            public int Frame, LoopSamples, RefreshSamples, SubmitSamples, Allocations, Collections;
            public long Loop, Refresh, Submit;
            public string Actor;
            public bool Busy;
            public double Interval, Input;
        }

        [UnityTest]
        public IEnumerator RepeatedVioletPortraitHandoffsReuseOutgoingTextAndReportMainThreadCost()
        {
            scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c2074");
            yield return null;
            yield return null;
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
            var simulation = typeof(BattleHudPreview).GetField("simulation", Instance).GetValue(host);
            var type = simulation.GetType();
            type.GetMethod("SetPaused").Invoke(simulation, new object[] { true });
            var portrait = type.GetField("activePortrait", Instance).GetValue(simulation);
            var show = (Action<BattleUnitSnapshot, bool>)type.GetMethod("ShowActorPortrait", Instance)
                .CreateDelegate(typeof(Action<BattleUnitSnapshot, bool>), simulation);
            var tick = (Action<float>)portrait.GetType().GetMethod("Tick").CreateDelegate(typeof(Action<float>), portrait);
            var violet = host.SimulationSnapshot.Units.First(unit => unit.DefinitionId == "c2074");
            var opponent = host.SimulationSnapshot.Units.First(unit => unit.Slot.Side == BattleSide.Enemy);
            var label = host.GetComponentInChildren<BindingMap>().Require<GameText>("activeName");
            show(violet, true);
            yield return null;
            Assert.That(label.text, Is.EqualTo("残影的菲奥雷托"));

            // Isolate the real portrait handoff from decision time, FMOD and skill playback.
            // GC.Alloc counts allocations on this thread, not bytes or native object sizes.
            var allocations = Recorder.Get("GC.Alloc");
            if (!allocations.isValid) Assert.Inconclusive("The GC.Alloc marker is unavailable.");
            var ids = new HashSet<int>();
            const int samples = 12;
            var costs = new double[samples];
            var counts = new int[samples];
            bool recording = allocations.enabled;
            allocations.enabled = false;
            allocations.FilterToCurrentThread();
            try
            {
                allocations.enabled = true;
                GC.KeepAlive(new byte[1024]);
                allocations.enabled = false;
                if (allocations.sampleBlockCount == 0) Assert.Inconclusive("GC.Alloc missed the positive control.");
                for (int i = 0; i < samples; i++)
                {
                    string previous = label.text;
                    var actor = i % 2 == 0 ? opponent : violet;
                    allocations.enabled = true;
                    long started = Stopwatch.GetTimestamp();
                    show(actor, false);
                    tick(.05f);
                    costs[i] = (Stopwatch.GetTimestamp() - started) * 1000d / Stopwatch.Frequency;
                    allocations.enabled = false;
                    counts[i] = allocations.sampleBlockCount;
                    yield return null;
                    var ghost = label.transform.parent.GetComponentsInChildren<TMPro.TextMeshProUGUI>()
                        .Single(item => item != label && item.text == previous);
                    ids.Add(ghost.GetInstanceID());
                    Assert.That(ghost.canvasRenderer.GetAlpha(), Is.GreaterThan(0f).And.LessThan(1f));
                    tick(.20f);
                    Assert.That(!ghost || !ghost.gameObject.activeSelf, Is.True);
                    Assert.That(label.canvasRenderer.GetAlpha(), Is.EqualTo(1f).Within(.005f));
                    yield return null;
                }
            }
            finally
            {
                allocations.enabled = false;
                allocations.CollectFromAllThreads();
                allocations.enabled = recording;
            }
            UnityEngine.Debug.Log($"PERF VioletPortrait swaps={samples} outgoingNames={ids.Count} " +
                $"Ms={string.Join(",", costs.Select(value => value.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)))} " +
                $"GC.Alloc={string.Join(",", counts)}");
            Assert.That(ids.Count, Is.EqualTo(1), "Reuse the same outgoing label across actor changes.");
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        }
    }
}
#endif
