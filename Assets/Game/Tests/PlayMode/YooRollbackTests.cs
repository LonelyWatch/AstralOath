#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class YooRollbackTests
    {
        private YooLifeProbe probe;
        private YooAssetService archive;
        private Scene ownedScene;
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;

        private sealed class SceneLease : ILoadedScene
        {
            public Scene Scene { get; }
            internal SceneLease(Scene scene) { Scene = scene; }
            public async Task UnloadAsync()
            {
                var unload = SceneManager.UnloadSceneAsync(Scene);
                Assert.That(unload, Is.Not.Null, "The fixture owns a real loaded additive scene.");
                await YooLifeProbe.Until(() => unload.isDone);
            }
        }
        private sealed class FailLease : ILoadedScene
        {
            private readonly ILoadedScene inner;
            internal int Failures = 2, Calls;
            internal FailLease(ILoadedScene inner) { this.inner = inner; }
            public Scene Scene => inner.Scene;
            public Task UnloadAsync()
            {
                Calls++;
                if (Failures-- > 0) return Task.FromException(new IOException("Fixture-owned rollback unload failure."));
                return inner.UnloadAsync();
            }
        }

        private sealed class HeldLease : ILoadedScene
        {
            private readonly ILoadedScene inner;
            private readonly TaskCompletionSource<bool> released = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            internal int Calls;
            internal HeldLease(ILoadedScene inner) { this.inner = inner; }
            public Scene Scene => inner.Scene;
            internal bool IsReleased => released.Task.IsCompleted;
            internal void Release() => released.TrySetResult(true);
            public async Task UnloadAsync()
            {
                Calls++;
                await released.Task;
                await inner.UnloadAsync();
            }
        }

        [UnitySetUp]
        public IEnumerator Open()
        {
            probe = new YooLifeProbe(TestContext.CurrentContext.Test.Name);
            return Pump(probe.OpenAsync());
        }
        [UnityTearDown]
        public IEnumerator Close() => Pump(CloseCore());
        private async Task CloseCore()
        {
            // Missing-contract RED still owns the scene created before the assertion.
            // This fallback is fixture cleanup, never a product-pass precondition.
            try
            {
                if (ownedScene.IsValid() && ownedScene.isLoaded)
                    await new SceneLease(ownedScene).UnloadAsync();
            }
            finally
            {
                try
                {
                    if (archive != null)
                        await (Task)typeof(YooAssetService).GetMethod("CloseAsync", Private).Invoke(archive, null);
                }
                finally { await probe.CloseAsync(); }
            }
        }
        private IEnumerator Pump(Task task)
        {
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted)
            {
                probe.Report["status"] = "Failed";
                probe.Report["exception"] = task.Exception.GetBaseException().ToString();
                probe.Save();
            }
            task.GetAwaiter().GetResult();
        }

        [UnityTest]
        public IEnumerator ClosedParentRejectsTheChildsFirstAssetLoad() => Pump(ClosedParent(false));

        [UnityTest]
        public IEnumerator ClosedParentRejectsTheChildsFirstSceneLoad() => Pump(ClosedParent(true));

        private async Task ClosedParent(bool scene)
        {
            archive = (YooAssetService)typeof(YooAssetService).GetMethod("CreateArchive", Private)
                .Invoke(null, new object[] { probe.Service });
            Assert.That(YooLifeProbe.Field(archive, "resourceCleanup"), Is.Null);
            probe.Service.Dispose();
            var before = SdkQueues();
            probe.Report["scope"] = "Real parent/CreateArchive child without child initialization or prior cleanup; lifecycle rejection only, not archive native format/loading.";
            probe.Report["request"] = scene ? "scene" : "asset";
            probe.Report["sdkQueuesBefore"] = before;
            probe.Report["requestAboutToStart"] = true;
            probe.Save();
            using var caller = new BindingScope(CancellationToken.None);
            Task request = scene
                ? (Task)archive.LoadAdditiveAsync("battle/online-scene", caller.Token)
                : archive.LoadAsync<TextAsset>("code/manifest", caller);
            var after = SdkQueues();
            probe.Report["sdkQueuesAfter"] = after;
            probe.Report["requestCompletedImmediately"] = request.IsCompleted;
            probe.Report["requestError"] = request.IsFaulted ? request.Exception.GetBaseException().GetType().FullName : null;
            probe.Save();
            Assert.That(request.IsCompleted, Is.True, "A closed owner must be rejected before any SDK request or twenty-second wait.");
            Assert.That(request.IsFaulted, Is.True);
            var error = request.Exception.GetBaseException();
            Assert.That(error, Is.TypeOf<ObjectDisposedException>(), "Lifecycle takes priority over SDK package-initialization/address errors.");
            Assert.That(JToken.DeepEquals(before, after), Is.True, "No SDK operation may be queued after parent shutdown.");
            try { await request; }
            catch (ObjectDisposedException) { }
            probe.Report["status"] = "PassedClosedParentAdmission"; probe.Save();
        }

        private static JObject SdkQueues()
        {
            var sdk = Type.GetType("YooAsset.OperationSystem, YooAsset", true);
            int Count(string name) => ((ICollection)sdk.GetField(name, BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Count;
            return new JObject { ["active"] = Count("_operations"), ["queued"] = Count("_newList") };
        }

        [UnityTest]
        public IEnumerator FailedAutomaticRollbackStaysOwnedUntilExplicitCleanupSucceeds() => Pump(RollbackCore());

        private async Task RollbackCore()
        {
            ownedScene = SceneManager.CreateScene("YooRollback" + Guid.NewGuid().ToString("N").Substring(0, 8));
            SceneManager.MoveGameObjectToScene(new GameObject("RollbackMarker"), ownedScene);
            var lease = new FailLease(new SceneLease(ownedScene));
            probe.Report["scope"] = "Real fixture-owned additive Scene plus ILoadedScene failure decorator; provider automatic-rollback helper contract. No native SDK unload failure or SDK step rewrite.";
            probe.Report["sceneHandle"] = ownedScene.handle;
            probe.Report["injectedUnloadFailures"] = 2;
            probe.Save();
            var rollback = typeof(YooAssetService).GetMethod("RollbackSceneAsync", Private, null, new[] { typeof(ILoadedScene) }, null);
            Assert.That(rollback, Is.Not.Null, "Provide the narrow automatic-rollback helper used by LoadAdditiveAsync before it returns a cancelled scene; missing contract is not a native unload-failure reproduction.");
            await MustFailWithIo((Task)rollback.Invoke(probe.Service, new object[] { lease }));
            Assert.That(lease.Calls, Is.EqualTo(1));
            Assert.That(ownedScene.isLoaded, Is.True);
            probe.Report["automaticRollbackFailed"] = true;
            probe.Report["callsAfterAutomaticFailure"] = lease.Calls;
            probe.Report["sceneLoadedAfterAutomaticFailure"] = ownedScene.isLoaded;
            probe.Save();
            // The caller never received this lease. Only the service can now retry it.
            var firstRetry = ((IAssetCleanup)probe.Service).CleanupAsync();
            await YooLifeProbe.Until(() => firstRetry.IsCompleted);
            probe.Report["callsAfterFirstCleanup"] = lease.Calls;
            probe.Report["sceneLoadedAfterFirstCleanup"] = ownedScene.isLoaded;
            probe.Report["firstCleanupFaulted"] = firstRetry.IsFaulted;
            probe.Save();
            await MustFailWithIo(firstRetry);
            Assert.That(lease.Calls, Is.EqualTo(2), "Provider cleanup must retry its retained failed rollback before any package/native unused pass.");
            Assert.That(ownedScene.isLoaded, Is.True);
            Assert.That(YooLifeProbe.Field(probe.Service, "packageUnload"), Is.Null);
            Assert.That(YooLifeProbe.Field(probe.Service, "resourceUnload"), Is.Null);
            Assert.That(probe.NeighborAlive, Is.True);
            probe.Report["failedCleanupStillOwned"] = true; probe.Save();
            await YooLifeProbe.Wait(((IAssetCleanup)probe.Service).CleanupAsync());
            Assert.That(lease.Calls, Is.EqualTo(3));
            Assert.That(ownedScene.isLoaded, Is.False);
            Assert.That(probe.NeighborAlive, Is.True);
            probe.Report["finalUnloadCalls"] = lease.Calls;
            probe.Report["status"] = "PassedRollbackRetentionAndRetry"; probe.Save();
        }

        [UnityTest]
        public IEnumerator NewSceneWaitCanCancelWhileItsRollbackCleanupStaysPending() => Pump(CancelGateCore());

        private async Task CancelGateCore()
        {
            ownedScene = SceneManager.CreateScene("YooGate" + Guid.NewGuid().ToString("N").Substring(0, 8));
            SceneManager.MoveGameObjectToScene(new GameObject("GateMarker"), ownedScene);
            var held = new HeldLease(new SceneLease(ownedScene));
            var rollbackMethod = typeof(YooAssetService).GetMethod("RollbackSceneAsync", Private, null, new[] { typeof(ILoadedScene) }, null);
            Task rollback = null, cleanup = null;
            Task<ILoadedScene> request = null;
            using var caller = new CancellationTokenSource();
            try
            {
                Assert.That(YooLifeProbe.Field(probe.Service, "resourceCleanup"), Is.Null, "The new scene request must itself trigger cleanup.");
                rollback = (Task)rollbackMethod.Invoke(probe.Service, new object[] { held });
                Assert.That(rollback.IsCompleted, Is.False);
                Assert.That(held.Calls, Is.EqualTo(1));
                Assert.That(((IDictionary)YooLifeProbe.Field(probe.Service, "sceneRollbacks")).Count, Is.EqualTo(1));
                probe.Report["scope"] = "Real Foundation EditorSimulate provider; own real additive Scene held at ILoadedScene unload boundary. No SDK step mutation or native failure claim.";
                probe.Report["requestAboutToStart"] = true;
                probe.Report["sdkQueuesBeforeRequest"] = SdkQueues();
                probe.Save();
                request = probe.Service.LoadAdditiveAsync("battle/online-scene", caller.Token);
                cleanup = (Task)YooLifeProbe.Field(probe.Service, "resourceCleanup");
                Assert.That(cleanup, Is.Not.Null);
                Assert.That(cleanup.IsCompleted, Is.False);
                Assert.That(request.IsCompleted, Is.False);
                caller.Cancel();
                await YooLifeProbe.Frames(3);
                probe.Report["requestCompletedBeforeRollbackRelease"] = request.IsCompleted;
                probe.Report["requestCancelledBeforeRollbackRelease"] = request.IsCanceled;
                probe.Report["cleanupPendingAtCancellationCheck"] = !cleanup.IsCompleted;
                probe.Report["rollbackPendingAtCancellationCheck"] = !rollback.IsCompleted;
                probe.Report["sceneLoadedAtCancellationCheck"] = ownedScene.isLoaded;
                probe.Report["sdkQueuesAtCancellationCheck"] = SdkQueues();
                probe.Save();
                Assert.That(held.IsReleased, Is.False);
                Assert.That(rollback.IsCompleted, Is.False, "Cancelling a waiting caller must not cancel the owned unload.");
                Assert.That(cleanup.IsCompleted, Is.False);
                Assert.That(ownedScene.isLoaded, Is.True);
                Assert.That(request.IsCompleted, Is.True, "The new scene wait must react to its token within three main-thread frame pumps while rollback remains held.");
                Assert.That(request.IsCanceled, Is.True);
                try { await request; Assert.Fail("Expected cancelled scene admission."); }
                catch (OperationCanceledException) { }
                Assert.That(probe.NeighborAlive, Is.True);
                probe.Report["status"] = "PassedCancelableRollbackGate"; probe.Save();
            }
            finally
            {
                // Release only after the observation/assertions; it cannot make
                // a blocked caller appear to have cancelled before release.
                caller.Cancel();
                held.Release();
                if (rollback != null) await YooLifeProbe.Wait(rollback);
                if (cleanup != null) await YooLifeProbe.Wait(cleanup);
                if (request != null)
                {
                    try
                    {
                        await YooLifeProbe.Wait(request);
                        if (request.Status == TaskStatus.RanToCompletion) await request.Result.UnloadAsync();
                    }
                    catch (OperationCanceledException) { }
                }
            }
        }

        [UnityTest]
        public IEnumerator ParentCloseDuringNewSceneCleanupYieldMustRejectBeforeSdk() => Pump(ParentGateCore());

        private async Task ParentGateCore()
        {
            archive = (YooAssetService)typeof(YooAssetService).GetMethod("CreateArchive", Private)
                .Invoke(null, new object[] { probe.Service });
            ownedScene = SceneManager.CreateScene("YooGate" + Guid.NewGuid().ToString("N").Substring(0, 8));
            SceneManager.MoveGameObjectToScene(new GameObject("GateMarker"), ownedScene);
            var failed = new FailLease(new SceneLease(ownedScene)) { Failures = 1 };
            var rollback = typeof(YooAssetService).GetMethod("RollbackSceneAsync", Private, null, new[] { typeof(ILoadedScene) }, null);
            await MustFailWithIo((Task)rollback.Invoke(archive, new object[] { failed }));
            Assert.That(YooLifeProbe.Field(archive, "resourceCleanup"), Is.Null);
            Assert.That(((IDictionary)YooLifeProbe.Field(archive, "sceneRollbacks")).Count, Is.EqualTo(1));
            Assert.That(ownedScene.isLoaded, Is.True);
            probe.Report["scope"] = "Real parent/CreateArchive child and fixture-owned real Scene with one decorated unload failure; child uninitialized to expose SDK-entry errors without a hanging native archive load.";
            probe.Report["requestAboutToStart"] = true;
            probe.Save();
            var request = archive.LoadAdditiveAsync("battle/online-scene", CancellationToken.None);
            var cleanup = (Task)YooLifeProbe.Field(archive, "resourceCleanup");
            Assert.That(cleanup, Is.Not.Null);
            Assert.That(cleanup.IsCompleted, Is.False, "Parent close must happen during cleanup's initial yield.");
            // No await between triggering cleanup and closing its parent.
            probe.Service.Dispose();
            var afterClose = SdkQueues();
            await YooLifeProbe.Frames(3);
            var afterWait = SdkQueues();
            probe.Report["sdkQueuesImmediatelyAfterParentClose"] = afterClose;
            probe.Report["sdkQueuesAfterGateResumes"] = afterWait;
            probe.Report["cleanupCompletedAfterParentClose"] = cleanup.IsCompleted;
            probe.Report["requestCompletedAfterParentClose"] = request.IsCompleted;
            probe.Report["requestErrorAfterParentClose"] = request.IsFaulted ? request.Exception.GetBaseException().GetType().FullName : null;
            probe.Report["unloadCallsAtParentCloseCheck"] = failed.Calls;
            probe.Save();
            Assert.That(request.IsCompleted, Is.True);
            Assert.That(request.IsFaulted, Is.True);
            Assert.That(request.Exception.GetBaseException(), Is.TypeOf<ObjectDisposedException>(), "The resumed cleanup gate must recheck its parent before package initialization/address/scene SDK code.");
            Assert.That(JToken.DeepEquals(afterClose, afterWait), Is.True, "No SDK request may be queued after parent shutdown.");
            Assert.That(failed.Calls, Is.EqualTo(1), "The close happened before cleanup retried the fixture's scene.");
            try { await request; }
            catch (ObjectDisposedException) { }
            probe.Report["status"] = "PassedParentCloseDuringRollbackGate"; probe.Save();
        }

        private static async Task MustFailWithIo(Task task)
        {
            await YooLifeProbe.Until(() => task.IsCompleted);
            Assert.That(task.IsFaulted, Is.True, "A failed rollback must not report completed cleanup.");
            Assert.That(task.Exception.GetBaseException(), Is.TypeOf<IOException>());
            try { await task; }
            catch (IOException) { }
        }
    }
}
#endif
