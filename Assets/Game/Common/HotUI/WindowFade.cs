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
        private bool curtain;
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

        // Only full-screen curtains need a visible ramp even after a blocking frame.
        // A normal panel or a time-coded effect must stay on its original clock.
        public static WindowFade ForCurtain(CanvasGroup surface, CancellationToken lifetime)
            => new WindowFade(surface, lifetime) { curtain = true };

        // A long upload can also happen halfway through a ramp. Limit the change on
        // every frame, then catch up to elapsed time without restarting the animation.
        public static float CurtainProgress(float previous, float elapsedFraction)
            => Mathf.Clamp(elapsedFraction, previous, Mathf.Min(1f, previous + 1f / 3f));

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
            bool smoothCurtain = curtain && !startRealtime.HasValue && seconds > 0f && from != target;
            float t = 0f;
            while (surface && mine == revision && !lifetime.IsCancellationRequested)
            {
                double now = startRealtime.HasValue ? Time.realtimeSinceStartupAsDouble : Time.unscaledTimeAsDouble;
                float elapsed = (float)((now - start) / seconds);
                t = smoothCurtain ? CurtainProgress(t, elapsed) : Mathf.Clamp01(elapsed);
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
