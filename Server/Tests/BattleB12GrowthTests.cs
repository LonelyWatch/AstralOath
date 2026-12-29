using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Summon;
using Xunit;

public sealed class BattleB12GrowthTests
{
    private static readonly string[] Covenant = ["c3026", "c1103", "c2074", "c2024", "c1101", "c2070"];
    private static readonly string[] OutsideCovenant = ["c1107", "c5016", "c4073", "c1109"];

    /// <summary>无参数，返回 void。验证本批六个已配置模板中只有缘分专属黛莉亚不能随机获得。</summary>
    [Fact]
    public void ConnectionOnlyTieriaStaysOutOfOrdinaryAndMoonlightDraws()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        using var stream = typeof(SummonCatalog).Assembly.GetManifestResourceStream("AstralOath.SummonBanners")!;
        var config = JsonSerializer.Deserialize<SummonConfiguration>(stream, SummonCatalog.JsonOptions)!;
        Assert.Equal(Covenant, config.Heroes.SkipWhile(id => id != Covenant[0]).Take(Covenant.Length));
        var wish = catalog.DefaultWishlist();
        string[] standard = ["c1103", "c1101"];
        wish = catalog.ValidateWishlist(wish with {
            Heroes = standard.Concat(wish.Heroes!).Distinct().Take(config.WishlistSize).ToArray()
        });
        var banner = Assert.Single(catalog.Active(DateTimeOffset.UtcNow), b => b.Id == "covenant");
        var entries = catalog.Entries(banner, wish);
        Assert.DoesNotContain(entries, row => row.TemplateId == "c3026");
        var galaxy = catalog.Active(DateTimeOffset.UtcNow).Single(b => b.Id == "galaxy");
        Assert.DoesNotContain(catalog.Entries(galaxy, wish), row => row.TemplateId == "c3026");
        Assert.DoesNotContain(catalog.BonusEntries(galaxy, wish), row => row.TemplateId == "c3026");
        foreach (string id in Covenant.Where(id => id != "c3026"))
        {
            var entry = Assert.Single(entries, row => row.Kind == "hero" && row.TemplateId == id);
            Assert.True(entry.Weight > 0);
            Assert.Equal(standard.Contains(id), catalog.WishHeroCandidates.Contains(id));
        }
        foreach (string id in OutsideCovenant)
        {
            Assert.True(HeroLaunchPolicy.Current.Allows(id));
            Assert.Equal(id switch { "c4073" => 3, "c1107" => 4, _ => 5 }, catalog.HeroGrades[id]);
            Assert.DoesNotContain(id, config.Heroes);
            Assert.DoesNotContain(id, catalog.WishHeroCandidates);
            Assert.DoesNotContain(entries, row => row.Kind == "hero" && row.TemplateId == id);
        }
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(row => row.Weight));
    }

    [Fact]
    public void FullRuneTreeStaysOnPearlhorizonAndOpeningResourcesAreExplicit()
    {
        var data = BattleBatch02Tests.Catalog();
        var rows = data.heroes.ToDictionary(h => h.id);
        Assert.Equal("thief", rows["c1103"].heroClass);
        Assert.Equal("ranger", rows["c2024"].heroClass);
        Assert.Equal("ranger", rows["c1109"].heroClass);
        Assert.Equal("mage", rows["c4073"].heroClass);
        Assert.Equal(rows["c3073"].growthPresetId, rows["c4073"].growthPresetId);
        var doll = Assert.Single(data.specialties, h => h.heroId == "c4073");
        Assert.Equal((0, 2000, 0, 1500), (doll.attackPercentBp, doll.healthPercentBp, doll.speedFlat, doll.effectivenessBp));
        Assert.DoesNotContain(data.specialties, h => h.heroId == "c3073");
        var landy = rows["c1109"];
        Assert.Equal(("fighting_spirit", 100, 50), (landy.resourceKind, landy.resourceMaximum, landy.resourceOpeningGain));
        foreach (string id in new[] { "c1101", "c2074" })
        {
            var focus = rows[id];
            Assert.Equal(("focus", 5, 0), (focus.resourceKind, focus.resourceMaximum, focus.resourceOpeningGain));
        }
    }

    [Fact]
    public void EachHeroHasFifteenSkillFeesAndOnlyTheThirdAwakeningChangesASkill()
    {
        var assembly = typeof(DatabaseMigrator).Assembly;
        string name = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith("061HeroRelease12.sql", StringComparison.Ordinal));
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
                "c3026" => 2,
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
    public async Task DevelopmentGrantKeepsBothFormsAndLimitedHeroesDistinct()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, playerId) = await fixture.Guest();
        using var player = http;
        JsonElement state = default;
        string[] forms = ["c3073", "c4073", "c1107", "c5016", "c1109"];
        foreach (string id in forms)
        {
            state = await SocialFixture.Post(player, "/api/development/gm/actions",
                new { requestId = SocialFixture.Id(), action = "hero", key = id, value = 1 });
        }
        Assert.Equal(forms.Length, await fixture.Count("""
            SELECT COUNT(DISTINCT template_id) FROM summon_collection
            WHERE player_id=@p AND kind='hero' AND template_id IN ('c3073','c4073','c1107','c5016','c1109')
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
