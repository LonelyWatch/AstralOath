#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using AstralOath.Client.Skeletons;
using AstralOath.Shared.Battle;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class MockHudTests
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string Room = "11111111111111111111111111111111", Draft = "22222222222222222222222222222222";
        static readonly string[] CombatGroups = { "Active Unit", "Combat Readiness", "Unit Status" };
        readonly List<Scene> scenes = new List<Scene>();
        readonly List<IDisposable> sessions = new List<IDisposable>();
        Scene originalScene;
        bool originalPause;

        [SetUp]
        public void IsolateSoundAndScene()
        {
            originalScene = SceneManager.GetActiveScene(); originalPause = AudioListener.pause;
            AudioListener.pause = true; // Native winner lifecycle is exercised, audible sound is outside this fixture.
        }

        [UnityTest]
        public IEnumerator TerminalHidesCombatHudKeepsScoreAndActorsThenDisposeAndReopenRestore()
        {
            Assert.That(BattleOnlineLaunch.IsActive, Is.False, "Never take over an active battle.");
            var catalogText = Assets.LoadAssetAtPath<TextAsset>("Assets/Game/Modules/BattleScene/Configs/battle-catalog.json");
            Assert.That(catalogText, Is.Not.Null);
            var catalog = JsonConvert.DeserializeObject<BattleCatalogData>(catalogText.text);
            var match = BattlePreviewFactory.Create(Draft, 7723, catalog,
                new[] { "c1001", "c1002", "c1008", "c1005" }, new[] { "c1003", "c1004", "c1062", "c1007" }, duel: true);
            var update = new JObject { ["contentHash"] = "fixture-content", ["catalogHash"] = Hash(catalogText.text),
                ["snapshot"] = JObject.FromObject(match.Snapshot, JsonSerializer.Create(new JsonSerializerSettings { ContractResolver = new CamelCasePropertyNamesContractResolver() })),
                ["events"] = new JArray(), ["snapshotReset"] = true, ["clock"] = new JObject {
                    ["protocolVersion"] = 1, ["commandSequence"] = match.Snapshot.LastCommandSequence,
                    ["eventSequence"] = match.Snapshot.LastEventSequence, ["actorId"] = match.Snapshot.CurrentActorId,
                    ["serverNowUnixMilliseconds"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), ["decisionSeconds"] = 15, ["deadlineUnixMilliseconds"] = null } };
            var assets = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>("Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            Assert.That(assets, Is.Not.Null);
            BattleHudPreview host = null;
            var online = NewSession(catalogText, catalog, update);
            yield return Open(online, assets, catalog, value => host = value);
            var hud = (BindingMap)Field(host, "hud");
            var groups = CombatGroups.Select(name => hud.transform.Find(NodeLabel.Path(name)).gameObject).ToArray();
            var initial = groups.Select(group => group.activeSelf).ToArray();
            Assert.That(initial, Is.All.True, "These three actual combat owners must be visible before the terminal transition.");
            var report = new JObject { ["fixture"] = "Real BattleScene/8actor ConfigureOnlineRoster/PrepareOnline/FinishOnlineEntry; local terminal snapshot",
                ["limits"] = "No HTTP request, input, settlement or reward; native winner animation may play while AudioListener is paused. No gold-line/emblem/material or visual acceptance claim.",
                ["before"] = Observe(host, groups) };

            var terminal = (JObject)update["snapshot"].DeepClone();
            terminal["outcome"] = (int)BattleOutcome.AllyVictory; terminal["currentActorId"] = "";
            // Read through the actual session's existing snapshot projection; no mutation of Shared rules or a server match.
            Set(online, "Snapshot", Call(online, "ReadSnapshot", terminal));
            yield return Until(() => Field(Field(host, "simulation"), "mockResultPanel") != null,
                "The real terminal owner did not install MockResult.");
            yield return null; yield return null; // Covers the unconditional marker LateTick after result installation.
            report["terminal"] = Observe(host, groups);
            var result = host.GetComponentsInChildren<BindingMap>(true).Single(map => map.name == NodeLabel.Format("MockResult"));
            bool resultVisible = result.gameObject.activeInHierarchy;
            var terminalVisible = groups.Select(group => group.activeInHierarchy).ToArray();
            bool scoreVisible = ScoreVisible(host), bodiesVisible = BodiesVisible(host.gameObject.scene);

            Call(host, "ClearBinding");
            var restored = groups.Select(group => group.activeSelf).ToArray();
            report["disposed"] = new JObject { ["activeSelf"] = new JArray(restored), ["initialActiveSelf"] = new JArray(initial),
                ["simulationReleased"] = Field(host, "simulation") == null, ["oldResultHiddenImmediately"] = !result.gameObject.activeInHierarchy };
            bool oldResultHidden = !result.gameObject.activeInHierarchy;
            if (originalScene.IsValid() && originalScene.isLoaded) SceneManager.SetActiveScene(originalScene);
            yield return SceneManager.UnloadSceneAsync(host.gameObject.scene);

            host = null;
            var fresh = NewSession(catalogText, catalog, update);
            yield return Open(fresh, assets, catalog, value => host = value);
            var freshHud = (BindingMap)Field(host, "hud");
            var freshGroups = CombatGroups.Select(name => freshHud.transform.Find(NodeLabel.Path(name)).gameObject).ToArray();
            report["reopened"] = Observe(host, freshGroups);
            bool[] reopened = freshGroups.Select(group => group.activeInHierarchy).ToArray();
            bool freshResultAbsent = Field(Field(host, "simulation"), "mockResultPanel") == null;
            bool freshBodiesVisible = BodiesVisible(host.gameObject.scene), freshScoreVisible = ScoreVisible(host);
            report["reopened"]["resultAbsent"] = freshResultAbsent;
            Save(report); // Preserve every lifecycle observation before the expected visibility RED.
            Assert.That(resultVisible, Is.True, "MockResult itself remains visible.");
            Assert.That(scoreVisible, Is.True, "The actual OnlinePvPHUD sibling scoreboard must stay visible.");
            Assert.That(bodiesVisible, Is.True, "Keep all eight world actor renderers visible.");
            Assert.That(restored, Is.EqualTo(initial), "Dispose must restore exact original owner active states.");
            Assert.That(oldResultHidden, Is.True, "Dispose hides the old panel immediately before deferred destruction.");
            Assert.That(reopened, Is.EqualTo(initial), "A fresh real scene must show the combat HUD again.");
            Assert.That(freshResultAbsent && freshBodiesVisible && freshScoreVisible, Is.True);
            for (int i = 0; i < CombatGroups.Length; i++)
                Assert.That(terminalVisible[i], Is.False, CombatGroups[i] + " must not remain under the winner panel.");
        }

        object NewSession(TextAsset text, BattleCatalogData catalog, JObject update)
        {
            var type = typeof(BattleHudPreview).Assembly.GetType("AstralOath.Client.BattleScene.BattleOnlineSession", true);
            var mode = type.Assembly.GetType("AstralOath.Client.BattleScene.OnlineBattleMode", true);
            var online = Activator.CreateInstance(type, Instance, null, new object[] { new Uri("http://127.0.0.1:1"), Room, Draft,
                "fixture-content", "fixture", true, Enum.Parse(mode, "MockArena"), "fixture-content" }, null);
            sessions.Add((IDisposable)online);
            Call(online, "Open", text, catalog, ((JObject)update.DeepClone(), 0d, 0d));
            Set(online, "nextPoll", float.MaxValue);
            Set(online, "Players", new BattleOnlinePlayers("HUD主办夹具", "HUD客席夹具", "c1001", "c1003", Face("C1001S"), Face("C1003S")));
            return online;
        }

        IEnumerator Open(object online, BattleOnlineTransitionAssets assets, BattleCatalogData catalog, Action<BattleHudPreview> accept)
        {
            var type = AppDomain.CurrentDomain.GetAssemblies().Select(assembly => assembly.GetType("AstralOath.Client.Tests.BattleScenePreviewTests")).Single(value => value != null);
            var scene = (Scene)type.GetMethod("LoadPlayerOpeningScene", Static).Invoke(null, new object[] { null, false });
            scenes.Add(scene);
            yield return Until(() => scene.IsValid() && scene.isLoaded,
                "The actual returned BattleScene handle did not finish loading: " + scene.handle, 90);
            Assert.That(Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).Single(loaded => loaded.handle == scene.handle).isLoaded, Is.True);
            Assert.That(SceneManager.SetActiveScene(scene), Is.True);
            var host = scene.GetRootGameObjects().Select(root => root.GetComponent<BattleHudPreview>()).Single(value => value);
            host.AutoStartBattle = false; yield return null;
            var task = (Task)Call(host, "ConfigureOnlineRosterAsync", Property(online, "Snapshot"), CancellationToken.None);
            yield return Until(() => task.IsCompleted, "The eight real actor models did not settle.", 90);
            task.GetAwaiter().GetResult();
            Call(host, "PrepareOnline", online, assets, catalog); Call(host, "FinishOnlineEntry");
            yield return null; accept(host);
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            if (originalScene.IsValid() && originalScene.isLoaded) SceneManager.SetActiveScene(originalScene);
            foreach (var scene in scenes) if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
            scenes.Clear(); foreach (var session in sessions) session.Dispose(); sessions.Clear(); AudioListener.pause = originalPause;
        }
        static JObject Observe(BattleHudPreview host, GameObject[] groups) => new JObject {
            ["activeSelf"] = new JArray(groups.Select(group => group.activeSelf)), ["activeInHierarchy"] = new JArray(groups.Select(group => group.activeInHierarchy)),
            ["scoreVisible"] = ScoreVisible(host), ["all8BodiesVisible"] = BodiesVisible(host.gameObject.scene) };
        static bool ScoreVisible(BattleHudPreview host)
        {
            var root = (RectTransform)Field(Field(Field(host, "simulation"), "onlineHud"), "root");
            return root.gameObject.activeInHierarchy && root.GetComponentsInChildren<GameText>().Any(text => text.text == "HUD主办夹具") &&
                root.GetComponentsInChildren<GameText>().Any(text => text.text == "HUD客席夹具");
        }
        static bool BodiesVisible(Scene scene)
        {
            var units = scene.GetRootGameObjects().Single(root => root.name == NodeLabel.Format("Units"));
            var actors = units.GetComponentsInChildren<BattlePreviewActor>();
            return actors.Length == 8 && actors.All(actor =>
            {
                var player = (ISkeletonPlayer)Field(actor, "player");
                var renderer = player?.Root.GetComponent<MeshRenderer>();
                return renderer && renderer.enabled && renderer.gameObject.activeInHierarchy && !renderer.forceRenderingOff;
            });
        }
        static void Save(JObject report)
        {
            string path = Environment.GetEnvironmentVariable("ASTRAL_MOCK_HUD_QA"); if (string.IsNullOrEmpty(path)) return;
            Directory.CreateDirectory(path); File.WriteAllText(Path.Combine(path, "Lifecycle.json"), report.ToString());
        }
        static IEnumerator Until(Func<bool> ready, string message, float seconds = 20)
        { float end = Time.realtimeSinceStartup + seconds; while (!ready()) { Assert.That(Time.realtimeSinceStartup, Is.LessThan(end), message); yield return null; } }
        static object Property(object target, string key) => target.GetType().GetProperty(key, Instance).GetValue(target);
        static object Field(object target, string key) => target.GetType().GetField(key, Instance).GetValue(target);
        static void Set(object target, string key, object value)
        { var field = target.GetType().GetField(key, Instance); if (field != null) field.SetValue(target, value); else target.GetType().GetProperty(key, Instance).SetValue(target, value); }
        static object Call(object target, string name, params object[] args)
        { try { return target.GetType().GetMethod(name, Instance).Invoke(target, args); } catch (TargetInvocationException error) { System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; } }
        static Sprite Face(string name) => Assets.LoadAssetAtPath<Sprite>("Assets/Game/Modules/BattleScene/Res/Textures/Hud/Faces/" + name + ".png");
        static string Hash(string value)
        { using var sha = SHA256.Create(); return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value.TrimStart('\ufeff').Replace("\r\n", "\n")))).Replace("-", "").ToLowerInvariant(); }
    }
}
#endif
