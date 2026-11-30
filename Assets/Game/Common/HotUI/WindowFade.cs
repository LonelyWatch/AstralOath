using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace AstralOath.Client.Common
{
    // One instance per opening. Reversing an entrance starts from the alpha already on screen.
    public sealed class WindowFade
    {
        private readonly CanvasGroup surface;
        private readonly CancellationToken lifetime;
        private readonly Action<float> opacityChanged;
        private int revision;
        private bool exiting;

        public WindowFade(CanvasGroup surface, CancellationToken lifetime, Action<float> opacityChanged = null)
        {
            this.surface = surface;
            this.lifetime = lifetime;
            this.opacityChanged = opacityChanged;
            surface.alpha = 0f;
            surface.interactable = true;
        }

        public Task<bool> EnterAsync(float seconds = .18f)
            => EnterAsync(seconds,null);

        public Task<bool> EnterAsync(float seconds, AnimationCurve opacityCurve)
        {
            exiting=false;
            surface.interactable = true;
            return AnimateAsync(1f, seconds, ++revision,opacityCurve);
        }

        public Task<bool> ExitAsync(float seconds = .16f)
        {
            exiting=true;
            surface.interactable = false;
            return AnimateAsync(0f, seconds, ++revision);
        }

        // A page owns this delegate. Subpanels reverse their fades independently.
        public static Func<GameObject, bool, Task<bool>> ForPanels(CancellationToken page)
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

        private async Task<bool> AnimateAsync(float target, float seconds, int mine, AnimationCurve opacityCurve=null)
        {
            float from = surface.alpha;
            double start = Time.unscaledTimeAsDouble;
            while (surface && mine == revision && !lifetime.IsCancellationRequested)
            {
                float t = Mathf.Clamp01((float)((Time.unscaledTimeAsDouble - start) / seconds));
                float progress=opacityCurve==null?Mathf.SmoothStep(0f,1f,t):opacityCurve.Evaluate(t);
                surface.alpha = Mathf.Lerp(from,target,progress);
                opacityChanged?.Invoke(surface.alpha);
                if (t >= 1f) return true;
                await Task.Yield();
            }
            return false;
        }
    }
}
