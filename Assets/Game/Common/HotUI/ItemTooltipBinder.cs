using UnityEngine;

namespace AstralOath.Client.Common
{
    public static class ItemTooltipBinder
    {
        public static void Show(BindingMap map, RectTransform origin, string kind, string name, string description,
            float height, string footer, bool preferRight = false, Vector2? offset = null, float width = 480)
        {
            var card = map.Require<RectTransform>("tooltipPanel");
            card.sizeDelta = new Vector2(width, height);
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
            var gap = offset ?? new Vector2(24, 24);
            float rightEdge = preferRight && bounds.max.x + gap.x + size.x <= available.xMax - margin
                ? bounds.max.x + gap.x + size.x : bounds.min.x - gap.x;
            card.anchoredPosition = new Vector2(Mathf.Clamp(rightEdge, available.xMin + size.x + margin, available.xMax - margin),
                Mathf.Clamp(bounds.max.y + gap.y, available.yMin + size.y + margin, available.yMax - margin));
        }
    }
}
