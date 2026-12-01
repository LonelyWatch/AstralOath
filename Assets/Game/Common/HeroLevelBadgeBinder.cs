using System.Globalization;
using UnityEngine;

namespace AstralOath.Client.Common
{
    public static class HeroLevelBadgeBinder
    {
        public static void Show(BindingMap badge, int level)
        {
            level = Mathf.Clamp(level, 0, 99);
            var value = badge.Require<GameText>("value");
            value.text = level.ToString("D2", CultureInfo.InvariantCulture);
            value.enabled = true;
        }
    }
}
