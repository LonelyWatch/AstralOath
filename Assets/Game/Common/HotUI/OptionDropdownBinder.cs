using System;
using System.Threading;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AstralOath.Client.Common
{
    public sealed class OptionDropdownBinder
    {
        readonly OptionDropdown view;
        readonly GameButton anchor;
        readonly RectTransform overlayRoot;
        readonly Func<string[]> options;
        readonly Func<string, string> caption;
        readonly Func<string> current;
        readonly Action<string> changed;
        readonly CancellationToken token;
        GameObject popup, previousFocus;
        bool closed;

        public OptionDropdownBinder(OptionDropdown view, GameButton anchor, RectTransform overlayRoot, BindingScope scope,
            Func<string[]> options, Func<string, string> caption, Func<string> current, Action<string> changed)
        {
            this.view = view; this.anchor = anchor; this.overlayRoot = overlayRoot;
            this.options = options; this.caption = caption; this.current = current; this.changed = changed;
            token = scope.Token;
            var label = anchor.GetComponentInChildren<GameText>(true);
            var margin = label.margin;
            bool autoSize = label.enableAutoSizing;
            float minSize = label.fontSizeMin, maxSize = label.fontSizeMax, fontSize = label.fontSize;
            label.margin = new Vector4(margin.x, margin.y, margin.z + 24, margin.w);
            label.fontSizeMin = Mathf.Min(18, fontSize); label.fontSizeMax = fontSize; label.enableAutoSizing = true;
            anchor.onClick.AddListener(Toggle);
            scope.Add(() =>
            {
                closed = true; Close(); if (anchor) anchor.onClick.RemoveListener(Toggle);
                if (!label) return;
                label.margin = margin; label.enableAutoSizing = autoSize;
                label.fontSizeMin = minSize; label.fontSizeMax = maxSize; label.fontSize = fontSize;
            });
        }

        void Toggle()
        {
            if (closed || token.IsCancellationRequested || !anchor.IsActive() || !anchor.IsInteractable()) return;
            if (popup) { Close(); return; }
            var values = options();
            if (closed || token.IsCancellationRequested || values == null || values.Length == 0) return;
            string selected = current();
            if (closed || token.IsCancellationRequested) return;
            previousFocus = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
            popup = Object.Instantiate(view.Template.gameObject, overlayRoot, false);
            popup.name = "DropdownOverlay";
            var map = popup.GetComponent<BindingMap>();
            map.Require<GameButton>("dismiss").onClick.AddListener(Close);
            var list = map.Require<ScrollRect>("list");
            var template = map.Require<GameButton>("option");
            for (int index = 0; index < values.Length; index++)
            {
                string value = values[index];
                var row = Object.Instantiate(template, list.content, false);
                row.name = "Option" + index; row.onClick = new Button.ButtonClickedEvent();
                row.GetComponentInChildren<GameText>(true).text = (value == selected ? "✓  " : "") + caption(value);
                row.onClick.AddListener(() =>
                {
                    if (closed || token.IsCancellationRequested || !anchor || !anchor.IsActive() || !anchor.IsInteractable()) { Close(); return; }
                    Close();
                    if (closed || token.IsCancellationRequested) return;
                    string previous = current();
                    if (!closed && !token.IsCancellationRequested && value != previous) changed(value);
                });
                row.gameObject.SetActive(true);
            }
            popup.SetActive(true);
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)list.transform;
            var corners = new Vector3[4]; ((RectTransform)anchor.transform).GetWorldCorners(corners);
            Vector2 low = overlayRoot.InverseTransformPoint(corners[0]), high = overlayRoot.InverseTransformPoint(corners[2]);
            float width = Mathf.Min(overlayRoot.rect.width - 16, Mathf.Max(240, high.x - low.x));
            float height = Mathf.Min(overlayRoot.rect.height - 16, Mathf.Min(values.Length, 6) * 52 + 8);
            float x = Mathf.Clamp(low.x + width / 2, overlayRoot.rect.xMin + width / 2 + 8, overlayRoot.rect.xMax - width / 2 - 8);
            float y = low.y - height / 2;
            if (y - height / 2 < overlayRoot.rect.yMin + 8) y = high.y + height / 2;
            y = Mathf.Clamp(y, overlayRoot.rect.yMin + height / 2 + 8, overlayRoot.rect.yMax - height / 2 - 8);
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f); rect.pivot = new Vector2(.5f, .5f);
            rect.sizeDelta = new Vector2(width, height); rect.anchoredPosition = new Vector2(x, y);
            LayoutRebuilder.ForceRebuildLayoutImmediate(list.content);
            int selectedIndex = Array.IndexOf(values, selected);
            list.verticalNormalizedPosition = values.Length <= 6 ? 1 : 1 - Mathf.Clamp01((selectedIndex - 2f) / (values.Length - 6));
        }

        public void Close()
        {
            if (popup)
            {
                popup.SetActive(false);
                popup.transform.SetParent(null, false);
                Object.Destroy(popup); popup = null;
            }
            var restore = previousFocus;
            previousFocus = null;
            if (EventSystem.current && restore && restore.activeInHierarchy)
                EventSystem.current.SetSelectedGameObject(restore);
        }
    }
}
