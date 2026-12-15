#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Assets = global::AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class CameraHandoffTests
    {
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        static readonly Type Launch = typeof(BattleOnlineLaunch);
        static BattleOnlineTransitionAssets Transition => Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>(
            "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");

        // Delay the scene, not the door or the launch. Cancellation must unwind the real wait loop.
        sealed class PendingScene : ISceneAssetService, IAssetService
        {
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object
            {
                Assert.That(address, Is.EqualTo(BattleOnlineTransitionAssets.Address));
                return Task.FromResult(Transition as T);
            }

            public async Task<ILoadedScene> LoadAdditiveAsync(string address, CancellationToken token)
            {
                Assert.That(address, Is.EqualTo(BattleOnlineLaunch.SceneAddress));
                await Task.Delay(Timeout.Infinite, token);
                throw new InvalidOperationException();
            }
        }

        static BattleReplayData Opening()
        {
            const string archive = "33333333333333333333333333333333";
            var hash = new string('b', 64);
            var first = new { battleId = "ArenaCamera", rulesVersion = 1, lastEventSequence = 0, turnNumber = 1 };
            var detail = JObject.FromObject(new {
                presentation = new { archiveId = archive, catalogHash = hash },
                record = new { replayAvailable = true, replayVersion = 1, rulesVersion = 1, mode = "arena", contentHash = hash },
                initial = first, result = first
            });
            var tape = new JArray(JObject.FromObject(new {
                index = 0, decisionMilliseconds = 0, totalWaitMilliseconds = 0,
                update = new { snapshot = first, snapshotReset = false, contentHash = hash, events = new int[0] }
            }));
            return BattleReplayData.Parse(detail.ToString(), tape.ToString(), archive);
        }

        Scene previous, home;
        Camera display, inactive;
        Canvas menu;

        [SetUp]
        public void Setup()
        {
            Assert.That(BattleOnlineLaunch.IsActive, Is.False);
            Assert.That(Launch.GetField("SuspendedHome", Static).GetValue(null), Is.Empty);
            previous = SceneManager.GetActiveScene();
            home = SceneManager.CreateScene("CameraHandoffHome");
            SceneManager.SetActiveScene(home);
            display = new GameObject("HomeDisplay", typeof(Camera)).GetComponent<Camera>();
            inactive = new GameObject("InactiveCamera", typeof(Camera)).GetComponent<Camera>();
            inactive.enabled = false;
            menu = new GameObject("HomeMenu", typeof(Canvas)).GetComponent<Canvas>();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (!home.IsValid()) yield break;
            SceneManager.SetActiveScene(previous);
            yield return SceneManager.UnloadSceneAsync(home);
        }

        [UnityTest, Timeout(30000)]
        public IEnumerator ClosedArenaDoorsKeepDisplayDuringSlowLoadAndCancelCleanly()
        {
            var controls = Assets.LoadAssetAtPath<GameObject>("Assets/Game/Modules/BattleScene/Res/Prefab/ReplayBar.prefab");
            using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var scene = new PendingScene();
            var launch = BattleOnlineLaunch.LoadReplayAsync(scene, scene, Opening(), controls, id => id, lifetime.Token);
            while (!launch.IsCompleted && menu.enabled) yield return null;
            int frames = 0, missing = 0;
            var door = GameObject.Find(NodeLabel.Format("Online Battle Gate"));
            for (; frames < 5 && !launch.IsCompleted && !menu.enabled && door && door.activeInHierarchy; frames++)
            {
                if (!display.isActiveAndEnabled || display.targetTexture || display.targetDisplay != 0) missing++;
                yield return null;
            }
            lifetime.Cancel();
            while (!launch.IsCompleted) yield return null;
            if (launch.IsFaulted) launch.GetAwaiter().GetResult();
            yield return null;
            Assert.That(launch.IsCanceled, Is.True);
            Assert.That(BattleOnlineLaunch.IsActive, Is.False);
            Assert.That(!door && display.isActiveAndEnabled && menu.isActiveAndEnabled && !inactive.enabled, Is.True);
            Assert.That(frames, Is.EqualTo(5), "Never reached the closed arena door while the scene was staged.");
            Assert.That(missing, Is.Zero, "Display 1 lost its camera behind the closed arena doors.");
        }

        [UnityTest]
        public IEnumerator ArenaCameraSuspendsAtActivationAndReturnsWithMenu()
        {
            var scene = Launch.GetField("home", Static);
            var paused = (List<Behaviour>)Launch.GetField("SuspendedHome", Static).GetValue(null);
            var saved = scene.GetValue(null);
            var type = Launch.Assembly.GetType("AstralOath.Client.BattleScene.BattleEntryTransition", true);
            using var gate = (IDisposable)Activator.CreateInstance(type, BindingFlags.NonPublic | BindingFlags.Instance,
                null, new object[] { Transition, false, CancellationToken.None }, null);
            try
            {
                scene.SetValue(null, home);
                Launch.GetMethod("SuspendHome", Static).Invoke(null, new object[] { gate });
                yield return null;
                Assert.That(display.isActiveAndEnabled && !menu.enabled, Is.True);
                Launch.GetMethod("SuspendHomeCameras", Static).Invoke(null, null);
                Assert.That(display.enabled, Is.False);
                Assert.That(paused.FindAll(item => item == display).Count, Is.EqualTo(1));
                var unload = (Task)Launch.GetMethod("UnloadAsync", Static).Invoke(null, new object[] { true });
                while (!unload.IsCompleted) yield return null;
                unload.GetAwaiter().GetResult();
                Assert.That(paused, Is.Empty);
                Assert.That(display.enabled && menu.enabled && !inactive.enabled, Is.True);
            }
            finally
            {
                BattleOnlineLaunch.RestoreHomeAfterFailedShutdown();
                paused.Clear();
                scene.SetValue(null, saved);
            }
        }
    }
}
#endif
