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
