using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Summon;
using Xunit;

public sealed class HeroReleaseB03SummonTests
{
    private static readonly string[] Heroes = ["c3001", "c3002", "c3003", "c3004", "c3005", "c3011", "c3012", "c3013", "c3014", "c3015"];
    private static readonly string[] Moonlight = ["c3004", "c3005", "c3014", "c3015"];
    private static readonly string[] Original49 =
    [
        "c1001", "c1002", "c1003", "c1004", "c1005", "c1006", "c1007", "c1008",
        "c1009", "c1010", "c1011", "c1012", "c1013", "c1014", "c1015", "c1016",
        "c1017", "c1018", "c1019", "c1020", "c1021", "c1022", "c1023", "c1024",
        "c1027", "c1028", "c1029", "c1031", "c1062",
        "c2022", "c2003", "c2004", "c2005", "c2006", "c2007", "c2008", "c2011", "c2012", "c2013",
        "c2017", "c2018", "c2020", "c2031", "c2032", "c2033", "c2035", "c2037", "c2047", "c2050"
    ];

    [Fact]
    public void B03WhitelistAddsExactlyTenOrdinaryHeroesAndPreservesTheOriginal49()
    {
        var config = Configuration();
        Assert.Equal(Original49.Concat(Heroes), config.Heroes.Take(Original49.Length + Heroes.Length));
        Assert.Equal(config.Heroes.Length, config.Heroes.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(7, config.WishlistSize);
        Assert.Equal(60, config.DevelopmentBooks);
        Assert.Equal(400, config.StorageCapacity);
        Assert.Equal(19, config.ResetHourUtc);
    }

    [Fact]
    public void B03SplitsOnlyTheOriginalThreeStarCovenantGroupTo41And4Point35Percent()
    {
        var banner = Configuration().Banners.Single(b => b.Id == "covenant");
        Assert.Equal(10000, banner.Groups.Sum(g => g.BasisPoints));
        Assert.Equal(new (string, int, string, decimal)[]
        {
            ("hero", 3, "elemental", 4100), ("hero", 3, "moonlight", 435),
            ("hero", 4, "elemental", 450), ("hero", 4, "moonlight", 50),
            ("hero", 5, "wish", 125), ("hero", 5, "moonlight", 15),
            ("artifact", 3, "all", 4000), ("artifact", 4, "all", 650), ("artifact", 5, "wish", 175)
        }, banner.Groups.Select(g => (g.Kind, g.Stars, g.Selection, g.BasisPoints)).ToArray());
        Assert.Equal(5, banner.BookmarksPerDraw);
        Assert.Equal(0, banner.PityMisses);
        Assert.True(banner.DailyFree && banner.AllowsEpicBookmarks && banner.UsesWishlist);
    }

    [Fact]
    public void B03DoesNotChangeTheExistingIseriaUpGroupsOrItsPityAndCost()
    {
        var banner = Configuration().Banners.Single(b => b.Id == "iseria");
        Assert.Equal("c1024", Assert.Single(banner.FeaturedHeroes!).HeroId);
        Assert.Equal("efr02", banner.FeaturedArtifact);
        Assert.Equal(120, banner.PityMisses);
        Assert.Equal(5, banner.BookmarksPerDraw);
        Assert.False(banner.UsesWishlist);
        Assert.Equal(new (string, int, string, decimal)[]
        {
            ("hero", 3, "elemental", 4125), ("hero", 4, "elemental", 450), ("hero", 5, "featured", 100),
            ("artifact", 3, "all", 4500), ("artifact", 4, "all", 650),
            ("artifact", 5, "featured", 105), ("artifact", 5, "other", 70)
        }, banner.Groups.Select(g => (g.Kind, g.Stars, g.Selection, g.BasisPoints)).ToArray());
    }

    [Theory]
    [InlineData("c3001")][InlineData("c3002")][InlineData("c3003")][InlineData("c3004")][InlineData("c3005")]
    [InlineData("c3011")][InlineData("c3012")][InlineData("c3013")][InlineData("c3014")][InlineData("c3015")]
    public void EachB03HeroHasARealPositiveCovenantSelectionRange(string hero)
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        Assert.Equal(3, catalog.HeroGrades[hero]);
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(b => b.Id == "covenant");
        var entries = catalog.Entries(banner, catalog.DefaultWishlist());
        var entry = Assert.Single(entries, e => e.Kind == "hero" && e.TemplateId == hero);
        Assert.True(entry.Weight > 0, hero);
        Assert.DoesNotContain(hero, catalog.WishHeroCandidates);
        int beginning = entries.TakeWhile(e => e.TemplateId != hero).Sum(e => e.Weight);
        foreach (int boundary in new[] { beginning, beginning + entry.Weight - 1 })
        {
            int misses = 0;
            Assert.Equal(hero, SummonCatalog.Select(entries, banner, ref misses, _ => boundary).TemplateId);
        }
    }

