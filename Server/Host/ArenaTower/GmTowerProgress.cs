using AstralOath.Server.Entry;
using MySqlConnector;

namespace AstralOath.Server.ArenaTower;

// A development unlock is not a battle, clear, ranking result, or reward.
internal static class GmTowerProgress
{
    internal static readonly int MaxStage = new TowerCatalog().Stages.Max(stage => stage.Stage);

    internal static async Task<int> Read(MySqlConnection db, MySqlTransaction? tx, string player, CancellationToken ct)
    {
        using var command = new MySqlCommand("SELECT target_stage FROM development_tower_unlock WHERE player_id=@player AND realm_id=@realm", db, tx);
        command.Parameters.AddWithValue("@player", player);
        command.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        object? value = await command.ExecuteScalarAsync(ct);
        return value == null ? 1 : Math.Clamp(Convert.ToInt32(value), 1, MaxStage);
    }

    internal static async Task<int> Current(MySqlConnection db, MySqlTransaction tx, string player, CancellationToken ct)
    {
        using var command = new MySqlCommand("SELECT COALESCE(MAX(stage),0) FROM arena_tower_clear WHERE player_id=@player AND realm_id=@realm", db, tx);
        command.Parameters.AddWithValue("@player", player);
        command.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        int natural = Convert.ToInt32(await command.ExecuteScalarAsync(ct)) + 1;
        return Math.Min(MaxStage, Math.Max(natural, await Read(db, tx, player, ct)));
    }

    // The caller holds the same player row lock and idempotent operation transaction as all GM writes.
    internal static async Task Unlock(MySqlConnection db, MySqlTransaction tx, string player, int stage, CancellationToken ct)
    {
        if (stage < 1 || stage > MaxStage) throw new EntryProblem(400, "invalid_gm_action");
        using var command = new MySqlCommand("""
            INSERT INTO development_tower_unlock(player_id,realm_id,target_stage,updated_at)
            VALUES (@player,@realm,@stage,UTC_TIMESTAMP(6))
            ON DUPLICATE KEY UPDATE target_stage=GREATEST(target_stage,@stage),updated_at=UTC_TIMESTAMP(6)
            """, db, tx);
        command.Parameters.AddWithValue("@player", player);
        command.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        command.Parameters.AddWithValue("@stage", stage);
        await command.ExecuteNonQueryAsync(ct);
    }
}
