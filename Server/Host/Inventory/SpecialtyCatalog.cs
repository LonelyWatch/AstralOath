using System.Text.Json;
using System.Text.Json.Serialization;
using AstralOath.Shared.Battle;

namespace AstralOath.Server.Inventory;

internal static class SpecialtyCatalog
{
    internal sealed record Pair(string Hero, string Specialty);
    private sealed record Table(int Cost, Pair[] Pairs);

    private static readonly Table Data = Load();
    internal static int Cost => Data.Cost;

    private static Table Load()
    {
        using var stream = typeof(SpecialtyCatalog).Assembly.GetManifestResourceStream("AstralOath.Specialty")
            ?? throw new InvalidDataException("Missing specialty table.");
        return JsonSerializer.Deserialize<Table>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            NumberHandling = JsonNumberHandling.Strict
        }) ?? throw new InvalidDataException("Empty specialty table.");
    }

    internal static void Validate(BattleCatalogData catalog) => Validate(catalog, Cost, Data.Pairs);

    internal static void Validate(BattleCatalogData catalog, int cost, Pair[] pairs)
    {
        if (cost <= 0 || pairs is not { Length: > 0 }) throw new InvalidDataException("Invalid specialty table.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var forms = catalog.specialties.Select(s => s.heroId).ToHashSet(StringComparer.Ordinal);
        var heroes = catalog.heroes.ToDictionary(h => h.id, StringComparer.Ordinal);
        var ranks = catalog.enhancements.ToLookup(e => e.skillId);
        var skills = catalog.skills.Where(s => !s.hidden).ToLookup(s => s.heroId);
        foreach (var pair in pairs)
        {
            if (pair?.Hero == null || pair.Specialty == null ||
                !ids.Add(pair.Hero) || !ids.Add(pair.Specialty) ||
                !heroes.TryGetValue(pair.Hero, out var source) ||
                !heroes.TryGetValue(pair.Specialty, out var target) ||
                !forms.Contains(pair.Specialty) || forms.Contains(pair.Hero) ||
                source.heroClass != target.heroClass || source.element != target.element ||
                source.zodiac != target.zodiac || source.growthPresetId != target.growthPresetId ||
                source.nameKey != target.nameKey.Replace("_c.name", ".name", StringComparison.Ordinal))
                throw new InvalidDataException($"Incompatible specialty pair {pair}.");
            // Existing skill ranks are carried by slot, including after a round trip.
            var original = Skills(pair.Hero);
            if (original.Length != 3 || !original.SequenceEqual(Skills(pair.Specialty)))
                throw new InvalidDataException($"Incompatible specialty skill ranks {pair}.");
        }

        (int slot, int ranks)[] Skills(string id) => skills[id].OrderBy(s => s.slot)
            .Select(s => (s.slot, ranks[s.id].Count())).ToArray();
    }

    internal static bool TryTarget(string current, out string target, out bool isSpecialized)
    {
        foreach (var pair in Data.Pairs)
        {
            isSpecialized = current == pair.Specialty;
            if (!isSpecialized && current != pair.Hero) continue;
            target = isSpecialized ? pair.Hero : pair.Specialty;
            return true;
        }
        target = "";
        isSpecialized = false;
        return false;
    }
}
