using MySqlConnector;

namespace AstralOath.Server.Entry;

// Callers hold the arena_player owner lock through their transaction.
internal static class PlayerFlags
{
    internal const int NaturalCap = 5;

    internal static async Task<int> Read(MySqlConnection db, MySqlTransaction tx, string player, CancellationToken ct)
    {
        using (var create = Sql(db, tx, player, """
            INSERT INTO arena_tower_player(player_id,realm_id,flag_clock) VALUES(@player,@realm,UTC_TIMESTAMP(6))
            ON DUPLICATE KEY UPDATE player_id=@player;
            """)) await create.ExecuteNonQueryAsync(ct);
        using var query = Sql(db, tx, player, "SELECT flags,flag_clock,UTC_TIMESTAMP(6) FROM arena_tower_player WHERE player_id=@player AND realm_id=@realm FOR UPDATE;");
        await using var row = await query.ExecuteReaderAsync(ct);
        await row.ReadAsync(ct);
        int balance = row.GetInt32(0);
        DateTime clock = row.GetDateTime(1), now = row.GetDateTime(2);
        await row.DisposeAsync();
        if (balance >= NaturalCap) return balance;
        int recovered = (int)Math.Min(NaturalCap - balance, Math.Max(0, (now - clock).TotalHours));
        if (recovered == 0) return balance;
        int result = balance + recovered;
        using var update = Sql(db, tx, player, "UPDATE arena_tower_player SET flags=@balance,flag_clock=@clock WHERE player_id=@player AND realm_id=@realm;");
        update.Parameters.AddWithValue("@balance", result);
        update.Parameters.AddWithValue("@clock", result >= NaturalCap ? now : clock.AddHours(recovered));
        await update.ExecuteNonQueryAsync(ct);
        return result;
    }

    internal static async Task Change(MySqlConnection db, MySqlTransaction tx, string player, int delta, CancellationToken ct)
    {
        int current = await Read(db, tx, player, ct);
        long next = current + (long)delta;
        if (next < 0) throw new EntryProblem(409, "tower_flags_empty");
        if (next > 1_000_000_000) throw new EntryProblem(409, "resource_overflow");
        using var update = Sql(db, tx, player, """
            UPDATE arena_tower_player SET flags=@balance,
              flag_clock=CASE WHEN @current>=5 OR @balance>=5 THEN UTC_TIMESTAMP(6) ELSE flag_clock END
            WHERE player_id=@player AND realm_id=@realm;
            """);
        update.Parameters.AddWithValue("@balance", next);
        update.Parameters.AddWithValue("@current", current);
        await update.ExecuteNonQueryAsync(ct);
    }

    static MySqlCommand Sql(MySqlConnection db, MySqlTransaction tx, string player, string sql)
    {
        var command = new MySqlCommand(sql, db, tx);
        command.Parameters.AddWithValue("@player", player);
        command.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        return command;
    }
}
