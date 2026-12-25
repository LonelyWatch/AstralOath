using System;
using System.Collections.Generic;
using System.Linq;
using AstralOath.Shared.Battle;

namespace AstralOath.Client.Home
{
    public static class HeroGrowthSelection
    {
        // state（HeroGrowthState）为服务端养成快照，costs（Dictionary<string,int>）输出各档花的预扣量。
        // 返回 int 为可抵扣的目标花数，最多补到本次需求。
        public static int BloomOffer(HeroGrowthState state, out Dictionary<string, int> costs)
        {
            var promotion = state.promotion;
            return BloomCost.Plan(promotion?.itemId, promotion?.quantity ?? 0, id =>
                (int)Math.Clamp(state.items.FirstOrDefault(i => i.itemId == id && i.action == "promote")?.quantity ?? 0, 0L, int.MaxValue),
                out costs);
        }

        public static (int level, int xp) Preview(HeroGrowthState hero, long gain)
        {
            int level = hero.level;
            long xp = hero.xp + Math.Max(0, gain);
            while (level < hero.levelCap)
            {
                int threshold = hero.levels.FirstOrDefault(x => x.level == level)?.xp ?? 0;
                if (threshold <= 0 || xp < threshold) break;
                xp -= threshold;
                level++;
            }
            return (level, level >= hero.levelCap ? 0 : (int)Math.Min(int.MaxValue, xp));
        }

        public static HeroGrowthMaterial[] AutoFill(HeroGrowthState hero, HeroGrowthItem[] items)
        {
            // Penguin denominations are nested multiples. Try each denomination as the final
            // overshooting piece, then choose the least excess and the least gold.
            var food = items.Where(x => x.quantity > 0 && x.value > 0).OrderByDescending(x => x.value).ToArray();
            long goal = hero.levels.Where(x => x.level >= hero.level && x.level < hero.levelCap).Sum(x => (long)x.xp) - hero.xp;
            if (goal <= 0) return Array.Empty<HeroGrowthMaterial>();
            // Balances are 64-bit. Extra stock above the XP still needed has no effect
            // on this selection and must not overflow the inventory-value sum.
            long total=0;
            foreach(var item in food)
            {
                long remaining=goal-total;
                long needed=(remaining+item.value-1)/item.value;
                total+=Math.Min(remaining,(long)item.value*Math.Min(needed,item.quantity));
                if(total==goal)break;
            }
            goal=total;
            if(goal==0)return Array.Empty<HeroGrowthMaterial>();
            var best = new Dictionary<string,int>();
            long bestXp = long.MaxValue, bestGold = long.MaxValue;
            foreach (var last in food)
            {
                long xp = 0, gold = 0;
                var selection = new Dictionary<string,int>();
                foreach (var item in food)
                {
                    long stock = item.quantity - (item == last ? 1 : 0);
                    int count = (int)Math.Min(stock, (goal - xp) / item.value);
                    if (count == 0) continue;
                    xp += (long)count * item.value;
                    gold += (long)count * item.gold;
                    selection[item.itemId] = count;
                }
                if (xp < goal)
                {
                    selection.TryGetValue(last.itemId, out var used);
                    selection[last.itemId] = used + 1;
                    xp += last.value;
                    gold += last.gold;
                }
                foreach (var item in food)
                {
                    if (xp <= goal || !selection.TryGetValue(item.itemId, out int count)) continue;
                    int surplus = (int)Math.Min(count, (xp - goal) / item.value);
                    xp -= (long)surplus * item.value;
                    gold -= (long)surplus * item.gold;
                    if (surplus == count) selection.Remove(item.itemId);
                    else selection[item.itemId] = count - surplus;
                }
                if (xp < goal || xp > bestXp || (xp == bestXp && gold >= bestGold)) continue;
                best = selection;
                bestXp = xp;
                bestGold = gold;
            }
            return best.Select(x => new HeroGrowthMaterial { itemId=x.Key,quantity=x.Value }).ToArray();
        }
    }
}
