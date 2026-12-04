using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Summon;
using Xunit;

public sealed class HeroReleaseB02SummonTests
{
    private static readonly string[] Heroes = ["c2017", "c2018", "c2020", "c2031", "c2032", "c2033", "c2035", "c2037", "c2047", "c2050"];

    [Fact]
    public void B02EveryMoonlightHeroHasAnActualSelectableRange()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(x => x.Id == "covenant");
        var entries = catalog.Entries(banner, catalog.DefaultWishlist());
        foreach (string hero in Heroes)
        {
            var entry = Assert.Single(entries, x => x.TemplateId == hero);
            Assert.True(entry.Weight > 0, hero);
            Assert.DoesNotContain(hero, catalog.WishHeroCandidates);
            int boundary = entries.TakeWhile(x => x.TemplateId != hero).Sum(x => x.Weight);
            int misses = 0;
            Assert.Equal(hero, SummonCatalog.Select(entries, banner, ref misses, _ => boundary).TemplateId);
        }
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(x => x.Weight));
    }

    [Fact]
    public void B02KeepsTheOriginalBucketsAndSevenSurvivingWishes()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var prior = new SummonWishlist(["c1002", "c1006", "c1007", "c1009", "c1015", "c1016", "c1019"], catalog.WishArtifactCandidates.Take(7).ToArray());
        var restored = catalog.RestoreWishlist(prior);
        Assert.Equal(prior.Heroes, restored.Heroes);
        Assert.Equal(prior.Artifacts, restored.Artifacts);
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(x => x.Id == "covenant");
        Assert.Equal(10000, banner.Groups.Sum(x => x.BasisPoints));
        Assert.Equal(450, banner.Groups.Single(x => x.Kind == "hero" && x.Stars == 4 && x.Selection == "elemental").BasisPoints);
        Assert.Equal(50, banner.Groups.Single(x => x.Kind == "hero" && x.Stars == 4 && x.Selection == "moonlight").BasisPoints);
        Assert.Equal(15, banner.Groups.Single(x => x.Kind == "hero" && x.Stars == 5 && x.Selection == "moonlight").BasisPoints);
        var entries = catalog.Entries(banner, restored);
        Assert.Equal(100m, entries.Sum(x => x.Probability));
        Assert.Equal(45.35m, entries.Where(x => x.Kind == "hero" && x.Stars == 3).Sum(x => x.Probability));
        Assert.Equal(5m, entries.Where(x => x.Kind == "hero" && x.Stars == 4).Sum(x => x.Probability));
        Assert.Equal(1.4m, entries.Where(x => x.Kind == "hero" && x.Stars == 5).Sum(x => x.Probability));
        Assert.Equal(48.25m, entries.Where(x => x.Kind == "artifact").Sum(x => x.Probability));
    }

    [MySqlFact]
    public async Task EveryNewHeroDrawUsesTheNormalTransactionAndInventoryInstance()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, playerId) = await fixture.Guest();
        using var player = session;
        var rules = Configuration();
        var baseBanner = rules.Banners.Single(row => row.Id == "covenant");
        var grades = SummonCatalog.Load(ArtifactCatalogReader.Load()).HeroGrades;
        foreach (string hero in Heroes)
        {
            // Each isolated fixture makes this one hero certain. Live group weights stay in the tracked configuration.
            var fixedBanner = baseBanner with { Id = "release-fixture", FeaturedHero = hero, UsesWishlist = false,
                Groups = [new("hero", grades[hero], "featured", 10000)] };
            var catalog = Catalog(rules with { Banners = [fixedBanner] });
            var store = new SummonStore(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"), catalog, true, TimeProvider.System);
            var state = await store.Read(playerId, default);
            var banner = Assert.Single(state.Banners);
            var request = new SummonRequest(SocialFixture.Id(), banner.Id, banner.Revision, 1, "bookmarks");
            var receipt = await store.Draw(playerId, request, default);
            var reward = Assert.Single(receipt.Results);
            Assert.Equal(hero, reward.TemplateId);
            Assert.Equal("hero", reward.Kind);
            Assert.Equal(grades[hero], reward.Stars);
            Assert.Equal(receipt.RequestId, (await store.Draw(playerId, request, default)).RequestId);
        }
        var inventory = await InventoryTests.Read(player, default);
        foreach (string hero in Heroes)
            Assert.Single(inventory.GetProperty("heroes").EnumerateArray(), row => row.GetProperty("templateId").GetString() == hero);
    }

    private static SummonConfiguration Configuration() => JsonSerializer.Deserialize<SummonConfiguration>(Resource("AstralOath.SummonBanners"), SummonCatalog.JsonOptions)!;
    private static SummonCatalog Catalog(SummonConfiguration rules) => new(JsonSerializer.Serialize(rules), Resource("AstralOath.BattleCatalog"), ArtifactCatalogReader.Load());
    private static string Resource(string name)
    {
        using var stream = typeof(SummonCatalog).Assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
