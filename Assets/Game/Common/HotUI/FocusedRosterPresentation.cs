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
            // A preloaded third predecessor must never show through or intercept a pointer.
            SetVisibility(card, Mathf.Clamp01((2.5f - above) * 2f), index == scroll.Nearest ? above : 0f, step);
        }

        public static void Reset(RectTransform card) => SetVisibility(card, 1f, 0f, 0f);

        private static void SetVisibility(RectTransform card, float opacity, float offset, float pitch)
        {
            // The front card gives up only the overlap as focus changes. On either side
            // of the depth swap its visible edge meets the midpoint between the rows.
            // Never add movement to the scroll offset or change the portrait geometry.
            card.TryGetComponent<RectMask2D>(out var overlapClip);
            if (Mathf.Abs(offset) > .001f)
            {
                if (!overlapClip) overlapClip = card.gameObject.AddComponent<RectMask2D>();
                float halfPitch = .5f * pitch / card.localScale.y;
                // uGUI subtracts padding in canvas units, after the row and viewport scale.
                overlapClip.enabled = true;
                float limit = overlapClip.canvasRect.height * (.5f - halfPitch / card.rect.height);
                float inset = Mathf.SmoothStep(0f, limit, Mathf.Abs(offset) * 2f);
                var padding = offset > 0f ? new Vector4(0, inset, 0, 0) : new Vector4(0, 0, 0, inset);
                if (overlapClip.padding != padding) overlapClip.padding = padding;
            }
            else if (overlapClip) overlapClip.enabled = false;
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
