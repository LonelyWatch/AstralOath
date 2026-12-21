using System.Text.Json;
using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.Mail;

internal sealed partial class MailStore
{
    private sealed record DailyItem(string Key, int Quantity, string Name, string Icon);
    private sealed record DailyLetter(string Title, string Body, int ExpiresInDays, DailyItem[] Rewards);
    private readonly Lazy<MailFrozen> dailyQuest = new(() => ReadDailyLetter(catalog));

    // A private system grant. Neither the public catalog nor the GM draft API can issue the buff.
    private static MailFrozen ReadDailyLetter(MailCatalog catalog)
    {
        using var input = typeof(MailStore).Assembly.GetManifestResourceStream("AstralOath.DailyQuest")
            ?? throw new InvalidDataException("Missing daily quest rewards.");
        var source = JsonSerializer.Deserialize<DailyLetter>(input, MailCatalog.Json);
        if (source?.Rewards is not { Length: 7 } || source.Rewards.Any(r => r == null ||
            r.Quantity is < 1 or > 1_000_000 || string.IsNullOrWhiteSpace(r.Icon) || string.IsNullOrWhiteSpace(r.Name)) ||
            source.Rewards.Select(r => r.Key).Distinct(StringComparer.Ordinal).Count() != source.Rewards.Length)
            throw new InvalidDataException("Invalid daily quest rewards.");
        var items = source.Rewards.Select(r => new MailReward(r.Key switch
        {
            "gold" or "friendship" or "silverTransmitStones" or "reputation" => "material",
            "bookmarks" or "skystones" => "currency",
            "dailyGoldBoost" when r.Quantity == 1 => "buff",
            _ => throw new InvalidDataException("Unsupported daily quest reward.")
        }, r.Key, r.Quantity, r.Name, r.Icon, [])).ToArray();
        var contents = string.Join("\n", items.Select(r => $"{r.Name} ×{r.Quantity}"));
        return catalog.Freeze(new MailDraft(SenderId: "courier", Title: source.Title,
            Body: source.Body + "\n" + contents, ExpiresInDays: source.ExpiresInDays)) with
        {
            TemplateId = "dailyQuest", Attachments = items, Rewards = MailCatalog.Merge(items)
        };
    }

    internal async Task DeliverDailyQuestOnEntry(MySqlConnection db, MySqlTransaction tx, string player, CancellationToken ct)
    {
        await Lock(db, tx, player, ct);
        var now = await Utc(db, tx, ct);
        await Expire(db, tx, player, now, ct);
        await DailyQuest(db, tx, player, now, ct);
    }

    // Called only from player entry and authenticated inbox activity, never by the delivery worker.
    // The owner and mailbox are already locked. A full mailbox keeps the frozen grant until space opens.
    private async Task DailyQuest(MySqlConnection db, MySqlTransaction tx, string player, DateTime now, CancellationToken ct)
    {
        var today = catalog.ServiceDay(clock?.GetUtcNow() ?? new DateTimeOffset(now));
        bool first;
        using (var check = OwnerSql(db, tx, player, """
            SELECT NOT EXISTS(SELECT 1 FROM daily_quest_mail WHERE realm_id=@realm AND player_id=@player AND service_day=@day),
                   EXISTS(SELECT 1 FROM daily_quest_mail WHERE realm_id=@realm AND player_id=@player AND delivery_id IS NULL)
            FROM player_realm_membership m JOIN entry_account a ON a.player_id=m.player_id
            WHERE m.realm_id=@realm AND m.player_id=@player AND m.registered AND a.arena_expires_at>UTC_TIMESTAMP(6)
            """, ("@day", today)))
        await using (var row = await check.ExecuteReaderAsync(ct))
        {
            if (!await row.ReadAsync(ct)) return;
            first = row.GetBoolean(0);
            if (!first && !row.GetBoolean(1)) return;
        }
        if (first)
        {
            await Execute(OwnerSql(db, tx, player, """
                INSERT INTO daily_quest_mail(realm_id,player_id,service_day,frozen)
                VALUES(@realm,@player,@day,@frozen)
                """, ("@day", today), ("@frozen", JsonSerializer.Serialize(dailyQuest.Value, MailCatalog.Json))), ct);
            await OperationAudit.Record(db, tx, "daily.quest.login", "arena_player", player, "service_day",
                today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), null, ct);
        }

        var pending = new List<(DateOnly Day, MailFrozen Letter)>();
        using (var query = OwnerSql(db, tx, player, """
            SELECT service_day,frozen FROM daily_quest_mail
            WHERE realm_id=@realm AND player_id=@player AND delivery_id IS NULL
            ORDER BY service_day LIMIT @slots
            """, ("@slots", await AvailableSlots(db, tx, player, ct))))
        await using (var row = await query.ExecuteReaderAsync(ct))
            while (await row.ReadAsync(ct))
                pending.Add((row.GetDateOnly(0), JsonSerializer.Deserialize<MailFrozen>(row.GetString(1), MailCatalog.Json)
                    ?? throw new InvalidDataException("Invalid frozen daily quest reward.")));

        foreach (var (day, letter) in pending)
        {
            string delivery = await DeliverSystem(db, tx, player, "daily.quest", letter, now, ct);
            await Execute(OwnerSql(db, tx, player, """
                UPDATE daily_quest_mail SET delivery_id=@delivery,frozen=NULL
                WHERE realm_id=@realm AND player_id=@player AND service_day=@day
                """, ("@day", day), ("@delivery", delivery)), ct);
        }
    }
}
