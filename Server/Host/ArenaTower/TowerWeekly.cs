using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using MySqlConnector;

namespace AstralOath.Server.ArenaTower;

internal sealed class TowerWeekly(IConfiguration configuration, TowerCatalog tower, MailStore mail,
    TimeProvider clock, ILogger<TowerWeekly> log) : BackgroundService
{
    private sealed record Letter(DateTimeOffset FirstSettlement, string Title, string Body, int ExpiresInDays);
    private readonly Letter letter = Load();

    private static Letter Load()
    {
        using var input = typeof(TowerWeekly).Assembly.GetManifestResourceStream("AstralOath.TowerWeeklyMail")
            ?? throw new InvalidDataException("Missing tower weekly mail.");
        var result = JsonSerializer.Deserialize<Letter>(input, MailCatalog.Json);
        if (result == null || result.FirstSettlement.Offset != TimeSpan.FromHours(8) ||
            result.FirstSettlement.DayOfWeek != DayOfWeek.Monday ||
            result.FirstSettlement.TimeOfDay != TimeSpan.FromHours(3) ||
            string.IsNullOrWhiteSpace(result.Title) || string.IsNullOrWhiteSpace(result.Body) ||
            result.ExpiresInDays is < 1 or > 90)
            throw new InvalidDataException("Invalid tower weekly mail.");
        return result;
    }

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("MySql"))) return;
        while (!stop.IsCancellationRequested)
        {
            TimeSpan delay;
            try
            {
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stop);
                deadline.CancelAfter(TimeSpan.FromMinutes(2));
                var next = await Settle(letter.FirstSettlement, clock.GetUtcNow(), deadline.Token);
                delay = next - clock.GetUtcNow();
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception error) when (error is MySqlException or OperationCanceledException)
            {
                log.LogWarning("Tower weekly settlement interrupted ({Error}), retrying.", error is MySqlException db ? db.Number : 0);
                delay = TimeSpan.FromMinutes(1);
            }
            if (delay > TimeSpan.Zero)
                await Task.Delay(delay > TimeSpan.FromDays(7) ? TimeSpan.FromDays(7) : delay, clock, stop);
        }
    }

    // Every week is one transaction. The lowest tier always has a batch, even for an empty realm.
    // Walking backward stops at the last committed week; startup normally needs a single PK lookup.
    internal async Task<DateTimeOffset> Settle(DateTimeOffset first, DateTimeOffset now, CancellationToken ct)
    {
        if (now < first) return first;
        var last = first.AddDays((now - first).Days / 7 * 7);
        await using var db = new MySqlConnection(configuration.GetConnectionString("MySql"));
        await db.OpenAsync(ct);
        var day = last;
        while (day >= first && !await Published(day)) day = day.AddDays(-7);
        for (day = day.AddDays(7); day <= last; day = day.AddDays(7))
        {
            try { await Publish(db, day, ct); }
            catch (MySqlException e) when (e.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
            {
                if (!await Published(day)) throw;
            }
        }
        return last.AddDays(7);

        async Task<bool> Published(DateTimeOffset date)
        {
            using var cmd = new MySqlCommand("SELECT 1 FROM mail_batch WHERE batch_id=@id", db);
            cmd.Parameters.AddWithValue("@id", BatchId(date, tower.Ranks[0]));
            return await cmd.ExecuteScalarAsync(ct) != null;
        }
    }

    internal static string BatchId(DateTimeOffset cutoff, TowerRank rank)
    {
        string identity = FormattableString.Invariant($"arena.weekly/{EntryEndpoints.RealmId}/{cutoff.UtcTicks}/{rank.ClaimKey}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identity)).AsSpan(0, 16));
    }

    private async Task Publish(MySqlConnection db, DateTimeOffset cutoff, CancellationToken ct)
    {
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var groups = new Dictionary<TowerRank, List<string>> { [tower.Ranks[0]] = [] };
        using (var query = new MySqlCommand("""
            SELECT m.player_id, COUNT(c.stage) FROM player_realm_membership m
            LEFT JOIN arena_tower_clear c ON c.player_id=m.player_id AND c.realm_id=m.realm_id AND c.cleared_at<@end
            WHERE m.realm_id=@realm AND m.registered AND m.first_entered_at<@end
            GROUP BY m.player_id
            """, db, tx))
        {
            query.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
            query.Parameters.AddWithValue("@end", cutoff.UtcDateTime);
            await using var rows = await query.ExecuteReaderAsync(ct);
            while (await rows.ReadAsync(ct))
            {
                var rank = tower.RankAt(rows.GetInt32(1) * TowerCatalog.ScorePerClear);
                if (!groups.TryGetValue(rank, out var recipients)) groups[rank] = recipients = [];
                recipients.Add(rows.GetString(0));
            }
        }
        string body = string.Format(CultureInfo.InvariantCulture, letter.Body, cutoff.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        foreach (var (rank, players) in groups)
        {
            var draft = new MailDraft(SenderId: "courier", Title: letter.Title, Body: body, ExpiresInDays: letter.ExpiresInDays,
                Attachments: [new("currency", "skystones", rank.WeeklySkystones), new("currency", "mysticMedals", rank.WeeklyMedals)]);
            await mail.QueueSystem(db, tx, BatchId(cutoff, rank), "arena.weekly", "towerWeekly", draft, players.ToArray(), ct);
        }
        await tx.CommitAsync(ct);
    }
}
