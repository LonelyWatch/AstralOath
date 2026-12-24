using System.Data;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using AstralOath.Server.Mail;
using AstralOath.Server.Summon;
using MySqlConnector;

namespace AstralOath.Server.Attendance;

internal sealed record RookieReward(int Day, string ItemId, int Quantity, int Rarity, string Name, string Icon,
    string Description, string KindLabel, int Owned, int RequiredRank, bool Claimed);
internal sealed record RookiePage(DateOnly ServiceDay, int Cycle, int Rank, int LoginDays, int ClaimedDays,
    int ConsecutiveDays, bool CanClaim, bool Completed, RookieReward[] Rewards, RookieReward[] StreakRewards);

internal sealed class RookieStore(IConfiguration config, SummonCatalog calendarClock, MailStore mail, TimeProvider clock)
{
    private const int Days = 14;
    private sealed record Login(DateOnly Date, int Streak);

    // string player 为当前玩家，AttendanceClaim? claim 为空时仅读日历，非空时提交对应服务日签到，CancellationToken ct 控制取消。
    // 返回 Task<RookiePage>，包含最新日历和发信状态。补发时按物品合并，拒绝超出背包或钱包可表示范围的配置。
    internal async Task<RookiePage> Visit(string player, AttendanceClaim? claim, CancellationToken ct)
    {
        string? connection = config.GetConnectionString("MySql");
        if (string.IsNullOrWhiteSpace(connection)) throw new EntryProblem(503, "database_unavailable");
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        if (claim != null) await InventoryStore.LockInventoryOwner(db, tx, player, ct);
        if (!await PlayerNicknameRegistry.InRealm(db, player, ct, tx)) throw new EntryProblem(403, "invalid_realm");
        var today = DateOnly.FromDateTime(calendarClock.LastReset(clock.GetUtcNow()).UtcDateTime);
        if (claim != null && claim.ServiceDay != today) throw new EntryProblem(409, "attendance_day_changed");

        var rules = await PlayerRank.Read(db, tx, ct);
        using var experience = Command("SELECT experience FROM player_rank_progress WHERE player_id=@player AND realm_id=@realm");
        int rank = rules.Level(Convert.ToInt64(await experience.ExecuteScalarAsync(ct)));
        var bag = await InventoryStore.GrowthBagFor(db, tx, player, ct);
        var items = bag.Items.ToDictionary(item => item.ItemId);
        var rewards = new List<RookieReward>(Days);
        var extras = new List<RookieReward>(2);
        var logins = new List<Login>(Days);
        // Sent days show their original grant, even after live edits. Unsent days use current config.
        using (var schedule = Command("""
            SELECT c.day_index, COALESCE(l.item_id,c.item_id), COALESCE(l.quantity,c.quantity),
                   COALESCE(l.required_rank,c.required_rank), l.service_day, l.consecutive_days, l.delivery_id,
                   i.kind_label, i.description
            FROM rookie_attendance_reward_config c
            LEFT JOIN rookie_attendance_login l ON l.player_id=@player AND l.realm_id=@realm AND l.day_index=c.day_index
            LEFT JOIN rookie_attendance_item_info i ON i.item_id=COALESCE(l.item_id,c.item_id)
            ORDER BY c.day_index, c.slot_index
            """))
        await using (var row = await schedule.ExecuteReaderAsync(ct))
        {
            while (await row.ReadAsync(ct))
            {
                int day = row.GetInt32(0);
                if (!items.TryGetValue(row.GetString(1), out var item) || day != 0 && day != rewards.Count + 1 ||
                    row.GetInt32(3) > rules.ExperienceAtRank.Length)
                    throw Invalid();
                if (!row.IsDBNull(4))
                {
                    if (day != logins.Count + 1) throw Invalid();
                    logins.Add(new(DateOnly.FromDateTime(row.GetDateTime(4)), row.GetInt32(5)));
                }
                string label = row.IsDBNull(7) ? item.TypeLabel : row.GetString(7);
                (day == 0 ? extras : rewards).Add(new RookieReward(day, item.ItemId, row.GetInt32(2), item.Rarity,
                    item.Name, item.Icon, row.IsDBNull(8) ? item.Description : row.GetString(8), label,
                    item.Quantity, row.GetInt32(3), !row.IsDBNull(6)));
            }
        }
        if (rewards.Count != Days || extras.Count != 2) throw Invalid();

        var previous = logins.LastOrDefault();
        bool newDay = logins.Count < Days && (previous == null || previous.Date < today);
        int streak = previous?.Streak ?? 0;
        if (newDay && previous != null && today.DayNumber - previous.Date.DayNumber > 1) streak = 0;
        if (claim != null && newDay)
        {
            logins.Add(new(today, ++streak));
            using var add = Command("""
                INSERT INTO rookie_attendance_login(player_id,realm_id,service_day,day_index,consecutive_days)
                VALUES(@player,@realm,@date,@day,@streak)
                """);
            add.Parameters.AddWithValue("@date", today.ToDateTime(TimeOnly.MinValue));
            add.Parameters.AddWithValue("@day", logins.Count);
            add.Parameters.AddWithValue("@streak", streak);
            await add.ExecuteNonQueryAsync(ct);
            await OperationAudit.Record(db, tx, "attendance.rookie.login", "arena_player", player, "attendance_day",
                today.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture), null, ct);
        }

