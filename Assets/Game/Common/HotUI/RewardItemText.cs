using System;
using System.Collections.Generic;

namespace AstralOath.Client.Common
{
    public static class RewardItemText
    {
        // Local display defaults for receipts without item text. Keys follow the inventory
        // and attendance catalogs (030, 032, 036, 068, 071) and Config/Shop. Never infer quantities here.
        private static readonly Dictionary<string,(string kind,string description)> Items = new(StringComparer.Ordinal)
        {
            ["flags"]=("入场券","挑战竞技场时消耗的旗帜。"),
            ["conquest"]=("货币","在竞技场获胜时获得，可在交易所兑换装备和强化石等物品。"),
            ["friendship"]=("货币","可在商店兑换行动力、旗帜等物品。"),
            ["reputation"]=("货币","通过每日任务奖励获得的声誉。"),
            ["dailyGoldBoost"]=("增益效果","领取后立即生效，1小时内战斗获得的金币增加10%。"),
            ["powder"]=("货币","出售神器时获得，可在商店兑换神器和神器强化材料。"),
            ["goldTransmitStones"]=("货币","可在传承石商店兑换银河书签等物品。"),
            ["silverTransmitStones"]=("货币","传送英雄时获得，可在传承石商店兑换物品。"),
            ["voucher"]=("货币","可在商店兑换天空石。"),
            ["energy"]=("入场券","冒险时必不可少的行动力。"),
            ["stigma"]=("材料","蕴含圣树力量的叶子。"),
            ["lesserCharm"]=("强化材料","用于强化神器的下级强化石。"),
            ["greaterCharm"]=("强化材料","用于强化神器的上级强化石。"),
            ["epicCharm"]=("强化材料","用于强化神器的传说强化石。"),
            ["ma_m8021"]=("英雄升等材料","升华为协助成长的强力气息，可大幅提升英雄经验值。"),
            ["ma_m8031"]=("英雄升等材料","升华为协助成长的强力气息，可大幅提升英雄经验值。"),
            ["ma_elemental_1"]=("英雄升级材料","用于将英雄提升至3星或4星。"),
            ["ma_elemental_2"]=("英雄升级材料","用于将英雄提升至5星。"),
            ["ma_elemental_3"]=("英雄升级材料","用于将英雄提升至6星。"),
            ["ma_moragora1"]=("强化技能材料","用于强化英雄技能的珍贵材料。"),
            ["ma_gradejump_1"]=("英雄升级材料","据说，这是一种能以不明魔力大幅提升能力的秘药。是高价的稀有物品，目前尚未发现副作用。\n\n可以将英雄一次性升级至6★的秘药。"),
            ["ma_awakenjump_1"]=("觉醒材料","据说，这是一种能以不明魔力使人精神焕发的秘药。是高价的稀有物品，目前尚未发现副作用。\n\n可以将英雄一次性觉醒至第6阶段的秘药。"),
            ["ma_est4e"]=("装备强化材料","用于提升装备强化等级的材料。"),
            ["ma_est4j"]=("强化材料","用于提升饰品强化等级的材料。"),
            ["heroTicket45"]=("召唤券","随机召唤1名英雄，4★概率85%，5★概率15%。"),
            ["heroTicket5"]=("召唤券","随机召唤1名5★英雄。"),
            ["artifactTicket5"]=("召唤券","随机召唤1件5★神器。"),
            ["rookie_hero_choice"]=("活动奖励","可选择并获得一名5★英雄。"),
            ["moonlight_hero_choice"]=("活动奖励","可从第一期月光羁绊的6名5★月光英雄中选择并获得1名。"),
            ["bottle"]=("强化材料","用于突破5★神器的极限。"),
            ["leif"]=("货币","被誉为神之点心的天上食材。可换取各种入场券。"),
            ["skystones"]=("货币","可用于兑换召唤书签等物品的宝石。"),
            ["gold"]=("货币","用于装备强化、购买商品等用途的货币。"),
            ["mysticMedals"]=("召唤","用于神秘召唤的奖牌。"),
            ["galaxyBookmarks"]=("召唤","用于月光召唤的书签。"),
            ["epicBookmarks"]=("召唤","可用于誓约召唤。"),
            ["freeCovenant"]=("召唤","领取后可在誓约召唤中免费单次召唤，仅领取当日有效。每日重置时清除未使用的额外次数。"),
            // Project translation of the original Japanese ticketrare_de.
            ["bookmarks"]=("召唤","继承者可打开特殊书页，以此召唤英雄的书签。")
        };

        public static string Kind(string id) => id!=null && Items.TryGetValue(id,out var item) ? item.kind : "";
        public static string Description(string id) => id!=null && Items.TryGetValue(id,out var item) ? item.description : "";
    }
}
