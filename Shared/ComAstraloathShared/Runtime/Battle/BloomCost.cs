using System;
using System.Collections.Generic;

namespace AstralOath.Shared.Battle
{
    // 升星只向上抵扣，按最小单位计算。调用方负责读库存和原子扣款。
    public static class BloomCost
    {
        public const int Ratio = 5;
        private static readonly string[] Tiers = { "ma_elemental_1", "ma_elemental_2", "ma_elemental_3" };

        // itemId（string）为升星的目标材料。返回 bool，判断该档花是否能由更低档材料抵扣。
        public static bool AllowsSubstitutes(string itemId) => Array.IndexOf(Tiers, itemId) > 0;

        // itemId（string）为目标材料，required（int）为需求量，stock（Func<string,int>）按 ID 返回库存。
        // costs（Dictionary<string,int>）输出可用材料明细。返回 bool 表示能否足额扣款。
        public static bool TryPlan(string itemId, int required, Func<string, int> stock, out Dictionary<string, int> costs)
        {
            int count = Plan(itemId, required, stock, out costs);
            return required > 0 && count == required;
        }

        // itemId（string）为目标材料，required（int）为需求量，stock（Func<string,int>）按 ID 返回库存。
        // 返回 int 为可凑齐的整朵数，costs（Dictionary<string,int>）只列出这些整朵用到的材料。
        public static int Plan(string itemId, int required, Func<string, int> stock, out Dictionary<string, int> costs)
        {
            costs = new Dictionary<string, int>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(itemId) || required <= 0) return 0;
            int tier = Array.IndexOf(Tiers, itemId);
            int own = Math.Min(required, Math.Max(0, stock(itemId)));
            if (own > 0) costs.Add(itemId, own);
            if (tier <= 0 || own == required) return own;

            // 先用相邻档，再用下级补齐余数。只为最终能抵扣的整朵生成明细，零头留在背包。
            int adjacent = Math.Max(0, stock(Tiers[tier - 1]));
            int lower = tier == 2 ? Math.Max(0, stock(Tiers[0])) : 0;
            int filled = (int)Math.Min(required - own, ((long)adjacent + lower / Ratio) / Ratio);
            long need = (long)filled * Ratio;
            int used = (int)Math.Min(adjacent, need);
            if (used > 0) costs.Add(Tiers[tier - 1], used);
            if (need > used) costs.Add(Tiers[0], checked((int)((need - used) * Ratio)));
            return own + filled;
        }
    }
}
