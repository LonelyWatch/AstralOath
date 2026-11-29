using System.Data;
using System.Globalization;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using AstralOath.Server.Mail;
using AstralOath.Server.Summon;
using MySqlConnector;

namespace AstralOath.Server.Attendance;

internal sealed class MerurinStore(IConfiguration config, SummonCatalog calendarClock, SummonStore summon, TimeProvider clock)
{
    internal async Task<AttendancePage> Visit(string player, AttendanceClaim? claim, CancellationToken ct)
    {
        string? connection = config.GetConnectionString("MySql");
        if (string.IsNullOrWhiteSpace(connection)) throw new EntryProblem(503, "database_unavailable");
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (claim != null) await InventoryStore.LockInventoryOwner(db, tx, player, ct);
        if (!await PlayerNicknameRegistry.InRealm(db, player, ct, tx)) throw new EntryProblem(403, "invalid_realm");
        DateOnly today = DateOnly.FromDateTime(calendarClock.LastReset(clock.GetUtcNow()).UtcDateTime);
        if (claim != null && claim.ServiceDay != today) throw new EntryProblem(409, "attendance_day_changed");

        DateOnly? previous = null;
        int cycle = 1, claimed = 0, streak = 0;
        using (var last = Command("""
            SELECT service_day,cycle_index,day_index,consecutive_days FROM merurin_attendance_claim
            WHERE player_id=@player AND realm_id=@realm ORDER BY service_day DESC LIMIT 1
            """))
        await using (var row = await last.ExecuteReaderAsync(ct))
        {
            if (await row.ReadAsync(ct))
            {
                previous = DateOnly.FromDateTime(row.GetDateTime(0));
                cycle = row.GetInt32(1);
                claimed = row.GetInt32(2);
                streak = row.GetInt32(3);
            }
        }

        bool available = !previous.HasValue || previous.Value < today;
        if (available && claimed == MerurinCalendar.CycleLength)
        {
            cycle++;
            claimed = 0;
        }
        if (previous.HasValue && today.DayNumber - previous.Value.DayNumber > 1) streak = 0;
        var rewards = await MerurinCalendar.Read(db, tx, player, cycle, claimed, ct);
        if (available && claim != null)
        {
            var reward = rewards[claimed++];
            streak++;
            var grant = new MailReward(reward.Kind, reward.ItemId, reward.Quantity, reward.Name, reward.Icon, []);
            var source = "merurin-" + today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
            await InventoryStore.GrantRewards(db, tx, player, [grant], source, summon, ct);
            using var insert = Command("""
                INSERT INTO merurin_attendance_claim(player_id,realm_id,service_day,cycle_index,day_index,consecutive_days,reward_id,quantity)
                VALUES(@player,@realm,@day,@cycle,@index,@streak,@reward,@quantity)
                """);
            insert.Parameters.AddWithValue("@day", today.ToDateTime(TimeOnly.MinValue));
            insert.Parameters.AddWithValue("@cycle", cycle);
            insert.Parameters.AddWithValue("@index", claimed);
            insert.Parameters.AddWithValue("@streak", streak);
            insert.Parameters.AddWithValue("@reward", reward.ItemId);
            insert.Parameters.AddWithValue("@quantity", reward.Quantity);
            await insert.ExecuteNonQueryAsync(ct);
            await OperationAudit.Record(db, tx, "attendance.merurin.claim", "arena_player", player, "attendance_day", source, null, ct);
            available = false;
        }
        await tx.CommitAsync(ct);
        return new AttendancePage(today, cycle, claimed, streak, available, rewards);

        MySqlCommand Command(string sql)
        {
            var cmd = new MySqlCommand(sql, db, tx);
            cmd.Parameters.AddWithValue("@player", player);
            cmd.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
            return cmd;
        }
    }
}
