using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class HeroInformation : UIPanelBase
    {
        public const string Address = "home/hero-information";
        public override string PrefabPath => Address;
        internal BindingMap Map => Bindings;
        // scope 在详情关闭时还原预制布局。返回覆盖可见面板的立绘，偏置和取景高度保持不变。
        internal RawImage FitPortrait(AstralOath.Client.Core.BindingScope scope)
        {
            var image = Bindings.Require<RawImage>("animated");
            var rect = image.rectTransform;
            var min = rect.anchorMin;
            var max = rect.anchorMax;
            var size = rect.sizeDelta;
            rect.anchorMin = new Vector2(0, min.y);
            rect.anchorMax = new Vector2(1, max.y);
            rect.sizeDelta = new Vector2(2f * Mathf.Abs(rect.anchoredPosition.x) + 2f, size.y);
            scope.Add(() =>
            {
                if (!rect) return;
                rect.anchorMin = min;
                rect.anchorMax = max;
                rect.sizeDelta = size;
            });
            return image;
        }

        internal void PlaceRarity(GameText name)
        {
            var rail = Bindings.Require<RectTransform>("stars");
            var owner = (RectTransform)rail.parent;
            PlaceTag(rail, owner.rect.width * .036f + Mathf.Min(520, name.preferredWidth) + 10, 170);
            for (int i = 0; i < rail.childCount; ++i)
            {
                var rect = (RectTransform)rail.GetChild(i);
                var size = new Vector2(rail.rect.width * .255f, rail.rect.height);
                var center = rail.rect.min + new Vector2(rail.rect.width * (i * .17f + .1275f), rail.rect.height * .5f);
                rect.anchorMin = rect.anchorMax = Vector2.one * .5f;
                rect.sizeDelta = size;
                rect.anchoredPosition = center - rail.rect.center + Vector2.Scale(rect.pivot - Vector2.one * .5f, size);
            }
        }
        internal static void PlaceTag(RectTransform rect, float left, float width)
        {
            var min = rect.anchorMin; var max = rect.anchorMax;
            min.x = max.x = 0;
            rect.anchorMin = min; rect.anchorMax = max;
            var size = rect.sizeDelta; size.x = width; rect.sizeDelta = size;
            var position = rect.anchoredPosition; position.x = left + width * rect.pivot.x; rect.anchoredPosition = position;
        }
        public override void Validate()
        {
            Bindings.Require<GameButton>("close");
            Bindings.Require<RawImage>("animated");
            Bindings.Require<GameObject>("skillTemplate");
        }

        // 只在运行中的英雄信息窗口调整外框命中区。无参数，无返回值。
        internal void FitDismissArea()
        {
            // 外框图片包含一圈透明投影。只有卡片正文拦截点击，底部和两侧留白由下层关闭按钮接收。
            var body = (RectTransform)Bindings.Require<GameText>("name").transform.parent;
            var frame = body.Find("OriginalFrameShadow").GetComponent<Image>();
            var rect = frame.rectTransform;
            var lower = body.rect.min - (Vector2)body.InverseTransformPoint(rect.TransformPoint(rect.rect.min));
            var upper = (Vector2)body.InverseTransformPoint(rect.TransformPoint(rect.rect.max)) - body.rect.max;
            frame.raycastPadding = new Vector4(lower.x, lower.y, upper.x, upper.y);
        }
    }
}
