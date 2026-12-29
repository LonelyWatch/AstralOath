using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using AstralOath.Server.Summon;
using Xunit;

public sealed class SummonQuotaTests
{
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Now = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(SummonCatalog).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }

    private static SummonCatalog Catalog(int dailyFreeCount)
    {
        var config = JsonNode.Parse(Resource("AstralOath.SummonBanners"))!;
        config["dailyFreeCount"] = dailyFreeCount;
        return new SummonCatalog(config.ToJsonString(), Resource("AstralOath.BattleCatalog"), ArtifactCatalogReader.Load());
    }

    private static int Remaining(object value) => JsonSerializer.SerializeToElement(value, SummonCatalog.JsonOptions)
        .GetProperty("freeRemaining").GetInt32();

    /// <summary>无参数，返回 void。按截止日期内的独立排除清单核对六组常驻及每个普通五星的实际入池概率。</summary>
    [Fact]
    public void CovenantThroughPolitisIncludesEveryEligibleHeroAndOnlyWishedElementalFives()
    {
        var catalog = Catalog(1);
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(x => x.Id == "covenant");
        string[] outside = [
            "c1001", "c1005", "c1030", "c1083", "c3026", // 初始、缘分及其他专属途径
            "c1040", "c1066", "c1076", "c1081", "c1092", "c1093", "c1094", "c1105", "c1107", "c1109", "c5016", "c5050", "c5071",
            "c1034", "c1055", "c1060", "c1112" // 截止日之后及本期暂缓
        ];
        var eligible = catalog.HeroGrades.Keys.Except(outside)
            .Where(id => !id.StartsWith("c4", StringComparison.Ordinal) && id != "c5001").ToArray();
        var elemental = eligible.Where(id => catalog.HeroElements[id] is not ("light" or "dark")).ToArray();
        var moonlight = eligible.Except(elemental).ToArray();
        Assert.Equal(new[] { 31, 26, 44 }, Enumerable.Range(3, 3).Select(n => elemental.Count(id => catalog.HeroGrades[id] == n)));
        Assert.Equal(new[] { 20, 24, 23 }, Enumerable.Range(3, 3).Select(n => moonlight.Count(id => catalog.HeroGrades[id] == n)));
        var five = elemental.Where(id => catalog.HeroGrades[id] == 5).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(five, catalog.WishHeroCandidates);
        var regular = eligible.Except(five).ToArray();
        var defaults = catalog.DefaultWishlist();
        foreach (var id in five)
        {
            var wishes = catalog.ValidateWishlist(defaults with { Heroes = [id, .. five.Where(x => x != id).Take(6)] });
            Assert.Equal(wishes.Heroes, catalog.RestoreWishlist(wishes).Heroes);
            var entries = catalog.Entries(banner, wishes);
            var heroes = entries.Where(x => x.Kind == "hero").ToArray();
            Assert.Equal(regular.Concat(wishes.Heroes!).Order(), heroes.Select(x => x.TemplateId).Order());
            Assert.All(heroes, x => Assert.True(x.Weight > 0));
            Assert.Equal(1.25m, heroes.Where(x => five.Contains(x.TemplateId)).Sum(x => x.Probability));
            Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(x => x.Weight));
        }
    }

    /// <summary>无参数，返回 void。核对英雄券与自选箱的成员、星级和整组概率，固定月光箱独立。</summary>
    [Fact]
    public void HeroTicketsAndRookieChoiceFollowTheSamePermanentRoster()
    {
        var catalog = Catalog(1);
        var five = catalog.WishHeroCandidates;
        Assert.Contains("c1067", five);
        Assert.Equal(five, InventoryStore.PreviewChoice("rookie_hero_choice", 1, 0, catalog).TemplateIds);
        var ticket = InventoryStore.PreviewChoice("heroTicket5", 1, 100, catalog);
        Assert.Equal(five, ticket.TemplateIds);
        Assert.All(ticket.Probabilities!, value => Assert.Equal(1d / 44, value, 10));
        var banner = catalog.Active(DateTimeOffset.UtcNow).Single(x => x.Id == "covenant");
        var four = catalog.Entries(banner, catalog.DefaultWishlist())
            .Where(x => x.Kind == "hero" && x.Stars == 4 && catalog.HeroElements[x.TemplateId] is not ("light" or "dark"))
            .Select(x => x.TemplateId);
        foreach (var item in new[] { "heroTicket45", "sp_herobox_3" })
        {
            var mixed = InventoryStore.PreviewChoice(item, 1, 15, catalog);
            Assert.Equal(four.Concat(five).Order(), mixed.TemplateIds);
            Assert.Equal(70, mixed.TemplateIds.Length);
            for (int i = 0; i < mixed.TemplateIds.Length; i++)
            {
                Assert.Equal(catalog.HeroGrades[mixed.TemplateIds[i]], mixed.Stars![i]);
                Assert.Equal(mixed.Stars[i] == 5 ? 0.15 / 44 : 0.85 / 26, mixed.Probabilities![i], 10);
            }
        }
        Assert.Equal(new[] { "c2007", "c2012", "c2047", "c1022", "c2006", "c2050" },
            InventoryStore.PreviewChoice("moonlight_hero_choice", 1, 0, catalog).TemplateIds);
    }

    [Fact]
    public void LimitedHeroesRequireAnExplicitPickupAndOldWishesKeepEligiblePicks()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        const string limited = "c5071";
        Assert.DoesNotContain(limited, catalog.WishHeroCandidates);
        Assert.DoesNotContain(limited, catalog.HeroTicketCandidates());
        var previous = catalog.DefaultWishlist() with { Heroes = [limited, .. catalog.WishHeroCandidates.TakeLast(6)] };
        Assert.Throws<EntryProblem>(() => catalog.ValidateWishlist(previous));
        var restored = catalog.RestoreWishlist(previous);
        Assert.Equal(7, restored.Heroes!.Length);
        Assert.Empty(previous.Heroes!.Skip(1).Except(restored.Heroes));
        var covenant = catalog.Active(DateTimeOffset.UtcNow).Single(x => x.Id == "covenant");
        // Include an "all" group to exercise the ordinary pool independently of wish selection.
        var ordinary = covenant with { Groups = [new("hero", 5, "all", 10000)] };
        var entries = catalog.Entries(ordinary, restored);
        Assert.DoesNotContain(entries, x => x.TemplateId == limited);
        Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(x => x.Weight));
        var pickup = ordinary with { Id = "event", FeaturedHeroes = [new(limited)], Groups = [new("hero", 5, "featured", 10000)] };
        Assert.Equal(limited, Assert.Single(catalog.Entries(pickup, restored)).TemplateId);
    }

    [Fact]
    public void RosterExpansionCannotAccidentallyPutLimitedAndCollaborationHeroesIntoOrdinaryDraws()
    {
        string[] locked = ["c1040", "c1066", "c1076", "c1081", "c1092", "c1093", "c1094", "c1105", "c1107", "c1109", "c5016", "c5050", "c5071"];
        var config = JsonNode.Parse(Resource("AstralOath.SummonBanners"))!;
        var heroes = config["heroes"]!.AsArray();
        foreach (var id in locked.Where(id => !heroes.Any(h => h!.GetValue<string>() == id))) heroes.Add(id);
        var extended = new SummonCatalog(config.ToJsonString(), Resource("AstralOath.BattleCatalog"), ArtifactCatalogReader.Load());
        Assert.All(locked, id =>
        {
            Assert.DoesNotContain(id, extended.WishHeroCandidates);
            Assert.DoesNotContain(id, extended.HeroTicketCandidates());
        });
    }

    [MySqlFact]
    public async Task FreeChargesSerializeAndResetWithoutASecondChargeOnRetry()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, player) = await fixture.Guest();
        using var http = client;
        var clock = new Clock(new DateTimeOffset(2026, 12, 20, 18, 59, 59, TimeSpan.Zero));
        var store = new SummonStore(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"), Catalog(2), true, clock);
        var original = await store.Read(player, default);
        var banner = original.Banners.Single(x => x.Id == "covenant");
        var request = new SummonRequest(SocialFixture.Id(), banner.Id, banner.Revision, 1, "free");
        var bypass = await Assert.ThrowsAsync<EntryProblem>(() => store.Draw(player, request with { Payment = "bookmarks" }, default));
        Assert.Equal("daily_summon_available", bypass.Code);
        Assert.Equal(2, Remaining(original));
        var draw = await store.Draw(player, request, default);
        Assert.Equal(0, draw.Cost);
        Assert.Equal(original.Bookmarks, draw.Bookmarks);
        Assert.Equal(1, Remaining(draw));
        Assert.Equal(1, Remaining(await store.Draw(player, request, default)));
        async Task<bool> TryDraw()
        {
            try
            {
                var receipt = await store.Draw(player, request with { RequestId = SocialFixture.Id() }, default);
                Assert.Equal(0, Remaining(receipt));
                Assert.False(receipt.FreeAvailable);
                return true;
            }
            catch (EntryProblem error) when (error.Code == "daily_summon_used") { return false; }
        }
        Assert.Single(await Task.WhenAll(TryDraw(), TryDraw(), TryDraw()), won => won);
        var paid = await store.Draw(player, request with { RequestId = SocialFixture.Id(), Payment = "bookmarks" }, default);
        Assert.Equal(original.Bookmarks - banner.BookmarksPerDraw, paid.Bookmarks);
        clock.Now = original.FreeResetUtc;
        Assert.Equal(2, Remaining(await store.Read(player, default)));
        var disabled = new SummonStore(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"), Catalog(0), true, clock);
        Assert.False((await disabled.Read(player, default)).FreeAvailable);
    }

    [MySqlFact]
    public async Task ClaimingMailAddsCurrentPeriodChargesOnceEvenAfterBaseUse()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, player) = await fixture.Guest();
        using var http = client;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        var clock = new Clock(DateTimeOffset.UtcNow);
        var store = new SummonStore(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"),
            SummonCatalog.Load(ArtifactCatalogReader.Load()), true, clock);
        var state = await store.Read(player, ct);
        var banner = state.Banners.Single(x => x.Id == "covenant");
        var request = new SummonRequest(SocialFixture.Id(), banner.Id, banner.Revision, 1, "free");
        Assert.False((await store.Draw(player, request, ct)).FreeAvailable);
        var deliveryId = await MailTransactionTests.Send(http, "standard", ct,
            new[] { new { kind = "currency", key = "freeCovenant", quantity = 3 } });
        Assert.False((await store.Read(player, ct)).FreeAvailable);
        var claim = new { requestId = SocialFixture.Id(), deliveryId };
        using var received = await http.PostAsJsonAsync("/api/mail/claim", claim, ct);
        Assert.Equal(HttpStatusCode.OK, received.StatusCode);
        using var retried = await http.PostAsJsonAsync("/api/mail/claim", claim, ct);
        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        Assert.Equal(3, Remaining(await store.Read(player, ct)));
        Assert.Equal(2, Remaining(await store.Draw(player, request with { RequestId = SocialFixture.Id() }, ct)));
        clock.Now = state.FreeResetUtc;
        var next = await store.Read(player, ct);
        Assert.Equal(1, Remaining(next));
        Assert.Equal(state.Bookmarks, next.Bookmarks);
    }
}
