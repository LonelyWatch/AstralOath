using System.Text.Json;
using System.Text.Json.Serialization;

namespace AstralOath.Admin;

internal static partial class AdminQueries
{
    // 审计投影独立于游戏程序集。只接收下列数值、目录键及开关，不将原始 JSON 透传到页面或 CSV。
    private sealed record Change([property: JsonRequired] long Before, [property: JsonRequired] long After);
    private sealed record Result(string? Hero, string? FromHero, string[]? Heroes,
        string? Artifact, string[]? Artifacts, string? Slot, int? Count, bool? Enabled, int? Skill, long? GoldSpent,
        Change? Level, Change? Experience, Change? Stars, Change? Awakening, Change? SkillRank,
        Change? Imprint, Change? Gold, Change? Enhancement, Change? LimitBreaks);

    // string operation 为服务端操作键，bool? enabled 为成交开关。返回 string? 业务名称，未知操作不解释其载荷。
    private static string? ActionName(string operation, bool? enabled) => operation switch
    {
        "inventory.hero.level" => "英雄升级",
        "inventory.hero.promote" => "英雄升星",
        "inventory.hero.ascend" => "灵药升星",
        "inventory.hero.awaken" => "英雄觉醒",
        "inventory.hero.skill" => "技能强化",
        "inventory.hero.imprint" => "刻印强化",
        "inventory.hero.imprintUnlock" => "解锁自身刻印",
        "inventory.hero.imprintSwitch" => enabled == true ? "切换为自身刻印" : "切换为开放型刻印",
        "inventory.hero.specialty" => "英雄转职",
        "inventory.hero.lock" => enabled == true ? "锁定英雄" : "解除英雄锁定",
        "inventory.hero.favorite" => enabled == true ? "收藏英雄" : "取消收藏",
        "inventory.hero.representative" => "设置代表英雄",
        "inventory.hero.transfer" => "传送英雄",
        "inventory.hero.starter_granted" => "获得初始英雄",
        "inventory.choice.redeem" => "领取召唤奖励",
        "inventory.equipment.equip" => "穿戴装备",
        "inventory.equipment.unequip" => "卸下装备",
        "inventory.equipment.unequip_all" => "卸下全部装备",
        "inventory.equipment.loadout" => "批量换装",
        "inventory.equipment.lock" => "锁定装备",
        "inventory.equipment.unlock" => "解除装备锁定",
        "inventory.equipment.sell" or "inventory.equipment.sell_batch" => "出售装备",
        "inventory.equipment.enhance" => "装备强化",
        "inventory.equipment.reforge" => "装备重铸",
        "inventory.artifact.equip" => "佩戴神器",
        "inventory.artifact.unequip" => "卸下神器",
        "inventory.artifact.lock" => enabled == true ? "锁定神器" : "解除神器锁定",
        "inventory.artifact.sell" or "inventory.artifact.sell_batch" => "出售神器",
        "inventory.artifact.enhance" => "神器强化",
        _ => null
    };

    // string operation 是原始操作键，string? json 为服务端结果快照。返回 string 成交说明，不从当前持有角色反推旧值。
    internal static string Describe(string operation, string? json)
    {
        if (json == null) return "未记录";
        Result? r;
        try { r = JsonSerializer.Deserialize<Result>(json, JsonSerializerOptions.Web); }
        catch (JsonException) { return "未记录"; }
        if (r == null || ActionName(operation, r.Enabled) is not { } action) return "未记录";
        var parts = new List<string>();
        if (r.Hero != null) parts.Add(r.FromHero == null ? CatalogName(r.Hero)
            : $"{CatalogName(r.FromHero)} → {CatalogName(r.Hero)}");
        if (r.Heroes is { Length: > 0 }) parts.Add(Summary(r.Heroes.OfType<string>()));
        if (r.Artifact != null) parts.Add(CatalogName(r.Artifact));
        if (r.Artifacts is { Length: > 0 }) parts.Add(Summary(r.Artifacts.OfType<string>()));
        string? slot = r.Slot switch
        {
            "weapon" => "武器", "helmet" => "头盔", "armor" => "铠甲", "necklace" => "项链",
            "ring" => "戒指", "boots" => "鞋子", _ => null
        };
        if (slot != null) parts.Add(slot);
        parts.Add(action);
        if (r.Count is > 0) parts.Add(operation == "inventory.equipment.loadout" ? $"选择数量 {r.Count}" : $"数量 {r.Count}");
        // string label 为数值名称，Change? c 为变动，string prefix 为单位前缀。无返回值，只添加本次操作涉及的字段。
        void Add(string label, Change? c, string prefix = "")
        {
            if (c != null) parts.Add(c.Before == c.After ? $"{label}{prefix}{c.After}"
                : $"{label}{prefix}{c.Before} → {prefix}{c.After}");
        }
        Add("", r.Level, "Lv.");
        Add("经验 ", r.Experience);
        Add("星级 ", r.Stars);
        Add("觉醒 ", r.Awakening);
        Add($"S{r.Skill} ", r.SkillRank, "+");
        Add("刻印 ", r.Imprint);
        Add("强化 ", r.Enhancement, "+");
        Add("突破 ", r.LimitBreaks);
        Add("金币 ", r.Gold);
        if (r.GoldSpent is > 0) parts.Add($"消耗金币 {r.GoldSpent}");
        return string.Join(" · ", parts);
    }
}
