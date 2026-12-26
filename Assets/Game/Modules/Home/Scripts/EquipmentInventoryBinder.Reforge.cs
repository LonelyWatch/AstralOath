using AstralOath.Client.Common;
using UnityEngine;

namespace AstralOath.Client.Home
{
    internal sealed partial class EquipmentInventoryBinder
    {
        private ReforgeBinder activeReforge;

        /// <summary>item 是当前装备。返回管理页能否继续强化或重铸。</summary>
        private bool CanUpgrade(EquipmentInventoryItem item) => item?.enhancementSupported == true &&
            (item.enhanceLevel < 15 || ReforgeBinder.Quoted(snapshot,item));

        /// <summary>button 是现有通用按钮，item 为其实际操作对象。更新标签，无返回值。</summary>
        private void PaintUpgrade(GameButton button, EquipmentInventoryItem item)
        {
            var label = button.GetComponentInChildren<GameText>(true);
            if (label) label.text = L(ReforgeBinder.Quoted(snapshot,item) ? "reforge.action" : "enhance");
        }

        /// <summary>item 为点击时的装备，使用与强化页互斥的窗口生命周期。无返回值。</summary>
        private void ShowReforge(EquipmentInventoryItem item)
        {
            enhancementWindows.ShowOverlay("reforge",scope =>
            {
                var view = new Reforge(page.Require<BindingMap>("reforge"));
                view.Root.transform.SetAsLastSibling();
                view.OpenScoped(panels,scope);
                var binder = new ReforgeBinder(view,scope,locale,api,slotDetails,ui,singleView.Map,
                    page.Require<BindingMap>("bagGrowth").Require<BindingMap>("itemTooltip"),SetCount,
                    () => enhancementWindows.CloseOverlay("reforge"),OnEquipmentEnhanced);
                activeReforge = binder;
                scope.Add(() => { if (activeReforge == binder) activeReforge = null; });
                binder.Show(snapshot,item);
            });
        }
    }
}