        var due = rewards.Take(logins.Count).Where(r => !r.Claimed && rank >= r.RequiredRank).ToArray();
        if (claim != null && due.Length > 0)
        {
            // A catch-up letter puts choice boxes first, then other days in calendar order.
            // Bonuses follow all main rewards and use the streak recorded on each original day.
            int bonusDays = due.Count(r => logins[r.Day - 1].Streak >= 2);
            // 不同物品分别入账。先用长整型计算同一物品的累计数量，再写入邮件的整数数量字段。
            var ordered = due.OrderByDescending(r => items[r.ItemId].Action == "choice");
            var grants = ordered.Concat(bonusDays == 0 ? [] : extras).GroupBy(r => r.ItemId);
            var attachments = new List<MailReward>();
            var currencies = SummonStore.MailCurrencyKeys;
            foreach (var grant in grants)
            {
                long total = grant.Sum(r => (long)r.Quantity * (r.Day == 0 ? bonusDays : 1));
                if (total is < 1 or > 1_000_000_000) throw Invalid();
                var item = grant.First();
                attachments.Add(new MailReward(currencies.Contains(item.ItemId) ? "currency" : "material",
                    item.ItemId, (int)total, item.Name, item.Icon, []));
            }
            await tx.SaveAsync("rookie_delivery", ct);
            string delivery;
            try
            {
                delivery = await mail.DeliverRookieRewards(db, tx, player, attachments.ToArray(), ct);
            }
            catch (EntryProblem error) when (error.Code == "mailbox_full")
            {
                // Preserve the login. The exact same day can be sent once there is room.
                await tx.RollbackAsync("rookie_delivery", ct);
                await tx.CommitAsync(ct);
                throw;
            }
            foreach (var reward in due)
            {
                using var sent = Command("""
                    UPDATE rookie_attendance_login SET delivery_id=@delivery,item_id=@item,quantity=@quantity,required_rank=@rank
                    WHERE player_id=@player AND realm_id=@realm AND day_index=@day AND delivery_id IS NULL
                    """);
                sent.Parameters.AddWithValue("@delivery", delivery);
                sent.Parameters.AddWithValue("@day", reward.Day);
                sent.Parameters.AddWithValue("@item", reward.ItemId);
                sent.Parameters.AddWithValue("@quantity", reward.Quantity);
                sent.Parameters.AddWithValue("@rank", reward.RequiredRank);
                if (await sent.ExecuteNonQueryAsync(ct) != 1) throw Invalid();
                rewards[reward.Day - 1] = reward with { Claimed = true };
            }
            await OperationAudit.Record(db, tx, "attendance.rookie.send", "arena_player", player, "mail_delivery", delivery, null, ct);
        }

        await tx.CommitAsync(ct);
        int count = rewards.Count(r => r.Claimed);
        bool canClaim = claim == null && (newDay || due.Length != 0);
        var latest = logins.Count == 0 ? rewards[0] : rewards[logins.Count - 1];
        return new RookiePage(today, 1, rank, logins.Count, count, streak, canClaim, count == Days, rewards.ToArray(),
            extras.Select(r => r with { RequiredRank = latest.RequiredRank, Claimed = latest.Claimed && streak >= 2 }).ToArray());

        MySqlCommand Command(string sql)
        {
            var cmd = new MySqlCommand(sql, db, tx);
            cmd.Parameters.AddWithValue("@player", player);
            cmd.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
            return cmd;
        }
    }

    private static EntryProblem Invalid() => new(503, "attendance_config_invalid");
}
