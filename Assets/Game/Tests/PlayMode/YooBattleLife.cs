#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests
{
    public sealed class YooBattleLife
    {
        private YooLifeProbe probe;
        [UnitySetUp]
        public IEnumerator OpenOnlyTheFixturesOwnRuntime()
        {
            probe = new YooLifeProbe(TestContext.CurrentContext.Test.Name);
            return Pump(probe.OpenAsync());
        }
        [UnityTearDown]
        public IEnumerator CloseOnlyTheFixturesOwnRuntime() => probe == null ? Empty() : Pump(probe.CloseAsync());
        private static IEnumerator Empty() { yield break; }
        private IEnumerator Pump(Task pending)
        {
            while (!pending.IsCompleted) yield return null;
            if (pending.IsFaulted) { probe.Report["status"] = "Failed"; probe.Report["exception"] = pending.Exception.GetBaseException().ToString(); probe.Save(); }
            if (pending.IsCanceled) { probe.Report["status"] = "Cancelled"; probe.Save(); }
            pending.GetAwaiter().GetResult();
        }

        [UnityTest]
        public IEnumerator CancelledLoadingProviderDrainsAfterRealEditorLateCompletion() => Pump(CancelCore());

        [UnityTest]
        public IEnumerator ParentRuntimeCloseEndsArchiveLateCleanup() => Pump(ParentCloseCore());
        private async Task ParentCloseCore()
        {
            var type = typeof(AstralOath.Client.Bootstrap.YooAssetService);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static;
            var archive = (IDisposable)type.GetMethod("CreateArchive", flags).Invoke(null, new object[] { probe.Service });
            var nativePending = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var loads = (System.Collections.Generic.HashSet<Task>)type.GetField("cancelledLoads", flags).GetValue(archive);
            loads.Add(nativePending.Task);
            var drain = (Task)type.GetMethod("DrainCancelledLoadAsync", flags).Invoke(archive, new object[] { nativePending.Task });
            bool completedBeforeArchiveClose;
            try
            {
                probe.Service.Dispose();
                await YooLifeProbe.Frames(3);
                completedBeforeArchiveClose = drain.IsCompleted && loads.Count == 0;
                probe.Report["scope"] = "Actual parent and archive ownership, uncancellable completion-task seam; no archived native load or package-format claim.";
                probe.Report["parentCloseDrainedBeforeChildClose"] = completedBeforeArchiveClose;
                probe.Save();
            }
            finally { archive.Dispose(); }
            await YooLifeProbe.Wait(drain);
            Assert.That(completedBeforeArchiveClose, Is.True, "The parent runtime owns SDK destruction; a child's pending cleanup must stop even if no separate child Close was called.");
            probe.Report["status"] = "PassedParentCloseBoundary"; probe.Save();
        }
        private async Task CancelCore()
        {
            probe.SetSimulateFrames(60);
            using var scope = new BindingScope(CancellationToken.None);
            var pending = probe.Service.LoadAsync<UnityEngine.TextAsset>(YooLifeProbe.Target, scope);
            await YooLifeProbe.Until(() => probe.FindTarget() != null && (bool)YooLifeProbe.Property(probe.FindTarget(), "IsLoading"));
            object target = probe.FindTarget();
            Assert.That((int)YooLifeProbe.Property(target, "RefCount"), Is.EqualTo(1));
            var nativeDone = (Task)YooLifeProbe.Property(target, "Task");
            probe.Capture("TargetLoadingBeforeCancel");
            scope.Dispose();
            await YooLifeProbe.Until(() => pending.IsCompleted);
            try { await pending; Assert.Fail("Caller must cancel while the SDK is still loading."); }
            catch (OperationCanceledException) { }
            probe.Capture("CallerCancelled");
            Assert.That((int)YooLifeProbe.Property(target, "RefCount"), Is.EqualTo(0));
            Assert.That((bool)YooLifeProbe.Property(target, "IsLoading"), Is.True, "The deterministic SDK delay must prove cancellation before completion.");
            await YooLifeProbe.Wait(nativeDone);
            Assert.That(YooLifeProbe.Property(target, "Status").ToString(), Is.EqualTo("Succeed"), "A failed underlying load is not evidence of successful late completion.");
            await YooLifeProbe.Frames(8);
            probe.Capture("LateCompletionBeforeExplicitUnused");
            bool retained = probe.FindTarget() != null;
            probe.Report["targetRetainedAfterLateCompletion"] = retained;
            probe.Report["targetLateRefCount"] = retained ? (int)YooLifeProbe.Property(probe.FindTarget(), "RefCount") : 0;
            // Positive diagnostic control only: this does not add any product cleanup or global GC.
            await probe.PackageUnused();
            probe.Capture("OwnedPackageUnusedControl");
            Assert.That(probe.FindTarget(), Is.Null, "Owned SDK unused pass must remove the zero-ref target as a positive control.");
            Assert.That(probe.NeighborAlive, Is.True, "The unrelated live lease must stay usable.");
            probe.Report["positiveControlPassed"] = true; probe.Save();
            Assert.That(retained, Is.False, "Cancelled real SDK loading left a completed zero-reference provider until explicit package cleanup; inspect the saved receipt.");
            probe.Report["status"] = "PassedOwnershipChecks"; probe.Save();
        }

        [UnityTest]
        public IEnumerator RepeatedBattleExitReleasesSdkLeasesAndMeasuresTextureResidency() => Pump(RepeatCore());

        [UnityTest]
        public IEnumerator BattleExitReclaimsUnleasedEditorTextures() => Pump(TextureCore());
        private async Task TextureCore()
        {
            probe.SetSimulateFrames(1);
            var baseline = probe.Capture("TextureBaseline");
            var baselinePaths = ((JArray)baseline["textures"]).Select(row => (string)row["path"]).ToArray();
            const string sharedNumberAtlas = "Assets/Game/Modules/BattleScene/Res/Textures/Hud/Fonts/Epic7Num0.png";
            // TMP's process-wide font registry keeps this shared bitmap atlas.
            // Exact positive control found only this 127688-byte atlas retained;
            // never unload a shared font just to force a zero-texture counter.
            await probe.Cycle("TextureCycle", new[] { "c1001", "c1062", "c1005", "c1002" });
            await YooLifeProbe.Frames(8);
            var exited = probe.Capture("ExitedBeforeExplicitResourceControl");
            var retained = ((JArray)exited["textures"]).Select(row => (string)row["path"])
                .Except(baselinePaths).Where(path => path != sharedNumberAtlas).ToArray();
            // Diagnostic positive control in this isolated process, never an
            // artificial precondition for declaring the product exit successful.
            var unload = UnityEngine.Resources.UnloadUnusedAssets();
            await YooLifeProbe.Until(() => unload.isDone);
            await YooLifeProbe.Frames(2);
            var control = probe.Capture("ExplicitEditorResourceControl");
            var controlRetained = ((JArray)control["textures"]).Select(row => (string)row["path"])
                .Except(baselinePaths).Where(path => path != sharedNumberAtlas).ToArray();
            probe.Report["resourceGcDuringMeasurement"] = true;
            probe.Report["manualResourceControlOnlyAfterNormalExitSample"] = true;
            probe.Report["normalExitRetainedTexturePaths"] = new JArray(retained);
            probe.Report["controlRetainedTexturePaths"] = new JArray(controlRetained);
            probe.Report["sharedNumberAtlasException"] = sharedNumberAtlas;
            probe.Report["textureReclamationVerdict"] = "Exact baseline path set after scene exit, not a byte/VRAM threshold; explicit Resources control is diagnostic only.";
            probe.Save();
            Assert.That(controlRetained, Is.Empty, "Positive control must demonstrate these textures are truly unleased; otherwise investigate live roots before changing cleanup.");
            Assert.That(probe.NeighborAlive, Is.True);
            Assert.That(retained, Is.Empty, "Editor scene exit left unleased AssetDatabase textures resident until explicit resource cleanup.");
            probe.Report["status"] = "PassedExactTextureOwnership"; probe.Save();
        }
        private async Task RepeatCore()
        {
            probe.SetSimulateFrames(1);
            int baselineProviders = probe.Providers.Count, baselineLoaders = probe.Loaders.Count;
            var violations = new JArray();
            var rosters = new[]
            {
                new[] { "c1001", "c1062", "c1005", "c1002" },
                new[] { "c1001", "c1062", "c1005", "c1002" },
                new[] { "c1003", "c1004", "c1006", "c1007" },
                new[] { "c1003", "c1004", "c1006", "c1007" }
            };
            probe.Report["teamsPerCycle"] = new JArray(rosters.Select(heroes => new JObject
            { ["allies"] = new JArray(heroes), ["enemies"] = new JArray(heroes) }));
            for (int index = 0; index < rosters.Length; index++)
            {
                string label = "Cycle" + (index + 1);
                await probe.Cycle(label, rosters[index]);
                await YooLifeProbe.Frames(8);
                var sample = probe.Capture(label + "Exited");
                if ((int)sample["providerCount"] != baselineProviders || (int)sample["loaderCount"] != baselineLoaders ||
                    (int)sample["sceneHandles"] != 0 || (int)sample["sharedModelCache"] != 0 || !(bool)sample["neighborAlive"])
                    violations.Add(label + ": SDK/provider/model ownership did not return to its live-neighbor baseline.");
            }
            probe.Report["ownershipViolations"] = violations;
            probe.Report["textureReclamationVerdict"] = "Measurement only: exit samples now include production IAssetCleanup; no arbitrary native-size/VRAM threshold. Review A/A/B/B texture/process samples separately.";
            probe.Report["sceneMode"] = "Real staged scene and injected Yoo provider, local match only; no HTTP/authenticated arena or hearing acceptance.";
            probe.Save();
            Assert.That(violations, Is.Empty);
            probe.Report["status"] = "PassedOwnershipChecksTextureMeasurementOnly"; probe.Save();
        }
    }
}
#endif
