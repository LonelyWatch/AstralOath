using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class Reforge : UIPanelBase
    {
        public override string PrefabPath => "home/reforge";
        internal BindingMap Map => Bindings;
        public Reforge() { }
        internal Reforge(BindingMap map) => BindTo(map.gameObject);

        /// <summary>检查重铸页面、确认框、结果和公共控件的必需引用。无参数，无返回值。</summary>
        public override void Validate()
        {
            foreach (string key in new[] { "back", "review", "cancel", "confirm", "dismiss", "sort", "clear" })
                Bindings.Require<GameButton>(key);
            foreach (string key in new[] { "confirmation", "outcome", "strike", "preview", "empty", "toast" })
                Bindings.Require<GameObject>(key);
            foreach (string key in new[] { "selected", "leftCard", "rightCard", "template" })
                Bindings.Require<BindingMap>(key);
            foreach (string key in new[] { "before", "after" }) Bindings.Require<RectTransform>(key);
            foreach (string key in new[] { "crystal", "dial", "hammer", "rays", "shade", "check", "protection" })
                Bindings.Require<Image>(key);
            for (int i = 0; i < 6; i++)
            {
                Bindings.Require<GameButton>("slot" + i);
                Bindings.Require<Image>("glow" + i);
            }
            Bindings.Require<RectTransform>("cards");
            Bindings.Require<ScrollRect>("scroll");
            Bindings.Require<AudioSource>("audio");
        }

        /// <summary>根据右栏实际宽度换算三列装备卡大小。无参数，无返回值。</summary>
        internal void FitGrid()
        {
            var grid = Bindings.Require<RectTransform>("cards").GetComponent<GridLayoutGroup>();
            float width = ((RectTransform)grid.transform).rect.width;
            if (width < 40) return;
            float size = Mathf.Min(150, Mathf.Floor((width - grid.padding.horizontal - 2 * grid.spacing.x) / 3));
            var cell = new Vector2(size, Mathf.Round(size * 1.27f));
            if (grid.cellSize != cell) grid.cellSize = cell;
        }

        /// <summary>before、after 为只读的通用装备弹板。按更高的内容计算统一比例，左右卡片等宽对齐。无返回值。</summary>
        internal void FitReceipt(BindingMap before, BindingMap after)
        {
            RectTransform Body(BindingMap preview)
            {
                var body = (RectTransform)preview.Require<BindingMap>("popupItem").transform.parent;
                var bounds = (RectTransform)body.parent;
                bounds.anchorMin = bounds.offsetMin = Vector2.zero;
                bounds.anchorMax = Vector2.one;
                bounds.offsetMax = Vector2.zero;
                body.anchoredPosition = Vector2.zero;
                return body;
            }

            var left = Body(before);
            var right = Body(after);
            var area = Bindings.Require<RectTransform>("before").rect;
            float scale = Mathf.Min(area.width / left.rect.width, area.height / Mathf.Max(left.rect.height, right.rect.height));
            left.localScale = right.localScale = new Vector3(scale, scale, 1f);
        }
    }
}
