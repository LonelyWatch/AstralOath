using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Summon;
using Xunit;

public sealed class BattleB14GrowthTests
{
    private static readonly string[] Configured = ["c1104", "c5004", "c1112"];
    private static readonly string[] OutsideSummon = ["c5050", "c4071"];

    [Fact]
    public void CovenantExcludesPolitisButKeepsHerInTheSharedSummonCatalog()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        using var stream = typeof(SummonCatalog).Assembly.GetManifestResourceStream("AstralOath.SummonBanners")!;
        var config = JsonSerializer.Deserialize<SummonConfiguration>(stream, SummonCatalog.JsonOptions)!;
        Assert.Equal(Configured, config.Heroes.SkipWhile(id => id != Configured[0]).Take(Configured.Length));
        Assert.Contains("c1112", config.CovenantExcludedHeroes!);
        Assert.DoesNotContain("c1112", catalog.WishHeroCandidates);
        var wish = catalog.DefaultWishlist();
        string[] standard = ["c1104"];
        wish = catalog.ValidateWishlist(wish with {
            Heroes = standard.Concat(wish.Heroes!).Distinct().Take(config.WishlistSize).ToArray()
        });
        var banner = Assert.Single(catalog.Active(DateTimeOffset.UtcNow), b => b.Id == "covenant");
        var entries = catalog.Entries(banner, wish);
        Assert.DoesNotContain(entries, row => row.Kind == "hero" && row.TemplateId == "c1112");
        foreach (string id in new[] { "c1104", "c5004" })
        {
            var entry = Assert.Single(entries, row => row.Kind == "hero" && row.TemplateId == id);
            Assert.True(entry.Weight > 0);
            Assert.Equal(standard.Contains(id), catalog.WishHeroCandidates.Contains(id));
        }
        foreach (string id in OutsideSummon)
        {
            Assert.True(HeroLaunchPolicy.Current.Allows(id));
            Assert.Equal(id == "c4071" ? 3 : 5, catalog.HeroGrades[id]);
            Assert.DoesNotContain(id, config.Heroes);
            Assert.DoesNotContain(id, catalog.WishHeroCandidates);
            Assert.DoesNotContain(entries, row => row.Kind == "hero" && row.TemplateId == id);
        }
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(row => row.Weight));
    }

    [Fact]
    public void RuneBonusesBelongOnlyToTheSpecialtyAndFocusBelongsToTheDarkMage()
    {
        var data = BattleBatch02Tests.Catalog();
        var rows = data.heroes.ToDictionary(h => h.id);
        Assert.Equal("knight_gemini_5", rows["c1104"].growthPresetId);
        Assert.Equal("mage_taurus_5", rows["c5050"].growthPresetId);
        Assert.Equal("mage_aquarius_5", rows["c5004"].growthPresetId);
        Assert.Equal("mage_gemini_5", rows["c1112"].growthPresetId);
        Assert.Equal(("focus", 5, 0), (rows["c5004"].resourceKind, rows["c5004"].resourceMaximum,
            rows["c5004"].resourceOpeningGain));
        Assert.Equal(rows["c3071"].growthPresetId, rows["c4071"].growthPresetId);
        var rune = Assert.Single(data.specialties, h => h.heroId == "c4071");
        Assert.Equal((1500, 1000), (rune.healthPercentBp, rune.defensePercentBp));
        Assert.Equal(1000, rune.critDamageBp);
        Assert.DoesNotContain(data.specialties, h => h.heroId == "c3071");
    }

    [Fact]
    public void EachHeroHasFifteenSkillFeesAndOnlyTheThirdAwakeningChangesASkill()
    {
        var assembly = typeof(DatabaseMigrator).Assembly;
        string name = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith("063HeroRelease14.sql", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        var sql = reader.ReadToEnd();
        var fees = Regex.Matches(sql, @"\('(c\d{4}\.s[123])',(\d+),(\d+),(\d+)\)").Cast<Match>().ToArray();
        var steps = Regex.Matches(sql, @"\('(c\d{4})',([1-6]),(?:NULL|'(c\d{4}\.s[123])'),").Cast<Match>().ToArray();
        Assert.Equal(75, fees.Length);
        Assert.Equal(30, steps.Length);
        var data = BattleBatch02Tests.Catalog();
        foreach (var id in Configured.Concat(OutsideSummon))
        {
            int slot = id switch
            {
                "c1104" => 1,
                "c4071" => 2,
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
    public async Task DevelopmentGrantKeepsCarmaineroseHerSpecialtyAndTheLimitedHeroDistinct()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, playerId) = await fixture.Guest();
        using var player = http;
        JsonElement state = default;
        string[] forms = ["c3071", "c4071", "c5050"];
        foreach (string id in forms)
        {
            state = await SocialFixture.Post(player, "/api/development/gm/actions",
                new { requestId = SocialFixture.Id(), action = "hero", key = id, value = 1 });
        }
        Assert.Equal(forms.Length, await fixture.Count("""
            SELECT COUNT(DISTINCT template_id) FROM summon_collection
            WHERE player_id=@p AND kind='hero' AND template_id IN ('c3071','c4071','c5050')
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
