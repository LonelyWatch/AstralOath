using System.Globalization;
using UnityEngine;

namespace AstralOath.Client.Common
{
    public static class HeroLevelBadgeBinder
    {
        // mob_icon.csb has room for two 14.3-unit quads with a 7.7-unit pitch.
        // Keep the same footprint when a monster needs additional digits.
        private const float GlyphWidth = 14.3f, DigitPitch = 7.7f;

        public static void Show(BindingMap badge, int level)
        {
            var value = badge.Require<GameText>("value");
            value.text = Mathf.Max(0, level).ToString(CultureInfo.InvariantCulture);
            int digits = value.text.Length;
            float scale = digits <= 2 ? 1f : (GlyphWidth + DigitPitch) / (GlyphWidth + DigitPitch * (digits - 1));
            value.rectTransform.localScale = Vector3.one * scale;
            value.enabled = true;
        }
    }
}
