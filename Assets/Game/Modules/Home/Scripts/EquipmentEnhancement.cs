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
