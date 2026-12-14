using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Summon;
using Xunit;

public sealed class BattleB13GrowthTests
{
    private static readonly string[] Covenant = ["c3101", "c3102", "c3103", "c3104", "c3105", "c1108", "c2082", "c1110", "c2072"];
    private static readonly string[] OutsideCovenant = ["c4044"];

    [Fact]
    public void OnlyTheNineOrdinaryAndMoonlightTemplatesJoinCovenant()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        using var stream = typeof(SummonCatalog).Assembly.GetManifestResourceStream("AstralOath.SummonBanners")!;
        var config = JsonSerializer.Deserialize<SummonConfiguration>(stream, SummonCatalog.JsonOptions)!;
        Assert.Equal(Covenant, config.Heroes.SkipWhile(id => id != Covenant[0]).Take(Covenant.Length));
        var wish = catalog.DefaultWishlist();
        string[] standard = ["c1108", "c1110"];
        wish = catalog.ValidateWishlist(wish with {
            Heroes = standard.Concat(wish.Heroes!).Distinct().Take(config.WishlistSize).ToArray()
        });
        var banner = Assert.Single(catalog.Active(DateTimeOffset.UtcNow), b => b.Id == "covenant");
        var entries = catalog.Entries(banner, wish);
        foreach (string id in Covenant)
        {
            var entry = Assert.Single(entries, row => row.Kind == "hero" && row.TemplateId == id);
            Assert.True(entry.Weight > 0);
            Assert.Equal(standard.Contains(id), catalog.WishHeroCandidates.Contains(id));
        }
        foreach (string id in OutsideCovenant)
        {
            Assert.True(HeroLaunchPolicy.Current.Allows(id));
            Assert.Equal(3, catalog.HeroGrades[id]);
            Assert.DoesNotContain(id, config.Heroes);
            Assert.DoesNotContain(id, catalog.WishHeroCandidates);
            Assert.DoesNotContain(entries, row => row.Kind == "hero" && row.TemplateId == id);
        }
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(row => row.Weight));
    }

    [Fact]
    public void TwoNativeGrowthCurvesAndTheSpecialtyRuneTreeHaveTheirOwnAnchors()
    {
        var data = BattleBatch02Tests.Catalog();
        var rows = data.heroes.ToDictionary(h => h.id);
        var curves = data.growthPresets.ToDictionary(h => h.id);
        Assert.Equal("ranger_virgo_3", rows["c3102"].growthPresetId);
        Assert.Equal("ranger_libra_5", rows["c2072"].growthPresetId);
        var ian = curves["ranger_virgo_3"];
        Assert.Equal((3, 52200, 139600, 43200, 114375), (ian.nativeStars, ian.attackCoefficientMilli,
            ian.healthCoefficientMilli, ian.defenseCoefficientMilli, ian.speedMilli));
        var sigret = curves["ranger_libra_5"];
        Assert.Equal((5, 56400, 176000, 48300, 115625), (sigret.nativeStars, sigret.attackCoefficientMilli,
            sigret.healthCoefficientMilli, sigret.defenseCoefficientMilli, sigret.speedMilli));
        Assert.Equal(rows["c3044"].growthPresetId, rows["c4044"].growthPresetId);
        var doris = Assert.Single(data.specialties, h => h.heroId == "c4044");
        Assert.Equal((1000, 5, 2500), (doris.healthPercentBp, doris.speedFlat, doris.effectResistanceBp));
        Assert.DoesNotContain(data.specialties, h => h.heroId == "c3044");
    }

    [Fact]
    public void EachHeroHasFifteenSkillFeesAndOnlyTheThirdAwakeningChangesASkill()
    {
        var assembly = typeof(DatabaseMigrator).Assembly;
        string name = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith("062HeroRelease13.sql", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        var sql = reader.ReadToEnd();
        var fees = Regex.Matches(sql, @"\('(c\d{4}\.s[123])',(\d+),(\d+),(\d+)\)").Cast<Match>().ToArray();
        var steps = Regex.Matches(sql, @"\('(c\d{4})',([1-6]),(?:NULL|'(c\d{4}\.s[123])'),").Cast<Match>().ToArray();
        Assert.Equal(150, fees.Length);
        Assert.Equal(60, steps.Length);
        var data = BattleBatch02Tests.Catalog();
        foreach (var id in Covenant.Concat(OutsideCovenant))
        {
            int slot = id switch
            {
                "c3104" or "c3105" or "c1108" or "c2082" => 2,
                _ => 3
            };
            var awakenings = steps.Where(step => step.Groups[1].Value == id).ToArray();
            Assert.Equal(Enumerable.Range(1, 6), awakenings.Select(step => int.Parse(step.Groups[2].Value)).Order());
            var enhanced = Assert.Single(awakenings, step => step.Groups[3].Success);
            Assert.Equal("3", enhanced.Groups[2].Value);
            Assert.Equal($"{id}.s{slot}", enhanced.Groups[3].Value);
            var costs = fees.Where(f => f.Groups[1].Value.StartsWith(id + ".", StringComparison.Ordinal)).ToArray();
            Assert.Equal(15, costs.Length);
            foreach (var skill in data.skills.Where(s => s.heroId == id && !s.hidden))
            {
                int count = data.enhancements.Count(e => e.skillId == skill.id);
                Assert.Equal(Enumerable.Range(1, count), costs.Where(f => f.Groups[1].Value == skill.id)
                    .Select(f => int.Parse(f.Groups[2].Value)).Order());
            }
        }
    }

    [MySqlFact]
    public async Task DevelopmentGrantKeepsDorisAndHerSpecialtyDistinct()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, playerId) = await fixture.Guest();
        using var player = http;
        JsonElement state = default;
        string[] forms = ["c3044", "c4044"];
        foreach (string id in forms)
        {
            state = await SocialFixture.Post(player, "/api/development/gm/actions",
                new { requestId = SocialFixture.Id(), action = "hero", key = id, value = 1 });
        }
        Assert.Equal(forms.Length, await fixture.Count("""
            SELECT COUNT(DISTINCT template_id) FROM summon_collection
            WHERE player_id=@p AND kind='hero' AND template_id IN ('c3044','c4044')
            """, playerId));
        foreach (string id in forms)
        {
            Assert.Contains(state.GetProperty("owned").EnumerateArray(), item =>
                item.GetProperty("kind").GetString() == "hero" && item.GetProperty("key").GetString() == id &&
                item.GetProperty("count").GetInt32() >= 1);
            Assert.Equal(6, await fixture.Count("SELECT COUNT(*) FROM hero_growth_awakening_config WHERE hero_id=@p", id));
        }
    }
}
