using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public static class FocusedRosterPresentation
    {
        public static void Place(FocusedRosterScroll scroll, RectTransform card, int index, float step)
        {
            scroll.PlaceCard(card, index);
            var content = (RectTransform)card.parent;
            SetDepth(card, step > 0f ? content.anchoredPosition.y / step - index : 0f);
        }

        // The two cards straddling the focus line swap draw order at half a step.
        // Ease their opaque faces apart before the swap, then restore the exact resting stack.
        public static void PlaceOwned(FocusedRosterScroll scroll, RectTransform card, int index, float step, float scrollRows)
        {
            scroll.PlaceCard(card, index);
            float distance = index - scrollRows;
            SetDepth(card, -distance);
            if (Mathf.Abs(distance) >= 1f) return;
            const float faceHeight = 89f; // 112 includes the transparent rim.
            float overlap = Mathf.Max(0f, faceHeight * card.localScale.y - step);
            float phase = 1f - Mathf.Abs(2f * Mathf.Abs(distance) - 1f);
            float offset = Mathf.SmoothStep(0f, overlap * .5f, phase);
            card.anchoredPosition += Vector2.down * (Mathf.Sign(distance) * offset);
        }

        public static void SetDepth(RectTransform card, float stepsAboveFocus)
        {
            var shade = card.GetComponent<BindingMap>().Require<Image>("focusShade");
            float alpha = stepsAboveFocus <= 1f
                ? Mathf.Lerp(0f, .10f, stepsAboveFocus)
                : Mathf.Lerp(.10f, .78f, stepsAboveFocus - 1f);
            shade.color = new Color(0f, 0f, 0f, alpha);
            shade.enabled = alpha > 0f;
        }
    }
}
