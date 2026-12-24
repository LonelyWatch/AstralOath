#if UNITY_EDITOR
using EditorSceneManager = global::AstralOath.Editor.NameScenes;
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class BattleStageTests
    {
        private sealed class Assets : IAssetService, IAssetCleanup
        {
            internal readonly TaskCompletionSource<bool> CleanupStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal Task Finish = Task.CompletedTask;

            // 无参数，返回 Task。通过可控结束点模拟切页时资源清理晚于原生场景释放。
            public Task CleanupAsync()
            {
                CleanupStarted.TrySetResult(true);
                return Finish;
            }

            // Stage loading is independent of the door's assets; do not load transition art here.
            public Task<T> LoadAsync<T>(string address, BindingScope scope) where T : UnityEngine.Object =>
                Task.FromException<T>(new NotSupportedException("Transition assets are outside this stage-ownership fixture."));
        }
        private sealed class Scenes : ISceneAssetService, ILoadedScene
        {
            internal AsyncOperation Loading;
            internal int Unloads;
            internal int UnloadFailures;
            public Scene Scene { get; private set; }
            public async Task<ILoadedScene> LoadAdditiveAsync(string address, CancellationToken token)
            {
                Loading = EditorSceneManager.LoadSceneAsyncInPlayMode(BattleOnlineLaunch.ScenePath, new LoadSceneParameters(LoadSceneMode.Additive));
                while (!Loading.isDone) await Task.Yield();
                Scene = SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath);
                var host = Scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<BattleHudPreview>(true)).Single();
                Assert.That(host.AutoStartBattle, Is.False, "Staging must have parked the ID-only scene before any roster pack load.");
                typeof(BattleHudPreview).GetField("rosterIndex", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(host, null);
                return this;
            }
            public async Task UnloadAsync()
            {
                Unloads++;
                if (UnloadFailures > 0) { UnloadFailures--; throw new IOException("Controlled first unload failure."); }
                var pending = SceneManager.UnloadSceneAsync(Scene);
                while (pending != null && !pending.isDone) await Task.Yield();
            }
        }
        // 模拟 Unity 已经开始且无法立即撤销的场景读取，测试主动放行后才完成。
        private sealed class ControlledScene : ISceneAssetService
        {
            internal readonly TaskCompletionSource<ILoadedScene> Read = new(TaskCreationOptions.RunContinuationsAsynchronously);
            internal int Requests;

            // address 为场景地址，token 为预载取消信号。返回 Task<ILoadedScene>，模拟底层仍在等待的读取。
            public Task<ILoadedScene> LoadAdditiveAsync(string address, CancellationToken token)
            {
                Requests++;
                return Read.Task;
            }
        }

        // 无参数，返回 IEnumerator。预热只能加载一个场景，确认、取消和异常均须恢复前台加载预算。
        [UnityTest, Timeout(15000)]
        public IEnumerator FormationPriorityEndsOnConfirmCancellationOrFailure()
        {
            var before = Application.backgroundLoadingPriority;
            try
            {
                foreach (string route in new[] { "confirm", "cancel", "failure", "other" })
                {
                    Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.Normal;
                    using var owner = new CancellationTokenSource();
                    var pending = new ControlledScene();
                    try
                    {
                        preparation = BattleOnlineLaunch.BeginPreload(new Assets(), pending, owner.Token, background: route != "other");
                        Assert.NotNull(preparation);
                        Assert.That(Application.backgroundLoadingPriority, Is.EqualTo(route == "other"
                            ? UnityEngine.ThreadPriority.Normal : UnityEngine.ThreadPriority.Low));
                        Assert.IsNull(BattleOnlineLaunch.BeginPreload(new Assets(), pending, owner.Token, background: true));
                        Assert.That(pending.Requests, Is.EqualTo(1));
                        if (route == "confirm")
                        {
                            preparation.UseForeground();
                            Assert.False(pending.Read.Task.IsCompleted);
                        }
                        else if (route == "cancel")
                        {
                            owner.Cancel();
                            yield return null;
                            Assert.False(pending.Read.Task.IsCompleted);
                        }
                        else
                        {
                            var stage = (Task)preparation.GetType().GetField("scene", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(preparation);
                            pending.Read.SetException(new IOException("Controlled scene failure."));
                            while (!stage.IsCompleted) yield return null;
                            Assert.True(stage.IsFaulted);
                        }
                        Assert.That(Application.backgroundLoadingPriority, Is.EqualTo(UnityEngine.ThreadPriority.Normal), route);
                    }
                    finally
                    {
                        pending.Read.TrySetCanceled();
                        preparation?.Dispose();
                    }
                    var cleanup = CleanupTask(preparation);
                    while (!cleanup.IsCompleted) yield return null;
                    cleanup.GetAwaiter().GetResult();
                    preparation = null;
                }
            }
            finally { Application.backgroundLoadingPriority = before; }
        }

        // 无参数，返回 IEnumerator。快速退出重进时仅等待上一页的卸载，不向旧租约再次请求加载。
        [UnityTest, Timeout(15000)]
        public IEnumerator ReentryWaitsForRetiredSceneAndAssetCleanupWithoutBlockingCurrentLease()
        {
            var pending = new ControlledScene();
            var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var assets = new Assets { Finish = release.Task };
            try
            {
                preparation = BattleOnlineLaunch.BeginPreload(assets, pending, CancellationToken.None, background: true);
                Assert.NotNull(preparation);
                Assert.True(BattleOnlineLaunch.WaitForRetiredPreloadAsync(CancellationToken.None).IsCompleted);
                preparation.Dispose();
                var launch = BattleOnlineLaunch.WaitForRetiredPreloadAsync(CancellationToken.None);
                Assert.False(launch.IsCompleted);
                using var cancelled = new CancellationTokenSource();
                var leaving = BattleOnlineLaunch.WaitForRetiredPreloadAsync(cancelled.Token);
                cancelled.Cancel();
                while (!leaving.IsCompleted) yield return null;
                Assert.True(leaving.IsCanceled);
                pending.Read.TrySetCanceled();
                while (!assets.CleanupStarted.Task.IsCompleted) yield return null;
                var later = BattleOnlineLaunch.WaitForRetiredPreloadAsync(CancellationToken.None);
                Assert.False(later.IsCompleted);
                Assert.False(launch.IsCompleted);
                release.SetResult(true);
                while (!launch.IsCompleted || !later.IsCompleted) yield return null;
                launch.GetAwaiter().GetResult();
                later.GetAwaiter().GetResult();
                Assert.False(BattleOnlineLaunch.IsActive);
                Assert.That(pending.Requests, Is.EqualTo(1));
            }
            finally
            {
                pending.Read.TrySetCanceled();
                release.TrySetResult(true);
            }
        }

        private Scenes scenes;
        private BattleOnlineLaunch.Preparation preparation;

        [UnityTest]
        public IEnumerator BindingFailureUnloadsTheSuccessfulSceneHandleExactlyOnce()
        {
            Assert.That(SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath).isLoaded, Is.False, "The fixture cannot claim a scene loaded by another owner.");
            scenes = new Scenes();
            preparation = BattleOnlineLaunch.BeginPreload(new Assets(), scenes, CancellationToken.None);
            Assert.That(preparation, Is.Not.Null);
            var stage = (Task)preparation.GetType().GetField("scene", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(preparation);
            while (!stage.IsCompleted) yield return null;
            Assert.That(stage.IsFaulted, Is.True, "A null roster index must fail explicit provider binding.");
            Assert.That(stage.Exception.GetBaseException(), Is.InstanceOf<ArgumentNullException>(), "The failure must be the intended binding error.");
            preparation.Dispose();
            var cleanup = CleanupTask(preparation);
            while (!cleanup.IsCompleted) yield return null;
            cleanup.GetAwaiter().GetResult();
            Assert.That(scenes.Unloads, Is.EqualTo(1), "A scene loaded before BindRosterAssets failed still needs its handle's owner to unload it.");
            Assert.That(SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath).isLoaded, Is.False);
        }

        [UnityTest]
        public IEnumerator FailedCleanupRetainsTheSceneHandleForAnExplicitRetry()
        {
            Assert.That(SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath).isLoaded, Is.False);
            scenes = new Scenes { UnloadFailures = 1 };
            preparation = BattleOnlineLaunch.BeginPreload(new Assets(), scenes, CancellationToken.None);
            Assert.That(preparation, Is.Not.Null);
            var stage = (Task)preparation.GetType().GetField("scene", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(preparation);
            while (!stage.IsCompleted) yield return null;
            Assert.That(stage.IsFaulted, Is.True);
            _ = stage.Exception;
            preparation.Dispose();
            var first = CleanupTask(preparation);
            while (!first.IsCompleted) yield return null;
            Assert.That(first.IsFaulted, Is.True, "Failed native unload must stay visible and owned for retry.");
            Assert.That(first.Exception.GetBaseException(), Is.TypeOf<IOException>());
            Assert.That(scenes.Unloads, Is.EqualTo(1));
            Assert.That(scenes.Scene.isLoaded, Is.True);
            preparation.Dispose();
            var retry = CleanupTask(preparation);
            Assert.That(retry, Is.Not.SameAs(first));
            while (!retry.IsCompleted) yield return null;
            retry.GetAwaiter().GetResult();
            Assert.That(scenes.Unloads, Is.EqualTo(2));
            Assert.That(scenes.Scene.isLoaded, Is.False);
        }

        [UnityTearDown]
        public IEnumerator ReleaseOnlyTheFixtureSceneAfterAnExpectedRedFailure()
        {
            preparation?.Dispose();
            if (preparation != null)
            {
                var cleanup = CleanupTask(preparation);
                while (!cleanup.IsCompleted) yield return null;
            }
            if (scenes?.Loading != null)
            {
                while (!scenes.Loading.isDone) yield return null;
                // BeginPreload was allowed only when this path was not loaded. This is our
                // actual additive scene, retained for cleanup even if its production owner leaked.
                var owned = SceneManager.GetSceneByPath(BattleOnlineLaunch.ScenePath);
                if (owned.IsValid() && owned.isLoaded)
                {
                    var pending = SceneManager.UnloadSceneAsync(owned);
                    while (pending != null && !pending.isDone) yield return null;
                }
            }
            preparation = null;
            scenes = null;
        }

        private static Task CleanupTask(BattleOnlineLaunch.Preparation owner) =>
            (Task)owner.GetType().GetProperty("Cleanup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(owner);
    }
}
#endif
