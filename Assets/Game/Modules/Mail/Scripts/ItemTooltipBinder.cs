using UnityEngine;
using AstralOath.Client.Common;

namespace AstralOath.Client.Mail
{
    public static class ItemTooltipBinder
    {
        public static void Show(BindingMap map, RectTransform origin, string kind, string name, string description,
            float height, string footer, bool preferRight = false)
        {
            var card = map.Require<RectTransform>("tooltipPanel");
            card.sizeDelta = new Vector2(480, height);
            map.Require<GameText>("tooltipKind").text = kind;
            map.Require<GameText>("tooltipName").text = name;
            map.Require<GameText>("tooltipBody").text = description;
            map.Require<GameObject>("tooltipOwnedFrame").SetActive(!string.IsNullOrEmpty(footer));
            map.Require<GameText>("tooltipOwned").text = footer ?? "";
            var area = (RectTransform)card.parent;
            Canvas.ForceUpdateCanvases();
            var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(area, origin);
            var available = area.rect;
            const float margin = 18;
            float scale = Mathf.Min(1, (available.width - 2 * margin) / card.sizeDelta.x,
                (available.height - 2 * margin) / card.sizeDelta.y);
            card.localScale = Vector3.one * Mathf.Max(.01f, scale);
            var size = card.sizeDelta * card.localScale.x;
            card.anchorMin = card.anchorMax = area.pivot;
            card.pivot = Vector2.one;
            float rightEdge = preferRight && bounds.max.x + 24 + size.x <= available.xMax - margin
                ? bounds.max.x + 24 + size.x : bounds.min.x - 24;
            card.anchoredPosition = new Vector2(Mathf.Clamp(rightEdge, available.xMin + size.x + margin, available.xMax - margin),
                Mathf.Clamp(bounds.max.y + 24, available.yMin + size.y + margin, available.yMax - margin));
        }
    }
}
