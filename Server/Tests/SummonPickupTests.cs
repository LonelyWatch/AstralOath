using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Summon;
using MySqlConnector;
using Xunit;

[Collection("Dungeon squads")]
public sealed class SummonPickupTests
{
    private static readonly DateTimeOffset Opens = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>无参数，返回 void。验证两周双普通 UP 的时间、各池独立保底、誓约排除和旧愿望单保留，光暗排期不变。</summary>
    [Fact]
    public void TwoWeekPickupsKeepPolitisOutOfCovenantAndPreserveMystic()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var from = new DateTimeOffset(2026, 12, 25, 16, 0, 0, TimeSpan.Zero);
        var end = from.AddDays(14);
        Assert.DoesNotContain("c1112", catalog.WishHeroCandidates);
        Assert.DoesNotContain("c1112", catalog.HeroTicketCandidates());
        Assert.Contains("c1027", catalog.WishHeroCandidates);
        var wishes = catalog.DefaultWishlist();
        var stale = wishes with { Heroes = ["c1112", ..wishes.Heroes!.Skip(1)] };
        var restored = catalog.RestoreWishlist(stale);
        Assert.All(stale.Heroes!.Skip(1), id => Assert.Contains(id, restored.Heroes!));
        Assert.DoesNotContain("c1112", restored.Heroes!);
        Assert.Equal(7, restored.Heroes!.Length);
        Assert.Throws<EntryProblem>(() => catalog.ValidateWishlist(stale));
        Assert.Equal(end, catalog.NextBannerChangeUtc(from));
        Assert.Contains(catalog.Active(from.AddTicks(-1)), b => b.Id == "ravi");
        foreach (var time in new[] { from, end.AddTicks(-1) })
        {
            var active = catalog.Active(time);
            var covenant = active.Single(b => b.Id == "covenant");
            Assert.DoesNotContain(catalog.Entries(covenant, stale), x => x.TemplateId == "c1112");
            var mystic = catalog.Entries(active.Single(b => b.Id == "moonlight"), wishes);
            Assert.DoesNotContain(mystic, x => x.TemplateId == "c1112");
            Assert.Contains(mystic, x => x.TemplateId == "c1067" && !x.Featured);
            Assert.Equal(new[] { "c2049", "c2036" }, active.Single(b => b.Id == "moonlight").FeaturedHeroes!.Select(h => h.HeroId));
            var pools = active.Where(b => b.Id is "politis" or "charles").ToArray();
            Assert.DoesNotContain(active, b => b.Id == "ravi");
            Assert.Equal(2, pools.Length);
            Assert.NotEqual(SummonStore.PityKey(pools[0]), SummonStore.PityKey(pools[1]));
            foreach (var pool in pools)
            {
                Assert.Equal(from, pool.StartUtc);
                Assert.Equal(end, pool.EndUtc);
                var up = Assert.Single(catalog.Entries(pool, restored), x => x.Featured && x.Kind == "hero");
                Assert.Equal(pool.Id == "politis" ? "c1112" : "c1027", up.TemplateId);
            }
        }
        Assert.DoesNotContain(catalog.Active(end), b => b.Id is "politis" or "charles");
        Assert.Contains(catalog.Active(end), b => b.Id == "galaxy");
    }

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

    private static JsonNode Event(JsonNode config) => config["banners"]!.AsArray()
        .Single(b => b!["id"]!.GetValue<string>() == "mixed")!;
    private static SummonCatalog Catalog(JsonNode input) =>
        new(input.ToJsonString(), Resource("AstralOath.BattleCatalog"), ArtifactCatalogReader.Load());

    [Fact]
    public void MixedPickupUsesRealGradesWithoutChangingCovenantOrDoubleCountingCandidates()
    {
        var catalog = Catalog(Mixed());
        Assert.DoesNotContain(catalog.Active(Opens.AddTicks(-1)), b => b.Id == "mixed");
        Assert.Equal(Opens, catalog.NextBannerChangeUtc(Opens.AddTicks(-1)));
        Assert.Equal(Opens.AddDays(2), catalog.NextBannerChangeUtc(Opens));
        var standard = SummonCatalog.Load(ArtifactCatalogReader.Load());
        Assert.Equal(standard.NextBannerChangeUtc(Opens.AddDays(2)), catalog.NextBannerChangeUtc(Opens.AddDays(2)));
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
        var banner = SummonCatalog.Load(ArtifactCatalogReader.Load()).Active(Opens.AddDays(-10)).Single(b => b.Id == "ravi");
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
        var standard = SummonCatalog.Load(ArtifactCatalogReader.Load());
        Assert.Equal(standard.NextBannerChangeUtc(Opens.AddTicks(-1)), catalog.NextBannerChangeUtc(Opens.AddTicks(-1)));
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

    private static SummonStore SingleHeroOffer(string template)
    {
        var config = Mixed();
        Event(config)["featuredHeroes"] = new JsonArray(new JsonObject { ["heroId"] = template });
        Event(config)["groups"] = JsonNode.Parse("""[{"kind":"hero","selection":"featured","basisPoints":10000}]""");
        return new SummonStore(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"), Catalog(config), true,
            new TestClock { Now = Opens });
    }

    private static async Task Transfer(HttpClient client, string instance) =>
        await SocialFixture.Post(client, "/api/inventory/heroes/actions",
            new { requestId = SocialFixture.Id(), kind = "transfer", enabled = false, instanceIds = new[] { instance } });

    [MySqlFact]
    public async Task ReacquiringTransferredStarterNeverDisplaysNew()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, player) = await fixture.Guest();
        using var client = session;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        await Transfer(client, ids[0]);
        var store = SingleHeroOffer("c1001");
        var banner = Assert.Single((await store.Read(player, default)).Banners, b => b.Id == "mixed");
        var request = new SummonRequest(SocialFixture.Id(), banner.Id, banner.Revision, 1, "bookmarks");
        var result = Assert.Single((await store.Draw(player, request, default)).Results);
        Assert.Equal("c1001", result.TemplateId);
        Assert.NotEqual(ids[0], result.InstanceId);
        Assert.False(result.IsNew);
        Assert.Equal(result, Assert.Single((await store.Draw(player, request, default)).Results));
    }

    [MySqlFact]
    public async Task TransferRegistersStarterBeforeRemovingTheLastOwnedCopy()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, player) = await fixture.Guest();
        using var client = session;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        await SocialFixture.Get(client, "/api/summon");
        await Transfer(client, ids[0]);
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM summon_collection WHERE player_id=@p AND realm_id='undying-memory' AND kind='hero' AND template_id='c1001'", player));
    }

    [MySqlFact]
    public async Task TransferredWishHeroRemainsAcquiredEvenWithLegacyMissingCollection()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, player) = await fixture.Guest();
        using var client = session;
        static string[] Acquired(SummonState state) => JsonSerializer.SerializeToElement(state, SummonCatalog.JsonOptions)
            .GetProperty("acquiredWishIds").EnumerateArray().Select(x => x.GetString()!).ToArray();
        var template = (await SocialFixture.Get(client, "/api/summon")).GetProperty("wishHeroCandidates")[0].GetString()!;
        var store = SingleHeroOffer(template);
        var initial = await store.Read(player, default);
        Assert.DoesNotContain(template, initial.OwnedWishIds);
        var banner = Assert.Single(initial.Banners, b => b.Id == "mixed");
        var request = new SummonRequest(SocialFixture.Id(), banner.Id, banner.Revision, 1, "bookmarks");
        var first = Assert.Single((await store.Draw(player, request, default)).Results);
        Assert.True(first.IsNew);
        Assert.Contains(template, (await store.Read(player, default)).OwnedWishIds);
        await Transfer(client, first.InstanceId);
        var after = await store.Read(player, default);
        Assert.DoesNotContain(template, after.OwnedWishIds);
        Assert.Contains(template, Acquired(after));

        // Reproduce a legacy transfer without a matching collection row in this isolated fixture.
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var legacy = new MySqlCommand("""
            DELETE FROM summon_collection WHERE player_id=@p AND realm_id='undying-memory' AND kind='hero' AND template_id=@id
            """, db);
        legacy.Parameters.AddWithValue("@p", player);
        legacy.Parameters.AddWithValue("@id", template);
        Assert.Equal(1, await legacy.ExecuteNonQueryAsync());
        Assert.Contains(template, Acquired(await store.Read(player, default)));
        var second = Assert.Single((await store.Draw(player, request with { RequestId = SocialFixture.Id() }, default)).Results);
        Assert.False(second.IsNew);
        var (other, otherPlayer) = await fixture.Guest();
        using var otherClient = other;
        Assert.DoesNotContain(template, Acquired(await store.Read(otherPlayer, default)));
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

    [Fact]
    public void MoonlightUsesExactHalfBasisPointsAndItsOwnGuarantee()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var banner = Assert.Single(catalog.Active(Opens), b => b.Id == "moonlight");
        Assert.Equal(50, banner.BookmarksPerDraw);
        Assert.Equal(200, banner.PityMisses);
        Assert.False(banner.DailyFree || banner.AllowsEpicBookmarks || banner.UsesWishlist);
        Assert.Equal(new[] { "c2049", "c2036" }, banner.FeaturedHeroes!.Select(x => x.HeroId));
        var pickup = banner.FeaturedHeroes![0];
        Assert.Equal("c2049", pickup.HeroId);
        Assert.Equal("c2049.s3", pickup.SkillId);
        var entries = catalog.Entries(banner, catalog.DefaultWishlist());
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(e => e.Weight));
        var target = Assert.Single(entries, e => e.Featured && e.Stars == 5);
        var four = Assert.Single(entries, e => e.Featured && e.Stars == 4);
        Assert.Equal(("hero", "c2036", .9m), (four.Kind, four.TemplateId, four.Probability));
        Assert.Equal(("hero", "c2049", 5, .625m), (target.Kind, target.TemplateId, target.Stars, target.Probability));
        Assert.Equal(.625m, entries.Where(e => !e.Featured && e.Kind == "hero" && e.Stars == 5).Sum(e => e.Probability));
        int misses = 199;
        int fourRoll = entries.TakeWhile(e => e != four).Sum(e => e.Weight);
        Assert.Equal(four, SummonCatalog.Select(entries, banner, ref misses, _ => fourRoll));
        Assert.Equal(200, misses);
        Assert.Equal(target, SummonCatalog.Select(entries, banner, ref misses, _ => throw new InvalidOperationException()));
        Assert.Equal(0, misses);
    }

    [Fact]
    public void MysticPaymentFollowsEditedBannerAndExactWindowInsteadOfHardcodedBannerId()
    {
        var config = Mixed();
        var source = Event(config);
        source["payment"] = "mystic_medals";
        source["bookmarksPerDraw"] = 35;
        var catalog = Catalog(config);
        Assert.DoesNotContain(catalog.Active(Opens.AddTicks(-1)), b => b.Id == "mixed");
        var banner = Assert.Single(catalog.Active(Opens), b => b.Id == "mixed");
        Assert.Equal("mystic_medals", banner.Payment);
        Assert.Equal(35, banner.BookmarksPerDraw);
        Assert.Equal(3, banner.FeaturedHeroes!.Length);
        Assert.DoesNotContain(catalog.Active(Opens.AddDays(2)), b => b.Id == "mixed");
        source["payment"] = "bookmarks";
        var changed = Catalog(config);
        var edited = changed.Active(Opens).Single(b => b.Id == "mixed");
        Assert.NotEqual(catalog.Revision(banner, catalog.DefaultWishlist()), changed.Revision(edited, changed.DefaultWishlist()));
    }

    [Fact]
    public void ProbabilitiesMustMapToExactIntegerWeightsWithoutLoss()
    {
        var config = Mixed();
        var groups = Event(config)["groups"]!;
        groups[0]!["basisPoints"] = 150.0001m;
        groups[1]!["basisPoints"] = 99.9999m;
        Assert.Throws<InvalidDataException>(() => Catalog(config));
    }

    [Theory]
    [InlineData("galaxy_bookmarks", "")]
    [InlineData("mystic_medals", "allowsEpicBookmarks")]
    [InlineData("mystic_medals", "dailyFree")]
    [InlineData("mystic_medals", "usesWishlist")]
    public void UnknownOrMixedPaymentCannotBePublished(string payment, string option)
    {
        var config = Mixed();
        Event(config)["payment"] = payment;
        if (option != "") Event(config)[option] = true;
        Assert.Throws<InvalidDataException>(() => Catalog(config));
    }

    [MySqlFact]
    public async Task MoonlightRejectsCurrencySwapsAndChargesOnlyOneMedalTransactionPerRequest()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, player) = await fixture.Guest();
        using var client = session;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = deadline.Token;
        string db = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var clock = new TestClock { Now = Opens };
        var store = new SummonStore(db, catalog, true, clock);
        var state = await store.Read(player, ct);
        var offer = Assert.Single(state.Banners, b => b.Id == "moonlight");
        var ordinary = Assert.Single(state.Banners, b => b.Id == "politis");
        Assert.Equal("mystic_medals", Wire(offer).GetProperty("payment").GetString());
        Assert.Equal("bookmarks", Wire(ordinary).GetProperty("payment").GetString());
        var request = new SummonRequest(SocialFixture.Id(), offer.Id, offer.Revision, 1, "mystic_medals");
        await Reject(request, "insufficient_bookmarks");
        foreach (var payment in new[] { "free", "bookmarks", "epic_bookmarks" })
            await Reject(request with { Payment = payment }, "invalid_payment");

        await store.DevelopmentGm(player, new(SocialFixture.Id(), "set", "mysticMedals", 550),
            new(db), ct);
        await Reject(request with { BannerId = ordinary.Id, Revision = ordinary.Revision }, "invalid_payment");
        await using var connection = new MySqlConnection(db);
        await connection.OpenAsync(ct);
        using var seed = new MySqlCommand("""
            INSERT INTO summon_pity (player_id,realm_id,banner_id,misses)
            VALUES (@p,'undying-memory',@moon,200),(@p,'undying-memory',@up,37)
            """, connection);
        seed.Parameters.AddWithValue("@p", player);
        seed.Parameters.AddWithValue("@moon", SummonStore.PityKey(catalog.Active(Opens).Single(b => b.Id == offer.Id)));
        seed.Parameters.AddWithValue("@up", SummonStore.PityKey(catalog.Active(Opens).Single(b => b.Id == ordinary.Id)));
        await seed.ExecuteNonQueryAsync(ct);

        var parallel = await Task.WhenAll(store.Draw(player, request, ct), store.Draw(player, request, ct));
        var first = parallel[0];
        Assert.Equal(first.Results, parallel[1].Results);
        Assert.Equal("c2049", Assert.Single(first.Results).TemplateId);
        Assert.Equal((50, 0), (first.Cost, first.Misses));
        Assert.Equal(500, Wire(first).GetProperty("mysticMedals").GetInt32());
        var batch = await store.Draw(player, request with { RequestId = SocialFixture.Id(), Count = 10 }, ct);
        Assert.Equal(10, batch.Results.Length);
        Assert.Equal(500, batch.Cost);
        Assert.Equal(0, Wire(batch).GetProperty("mysticMedals").GetInt32());
        Assert.Equal(500, Wire(await store.Recover(player, request.RequestId, ct)).GetProperty("mysticMedals").GetInt32());
        await Reject(request with { RequestId = SocialFixture.Id() }, "insufficient_bookmarks");
        var current = await store.Read(player, ct);
        Assert.Equal(0, current.MysticMedals);
        Assert.Equal((state.Bookmarks, state.EpicBookmarks, state.GalaxyBookmarks, state.FreeAvailable),
            (current.Bookmarks, current.EpicBookmarks, current.GalaxyBookmarks, current.FreeAvailable));
        Assert.Equal(37, current.Banners.Single(b => b.Id == ordinary.Id).Misses);
        Assert.Equal(batch.Misses, current.Banners.Single(b => b.Id == offer.Id).Misses);
        Assert.Equal(2, await fixture.Count("""
            SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='mystic_medals'
              AND ((amount=-50 AND balance_after=500) OR (amount=-500 AND balance_after=0))
            """, player));

        async Task Reject(SummonRequest attempt, string error)
        {
            var problem = await Assert.ThrowsAsync<EntryProblem>(() => store.Draw(player, attempt, ct));
            Assert.Equal(error, problem.Code);
        }
        static JsonElement Wire<T>(T value) => JsonSerializer.SerializeToElement(value, SummonCatalog.JsonOptions);
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now = Opens.AddTicks(-1);
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
