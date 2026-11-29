using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AstralOath.Client.FoundationDemo
{
    // One instance per opening. Reversing an entrance starts from the alpha already on screen.
    internal sealed class WindowFade
    {
        private readonly CanvasGroup surface;
        private readonly CancellationToken lifetime;
        private int revision;
        private bool exiting;

        internal WindowFade(CanvasGroup surface, CancellationToken lifetime)
        {
            this.surface = surface;
            this.lifetime = lifetime;
            surface.alpha = 0f;
            surface.interactable = true;
        }

        internal Task<bool> EnterAsync()
        {
            exiting=false;
            surface.interactable = true;
            return AnimateAsync(1f, .18f, ++revision);
        }

        internal Task<bool> ExitAsync()
        {
            exiting=true;
            surface.interactable = false;
            return AnimateAsync(0f, .16f, ++revision);
        }

        // A page owns this delegate. Subpanels reverse their fades independently.
        internal static Func<GameObject, bool, Task<bool>> ForPanels(CancellationToken page)
        {
            var fades = new Dictionary<GameObject, WindowFade>();
            return (root, open) =>
            {
                if (!root || page.IsCancellationRequested) return Task.FromResult(false);
                if (!fades.TryGetValue(root, out var fade))
                {
                    var group = root.GetComponent<CanvasGroup>();
                    if (!group) group=root.AddComponent<CanvasGroup>();
                    fades.Add(root, fade = new WindowFade(group, page));
                }
                if (open && !fade.exiting && fade.surface.alpha >= 1f) fade.surface.alpha = 0f;
                return open ? fade.EnterAsync() : fade.ExitAsync();
            };
        }

        private async Task<bool> AnimateAsync(float target, float seconds, int mine)
        {
            float from = surface.alpha;
            double start = Time.unscaledTimeAsDouble;
            while (surface && mine == revision && !lifetime.IsCancellationRequested)
            {
                float t = Mathf.Clamp01((float)((Time.unscaledTimeAsDouble - start) / seconds));
                surface.alpha = Mathf.Lerp(from,target,Mathf.SmoothStep(0f,1f,t));
                if (t >= 1f) return true;
                await Task.Yield();
            }
            return false;
        }
    }
}
