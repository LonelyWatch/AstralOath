using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Client.Common;

namespace AstralOath.Client.Home
{
    internal sealed partial class EquipmentInventoryBinder
    {
        // 无参数，返回 void。循环切换背包排序，普通浏览时定位首行，整理时保持候选列表的原偏移。
        private void CycleBagOrder()
        {
            if (!CanBrowseEquipment) return;
            // The default score order has no level direction. Keep both level orders available.
            orderByLevelAscending = orderByLevelAscending switch
            {
                null => false,
                false => true,
                true => (bool?)null
            };
            Refresh(resetBagScroll:!organizingBag);
        }

        private IEnumerable<EquipmentInventoryItem> OrderBagItems(IEnumerable<EquipmentInventoryItem> items)
        {
            var label = bagPane.Require<GameText>("sortLabel");
            label.text = orderByLevelAscending.HasValue
                ? L("sortItemLevel") + (orderByLevelAscending.Value ? " ↑" : " ↓")
                : locale.Resolve("home.hero_inventory.sort_equipment_score");
            var sorted = orderByLevelAscending switch
            {
                true => items.OrderBy(i => i.itemLevel).ThenBy(i => i.enhanceLevel),
                false => items.OrderByDescending(i => i.itemLevel).ThenByDescending(i => i.enhanceLevel),
                null => items.OrderByDescending(ItemScore).ThenByDescending(i => i.itemLevel).ThenByDescending(i => i.enhanceLevel)
            };
            return sorted.ThenBy(i => i.instanceId, StringComparer.Ordinal);
        }
    }
}
