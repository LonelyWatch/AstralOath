using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using MySqlConnector;

namespace AstralOath.Server.Entry;

// The caller keeps the arena_player owner lock through the enclosing transaction.
internal sealed class RankEnergy
{
    internal sealed record RankUpReceipt(int PreviousRank, int CurrentRank, int PreviousCap, int CurrentCap, int EnergyCredit);

    private sealed record Clock(DateTime? RecoveryAt, int NaturalCap, int AbsoluteCap,
        int Seconds, int Amount, long Revision, int GrantThrough);

    private readonly MySqlConnection db;
    private readonly MySqlTransaction tx;
    private readonly string player;
    private readonly DateTime now;
    private readonly PlayerRank rules;
    private Clock clock;
    private bool ledgerReady;

    internal int Balance { get; private set; }
    internal int CurrentRank => rules.Level(Experience);
    internal int NaturalCap => clock.NaturalCap;
    internal int AbsoluteCap => clock.AbsoluteCap;
    internal long Revision => clock.Revision;
    internal int RecoverySeconds => clock.Seconds;
    internal int RecoveryAmount => clock.Amount;
    internal DateTime CurrentUtc => DateTime.SpecifyKind(now, DateTimeKind.Utc);
    internal DateTime? NextRecoveryUtc => clock.RecoveryAt is DateTime anchor && Balance < NaturalCap
        ? DateTime.SpecifyKind(anchor.AddSeconds(clock.Seconds), DateTimeKind.Utc) : null;
    private long Experience { get; }

    private RankEnergy(MySqlConnection db, MySqlTransaction tx, string player, DateTime now,
        PlayerRank rules, Clock clock, int balance, long experience, bool ledgerReady)
    {
        this.db = db;
        this.tx = tx;
        this.player = player;
        this.now = now;
        this.rules = rules;
        this.clock = clock;
        Balance = balance;
        Experience = experience;
        this.ledgerReady = ledgerReady;
    }

    internal static async Task<RankEnergy> Read(MySqlConnection db, MySqlTransaction tx, string player,
        CancellationToken ct) => await Read(db, tx, player, await PlayerRank.Read(db, tx, ct), ct);

    private static async Task<RankEnergy> Read(MySqlConnection db, MySqlTransaction tx, string player,
        PlayerRank rules, CancellationToken ct)
    {
        using var query = Sql(db, tx, player, """
            SELECT UTC_TIMESTAMP(6), p.created_at, m.balance, COALESCE(x.experience,0),
                   c.recovery_at,c.natural_cap,c.absolute_cap,c.recovery_seconds,c.recovery_amount,c.revision,c.grant_through_rank,
                   i.player_id
            FROM arena_player p
            LEFT JOIN inventory_capacity i ON i.player_id=p.id AND i.realm_id=@realm
            LEFT JOIN inventory_artifact_material m ON m.player_id=p.id AND m.realm_id=@realm AND m.material_id='energy'
            LEFT JOIN player_rank_progress x ON x.player_id=p.id AND x.realm_id=@realm
            LEFT JOIN player_energy_clock c ON c.player_id=p.id AND c.realm_id=@realm
            WHERE p.id=@player
            """);
        await using var row = await query.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) throw new EntryProblem(401, "unauthorized");
        DateTime now = row.GetDateTime(0);
        DateTime created = row.GetDateTime(1);
        bool hasBalance = !row.IsDBNull(2);
        int balance = hasBalance ? row.GetInt32(2) : 0;
        long experience = row.GetInt64(3);
        var saved = row.IsDBNull(5) ? null : new Clock(
            row.IsDBNull(4) ? null : row.GetDateTime(4), row.GetInt32(5), row.GetInt32(6),
            row.GetInt32(7), row.GetInt32(8), row.GetInt64(9), row.GetInt32(10));
        bool ledgerReady = !row.IsDBNull(11);
        await row.DisposeAsync();

