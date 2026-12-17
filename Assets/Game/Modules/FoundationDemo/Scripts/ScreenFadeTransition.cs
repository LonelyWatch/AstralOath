using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    // One curtain per navigation lifetime. Page binders continue receiving normal Unity updates.
    internal sealed class ScreenFadeTransition
    {
        private readonly CancellationToken lifetime;
        private readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        private readonly CanvasGroup curtain;

        internal ScreenFadeTransition(BindingScope owner)
        {
            lifetime = owner.Token;
            var root = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Home loading curtain"), typeof(RectTransform), typeof(Canvas),
                typeof(GraphicRaycaster), typeof(CanvasGroup), typeof(Image));
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            root.GetComponent<Image>().color = Color.black;
            curtain = root.GetComponent<CanvasGroup>();
            root.SetActive(false);
            owner.Add(() =>
            {
                if (!root) return;
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            });
        }

        internal Task RunAsync(Func<Task> swap, CancellationToken request) => SwapAsync(swap, request, false, null);

        // Start work on hidden assets immediately. Only replace the visible page once fully covered.
        internal Task RunCoveredAsync(Func<Task> swap, CancellationToken request, Func<CancellationToken, Task> prepare = null)
            => SwapAsync(swap, request, true, prepare);

        private async Task SwapAsync(Func<Task> swap, CancellationToken request, bool quick, Func<CancellationToken, Task> prepare)
        {
            using var beforeSwap = CancellationTokenSource.CreateLinkedTokenSource(request, lifetime);
            await gate.WaitAsync(beforeSwap.Token);
            var input = EventSystem.current;
            var previous = input ? input.currentSelectedGameObject : null;
            try
            {
                beforeSwap.Token.ThrowIfCancellationRequested();
                curtain.alpha = 0f;
                curtain.gameObject.SetActive(true);
                if (input) input.SetSelectedGameObject(curtain.gameObject);
                try
                {
                    var ready = prepare?.Invoke(beforeSwap.Token);
                    var dim = FadeAsync(0f, 1f, quick ? .10f : .25f, beforeSwap.Token);
                    if (ready != null) await Task.WhenAll(dim, ready);
                    else await dim;
                    // Long entries can synchronously construct an entire scene. Quick pages
                    // already stage their views and wait for the first render before revealing.
                    if (!quick) await Task.Yield();
                    beforeSwap.Token.ThrowIfCancellationRequested();
                    await swap();
                }
                finally
                {
                    // Closing the previous page normally cancels its button token. On a
                    // failed preparation, reveal the still-live previous page from this alpha.
                    if (curtain && !lifetime.IsCancellationRequested && curtain.alpha > 0f)
                    {
                        float darkness = QualitySettings.activeColorSpace == ColorSpace.Linear
                            ? 1f - Mathf.LinearToGammaSpace(1f - curtain.alpha) : curtain.alpha;
                        await FadeAsync(darkness, 0f, (quick ? .10f : .12f) * darkness, lifetime);
                    }
                }
            }
            finally
            {
                if (curtain)
                {
                    if (input && input.currentSelectedGameObject == curtain.gameObject)
                        input.SetSelectedGameObject(previous && previous.activeInHierarchy ? previous : null);
                    curtain.gameObject.SetActive(false);
                }
                gate.Release();
            }
        }

        private async Task FadeAsync(float from, float to, float seconds, CancellationToken token)
        {
            // The previous page can take most of a frame to dispose. Count only time
            // since the reveal actually started, not time spent tearing that page down.
            double start = Time.realtimeSinceStartupAsDouble;
            float progress = 0f;
            // The recording dims at a nearly constant rate in display space. In a linear
            // canvas a half-opaque black image still leaves about 74% display brightness.
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            int lastFrame = Time.frameCount;
            while (progress < 1f)
            {
                await Task.Yield();
                token.ThrowIfCancellationRequested();
                if (lastFrame == Time.frameCount) continue;
                lastFrame = Time.frameCount;
                progress = WindowFade.CurtainProgress(progress, (float)((Time.realtimeSinceStartupAsDouble - start) / seconds));
                float darkness = Mathf.Lerp(from, to, progress);
                curtain.alpha = linear ? 1f - Mathf.GammaToLinearSpace(1f - darkness) : darkness;
            }
        }
    }
}
