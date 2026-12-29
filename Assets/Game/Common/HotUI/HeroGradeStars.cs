using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public static class HeroGradeStars
    {
        public static void Paint(Image image, int index, int stars, int awakenings, Sprite gold, Sprite awakened)
        {
            bool visible = index < stars;
            image.sprite = visible ? (index < awakenings ? awakened : gold) : null;
            image.enabled = visible && image.sprite;
        }

        // card 为通用英雄条的 BindingMap，icon 为该实例的刻印 Sprite。无返回值，复用时清除上一实例的图标。
        public static void ShowImprint(BindingMap card, Sprite icon)
        {
            var node = card.transform.Find("ImprintGrade");
            if (!node && !icon) return;
            Image image;
            if (!node)
            {
                image = new GameObject("ImprintGrade", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                image.raycastTarget = false;
                var rect = image.rectTransform;
                rect.SetParent(card.transform, false);
                rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
                // 右侧部分卡底延伸至屏幕外，保持多字母档位向左展开，并随整卡一起压暗。
                rect.pivot = new Vector2(1f, .5f);
                rect.anchoredPosition = new Vector2(132f, -21f);
                rect.SetSiblingIndex(card.Require<Image>("dim").transform.GetSiblingIndex());
            }
            else image = node.GetComponent<Image>();

            image.sprite = icon;
            image.enabled = icon;
            if (icon) image.rectTransform.sizeDelta = icon.rect.size * .55f;
        }

        public static void ShowRoster(BindingMap card, int stars, int awakenings)
        {
            var gold = card.Require<Image>("baseStar").sprite;
            var awake = card.Require<Image>("awakenedStar").sprite;
            for (int i = 0; i < 6; i++)
                Paint(card.Require<Image>("star" + i), i, stars, awakenings, gold, awake);
        }

        public static void Show(RectTransform row, int stars, int awakenings, Sprite gold, Sprite awakened)
        {
            for (int i = 0; i < row.childCount; i++)
                Paint(row.GetChild(i).GetComponent<Image>(), i, stars, awakenings, gold, awakened);
        }
    }
}
