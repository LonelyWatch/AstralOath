using MySqlConnector;
using static AstralOath.Server.Social.SocialData;

namespace AstralOath.Server.Social;

internal sealed class PlayerPresence(string? connection, ILogger<PlayerPresence> logger)
{
    // 两处展示和好友推荐排序必须使用同一时间。尚无长连记录的旧玩家沿用最后一次进服时间。
    internal const string LastActive = "COALESCE(GREATEST(ps.last_seen_at,m.last_entered_at),ps.last_seen_at,m.last_entered_at,p.created_at)";
    internal const string Join = " LEFT JOIN player_presence ps ON ps.realm_id=@r AND ps.player_id=p.id ";

    // player 是已认证的 string 玩家 ID。返回 Task，连接已经断开时用独立短超时保存活动时间。
    internal async Task Record(string player)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            await using var db = await Open(connection, deadline.Token);
            using var q = Sql(db, null, """
                INSERT INTO player_presence(realm_id,player_id,last_seen_at)
                SELECT @r,id,UTC_TIMESTAMP(6) FROM arena_player WHERE id=@p
                ON DUPLICATE KEY UPDATE last_seen_at=GREATEST(last_seen_at,UTC_TIMESTAMP(6));
                """, ("@r", Realm), ("@p", player));
            await q.ExecuteNonQueryAsync(deadline.Token);
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            logger.LogWarning("Player presence update timed out.");
        }
        catch (MySqlException error)
        {
            logger.LogWarning("Player presence update returned database error {ErrorNumber}.", error.Number);
        }
    }
}
