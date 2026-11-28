using System;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public static class HeroLevelBadgeBinder
    {
        public static void Show(BindingMap badge, int level, Func<int, Sprite> digit)
        {
            level = Mathf.Clamp(level, 0, 99);
            var tens = badge.Require<Image>("tens");
            var ones = badge.Require<Image>("ones");
            tens.sprite = digit(level / 10);
            ones.sprite = digit(level % 10);
            tens.enabled = tens.sprite;
            ones.enabled = ones.sprite;
        }
    }
}
