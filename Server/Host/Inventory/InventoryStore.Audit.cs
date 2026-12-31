using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed partial class InventoryStore
{
    // before、after 为同一事务内的 GrowthState，string action 为已执行的养成键。返回 AuditResult，含当时的模板与实际数值变化。
    private static AuditResult GrowthResult(GrowthState before, GrowthState after, string action)
    {
        int skill = -1;
        if (action == "skill")
        {
            // 两份快照均按技能槽排列。仅在技能强化时比对，避免把转职的技能替换记为强化。
            for (int i = 0; i < before.Skills.Length; i++)
                if (before.Skills[i].Rank != after.Skills[i].Rank) { skill = i; break; }
        }
        return new AuditResult(
            Hero: after.HeroId, FromHero: before.HeroId != after.HeroId ? before.HeroId : null,
            Level: action == "level" ? new(before.Level, after.Level) : AuditChange.Between(before.Level, after.Level),
            Experience: AuditChange.Between(before.Xp, after.Xp),
            Stars: AuditChange.Between(before.Stars, after.Stars),
            Awakening: AuditChange.Between(before.Awakenings, after.Awakenings),
            Skill: skill < 0 ? null : skill + 1,
            SkillRank: skill < 0 ? null : new(before.Skills[skill].Rank, after.Skills[skill].Rank),
            Imprint: AuditChange.Between(before.ImprintRank, after.ImprintRank),
            Enabled: action == "imprintSwitch" ? after.ImprintSelf : null,
            Gold: AuditChange.Between(before.Gold, after.Gold));
    }

    // MySqlConnection db、MySqlTransaction tx 为库存连接和事务，string player 为玩家编号，string? instance 是佩戴者实例号。
    // CancellationToken ct 控制取消，返回 Task<string?>，完成时提供本次成交的英雄模板，无佩戴者时返回空值。
    private static async Task<string?> WearerTemplate(MySqlConnection db, MySqlTransaction tx, string player,
        string? instance, CancellationToken ct)
    {
        if (instance == null) return null;
        using var query = Command(db, tx, """
            SELECT template_id FROM inventory_hero
            WHERE player_id=@player AND realm_id=@realm AND instance_id=@instance
            """, player);
        query.Parameters.AddWithValue("@instance", instance);
        return await query.ExecuteScalarAsync(ct) as string;
    }
}
