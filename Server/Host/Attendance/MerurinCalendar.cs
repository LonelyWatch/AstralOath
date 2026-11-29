using System.Text.Json.Serialization;
using AstralOath.Server.Entry;
using AstralOath.Server.Summon;
using MySqlConnector;

namespace AstralOath.Server.Attendance;

internal sealed record AttendanceReward(int Day, string ItemId, int Quantity, int Rarity, string Name, string Icon, string Description,
    [property: JsonIgnore] string Kind);
internal sealed record AttendancePage(DateOnly ServiceDay, int Cycle, int ClaimedDays, int ConsecutiveDays,
    bool CanClaim, AttendanceReward[] Rewards);
internal sealed record AttendanceClaim(DateOnly ServiceDay);

internal static class MerurinCalendar
{
    internal const int CycleLength = 28;

    internal static async Task<AttendanceReward[]> Read(MySqlConnection db, MySqlTransaction tx,
        string player, int cycle, int claimed, CancellationToken ct)
    {
        // Past cells display the actual ledger grant. Unclaimed cells use the current schedule.
        using var query = new MySqlCommand("""
            SELECT d.day_index, i.item_id, COALESCE(c.quantity,d.quantity), i.rarity, i.display_name,
                   i.icon, i.description, i.kind, configured.item_id, configured.kind
            FROM merurin_attendance_reward_config d
            JOIN merurin_attendance_item_config configured ON configured.item_id=d.item_id
            LEFT JOIN merurin_attendance_claim c
              ON c.player_id=@player AND c.realm_id=@realm AND c.cycle_index=@cycle
             AND c.day_index=d.day_index AND d.day_index<=@claimed
            JOIN merurin_attendance_item_config i ON i.item_id=COALESCE(c.reward_id,d.item_id)
            ORDER BY d.day_index
            """, db, tx);
        query.Parameters.AddWithValue("@player", player);
        query.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        query.Parameters.AddWithValue("@cycle", cycle);
        query.Parameters.AddWithValue("@claimed", claimed);
        await using var row = await query.ExecuteReaderAsync(ct);
        var rewards = new List<AttendanceReward>(CycleLength);
        var currencies = SummonStore.MailCurrencyKeys;
        while (await row.ReadAsync(ct))
        {
            int day = row.GetInt32(0);
            if (day != rewards.Count + 1 || (row.GetString(9) == "currency" && !currencies.Contains(row.GetString(8))))
                throw new EntryProblem(503, "attendance_config_invalid");
            rewards.Add(new AttendanceReward(day, row.GetString(1), row.GetInt32(2), row.GetInt32(3),
                row.GetString(4), row.GetString(5), row.GetString(6), row.GetString(7)));
        }
        if (rewards.Count != CycleLength) throw new EntryProblem(503, "attendance_config_invalid");
        return rewards.ToArray();
    }
}
