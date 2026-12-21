#if UNITY_EDITOR
using AssetDatabase = global::AstralOath.Editor.NameAssetDb;
using File = global::AstralOath.Editor.NameFiles;
using Directory = global::AstralOath.Editor.NameDirs;
#else
using File = global::System.IO.File;
using Directory = global::System.IO.Directory;
#endif
#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class ArenaCommandPlaybackTests
    {
        private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        [UnityTest]
        public IEnumerator LocalTurnSubmitsWithoutDeadlineAndOnlyAcceptedEventsStartTheSkill()
        {
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json").text);
            var match = BattlePreviewFactory.Create("command-fixture", 7723, catalog,
                Enumerable.Repeat("c1001", 4).ToArray(), BattleScenePreviewTests.SlowEnemyIds(), duel: true);
            var opening = match.Snapshot;
            var actor = opening.GetUnit(opening.CurrentActorId);
            var ai = new BattleAiPolicy(catalog);
            bool hostSeat = actor.Slot.Side == BattleSide.Ally;
            var skill = actor.Form.SkillIds[0];
            var automaticTarget = ai.ChooseTarget(opening, skill).TargetId;
            var target = opening.Units.First(unit => unit.InstanceId != automaticTarget &&
                ai.IsTargetForSkill(opening, skill, unit.InstanceId, false)).InstanceId;
            var transport = new Replies();
            var sessionType = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession", true);
            using var session = (IDisposable)Activator.CreateInstance(sessionType, Members, null,
                new object[] { new Uri("http://localhost"), "fixture-room", opening.BattleId, "fixture-hash", "fixture", hostSeat,
                    Enum.Parse(sessionType.GetProperty("Mode", Members).PropertyType, "MockArena"), null }, null);
            var http = sessionType.GetField("http", Members);
            ((IDisposable)http.GetValue(session)).Dispose();
            http.SetValue(session, new HttpClient(transport));
            sessionType.GetField("heroes", Members).SetValue(session, catalog.heroes.ToDictionary(row => row.id));
            var wire = Wire(opening, match.OpeningEvents, null);
            var actingUnit = wire["snapshot"]["units"].Single(unit => (string)unit["instanceId"] == actor.InstanceId);
            var coolingSkill = actor.Form.SkillIds[2];
            actingUnit["cooldowns"][coolingSkill] = 2;
            var update = Call(session, "Read", wire, true, 0UL);
            sessionType.GetProperty("Snapshot", Members).SetValue(session, Field(update, "Snapshot"));
            Call(session, "ApplyClock", update);
            // This test drives the command response precisely. The independent time-based
            // ready/poll loop is covered by the clock and server integration fixtures.
            sessionType.GetField("nextPoll", Members).SetValue(session, float.MaxValue);
            Assert.That(((BattleTurnClockView)Property(session, "Clock")).DeadlineUnixMilliseconds, Is.Null);
            var scene = BattleScenePreviewTests.LoadPlayerOpeningScene("c1001");
            try
            {
                yield return null;
                var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
                var assets = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
                Call(host, "PrepareOnline", session, assets, catalog);
                Call(host, "FinishOnlineEntry");
                var simulation = Field(host, "simulation");
                var hud = (BindingMap)Field(host, "hud");
                var skills = hud.transform.Find(global::AstralOath.Client.Core.NodeLabel.Path("Skills")).gameObject;
                var soul = hud.Require<GameButton>("soulBurn");
                var first = hud.Require<GameButton>("skill1");
                Assert.That(first.interactable && skills.activeInHierarchy && soul.gameObject.activeInHierarchy);
                var cooling = hud.Require<GameButton>("skill3");
                Assert.That(cooling.interactable, Is.False);
                var selected = simulation.GetType().GetField("selected", Members);
                var before = selected.GetValue(simulation);
                Call(simulation, "ChooseSkill", 2);
                Assert.That(selected.GetValue(simulation), Is.EqualTo(before));
                // A target click can arrive after the previously selected skill enters cooldown.
                selected.SetValue(simulation, 2);
                Assert.That(Call(simulation, "ChooseTarget", target), Is.EqualTo(false));
                Assert.That(transport.Command, Is.Null);
                first.onClick.Invoke();
                Assert.That(Call(simulation, "ChooseTarget", target), Is.EqualTo(true));
                Assert.That(transport.Command["skillId"].Value<string>(), Is.EqualTo(skill));
                Assert.That(transport.Command["targetId"].Value<string>(), Is.EqualTo(target));
                Assert.That(skills.activeSelf || soul.gameObject.activeSelf, Is.False, "Both input groups must hide synchronously.");
                Assert.That(Field(simulation, "presentedSkillId"), Is.Null);
                Assert.That(Call(simulation, "ChooseTarget", target), Is.EqualTo(false));
                transport.Respond(HttpStatusCode.OK, Wire(opening, Array.Empty<BattleFlowEvent>(), BattleCommandStatus.SkillOnCooldown));
                yield return WaitUntil(() => first.interactable && skills.activeInHierarchy);
                Assert.That(soul.gameObject.activeInHierarchy);
                Assert.That(Field(simulation, "presentedSkillId"), Is.Null, "A rejected command must not start a presentation.");
                Assert.That(((GameText)Field(simulation, "banner")).text, Does.Contain("冷却"));
                first.onClick.Invoke();
                Assert.That(Call(simulation, "ChooseTarget", target), Is.EqualTo(true));
                var command = transport.Command.ToObject<BattleSkillCommand>();
                var confirmed = match.Submit(command);
                Assert.That(confirmed.Status, Is.EqualTo(BattleCommandStatus.Accepted));
                transport.Respond(HttpStatusCode.OK, Wire(confirmed.Snapshot, confirmed.Events, confirmed.Status));
                yield return WaitUntil(() => (string)Field(simulation, "presentedSkillId") == skill);
                Assert.That(skills.activeSelf || soul.gameObject.activeSelf, Is.False);
                // A new 401 on a read is a terminal session, unlike an authoritative game-rule rejection.
                sessionType.GetField("nextPoll", Members).SetValue(session, 0f);
                Call(session, "Tick", true, false);
                transport.Respond(HttpStatusCode.Unauthorized, null);
                yield return WaitUntil(() => { Call(session, "Tick", false, false); return (bool)Property(session, "Terminated"); });
                Assert.That(Property(session, "CanSubmit"), Is.EqualTo(false));
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
        }

        [UnityTest]
        public IEnumerator TowerPlaysAuthoritativeOpeningActionAfterArrival()
        {
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(asset.text);
            var match = BattlePreviewFactory.Create("tower-opening", 7723, catalog, BattleScenePreviewTests.SlowEnemyIds(),
                Enumerable.Repeat("c1001", 4).ToArray(), duel: true);
            var before = match.Snapshot;
            var actor = before.GetUnit(before.CurrentActorId);
            Assert.That(actor.Slot.Side, Is.EqualTo(BattleSide.Enemy));
            string skill = actor.Form.SkillIds[0];
            var target = new BattleAiPolicy(catalog).ChooseTarget(before, skill).TargetId;
            var command = new BattleSkillCommand(before.BattleId, before.RulesVersion, 1, "tower-npc-1", actor.InstanceId, skill, target);
            var result = match.Submit(command);
            Assert.That(result.Status, Is.EqualTo(BattleCommandStatus.Accepted));
            var wire = Wire(result.Snapshot, match.OpeningEvents.Concat(result.Events), null);
            wire.Remove("clock");
            wire["openingSnapshot"] = Wire(before, match.OpeningEvents, null)["snapshot"];
            var sessionType = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession", true);
            using var sha = System.Security.Cryptography.SHA256.Create();
            var digest = BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(asset.text.TrimStart('\ufeff').Replace("\r\n", "\n")))).Replace("-", "");
            using var session = (IDisposable)Activator.CreateInstance(sessionType, Members, null, new object[] {
                new Uri("http://localhost"), "tower-opening", before.BattleId, "fixture-hash", "fixture", true,
                Enum.Parse(sessionType.GetProperty("Mode", Members).PropertyType, "Tower"), digest }, null);
            Call(session, "Open", asset, catalog, (wire, 0d, 0d));
            Assert.That(((BattleSnapshot)Property(session, "Snapshot")).LastEventSequence, Is.EqualTo(before.LastEventSequence),
                "Arrival must start before the enemy acts.");
            sessionType.GetField("nextPoll", Members).SetValue(session, float.MaxValue);
            var scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
            try
            {
                yield return null;
                var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
                var assets = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
                Call(host, "PrepareOnline", session, assets, catalog);
                var simulation = Field(host, "simulation");
                Assert.That(Field(simulation, "presentedSkillId"), Is.Null);
                Call(host, "FinishOnlineEntry");
                yield return WaitUntil(() => (string)Field(simulation, "presentedSkillId") == skill);
                Assert.That(host.SimulationSnapshot.LastEventSequence, Is.EqualTo(result.Snapshot.LastEventSequence));
                Assert.That(Call(session, "Tick", false, false), Is.Null, "Opening actions are delivered once.");
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
        }

        [UnityTest]
        public IEnumerator TowerKeepsSparseSlotsAndShowsArenaResultsForVictoryAndDefeat()
            => CheckTowerResults(false);

        [UnityTest]
        public IEnumerator TowerOpeningDefeatKeepsFrozenRosterAndOpensResultStatisticsWithoutACommand()
            => CheckTowerResults(true);

        private static IEnumerator CheckTowerResults(bool openingDefeat)
        {
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(AssetDatabase.LoadAssetAtPath<TextAsset>(
                "Assets/Game/Modules/BattleScene/Configs/battle-catalog.json").text);
            var assets = AssetDatabase.LoadAssetAtPath<BattleOnlineTransitionAssets>(
                "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            var match = BattlePreviewFactory.Create("tower-fixture", 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, BattleScenePreviewTests.SlowEnemyIds(), duel: true);
            var sessionType = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession", true);
            var outcomes = openingDefeat ? new[] { BattleOutcome.EnemyVictory } : new[] { BattleOutcome.AllyVictory, BattleOutcome.EnemyVictory };
            foreach (var outcome in outcomes)
            {
                using var session = (IDisposable)Activator.CreateInstance(sessionType, Members, null,
                    new object[] { new Uri("http://localhost"), "tower-fixture", match.Snapshot.BattleId,
                        "fixture-hash", "fixture", true, Enum.Parse(sessionType.GetProperty("Mode", Members).PropertyType, "Tower"), "fixture-hash" }, null);
                sessionType.GetField("heroes", Members).SetValue(session, catalog.heroes.ToDictionary(row => row.id));
                sessionType.GetField("nextPoll", Members).SetValue(session, float.MaxValue);
                var wire = Wire(match.Snapshot, match.OpeningEvents, null);
                var state = wire["snapshot"];
                foreach (var unit in state["units"].Where(unit =>
                    (int)unit["slot"]["side"] == (int)BattleSide.Ally ? (int)unit["slot"]["position"] == 2 :
                    (int)unit["slot"]["position"] != 4).ToArray()) unit.Remove();
                wire.Remove("clock");
                state["currentActorId"] = (string)state["units"].First()["instanceId"];
                if (openingDefeat)
                {
                    state["outcome"] = (int)BattleOutcome.EnemyVictory;
                    state["currentActorId"] = null;
                    foreach (var ally in state["units"].Where(unit => (int)unit["slot"]["side"] == (int)BattleSide.Ally))
                        ally["currentHealth"] = 0;
                }
                var snapshot = sessionType.GetProperty("Snapshot", Members);
                snapshot.SetValue(session, Field(Call(session, "Read", wire, true, 0UL), "Snapshot"));
                var scene = BattleScenePreviewTests.LoadPlayerOpeningScene();
                AsyncOperation unload;
                try
                {
                    yield return null;
                    var roots = scene.GetRootGameObjects();
                    var host = roots.Select(root => root.GetComponent<BattleHudPreview>()).Single(item => item);
                    var defenders = ((BattleSnapshot)snapshot.GetValue(session)).Units.Where(u => u.Slot.Side == BattleSide.Enemy);
                    sessionType.GetProperty("Players", Members).SetValue(session, new BattleOnlinePlayers(
                        "竞技场测试", "第 1 关", "c1001", defenders.First().DefinitionId));
                    var roster = (Task)Call(host, "ConfigureOnlineRosterAsync", snapshot.GetValue(session), CancellationToken.None);
                    while (!roster.IsCompleted) yield return null;
                    roster.GetAwaiter().GetResult();
                    Call(host, "PrepareOnline", session, assets, catalog);
                    Call(host, "FinishOnlineEntry");
                    Assert.That(host.GetComponentsInChildren<GameText>().Single(t=>t.name==global::AstralOath.Client.Core.NodeLabel.Format("Local Player Name")).text,Is.EqualTo("竞技场测试"));
                    Assert.That(host.GetComponentsInChildren<GameText>().Single(t=>t.name==global::AstralOath.Client.Core.NodeLabel.Format("Opponent Player Name")).text,Is.EqualTo("第 1 关"));
                    var images = host.GetComponentsInChildren<UnityEngine.UI.Image>();
                    string AvatarKey(string side) => SourceAssetKey.Of(images.Single(image =>
                        image.name == global::AstralOath.Client.Core.NodeLabel.Format(side + " Player Avatar")).sprite);
                    Assert.That(AvatarKey("Local"), Is.EqualTo("c1001_s"));
                    Assert.That(AvatarKey("Opponent"), Is.EqualTo(defenders.First().DefinitionId + "_s"));
                    var units = roots.Single(root => root.name == global::AstralOath.Client.Core.NodeLabel.Format("Units")).transform;
                    foreach (var side in new[] { BattleSide.Ally, BattleSide.Enemy })
                    {
                        var team = units.Find(global::AstralOath.Client.Core.NodeLabel.Path(side == BattleSide.Ally ? "Allies" : "Enemies"));
                        for (int i = 0; i < 4; ++i)
                        {
                            var expected = ((BattleSnapshot)snapshot.GetValue(session)).Units.SingleOrDefault(unit =>
                                unit.Slot.Side == side && unit.Slot.Position == i + 1);
                            var slot = team.GetChild(i);
                            Assert.That(slot.gameObject.activeSelf, Is.EqualTo(expected?.IsAlive == true));
                            if (expected != null)
                                Assert.That(Property(slot.GetComponentInChildren<BattlePreviewActor>(true), "HeroId"), Is.EqualTo(expected.DefinitionId));
                        }
                    }
                    if (openingDefeat)
                    {
                        Assert.That(host.SimulationSnapshot.LastCommandSequence, Is.Zero);
                        Assert.That(host.SimulationSnapshot.CurrentActorId, Is.Null);
                    }
                    else
                    {
                        state["outcome"] = (int)outcome;
                        snapshot.SetValue(session, Field(Call(session, "Read", wire, true, 0UL), "Snapshot"));
                    }
                    var simulation = Field(host, "simulation");
                    using var recorder = ResultAudioCapture.StartIfRequested(outcome);
                    Call(simulation, "Tick", 0f);
                    Call(simulation, "Tick", 0f);
                    var result = host.GetComponentsInChildren<BindingMap>().Single(map => map.name == global::AstralOath.Client.Core.NodeLabel.Format("BattleResult"));
                    Assert.That(global::AstralOath.Client.Common.SourceAssetKey.Of(result.GetComponent<AudioSource>().clip),
                        Is.EqualTo(outcome == BattleOutcome.AllyVictory ? "ResultVictory" : "ResultDefeat"));
                    if (recorder != null)
                        yield return recorder.Capture(result.GetComponent<AudioSource>().clip.length);
                    var panel = Field(simulation, "resultPanel");
                    Call(panel, "Tick", 2f);
                    var captureName = openingDefeat ? "TowerOpeningDefeat" : "Tower" + outcome;
                    yield return BattleActionFeedbackVisualTests.CaptureScene(scene, captureName,
                        Environment.GetEnvironmentVariable("ASTRAL_RESULT_CAPTURE_DIR"));
                    Assert.That(result.Require<GameObject>("hero2").activeSelf);
                    Assert.That(result.Require<GameObject>("hero3").activeSelf, Is.False);
                    result.Require<GameButton>("details").onClick.Invoke();
                    Assert.That(result.Require<GameObject>("statistics").activeSelf);
                    if (openingDefeat)
                        yield return BattleActionFeedbackVisualTests.CaptureScene(scene, captureName + "Statistics",
                            Environment.GetEnvironmentVariable("ASTRAL_RESULT_CAPTURE_DIR"));
                    // Leaving after a natural cue ending must also work in regular runs
                    // that do not capture the complete soundtrack.
                    foreach (var playing in UiAudioLifetimeTests.Playing(result.GetComponent<AudioSource>().clip))
                        playing.Stop();
                    yield return null;
                    yield return null;
                }
                finally { unload = SceneManager.UnloadSceneAsync(scene); }
                yield return unload;
            }
        }

        // Optional QA artifact from Unity's main mixer, including the AudioSource's
        // gain and listener. Importing or copying the assigned clip cannot test that path.
        private sealed class ResultAudioCapture : IDisposable
        {
            private readonly string path;
            private readonly int previousFrameRate;
            private readonly int sampleRate;

            private ResultAudioCapture(string folder, BattleOutcome outcome)
            {
                Directory.CreateDirectory(folder);
                path = Path.Combine(folder, "Tower" + outcome + ".wav");
                sampleRate = AudioSettings.outputSampleRate;
                Assert.That(AudioSettings.speakerMode, Is.EqualTo(AudioSpeakerMode.Stereo));
                previousFrameRate = Time.captureFramerate;
                Assert.That(AudioRenderer.Start(), Is.True, "Unity main mixer capture must be available.");
                Time.captureFramerate = 30;
            }

            internal static ResultAudioCapture StartIfRequested(BattleOutcome outcome)
            {
                string folder = Environment.GetEnvironmentVariable("ASTRAL_RESULT_AUDIO_CAPTURE_DIR");
                return string.IsNullOrWhiteSpace(folder) ? null : new ResultAudioCapture(folder, outcome);
            }

            internal IEnumerator Capture(float seconds)
            {
                const short channels = 2;
                int frames = Mathf.CeilToInt((seconds + .3f) * sampleRate);
                using var stream = File.Create(path);
                using var wav = new BinaryWriter(stream);
                wav.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                wav.Write(36 + frames * channels * sizeof(short));
                wav.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                wav.Write(16);
                wav.Write((short)1);
                wav.Write(channels);
                wav.Write(sampleRate);
                wav.Write(sampleRate * channels * sizeof(short));
                wav.Write((short)(channels * sizeof(short)));
                wav.Write((short)16);
                wav.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                wav.Write(frames * channels * sizeof(short));
                float peak = 0f;
                int written = 0;
                for (int step = 0; written < frames && step < (seconds + 2f) * 30; ++step)
                {
                    yield return null;
                    int count = AudioRenderer.GetSampleCountForCaptureFrame();
                    if (count == 0) continue;
                    using var buffer = new Unity.Collections.NativeArray<float>(count * channels, Unity.Collections.Allocator.Temp);
                    Assert.That(AudioRenderer.Render(buffer), Is.True);
                    int take = Math.Min(count, frames - written);
                    for (int i = 0; i < take * channels; i++)
                    {
                        float sample = buffer[i];
                        peak = Mathf.Max(peak, Mathf.Abs(sample));
                        wav.Write((short)Mathf.RoundToInt(Mathf.Clamp(sample, -1f, 1f) * short.MaxValue));
                    }
                    written += take;
                }
                Assert.That(written, Is.EqualTo(frames), "A complete recorded WAV is required.");
                Assert.That(peak, Is.GreaterThan(.001f), "The scene's main mixer must be audible.");
            }

            public void Dispose()
            {
                AudioRenderer.Stop();
                Time.captureFramerate = previousFrameRate;
            }
        }

        private static JObject Wire(BattleSnapshot state, System.Collections.Generic.IEnumerable<BattleFlowEvent> events, BattleCommandStatus? status)
        {
            var clock = new BattleTurnClockView { ActorId = state.CurrentActorId, CommandSequence = state.LastCommandSequence,
                EventSequence = state.LastEventSequence, DecisionSeconds = 15, ServerNowUnixMilliseconds = 100000,
                DeadlineUnixMilliseconds = null };
            return JObject.FromObject(new { ContentHash = "fixture-hash", Snapshot = state, Events = events, Status = status, Clock = clock },
                JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver() }));
        }

        private sealed class Replies : HttpMessageHandler
        {
            private TaskCompletionSource<HttpResponseMessage> pending;
            internal JObject Command { get; private set; }
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                Assert.That(pending, Is.Null, "The same turn cannot issue overlapping fixture commands.");
                if (request.RequestUri.AbsolutePath.EndsWith("/commands", StringComparison.Ordinal))
                    Command = JObject.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
                pending = new TaskCompletionSource<HttpResponseMessage>();
                return pending.Task;
            }
            internal void Respond(HttpStatusCode status, JObject payload)
            {
                var next = pending;
                pending = null;
                Assert.That(next, Is.Not.Null);
                next.SetResult(new HttpResponseMessage(status) { Content = new StringContent(payload?.ToString() ?? string.Empty) });
            }
        }

        private static IEnumerator WaitUntil(Func<bool> condition)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + 10;
            while (!condition() && Time.realtimeSinceStartupAsDouble < deadline) yield return null;
            Assert.That(condition(), Is.True, "The expected session/HUD transition did not complete.");
        }
        private static object Field(object owner, string name) => owner.GetType().GetField(name, Members).GetValue(owner);
        private static object Property(object owner, string name) => owner.GetType().GetProperty(name, Members).GetValue(owner);
        private static object Call(object owner, string method, params object[] args) =>
            owner.GetType().GetMethod(method, Members).Invoke(owner, args);
    }
}
#endif
