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
