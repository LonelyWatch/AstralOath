using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Common
{
    public static class HeroAvatarBinder
    {
        public static void ShowStars(BindingMap avatar, int grade, int awakenings = 0, float scale = 1f)
        {
            const int maxGrade = 6;
            grade = Mathf.Clamp(grade, 0, maxGrade);
            var rail = (RectTransform)avatar.Require<GameObject>("stars").transform;
            var gold = avatar.Require<Image>("gold").sprite;
            var awakened = avatar.Require<Image>("awakened").sprite;
            float left = 0f, right = 0f;
            for (int i = 0; i < maxGrade; i++)
            {
                var star = avatar.Require<Image>("star" + i);
                HeroGradeStars.Paint(star, i, grade, awakenings, gold, awakened);
                var rect=star.rectTransform;
                // Stars are direct children in fixed rail units. Hidden or zero-scaled
                // ancestors must not affect the bounds used by the next rebind.
                if (i == 0 && grade > 0) left = rect.localPosition.x + rect.rect.xMin * rect.localScale.x;
                if (i == grade - 1) right = rect.localPosition.x + rect.rect.xMax * rect.localScale.x;
            }
            rail.localScale = new Vector3(scale, scale, 1f);
            float offset = grade > 0 ? -(left + right) * .5f * scale : 0f;
            rail.anchoredPosition = new Vector2(offset, rail.anchoredPosition.y);
        }
    }
}
