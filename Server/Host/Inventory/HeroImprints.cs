using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Shared.Battle;

namespace AstralOath.Server.Inventory;

internal static class HeroImprints
{
    private sealed record Row(string Direction, string ReleaseKind, int[] Release, string FocusKind, int[] Focus);
    private static readonly Dictionary<string, Row> Rows = Load();

    internal static int MaxRank(string heroId) => Rows.GetValueOrDefault(heroId)?.Release.Length ?? 0;

    internal static BattleImprint? Read(string heroId, int rank, bool self)
    {
        if (rank == 0) return null;
        if (!Rows.TryGetValue(heroId, out var row) || rank < 1 || rank > row.Release.Length)
            throw new InvalidDataException("Invalid imprint rank for " + heroId);
        return new BattleImprint(rank, self, row.Direction, self ? row.FocusKind : row.ReleaseKind,
            (self ? row.Focus : row.Release)[rank - 1]);
    }

    private static Dictionary<string, Row> Load()
    {
        using var stream = typeof(HeroImprints).Assembly.GetManifestResourceStream("AstralOath.HeroImprints")
            ?? throw new InvalidDataException("Missing imprint catalog.");
        using var json = JsonDocument.Parse(stream);
        var rows = new Dictionary<string, Row>(StringComparer.Ordinal);
        foreach (var entry in json.RootElement.GetProperty("heroes").EnumerateArray())
        {
            string Field(string key) => entry.GetProperty(key).GetString()!;
            var release = Values(Field("release"));
            var focus = Values(Field("focus"));
            if (release.Length != focus.Length || release.Length is < 1 or > 7)
                throw new InvalidDataException("Invalid imprint steps for " + Field("id"));
            rows.Add(Field("id"), new Row(Field("direction"), BattleImprint.CatalogKind(Field("stat")), release, BattleImprint.CatalogKind(Field("selfStat")), focus));
        }
        return rows;
    }

    private static int[] Values(string text) => Regex.Matches(text, @"(?:SSS|SS|S|A|B|C|D)\s+\+([\d.]+)(%?)")
        .Select(m => checked((int)(decimal.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) *
            (m.Groups[2].Length == 0 ? 1 : 100)))).ToArray();
}
