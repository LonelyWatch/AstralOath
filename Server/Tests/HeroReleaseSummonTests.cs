using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Summon;
using Xunit;

public sealed class HeroReleaseSummonTests
{
    private static readonly string[] Heroes = ["c2022", "c2003", "c2004", "c2005", "c2006", "c2007", "c2008", "c2011", "c2012", "c2013"];

    [Fact]
    public void CovenantCanActuallySelectEveryReleasedHero()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        Assert.Contains("c2022", catalog.WishHeroCandidates);
        var defaults = catalog.DefaultWishlist();
        var wishes = catalog.ValidateWishlist(new(defaults.Heroes![1..].Append("c2022").ToArray(), defaults.Artifacts));
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(row => row.Id == "covenant");
        var entries = catalog.Entries(banner, wishes);
        foreach (string hero in Heroes)
        {
            var entry = Assert.Single(entries, row => row.TemplateId == hero);
            Assert.True(entry.Weight > 0, hero);
            int boundary = entries.TakeWhile(row => row.TemplateId != hero).Sum(row => row.Weight);
            int misses = 0;
            Assert.Equal(hero, SummonCatalog.Select(entries, banner, ref misses, _ => boundary).TemplateId);
        }
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(row => row.Weight));
    }

    [Fact]
    public void AddingTheReleasePreservesSevenSurvivingWishesAndCategoryTotals()
    {
        var rules = Configuration();
        var current = Catalog(rules);
        var previous = new SummonWishlist(current.WishHeroCandidates.Except(Heroes).Take(7).ToArray(),
            current.WishArtifactCandidates.Take(7).ToArray());
        var wishes = current.RestoreWishlist(previous);
        Assert.Equal(previous.Heroes, wishes.Heroes);
        Assert.Equal(previous.Artifacts, wishes.Artifacts);
        Assert.Equal(previous.Heroes, current.DefaultWishlist().Heroes);
        Assert.Equal(7, wishes.Heroes!.Length);
        Assert.Equal(7, wishes.Artifacts!.Length);
        var banner = current.Active(DateTimeOffset.UtcNow).Single(row => row.Id == "covenant");
        var entries = current.Entries(banner, wishes);
        Assert.Equal(100m, entries.Sum(row => row.Probability));
        Assert.Equal(45.35m, entries.Where(row => row.Kind == "hero" && row.Stars == 3).Sum(row => row.Probability));
        Assert.Equal(5m, entries.Where(row => row.Kind == "hero" && row.Stars == 4).Sum(row => row.Probability));
        var fourStarGroups = banner.Groups.Where(row => row.Kind == "hero" && row.Stars == 4).ToDictionary(row => row.Selection);
        Assert.Equal(450, fourStarGroups["elemental"].BasisPoints);
        Assert.Equal(50, fourStarGroups["moonlight"].BasisPoints);
        Assert.Equal(1.4m, entries.Where(row => row.Kind == "hero" && row.Stars == 5).Sum(row => row.Probability));
        Assert.Equal(48.25m, entries.Where(row => row.Kind == "artifact").Sum(row => row.Probability));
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
