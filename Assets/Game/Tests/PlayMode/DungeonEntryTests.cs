#if UNITY_EDITOR
using System;
using AstralOath.Client.Common;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.SceneManagement;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;
using Assets = AstralOath.Editor.NameAssetDb;

namespace AstralOath.Client.Tests
{
    public sealed class DungeonEntryTests
    {
        const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        // 无参数，返回 IEnumerator 供 PlayMode 跨帧检查等待阵容时的显示、幕布和监听器归属。
        [UnityTest]
        public IEnumerator DungeonHandoffKeepsDisplayAndCurtainUntilBattleActivation()
        {
            const BindingFlags statics = BindingFlags.Static | BindingFlags.NonPublic;
            var owner=typeof(BattleOnlineLaunch);
            var home=owner.GetField("home",statics);
            var old=home.GetValue(null);
            var previous=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            var temp=UnityEngine.SceneManagement.SceneManager.CreateScene("CameraHandoff");
            var existing=Object.FindObjectsOfType<AudioListener>().Where(item=>item.isActiveAndEnabled).ToArray();
            var paused=(System.Collections.Generic.List<Behaviour>)owner.GetField("SuspendedHome",statics).GetValue(null);
            Assert.That(paused,Is.Empty);
            try
            {
                UnityEngine.SceneManagement.SceneManager.SetActiveScene(temp);
                home.SetValue(null,temp);
                foreach(var item in existing) item.enabled=false;
                var display=new GameObject("HomeCamera",typeof(Camera)).GetComponent<Camera>();
                var listener=display.gameObject.AddComponent<AudioListener>();
                var menu=new GameObject("Menu",typeof(Canvas)).GetComponent<Canvas>();
                var type=owner.Assembly.GetType("AstralOath.Client.BattleScene.BattleEntryTransition",true);
                using var gate=(IDisposable)Activator.CreateInstance(type,Members,null,new object[]{null,true,CancellationToken.None},null);
                var curtain=((GameObject)type.GetField("curtain",Members).GetValue(gate)).GetComponent<Canvas>();
                var suspend=owner.GetMethod("SuspendHome",statics);
                suspend.Invoke(null,new object[]{gate});
                yield return null;
                Assert.That(menu.enabled,Is.False);
                Assert.That(listener.isActiveAndEnabled,Is.True,"阵容加载期间大厅仍须保有音频监听器。");
                Assert.That(display.isActiveAndEnabled,Is.True,"No display camera while waiting for the battle roster.");
                Assert.That(curtain.isActiveAndEnabled,Is.True,"Home suspension must not hide the independent curtain.");
                owner.GetMethod("SuspendHomeCameras",statics).Invoke(null,null);
                Assert.That(display.enabled,Is.False);
                Assert.That(listener.enabled,Is.False,"交接给战斗场景前要同时停用大厅监听器。");
                Assert.That(curtain.enabled,Is.True);
                BattleOnlineLaunch.RestoreHomeAfterFailedShutdown();
                Assert.That(display.enabled && menu.enabled && listener.enabled,Is.True);
            }
            finally
            {
                foreach(var root in temp.GetRootGameObjects()) root.SetActive(false);
                foreach(var item in existing) if(item) item.enabled=true;
                paused.Clear();
                home.SetValue(null,old);
                UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
                UnityEngine.SceneManagement.SceneManager.UnloadSceneAsync(temp);
            }
        }

        private sealed class AudioReturnProbe : ILoadedScene
        {
            public Scene Scene { get; set; }
            internal AudioListener Lobby, Battle;
            internal Canvas Menu;

            // 无参数，检查异步卸载入口的监听器和界面状态。返回 Task，测试替身在完成检查后立即结束。
            public Task UnloadAsync()
            {
                Assert.That(Lobby.isActiveAndEnabled, Is.True, "原生卸载开始前应交回大厅音频。");
                Assert.That(Battle.isActiveAndEnabled, Is.False);
                Assert.That(Menu.enabled, Is.False, "监听器恢复不能提早显示大厅菜单。");
                return Task.CompletedTask;
            }
        }

