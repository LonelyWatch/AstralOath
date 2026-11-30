using System;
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

        public WindowFade(CanvasGroup surface, CancellationToken lifetime, Action<float> opacityChanged = null)
        {
            this.surface = surface;
            this.lifetime = lifetime;
            this.opacityChanged = opacityChanged;
            UIPanelBase.ProtectPanelPress(surface.gameObject);
            surface.alpha = 0f;
            surface.interactable = true;
        }

        public Task<bool> EnterAsync(float seconds = .18f)
            => EnterAsync(seconds,null);

        public Task<bool> EnterAsync(float seconds, AnimationCurve opacityCurve)
        {
            surface.interactable = true;
            return AnimateAsync(1f, seconds, ++revision,opacityCurve);
        }

        // A time-coded sequence may reach this view a frame after its authored cue.
        public Task<bool> EnterAtAsync(double startRealtime, float seconds, AnimationCurve opacityCurve = null)
        {
            surface.interactable = true;
            return AnimateAsync(1f, seconds, ++revision, opacityCurve, startRealtime);
        }

        public Task<bool> ExitAsync(float seconds = .16f)
        {
            surface.interactable = false;
            return AnimateAsync(0f, seconds, ++revision);
        }

        // A page owns this delegate. Subpanels reverse their fades independently.
        public static Func<GameObject, bool, Task<bool>> ForPanels(CancellationToken page)
            => new UIPanelBase.Panels(page).SetVisibleAsync;

        private async Task<bool> AnimateAsync(float target, float seconds, int mine, AnimationCurve opacityCurve=null,
            double? startRealtime = null)
        {
            float from = surface.alpha;
            double start = startRealtime ?? Time.unscaledTimeAsDouble;
            while (surface && mine == revision && !lifetime.IsCancellationRequested)
            {
                double now = startRealtime.HasValue ? Time.realtimeSinceStartupAsDouble : Time.unscaledTimeAsDouble;
                float t = Mathf.Clamp01((float)((now - start) / seconds));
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
