using System.Data;
using System.Globalization;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.Mail;

internal sealed partial class MailStore
{
    // 实际投递、后台列表和预览共用同一资格条件。以活动起点的时分秒为日界，
    // 同时平移注册与当前时间后比较日历日，注册日计第 1 天，未登录的服务日也占用天数。
    private const string RegistrationWindowSql = """
        AND (c.registration_days IS NULL OR
             (a.created_at<=@instant AND (c.registration_from_utc IS NULL OR a.created_at>=c.registration_from_utc)
              AND DATEDIFF(SUBTIME(CAST(@instant AS DATETIME(6)),TIME(c.start_utc)),
                           SUBTIME(a.created_at,TIME(c.start_utc)))<c.registration_days))
        """;

    /// <summary>参数 db、tx 为选服连接及事务，player 为玩家 ID，ct 为取消令牌。返回 Task，进服提交前记录登录资格并投递。</summary>
    internal async Task DeliverOnEntry(MySqlConnection db, MySqlTransaction tx, string player, CancellationToken ct)
    {
        await Lock(db, tx, player, ct);
        var now = await Utc(db, tx, ct);
        await Expire(db, tx, player, now, ct);
        await ApplyLoginCampaigns(db, tx, player, now, true, ct);
    }

    /// <summary>
    /// 参数 db、tx 为已锁定玩家和邮箱的连接及事务，player 为玩家 ID，now 是数据库 UTC 时间，
    /// entering 表示本次是否选服进入，ct 为取消令牌。返回 Task，锁定本次登录或在线日界符合条件的邮件。
    /// </summary>
    private async Task ApplyLoginCampaigns(MySqlConnection db, MySqlTransaction tx, string player, DateTime now,
        bool entering, CancellationToken ct)
    {
        var instant = clock?.GetUtcNow().UtcDateTime ?? now;
        var grants = new List<(string Id, int Version, string Period, string Frozen)>();
        // 仅查询未登记周期。按起点时间划分完整的 24 小时，默认每日任务以 UTC 19 时为界。
        using (var q = OwnerSql(db, tx, player, $"""
            SELECT c.id,c.version,c.period_key,c.frozen
            FROM (
                SELECT id,version,frozen,
                       CASE WHEN trigger_kind='registeredLogin' THEN 'once'
                            ELSE DATE_FORMAT(TIMESTAMPADD(DAY,TIMESTAMPDIFF(DAY,start_utc,@instant),start_utc),'%Y-%m-%d')
                       END AS period_key
                FROM mail_campaign c
                JOIN player_realm_membership m ON m.realm_id=c.realm_id AND m.player_id=@player AND m.registered
                JOIN entry_account a ON a.player_id=m.player_id AND a.arena_expires_at>UTC_TIMESTAMP(6)
                WHERE c.realm_id=@realm AND c.enabled=1 AND c.start_utc<=@instant
                  AND (c.end_utc IS NULL OR @instant<c.end_utc)
                  {RegistrationWindowSql}
                  AND (c.trigger_kind='periodicLogin' OR
                       (@entering AND c.trigger_kind='registeredLogin' AND a.created_at>c.start_utc
                        AND (c.registered_before_utc IS NULL OR a.created_at<c.registered_before_utc)))
            ) c
            WHERE NOT EXISTS (SELECT 1 FROM mail_campaign_delivery d WHERE d.campaign_id=c.id AND d.realm_id=@realm
                              AND d.player_id=@player AND d.period_key=c.period_key)
              AND (c.id<>'dailyQuest' OR NOT EXISTS (SELECT 1 FROM daily_quest_mail old_day WHERE old_day.realm_id=@realm
                   AND old_day.player_id=@player AND old_day.service_day=c.period_key))
            ORDER BY c.id
            """, ("@instant", instant), ("@entering", entering)))
        await using (var row = await q.ExecuteReaderAsync(ct))
            while (await row.ReadAsync(ct))
                grants.Add((row.GetString(0), row.GetInt32(1), row.GetString(2), row.IsDBNull(3)
                    ? JsonSerializer.Serialize(dailyQuest.Value, MailCatalog.Json) : row.GetString(3)));

        foreach (var grant in grants)
        {
            await Execute(OwnerSql(db, tx, player, """
                INSERT INTO mail_campaign_delivery(campaign_id,realm_id,player_id,period_key,version,frozen,queued_utc)
                VALUES(@id,@realm,@player,@period,@version,@frozen,@now)
                """, ("@id", grant.Id), ("@period", grant.Period), ("@version", grant.Version),
                ("@frozen", grant.Frozen), ("@now", now)), ct);
            if (grant.Id != "dailyQuest") continue;
            // 保留既有服务日账本，旧版查询、历史审计和迁移重试仍能识别同一份奖励。
            await Execute(OwnerSql(db, tx, player, """
                INSERT INTO daily_quest_mail(realm_id,player_id,service_day,frozen) VALUES(@realm,@player,@day,@frozen)
                """, ("@day", grant.Period), ("@frozen", grant.Frozen)), ct);
            await OperationAudit.Record(db, tx, "daily.quest.login", "arena_player", player,
                "service_day", grant.Period, null, ct);
        }
        await DeliverCampaignLetters(db, tx, player, now, ct);
        await DeliverGoldPart(db, tx, player, now, catalog, ct);
    }

