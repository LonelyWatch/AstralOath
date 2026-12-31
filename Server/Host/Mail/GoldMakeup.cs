using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using MySqlConnector;

namespace AstralOath.Server.Mail;

internal sealed partial class MailStore
{
    internal sealed record GoldReport(string Mode, string RealmId, ulong FirstDoubleRevision, int Players,
        long Battles, long Sweeps, long SweepRuns, string TotalGold, string RemainingGold, string IssuedGold,
        int IssuedPlayers, string PreviewHash);
    private sealed record GoldHistory(string Player, long Battles, long Sweeps, long SweepRuns, decimal Total, bool Issued);

    // 只使用与背包入账同一事务保存的服务器回执。一次扫荡回执已包含全部场次和当时的加成。
    // 以 105 冻结的关卡 ID、首个双倍版本为准，跳过开服后才结算并已补齐的跨版本旧局。
    private const string ReadGoldHistory = """
        WITH credited AS (
            SELECT b.player_id, 1 AS battle, 0 AS sweep, 0 AS runs, r.qty
            FROM dungeon_battle b
            JOIN dungeon_gold_rollout p ON p.realm_id=b.realm_id
            JOIN JSON_TABLE(b.reward_receipt, '$.materials[*]' COLUMNS(
                item VARCHAR(80) PATH '$.id', qty DECIMAL(28,0) PATH '$.quantity' ERROR ON ERROR)) r
            WHERE b.realm_id=@realm AND b.config_revision<p.first_double_revision
              AND b.outcome=1 AND b.abandoned=0 AND b.reward_receipt IS NOT NULL
              AND COALESCE(b.reward_receipt->>'$.goldAdjusted','false')='false'
              AND JSON_CONTAINS(p.stage_ids,JSON_QUOTE(b.stage_id))
              AND CAST(r.item AS BINARY)='gold' AND r.qty>0
            UNION ALL
            SELECT s.player_id, 0, 1, CAST(s.receipt->>'$.count' AS UNSIGNED), r.qty
            FROM dungeon_sweep s
            JOIN dungeon_gold_rollout p ON p.realm_id=s.realm_id
            JOIN JSON_TABLE(s.receipt, '$.rewards.materials[*]' COLUMNS(
                item VARCHAR(80) PATH '$.id', qty DECIMAL(28,0) PATH '$.quantity' ERROR ON ERROR)) r
            WHERE s.realm_id=@realm
              AND CAST(s.receipt->>'$.revision' AS UNSIGNED) BETWEEN 1 AND p.first_double_revision-1
              AND JSON_CONTAINS(p.stage_ids, s.receipt->'$.stageId')
              AND CAST(r.item AS BINARY)='gold' AND r.qty>0
        )
        SELECT c.player_id, SUM(c.battle), SUM(c.sweep), SUM(c.runs), SUM(c.qty), m.total_gold
        FROM credited c
        LEFT JOIN dungeon_gold_makeup m ON m.realm_id=@realm AND m.player_id=c.player_id
        GROUP BY c.player_id, m.total_gold ORDER BY c.player_id
        """;

    // amount 为精确整数金额，返回 string，规避脚本和 JSON 消费者以浮点或 32 位整数读取大额汇总。
    private static string Amount(decimal amount) => amount.ToString("0", CultureInfo.InvariantCulture);

