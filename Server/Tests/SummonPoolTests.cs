using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Summon;
using MySqlConnector;
using Xunit;

[Collection("Dungeon squads")]
public sealed class SummonPoolTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static string Database => Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(SummonCatalog).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }

    private static SummonCatalog Catalog(params string[] alternatives)
    {
        var config = JsonNode.Parse(Resource("AstralOath.SummonBanners"))!;
        var banner = config["banners"]!.AsArray().Single(x => x!["id"]!.GetValue<string>() == "moonlight")!;
        foreach (var id in alternatives)
            banner["featuredHeroes"]!.AsArray().Add(new JsonObject { ["heroId"] = id });
        return new SummonCatalog(config.ToJsonString(), Resource("AstralOath.BattleCatalog"), ArtifactCatalogReader.Load());
    }

    [Fact]
    public void MultipleOptionsNeverDiluteTheTwoSelectedRates()
    {
        var catalog = Catalog("c2019", "c2011");
        var banner = catalog.Active(Now).Single(x => x.Id == "moonlight");
        Assert.Equal(4, banner.FeaturedHeroes!.Length);
        var entries = catalog.Entries(banner, catalog.DefaultWishlist());
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(e => e.Weight));
        Assert.Equal(.625m, entries.Single(e => e.TemplateId == "c2049").Probability);
        Assert.Equal(.9m, entries.Single(e => e.TemplateId == "c2036").Probability);
        Assert.DoesNotContain(entries, e => e.TemplateId is "c2019" or "c2011");
    }

    [Theory]
    [InlineData("c1019")]
    [InlineData("c3001")]
    public void SelectableOffersRejectNonMoonlightAndInvalidGrades(string id) =>
        Assert.Throws<InvalidDataException>(() => Catalog(id));

    // 作用：校验月光召唤与神秘召唤的名称、月光召唤费用和入池英雄。
    // 参数：无。返回值：void，无返回值，断言不符时测试失败。
    [Fact]
    public void GalaxyContainsOnlyEligibleMoonlightHeroes()
    {
        var catalog = Catalog();
        var banner = Assert.Single(catalog.Active(Now), x => x.Id == "galaxy");
        Assert.Equal("月光召唤", banner.Title);
        Assert.Equal("神秘召唤", Assert.Single(catalog.Active(Now), x => x.Id == "moonlight").Title);
        Assert.Equal(("galaxy_bookmarks", 5, 0), (banner.Payment, banner.BookmarksPerDraw, banner.PityMisses));
        var entries = catalog.Entries(banner, catalog.DefaultWishlist());
        var covenant = catalog.Active(Now).Single(x => x.Id == "covenant");
        var moonlight = catalog.Entries(covenant with { Groups = [
            new("hero", 3, "moonlight", 7000), new("hero", 4, "moonlight", 2750),
            new("hero", 5, "moonlight", 250)
        ] }, catalog.DefaultWishlist());
        Assert.Equal(moonlight.OrderBy(e => e.TemplateId), entries.OrderBy(e => e.TemplateId));
    }

    [MySqlFact]
    public async Task SingletonSelectionCanOnlyConfirmItsOwnHeroes()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, _) = await fixture.Guest();
        using var http = client;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var state = await http.GetFromJsonAsync<JsonElement>("/api/summon", ct);
        var offer = state.GetProperty("banners").EnumerateArray().Single(b => b.GetProperty("id").GetString() == "moonlight");
        var revision = offer.GetProperty("revision").GetString();
        Assert.Equal("c2049", offer.GetProperty("selectedFive").GetString());
        Assert.Equal("c2036", offer.GetProperty("selectedFour").GetString());
        Assert.Equal(new[] { 5, 4 }, offer.GetProperty("featuredHeroes").EnumerateArray().Select(h => h.GetProperty("stars").GetInt32()));
        foreach (string heroId in new[] { "c2036", "c2049", "c2019", "c2011" })
        {
            using var response = await http.PutAsJsonAsync("/api/summon/selection", new { bannerId = "moonlight", revision, heroId }, ct);
            Assert.Equal(heroId is "c2036" or "c2049" ? HttpStatusCode.OK : HttpStatusCode.BadRequest, response.StatusCode);
            if (!response.IsSuccessStatusCode) continue;
            var changed = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            var selected = changed.GetProperty("banners").EnumerateArray().Single(b => b.GetProperty("id").GetString() == "moonlight");
            Assert.Equal(heroId == "c2036" ? 4 : 5, selected.GetProperty("guaranteeStars").GetInt32());
            Assert.NotEqual(revision, selected.GetProperty("revision").GetString());
            revision = selected.GetProperty("revision").GetString();
        }
    }

    [MySqlFact]
    public async Task CompetingSelectionRequestsRespectThePublishedRevision()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var store = new SummonStore(Database, Catalog("c2019", "c2011"), true, new Clock());
        static SummonBannerView Offer(SummonState state) => state.Banners.Single(x => x.Id == "moonlight");
        var initial = Offer(await store.Read(player, ct));
        async Task<SummonBannerView?> Change(string id)
        {
            try { return Offer(await store.SaveSelection(player, new(initial.Id, initial.Revision, id), ct)); }
            catch (EntryProblem error) when (error.Code == "banner_changed") { return null; }
        }
        var attempts = await Task.WhenAll(Change("c2011"), Change("c2019"));
        var winner = Assert.Single(attempts, x => x != null)!;
        var saved = Offer(await store.Read(player, ct));
        Assert.Equal(winner.Revision, saved.Revision);
        var sameId = saved.GuaranteeStars == 4 ? saved.SelectedFour : saved.SelectedFive;
        var same = Offer(await store.SaveSelection(player, new(saved.Id, saved.Revision, sameId), ct));
        Assert.Equal(saved.Revision, same.Revision);
        if (saved.GuaranteeStars == 4)
            saved = Offer(await store.SaveSelection(player, new(saved.Id, saved.Revision, initial.SelectedFour), ct));
        var restored = Offer(await store.SaveSelection(player, new(saved.Id, saved.Revision, initial.SelectedFive), ct));
        Assert.Equal((initial.SelectedFive, initial.SelectedFour, initial.GuaranteeStars),
            (restored.SelectedFive, restored.SelectedFour, restored.GuaranteeStars));
        Assert.NotEqual(initial.Revision, restored.Revision);
        Assert.Null(await Change("c2019"));
        Assert.Equal(winner.GuaranteeStars == 4 ? 3 : 2, await fixture.Count("""
            SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='summon.selection.changed'
            """, player));
    }

    [MySqlFact]
    public async Task ChoicesPersistByPlayerAndGradeWithoutResettingPityOrRepricingAReplay()
    {
        await using var fixture = await SocialFixture.Create();
        var (first, player) = await fixture.Guest();
        using var client = first;
        var (other, second) = await fixture.Guest();
        using var otherClient = other;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var catalog = Catalog("c2019", "c2011");
        var store = new SummonStore(Database, catalog, true, new Clock());
        static SummonBannerView Offer(SummonState state) => state.Banners.Single(x => x.Id == "moonlight");
        var start = Offer(await store.Read(player, ct));
        await store.DevelopmentGm(player, new(SocialFixture.Id(), "set", "mysticMedals", 100), new(Database), ct);
        await using var db = new MySqlConnection(Database);
        await db.OpenAsync(ct);
        using var seed = new MySqlCommand("""
            INSERT INTO summon_pity (player_id,realm_id,banner_id,misses,four_misses)
            VALUES (@p,'undying-memory',@key,200,110)
            """, db);
        seed.Parameters.AddWithValue("@p", player);
        seed.Parameters.AddWithValue("@key", SummonStore.PityKey(catalog.Active(Now).Single(x => x.Id == start.Id)));
        await seed.ExecuteNonQueryAsync(ct);
        var five = Offer(await store.SaveSelection(player, new(start.Id, start.Revision, "c2019"), ct));
        Assert.Equal(("c2019", "c2036", 200), (five.SelectedFive, five.SelectedFour, five.Misses));
        var both = Offer(await store.SaveSelection(player, new(start.Id, five.Revision, "c2011"), ct));
        Assert.Equal(("c2019", "c2011", 110), (both.SelectedFive, both.SelectedFour, both.Misses));
        Assert.Equal((4, 110, 200, 110), (both.GuaranteeStars, both.GuaranteeAfter, both.FiveMisses, both.FourMisses));
        Assert.Equal((200, 110), (both.FiveGuaranteeAfter, both.FourGuaranteeAfter));
        Assert.Equal(.625m, both.Entries.Single(e => e.TemplateId == "c2019").Probability);
        Assert.Equal(.9m, both.Entries.Single(e => e.TemplateId == "c2011").Probability);
        Assert.DoesNotContain(both.Entries, e => e.TemplateId is "c2049" or "c2036");
        Assert.Equal("c2019", both.FeaturedHero);
        var staleChange = await Assert.ThrowsAsync<EntryProblem>(() =>
            store.SaveSelection(player, new(start.Id, start.Revision, "c2036"), ct));
        Assert.Equal("banner_changed", staleChange.Code);
        store = new SummonStore(Database, Catalog("c2019", "c2011"), true, new Clock());
        Assert.Equal(both.Revision, Offer(await store.Read(player, ct)).Revision);
        Assert.Equal(start.Revision, Offer(await store.Read(second, ct)).Revision);
        var request = new SummonRequest(SocialFixture.Id(), start.Id, start.Revision, 1, start.Payment);
        var stale = await Assert.ThrowsAsync<EntryProblem>(() => store.Draw(player, request, ct));
        Assert.Equal("banner_changed", stale.Code);
        var active = request with { Revision = both.Revision };
        var receipt = await store.Draw(player, active, ct);
        Assert.Equal("c2011", Assert.Single(receipt.Results).TemplateId);
        Assert.Equal(("c2019", "c2011", 0, 50), (receipt.SelectedFive, receipt.SelectedFour, receipt.Misses, receipt.MysticMedals));
        Assert.Equal((4, 200, 0), (receipt.GuaranteeStars, receipt.FiveMisses, receipt.FourMisses));
        var reverted = Offer(await store.SaveSelection(player, new(start.Id, both.Revision, "c2019"), ct));
        Assert.Equal(("c2019", "c2011", 200), (reverted.SelectedFive, reverted.SelectedFour, reverted.Misses));
        Assert.Equal(receipt.Results, (await store.Draw(player, active, ct)).Results);
        Assert.Equal(50, (await store.Read(player, ct)).MysticMedals);
        var guaranteed = await store.Draw(player, new(SocialFixture.Id(), start.Id, reverted.Revision, 1, start.Payment), ct);
        Assert.Equal("c2019", Assert.Single(guaranteed.Results).TemplateId);
        Assert.Equal((5, 0, 0), (guaranteed.GuaranteeStars, guaranteed.FiveMisses, guaranteed.FourMisses));
        var restored = Offer(await new SummonStore(Database, Catalog(), true, new Clock()).Read(player, ct));
        Assert.Equal(("c2049", "c2036"), (restored.SelectedFive, restored.SelectedFour));
    }

    [Fact]
    public void FourStarGuaranteeDoesNotResetWhenDrawingTheFiveStarAndAppliesInsideABatch()
    {
        var catalog = Catalog();
        var banner = catalog.Active(Now).Single(x => x.Id == "moonlight");
        var entries = catalog.Entries(banner, catalog.DefaultWishlist());
        int five = entries.TakeWhile(e => e.TemplateId != "c2049").Sum(e => e.Weight);
        int misses = 108;
        int[] results = Enumerable.Range(1, 10).Select(_ =>
            SummonCatalog.Select(entries, banner, ref misses, _ => five, 4).Stars).ToArray();
        Assert.Equal(new[] { 5, 5, 4, 5, 5, 5, 5, 5, 5, 5 }, results);
        Assert.Equal(7, misses);
    }

    [MySqlFact]
    public async Task GalaxyStopsAtTwentyAndGrantsOneDurableFreeUpgradedDraw()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var store = new SummonStore(Database, Catalog(), true, new Clock());
        var state = await store.Read(player, ct);
        var banner = state.Banners.Single(b => b.Id == "galaxy");
        Assert.Equal((0, 20, 0), (banner.BonusProgress, banner.BonusAfter, banner.BonusAvailable));
        Assert.All(banner.BonusEntries, e => Assert.True(e.Kind == "hero" && e.Stars is 4 or 5));
        Assert.Equal(85m, banner.BonusEntries.Where(e => e.Stars == 4).Sum(e => e.Probability));
        Assert.Equal(15m, banner.BonusEntries.Where(e => e.Stars == 5).Sum(e => e.Probability));
        SummonRequest Paid(int count) => new(SocialFixture.Id(), banner.Id, banner.Revision, count, banner.Payment);
        SummonRequest Bonus() => Paid(1) with { Payment = "galaxy_bonus" };
        async Task Reject(SummonRequest input, string code)
        {
            var problem = await Assert.ThrowsAsync<EntryProblem>(() => store.Draw(player, input, ct));
            Assert.Equal(code, problem.Code);
        }
        await Reject(Paid(1), "insufficient_bookmarks");
        await Reject(Bonus(), "galaxy_bonus_unavailable");
        await Reject(Paid(1) with { Payment = "free" }, "invalid_payment");
        await Reject(Paid(1) with { Payment = "mystic_medals" }, "invalid_payment");
        await Reject(Paid(1) with { Payment = "bookmarks" }, "invalid_payment");
        await Reject(Bonus() with { Count = 10 }, "invalid_payment");
        await store.DevelopmentGm(player, new(SocialFixture.Id(), "set", "galaxyBookmarks", 100), new(Database), ct);
        var first = await store.Draw(player, Paid(10), ct);
        Assert.Equal((50, 50, 10, 0), (first.Cost, first.GalaxyBookmarks, first.BonusProgress, first.BonusAvailable));
        for (int i = 1; i <= 4; ++i)
            Assert.Equal(5, (await store.Draw(player, Paid(1), ct)).Cost);
        await Reject(Paid(10), "galaxy_bonus_available");
        var six = Paid(6);
        var paired = await Task.WhenAll(store.Draw(player, six, ct), store.Draw(player, six, ct));
        Assert.Equal(paired[0].Results, paired[1].Results);
        Assert.Equal((30, 0, 20, 1), (paired[0].Cost, paired[0].GalaxyBookmarks, paired[0].BonusProgress, paired[0].BonusAvailable));
        await Reject(Paid(1), "galaxy_bonus_available");
        store = new SummonStore(Database, Catalog(), true, new Clock());
        var ready = (await store.Read(player, ct)).Banners.Single(b => b.Id == banner.Id);
        Assert.Equal((20, 1), (ready.BonusProgress, ready.BonusAvailable));
        var free = Bonus();
        var upgraded = await Task.WhenAll(store.Draw(player, free, ct), store.Draw(player, free, ct));
        Assert.Equal(upgraded[0].Results, upgraded[1].Results);
        var awarded = Assert.Single(upgraded[0].Results);
        Assert.Contains(banner.BonusEntries, e => e.TemplateId == awarded.TemplateId && e.Stars == awarded.Stars);
        Assert.Equal((0, 0, 0, 0), (upgraded[0].Cost, upgraded[0].GalaxyBookmarks, upgraded[0].BonusProgress, upgraded[0].BonusAvailable));
        await Reject(Bonus(), "galaxy_bonus_unavailable");
        await Reject(free with { Payment = "galaxy_bookmarks" }, "summon_request_conflict");
        Assert.Equal(1, (await store.Recover(player, six.RequestId, ct)).BonusAvailable);
        var current = await store.Read(player, ct);
        Assert.Equal((state.Bookmarks, state.MysticMedals, state.FreeRemaining), (current.Bookmarks, current.MysticMedals, current.FreeRemaining));
        Assert.Equal(100, await fixture.Count("""
            SELECT -SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND currency='galaxy_bookmarks' AND amount < 0
            """, player));
        Assert.Equal(2, await fixture.Count("""
            SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='galaxy_bonus'
              AND ((amount=1 AND balance_after=1) OR (amount=-1 AND balance_after=0))
            """, player));
        Assert.Equal(7, await fixture.Count("SELECT COUNT(*) FROM summon_receipt WHERE player_id=@p", player));
    }
}
