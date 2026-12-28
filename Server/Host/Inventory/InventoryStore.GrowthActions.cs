using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed partial class InventoryStore
{
    // db、tx 为 MySqlConnection 和 MySqlTransaction，player、operation 是玩家与幂等编号字符串。
    // request 为 GrowthCommand，state 为事务内 GrowthState，ct 为 CancellationToken。Task<GrowthState> 完成后返回扣费与成长后的状态。
    private async Task<GrowthState> ApplyGrowth(MySqlConnection db, MySqlTransaction tx, string player, string operation,
        GrowthCommand request, GrowthState state, CancellationToken ct)
    {
        int level = state.Level, stars = state.Stars, awakened = state.Awakenings, xp = state.Xp;
        var costs = new Dictionary<string,int>(StringComparer.Ordinal);
        var items = state.Items.ToDictionary(i => i.ItemId, StringComparer.Ordinal);
        void Charge(string id, long amount)
        {
            if (amount == 0) return;
            long total = costs.GetValueOrDefault(id) + amount;
            int available = id == "gold" ? state.Gold : items.GetValueOrDefault(id)?.Quantity ?? 0;
            if (amount < 0 || total > available) throw new EntryProblem(409, "growth_material_insufficient");
            costs[id] = (int)total;
        }
        switch (request.Action)
        {
            case "level":
            {
                if (level >= state.LevelCap) throw new EntryProblem(409, "hero_level_cap");
                var materials = request.Materials is { Length: > 0 } ? request.Materials :
                    [new GrowthMaterial(request.ItemId ?? "", request.Quantity)];
                if (materials.Any(m => m == null || string.IsNullOrEmpty(m.ItemId) || m.Quantity < 1) ||
                    materials.Select(m => m.ItemId).Distinct().Count() != materials.Length)
                    throw new EntryProblem(400, "invalid_growth_materials");
                var levels = state.Levels.ToDictionary(l => l.Level, l => l.Xp);
                long room = -xp;
                for (int next = level; next < state.LevelCap; next++)
                {
                    if (!levels.TryGetValue(next, out int value) || value <= 0)
                        throw new EntryProblem(503, "growth_config_incomplete");
                    room += value;
                }
                long gained = 0;
                int smallest = int.MaxValue;
                foreach (var material in materials)
                {
                    if (!items.TryGetValue(material.ItemId, out var food) || food.Action != "level" || food.Value < 1)
                        throw new EntryProblem(400, "invalid_growth_materials");
                    Charge(food.ItemId, material.Quantity);
                    Charge("gold", (long)food.Gold * material.Quantity);
                    gained += (long)food.Value * material.Quantity;
                    smallest = Math.Min(smallest, food.Value);
                }
                if (gained - smallest >= room) throw new EntryProblem(409, "growth_excess_materials");
                long experience = xp + Math.Min(room, gained);
                while (level < state.LevelCap && experience >= levels[level])
                    experience -= levels[level++];
                xp = checked((int)experience);
                break;
            }
            case "promote":
            {
                var cost = state.Promotion;
                if (cost == null || level < state.LevelCap) throw new EntryProblem(409, "hero_cannot_promote");
                if (!string.IsNullOrEmpty(request.ItemId) && request.ItemId != cost.ItemId)
                    throw new EntryProblem(409, "growth_materials_changed");
                if (!BloomCost.TryPlan(cost.ItemId, cost.Quantity, id => items.GetValueOrDefault(id)?.Quantity ?? 0, out var flowers))
                    throw new EntryProblem(409, "growth_material_insufficient");
                // 旧版仅传目标花，新版附带所见消耗。明细只用于比对，不由客户端指定扣款。
                if (request.Materials is { Length: > 0 } quoted)
                {
                    if (quoted.Any(m => m == null || string.IsNullOrEmpty(m.ItemId) || m.Quantity < 1) ||
                        quoted.Select(m => m.ItemId).Distinct(StringComparer.Ordinal).Count() != quoted.Length)
                        throw new EntryProblem(400, "invalid_growth_materials");
                    if (quoted.Length != flowers.Count || quoted.Any(m => flowers.GetValueOrDefault(m.ItemId) != m.Quantity))
                        throw new EntryProblem(409, "growth_materials_changed");
                }
                foreach (var flower in flowers) Charge(flower.Key, flower.Value);
                Charge("gold", cost.Gold);
                stars++;
                break;
            }
            case "ascend":
            case "awaken":
            {
                if (string.IsNullOrEmpty(request.ItemId) || !items.TryGetValue(request.ItemId, out var potion) ||
                    potion.Action != request.Action || potion.Value is < 1 or > 6)
                    throw new EntryProblem(400, "invalid_growth_potion");
                if (request.Action == "ascend")
                {
                    if (stars >= potion.Value) throw new EntryProblem(409, "hero_cannot_promote");
                    stars = potion.Value;
                }
                else
                {
                    if (stars < potion.Value || (potion.Value == 6 && level != 60) ||
                        awakened >= potion.Value || state.AwakeningSteps.Length < potion.Value)
                        throw new EntryProblem(409, "hero_cannot_awaken");
                    awakened = potion.Value;
                }
                Charge(potion.ItemId, 1);
                Charge("gold", potion.Gold);
                break;
            }
            case "skill":
            {
                var skill = state.Skills.FirstOrDefault(s => s.SkillId == request.SkillId)
                    ?? throw new EntryProblem(400, "hero_skill_unknown");
                if (skill.Rank >= skill.MaxRank) throw new EntryProblem(409, "hero_skill_max");
                Charge(skill.MaterialId, skill.Mola);
                Charge("gold", skill.Gold);
                await RunArtifactSql(db, tx, player, """
                    INSERT INTO inventory_hero_skill(instance_id,skill_id,skill_rank) VALUES(@instance,@skill,@next)
                    ON DUPLICATE KEY UPDATE skill_rank=@next
                    """, ct, ("@instance", state.InstanceId), ("@skill", skill.SkillId), ("@next", skill.Rank + 1));
                break;
            }
            default: throw new EntryProblem(400, "invalid_growth_action");
        }
        foreach (var cost in costs)
            await PostMaterial(db, tx, player, operation, cost.Key, -cost.Value, ct);
        await RunArtifactSql(db, tx, player, """
            UPDATE inventory_hero SET level=@level,stars=@stars WHERE instance_id=@id AND player_id=@player AND realm_id=@realm;
            INSERT INTO inventory_hero_growth(instance_id,experience,awakenings) VALUES(@id,@xp,@awakened)
            ON DUPLICATE KEY UPDATE experience=@xp,awakenings=@awakened;
            """, ct, ("@level", level), ("@stars", stars), ("@id", state.InstanceId), ("@xp", xp), ("@awakened", awakened));
        return await ReadHeroGrowth(db, tx, player, state.InstanceId, ct);
    }
}
