using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public abstract class UIPanelBase : UIBaseView
    {
        private Panels visibility;
        private bool inheritsTransition;

        // UIBaseView belongs to the shipped player. Its nonvirtual Show / Hide are
        // only for staging, host-owned content and immediate destruction.
        public new void Show() => _ = SetVisibleAsync(true);
        public new void Hide() => _ = SetVisibleAsync(false);

        public Task<bool> SetVisibleAsync(bool visible)
        {
            if (!Root) return Task.FromResult(false);
            if (inheritsTransition)
            {
                Root.SetActive(visible);
                return Task.FromResult(true);
            }
            // A standalone View owns this controller. Its tasks also end when the
            // registry destroys Root. Cached windows can share their page lifetime.
            visibility ??= new Panels(CancellationToken.None);
            return visibility.SetVisibleAsync(Root, visible);
        }

        public void OpenScoped(Panels panels, BindingScope opening)
        {
            visibility = panels;
            panels.OpenScoped(Root, opening);
        }

        public void UseContainerTransition()
        {
            inheritsTransition = true;
            ProtectPanelPress(Root);
        }

        // Inline dialogs and separately loaded views use the same visibility and pointer behaviour.
        public sealed class Panels
        {
            private sealed class State
            {
                internal WindowFade Fade;
                internal bool Visible;
                internal int Opening;
                internal Task<bool> Transition;
            }

            private readonly Dictionary<GameObject, State> states = new Dictionary<GameObject, State>();
            private readonly CancellationToken lifetime;

            public CancellationToken Lifetime => lifetime;

            public Panels(CancellationToken lifetime)
            {
                this.lifetime = lifetime;
                lifetime.Register(() =>
                {
                    foreach (var pair in states)
                        if (pair.Key) pair.Key.SetActive(false);
                    states.Clear();
                });
            }

            public bool IsOpen(GameObject root) =>
                root && root.activeSelf && (!states.TryGetValue(root, out var state) || state.Visible);

            public Task<bool> SetVisibleAsync(GameObject root, bool visible)
            {
                if (!root || lifetime.IsCancellationRequested) return Task.FromResult(false);
                if (!states.TryGetValue(root, out var state))
                {
                    if (!visible && !root.activeSelf) return Task.FromResult(true);
                    if (!root.TryGetComponent<CanvasGroup>(out var group)) group = root.AddComponent<CanvasGroup>();
                    float start = visible ? 0f : group.alpha;
                    state = new State { Fade = WindowFade.ForPanel(group, lifetime) };
                    group.alpha = start;
                    states.Add(root, state);
                }
                if (state.Visible == visible && state.Transition != null && (!visible || root.activeSelf))
                    return state.Transition;

                state.Visible = visible;
                if (visible) root.SetActive(true);
                state.Transition = visible ? state.Fade.EnterAsync() : HideAsync(root, state);
                return state.Transition;
            }

            private static async Task<bool> HideAsync(GameObject root, State state)
            {
                bool finished = await state.Fade.ExitAsync();
                if (finished && !state.Visible && root) root.SetActive(false);
                return finished;
            }

            public void OpenScoped(GameObject root, BindingScope opening)
            {
                if (!root || lifetime.IsCancellationRequested || opening.Token.IsCancellationRequested) return;
                _ = SetVisibleAsync(root, true);
                var state = states[root];
                int mine = ++state.Opening;
                opening.Add(() =>
                {
                    if (root && mine == state.Opening) _ = SetVisibleAsync(root, false);
                });
            }
        }

        internal static void ProtectPanelPress(GameObject root)
        {
            if (root.TryGetComponent<GameButton>(out var surface)) surface.KeepBrightnessOnPress = true;
            if (!(root.transform is RectTransform page)) return;
            var pageSize = page.rect.size;
            if (pageSize.x <= 0 || pageSize.y <= 0) return;
            var pageCorners = new Vector3[4];
            var childCorners = new Vector3[4];
            page.GetWorldCorners(pageCorners);
            foreach (Transform child in root.transform)
            {
                if (!(child is RectTransform rect) || !rect.TryGetComponent<GameButton>(out var dismiss)) continue;
                var size = DisplayedSize(rect, page, childCorners);
                bool coversPage = size.x > 0 && size.y > 0 && ContainsCorners(rect, pageCorners);
                // Inset dialog plates also receive clicks to keep them inside the modal.
                bool insetPlate = rect.childCount > 0 && dismiss.transition == Selectable.Transition.None &&
                                  size.x > pageSize.x * .5f && size.y > pageSize.y * .5f;
                if (coversPage || insetPlate)
                    dismiss.KeepBrightnessOnPress = true;
            }
        }

        private static Vector2 DisplayedSize(RectTransform rect, RectTransform page, Vector3[] corners)
        {
            // Measure this input surface only; child artwork may extend outside it.
            rect.GetWorldCorners(corners);
            Vector2 min = page.InverseTransformPoint(corners[0]);
            var max = min;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector2 point = page.InverseTransformPoint(corners[i]);
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }
            return max - min;
        }

        private static bool ContainsCorners(RectTransform rect, Vector3[] corners)
        {
            var bounds = rect.rect;
            const float tolerance = .01f;
            foreach (var corner in corners)
            {
                var point = rect.InverseTransformPoint(corner);
                if (point.x < bounds.xMin - tolerance || point.x > bounds.xMax + tolerance ||
                    point.y < bounds.yMin - tolerance || point.y > bounds.yMax + tolerance)
                    return false;
            }
            return true;
        }
    }
}
