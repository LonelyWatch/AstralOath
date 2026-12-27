using AstralOath.Client.Common;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    public sealed class EquipmentEnhancement : UIPanelBase
    {
        public override string PrefabPath => "home/equipment-enhancement";
        internal BindingMap Map => Bindings;
        public EquipmentEnhancement() { }
        internal EquipmentEnhancement(BindingMap map) => BindTo(map.gameObject);
        /// <summary>key（string）为绑定名，text（string）为单行富文本，right（float）为右侧留白，row（BindingMap）为可选材料行。返回仅横向适配列宽的 GameText。</summary>
        internal GameText ShowDetail(string key, string text, float right = 0f, BindingMap row = null)
        {
            var label = (row ? row : Bindings).Require<GameText>(key);
            if (label.enableAutoSizing) label.fontSize = label.fontSizeMax;
            label.enableAutoSizing = false;
            label.enableWordWrapping = false;
            label.overflowMode = TMPro.TextOverflowModes.Overflow;
            label.text = text ?? string.Empty;
            var rect = label.rectTransform;
            float pivot = label.horizontalAlignment == TMPro.HorizontalAlignmentOptions.Right ? 1f : 0f;
            if (rect.pivot.x != pivot)
            {
                // 数值固定右沿，名称固定左沿。改变缩放中心时保持原来的列位置。
                float offset = (pivot - rect.pivot.x) * rect.rect.width;
                rect.pivot = new Vector2(pivot, rect.pivot.y);
                rect.anchoredPosition += Vector2.right * offset;
            }
            float natural = label.preferredWidth - label.margin.x - label.margin.z;
            // 窄屏先收回未变化属性的增量留白，保证短数值保持原宽。
            if (right > 18f) right = Mathf.Min(right, Mathf.Max(18f, rect.rect.width - 75f));
            float width = Mathf.Max(1f, rect.rect.width - right);
            float scale = width / Mathf.Max(width, natural);
            if (row && key == "experience" && rect.childCount > 0 && rect.localScale.x != scale)
            {
                // 经验图标是数值的左锚点子节点，保持其尺寸和间距。
                var icon = (RectTransform)rect.GetChild(0);
                float ratio = rect.localScale.x / scale;
                icon.localScale = new Vector3(icon.localScale.x * ratio, 1f, 1f);
                icon.anchoredPosition = new Vector2(icon.anchoredPosition.x * ratio, icon.anchoredPosition.y);
            }
            rect.localScale = new Vector3(scale, 1f, 1f);
            label.margin = new Vector4(0f, 0f, right / scale, 0f);
            return label;
        }

        internal void AlignIngredientCounts()
        {
            // Keep native full-width anchors. The compact slot reserves its lower quarter for quantity.
            for (int i = 0; i < 5; i++)
            {
                var count = Bindings.Require<GameText>("ingredientCount" + i).rectTransform;
                count.anchoredPosition = new Vector2(0, -40);
            }
        }

        public override void Validate()
        {
            foreach (var key in new[] { "back", "submit", "clear", "auto", "quantityConfirm", "quantityCancel", "quantityMin", "quantityMax", "quantityMinus", "quantityPlus", "powderOnly", "auto3", "auto6", "auto9", "auto12", "auto15" })
                Bindings.Require<GameButton>(key);
            Bindings.Require<Slider>("quantitySlider");
            Bindings.Require<BindingMap>("quantity");
            Bindings.Require<GameObject>("quantityPopup"); Bindings.Require<GameObject>("autoPopup");
            Bindings.Require<BindingMap>("card"); Bindings.Require<BindingMap>("thumbnail");
            for (int i = 0; i < 4; i++) Bindings.Require<BindingMap>("row" + i);
            Bindings.Require<Image>("powderOnlyCheck");
            for (int stage = 3; stage <= 15; stage += 3) Bindings.Require<Image>("auto" + stage + "Selected");
            for (int i = 0; i < 4; i++) Bindings.Require<RawImage>("subSweep" + i);
            Bindings.Require<RawImage>("scoreSweep");
            Bindings.Require<BindingMap>("previewBadge");
            Bindings.Require<GameObject>("successToast");
            Bindings.Require<Image>("setIcon");
            Bindings.Require<Image>("CardFlash");
            Bindings.Require<Image>("Lightning");
            Bindings.Require<GameText>("quantityDismiss");
            for (int i = 0; i < 5; i++) Bindings.Require<BindingMap>("burst" + i);
            Bindings.Require<AudioSource>("audio");
        }
    }
}
