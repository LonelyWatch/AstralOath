using System;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    internal sealed class CenteredRarityStars
    {
        private readonly Image[] stars;
        private readonly RectTransform parent, portrait;
        private float width, pitch;
        private bool measured;

        internal CenteredRarityStars(Image[] stars, RectTransform siblingPortrait = null)
        {
            if (stars == null || stars.Length < 2) throw new ArgumentException("A rarity rail requires at least two original stars.", nameof(stars));
            this.stars = stars;
            parent = stars[0].rectTransform.parent as RectTransform;
            portrait = siblingPortrait;
            if (!parent) throw new ArgumentException("Stars need their actual RectTransform parent.", nameof(stars));
            foreach (var star in stars)
                if (!star || star.rectTransform.parent != parent) throw new ArgumentException("Rarity stars must share their original parent.", nameof(stars));
            MeasureStyle();
        }

        private bool MeasureStyle()
        {
            if (measured) return true;
            float available = parent.rect.width;
            if (available <= 0f) return false;
            var first = stars[0].rectTransform;
            var second = stars[1].rectTransform;
            float firstCenter = parent.InverseTransformPoint(first.TransformPoint(first.rect.center)).x;
            float secondCenter = parent.InverseTransformPoint(second.TransformPoint(second.rect.center)).x;
            float actualWidth = first.rect.width;
            float actualPitch = secondCenter - firstCenter;
            if (actualWidth <= 0f || actualPitch <= 0f) return false;
            width = actualWidth / available;
            pitch = actualPitch / available;
            measured = true;
            return true;
        }

        // count 为显示的星数。返回 void，按预制体量出的星宽和中心间距排列。
        internal void Show(int count) => ShowAtPitch(count, 0f);

        // count 为显示星数，relativePitch 是相邻星心距离占父宽的比例，传 0 使用预制体原样式。
        // 返回 void。自定义间距时沿用当前布局给出的星宽，不覆盖复用前记录的默认样式。
        internal void ShowAtPitch(int count, float relativePitch)
        {
            count = Mathf.Clamp(count, 0, stars.Length);
            for (int i = 0; i < stars.Length; ++i) stars[i].enabled = i < count;
            if (count == 0 || !parent || parent.rect.width <= 0f || !MeasureStyle()) return;
            float actualWidth = relativePitch > 0f ? stars[0].rectTransform.rect.width : width * parent.rect.width;
            float actualPitch = (relativePitch > 0f ? relativePitch : pitch) * parent.rect.width;
            float center = portrait ? parent.InverseTransformPoint(portrait.TransformPoint(portrait.rect.center)).x : parent.rect.center.x;
            for (int i = 0; i < count; ++i)
            {
                var rect = stars[i].rectTransform;
                var minimum = rect.anchorMin; var maximum = rect.anchorMax;
                minimum.x = maximum.x = .5f;
                rect.anchorMin = minimum; rect.anchorMax = maximum;
                var size = rect.sizeDelta; size.x = actualWidth; rect.sizeDelta = size;
                var position = rect.anchoredPosition;
                position.x = center - parent.rect.center.x + (i - (count - 1) * .5f) * actualPitch + (rect.pivot.x - .5f) * actualWidth;
                rect.anchoredPosition = position;
            }
        }
    }
}