    // expected 为执行时传入的预览摘要，null 表示只读。actor 为本机操作员，ct 控制取消。
    // 返回 Task<GoldReport>。预览不建邮箱，每个玩家分别提交，已提交的档案不会因重跑而再发。
    internal async Task<GoldReport> GoldMakeup(string? expected, string actor, CancellationToken ct)
    {
        Operator(actor);
        const string realm = EntryEndpoints.RealmId;
        ulong first;
        var entries = new List<GoldHistory>();
        await using (var db = await Open(ct))
        {
            using var gate = Sql(db, null, """
                SELECT r.first_double_revision FROM dungeon_gold_rollout r JOIN dungeon_config c USING(realm_id)
                WHERE r.realm_id=@realm AND r.first_double_revision BETWEEN 1 AND c.revision
                """, ("@realm", realm));
            first = Convert.ToUInt64(await gate.ExecuteScalarAsync(ct));
            if (first == 0) throw new EntryProblem(409, "gold_makeup_unavailable");
            using var query = Sql(db, null, ReadGoldHistory, ("@realm", realm));
            query.CommandTimeout = 600;
            await using var row = await query.ExecuteReaderAsync(ct);
            while (await row.ReadAsync(ct))
            {
                decimal total = row.GetDecimal(4);
                if (total <= 0 || (!row.IsDBNull(5) && row.GetDecimal(5) != total))
                    throw new EntryProblem(409, "gold_makeup_inconsistent");
                entries.Add(new(row.GetString(0), (long)row.GetDecimal(1), (long)row.GetDecimal(2),
                    (long)row.GetDecimal(3), total, !row.IsDBNull(5)));
            }
        }
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        digest.AppendData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"gold-makeup-v1/{realm}/{first}\n")));
        foreach (var e in entries)
            digest.AppendData(Encoding.UTF8.GetBytes(FormattableString.Invariant(
                $"{e.Player}/{e.Battles}/{e.Sweeps}/{e.SweepRuns}/{e.Total:0}/{e.Issued}\n")));
        string hash = Convert.ToHexStringLower(digest.GetHashAndReset());
        decimal totalGold = entries.Sum(e => e.Total);
        decimal remaining = entries.Where(e => !e.Issued).Sum(e => e.Total);
        decimal issued = 0;
        int count = 0;
        if (expected != null)
        {
            if (!string.Equals(hash, expected, StringComparison.Ordinal))
                throw new EntryProblem(409, "gold_makeup_changed");
            foreach (var entry in entries.Where(e => !e.Issued))
            {
                ct.ThrowIfCancellationRequested();
                bool added = await RegisterGold(entry, actor, ct);
                if (added) { issued += entry.Total; count++; }
                remaining -= entry.Total;
            }
        }
        return new(expected == null ? "preview" : "apply", realm, first, entries.Count,
            entries.Sum(e => e.Battles), entries.Sum(e => e.Sweeps), entries.Sum(e => e.SweepRuns),
            Amount(totalGold), Amount(remaining), Amount(issued), count, hash);
    }

    // entry 为已复核回执，actor 为本机操作员，ct 控制取消。返回 Task<bool>，仅首次登记返回 true。
    private Task<bool> RegisterGold(GoldHistory entry, string actor, CancellationToken ct) =>
        Transaction(entry.Player, async (db, tx, now) =>
        {
            using var prior = OwnerSql(db, tx, entry.Player, """
                SELECT total_gold FROM dungeon_gold_makeup WHERE realm_id=@realm AND player_id=@player FOR UPDATE
                """);
            if (await prior.ExecuteScalarAsync(ct) is { } previous)
            {
                if (Convert.ToDecimal(previous) != entry.Total) throw new EntryProblem(409, "gold_makeup_inconsistent");
                return false;
            }
            await Execute(OwnerSql(db, tx, entry.Player, """
                INSERT INTO dungeon_gold_makeup(realm_id,player_id,total_gold,unclaimed_gold,battles,sweeps,sweep_runs,created_at)
                VALUES(@realm,@player,@amount,@amount,@wins,@sweeps,@runs,@now)
                """, ("@amount", entry.Total), ("@wins", entry.Battles), ("@sweeps", entry.Sweeps),
                ("@runs", entry.SweepRuns), ("@now", now)), ct);
            await DeliverGoldPart(db, tx, entry.Player, now, catalog, ct);
            await OperationAudit.Record(db, tx, "dungeon.gold.makeup", "admin", actor, "arena_player", entry.Player, null, ct);
            return true;
        }, ct);
}
