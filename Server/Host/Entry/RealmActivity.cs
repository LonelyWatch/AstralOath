using MySqlConnector;

namespace AstralOath.Server.Entry;

internal static class RealmActivity
{
    // MySqlConnection db 为当前连接，MySqlTransaction? tx 为选服、邮箱事务或聊天连接的空事务。
    // string player 为已验证的玩家编号，CancellationToken ct 负责取消。返回 Task<DateTime>，同步同一查询中的数据库 UTC 时间。
    internal static async Task<DateTime> Record(MySqlConnection db, MySqlTransaction? tx, string player, CancellationToken ct)
    {
        // 心跳复用邮箱原有的读时钟查询。先按主键找今天的记录，只有缺失才验证账号、会话期限及区服归属。
        using var check = new MySqlCommand("""
            SELECT UTC_TIMESTAMP(6),
                NOT EXISTS (SELECT 1 FROM player_daily_activity
                    WHERE realm_id=@realm AND active_day=DATE(UTC_TIMESTAMP(6) + INTERVAL 8 HOUR) AND player_id=@player)
                AND EXISTS (SELECT 1 FROM entry_account a JOIN player_realm_membership m ON m.player_id=a.player_id
                    WHERE a.player_id=@player AND m.realm_id=@realm AND m.registered AND a.arena_expires_at>UTC_TIMESTAMP(6));
            """,db,tx);
        check.Parameters.AddWithValue("@realm",EntryEndpoints.RealmId);
        check.Parameters.AddWithValue("@player",player);
        DateTime now;
        await using (var row = await check.ExecuteReaderAsync(ct))
        {
            await row.ReadAsync(ct);
            now = DateTime.SpecifyKind(row.GetDateTime(0),DateTimeKind.Utc);
            if (!row.GetBoolean(1)) return now;
        }
        // 并发重连可能同时查到空值。使用查询当时的日期，跨零点落库也不会算错天。
        using var add = new MySqlCommand("""
            INSERT INTO player_daily_activity(realm_id,active_day,player_id) VALUES (@realm,@day,@player)
            ON DUPLICATE KEY UPDATE active_day=active_day;
            """,db,tx);
        add.Parameters.AddWithValue("@realm",EntryEndpoints.RealmId);
        add.Parameters.AddWithValue("@day",now.AddHours(8).Date);
        add.Parameters.AddWithValue("@player",player);
        await add.ExecuteNonQueryAsync(ct);
        return now;
    }
}
