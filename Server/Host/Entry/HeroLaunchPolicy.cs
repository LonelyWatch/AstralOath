using System.Text.Json;

namespace AstralOath.Server.Entry;

internal sealed class HeroLaunchPolicy
{
    private sealed record Timeline(string? CutoffId, HeroDate[] Heroes, Dictionary<string, string> TowerReplacements);
    private sealed record HeroDate(string Id, DateOnly? ReleasedUtc, DateOnly? KnownByUtc);

    private readonly Dictionary<string, DateOnly?> dates;
    private readonly DateOnly? cutoff;
    private readonly Dictionary<string, string> towerReplacements;

    internal static HeroLaunchPolicy Current { get; } = Load();

    private HeroLaunchPolicy(Timeline timeline)
    {
        dates = timeline.Heroes.ToDictionary(hero => hero.Id, hero => hero.ReleasedUtc ?? hero.KnownByUtc,
            StringComparer.Ordinal);
        towerReplacements = timeline.TowerReplacements;
        if (timeline.CutoffId is string id)
            cutoff = timeline.Heroes.SingleOrDefault(hero => hero.Id == id)?.ReleasedUtc
                ?? throw new InvalidDataException($"Missing release date for hero cutoff {id}.");
    }

    internal bool Allows(string? id) => id != null && (cutoff == null ||
        dates.TryGetValue(id, out var date) && date is DateOnly known && known <= cutoff.Value);

    internal string TowerDefender(string id)
    {
        if (Allows(id)) return id;
        if (towerReplacements.TryGetValue(id, out string? replacement) && Allows(replacement)) return replacement;
        throw new InvalidDataException($"Missing available tower defender replacement for {id}.");
    }

    private static HeroLaunchPolicy Load()
    {
        using var stream = typeof(HeroLaunchPolicy).Assembly.GetManifestResourceStream("AstralOath.HeroRelease")
            ?? throw new InvalidDataException("Missing hero release timeline.");
        var timeline = JsonSerializer.Deserialize<Timeline>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidDataException("Empty hero release timeline.");
        return new HeroLaunchPolicy(timeline);
    }
}