    /// <summary>
    /// 参数 db、tx 为玩家及邮箱锁所在的连接和事务，player 为收件人，now 是实际 UTC 投递时间，ct 为取消令牌。
    /// 返回 Task。按已有空位补寄，满箱时保留快照，实际发送后才开始计算有效期。
    /// </summary>
    private static async Task DeliverCampaignLetters(MySqlConnection db, MySqlTransaction tx, string player,
        DateTime now, CancellationToken ct)
    {
        var pending = new List<(string Id, string Period, MailFrozen Letter)>();
        using (var q = OwnerSql(db, tx, player, """
            SELECT campaign_id,period_key,frozen FROM mail_campaign_delivery
            WHERE realm_id=@realm AND player_id=@player AND delivery_id IS NULL
            ORDER BY queued_utc,campaign_id,period_key LIMIT 100
            """))
        await using (var row = await q.ExecuteReaderAsync(ct))
            while (await row.ReadAsync(ct))
                pending.Add((row.GetString(0), row.GetString(1), JsonSerializer.Deserialize<MailFrozen>(row.GetString(2), MailCatalog.Json)
                    ?? throw new InvalidDataException("Invalid frozen mail campaign.")));
        if (pending.Count == 0) return;
        int slots = await AvailableSlots(db, tx, player, ct);
        foreach (var (id, period, letter) in pending.Take(slots))
        {
            var delivery = await DeliverSystem(db, tx, player, id == "dailyQuest" ? "daily.quest" : "campaign." + id, letter, now, ct);
            await Execute(OwnerSql(db, tx, player, """
                UPDATE mail_campaign_delivery SET delivery_id=@delivery,delivered_utc=@now,frozen=NULL
                WHERE realm_id=@realm AND campaign_id=@id AND player_id=@player AND period_key=@period
                """, ("@id", id), ("@period", period), ("@delivery", delivery), ("@now", now)), ct);
            if (id == "dailyQuest")
                await Execute(OwnerSql(db, tx, player, """
                    UPDATE daily_quest_mail SET delivery_id=@delivery,frozen=NULL
                    WHERE realm_id=@realm AND player_id=@player AND service_day=@day
                    """, ("@day", period), ("@delivery", delivery)), ct);
        }
    }

    /// <summary>参数 ct 为后台停止令牌。返回 Task，每次处理至多 20 个到期周期和 50 个可投递邮箱，遗漏周期沿数据库游标继续。</summary>
    private async Task ProcessCampaigns(CancellationToken ct)
    {
        var players = new List<string>();
        await using (var db = await Open(ct))
        {
            for (int index = 0; index < 20; index++)
            {
                await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
                var now = clock?.GetUtcNow().UtcDateTime ?? await Utc(db, tx, ct);
                string id, kind;
                DateTime due;
                using (var query = Sql(db, tx, """
                    SELECT id,trigger_kind,next_run_utc FROM mail_campaign
                    WHERE realm_id=@realm AND enabled=1 AND next_run_utc<=@now AND trigger_kind IN ('once','daily','weekly')
                      AND (end_utc IS NULL OR @now<end_utc)
                    ORDER BY next_run_utc,id LIMIT 1 FOR UPDATE SKIP LOCKED
                    """, ("@realm", EntryEndpoints.RealmId), ("@now", now)))
                await using (var row = await query.ExecuteReaderAsync(ct))
                {
                    if (!await row.ReadAsync(ct)) break;
                    id = row.GetString(0);
                    kind = row.GetString(1);
                    due = row.GetDateTime(2);
                }
                // 依据原计划时刻冻结当时已经正式入服的人；停服期间新注册的玩家不能拿到此前的期次。
                string period = kind == "once" ? "once" : due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                await Execute(Sql(db, tx, """
                    INSERT INTO mail_campaign_delivery(campaign_id,realm_id,player_id,period_key,version,frozen,queued_utc)
                    SELECT c.id,c.realm_id,m.player_id,@period,c.version,c.frozen,@due FROM mail_campaign c
                    JOIN player_realm_membership m ON m.realm_id=c.realm_id AND m.registered AND m.first_entered_at<=@due
                    JOIN entry_account a ON a.player_id=m.player_id AND a.created_at<=@due
                    WHERE c.id=@id AND c.realm_id=@realm
                    ON DUPLICATE KEY UPDATE version=mail_campaign_delivery.version
                    """, ("@period", period), ("@due", due), ("@id", id), ("@realm", EntryEndpoints.RealmId)), ct);
                DateTime? next = kind == "once" ? null : due.AddDays(kind == "weekly" ? 7 : 1);
                await Execute(Sql(db, tx, """
                    UPDATE mail_campaign SET next_run_utc=@next WHERE id=@id AND realm_id=@realm
                    """, ("@next", next), ("@id", id), ("@realm", EntryEndpoints.RealmId)), ct);
                await tx.CommitAsync(ct);
            }
            using var queryPending = Sql(db, null, """
                SELECT t.player_id FROM mail_campaign_delivery t
                WHERE t.realm_id=@realm AND t.delivery_id IS NULL
                  AND (SELECT COUNT(*) FROM mail_delivery d WHERE d.realm_id=t.realm_id AND d.player_id=t.player_id
                       AND d.outcome='active' AND d.expires_at>UTC_TIMESTAMP(6))<100
                GROUP BY t.player_id ORDER BY MIN(t.queued_utc), t.player_id LIMIT 50
                """, ("@realm", EntryEndpoints.RealmId));
            await using var reader = await queryPending.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct)) players.Add(reader.GetString(0));
        }
        foreach (var player in players)
        {
            try
            {
                await Transaction(player, async (db, tx, now) =>
                {
                    await DeliverCampaignLetters(db, tx, player, now, ct);
                    return true;
                }, ct);
            }
            catch (EntryProblem problem) when (problem.Status == 401)
            {
                // 扫描后注销的账号会级联清理待发记录。
            }
        }
    }
}
