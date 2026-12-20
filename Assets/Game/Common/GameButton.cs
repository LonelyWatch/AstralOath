using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    [DisallowMultipleComponent, AddComponentMenu("UI/Game Button")]
    public sealed class GameButton : Button
    {
        [SerializeField] private AudioSource clickAudio;
        [SerializeField] private GameUiFeedback.Sound feedbackSound;
        [SerializeField] private bool blockedFeedback;
        [SerializeField] private bool dimOnPress;
        [Serializable] private struct PressDecoration
        {
            public Image image;
            public Sprite pressed;
        }
        [SerializeField] private PressDecoration[] pressDecorations = Array.Empty<PressDecoration>();
        [SerializeField] private RectTransform pressedContent;
        [SerializeField] private Vector2 pressedOffset;
        private Vector2 restingPosition;
        private bool feedbackPressed;
        private List<(Graphic graphic, Color tint)> pressedGraphics;
        private static readonly Color PressTint = new Color(.7f, .7f, .7f, 1f);
        private List<(Graphic graphic, Color tint)> disabledGraphics;
        private bool feedbackDisabled;
        private bool keepBrightnessWhenDisabled;
        private bool inspectionPending;
        private bool actionPending;
        private bool PreserveDisabledInk => keepBrightnessWhenDisabled || inspectionPending || actionPending;
        private static readonly Color DisabledTint = new Color(.5f, .5f, .5f, 1f);
        private BindingScope current;
        private bool retainBindingWhileHidden;
        private bool dispatching;
        private UiAudioPlayback.OneShots standaloneSounds;

        public GameUiFeedback.Sound FeedbackSound { get => feedbackSound; set => feedbackSound = value; }
        public bool BlockedFeedback { get => blockedFeedback; set => blockedFeedback = value; }
        // Tint belongs to explicit action styles. Images, rows and touch surfaces stay neutral.
        public bool DimOnPress
        {
            get => dimOnPress;
            set
            {
                if (dimOnPress == value) return;
                dimOnPress = value;
                if (feedbackPressed) DoStateTransition(SelectionState.Pressed, true);
            }
        }
        public bool KeepBrightnessOnPress { get; set; }
        private bool UsesPressTint => dimOnPress && !KeepBrightnessOnPress;
        // Availability can be gated independently from feature-owned cooldown/selection artwork.
        public bool KeepBrightnessWhenDisabled
        {
            get => keepBrightnessWhenDisabled;
            set
            {
                if (keepBrightnessWhenDisabled == value) return;
                keepBrightnessWhenDisabled = value;
                // Remove an already captured disabled tint before applying the current state.
                DoStateTransition(currentSelectionState, true);
            }
        }

        // Keep transactional input guards visually neutral, but preserve business-disabled artwork.
        // Apply both decisions together: restoring a colour tween a frame later can flash the icon.
        public void SetAvailability(bool available, bool pending)
        {
            bool previous = PreserveDisabledInk;
            actionPending = pending && available;
            bool acceptInput = available && !pending;
            if (interactable != acceptInput) interactable = acceptInput;
            else if (previous != PreserveDisabledInk) DoStateTransition(currentSelectionState, true);
        }

        public override void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || !CanActivate()) return;
            if (TryGetComponent<GameLongPress>(out var hold) && hold.ConsumedClick(eventData)) return;
            PlayClickSound();
            dispatching = true;
            try { base.OnPointerClick(eventData); }
            finally { dispatching = false; }
        }

        public override void OnSubmit(BaseEventData eventData)
        {
            if (!CanActivate()) return;
            PlayClickSound();
            dispatching = true;
            try { base.OnSubmit(eventData); }
            finally { dispatching = false; }
        }

        private bool CanActivate()
        {
            if (!IsActive()) return false;
            if (IsInteractable()) return true;
            if (blockedFeedback) GameUiFeedback.Play(this, GameUiFeedback.Sound.Blocked);
            return false;
        }

        protected override void DoStateTransition(SelectionState state, bool instant)
        {
            SetDisabledFeedback(false);
            SetPressFeedback(false);
            bool pressed = state == SelectionState.Pressed;
            // A parent CanvasGroup may gate input during a fade without changing business availability.
            var visualState = state == SelectionState.Disabled && (interactable || PreserveDisabledInk) ? SelectionState.Normal : state;
            float alpha = targetGraphic ? targetGraphic.canvasRenderer.GetColor().a : 1f;
            if (!UsesPressTint && transition == Transition.ColorTint)
            {
                // Pointer entry and selection can happen during the same drag. Exclude uGUI's
                // built-in grey states, preserving authored hover and selection colours.
                var defaults = ColorBlock.defaultColorBlock;
                if (pressed ||
                    (state == SelectionState.Highlighted && colors.highlightedColor == defaults.highlightedColor) ||
                    (state == SelectionState.Selected && colors.selectedColor == defaults.selectedColor))
                    visualState = SelectionState.Normal;
            }
            base.DoStateTransition(visualState, instant);
            if (!interactable && !PreserveDisabledInk && IsActive() && transition == Transition.ColorTint && targetGraphic)
            {
                var tint = colors.disabledColor * colors.colorMultiplier;
                tint.a = alpha;
                targetGraphic.CrossFadeColor(tint, instant ? 0f : colors.fadeDuration, true, true);
            }
            if (pressed && UsesPressTint && transition == Transition.ColorTint && targetGraphic)
                targetGraphic.CrossFadeColor(colors.pressedColor * colors.colorMultiplier * PressTint, 0f, true, true);
            SetPressFeedback(pressed);
            SetDisabledFeedback(!interactable && !PreserveDisabledInk && IsActive());
        }

        protected override void InstantClearState()
        {
            SetDisabledFeedback(false);
            SetPressFeedback(false);
            base.InstantClearState();
        }

        private void SetDisabledFeedback(bool disabled)
        {
            disabled &= !PreserveDisabledInk;
            if (feedbackDisabled == disabled) return;
            feedbackDisabled = disabled;
            if (disabled)
            {
                disabledGraphics ??= new List<(Graphic, Color)>();
                TintDisabledGraphics(transform);
                Canvas.willRenderCanvases += RefreshDisabledGraphics;
            }
            else if (disabledGraphics != null)
            {
                Canvas.willRenderCanvases -= RefreshDisabledGraphics;
                RestoreTints(disabledGraphics);
            }
        }

        // TMP copies the text renderer colour to its atlas pages when rebuilding glyphs.
        // Inherited colours already include this button's tint. Recording them as original
        // would halve them again and leave individual characters grey after re-enabling.
        private static bool InheritsTextTint(Graphic graphic) =>
            graphic is TMPro.TMP_SubMeshUI && graphic.transform.parent &&
            graphic.transform.parent.TryGetComponent<TMPro.TMP_Text>(out var parent) &&
            graphic.canvasRenderer.GetColor() == parent.canvasRenderer.GetColor();

        private static void RestoreTints(List<(Graphic graphic, Color tint)> captured)
        {
            foreach (var (graphic, tint) in captured)
            {
                if (!graphic) continue;
                if (graphic is TMPro.TMP_Text)
                {
                    var node = graphic.transform;
                    var current = graphic.canvasRenderer.GetColor();
                    for (int i = 0; i < node.childCount; ++i)
                        if (node.GetChild(i).TryGetComponent<TMPro.TMP_SubMeshUI>(out var page) &&
                            page.canvasRenderer.GetColor() == current)
                            page.canvasRenderer.SetColor(tint);
                }
                graphic.canvasRenderer.SetColor(tint);
            }
            captured.Clear();
        }

        private void RefreshDisabledGraphics()
        {
            if (!feedbackDisabled) return;
            if (!IsActive() || interactable || PreserveDisabledInk) { SetDisabledFeedback(false); return; }
            // TMP can add fallback/atlas submeshes after the first disabled transition.
            TintDisabledGraphics(transform);
        }

        private void TintDisabledGraphics(Transform node)
        {
            // Independent controls own their own disabled state, including an already disabled child.
            if (node != transform && node.TryGetComponent<Selectable>(out var nested) && nested.isActiveAndEnabled) return;
            bool authored = node.TryGetComponent<Graphic>(out var graphic) && graphic == targetGraphic &&
                (transition == Transition.ColorTint || transition == Transition.SpriteSwap && spriteState.disabledSprite &&
                    graphic is Image image && image.sprite != spriteState.disabledSprite);
            if (graphic && !authored)
            {
                bool captured = false;
                for (int i = 0; i < disabledGraphics.Count; i++)
                    if (disabledGraphics[i].graphic == graphic) { captured = true; break; }
                if (!captured && !InheritsTextTint(graphic))
                {
                    var renderer = graphic.canvasRenderer;
                    var tint = renderer.GetColor();
                    disabledGraphics.Add((graphic, tint));
                    renderer.SetColor(tint * DisabledTint);
                }
            }
            for (int i = 0; i < node.childCount; i++) TintDisabledGraphics(node.GetChild(i));
        }

        private void SetPressFeedback(bool pressed)
        {
            if (feedbackPressed == pressed) return;
            feedbackPressed = pressed;
            if (pressedContent)
            {
                if (pressed) restingPosition = pressedContent.anchoredPosition;
                pressedContent.anchoredPosition = pressed ? restingPosition + pressedOffset : restingPosition;
            }
            foreach (var decoration in pressDecorations)
                if (decoration.image) decoration.image.overrideSprite = pressed ? decoration.pressed : null;
            if (pressed && UsesPressTint)
            {
                pressedGraphics ??= new List<(Graphic, Color)>();
                TintOwnedGraphics(transform);
            }
            else if (pressedGraphics != null)
            {
                RestoreTints(pressedGraphics);
            }
        }

        private void TintOwnedGraphics(Transform node)
        {
            if (node != transform && node.TryGetComponent<Selectable>(out var nested) &&
                nested.isActiveAndEnabled && nested.IsInteractable()) return;
            if (node.TryGetComponent<Graphic>(out var graphic) && !HasAuthoredPressedTint(graphic) && !InheritsTextTint(graphic))
            {
                var renderer = graphic.canvasRenderer;
                var tint = renderer.GetColor();
                pressedGraphics.Add((graphic, tint));
                renderer.SetColor(tint * PressTint);
            }
            for (int i = 0; i < node.childCount; i++)
                TintOwnedGraphics(node.GetChild(i));
        }

        private bool HasAuthoredPressedTint(Graphic graphic)
        {
            if (graphic == targetGraphic && (transition == Transition.ColorTint ||
                transition == Transition.SpriteSwap && spriteState.pressedSprite && graphic is Image image &&
                image.sprite != spriteState.pressedSprite)) return true;
            foreach (var decoration in pressDecorations)
                if (decoration.image == graphic && decoration.pressed && decoration.image.sprite != decoration.pressed) return true;
            return false;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            onClick.AddListener(PlayClickSound);
        }

        private void PlayClickSound()
        {
            if (!dispatching && IsActive() && IsInteractable()) GameUiFeedback.Play(this, feedbackSound, clickAudio);
        }

        internal void PlayStandaloneSound(AudioSource settings, AudioClip clip) =>
            (standaloneSounds ??= new UiAudioPlayback.OneShots()).Play(settings, clip);

        // A header can be covered by an exclusive child page. Its navigation action belongs
        // to the window scope, including a return already in flight when it is covered.
        public void BindBack(BindingScope owner, Func<Task> navigate)
        {
            if (navigate == null) throw new ArgumentNullException(nameof(navigate));
            Bind(owner, _ => navigate(), retainWhileHidden: true);
        }

        // Local tab controls are hidden and shown while the same panel scope stays open.
        public void BindForWindow(BindingScope owner, Action action)
        {
            if (action == null) throw new ArgumentNullException(nameof(action));
            Bind(owner, _ => { action(); return Task.CompletedTask; }, retainWhileHidden: true);
        }

        public void Bind(BindingScope owner, Func<CancellationToken, Task> handler) =>
            Bind(owner, handler, retainWhileHidden: false);

        // Some asynchronous actions change their own business availability
        // (for example the last page). Re-evaluate it after the busy guard ends.
        public void Bind(BindingScope owner, Func<CancellationToken, Task> handler, Func<bool> enabledAfter) =>
            Bind(owner, handler, retainWhileHidden: false, enabledAfter: enabledAfter);

        private void Bind(BindingScope owner, Func<CancellationToken, Task> handler, bool retainWhileHidden, Func<bool> enabledAfter = null)
        {
            Unbind();
            owner.Token.ThrowIfCancellationRequested();
            var binding = new BindingScope(owner.Token);
            current = binding;
            retainBindingWhileHidden = retainWhileHidden;
            Button button = this;
            bool wasInteractable = button.interactable;
            bool busy = false;

            async void Click()
            {
                if (busy || binding.Token.IsCancellationRequested || !isActiveAndEnabled || !button.IsInteractable())
                    return;
                busy = true;
                // Ignore double taps without making an inspected portrait look unavailable.
                inspectionPending = KeepBrightnessOnPress;
                button.interactable = false;
                try
                {
                    await handler(binding.Token);
                }
                catch (OperationCanceledException) when (binding.Token.IsCancellationRequested) { }
                catch (Exception error) { Debug.LogException(error, this); }
                finally
                {
                    busy = false;
                    if (current == binding && button)
                    {
                        bool neutral = inspectionPending;
                        inspectionPending = false;
                        button.interactable = enabledAfter?.Invoke() ?? wasInteractable;
                        if (neutral && !button.interactable)
                            DoStateTransition(currentSelectionState, true);
                    }
                }
            }

            UnityAction listener = Click;
            button.onClick.AddListener(listener);
            binding.Add(() =>
            {
                if (!button)
                    return;
                button.onClick.RemoveListener(listener);
                button.interactable = wasInteractable;
            });
            binding.Add(owner.Add(() =>
            {
                if (current == binding)
                    Unbind();
            }));
        }

        protected override void OnDisable()
        {
            onClick.RemoveListener(PlayClickSound);
            standaloneSounds?.FadeOut();
            try { if (!retainBindingWhileHidden) Unbind(); }
            finally { base.OnDisable(); }
        }

        protected override void OnDestroy()
        {
            try { SetDisabledFeedback(false); Unbind(); }
            finally { base.OnDestroy(); }
        }

        private void Unbind()
        {
            BindingScope binding = current;
            current = null;
            inspectionPending = false;
            retainBindingWhileHidden = false;
            binding?.Dispose();
        }
    }
}
