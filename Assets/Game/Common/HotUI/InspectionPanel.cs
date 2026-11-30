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
        private GameLongPress held;
        private RectTransform anchor;
        private bool disposed;

        public InspectionPanel(GameObject prefab, RectTransform parent, CancellationToken lifetime = default)
        {
            int firstNewChild = parent.childCount;
            cards = new InfoPanelBinder(prefab, parent);
            // InfoPanelBinder appends one inspection canvas directly to the parent.
            input = parent.GetChild(firstNewChild).GetComponent<GraphicRaycaster>();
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
            input.enabled = !held;
        }

        public void Tick()
        {
            if (!IsOpen) return;
            if (!anchor || !anchor.gameObject.activeInHierarchy ||
                anchor.TryGetComponent<Graphic>(out var graphic) && !graphic.isActiveAndEnabled)
                Hide();
            else cards.Tick();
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
