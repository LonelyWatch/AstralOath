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

        // card（BindingMap）为通用英雄条，icon（Sprite）为本实例的刻印档位。返回 void。
        public static void ShowImprint(BindingMap card, Sprite icon)
        {
            // 右侧部分卡底延伸至屏幕外，保持多字母档位向左展开。
            var image = Badge(card, "ImprintGrade", icon);
            if (!icon) return;
            var rect = image.rectTransform;
            rect.pivot = new Vector2(1f, .5f);
            rect.anchoredPosition = new Vector2(132f, -21f);
            rect.sizeDelta = icon.rect.size * .55f;
        }

        // card（BindingMap）为通用英雄条，icon（Sprite）仅在实例锁定时提供。返回 void，解锁或换行时还原代表标记。
        public static void ShowLock(BindingMap card, Sprite icon)
        {
            var image = Badge(card, "RosterLock", icon);
            var crown = card.Require<Image>("representative");
            if (image) crown.rectTransform.anchoredPosition = new Vector2(icon ? 91.5f : 116.5f, 19f);
            if (icon)
            {
                // unit_bar 以 361 × 112 卡底左上角为原点，锁心位于 (302, 38)。
                image.rectTransform.anchoredPosition = new Vector2(121.5f, 18f);
                image.rectTransform.sizeDelta = new Vector2(23f, 26f);
            }
            FitName(card, crown.enabled ? crown : image);
        }

        // card（BindingMap）是复用行，mark（Image）为名字右侧最近的标记。返回 void，保留字高和左边缘，换行时恢复原宽。
        internal static void FitName(BindingMap card, Image mark)
        {
            var label = card.Require<GameText>("name");
            var rect = label.rectTransform;
            float left = rect.anchoredPosition.x + rect.rect.xMin * rect.localScale.x;
            float scale = 1f;
            if (mark && mark.enabled)
            {
                var edge = mark.rectTransform;
                float available = edge.anchoredPosition.x + edge.rect.xMin - left - 4f;
                scale = Mathf.Clamp01(available / Mathf.Max(1f, label.preferredWidth));
            }
            if (Mathf.Approximately(rect.localScale.x, scale)) return;
            rect.localScale = new Vector3(scale, 1f, 1f);
            rect.anchoredPosition = new Vector2(left - rect.rect.xMin * scale, rect.anchoredPosition.y);
        }

        // card（BindingMap）是复用行，name（string）标识角标，icon（Sprite）为空时清除旧图。返回 Image，空行可不创建节点。
        private static Image Badge(BindingMap card, string name, Sprite icon)
        {
            var node = card.transform.Find(name);
            if (!node && !icon) return null;
            Image image;
            if (!node)
            {
                image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
                image.gameObject.layer = card.gameObject.layer;
                image.raycastTarget = false;
                var rect = image.rectTransform;
                rect.SetParent(card.transform, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one * .5f;
                rect.SetSiblingIndex(card.Require<Image>("dim").transform.GetSiblingIndex());
            }
            else image = node.GetComponent<Image>();

            image.sprite = icon;
            image.enabled = icon;
            return image;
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
