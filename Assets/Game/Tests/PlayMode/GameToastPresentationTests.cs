#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Threading;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Tests
{
    public sealed class GameToastPresentationTests
    {
        // The authored 76.49998 at 1080 design height round-trips through a
        // world-space Canvas and Notice's AspectRatioFitter. Check both axes
        // to one thousandth of a design pixel, including the computed rest.
        private static void AssertAtRest(Toast fixture, Vector2 expected)
        {
            var actual = fixture.Content.anchoredPosition;
            var layout = fixture.View.Message.transform.parent.GetComponent<ToastLayout>();
            Assert.That(actual.x, Is.EqualTo(expected.x).Within(.001f));
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(.001f));
            Assert.That(actual.x, Is.EqualTo(layout.BasePosition.x).Within(.001f));
            Assert.That(actual.y, Is.EqualTo(layout.BasePosition.y).Within(.001f));
        }

        [Test]
        public void TheSharedToastKeepsCautionsOriginalSizeAndMessagePositionAt1080DesignHeight()
        {
            using var fixture = new Toast();
            fixture.Binder.Show("已保存", fixture.Owner);
            Canvas.ForceUpdateCanvases();
            var artwork = fixture.View.Message.transform.parent.GetComponentInChildren<UnityEngine.UI.Image>().rectTransform;
            var messageCenter = artwork.InverseTransformPoint(fixture.View.Message.rectTransform.TransformPoint(fixture.View.Message.rectTransform.rect.center));
            Assert.That(artwork.rect.width, Is.EqualTo(936).Within(.2f), "caution.csb uses a 624x140 PNG at 720 design height; 1080 translates by 1.5.");
            Assert.That(artwork.rect.height, Is.EqualTo(210).Within(.2f));
            Assert.That(messageCenter.y - artwork.rect.yMin, Is.EqualTo(117).Within(.2f), "Text center is 78 source units above the PNG bottom, rather than at 56.75% of its height from the top.");
            fixture.Binder.Hide();
            var corners = new Vector3[4];
            artwork.GetWorldCorners(corners);
            var root = (RectTransform)fixture.Root.transform;
            Assert.That(root.InverseTransformPoint(corners[0]).y - root.rect.yMin, Is.EqualTo(-28.5f).Within(.2f), "The original background extends nineteen source units below the viewport.");
            var opacity = fixture.Root.GetComponent<CanvasGroup>();
            Assert.That(opacity, Is.Not.Null);
            Assert.That(opacity.ignoreParentGroups, Is.False, "The toast must still obey its owning page's CanvasGroup fade and visibility.");
            Assert.That(opacity.blocksRaycasts, Is.False);
        }

        [Test]
        public void ToastIsAboveANewerScrimWithoutLeavingTheOwnerOrInterceptingInput()
        {
            using var fixture = new Toast();
            var root = fixture.Root.transform;
            var owner = root.parent;
            var scrim = new GameObject(NodeLabel.Format("Late scrim"), typeof(RectTransform), typeof(UnityEngine.UI.Image));
            scrim.transform.SetParent(owner, false);
            fixture.Binder.Show("已变更为批量选择。", fixture.Owner);
            Assert.That(root.parent, Is.SameAs(owner));
            Assert.That(root.GetSiblingIndex(), Is.GreaterThan(scrim.transform.GetSiblingIndex()));
            Assert.That(fixture.View.Opacity.blocksRaycasts, Is.False);
            Assert.That(fixture.View.Opacity.ignoreParentGroups, Is.False);
            scrim.transform.SetAsLastSibling();
            fixture.Binder.Show("已保存", fixture.Owner);
            Assert.That(root.GetSiblingIndex(), Is.GreaterThan(scrim.transform.GetSiblingIndex()));
        }

        [Test]
        public void ToastInkMatchesTheSteadySelectionCaptionInTheRecording()
        {
            using var fixture = new Toast();
            fixture.Binder.Show("已变更为批量选择。", fixture.Owner);
            // 2348 x 1320, 155.35 s and 155.75 s. 99th percentile of each
            // displayed channel within [993,1370) x [1196,1241), full RGB.
            Color32 ink = fixture.View.Message.color;
            Assert.That((int)ink.g, Is.EqualTo(152).Within(3));
            Assert.That((int)ink.b, Is.EqualTo(223).Within(3));
            Assert.That((int)ink.r, Is.EqualTo(98).Within(3));
            Assert.That(ink.a, Is.EqualTo(255));
        }

        [Test]
        public void ResizingDuringTheRisePreservesTheOffsetAndUsesTheNewRestingPosition()
        {
            using var fixture = new Toast();
            var layout = fixture.View.Message.transform.parent.GetComponent<ToastLayout>();
            var root = (RectTransform)fixture.Root.transform;
            fixture.Binder.Show("已保存", fixture.Owner);
            float displacement = fixture.Content.anchoredPosition.y - layout.BasePosition.y;
            Assert.That(displacement, Is.LessThan(-1f));
            root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, 900);
            layout.EnsureLayout();
            Assert.That(layout.BasePosition.y, Is.EqualTo(63.75f).Within(.001f));
            Assert.That(fixture.Content.anchoredPosition.y - layout.BasePosition.y,
                Is.EqualTo(displacement).Within(.001f));
            fixture.Binder.Hide();
            AssertAtRest(fixture, new Vector2(0, 63.75f));
        }

        [UnityTest]
        public IEnumerator ANewToastRisesFromBelowAndSettlesWithoutMovingItsMessageInsideTheArtwork()
        {
            using var fixture = new Toast();
            Vector2 rest = fixture.Content.anchoredPosition;
            Vector2 message = fixture.View.Message.rectTransform.anchoredPosition;
            fixture.Binder.Show("已保存", fixture.Owner);
            Assert.That(fixture.Content.anchoredPosition.y, Is.LessThan(rest.y - 10), "The original toast rises as one artwork group instead of appearing at its final position.");
            yield return new WaitForSecondsRealtime(.32f);
            Assert.That(fixture.Content.anchoredPosition.y, Is.EqualTo(rest.y).Within(.25f));
            Assert.That(fixture.View.Message.rectTransform.anchoredPosition, Is.EqualTo(message), "Do not animate the text separately from its original blue decoration.");
            Assert.That(fixture.Root.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator AToastFadesInPlaceAfterItsSteadySecondAndResetsItsPresentationWhenHidden()
        {
            using var fixture = new Toast();
            Vector2 rest = fixture.Content.anchoredPosition;
            fixture.Binder.Show("已保存", fixture.Owner);
            yield return new WaitForSecondsRealtime(.40f);
            Assert.That(fixture.Alpha, Is.EqualTo(1).Within(.01f));
            yield return new WaitForSecondsRealtime(1.06f);
            Assert.That(fixture.Root.activeSelf, Is.True, "The fade must be visible before the toast is hidden.");
            Assert.That(fixture.Alpha, Is.InRange(.05f, .95f), "At about 1.46 seconds the reference is already fading, not waiting two seconds then switching off.");
            Assert.That(fixture.Content.anchoredPosition.y, Is.EqualTo(rest.y).Within(.25f), "Exit fades in place; the lower line in the original belongs to the underlying page.");
            yield return new WaitForSecondsRealtime(.40f);
            Assert.That(fixture.Root.activeSelf, Is.False);
            Assert.That(fixture.Alpha, Is.EqualTo(1).Within(.01f), "Hide must reset opacity so the next trigger does not inherit the old fade.");
            AssertAtRest(fixture, rest);
        }

        [UnityTest]
        public IEnumerator ReplacingTheToastRestartsItsRiseAndUsesUnscaledTime()
        {
            float previous = Time.timeScale;
            using var fixture = new Toast();
            Vector2 rest = fixture.Content.anchoredPosition;
            try
            {
                Time.timeScale = 0;
                fixture.Binder.Show("第一条提示", fixture.Owner);
                yield return new WaitForSecondsRealtime(.65f);
                fixture.Binder.Show("已保存", fixture.Owner);
                Assert.That(fixture.View.Message.text, Is.EqualTo("已保存"));
                Assert.That(fixture.Content.anchoredPosition.y, Is.LessThan(rest.y - 10));
                yield return new WaitForSecondsRealtime(.32f);
                Assert.That(fixture.Content.anchoredPosition.y, Is.EqualTo(rest.y).Within(.25f));
                yield return new WaitForSecondsRealtime(.92f);
                Assert.That(fixture.Root.activeSelf, Is.True, "The first trigger's old dismissal must not close the replacement.");
                yield return new WaitForSecondsRealtime(.60f);
                Assert.That(fixture.Root.activeSelf, Is.False, "A zero game time scale must not freeze a UI toast.");
            }
            finally { Time.timeScale = previous; }
        }

        [UnityTest]
        public IEnumerator EachTriggerLeasesOneSharedPopupClipAndOwnerCancellationReleasesIt()
        {
            int acquired = 0, released = 0;
            string clip = null;
            UiAudioPlayback.AcquireClipLease = audio =>
            {
                acquired++;
                clip = global::AstralOath.Client.Common.SourceAssetKey.Of(audio);
                return () => released++;
            };
            using var fixture = new Toast();
            try
            {
                fixture.Binder.Show("已保存", fixture.Owner);
                Assert.That(acquired, Is.EqualTo(1), "The generic popup itself owns its popup cue; it cannot depend on whether the caller clicked a button.");
                Assert.That(clip, Is.EqualTo("UiBlocked"), "The existing clip has PCM identical to the original baloon_message sample.");
                fixture.Binder.Show("再次保存", fixture.Owner);
                Assert.That(acquired, Is.EqualTo(2), "Replacing a message must start its own single cue.");
                fixture.Owner.Dispose();
                Assert.That(fixture.Root.activeSelf, Is.False);
                yield return new WaitForSecondsRealtime(.30f);
                Assert.That(released, Is.EqualTo(acquired), "Cancellation must fade/release all cue leases, including the replaced cue.");
            }
            finally { UiAudioPlayback.AcquireClipLease = null; }
        }

        [UnityTest]
        public IEnumerator CancellingDuringTheRiseCannotResurrectTheToastFromAnOldContinuation()
        {
            using var fixture = new Toast();
            fixture.Binder.Show("已保存", fixture.Owner);
            yield return null;
            fixture.Owner.Dispose();
            Assert.That(fixture.Root.activeSelf, Is.False);
            yield return new WaitForSecondsRealtime(.35f);
            Assert.That(fixture.Root.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator ParentTokenCancellationHidesAndResetsTheToastWithoutDisposingItsOwner()
        {
            int acquired = 0, released = 0;
            UiAudioPlayback.AcquireClipLease = _ => { acquired++; return () => released++; };
            using var parent = new CancellationTokenSource();
            using var fixture = new Toast(parent.Token);
            Vector2 rest = fixture.Content.anchoredPosition;
            bool ownerDisposed = false;
            fixture.Owner.Add(() => ownerDisposed = true);
            try
            {
                fixture.Binder.Show("已保存", fixture.Owner);
                Assert.That(acquired, Is.EqualTo(1));
                yield return null;
                parent.Cancel();
                yield return null;
                yield return null;
                Assert.That(ownerDisposed, Is.False, "Cancelling a linked parent token must be tested separately from disposing the owner scope.");
                Assert.That(fixture.Root.activeSelf, Is.False, "The cancelled animation must dismiss its current toast instead of freezing the visible artwork.");
                AssertAtRest(fixture, rest);
                Assert.That(fixture.Alpha, Is.EqualTo(1).Within(.01f));
                yield return new WaitForSecondsRealtime(.30f);
                Assert.That(released, Is.EqualTo(acquired), "Parent cancellation must release the popup clip while the owner scope remains alive.");
                Assert.That(ownerDisposed, Is.False);
                LogAssert.NoUnexpectedReceived();
            }
            finally { UiAudioPlayback.AcquireClipLease = null; }
        }

        [UnityTest]
        public IEnumerator DestroyingTheViewDuringItsRiseReleasesItsSoundEvenWhileTheParentScopeRemainsAlive()
        {
            int acquired = 0, released = 0;
            UiAudioPlayback.AcquireClipLease = _ => { acquired++; return () => released++; };
            using var fixture = new Toast();
            try
            {
                fixture.Binder.Show("已保存", fixture.Owner);
                Assert.That(acquired, Is.EqualTo(1));
                Object.Destroy(fixture.Root);
                yield return new WaitForSecondsRealtime(.35f);
                Assert.That(fixture.Root == null, Is.True);
                Assert.That(released, Is.EqualTo(acquired), "The destroyed view must not retain an audio lease until its still-live parent scope closes.");
                LogAssert.NoUnexpectedReceived();
            }
            finally { UiAudioPlayback.AcquireClipLease = null; }
        }

        [UnityTest]
        public IEnumerator CaptureSharedToastFramesWhenRequested()
        {
            string requested = Environment.GetEnvironmentVariable("ASTRAL_GAME_TOAST_CAPTURE");
            if (string.IsNullOrWhiteSpace(requested))
                Assert.Ignore("Optional visual evidence: set ASTRAL_GAME_TOAST_CAPTURE to a directory under this project's .artifacts.");
            string project = Directory.GetParent(Application.dataPath).FullName;
            string artifacts = Path.GetFullPath(Path.Combine(project, ".artifacts")) + Path.DirectorySeparatorChar;
            string output = Path.GetFullPath(Path.IsPathRooted(requested) ? requested : Path.Combine(project, requested));
            Assert.That(output.StartsWith(artifacts, StringComparison.OrdinalIgnoreCase), Is.True,
                "Capture output must remain under this project's .artifacts directory.");
            Directory.CreateDirectory(output);

            using var fixture = new Toast();
            var canvas = fixture.Root.GetComponentInParent<Canvas>();
            foreach (var child in canvas.GetComponentsInChildren<Transform>(true)) child.gameObject.layer = 30;
            var cameraRoot = new GameObject(NodeLabel.Format("ToastCaptureCamera"), typeof(Camera));
            var camera = cameraRoot.GetComponent<Camera>();
            var target = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { name = "ToastCaptureTarget" };
            var readback = new Texture2D(1920, 1080, TextureFormat.RGBA32, false) { name = "ToastCaptureReadback" };
            double[] sampleTimes = { 0, .08, .16, .25, .9, 1.35, 1.6, 1.8 };
            var pixels = new Color32[sampleTimes.Length][];
            var frames = new ToastCaptureFrame[sampleTimes.Length];
            const string prefabPath = "Assets/Game/Common/Res/Prefab/GameToast.prefab";
            var receipt = new ToastCaptureReceipt
            {
                Context = "Controlled Common GameToast prefab on a plain background. No real account, Home page, save request, or Player capture.",
                Message = "已保存",
                Width = 1920,
                Height = 1080,
                UnityVersion = Application.unityVersion,
                GraphicsDevice = SystemInfo.graphicsDeviceName,
                PrefabPath = prefabPath,
                PrefabGuid = AssetDatabase.AssetPathToGUID(prefabPath),
                PrefabSha256 = CaptureHash(prefabPath),
                ViewSha256 = CaptureHash("Assets/Game/Common/GameToast.cs"),
                BinderSha256 = CaptureHash("Assets/Game/Common/GameToastBinder.cs"),
                CaptureTestSha256 = CaptureHash("Assets/Game/Tests/PlayMode/GameToastPresentationTests.cs"),
                Frames = frames
            };
            try
            {
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color32(22, 29, 41, 255);
                camera.cullingMask = 1 << 30;
                camera.orthographic = true;
                camera.orthographicSize = 540;
                camera.nearClipPlane = .1f;
                camera.farClipPlane = 100;
                camera.transform.position = new Vector3(0, 0, -10);
                camera.targetTexture = target;
                canvas.worldCamera = camera;
                Assert.That(target.Create(), Is.True, "The evidence must be rendered through a real Camera and RenderTexture.");
                double started = Time.realtimeSinceStartupAsDouble;
                fixture.Binder.Show(receipt.Message, fixture.Owner);
                for (int index = 0; index < sampleTimes.Length; index++)
                {
                    while (Time.realtimeSinceStartupAsDouble - started < sampleTimes[index]) yield return null;
                    Canvas.ForceUpdateCanvases();
                    var frame = new ToastCaptureFrame
                    {
                        File = "Frame" + index.ToString("000", System.Globalization.CultureInfo.InvariantCulture) + ".png",
                        TargetSeconds = sampleTimes[index],
                        ActualSeconds = Time.realtimeSinceStartupAsDouble - started,
                        Alpha = fixture.Alpha,
                        RootActive = fixture.Root.activeInHierarchy,
                        PositionX = fixture.Content.anchoredPosition.x,
                        PositionY = fixture.Content.anchoredPosition.y
                    };
                    var previous = RenderTexture.active;
                    try
                    {
                        camera.Render();
                        RenderTexture.active = target;
                        readback.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0, false);
                        pixels[index] = readback.GetPixels32();
                    }
                    finally { RenderTexture.active = previous; }
                    frame.ReadbackFinishedSeconds = Time.realtimeSinceStartupAsDouble - started;
                    frames[index] = frame;
                }

                // PNG encoding and disk writes happen only after every time sample was read.
                // The receipt retains actual render times instead of claiming the targets were exact.
                for (int index = 0; index < frames.Length; index++)
                {
                    readback.SetPixels32(pixels[index]);
                    byte[] encoded = readback.EncodeToPNG();
                    string file = Path.Combine(output, frames[index].File);
                    File.WriteAllBytes(file, encoded);
                    frames[index].Sha256 = CaptureHash(file);
                }
                File.WriteAllText(Path.Combine(output, "CaptureReceipt.json"), JsonUtility.ToJson(receipt, true));
                Assert.That(frames.Length, Is.EqualTo(8));
                Assert.That(frames[0].RootActive, Is.True);
                Assert.That(frames[7].RootActive, Is.False, "At 1.8 seconds the actual shared Binder must already have hidden the toast.");
                Debug.Log("ASTRAL_TOAST_CAPTURE " + output);
            }
            finally
            {
                camera.targetTexture = null;
                canvas.worldCamera = null;
                target.Release();
                Object.Destroy(target);
                Object.Destroy(readback);
                Object.Destroy(cameraRoot);
            }
        }

        private static string CaptureHash(string file)
        {
            using var hash = System.Security.Cryptography.SHA256.Create();
            return BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(file))).Replace("-", "").ToLowerInvariant();
        }

        [Serializable]
        private sealed class ToastCaptureReceipt
        {
            public string Context, Message, UnityVersion, GraphicsDevice;
            public int Width, Height;
            public string PrefabPath, PrefabGuid, PrefabSha256, ViewSha256, BinderSha256, CaptureTestSha256;
            public ToastCaptureFrame[] Frames;
        }

        [Serializable]
        private sealed class ToastCaptureFrame
        {
            public string File, Sha256;
            public double TargetSeconds, ActualSeconds, ReadbackFinishedSeconds;
            public float Alpha, PositionX, PositionY;
            public bool RootActive;
        }

        private sealed class Toast : IDisposable
        {
            private readonly GameObject canvas;
            internal readonly GameObject Root;
            internal readonly GameToast View;
            internal readonly GameToastBinder Binder;
            internal readonly BindingScope Owner;
            internal readonly RectTransform Content;
            internal float Alpha
            {
                get
                {
                    var opacity = Root.GetComponent<CanvasGroup>();
                    return opacity ? opacity.alpha : 1f;
                }
            }

            internal Toast(CancellationToken parent = default)
            {
                Owner = new BindingScope(parent);
                canvas = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("ToastPresentationTest"), typeof(RectTransform), typeof(Canvas), typeof(AudioListener));
                canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
                ((RectTransform)canvas.transform).sizeDelta = new Vector2(1920, 1080);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Game/Common/Res/Prefab/GameToast.prefab");
                Assert.That(prefab, Is.Not.Null);
                Root = Object.Instantiate(prefab, canvas.transform, false);
                var root = (RectTransform)Root.transform;
                root.anchorMin = Vector2.zero;
                root.anchorMax = Vector2.one;
                root.offsetMin = root.offsetMax = Vector2.zero;
                View = GameToast.ForInstance(Root);
                Content = (RectTransform)View.Message.transform.parent.parent;
                Binder = new GameToastBinder(View);
                Canvas.ForceUpdateCanvases();
            }

            public void Dispose()
            {
                Owner.Dispose();
                Binder.Hide();
                Object.Destroy(canvas);
            }
        }
    }
}
#endif
