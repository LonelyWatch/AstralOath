using System;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using UnityEngine;

namespace AstralOath.Client.Common
{
    public sealed class GameToastBinder
    {
        // Measured from the original 2026-11-28 recording, 20.817-22.546s.
        // The rise curve is a visual fit; the original runtime script is unavailable.
        private const double EntrySeconds = .25, HoldSeconds = 1, ExitSeconds = .5;
        private readonly GameToast view;
        private readonly RectTransform content;
        private readonly CanvasGroup opacity;
        private readonly AudioSource settings;
        private Vector2 rest;
        private readonly ToastLayout layout;
        private BindingScope active;
        private UiAudioPlayback sound;

        public GameToastBinder(GameToast view)
        {
            this.view = view ?? throw new ArgumentNullException(nameof(view));
            content = view.Content;
            opacity = view.Opacity;
            settings = view.Sound;
            layout = view.Layout ?? throw new InvalidOperationException("Missing shared ToastLayout");
            layout.EnsureLayout();
            rest = layout.BasePosition;
        }

        public void Show(string message, BindingScope owner) => Show(message, owner, null);

        public void Show(string message, BindingScope owner, AudioClip cue)
        {
            owner.Token.ThrowIfCancellationRequested();
            Hide();

            var display = new BindingScope(owner.Token);
            active = display;
            layout.BaseChanged += UpdateRest;
            display.Add(() => layout.BaseChanged -= UpdateRest);
            display.Add(owner.Add(() =>
            {
                if (active == display) Hide();
            }));
            // A modal may have moved its screen dimmer above this nested toast.
            // Stay inside the owner so its fade and cancellation still apply.
            var root = view.Root.transform;
            if (root.parent && root.GetSiblingIndex() + 1 < root.parent.childCount)
                root.SetAsLastSibling();
            view.Message.text = message;
            view.Show();
            layout.EnsureLayout();
            rest = layout.BasePosition;
            // The original background is 140 source units tall; rise distance
            // is a 30-unit fit to its first visible frames, not a screen-pixel constant.
            float rise = content.rect.height * (30f / 140f);
            content.anchoredPosition = rest + Vector2.down * rise;
            opacity.alpha = 1;
            sound = UiAudioPlayback.Play(settings, cue ? cue : settings.clip);
            _ = AnimateAsync(display, rise);
        }

        public void Hide()
        {
            var previous = active;
            active = null;
            UiAudioPlayback.End(ref sound);
            if (view.Root)
            {
                layout.EnsureLayout();
                rest = layout.BasePosition;
                content.anchoredPosition = rest;
                opacity.alpha = 1;
                view.Hide();
            }
            previous?.Dispose();
        }

        private void UpdateRest(Vector2 value) => rest = value;

        private async Task AnimateAsync(BindingScope display, float rise)
        {
            var token = display.Token;
            double started = Time.realtimeSinceStartupAsDouble;
            try
            {
                while (active == display)
                {
                    token.ThrowIfCancellationRequested();
                    if (!view.Root || !view.Root.activeInHierarchy)
                    {
                        Hide();
                        return;
                    }
                    double elapsed = Time.realtimeSinceStartupAsDouble - started;
                    if (elapsed >= EntrySeconds + HoldSeconds + ExitSeconds)
                    {
                        Hide();
                        return;
                    }
                    layout.EnsureLayout();
                    rest = layout.BasePosition;
                    float remaining = 1f - Mathf.Clamp01((float)(elapsed / EntrySeconds));
                    content.anchoredPosition = rest + Vector2.down * (rise * remaining * remaining * remaining);
                    opacity.alpha = 1f - Mathf.Clamp01((float)((elapsed - EntrySeconds - HoldSeconds) / ExitSeconds));
                    await Task.Yield();
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                if (active == display) Hide();
            }
        }
    }
}
