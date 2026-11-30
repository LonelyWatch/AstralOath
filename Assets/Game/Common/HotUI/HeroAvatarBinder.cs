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
            float left = 0f, right = 1f;
            for (int i = 0; i < maxGrade; i++)
            {
                var star = avatar.Require<Image>("star" + i);
                HeroGradeStars.Paint(star, i, grade, awakenings, gold, awakened);
                if (i == 0 && grade > 0) left = star.rectTransform.anchorMin.x;
                if (i == grade - 1) right = star.rectTransform.anchorMax.x;
            }
            rail.localScale = new Vector3(scale, scale, 1f);
            float offset = (1f - left - right) * .5f * scale;
            rail.anchorMin = new Vector2(offset, rail.anchorMin.y);
            rail.anchorMax = new Vector2(offset + 1f, rail.anchorMax.y);
        }
    }
}