        int level = rules.Level(experience);
        int cap = rules.NaturalEnergyCap(level);
        var initial = new Clock(null, cap, rules.AbsoluteEnergyCap, rules.EnergyIntervalSeconds,
            rules.EnergyPerInterval, 0, level);
        var energy = new RankEnergy(db, tx, player, now, rules, saved ?? initial, balance, experience, ledgerReady);
        if (saved is null)
        {
            if (!hasBalance)
                await energy.PostSystemCredit(rules.NaturalEnergyCap(1), "initial", ct);
            energy.clock = initial with
            {
                RecoveryAt = energy.Balance < cap ? (created < now ? created : now) : null
            };
        }

        await energy.Recover(ct);
        energy.AlignRules(level);
        if (energy.clock != saved) await energy.SaveClock(ct);
        return energy;
    }

    private async Task Recover(CancellationToken ct)
    {
        if (Balance >= clock.NaturalCap)
        {
            clock = clock with { RecoveryAt = null };
            return;
        }
        if (clock.RecoveryAt is not DateTime anchor)
        {
            clock = clock with { RecoveryAt = now };
            return;
        }

        long interval = (long)clock.Seconds * TimeSpan.TicksPerSecond;
        long elapsed = (now - anchor).Ticks / interval;
        if (elapsed <= 0) return;
        long room = clock.NaturalCap - Balance;
        long needed = (room + clock.Amount - 1) / clock.Amount;
        int recovered = (int)Math.Min(room, Math.Min(elapsed, needed) * clock.Amount);
        await PostSystemCredit(recovered, "recovery", ct);
        clock = clock with
        {
            RecoveryAt = Balance >= clock.NaturalCap ? null : anchor.AddTicks(elapsed * interval)
        };
    }

    private void AlignRules(int level)
    {
        int cap = rules.NaturalEnergyCap(level);
        bool capChanged = cap != clock.NaturalCap;
        bool timingChanged = rules.EnergyIntervalSeconds != clock.Seconds || rules.EnergyPerInterval != clock.Amount;
        bool projectionChanged = capChanged || rules.AbsoluteEnergyCap != clock.AbsoluteCap;
        clock = new Clock(Balance >= cap ? null : timingChanged ? now : clock.RecoveryAt ?? now,
            cap, rules.AbsoluteEnergyCap, rules.EnergyIntervalSeconds, rules.EnergyPerInterval,
            clock.Revision + (projectionChanged ? 1 : 0), Math.Max(level, clock.GrantThrough));
    }

    internal async Task Change(int delta, string inventoryOperationId, CancellationToken ct)
    {
        if (delta == 0) return;
        long next = (long)Balance + delta;
        if (delta > 0 && next > AbsoluteCap) throw new EntryProblem(409, "resource_overflow");
        if (next < 0) throw new EntryProblem(409, "energy_insufficient");
        await InventoryStore.PostMaterial(db, tx, player, inventoryOperationId, "energy", delta, ct);
        Balance = (int)next;
        var before = clock;
        UpdateAnchor();
        if (before != clock) await SaveClock(ct);
    }

    internal static async Task<RankUpReceipt?> AwardArena(MySqlConnection db, MySqlTransaction tx, string player,
        string attemptId, int stage, bool first, CancellationToken ct)
    {
        var rules = await PlayerRank.Read(db, tx, ct);
        return await AwardExperience(db, tx, player, "arena:" + attemptId,
            rules.VictoryExperience(stage, first), rules, ct);
    }

    internal static async Task<RankUpReceipt?> AwardExperience(MySqlConnection db, MySqlTransaction tx, string player,
        string source, long experience, CancellationToken ct)
    {
        if (experience < 0) throw new ArgumentOutOfRangeException(nameof(experience));
        if (string.IsNullOrWhiteSpace(source) || source.Length > 96)
            throw new ArgumentException("An experience award requires a bounded operation source.", nameof(source));
        return await AwardExperience(db, tx, player, source, experience, await PlayerRank.Read(db, tx, ct), ct);
    }

    private static async Task<RankUpReceipt?> AwardExperience(MySqlConnection db, MySqlTransaction tx, string player,
        string source, long gain, PlayerRank rules, CancellationToken ct)
    {
        var energy = await Read(db, tx, player, rules, ct);
        int previous = rules.Level(energy.Experience);
        long total = energy.Experience + Math.Min(long.MaxValue - energy.Experience, gain);
        using var write = Sql(db, tx, player, """
            INSERT INTO player_rank_progress (player_id,realm_id,experience) VALUES(@player,@realm,@total) AS earned
            ON DUPLICATE KEY UPDATE experience=earned.experience
            """, ("@total", total));
        await write.ExecuteNonQueryAsync(ct);

        int level = rules.Level(total);
        if (level <= previous) return null;
        long grant = rules.RankEnergyGrant(Math.Max(previous, energy.clock.GrantThrough), level);
        energy.AlignRules(level);
        int room = Math.Max(0, energy.AbsoluteCap - energy.Balance);
        int credited = (int)Math.Min(grant, room);
        if (credited > 0)
            await energy.PostSystemCredit(credited, source, ct);
        energy.UpdateAnchor();
        await energy.SaveClock(ct);
        await OperationAudit.Record(db, tx, "account.rank_up", "arena_player", player, "account_rank",
            level.ToString(CultureInfo.InvariantCulture), null, ct);
        return new RankUpReceipt(previous, level, rules.NaturalEnergyCap(previous), energy.NaturalCap, credited);
    }

    private void UpdateAnchor() => clock = clock with
    {
        RecoveryAt = Balance >= NaturalCap ? null : clock.RecoveryAt ?? now
    };

    private async Task PostSystemCredit(int credit, string source, CancellationToken ct)
    {
        if (!ledgerReady)
        {
            // Create the ledger owner without marking the starter heroes as issued.
            using var ensure = Sql(db, tx, player, "INSERT INTO inventory_capacity (player_id,realm_id) VALUES(@player,@realm)");
            await ensure.ExecuteNonQueryAsync(ct);
            ledgerReady = true;
        }
        string operation = Guid.NewGuid().ToString("N");
        byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes("rank.energy:" + source));
        await InventoryStore.BeginOperation(db, tx, player, operation, digest, ct);
        await InventoryStore.PostMaterial(db, tx, player, operation, "energy", credit, ct);
        Balance += credit;
    }

    private async Task SaveClock(CancellationToken ct)
    {
        using var write = Sql(db, tx, player, """
            INSERT INTO player_energy_clock
                (player_id,realm_id,recovery_at,natural_cap,absolute_cap,recovery_seconds,recovery_amount,revision,grant_through_rank)
            VALUES (@player,@realm,@at,@cap,@absolute,@seconds,@amount,@revision,@through) AS snapshot
            ON DUPLICATE KEY UPDATE recovery_at=snapshot.recovery_at,natural_cap=snapshot.natural_cap,
                absolute_cap=snapshot.absolute_cap,recovery_seconds=snapshot.recovery_seconds,
                recovery_amount=snapshot.recovery_amount,revision=snapshot.revision,grant_through_rank=snapshot.grant_through_rank
            """, ("@at", clock.RecoveryAt), ("@cap", NaturalCap), ("@absolute", AbsoluteCap),
            ("@seconds", clock.Seconds), ("@amount", clock.Amount), ("@revision", Revision),
            ("@through", clock.GrantThrough));
        await write.ExecuteNonQueryAsync(ct);
    }

    private static MySqlCommand Sql(MySqlConnection db, MySqlTransaction tx, string player, string sql,
        params (string Name, object? Value)[] values)
    {
        var query = new MySqlCommand(sql, db, tx);
        query.Parameters.AddWithValue("@player", player);
        query.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        foreach (var (name, value) in values) query.Parameters.AddWithValue(name, value);
        return query;
    }
}
