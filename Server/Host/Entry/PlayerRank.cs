using MySqlConnector;

namespace AstralOath.Server.Entry;

internal sealed class PlayerRank
{
    private const int MaximumConfiguredRank = 1000;
    private const int EnergySafetyLimit = 1_000_000_000;
    private int[] energyCaps = [];

    private PlayerRank() { }

    internal long[] ExperienceAtRank { get; private set; } = [];
    internal long Maximum => ExperienceAtRank[^1];
    internal int InitialEnergy { get; private init; }
    internal int EnergyIntervalSeconds { get; private init; }
    internal int EnergyPerInterval { get; private init; }
    internal int AbsoluteEnergyCap { get; private init; }
    private int VictoryBase { get; init; }
    private int VictoryPerStage { get; init; }
    private int FirstClearBase { get; init; }
    private int FirstClearStageSquared { get; init; }

    internal int Level(long total)
    {
        int index = Array.BinarySearch(ExperienceAtRank, Math.Clamp(total, 0, Maximum));
        return index >= 0 ? index + 1 : ~index;
    }

    internal int NaturalEnergyCap(int level) => energyCaps[level - 1];

    internal long RankEnergyGrant(int previousLevel, int currentLevel)
    {
        long total = 0;
        for (int level = previousLevel + 1; level <= currentLevel; level++)
            total += NaturalEnergyCap(level);
        return total;
    }

    internal long VictoryExperience(int stage, bool firstClear) =>
        checked(VictoryBase + (long)stage * VictoryPerStage +
            (firstClear ? FirstClearBase + (long)stage * stage * FirstClearStageSquared : 0));

    internal static async Task<PlayerRank> Read(MySqlConnection db, MySqlTransaction? tx, CancellationToken ct)
    {
        // One statement reads the rule and every boundary from the same database snapshot.
        using var query = new MySqlCommand("""
            SELECT rule.initial_energy, rule.recovery_seconds, rule.recovery_amount, rule.absolute_energy_cap,
                   rule.victory_base, rule.victory_per_stage, rule.first_clear_base, rule.first_clear_stage_squared,
                   level_config.`rank`, level_config.experience, level_config.energy_cap
            FROM player_rank_rule rule
            CROSS JOIN player_rank_level_config level_config
            WHERE rule.id = 1
            ORDER BY level_config.`rank`
            """, db, tx);
        await using var row = await query.ExecuteReaderAsync(ct);
        if (!await row.ReadAsync(ct)) throw InvalidRules();

        var rules = new PlayerRank
        {
            InitialEnergy = row.GetInt32(0),
            EnergyIntervalSeconds = row.GetInt32(1),
            EnergyPerInterval = row.GetInt32(2),
            AbsoluteEnergyCap = row.GetInt32(3),
            VictoryBase = row.GetInt32(4),
            VictoryPerStage = row.GetInt32(5),
            FirstClearBase = row.GetInt32(6),
            FirstClearStageSquared = row.GetInt32(7)
        };
        if (rules.InitialEnergy < 0 || rules.EnergyIntervalSeconds <= 0 ||
            rules.AbsoluteEnergyCap is <= 0 or > EnergySafetyLimit ||
            rules.EnergyPerInterval <= 0 || rules.EnergyPerInterval > rules.AbsoluteEnergyCap ||
            rules.VictoryBase <= 0 || rules.VictoryPerStage < 0 ||
            rules.FirstClearBase < 0 || rules.FirstClearStageSquared < 0)
            throw InvalidRules();

        var thresholds = new List<long>();
        var caps = new List<int>();
        long previousExperience = -1;
        int previousCap = 0;
        do
        {
            int level = row.GetInt32(8);
            ulong threshold = row.GetUInt64(9);
            int cap = row.GetInt32(10);
            if (level > MaximumConfiguredRank || level != thresholds.Count + 1 || threshold > long.MaxValue ||
                (level == 1 ? threshold != 0 : (long)threshold <= previousExperience) ||
                cap <= 0 || cap < previousCap || cap > rules.AbsoluteEnergyCap)
                throw InvalidRules();

            previousExperience = (long)threshold;
            previousCap = cap;
            thresholds.Add(previousExperience);
            caps.Add(previousCap);
        } while (await row.ReadAsync(ct));

        if (rules.InitialEnergy > caps[0]) throw InvalidRules();
        rules.ExperienceAtRank = thresholds.ToArray();
        rules.energyCaps = caps.ToArray();
        return rules;
    }

    private static InvalidDataException InvalidRules() => new("Invalid account rank progression.");
}
