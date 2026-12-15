using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Summon;
using Xunit;

[Collection("Dungeon squads")]
public sealed class SummonPickupTests
{
    private static readonly DateTimeOffset Opens = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(SummonCatalog).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }

    private static JsonNode Mixed()
    {
        var config = JsonNode.Parse(Resource("AstralOath.SummonBanners"))!;
        config["banners"]!.AsArray().Add(JsonNode.Parse("""
            {
              "id": "mixed", "title": "测试召唤", "bookmarksPerDraw": 5, "pityMisses": 2,
              "startUtc": "2027-01-01T08:00:00+08:00", "endUtc": "2027-01-03T00:00:00Z",
              "featuredHeroes": [
                {"heroId": "c2011", "skillId": "c2011.s1", "background": "garden"},
                {"heroId": "c1001"},
                {"heroId": "c5050", "background": "arena"}
              ],
              "groups": [
                {"kind":"hero","selection":"featured","basisPoints":150},
                {"kind":"hero","selection":"moonlight","stars":4,"basisPoints":100},
                {"kind":"hero","selection":"elemental","stars":3,"basisPoints":9750}
              ]
            }
            """));
        return config;
    }

    private static JsonNode Event(JsonNode config) => config["banners"]![3]!;
    private static SummonCatalog Catalog(JsonNode input) =>
        new(input.ToJsonString(), Resource("AstralOath.BattleCatalog"), ArtifactCatalogReader.Load());

    [Fact]
    public void MixedPickupUsesRealGradesWithoutChangingCovenantOrDoubleCountingCandidates()
    {
        var catalog = Catalog(Mixed());
        Assert.DoesNotContain(catalog.Active(Opens.AddTicks(-1)), b => b.Id == "mixed");
        Assert.Equal(Opens, catalog.NextBannerChangeUtc(Opens.AddTicks(-1)));
        Assert.Equal(Opens.AddDays(2), catalog.NextBannerChangeUtc(Opens));
        Assert.Null(catalog.NextBannerChangeUtc(Opens.AddDays(2)));
        var active = catalog.Active(Opens);
        var current = Assert.Single(active, b => b.Id == "mixed");
        Assert.Equal("c2011", current.FeaturedHero);
        Assert.DoesNotContain(catalog.Active(Opens.AddDays(2)), b => b.Id == "mixed");
        var entries = catalog.Entries(current, catalog.DefaultWishlist());
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(e => e.Weight));
        Assert.Equal(entries.Length, entries.Select(e => e.TemplateId).Distinct().Count());
        Assert.Equal(new[] { 3, 4, 5 }, entries.Where(e => e.Featured).Select(e => e.Stars).Order());
        foreach (var id in new[] { "c1001", "c2011", "c5050" })
        {
            var entry = Assert.Single(entries, e => e.TemplateId == id);
            Assert.True(entry.Featured);
            Assert.Equal(.5m, entry.Probability);
            int misses = 1;
            int offset = entries.TakeWhile(e => e.TemplateId != id).Sum(e => e.Weight);
            Assert.Equal(id, SummonCatalog.Select(entries, current, ref misses, _ => offset).TemplateId);
            Assert.Equal(0, misses);
        }

        var covenant = Assert.Single(active, b => b.Id == "covenant");
        Assert.DoesNotContain(catalog.Entries(covenant, catalog.DefaultWishlist()), e => e.TemplateId == "c5050");
        Assert.DoesNotContain("c5050", catalog.WishHeroCandidates);
    }

    [Fact]
    public void GuaranteeUsesOnlyTheCombinedFeaturedHeroWeight()
    {
        var banner = SummonCatalog.Load(ArtifactCatalogReader.Load()).Active(Opens).Single(b => b.Id == "ravi");
        SummonEntry[] entries = [
            new("artifact", "efw01", 5, 200000, 2m, true),
            new("hero", "c2011", 4, 50000, .5m, true),
            new("hero", "c1001", 3, 9650000, 96.5m, false),
            new("hero", "c1019", 5, 100000, 1m, true)
        ];
        int misses = banner.PityMisses - 1;
        Assert.Equal("efw01", SummonCatalog.Select(entries, banner, ref misses, _ => 0).TemplateId);
        Assert.Equal(banner.PityMisses, misses);
        foreach (int roll in new[] { 0, 49999, 50000, 149999 })
        {
            misses = banner.PityMisses;
            var guaranteed = SummonCatalog.Select(entries, banner, ref misses, limit =>
            {
                Assert.Equal(150000, limit);
                return roll;
            });
            Assert.Equal(roll < 50000 ? "c2011" : "c1019", guaranteed.TemplateId);
            Assert.Equal(0, misses);
        }
    }

    [Fact]
    public void AClosedFeatureKeepsTheWholeOfferUnavailable()
    {
        var config = Mixed();
        Event(config)["featuredHeroes"]![2]!["heroId"] = "c1034";
        var catalog = Catalog(config);
        Assert.DoesNotContain(catalog.Active(Opens), b => b.Id == "mixed");
        Assert.Null(catalog.NextBannerChangeUtc(Opens.AddTicks(-1)));
        Assert.Contains(catalog.Active(Opens), b => b.Id == "covenant");
    }

    [Theory]
    [InlineData("heroId", "c2011")]
    [InlineData("heroId", "unknown")]
    [InlineData("skillId", "c1019.s1")]
    [InlineData("skillId", "c5050.s2")]
    [InlineData("skillId", "c5050.s4")]
    [InlineData("background", "../forest")]
    [InlineData("poster", "unknown")]
    public void RejectInvalidTargetsOrPresentationKeys(string field, string value)
    {
        var config = Mixed();
        Event(config)["featuredHeroes"]![2]![field] = value;
        Assert.Throws<InvalidDataException>(() => Catalog(config));
    }

    [Fact]
    public void MultiHeroBannerMustHaveAPositiveRateForEveryTarget()
    {
        var config = Mixed();
        Event(config)["groups"]![0]!["stars"] = 5;
        Assert.Throws<InvalidDataException>(() => Catalog(config));
    }

    [Fact]
    public void ScheduleAndPreviewsUseTheSameConfigurationAsTheDraw()
    {
        var config = Mixed();
        var catalog = Catalog(config);
        var banner = catalog.Active(Opens).Single(b => b.Id == "mixed");
        var first = catalog.Revision(banner, catalog.DefaultWishlist());
        Event(config)["featuredHeroes"]![0]!["background"] = "forest";
        var edited = Catalog(config);
        Assert.NotEqual(first, edited.Revision(edited.Active(Opens).Single(b => b.Id == "mixed"), edited.DefaultWishlist()));
    }

    [Fact]
    public void PityDependsOnTheEventAndUnorderedHeroesAndPreservesLegacyAccounts()
    {
        var config = Mixed();
        var current = Catalog(config);
        var date = new DateTimeOffset(2026, 11, 20, 0, 0, 0, TimeSpan.Zero);
        var iseria = current.Active(date).Single(b => b.Id == "iseria");
        var legacy = config["banners"]![1]!.AsObject();
        legacy.Remove("featuredHeroes");
        legacy["featuredHero"] = "c1024";
        var previous = Catalog(config).Active(date).Single(b => b.Id == "iseria");
        Assert.Equal("c1024.s3", Assert.Single(previous.FeaturedHeroes!).SkillId);
        Assert.Equal(SummonStore.PityKey(iseria), SummonStore.PityKey(previous));

        string key = SummonStore.PityKey(current.Active(Opens).Single(b => b.Id == "mixed"));
        var list = Event(config)["featuredHeroes"]!.AsArray();
        var first = list[0];
        list.RemoveAt(0);
        list.Add(first);
        Assert.Equal(key, Key());
        list.RemoveAt(0);
        Assert.NotEqual(key, Key());
        list.Add(new JsonObject { ["heroId"] = "c1001" });
        Event(config)["startUtc"] = "2026-12-31T00:00:00Z";
        Assert.NotEqual(key, Key());

        string Key() => SummonStore.PityKey(Catalog(config).Active(Opens).Single(b => b.Id == "mixed"));
    }

    [Fact]
    public void GradeGroupsCanChooseTheirOwnShareOfTheChanceAndGuarantee()
    {
        var config = Mixed();
        Event(config)["groups"] = JsonNode.Parse("""
            [
              {"kind":"hero","selection":"featured","stars":3,"basisPoints":6000},
              {"kind":"hero","selection":"featured","stars":4,"basisPoints":3000},
              {"kind":"hero","selection":"featured","stars":5,"basisPoints":1000}
            ]
            """);
        var catalog = Catalog(config);
        var banner = catalog.Active(Opens).Single(b => b.Id == "mixed");
        var entries = catalog.Entries(banner, catalog.DefaultWishlist());
        Assert.Equal(new decimal[] { 60, 30, 10 }, entries.Select(e => e.Probability));
        Assert.All(entries, e => Assert.True(e.Featured));
        Assert.Equal(new[] { "c1001", "c2011", "c5050" }, entries.Select(e => e.TemplateId));
        int misses = banner.PityMisses;
        Assert.Equal("c2011", SummonCatalog.Select(entries, banner, ref misses, _ => 6000000).TemplateId);
        Assert.Equal(0, misses);
    }

    [MySqlFact]
    public async Task MixedOfferSharesItsPreviewWithTheIssuedHeroAndCanOnlyBeReplayedAfterClosing()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, player) = await fixture.Guest();
        using var client = session;
        var config = Mixed();
        Event(config)["groups"] = JsonNode.Parse("""[{"kind":"hero","selection":"featured","basisPoints":10000}]""");
        var clock = new TestClock();
        var store = new SummonStore(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"), Catalog(config), true, clock);
        var before = await store.Read(player, default);
        Assert.Equal(Opens, before.NextBannerChangeUtc);
        Assert.DoesNotContain(before.Banners, b => b.Id == "mixed");
        clock.Now = Opens;
        var state = await store.Read(player, default);
        var wire = JsonSerializer.SerializeToElement(state, SummonCatalog.JsonOptions);
        Assert.Equal(Opens.AddDays(2), wire.GetProperty("nextBannerChangeUtc").GetDateTimeOffset());
        var active = wire.GetProperty("banners").EnumerateArray();
        var offer = Assert.Single(active, b => b.GetProperty("id").GetString() == "mixed");
        Assert.Equal("c2011", offer.GetProperty("featuredHero").GetString());
        var features = offer.GetProperty("featuredHeroes");
        Assert.Equal(3, features.GetArrayLength());
        Assert.Equal("c2011.s1", features[0].GetProperty("skillId").GetString());
        Assert.Equal("garden", features[0].GetProperty("background").GetString());
        Assert.Equal("c1001.s3", features[1].GetProperty("skillId").GetString());
        Assert.Equal("forest", features[1].GetProperty("background").GetString());
        Assert.Equal("hero", features[2].GetProperty("poster").GetString());
        var banner = Assert.Single(state.Banners, b => b.Id == "mixed");
        var request = new SummonRequest(SocialFixture.Id(), banner.Id, banner.Revision, 1, "bookmarks");
        var receipt = await store.Draw(player, request, default);
        var reward = Assert.Single(receipt.Results);
        var target = Assert.Single(banner.Entries, e => e.TemplateId == reward.TemplateId);
        Assert.True(target.Featured);
        Assert.Equal(target.Stars, reward.Stars);
        var inventory = await InventoryTests.Read(client, default);
        var owned = Assert.Single(inventory.GetProperty("heroes").EnumerateArray(),
            h => h.GetProperty("instanceId").GetString() == reward.InstanceId);
        Assert.Equal(reward.TemplateId, owned.GetProperty("templateId").GetString());

        clock.Now = Opens.AddDays(2);
        var replay = await store.Draw(player, request, default);
        Assert.Equal(receipt.Results, replay.Results);
        var problem = await Assert.ThrowsAsync<EntryProblem>(() =>
            store.Draw(player, request with { RequestId = SocialFixture.Id() }, default));
        Assert.Equal("banner_unavailable", problem.Code);
        var closed = await store.Read(player, default);
        Assert.Equal(state.Bookmarks - banner.BookmarksPerDraw, closed.Bookmarks);
        Assert.DoesNotContain(closed.Banners, b => b.Id == "mixed");
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now = Opens.AddTicks(-1);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
