using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    // The installed player owns InfoPanelBinder's card layout. This hot-update
    // adapter owns the lifetime of the panel and the hold which is displaying it.
    public sealed class InspectionPanel : IDisposable
    {
        private readonly InfoPanelBinder cards;
        private readonly UIPanelBase.Panels panels;
        private readonly GraphicRaycaster input;
        private readonly GameButton dismiss;
        private readonly CancellationToken lifetime;
        private readonly RectTransform container;
        private readonly RectTransform primary;
        private readonly Canvas canvas;
        private readonly Vector3[] corners = new Vector3[4];
        private GameLongPress held;
        private RectTransform anchor;
        private bool centreSkill;
        private bool disposed;

        public InspectionPanel(GameObject prefab, RectTransform parent, CancellationToken lifetime = default)
        {
            int firstNewChild = parent.childCount;
            cards = new InfoPanelBinder(prefab, parent);
            // InfoPanelBinder appends one inspection canvas directly to the parent.
            input = parent.GetChild(firstNewChild).GetComponent<GraphicRaycaster>();
            container = (RectTransform)input.transform;
            canvas = parent.GetComponentInParent<Canvas>();
            // At construction the binder has appended its primary card, before
            // any associated cards. Keep that public prefab root, not AOT fields.
            foreach (Transform child in container)
                if (child.GetComponent<BindingMap>()) { primary = (RectTransform)child; break; }
            if (!primary) throw new InvalidOperationException("Inspection prefab has no primary card.");
            this.lifetime = lifetime;
            dismiss = input.GetComponentInChildren<GameButton>(true);
            dismiss.onClick.RemoveListener(cards.Hide);
            dismiss.onClick.AddListener(Hide);
            panels = new UIPanelBase.Panels(lifetime);
        }

        public bool IsOpen => !disposed && input && panels.IsOpen(input.gameObject);

        public void Show(RectTransform source, InfoPanelBinder.Card content, InfoPanelBinder.Card? secondary = null,
            bool preferRight = false, GameLongPress hold = null) =>
            ShowSkill(source, content, secondary.HasValue ? new[] { secondary.Value } : Array.Empty<InfoPanelBinder.Card>(), preferRight, hold);

        public void ShowSkill(RectTransform source, InfoPanelBinder.Card content, IReadOnlyList<InfoPanelBinder.Card> related,
            bool preferRight = false, GameLongPress hold = null)
        {
            if (disposed || lifetime.IsCancellationRequested || !input || !source) return;
            EndHold();
            anchor = source;
            held = hold;
            if (held) held.HoldEnded += Hide;
            _ = panels.SetVisibleAsync(input.gameObject, true);
            cards.ShowSkill(source, content, related, preferRight);
            centreSkill = !content.EffectTint.HasValue;
            CentreSkillOnAnchor();
            input.enabled = !held;
        }

        public void Tick()
        {
            if (!IsOpen) return;
            if (!anchor || !anchor.gameObject.activeInHierarchy ||
                anchor.TryGetComponent<Graphic>(out var graphic) && !graphic.isActiveAndEnabled)
                Hide();
            else
            {
                cards.Tick();
                CentreSkillOnAnchor();
            }
        }

        private void CentreSkillOnAnchor()
        {
            if (!centreSkill || !anchor || !primary || !primary.gameObject.activeSelf) return;
            Rect main = Bounds(primary);
            float bottom = main.yMin, top = main.yMax;
            foreach (Transform child in container)
            {
                if (!IsVisibleCard(child)) continue;
                Rect bounds = Bounds((RectTransform)child);
                bottom = Mathf.Min(bottom, bounds.yMin);
                top = Mathf.Max(top, bounds.yMax);
            }
            Rect safe = SafeRect();
            float lower = safe.yMin - bottom, upper = safe.yMax - top;
            // Very long associated descriptions may exceed the whole viewport.
            // Keep the primary card readable; its own content already scrolls.
            if (lower > upper) { lower = safe.yMin - main.yMin; upper = safe.yMax - main.yMax; }
            float shift = Mathf.Clamp(Bounds(anchor).center.y - main.center.y, lower, upper);
            if (Mathf.Abs(shift) < .001f) return;
            foreach (Transform child in container)
                if (IsVisibleCard(child)) ((RectTransform)child).anchoredPosition += Vector2.up * shift;
        }

        private static bool IsVisibleCard(Transform child) =>
            child.gameObject.activeSelf && child.GetComponent<BindingMap>();

        private Rect Bounds(RectTransform rect)
        {
            rect.GetWorldCorners(corners);
            Vector3 lo = container.InverseTransformPoint(corners[0]);
            Vector3 hi = lo;
            for (int i = 1; i < corners.Length; i++)
            {
                Vector3 point = container.InverseTransformPoint(corners[i]);
                lo = Vector3.Min(lo, point);
                hi = Vector3.Max(hi, point);
            }
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }

        private Rect SafeRect()
        {
            Rect available = container.rect;
            var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            Rect safe = camera && camera.targetTexture ? camera.pixelRect : Screen.safeArea;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(container, safe.min, camera, out var lo) &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(container, safe.max, camera, out var hi))
                available = Rect.MinMaxRect(Mathf.Max(available.xMin, lo.x), Mathf.Max(available.yMin, lo.y),
                    Mathf.Min(available.xMax, hi.x), Mathf.Min(available.yMax, hi.y));
            return Rect.MinMaxRect(available.xMin + 16f, available.yMin + 12f,
                available.xMax - 16f, available.yMax - 12f);
        }

        public async void Hide()
        {
            if (disposed || !input) return;
            EndHold();
            anchor = null;
            if (await panels.SetVisibleAsync(input.gameObject, false) && !disposed && !anchor) cards.Hide();
        }

        private void EndHold()
        {
            if (held) held.HoldEnded -= Hide;
            held = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            EndHold();
            if (dismiss) dismiss.onClick.RemoveListener(Hide);
            cards.Dispose();
        }
    }
}
