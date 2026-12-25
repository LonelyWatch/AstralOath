using AstralOath.Client.Common;
using AstralOath.Client.Core;
using UnityEngine;
using UnityEngine.UI;

namespace AstralOath.Client.Home
{
    internal sealed partial class EquipmentInventoryBinder
    {
        private BindingMap bagHoldPreview;
        private GameButton bagHoldSource;

        /// <summary>绑定装备长按。card 是装备格绑定器，item 是本格装备，owner 管理本批格子的手势。返回 void，松开、滑动或换页即收起详情。</summary>
        private void BindBagHold(EquipmentItemCardBinder card, EquipmentInventoryItem item, BindingScope owner)
        {
            var button = card.Select;
            HoldTooltipBinding.Bind(button.gameObject, owner, () =>
            {
                if (busy || picker || requestId != null || !bagPane.gameObject.activeInHierarchy) return;
                if (!bagHoldPreview)
                {
                    // 只在首次长按时克隆一份只读预览，放在滚动遮罩外。所有格子共用，面板退出时销毁。
                    bagHoldPreview = Object.Instantiate(singleView.Map, ui.transform, false);
                    bagHoldPreview.name = NodeLabel.Format("BagHoldPreview");
                    bagHoldPreview.Require<GameButton>("dismiss").gameObject.SetActive(false);
                    if (!bagHoldPreview.TryGetComponent<CanvasGroup>(out var group))
                        group = bagHoldPreview.gameObject.AddComponent<CanvasGroup>();
                    group.blocksRaycasts = group.interactable = false;
                    // 原单件面板可能刚淡出，克隆时只清除副本继承的透明度。
                    if (bagHoldPreview.Require<GameObject>("popup").TryGetComponent<CanvasGroup>(out var popup))
                        popup.alpha = 1;
                    dialogScope.Add(() =>
                    {
                        if (bagHoldPreview) Object.Destroy(bagHoldPreview.gameObject);
                        bagHoldPreview = null;
                        bagHoldSource = null;
                    });
                }

                bagHoldSource = button;
                var tip = bagHoldPreview;
                SingleSlotEquipmentBinder.ShowPreview(tip, ui, locale, item, slotDetails.Cards);
                var column = tip.Require<BindingMap>("popupItem");
                if (!string.IsNullOrEmpty(item.equippedHeroId))
                    column.Require<GameText>("set").text = SetProgress(item, emphasizeName: true);
                tip.transform.SetAsLastSibling();
                tip.gameObject.SetActive(true);

                // 在通用预制的安全区域内定位。优先向右展开，越过列表右边界时翻到左侧，给手指留出空隙。
                var body = (RectTransform)column.transform.parent;
                var area = (RectTransform)body.parent;
                var cell = (RectTransform)button.transform;
                var grid = (RectTransform)bagPane.Require<ScrollRect>("items").transform;
                var center = area.InverseTransformPoint(cell.TransformPoint(cell.rect.center));
                float edge = area.InverseTransformPoint(grid.TransformPoint(grid.rect.max)).x;
                const float padding = 12f;
                var bounds = area.rect;
                float scale = Mathf.Min(body.localScale.x, Mathf.Min((bounds.height - padding * 2) / body.rect.height,
                    (bounds.width - padding * 2) / body.rect.width));
                body.localScale = new Vector3(scale, scale, 1);
                Vector2 half = body.rect.size * (scale * .5f);
                float gap = area.InverseTransformPoint(cell.TransformPoint(cell.rect.max)).x - center.x + 54f;
                float x = center.x + gap + half.x;
                if (x + half.x > edge && center.x - gap - half.x * 2 >= bounds.xMin + padding)
                    x = center.x - gap - half.x;
                body.localPosition = new Vector3(
                    Mathf.Clamp(x, bounds.xMin + padding + half.x, bounds.xMax - padding - half.x),
                    Mathf.Clamp(center.y, bounds.yMin + padding + half.y, bounds.yMax - padding - half.y), 0);
            }, () =>
            {
                // 多指先后按住不同装备时，旧手指松开不能关闭新的预览。
                if (bagHoldSource != button) return;
                bagHoldSource = null;
                if (bagHoldPreview) bagHoldPreview.gameObject.SetActive(false);
            });
        }
    }
}