    [Fact]
    public void B03KeepsTotalProbabilityAndSevenSurvivingWishesWhileMakingMoonlightThreeStarsDrawable()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var prior = new SummonWishlist(["c1002", "c1006", "c1007", "c1009", "c1015", "c1016", "c1019"],
            catalog.WishArtifactCandidates.Take(7).ToArray());
        var restored = catalog.RestoreWishlist(prior);
        Assert.Equal(prior.Heroes, restored.Heroes);
        Assert.Equal(prior.Artifacts, restored.Artifacts);
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(b => b.Id == "covenant");
        var entries = catalog.Entries(banner, restored);
        var allMoonlightHeroes = BattleBatch02Tests.Catalog().heroes.Where(h => h.element == "light" || h.element == "dark").Select(h => h.id).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(e => e.Weight));
        Assert.Equal(100m, entries.Sum(e => e.Probability));
        Assert.Equal(41m, entries.Where(e => e.Kind == "hero" && e.Stars == 3 && !allMoonlightHeroes.Contains(e.TemplateId)).Sum(e => e.Probability));
        Assert.Equal(4.35m, entries.Where(e => e.Kind == "hero" && e.Stars == 3 && allMoonlightHeroes.Contains(e.TemplateId)).Sum(e => e.Probability));
        Assert.Equal(45.35m, entries.Where(e => e.Kind == "hero" && e.Stars == 3).Sum(e => e.Probability));
        Assert.Equal(5m, entries.Where(e => e.Kind == "hero" && e.Stars == 4).Sum(e => e.Probability));
        Assert.Equal(1.4m, entries.Where(e => e.Kind == "hero" && e.Stars == 5).Sum(e => e.Probability));
        Assert.Equal(48.25m, entries.Where(e => e.Kind == "artifact").Sum(e => e.Probability));
        Assert.Equal(Moonlight.Order(), entries.Where(e => e.Kind == "hero" && e.Stars == 3 &&
            Moonlight.Contains(e.TemplateId)).Select(e => e.TemplateId).Order());
        var up = Configuration().Banners.Single(b => b.Id == "iseria");
        Assert.DoesNotContain(catalog.Entries(up, restored), e => allMoonlightHeroes.Contains(e.TemplateId));
    }

    [MySqlFact]
    public async Task B03DrawsUseNormalTransactionsIdempotencyAndDistinctDuplicateHeroInstances()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, playerId) = await fixture.Guest();
        using var player = session;
        var config = Configuration();
        var baseline = config.Banners.Single(b => b.Id == "covenant");
        foreach (string hero in Heroes.Concat(new[] { Heroes[0] }))
        {
            var certain = baseline with
            {
                Id = "b03-release-fixture", FeaturedHero = hero, UsesWishlist = false,
                Groups = [new("hero", 3, "featured", 10000)]
            };
            var catalog = Catalog(config with { Banners = [certain] });
            var store = new SummonStore(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"), catalog, true, TimeProvider.System);
            var state = await store.Read(playerId, default);
            var banner = Assert.Single(state.Banners);
            var request = new SummonRequest(SocialFixture.Id(), banner.Id, banner.Revision, 1, "bookmarks");
            var receipt = await store.Draw(playerId, request, default);
            var reward = Assert.Single(receipt.Results);
            Assert.Equal(hero, reward.TemplateId);
            Assert.Equal("hero", reward.Kind);
            Assert.Equal(3, reward.Stars);
            var replay = await store.Draw(playerId, request, default);
            Assert.Equal(receipt.RequestId, replay.RequestId);
            Assert.Equal(receipt.Results, replay.Results);
        }
        var inventory = await InventoryTests.Read(player, default);
        var newHeroes = inventory.GetProperty("heroes").EnumerateArray()
            .Where(h => Heroes.Contains(h.GetProperty("templateId").GetString()!)).ToArray();
        Assert.Equal(11, newHeroes.Length);
        Assert.Equal(11, newHeroes.Select(h => h.GetProperty("instanceId").GetString()).Distinct().Count());
        Assert.Equal(2, newHeroes.Count(h => h.GetProperty("templateId").GetString() == Heroes[0]));
        foreach (string hero in Heroes.Skip(1))
            Assert.Single(newHeroes, h => h.GetProperty("templateId").GetString() == hero);
    }

    private static SummonConfiguration Configuration() => JsonSerializer.Deserialize<SummonConfiguration>(
        Resource("AstralOath.SummonBanners"), SummonCatalog.JsonOptions)!;
    private static SummonCatalog Catalog(SummonConfiguration config) => new(JsonSerializer.Serialize(config),
        Resource("AstralOath.BattleCatalog"), ArtifactCatalogReader.Load());
    private static string Resource(string name)
    {
        using var stream = typeof(SummonCatalog).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
