using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Summon;
using Xunit;

public sealed class BattleB11GrowthTests
{
    private static readonly string[] Covenant = ["c2042", "c2065", "c2009", "c1102", "c2062", "c2039", "c1090"];
    private static readonly string[] OutsideCovenant = ["c4023", "c5001", "c1105"];

    [Fact]
    public void OnlyTheSevenOrdinaryAndMoonlightTemplatesJoinCovenant()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        using var stream = typeof(SummonCatalog).Assembly.GetManifestResourceStream("AstralOath.SummonBanners")!;
        var config = JsonSerializer.Deserialize<SummonConfiguration>(stream, SummonCatalog.JsonOptions)!;
        Assert.Equal(Covenant, config.Heroes.SkipWhile(id => id != Covenant[0]).Take(Covenant.Length));
        var wish = catalog.DefaultWishlist();
        string[] standard = ["c1102", "c1090"];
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
            Assert.Equal(id == "c1105" ? 5 : 3, catalog.HeroGrades[id]);
            Assert.DoesNotContain(id, config.Heroes);
            Assert.DoesNotContain(id, catalog.WishHeroCandidates);
            Assert.DoesNotContain(entries, row => row.Kind == "hero" && row.TemplateId == id);
        }
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(row => row.Weight));
    }

    [Fact]
    public void SpecialtyStatsBelongToSeparateFormsAndElpheltUsesTheRangerRole()
    {
        var data = BattleBatch02Tests.Catalog();
        var rows = data.heroes.ToDictionary(h => h.id);
        Assert.Equal("ranger", rows["c1105"].heroClass);
        Assert.Equal(rows["c3023"].growthPresetId, rows["c4023"].growthPresetId);
        Assert.Equal(rows["c1001"].growthPresetId, rows["c5001"].growthPresetId);
        var helga = Assert.Single(data.specialties, h => h.heroId == "c4023");
        var ras = Assert.Single(data.specialties, h => h.heroId == "c5001");
        Assert.Equal((1500, 2000, 0, 2500), (helga.attackPercentBp, helga.healthPercentBp, helga.speedFlat, helga.effectivenessBp));
        Assert.Equal((0, 2000, 6, 2500), (ras.attackPercentBp, ras.healthPercentBp, ras.speedFlat, ras.effectivenessBp));
        Assert.DoesNotContain(data.specialties, h => h.heroId is "c3023" or "c1001" or "c1105");
    }

    [Fact]
    public void EachHeroHasFifteenSkillFeesAndOnlyTheThirdAwakeningChangesASkill()
    {
        var assembly = typeof(DatabaseMigrator).Assembly;
        string name = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith("060HeroRelease11.sql", StringComparison.Ordinal));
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
                "c2065" or "c5001" or "c2039" => 1,
                "c4023" or "c1090" => 2,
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
    public async Task DevelopmentGrantKeepsBothPairsOfFormsAndTheLimitedHeroDistinct()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, playerId) = await fixture.Guest();
        using var player = http;
        JsonElement state = default;
        string[] forms = ["c3023", "c4023", "c1001", "c5001", "c1105"];
        foreach (string id in forms)
        {
            state = await SocialFixture.Post(player, "/api/development/gm/actions",
                new { requestId = SocialFixture.Id(), action = "hero", key = id, value = 1 });
        }
        Assert.Equal(forms.Length, await fixture.Count("""
            SELECT COUNT(DISTINCT template_id) FROM summon_collection
            WHERE player_id=@p AND kind='hero' AND template_id IN ('c3023','c4023','c1001','c5001','c1105')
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
