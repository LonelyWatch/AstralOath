using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.Mail;

internal sealed record MailCampaignEdit(string Id, int Version, string Name, string Trigger, DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc, bool Enabled, MailDraft Draft, DateTimeOffset? RegisteredBeforeUtc = null,
    int? RegistrationDays = null, DateTimeOffset? RegistrationFromUtc = null);
internal sealed record MailCampaignView(string Id, int Version, string Name, string Trigger, DateTimeOffset? StartUtc,
    DateTimeOffset? EndUtc, bool Enabled, MailDraft Draft, DateTimeOffset? RegisteredBeforeUtc, MailFrozen Frozen,
    DateTimeOffset? NextRunUtc, DateTimeOffset UpdatedUtc, long EligibleCount, long DeliveredCount, long PendingCount,
    bool TriggerLocked, int? RegistrationDays, DateTimeOffset? RegistrationFromUtc);

internal sealed partial class MailStore
{
    private sealed record CampaignKey(string Id);
    private sealed record CampaignToggle(string Id, int Version, bool Enabled);
    private static readonly JsonSerializerOptions CampaignJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 8
    };
    private static readonly DateTimeOffset UnboundedRegistration = new(1000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    // 校验活动邮件及模板。string id 是活动编号，MailDraft draft 是运营草稿。返回 MailFrozen，含展开并合并的奖励。
    // 每日任务的两个专用材料只允许在原活动使用，普通活动沿用 GM 的可发物品和数量上限。
    private MailFrozen FreezeCampaign(string id, MailDraft draft)
    {
        if (draft == null || draft.Attachments is { Length: > 20 } || draft.Attachments?.Any(x => x == null) == true)
            throw new EntryProblem(400, "invalid_mail_spec");
        if (id != "dailyQuest" || draft.Attachments == null)
            return catalog.Freeze(draft);
        var special = dailyQuest.Value.Attachments.Where(x => x.Key is "friendship" or "silverTransmitStones")
            .ToDictionary(x => (x.Kind, x.Key));
        var ordinary = draft.Attachments.Where(x => !special.ContainsKey((x.Kind!, x.Key!))).ToArray();
        var contents = catalog.Freeze(draft with { Attachments = ordinary });
        var attachments = new List<MailReward>();
        var extras = new List<MailReward>();
        foreach (var item in draft.Attachments)
        {
            if (!special.TryGetValue((item.Kind!, item.Key!), out var extra))
                attachments.Add(contents.Attachments[attachments.Count - extras.Count]);
            else
            {
                if (item.Quantity is < 1 or > 1_000_000) throw new EntryProblem(400, "invalid_mail_spec");
                extras.Add(extra with { Quantity = item.Quantity });
                attachments.Add(extras[^1]);
            }
        }
        var rewards = MailCatalog.Merge(contents.Rewards.Concat(extras));
        if (rewards.Sum(x => (long)x.Quantity) > 10_000_000) throw new EntryProblem(400, "invalid_mail_spec");
        return contents with { TemplateId = "dailyQuest", Attachments = attachments.ToArray(), Rewards = rewards };
    }

    // 参数 db 为 MySqlConnection 连接，tx 为 MySqlTransaction 事务，id 为可选的 string 活动编号，ct 为取消令牌。
    // 返回 Task<MailCampaignView[]>，一次读取名单、冻结内容和统计数据，不向管理端公开收件人身份。
    private async Task<MailCampaignView[]> CampaignRows(MySqlConnection db, MySqlTransaction tx, string? id, CancellationToken ct)
    {
        using var command = Sql(db, tx, $"""
            SELECT c.id,c.version,c.name,c.trigger_kind,c.start_utc,c.end_utc,c.enabled,c.draft,c.registered_before_utc,
                   c.frozen,c.next_run_utc,c.updated_utc,
                   (SELECT COUNT(*) FROM player_realm_membership m JOIN entry_account a ON a.player_id=m.player_id
                    WHERE m.realm_id=c.realm_id AND m.registered=TRUE {RegistrationWindowSql}
                      AND (c.trigger_kind<>'registeredLogin' OR
                       (a.created_at>c.start_utc AND (c.registered_before_utc IS NULL OR a.created_at<c.registered_before_utc)))),
                   (SELECT COUNT(*) FROM mail_campaign_delivery d WHERE d.realm_id=c.realm_id AND d.campaign_id=c.id AND d.delivery_id IS NOT NULL),
                   (SELECT COUNT(*) FROM mail_campaign_delivery d WHERE d.realm_id=c.realm_id AND d.campaign_id=c.id AND d.delivery_id IS NULL),
                   c.registration_days,c.registration_from_utc
            FROM mail_campaign c WHERE c.realm_id=@realm AND (@id IS NULL OR c.id=@id)
            ORDER BY c.updated_utc DESC,c.id
            """, ("@realm", EntryEndpoints.RealmId), ("@id", id), ("@instant", clock?.GetUtcNow().UtcDateTime ?? DateTime.UtcNow));
        var rows = new List<MailCampaignView>();
        await using var row = await command.ExecuteReaderAsync(ct);
        while (await row.ReadAsync(ct))
        {
            // 参数 int index 为 DATETIME(6) 字段序号。返回 DateTimeOffset?，明确按 UTC 解释数据库无时区时间。
            DateTimeOffset? At(int index) => row.IsDBNull(index) ? null :
                new DateTimeOffset(DateTime.SpecifyKind(row.GetDateTime(index), DateTimeKind.Utc));

            var frozen = row.IsDBNull(9) ? dailyQuest.Value :
                JsonSerializer.Deserialize<MailFrozen>(row.GetString(9), MailCatalog.Json)!;
            var draft = row.IsDBNull(7)
                ? new MailDraft(null, frozen.LetterType, frozen.SenderId, frozen.Title, frozen.Body, frozen.ExpiresInDays,
                    frozen.Attachments.Select(x => new MailAttachmentInput(x.Kind, x.Key, x.Quantity)).ToArray())
                : JsonSerializer.Deserialize<MailDraft>(row.GetString(7), MailCatalog.Json)!;
            string key = row.GetString(0), trigger = row.GetString(3);
            var start = At(4);
            var next = At(10);
            long sent = row.GetInt64(13), pending = row.GetInt64(14);
            bool locked = key == "dailyQuest" || sent + pending > 0 ||
                (trigger is "once" or "daily" or "weekly" && next != start);
            rows.Add(new(key, row.GetInt32(1), row.GetString(2), trigger, start == UnboundedRegistration ? null : start,
                At(5), row.GetBoolean(6), draft, At(8), frozen, next, At(11)!.Value, row.GetInt64(12), sent, pending, locked,
                row.IsDBNull(15) ? null : row.GetInt32(15), At(16)));
        }
        return rows.ToArray();
    }

    // string action 仅允许列表、详情、预览、保存和开关操作，string json 为请求正文，string actor 为本机操作员身份，
    // CancellationToken ct 控制数据库超时与退出。返回 Task<object>，内容为列表对象或单个 MailCampaignView。
    internal async Task<object> Campaign(string action, string json, string actor, CancellationToken ct)
    {
        Operator(actor);
        MailCampaignEdit? edit = null;
        CampaignToggle? toggle = null;
        string? id;
        try
        {
            id = action switch
            {
                "list" => null,
                "detail" => JsonSerializer.Deserialize<CampaignKey>(json, CampaignJson)?.Id,
                "preview" or "save" => (edit = JsonSerializer.Deserialize<MailCampaignEdit>(json, CampaignJson))?.Id,
                "toggle" => (toggle = JsonSerializer.Deserialize<CampaignToggle>(json, CampaignJson))?.Id,
                _ => throw new EntryProblem(400, "invalid_mail_campaign")
            };
        }
        catch (JsonException) { throw new EntryProblem(400, "invalid_mail_campaign"); }
        if (action != "list" && id != "dailyQuest" &&
            (!Guid.TryParseExact(id, "N", out var uuid) || uuid == Guid.Empty || id != uuid.ToString("N")))
            throw new EntryProblem(400, "invalid_mail_campaign");

        await using var db = await Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        if (action is "save" or "toggle")
        {
            using var guard = Sql(db, tx, "SELECT version FROM mail_campaign WHERE realm_id=@realm AND id=@id FOR UPDATE",
                ("@realm", EntryEndpoints.RealmId), ("@id", id));
            await guard.ExecuteScalarAsync(ct);
        }
        var rows = await CampaignRows(db, tx, id, ct);
        if (action == "list") return new { items = rows };
        var old = rows.SingleOrDefault();
        if (action == "detail") return old ?? throw new EntryProblem(404, "mail_campaign_missing");
        if (toggle != null && old == null) throw new EntryProblem(404, "mail_campaign_missing");
        if ((edit?.Version ?? toggle!.Version) != (old?.Version ?? 0) || old == null && id == "dailyQuest")
            throw new EntryProblem(409, "mail_campaign_conflict");

        var now = await Utc(db, tx, ct);
        if (toggle != null)
        {
            if (old!.Enabled == toggle.Enabled) return old;
            if (toggle.Enabled) MailCatalog.RequireAvailable(old.Frozen);
            await Execute(Sql(db, tx, """
                UPDATE mail_campaign SET enabled=@enabled, version=version+1, updated_utc=@now
                WHERE realm_id=@realm AND id=@id
                """, ("@enabled", toggle.Enabled), ("@now", now), ("@realm", EntryEndpoints.RealmId), ("@id", id)), ct);
        }
        else
        {
            var input = edit!;
            bool registration = input.Trigger == "registeredLogin";
            var start = input.StartUtc?.ToUniversalTime();
            var end = input.EndUtc?.ToUniversalTime();
            var before = input.RegisteredBeforeUtc?.ToUniversalTime();
            var from = input.RegistrationFromUtc?.ToUniversalTime();
            if (input.Trigger is not ("registeredLogin" or "periodicLogin" or "once" or "daily" or "weekly") ||
                string.IsNullOrWhiteSpace(input.Name) || input.Name.Length > 60 || input.Name.Any(char.IsControl) ||
                !registration && before != null || start == null && (!registration || before == null) ||
                (input.RegistrationDays != null && (input.Trigger != "periodicLogin" || input.RegistrationDays <= 0)) ||
                (from != null && input.RegistrationDays == null) || from >= end || start >= end || start >= before ||
                new[] { start, end, before, from }.Any(x => x.HasValue && (x <= UnboundedRegistration || x.Value.Year > 9998 || x.Value.Ticks % 10 != 0)))
                throw new EntryProblem(400, "invalid_mail_campaign");
            bool scheduleChanged = old == null || old.Trigger != input.Trigger || old.StartUtc != start ||
                old.RegisteredBeforeUtc != before || old.RegistrationDays != input.RegistrationDays || old.RegistrationFromUtc != from;
            if (scheduleChanged && old?.TriggerLocked == true) throw new EntryProblem(409, "mail_campaign_locked");
            var next = scheduleChanged ? (input.Trigger is "once" or "daily" or "weekly" ? start : null) : old!.NextRunUtc;
            var mail = FreezeCampaign(id!, input.Draft);
            if (action == "preview")
            {
                using var eligible = Sql(db, tx, $"""
                    SELECT COUNT(*) FROM player_realm_membership m JOIN entry_account a ON a.player_id=m.player_id
                    CROSS JOIN (SELECT @days AS registration_days,@from AS registration_from_utc,
                                       CAST(@start AS DATETIME(6)) AS start_utc) c
                    WHERE m.realm_id=@realm AND m.registered=TRUE
                      {RegistrationWindowSql}
                      AND (@after IS NULL OR a.created_at>@after) AND (@before IS NULL OR a.created_at<@before)
                    """, ("@realm", EntryEndpoints.RealmId), ("@after", registration ? start?.UtcDateTime : null),
                    ("@before", before?.UtcDateTime), ("@days", input.RegistrationDays), ("@from", from?.UtcDateTime),
                    ("@start", start?.UtcDateTime), ("@instant", clock?.GetUtcNow().UtcDateTime ?? now));
                long count = Convert.ToInt64(await eligible.ExecuteScalarAsync(ct));
                return new MailCampaignView(id!, input.Version, input.Name.Trim(), input.Trigger, start, end, input.Enabled,
                    input.Draft, before, mail, next, new DateTimeOffset(now), count,
                    old?.DeliveredCount ?? 0, old?.PendingCount ?? 0, old?.TriggerLocked ?? false, input.RegistrationDays, from);
            }
            try
            {
                await Execute(Sql(db, tx, old == null ? """
                    INSERT INTO mail_campaign (id,realm_id,name,version,enabled,trigger_kind,start_utc,end_utc,
                        registered_before_utc,next_run_utc,draft,frozen,updated_utc,registration_days,registration_from_utc)
                    VALUES (@id,@realm,@name,1,@enabled,@trigger,@start,@end,@before,@next,@draft,@frozen,@now,@days,@from)
                    """ : """
                    UPDATE mail_campaign SET name=@name,version=version+1,enabled=@enabled,trigger_kind=@trigger,
                        start_utc=@start,end_utc=@end,registered_before_utc=@before,next_run_utc=@next,
                        registration_days=@days,registration_from_utc=@from,
                        draft=@draft,frozen=@frozen,updated_utc=@now WHERE id=@id AND realm_id=@realm
                    """, ("@id", id), ("@realm", EntryEndpoints.RealmId), ("@name", input.Name.Trim()),
                    ("@enabled", input.Enabled), ("@trigger", input.Trigger), ("@start", (start ?? UnboundedRegistration).UtcDateTime),
                    ("@end", end?.UtcDateTime), ("@before", before?.UtcDateTime), ("@next", next?.UtcDateTime),
                    ("@days", input.RegistrationDays), ("@from", from?.UtcDateTime),
                    ("@draft", JsonSerializer.Serialize(input.Draft, MailCatalog.Json)),
                    ("@frozen", JsonSerializer.Serialize(mail, MailCatalog.Json)), ("@now", now)), ct);
            }
            catch (MySqlException error) when (error.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                throw new EntryProblem(409, "mail_campaign_conflict");
            }
        }
        string operation = toggle != null ? (toggle.Enabled ? "enabled" : "disabled") : old == null ? "created" : "edited";
        await OperationAudit.Record(db, tx, "mail.campaign." + operation, "mail_operator", actor, "mail_campaign", id!, null, ct);
        var result = (await CampaignRows(db, tx, id, ct)).Single();
        await tx.CommitAsync(ct);
        return result;
    }
}
