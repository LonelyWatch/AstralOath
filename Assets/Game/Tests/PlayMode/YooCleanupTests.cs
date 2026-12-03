#if UNITY_EDITOR
using System;
using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.BattleScene;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class YooCleanupTests
    {
        private YooLifeProbe probe;
        [UnitySetUp]
        public IEnumerator Open()
        {
            probe = new YooLifeProbe(TestContext.CurrentContext.Test.Name);
            return Pump(probe.OpenAsync());
        }
        [UnityTearDown]
        public IEnumerator Close() => Pump(probe.CloseAsync());
        private static IEnumerator Pump(Task task)
        {
            while (!task.IsCompleted) yield return null;
            task.GetAwaiter().GetResult();
        }

        [UnityTest]
        public IEnumerator CleanupJoinsLateLoadAndProtectsLiveTextureWhileCallerCancels() => Pump(Check());
        private async Task Check()
        {
            using var live = new BindingScope(CancellationToken.None);
            var pack = await probe.Service.LoadAsync<BattleHeroAssets>("battle/roster/c1001", live);
            Texture2D texture = pack.model.pages[0];
            Assert.That(texture, Is.Not.Null);
            int instance = texture.GetInstanceID(), width = texture.width;
            IntPtr native = texture.GetNativeTexturePtr();
            Assert.That(native, Is.Not.EqualTo(IntPtr.Zero), "Run the live texture probe with Graphics.");
            probe.SetSimulateFrames(60);
            using var cancelled = new BindingScope(CancellationToken.None);
            var load = probe.Service.LoadAsync<TextAsset>(YooLifeProbe.Target, cancelled);
            await YooLifeProbe.Until(() => probe.FindTarget() != null && (bool)YooLifeProbe.Property(probe.FindTarget(), "IsLoading"));
            cancelled.Dispose();
            try { await load; Assert.Fail("Expected caller cancellation before real SDK completion."); }
            catch (OperationCanceledException) { }
            var maintenance = (IAssetCleanup)probe.Service;
            var cleanup = maintenance.CleanupAsync();
            Assert.That(maintenance.CleanupAsync(), Is.SameAs(cleanup), "One owner must join the same active cleanup.");
            using var waiter = new BindingScope(CancellationToken.None);
            var blocked = probe.Service.LoadAsync<TextAsset>(YooLifeProbe.Neighbor, waiter);
            Assert.That(blocked.IsCompleted, Is.False, "A new load must wait until cleanup finishes, even for a cached asset.");
            waiter.Dispose();
            try { await blocked; Assert.Fail("A cancelled waiting caller must return without cancelling maintenance."); }
            catch (OperationCanceledException) { }
            Assert.That(cleanup.IsCompleted, Is.False, "The native SDK's 60-frame load still belongs to its owner.");
            await YooLifeProbe.Wait(cleanup);
            Assert.That(probe.FindTarget(), Is.Null);
            Assert.That(probe.NeighborAlive, Is.True);
            Assert.That(pack && texture, Is.True);
            Assert.That(texture.GetInstanceID(), Is.EqualTo(instance));
            Assert.That(texture.width, Is.EqualTo(width));
            Assert.That(texture.GetNativeTexturePtr(), Is.EqualTo(native), "A live pack's texture must keep its existing native resource.");
            probe.Capture("LateCleanupFinishedLiveTextureProtected");
            probe.Report["status"] = "PassedSingleFlightCallerCancelAndLiveTexture";
            probe.Save();
        }
    }
}
#endif
