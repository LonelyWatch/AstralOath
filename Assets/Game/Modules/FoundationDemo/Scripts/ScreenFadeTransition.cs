using System;
using System.Threading;
using System.Threading.Tasks;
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

        internal Task RunAsync(Func<Task> swap, CancellationToken request) => SwapAsync(swap, request, true);

        // Short page changes cover only the work itself. Never put a fixed timer in front of IO.
        internal Task RunCoveredAsync(Func<Task> swap, CancellationToken request) => SwapAsync(swap, request, false);

        private async Task SwapAsync(Func<Task> swap, CancellationToken request, bool animate)
        {
            using var beforeSwap = CancellationTokenSource.CreateLinkedTokenSource(request, lifetime);
            await gate.WaitAsync(beforeSwap.Token);
            var input = EventSystem.current;
            var previous = input ? input.currentSelectedGameObject : null;
            try
            {
                beforeSwap.Token.ThrowIfCancellationRequested();
                curtain.alpha = animate ? 0f : 1f;
                curtain.gameObject.SetActive(true);
                if (input) input.SetSelectedGameObject(curtain.gameObject);
                if (animate)
                {
                    await FadeAsync(0f, 1f, .24f, beforeSwap.Token);
                    // Draw the opaque frame before entering potentially synchronous view construction.
                    await Task.Yield();
                }
                beforeSwap.Token.ThrowIfCancellationRequested();
                await swap();
                // Swapping pages normally cancels the outgoing button's request token.
                if (animate) await FadeAsync(1f, 0f, .20f, lifetime);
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
            double start = Time.unscaledTimeAsDouble;
            bool drewIntermediate = false;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                float progress = (float)((Time.unscaledTimeAsDouble - start) / seconds);
                // A blocking upload can consume the entire fade between two Unity frames.
                // Keep one intermediate sample without restarting the elapsed-time clock.
                if (!drewIntermediate && progress >= 1f) progress = .5f;
                curtain.alpha = Mathf.Lerp(from, to, progress);
                if (progress >= 1f) return;
                if (progress > 0f) drewIntermediate = true;
                await Task.Yield();
            }
        }
    }
}