        // bool hideFirst 表示是否先隐藏战斗场景模拟关闭或重连。返回 void，检查正常离场与提前隐藏两条路径。
        [TestCase(false)]
        [TestCase(true)]
        public void DungeonExitRestoresAudioBeforeUnload(bool hideFirst)
        {
            const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
            var owner = typeof(BattleOnlineLaunch);
            var paused = (System.Collections.Generic.List<Behaviour>)owner.GetField("SuspendedHome", flags).GetValue(null);
            Assert.That(BattleOnlineLaunch.IsActive, Is.False);
            Assert.That(paused, Is.Empty);
            var previous = SceneManager.GetActiveScene();
            var lobby = SceneManager.CreateScene("AudioLobby" + hideFirst);
            var battle = SceneManager.CreateScene("AudioBattle" + hideFirst);
            var probe = new AudioReturnProbe { Scene = battle };
            try
            {
                SceneManager.SetActiveScene(lobby);
                probe.Lobby = new GameObject("LobbyAudio", typeof(AudioListener)).GetComponent<AudioListener>();
                probe.Menu = new GameObject("LobbyMenu", typeof(Canvas)).GetComponent<Canvas>();
                probe.Lobby.enabled = probe.Menu.enabled = false;
                paused.Add(probe.Lobby);
                paused.Add(probe.Menu);
                SceneManager.SetActiveScene(battle);
                probe.Battle = new GameObject("BattleAudio", typeof(AudioListener)).GetComponent<AudioListener>();
                owner.GetField("home", flags).SetValue(null, lobby);
                owner.GetField("onlineScene", flags).SetValue(null, battle);
                owner.GetField("sceneHandle", flags).SetValue(null, probe);
                if (hideFirst)
                {
                    BattleOnlineLaunch.HideSceneForShutdown();
                    BattleOnlineLaunch.HideSceneForShutdown();
                    Assert.That(probe.Lobby.isActiveAndEnabled, Is.True, "战斗隐藏后不能等待异步卸载才恢复音频。");
                    Assert.That(probe.Battle.isActiveAndEnabled || probe.Menu.enabled, Is.False);
                }
                var exit = (Task)owner.GetMethod("UnloadAsync", flags).Invoke(null, new object[] { false });
                Assert.That(exit.IsCompleted, Is.True);
                exit.GetAwaiter().GetResult();
                Assert.That(probe.Menu.enabled, Is.True);
            }
            finally
            {
                paused.Clear();
                owner.GetField("home", flags).SetValue(null, default(Scene));
                owner.GetField("onlineScene", flags).SetValue(null, default(Scene));
                owner.GetField("sceneHandle", flags).SetValue(null, null);
                SceneManager.SetActiveScene(previous);
                foreach (var scene in new[] { battle, lobby })
                {
                    foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
                    SceneManager.UnloadSceneAsync(scene);
                }
            }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void DungeonEntryDoesNotConstructArenaDoorsOrTheirAudioWhileArenaRetainsThem(bool dungeon)
        {
            var assets = Assets.LoadAssetAtPath<BattleOnlineTransitionAssets>(
                "Assets/Game/Modules/BattleScene/Configs/AstralOathOnlineTransition.asset");
            Assert.That(assets, Is.Not.Null);
            var type = typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleEntryTransition", true);
            var before = Object.FindObjectsOfType<Canvas>(true).Select(canvas => canvas.GetInstanceID()).ToHashSet();
            using var transition = (IDisposable)Activator.CreateInstance(type, Members, null,
                new object[] { assets, dungeon, CancellationToken.None }, null);
            var added = Object.FindObjectsOfType<Canvas>(true).Where(canvas => !before.Contains(canvas.GetInstanceID())).ToArray();
            var doors = added.Where(canvas => canvas.name == NodeLabel.Format("Online Battle Gate")).ToArray();
            Assert.That(doors.Length, Is.EqualTo(dungeon ? 0 : 1),
                "A dungeon uses the short black fade from the stage reference; the PvP door belongs only to arena entry.");
            if (dungeon)
            {
                Assert.That(added.SelectMany(canvas => canvas.GetComponentsInChildren<AudioSource>(true)), Is.Empty,
                    "A dungeon curtain cannot instantiate or play the arena door cues.");
                Assert.That(added.SelectMany(canvas => canvas.GetComponentsInChildren<UnityEngine.UI.RawImage>(true)), Is.Empty,
                    "The plain dungeon fade must not construct the native gate render target.");
            }
            var shield = dungeon
                ? added.Single(canvas => canvas.name == "DungeonEntryFade").GetComponent<UnityEngine.UI.Graphic>()
                : doors.Single().GetComponentInChildren<UnityEngine.UI.RawImage>(true);
            Assert.That(shield.raycastTarget, Is.True, "转场未结束时应拦截底层点击。");
            type.GetMethod("ReleaseInput", Members).Invoke(transition, null);
            Assert.That(shield.raycastTarget, Is.False, "战斗画面已经显示后，透明转场层不能截获顶栏点击。");
        }

        [UnityTest]
        public IEnumerator InvitationAndFadeShareOneCurtainAndReleaseItOnFailure()
        {
            var type = typeof(BattleOnlineLaunch).GetNestedType("DungeonCurtain", BindingFlags.Public);
            Assert.That(type, Is.Not.Null, "Start the fade while waiting for the dungeon invitation.");
            using var owner = new CancellationTokenSource();
            using var curtain = (IDisposable)Activator.CreateInstance(type, new object[] { owner.Token });
            var surface = GameObject.Find("DungeonEntryFade").GetComponent<CanvasGroup>();
            var closed = (System.Threading.Tasks.Task)type.GetProperty("Dimming", Members).GetValue(curtain);
            Assert.IsFalse(closed.IsCompleted);
            double start = Time.unscaledTimeAsDouble;
            while (!closed.IsCompleted && Time.unscaledTimeAsDouble - start < .3) yield return null;
            Assert.IsTrue(closed.IsCompleted);
            closed.GetAwaiter().GetResult();
            Assert.That(surface.alpha, Is.InRange(.5f, .8f), "Keep the formation visible while waiting for a slow server.");
            var gate = type.GetProperty("Gate", Members).GetValue(curtain);
            var close = gate.GetType().GetMethod("CloseAsync", Members);
            var remainder = (System.Threading.Tasks.Task)close.Invoke(gate, new object[] { owner.Token });
            start = Time.unscaledTimeAsDouble;
            while (!remainder.IsCompleted && Time.unscaledTimeAsDouble - start < .15) yield return null;
            Assert.AreEqual(1f, surface.alpha);
            Assert.IsTrue(remainder.IsCompleted,
                "A staged launch must not play the closing fade again.");
            var open = (System.Threading.Tasks.Task)gate.GetType().GetMethod("OpenAsync", Members)
                .Invoke(gate, new object[] { owner.Token });
            Assert.IsFalse(open.IsCompleted);
            start = Time.unscaledTimeAsDouble;
            while (!open.IsCompleted && Time.unscaledTimeAsDouble - start < .10) yield return null;
            Assert.IsTrue(open.IsCompleted, "The reference opens over three frames at 60 Hz.");
            open.GetAwaiter().GetResult();
            Assert.AreEqual(0f, surface.alpha);
            curtain.Dispose();
            Assert.IsFalse(surface.gameObject.activeSelf);
            yield return null;
            using var failed = (IDisposable)Activator.CreateInstance(type, new object[] { owner.Token });
            var retrySurface = GameObject.Find("DungeonEntryFade");
            var pending = (System.Threading.Tasks.Task)type.GetProperty("Dimming", Members).GetValue(failed);
            failed.Dispose();
            Assert.IsFalse(retrySurface.activeSelf);
            for (int frame = 0; frame < 5 && !pending.IsCompleted; frame++) yield return null;
            Assert.IsTrue(pending.IsCanceled);
        }

        [UnityTest]
        public IEnumerator CurtainKeepsAnIntermediateSampleWhenOneFrameConsumesTheWholeRamp()
        {
            var type = typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleEntryTransition", true);
            using var owner = new CancellationTokenSource();
            using var transition = (IDisposable)Activator.CreateInstance(type, Members, null,
                new object[] { null, true, owner.Token }, null);
            var surface = GameObject.Find("DungeonEntryFade").GetComponent<CanvasGroup>();
            var fade = (WindowFade)type.GetField("fade", Members).GetValue(transition);
            // Shorter than one real frame, without stalling Unity or changing the project clock.
            const float shortRamp = 0.000001f;
            foreach (bool closing in new[] { true, false })
            {
                var animation = closing ? fade.EnterAsync(shortRamp) : fade.ExitAsync(shortRamp);
                int samples = 0;
                for (int i = 0; i < 10 && !animation.IsCompleted; ++i)
                {
                    if (surface.alpha > 0f && surface.alpha < 1f) ++samples;
                    yield return null;
                }
                Assert.That(samples, Is.GreaterThanOrEqualTo(2), closing ? "Dim" : "Reveal");
                Assert.That(animation.IsCompleted, Is.True);
                Assert.That(animation.GetAwaiter().GetResult(), Is.True);
                Assert.That(surface.alpha, Is.EqualTo(closing ? 1f : 0f));
            }
            var panel = new WindowFade(surface,owner.Token);
            var ordinary = panel.EnterAsync(shortRamp);
            for (int i = 0; i < 10 && !ordinary.IsCompleted; ++i)
            {
                Assert.That(surface.alpha, Is.Zero, "Do not stretch an ordinary panel's animation.");
                yield return null;
            }
            Assert.That(ordinary.IsCompleted, Is.True);
            Assert.That(ordinary.GetAwaiter().GetResult(), Is.True);
            Assert.That(surface.alpha, Is.EqualTo(1f));
        }

        [UnityTest]
        public IEnumerator DungeonCurtainUsesTheSharedShortFadeAndHonorsCancellation()
        {
            var type = typeof(BattleOnlineLaunch).Assembly.GetType("AstralOath.Client.BattleScene.BattleEntryTransition", true);
            using var owner = new CancellationTokenSource();
            using var transition = (IDisposable)Activator.CreateInstance(type, Members, null,
                new object[] { null, true, owner.Token }, null);
            var surface = GameObject.Find("DungeonEntryFade").GetComponent<CanvasGroup>();
            Assert.That(surface.alpha, Is.Zero);
            Assert.That(surface.GetComponent<UnityEngine.UI.Image>().color, Is.EqualTo(Color.black));
            var close = (System.Threading.Tasks.Task)type.GetMethod("CloseAsync", Members).Invoke(transition, new object[] { owner.Token });
            Assert.That(close.IsCompleted, Is.False, "A fade must render intermediate frames.");
            double started = Time.realtimeSinceStartupAsDouble;
            while (!close.IsCompleted && Time.realtimeSinceStartupAsDouble - started < 3) yield return null;
            Assert.That(close.IsCompleted, Is.True);
            close.GetAwaiter().GetResult();
            Assert.That(surface.alpha, Is.EqualTo(1));
            var open = (System.Threading.Tasks.Task)type.GetMethod("OpenAsync", Members).Invoke(transition, new object[] { owner.Token });
            yield return null;
            owner.Cancel();
            while (!open.IsCompleted && Time.realtimeSinceStartupAsDouble - started < 3) yield return null;
            Assert.That(open.IsCanceled, Is.True, "Cancelling entry must stop its live WindowFade task.");
            transition.Dispose();
            Assert.That(surface.gameObject.activeSelf, Is.False);
            Assert.That(Object.FindObjectsOfType<AudioSource>().Any(source => source.transform.IsChildOf(surface.transform)), Is.False);
        }

        [UnityTest]
        public IEnumerator EntryStatusRestoresExistingCoverGroupAndOnlyDestroysItsOwnGroup()
        {
            var root = new GameObject("EntryStatusFixture", typeof(Canvas)); root.SetActive(false);
            var host = root.AddComponent<BattleHudPreview>(); host.AutoStartBattle = false;
            var hud = new GameObject("EntryHud", typeof(RectTransform), typeof(BindingMap)); hud.transform.SetParent(root.transform, false);
            var status = new GameObject(NodeLabel.Format("Unit Status"), typeof(RectTransform), typeof(CanvasGroup)); status.transform.SetParent(hud.transform, false);
            typeof(BattleHudPreview).GetField("hud", Members).SetValue(host, hud.GetComponent<BindingMap>());
            var group = status.GetComponent<CanvasGroup>(); group.alpha = .37f; group.ignoreParentGroups = false; group.blocksRaycasts = true;
            try
            {
                typeof(BattleHudPreview).GetMethod("AcquireEntryUnitStatus", Members).Invoke(host, null);
                Assert.That(status.GetComponents<CanvasGroup>(), Has.Length.EqualTo(1));
                Assert.That(group.alpha, Is.EqualTo(1)); Assert.That(group.ignoreParentGroups, Is.True); Assert.That(group.blocksRaycasts, Is.False);
                typeof(BattleHudPreview).GetMethod("ReleaseEntryUnitStatus", Members).Invoke(host, null);
                yield return null;
                Assert.That(group, Is.Not.Null); Assert.That(status.GetComponent<CanvasGroup>(), Is.SameAs(group));
                Assert.That(group.alpha, Is.EqualTo(.37f)); Assert.That(group.ignoreParentGroups, Is.False); Assert.That(group.blocksRaycasts, Is.True);
                Object.Destroy(group); yield return null;
                typeof(BattleHudPreview).GetMethod("AcquireEntryUnitStatus", Members).Invoke(host, null);
                var owned = status.GetComponent<CanvasGroup>(); Assert.That(owned, Is.Not.Null);
                typeof(BattleHudPreview).GetMethod("ReleaseEntryUnitStatus", Members).Invoke(host, null);
                yield return null;
                Assert.That(status.GetComponents<CanvasGroup>(), Is.Empty);
            }
            finally { Object.Destroy(root); }
        }
    }
}
#endif
