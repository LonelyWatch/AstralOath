using AstralOath.Server.Entry;
using MySqlConnector;

namespace AstralOath.Server.Inventory;

internal sealed record SpecialtyQuote(string TargetHeroId, bool Unlocked, int Cost, int SkyStones, bool Specialized);

internal sealed partial class InventoryStore
{
    private static SpecialtyQuote? QuoteSpecialty(string heroId, bool unlocked, int skyStones)
    {
        if (!SpecialtyCatalog.TryTarget(heroId, out string target, out bool isSpecialized) ||
            !HeroLaunchPolicy.Current.Allows(target)) return null;

        // Existing grants of a specialty already own it. Persist that entitlement on their first return.
        unlocked |= isSpecialized;
        return new(target, unlocked, unlocked ? 0 : SpecialtyCatalog.Cost, skyStones, isSpecialized);
    }

    private async Task<GrowthState> SwitchSpecialty(MySqlConnection db, MySqlTransaction tx, string player, string operation,
        GrowthCommand request, GrowthState state, CancellationToken ct)
    {
        // The owner lock covers the quote, saved squads, resource ledger and final reread.
        var quote = state.Specialty;
        if (quote == null || state.HeroId != request.ExpectedHeroId ||
            quote.TargetHeroId != request.TargetHeroId || quote.Cost != request.ExpectedCost)
            throw new EntryProblem(409, "specialty_quote_changed");

        string id = state.InstanceId, target = quote.TargetHeroId;
        await RefreshSavedSquads(db, tx, player, id, target, ct);
        if (quote.Cost > 0)
            await DebitSkyStones(db, tx, player, quote.Cost, "specialty-" + operation, ct);

        using (var change = Command(db, tx, """
            UPDATE inventory_hero SET template_id=@target
            WHERE player_id=@player AND realm_id=@realm AND instance_id=@id AND template_id=@previous;
            """, player))
        {
            change.Parameters.AddWithValue("@id", id);
            change.Parameters.AddWithValue("@target", target);
            change.Parameters.AddWithValue("@previous", state.HeroId);
            if (await change.ExecuteNonQueryAsync(ct) != 1)
                throw new EntryProblem(409, "specialty_quote_changed");
        }
        // Preserve the original payment. Collection entries prevent a later summon of a starter
        // from being shown as NEW, but they never determine eligibility for a free switch.
        await RunArtifactSql(db, tx, player, """
            UPDATE arena_player p JOIN inventory_hero_flags f ON f.instance_id=@id AND f.representative=TRUE
            SET p.avatar_id=@target WHERE p.id=@player;
            INSERT INTO player_profile(player_id,realm_id,revision,updated_at)
            SELECT @player,@realm,1,UTC_TIMESTAMP(6) FROM inventory_hero_flags WHERE instance_id=@id AND representative=TRUE
            ON DUPLICATE KEY UPDATE revision=revision+1,updated_at=UTC_TIMESTAMP(6);
            INSERT INTO inventory_hero_specialty(instance_id,skystones_paid,unlocked_at)
            VALUES(@id,@cost,UTC_TIMESTAMP(6)) ON DUPLICATE KEY UPDATE instance_id=@id;
            INSERT INTO summon_collection(player_id,realm_id,kind,template_id)
            SELECT w.player_id,w.realm_id,'hero',forms.hero FROM summon_wallet w
            CROSS JOIN (SELECT @previous AS hero UNION ALL SELECT @target) forms
            WHERE w.player_id=@player AND w.realm_id=@realm
            ON DUPLICATE KEY UPDATE kind='hero';
            """, ct, ("@id", id), ("@cost", quote.Cost), ("@previous", state.HeroId), ("@target", target));

        // Combat reads every skill on the instance. Re-key the actual rows by public slot rather
        // than retaining stale ranks from an inactive form or guessing IDs by string replacement.
        var catalog = heroes?.GrowthCatalog ?? throw new EntryProblem(503, "growth_catalog_unavailable");
        var slots = catalog.skills.Where(s => s.heroId == target && !s.hidden).OrderBy(s => s.slot).ToArray();
        if (slots.Length != state.Skills.Length) throw new EntryProblem(503, "growth_config_incomplete");
        for (int i = 0; i < slots.Length; ++i)
        {
            var skill = state.Skills[i];
            if (skill.Rank == 0) continue;
            await RunArtifactSql(db, tx, player, """
                UPDATE inventory_hero_skill SET skill_id=@next WHERE instance_id=@id AND skill_id=@skill;
                """, ct, ("@id", id), ("@skill", skill.SkillId), ("@next", slots[i].id));
        }

        var result = await ReadHeroGrowth(db, tx, player, id, ct);
        if (!result.Skills.Select(s => s.Rank).SequenceEqual(state.Skills.Select(s => s.Rank)))
            throw new EntryProblem(503, "growth_config_incomplete");
        return result;
    }

    private static async Task RefreshSavedSquads(MySqlConnection db, MySqlTransaction tx, string player,
        string id, string target, CancellationToken ct)
    {
        // Slots reference instances. Preserve the switching instance and its position in every
        // formation, removing only another copy that would now violate template uniqueness.
        foreach (string members in new[] { "arena_tower_squad_member", "dungeon_squad_member" })
        {
            using var conflict = Command(db, tx, $"""
                DELETE b FROM {members} a
                JOIN {members} b ON b.player_id=a.player_id AND b.realm_id=a.realm_id AND b.number=a.number
                JOIN inventory_hero h ON h.instance_id=b.instance_id AND h.player_id=b.player_id AND h.realm_id=b.realm_id
                WHERE a.player_id=@player AND a.realm_id=@realm AND a.instance_id=@id
                  AND b.instance_id<>a.instance_id AND h.template_id=@target;
                """, player);
            conflict.Parameters.AddWithValue("@id", id);
            conflict.Parameters.AddWithValue("@target", target);
            await conflict.ExecuteNonQueryAsync(ct);
        }
    }
}
