using System;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Bootstrap;
using AstralOath.Client.Common;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace AstralOath.Client.Tests.PlayMode
{
    public sealed class EntryScreenTests
    {
        // 无参数，返回 void。模拟从横屏拖到窄分屏、系统报空安全区，再拖回全屏。
        [Test]
        public void SplitWindowUpdatesCanvasAndSafeArea()
        {
            var root = new GameObject("Split", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler));
            try
            {
                var scaler = root.GetComponent<UnityEngine.UI.CanvasScaler>();
                scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920, 1080);
                scaler.matchWidthOrHeight = 1f;
                var panel = new GameObject("Safe", typeof(RectTransform)).GetComponent<RectTransform>();
                panel.SetParent(root.transform, false);
                var layout = panel.gameObject.AddComponent<SafeAreaLayout>();
                var apply = typeof(SafeAreaLayout).GetMethod("ApplyWindow", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.That(apply, Is.Not.Null);
                void Resize(int w, int h, Rect safe) => apply.Invoke(layout, new object[] { new Vector2Int(w, h), safe, true });
                Resize(2200, 1080, new Rect(40, 0, 2160, 1080));
                Assert.That(panel.anchorMin.x, Is.EqualTo(40f / 2200).Within(.0001f));
                Resize(740, 960, new Rect(0, 0, 2200, 1080));
                Assert.That(scaler.screenMatchMode, Is.EqualTo(UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand));
                Assert.That(panel.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(panel.anchorMax, Is.EqualTo(Vector2.one));
                Resize(740, 960, new Rect(0, 24, 740, 910));
                Assert.That(panel.anchorMin.y, Is.EqualTo(24f / 960).Within(.0001f));
                Assert.That(panel.anchorMax.y, Is.EqualTo(934f / 960).Within(.0001f));
                Resize(0, 0, Rect.zero);
                Assert.That(panel.anchorMin.y, Is.EqualTo(24f / 960).Within(.0001f));
                Resize(1200, 620, Rect.zero);
                Assert.That(panel.anchorMin, Is.EqualTo(Vector2.zero));
                Assert.That(panel.anchorMax, Is.EqualTo(Vector2.one));
                Resize(2400, 1080, new Rect(50, 0, 2310, 1080));
                Assert.That(panel.anchorMax.x, Is.EqualTo(2360f / 2400).Within(.0001f));
                Assert.That(panel.offsetMax.sqrMagnitude + panel.offsetMin.sqrMagnitude, Is.LessThan(.001f));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [TestCase(0L, 0L, "App:0.4.2  R:--")]
        [TestCase(0L, 86L, "App:0.4.2  R:86")]
        [TestCase(83L, 86L, "App:0.4.2  R:86")]
        [TestCase(83L, 0L, "App:0.4.2  R:83")]
        public void InitialLabelPrefersInstalledReleaseToBundledPlaceholder(long bundled, long active, string expected)
        {
            var method = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryFlow")
                .GetMethod("InitialVersion", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);
            Assert.AreEqual(expected, method.Invoke(null, new object[] { "0.4.2", bundled, active }));
        }

        [TestCase(85, 86, true)]
        [TestCase(86, 86, false)]
        [TestCase(86, 85, false)]
        [TestCase(0, 0, false)]
        public void ReleaseNoticeOnlyAdvancesAfterAnAcknowledgedVersion(int seen, int current, bool show)
        {
            var method = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryFlow")
                .GetMethod("ShouldShowNotes", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.NotNull(method);
            Assert.AreEqual(show, method.Invoke(null, new object[] { (long)seen,(long)current }));
        }

        [UnityTest]
        public IEnumerator VerifiedUpdateWaitsForRestartConfirmation()
        {
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Restart test canvas"), typeof(RectTransform), typeof(Canvas));
            try
            {
                var type = typeof(FoundationBootstrap).Assembly.GetType("AstralOath.Client.Bootstrap.EntryScreen");
                Assert.That(type, Is.Not.Null);
                var showRestart = type.GetMethod("ShowRestartAsync");
                Assert.That(showRestart, Is.Not.Null);
                using var screen = (IDisposable)Activator.CreateInstance(type,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new object[] { canvas.transform, null }, null);
                var prompt = (Task)showRestart.Invoke(screen, new object[] { CancellationToken.None });
                Assert.That(prompt.IsCompleted, Is.False);
                var message = Array.Find(canvas.GetComponentsInChildren<GameText>(),
                    candidate => candidate.name == global::AstralOath.Client.Core.NodeLabel.Format("Restart instructions"));
                Assert.That(message?.text, Does.Contain("重新打开"));
                var confirm = Array.Find(canvas.GetComponentsInChildren<GameButton>(),
                    candidate => candidate.name == global::AstralOath.Client.Core.NodeLabel.Format("Quit after hot update"));
                Assert.That(confirm, Is.Not.Null);
                confirm.onClick.Invoke();
                Assert.That(prompt.IsCompletedSuccessfully, Is.True);
                Assert.That(confirm.IsInteractable(), Is.False);
                yield return null;
            }
            finally { UnityEngine.Object.Destroy(canvas); }
        }

        [UnityTest]
        public IEnumerator PatchCancellationDoesNotAcceptDownloadAndHiddenScreenCancelsPendingPrompt()
        {
            var canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Test canvas"), typeof(RectTransform), typeof(Canvas));
            try
            {
                var type = typeof(FoundationBootstrap).Assembly.GetType(
                    "AstralOath.Client.Bootstrap.EntryScreen");
                Assert.That(type, Is.Not.Null, "The update prompt belongs in the stable startup assembly.");
                using var screen = (IDisposable)Activator.CreateInstance(type,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, new object[] { canvas.transform, null }, null);
                var consent = type.GetMethod("ConfirmDownloadAsync");
                var prompt = (Task<bool>)consent.Invoke(screen, new object[] { 1048576L, CancellationToken.None });
                Assert.That(prompt.IsCompleted, Is.False);

                GameButton cancel = Array.Find(canvas.GetComponentsInChildren<GameButton>(),
                    candidate => candidate.name == global::AstralOath.Client.Core.NodeLabel.Format("Cancel download"));
                Assert.That(cancel, Is.Not.Null);
                cancel.onClick.Invoke();
                cancel.onClick.Invoke();
                Assert.That(prompt.Result, Is.False);
                yield return null;

                var local = (Task<bool>)consent.Invoke(screen, new object[] { 1048576L, CancellationToken.None });
                GameButton import = Array.Find(canvas.GetComponentsInChildren<GameButton>(),
                    candidate => candidate.name == global::AstralOath.Client.Core.NodeLabel.Format("Import package"));
                Assert.That(import, Is.Not.Null);
                import.onClick.Invoke();
                Assert.That(local.Result, Is.True);
                Assert.That(type.GetProperty("ImportSelected").GetValue(screen), Is.True);
                yield return null;
                var next = (Task<bool>)consent.Invoke(screen, new object[] { 1048576L, CancellationToken.None });
                Assert.That(type.GetProperty("ImportSelected").GetValue(screen), Is.False);
                Assert.That(next.IsCompleted, Is.False);
                type.GetMethod("Hide").Invoke(screen, null);
                Assert.That(next.IsCanceled, Is.True);
                Assert.That(canvas.GetComponentsInChildren<GameButton>(), Is.Empty);
            }
            finally { UnityEngine.Object.Destroy(canvas); }
        }
    }
}
