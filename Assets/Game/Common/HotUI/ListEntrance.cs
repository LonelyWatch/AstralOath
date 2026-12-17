using System.Threading.Tasks;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Common
{
    // Animate the viewport, never the scroll position or the pooled cards. A tab change
    // restores the old viewport synchronously, before a second opening can claim it.
    public sealed class ListEntrance
    {
        private readonly BindingScope owner;
        private RectTransform target;
        private CanvasGroup group;
        private Vector2 origin, applied;
        private float opacity;
        private bool blocksRaycasts;
        private int revision;

        public ListEntrance(BindingScope owner)
        {
            this.owner = owner;
            owner.Add(Stop);
        }

        public void Play(RectTransform viewport, Vector2 offset, float seconds, float initialOpacity = 1f)
        {
            Stop();
            if (!Application.isPlaying || owner.Token.IsCancellationRequested || !viewport ||
                !viewport.gameObject.activeInHierarchy || seconds <= 0f) return;
            target = viewport;
            origin = applied = viewport.anchoredPosition;
            if (!viewport.TryGetComponent(out group)) group = viewport.gameObject.AddComponent<CanvasGroup>();
            opacity = group.alpha;
            blocksRaycasts = group.blocksRaycasts;
            // ScrollRect measures pointer displacement in viewport space. A moving
            // viewport can otherwise turn even a stationary press into a scroll.
            if (offset != Vector2.zero) group.blocksRaycasts = false;
            _ = MoveAsync(revision, offset, seconds, Mathf.Clamp01(initialOpacity));
        }

        private async Task MoveAsync(int mine, Vector2 offset, float seconds, float initial)
        {
            double start = Time.unscaledTimeAsDouble;
            float progress = 0f;
            while (mine == revision && target && target.gameObject.activeInHierarchy && !owner.Token.IsCancellationRequested)
            {
                // A resize or layout pass may have replaced the last animated position.
                if (target.anchoredPosition != applied) origin = target.anchoredPosition;
                float remaining = (1f - progress) * (1f - progress);
                applied = origin + offset * remaining;
                target.anchoredPosition = applied;
                if (group) group.alpha = opacity * Mathf.Lerp(1f, initial, remaining);
                if (progress >= 1f) break;
                await Task.Yield();
                progress = WindowFade.CurtainProgress(progress, (float)((Time.unscaledTimeAsDouble - start) / seconds));
            }
            if (mine == revision) Stop();
        }

        public void Stop()
        {
            ++revision;
            if (target && target.anchoredPosition == applied) target.anchoredPosition = origin;
            if (group)
            {
                group.alpha = opacity;
                group.blocksRaycasts = blocksRaycasts;
            }
            target = null;
            group = null;
        }
    }
}
