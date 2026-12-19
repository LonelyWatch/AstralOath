using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public static class FocusedRosterPresentation
    {
        public static void Place(FocusedRosterScroll scroll, RectTransform card, int index, float step, bool unavailable=false)
        {
            scroll.PlaceCard(card, index);
            var content = (RectTransform)card.parent;
            float above = step > 0f ? content.anchoredPosition.y / step - index : 0f;
            SetDepth(card, above, unavailable);
            // RaiseNearest swaps whole cards at the half-step. Only fade the extra
            // preloaded row at the upper edge, keeping the middle overlap intact.
            SetVisibility(card, Mathf.Clamp01((2.5f - above) * 2f));
        }

        public static void Reset(RectTransform card) => SetVisibility(card, 1f);

        private static void SetVisibility(RectTransform card, float opacity)
        {
            card.TryGetComponent<CanvasGroup>(out var upperFade);
            if (!upperFade && opacity >= 1f) return;
            if (!upperFade) upperFade = card.gameObject.AddComponent<CanvasGroup>();
            upperFade.alpha = opacity;
            upperFade.blocksRaycasts = opacity > 0f;
        }

        public static void SetDepth(RectTransform card, float stepsAboveFocus, bool unavailable=false)
        {
            var shade = card.GetComponent<BindingMap>().Require<Image>("focusShade");
            float alpha = stepsAboveFocus <= 1f
                ? Mathf.Lerp(0f, .10f, stepsAboveFocus)
                : Mathf.Lerp(.10f, .78f, stepsAboveFocus - 1f);
            // Keep availability separate from the viewport fade and hit testing.
            if(unavailable)
            {
                // A protected transfer row retains 79/255 of the white icon in display
                // space. A black overlay transmits (1 - alpha) in the blend space.
                const float visible=79f/255f;
                float retained=QualitySettings.activeColorSpace==ColorSpace.Linear
                    ? Mathf.GammaToLinearSpace(visible) : visible;
                alpha=Mathf.Max(alpha,1f-retained);
            }
            shade.color = new Color(0f, 0f, 0f, alpha);
            shade.enabled = alpha > 0f;
        }
    }
}
