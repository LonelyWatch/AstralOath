using MySqlConnector;

namespace AstralOath.Server.Entry;

// Callers hold the arena_player owner lock through their transaction.
internal static class PlayerFlags
{
    internal const int NaturalCap = 5;
    internal const int IntervalSeconds = 3600;

    // balance 为 int 持有数，clock、now 为数据库时间。返回投影后的旗帜数、保留余量的时钟和可空的下次恢复 UTC。
    internal static (int Flags, DateTime Clock, DateTime? NextUtc) At(int balance, DateTime clock, DateTime now)
    {
        if (balance >= NaturalCap) return (balance, clock, null);
        long intervals = Math.Max(0, (now - clock).Ticks / (TimeSpan.TicksPerSecond * IntervalSeconds));
        int recovered = (int)Math.Min(NaturalCap - balance, intervals);
        int current = balance + recovered;
        if (current >= NaturalCap) return (current, now, null);
        var anchor = clock.AddSeconds(recovered * IntervalSeconds);
        return (current, anchor, DateTime.SpecifyKind(anchor.AddSeconds(IntervalSeconds), DateTimeKind.Utc));
    }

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
        var (result, anchor, _) = At(balance, clock, now);
        if (result == balance) return balance;
        using var update = Sql(db, tx, player, "UPDATE arena_tower_player SET flags=@balance,flag_clock=@clock WHERE player_id=@player AND realm_id=@realm;");
        update.Parameters.AddWithValue("@balance", result);
        update.Parameters.AddWithValue("@clock", anchor);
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
