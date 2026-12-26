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
            foreach (string key in new[] { "selected", "leftCard", "rightCard", "beforeCard", "afterCard", "template" })
                Bindings.Require<BindingMap>(key);
            foreach (string key in new[] { "crystal", "dial", "hammer", "rays", "check", "protection" })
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
    }
}
