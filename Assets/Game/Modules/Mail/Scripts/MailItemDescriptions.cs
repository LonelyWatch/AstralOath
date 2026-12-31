using System;
using System.Collections.Generic;
using AstralOath.Client.Common;

namespace AstralOath.Client.Mail
{
    // Display-only text, kept separate from authoritative rewards. Unknown items have no invented description.
    public static class MailItemDescriptions
    {
        private static readonly Dictionary<string, string> Zh = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["item.gmGift.kind"] = "特别礼物",
            ["item.gmGift.description"] = "内含邮件奖励的礼物箱。在邮箱内领取时可立即获得箱内所有道具。",
            ["item.owned"] = "目前持有{0}个"
        };

        public static string GetKind(MailReward reward)
        {
            if (reward == null) return string.Empty;
            if (reward.kind == "energy") return RewardItemText.Kind("energy");
            if (IsGmGift(reward)) return Zh["item.gmGift.kind"];
            return RewardItemText.Kind(reward.key);
        }

        // reward（MailReward）为附件或领取回执，返回 string。邮件指定的说明仅用于装备，其他物品沿用通用说明。
        public static string GetDescription(MailReward reward)
        {
            if (reward == null) return string.Empty;
            if (reward.kind == "equipment" && !string.IsNullOrWhiteSpace(reward.equipment?.displayDescription))
                return reward.equipment.displayDescription;
            if (reward.kind == "energy") return RewardItemText.Description("energy");
            if (IsGmGift(reward)) return Zh["item.gmGift.description"];
            return RewardItemText.Description(reward.key);
        }

        public static bool IsGmGift(MailReward reward) => reward != null && reward.kind == "bundle" && reward.key == "gm_gift";
        public static float DesignHeight(MailReward reward) => IsGmGift(reward) ? 285f : 375f;
        public static string Owned(long balance) => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            Zh["item.owned"], balance.ToString("N0", System.Globalization.CultureInfo.InvariantCulture));
    }
}
