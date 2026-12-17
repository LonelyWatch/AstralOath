using System;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.FoundationDemo
{
    // Each opening owns its own coordinator. A notice or player card can therefore cover
    // another window without replacing that window's internal overlay or bindings.
    internal sealed class SocialPanel : IDisposable
    {
        private readonly BindingScope lifetime;
        private readonly WindowCoordinator windows;
        private readonly GameObject portal;
        private readonly SynchronizationContext context;
        private readonly WindowFade fade;
        private bool closing, presented;
        private CancellationTokenRegistration cancelled;
        private bool disposed;
        internal bool IsOpen => !disposed;
        internal CancellationToken Token => lifetime.Token;
        internal Transform Parent => portal.transform;

        internal SocialPanel(Transform parent, int sortingOrder, CancellationToken owner)
            : this(parent, sortingOrder, owner, true) { }

        internal SocialPanel(Transform parent, int sortingOrder, CancellationToken owner, bool fadePortal)
        {
            owner.ThrowIfCancellationRequested();
            context = SynchronizationContext.Current;
            lifetime = new BindingScope(owner);
            windows = new WindowCoordinator(lifetime.Token);
            lifetime.Add(windows.Dispose);
            portal = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Social window"), typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
            var rect = (RectTransform)portal.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var canvas = portal.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = sortingOrder;
            if (fadePortal)
                fade = WindowFade.ForPanel(portal.AddComponent<CanvasGroup>(),lifetime.Token);
            cancelled = owner.Register(() =>
            {
                if (context == null || context == SynchronizationContext.Current) Dispose();
                else context.Post(_ => Dispose(), null);
            });
        }

        internal async Task<T> CreateViewAsync<T>(UIViewRegistry registry, IAssetService assets, BindingScope scope) where T : UIPanelBase, new()
        {
            var view = await registry.CreateAsync<T>(assets, Parent, scope);
            if (fade != null) view.UseContainerTransition();
            return view;
        }

        internal async Task OpenAsync(Func<BindingScope, Task> open)
        {
            if (fade != null) Canvas.preWillRenderCanvases += Present;
            try { await windows.ShowPageAsync(open); Present(); }
            catch { Dispose(); throw; }
        }

        private void Present()
        {
            if (fade == null || presented || closing || disposed) return;
            foreach (Transform child in portal.transform)
            {
                if (!child.gameObject.activeInHierarchy) continue;
                presented = true;
                Canvas.preWillRenderCanvases -= Present;
                _ = fade.EnterAsync();
                break;
            }
        }

        internal async void Close()
        {
            if (closing || disposed) return;
            closing = true;
            if (fade != null && presented) await fade.ExitAsync();
            Dispose();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Canvas.preWillRenderCanvases -= Present;
            cancelled.Dispose();
            try { lifetime.Dispose(); }
            finally
            {
                // Remove input immediately; Destroy itself is deferred until the frame ends.
                if (portal) { portal.SetActive(false); UnityEngine.Object.Destroy(portal); }
            }
        }
    }
}
