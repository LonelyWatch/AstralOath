using System;
using System.Globalization;
using AstralOath.Client.Common;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.BattleScene
{
    internal sealed class BattleUnitLevelBadge : IDisposable
    {
        private const float SourceGlyphWidth = 26f;
        private const float SourceGlyphHeight = 34f;
        private const float SourceScale = .53f;
        private const float SourceDigitSpacing = 8f;
        private readonly Image preview;
        private readonly GameText value;
        private readonly bool originalVisibility;
        private readonly float unit;
        private int displayedLevel = int.MinValue;

        internal BattleUnitLevelBadge(Image preview, TMP_FontAsset font)
        {
            if (!font) throw new ArgumentNullException(nameof(font), "The battle unit presentation profile needs a level font.");
            this.preview = preview;
            originalVisibility = preview.enabled;
            unit = preview.rectTransform.rect.width / (SourceGlyphWidth * SourceScale);
            value = new GameObject(global::AstralOath.Client.Core.NodeLabel.Format("Level value"), typeof(RectTransform), typeof(GameText)).GetComponent<GameText>();
            var rect = value.rectTransform;
            rect.SetParent(preview.rectTransform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
            rect.sizeDelta = new Vector2(SourceGlyphWidth * SourceScale + SourceDigitSpacing,
                SourceGlyphHeight * SourceScale) * unit;
            value.font = font;
            value.fontSharedMaterial = font.material;
            value.fontSize = SourceGlyphHeight * SourceScale * unit;
            // The numeric font advances 16 source pixels. hp_bar.csb uses an 8-unit step.
            value.characterSpacing = (SourceDigitSpacing - 16f * SourceScale) /
                (SourceGlyphHeight * SourceScale * .01f);
            value.alignment = TextAlignmentOptions.CenterGeoAligned;
            value.enableWordWrapping = value.enableAutoSizing = value.richText = false;
            value.overflowMode = TextOverflowModes.Overflow;
            value.raycastTarget = false;
            preview.enabled = false;
        }

        internal void Show(int level)
        {
            if (!value || displayedLevel == level) return;
            displayedLevel = level;
            value.text = Mathf.Max(0, level).ToString(CultureInfo.InvariantCulture);
            // Fit three-digit monsters into the same space as the original pair.
            int digits = value.text.Length;
            float width = SourceGlyphWidth * SourceScale;
            float scale = digits <= 2 ? 1f : (width + SourceDigitSpacing) / (width + SourceDigitSpacing * (digits - 1));
            value.rectTransform.localScale = Vector3.one * scale;
            // The original two glyph centres are -3 and +5 relative to the level marker.
            value.rectTransform.anchoredPosition = new Vector2(digits == 2 ? unit : 0f, 0f);
        }

        public void Dispose()
        {
            if (value)
            {
                value.gameObject.SetActive(false);
                value.transform.SetParent(null, false);
                if (Application.isPlaying) UnityEngine.Object.Destroy(value.gameObject);
                else UnityEngine.Object.DestroyImmediate(value.gameObject);
            }
            if (preview) preview.enabled = originalVisibility;
        }
    }
}
