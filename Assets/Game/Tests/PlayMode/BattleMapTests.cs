#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class BattleMapTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        const string Room = "11111111111111111111111111111111", Draft = "22222222222222222222222222222222";
        const string Archive = "33333333333333333333333333333333";
        const string TransitionPath = "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset";
        const string GardenPath = "Assets/Game/Modules/BattleScene/Res/Textures/GardenDuel.png";
        readonly List<Scene> scenes = new List<Scene>();
        readonly List<IDisposable> owners = new List<IDisposable>();
        readonly List<Object> copies = new List<Object>();
        Scene originalScene;

        [SetUp]
        public void RememberScene() => originalScene = SceneManager.GetActiveScene();

        [Test]
        public void OnlineTransitionKeepsTheOriginalArenaAndWiresTheOptionalMockGarden()
        {
            var assets = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>(TransitionPath);
            var field = MockField();
            Assert.That(assets, Is.Not.Null);
            Assert.That(field.GetValue(assets), Is.SameAs(Garden()), "Mock combat must use the pinned native-atlas Garden sprite and its explicit reference frame.");
            var arena = (Sprite)typeof(BattleOnlineTransitionAssets).GetField("arenaBackdrop", Instance).GetValue(assets);
            Assert.That(arena, Is.Not.Null);
            Assert.That(UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(arena)),
                Is.EqualTo("93cd2d9c1d56554cb3a16c6468c3b411"), "The existing Tower/Artifact castle reference must remain unchanged.");
        }

        [UnityTest]
        public IEnumerator PrepareOnlineSelectsTheActualSceneSpriteForEveryPresentationOwner()
        {
            Assert.That(BattleOnlineLaunch.IsActive, Is.False, "Never take over an existing battle.");
            var mockField = MockField();
            var source = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>(TransitionPath);
            var garden = Garden();
            Assert.That(source, Is.Not.Null);
            Assert.That(mockField.GetValue(source), Is.SameAs(garden), "The real transition resource must be wired before exercising its callers.");
            var catalogText = Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(catalogText.text);
            var match = BattlePreviewFactory.Create(Draft, 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true);
            var sessionType = Type("BattleOnlineSession");
            var rows = new JArray();
            foreach (string route in new[] { "MockArena", "Spectator", "ReplayArena", "Tower", "ArtifactTrial", "ReplayTower", "MockFallback" })
            {
                var assets = Object.Instantiate(source); copies.Add(assets);
                if (route == "MockFallback") mockField.SetValue(assets, null);
                object online;
                if (route == "Spectator")
                {
                    // A real spectator DTO owner with an in-memory GET transport. No socket or server mutation.
                    var feed = new PublicFeed { Value = Public(JObject.FromObject(match.Snapshot, Serializer())) };
                    var observed = new SpectatorSession(new SpectatorApi(new Uri("http://127.0.0.1:1"), "fixture", Archive, feed), Room, default);
                    owners.Add(observed); yield return Done(observed.ReadAsync(0, default));
                    online = sessionType.GetMethod("ForSpectator", Static).Invoke(null, new object[] { observed });
                    Assert.That(feed.Requests, Is.EqualTo(1)); Assert.That(feed.Posts, Is.Zero);
                }
                else if (route.StartsWith("Replay", StringComparison.Ordinal))
                {
                    var state = JObject.FromObject(match.Snapshot, Serializer());
                    var events = JArray.FromObject(match.OpeningEvents, Serializer());
                    var update = new JObject { ["contentHash"] = new string('b', 64), ["snapshotReset"] = false, ["snapshot"] = state, ["events"] = events };
                    var detail = new JObject { ["record"] = new JObject { ["mode"] = route == "ReplayTower" ? "tower" : "arena",
                        ["contentHash"] = new string('b', 64), ["rulesVersion"] = state["rulesVersion"].DeepClone(), ["replayVersion"] = 1, ["replayAvailable"] = true },
                        ["presentation"] = new JObject { ["archiveId"] = Archive, ["catalogHash"] = new string('c', 64) },
                        ["initial"] = state.DeepClone(), ["result"] = state.DeepClone() };
                    var tape = new JArray(new JObject { ["index"] = 0, ["decisionMilliseconds"] = 0, ["totalWaitMilliseconds"] = 0, ["update"] = update });
                    var data = BattleReplayData.Parse(detail.ToString(), tape.ToString(), Archive);
                    online = sessionType.GetMethod("ForReplay", Static).Invoke(null, new object[] { data });
                }
                else
                {
                    var mode = Enum.Parse(Type("OnlineBattleMode"), route == "MockFallback" ? "MockArena" : route);
                    online = Activator.CreateInstance(sessionType, Instance, null, new object[] {
                        new Uri("http://127.0.0.1:1"), Room, Draft, "fixture-content", "fixture", true, mode, "fixture-content" }, null);
                }
                owners.Add((IDisposable)online);
                // Presentation fixture: real shared initial state, no Fetch/Submit or decision progression.
                sessionType.GetProperty("Snapshot", Instance).SetValue(online, match.Snapshot);
                var presentation = sessionType.GetProperty("PresentationMode", Instance).GetValue(online).ToString();
                Assert.That(presentation, Is.EqualTo(route == "Tower" || route == "ReplayTower" ? "Tower" : route == "ArtifactTrial" ? "ArtifactTrial" : "MockArena"));
                var sceneTests = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("AstralOath.Client.Tests.BattleScenePreviewTests")).Single(type => type != null);
                var scene = (Scene)sceneTests.GetMethod("LoadPlayerOpeningScene", Static).Invoke(null, new object[] { null, false }); scenes.Add(scene);
                yield return Loaded(scene);
                Assert.That(SceneManager.SetActiveScene(scene), Is.True);
                var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(value => value);
                host.AutoStartBattle = false;
                yield return null;
                yield return Done((Task)Call(host, "ConfigureOnlineRosterAsync", match.Snapshot, CancellationToken.None));
                Call(host, "PrepareOnline", online, assets, catalog);
                // Keep the real entry owner paused before Begin/Finish: no battle input, skill audio or polling.
                yield return null;
                var stage = (GameObject)typeof(BattleHudPreview).GetField("stageBackground", Instance).GetValue(host);
                var renderer = stage.GetComponent<SpriteRenderer>();
                var expected = route == "MockArena" || route == "Spectator" || route == "ReplayArena" ? garden :
                    (Sprite)typeof(BattleOnlineTransitionAssets).GetField("arenaBackdrop", Instance).GetValue(assets);
                rows.Add(new JObject { ["route"] = route, ["presentationMode"] = presentation,
                    ["sprite"] = UnityEditor.AssetDatabase.GetAssetPath(renderer.sprite),
                    ["expected"] = UnityEditor.AssetDatabase.GetAssetPath(expected), ["sortingOrder"] = renderer.sortingOrder,
                    ["active"] = renderer.enabled && renderer.gameObject.activeInHierarchy, ["nativeScene"] = scene.path,
                    ["sceneHandle"] = scene.handle, ["loaded"] = scene.isLoaded });
                Save(rows);
                Assert.That(renderer.sprite, Is.SameAs(expected), route + " must select its sprite through the actual PrepareOnline/InstallOnlineBackdrop path.");
                Assert.That(renderer.enabled && stage.activeInHierarchy, Is.True);
                Assert.That(renderer.sortingOrder, Is.EqualTo(-70));
                var simulation = typeof(BattleHudPreview).GetField("simulation", Instance).GetValue(host);
                foreach (string property in new[] { "StartedSkillVoices", "StartedSkillSounds", "StartedHitSounds" })
                    Assert.That(simulation.GetType().GetProperty(property).GetValue(simulation), Is.EqualTo(0));
                if (originalScene.IsValid() && originalScene.isLoaded) SceneManager.SetActiveScene(originalScene);
                yield return SceneManager.UnloadSceneAsync(scene);
                ((IDisposable)online).Dispose(); owners.Remove((IDisposable)online);
                Object.DestroyImmediate(assets); copies.Remove(assets);
            }
            Assert.That(rows.Count, Is.EqualTo(7));
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (originalScene.IsValid() && originalScene.isLoaded) SceneManager.SetActiveScene(originalScene);
            foreach (var scene in scenes) if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            scenes.Clear();
            foreach (var owner in owners) owner.Dispose(); owners.Clear();
            foreach (var copy in copies) if (copy) Object.DestroyImmediate(copy); copies.Clear();
        }

        static FieldInfo MockField()
        {
            var field = typeof(BattleOnlineTransitionAssets).GetField("mockBackdrop", Instance);
            Assert.That(field, Is.Not.Null, "A separate optional Mock backdrop must not overwrite arenaBackdrop for Tower and ArtifactTrial.");
            Assert.That(field.FieldType, Is.EqualTo(typeof(Sprite))); return field;
        }
        static Sprite Garden()
        {
            var sprite = Assets.LoadAssetAtPath<Sprite>(GardenPath); Assert.That(sprite, Is.Not.Null);
            Assert.That(UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(sprite)), Is.EqualTo("08b5e77af902561cbc33da9ba00445b1"));
            return sprite;
        }
        static Type Type(string shortName) => typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene." + shortName, true);
        static object Call(object target, string name, params object[] args)
        {
            try { return target.GetType().GetMethod(name, Instance).Invoke(target, args); }
            catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        static JsonSerializer Serializer() => JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver() });
        static IEnumerator Loaded(Scene scene)
        {
            float end = Time.realtimeSinceStartup + 90;
            while (!scene.IsValid() || !scene.isLoaded)
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), "The actual returned BattleScene handle did not finish loading: " + scene.handle);
                yield return null;
            }
            Assert.That(Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Single(loaded => loaded.handle == scene.handle).isLoaded, Is.True);
        }
        static IEnumerator Done(Task task)
        {
            float end = Time.realtimeSinceStartup + 90;
            while (!task.IsCompleted) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), "The owned scene task did not finish."); yield return null; }
            task.GetAwaiter().GetResult();
        }
        static void Save(JArray rows)
        {
            var folder = Environment.GetEnvironmentVariable("ASTRAL_BATTLE_MAP_QA"); if (string.IsNullOrEmpty(folder)) return;
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "MapRoutes.json"), new JObject { ["fixture"] = "Actual scene/8 configured actors/PrepareOnline; initial shared snapshot only",
                ["limits"] = "No HTTP socket, input, battle progression, reward, audio playback or visual acceptance; static Garden atlas composition retains its source limitations.", ["routes"] = rows }.ToString());
        }
        static JObject Public(JObject state)
        {
            JObject Player(string id) => new JObject { ["id"] = id, ["displayName"] = id, ["avatarId"] = "c1001" };
            var host = Player("host"); var guest = Player("guest");
            return new JObject { ["protocolVersion"] = 1, ["viewerRole"] = "spectator", ["canCommand"] = false, ["canReady"] = false,
                ["roomId"] = Room, ["draftId"] = Draft, ["phase"] = "battle", ["version"] = 1, ["presentationArchiveId"] = Archive,
                ["contentHash"] = "fixture-content", ["host"] = host, ["guest"] = guest,
                ["battle"] = new JObject { ["contentHash"] = "fixture-content", ["snapshot"] = state, ["events"] = new JArray(), ["snapshotReset"] = true },
                ["draft"] = new JObject { ["id"] = Draft, ["roomId"] = Room, ["phase"] = "battle", ["version"] = 1, ["mySide"] = "spectator", ["prebanCount"] = 2,
                    ["host"] = new JObject { ["player"] = host.DeepClone(), ["prebans"] = new JArray(), ["picks"] = new JArray() },
                    ["guest"] = new JObject { ["player"] = guest.DeepClone(), ["prebans"] = new JArray(), ["picks"] = new JArray() } } };
        }
        sealed class PublicFeed : HttpMessageHandler
        {
            internal JObject Value; internal int Requests, Posts;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
            {
                token.ThrowIfCancellationRequested(); Requests++; if (request.Method != HttpMethod.Get) Posts++;
                Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Value.ToString(Formatting.None)) });
            }
        }
    }
}
#endif
