using System.Text.Json;

namespace AstralOath.Server.Entry;

internal sealed class PlayerRank
{
    public long[] ExperienceAtRank { get; init; } = [];
    public int VictoryBase { get; init; }
    public int VictoryPerStage { get; init; }
    public int FirstClearBase { get; init; }
    public int FirstClearStageSquared { get; init; }
    internal static PlayerRank Rules { get; } = Load();
    internal long Maximum => ExperienceAtRank[^1];

    internal int Level(long total)
    {
        int i = Array.BinarySearch(ExperienceAtRank, Math.Clamp(total,0,Maximum));
        return i >= 0 ? i+1 : ~i;
    }

    internal int VictoryExperience(int stage,bool firstClear) =>
        checked(VictoryBase + stage*VictoryPerStage + (firstClear ? FirstClearBase + stage*stage*FirstClearStageSquared : 0));

    private static PlayerRank Load()
    {
        using var resource=typeof(PlayerRank).Assembly.GetManifestResourceStream("AstralOath.PlayerRank")!;
        var rules=JsonSerializer.Deserialize<PlayerRank>(resource,new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (rules == null || rules.ExperienceAtRank.Length != 70 || rules.ExperienceAtRank[0] != 0 ||
            !rules.ExperienceAtRank.SequenceEqual(rules.ExperienceAtRank.Distinct().Order()) ||
            rules.VictoryBase <= 0 || rules.VictoryPerStage < 0 || rules.FirstClearBase < 0 || rules.FirstClearStageSquared < 0)
            throw new InvalidDataException("Invalid account rank progression.");
        return rules;
    }
}
