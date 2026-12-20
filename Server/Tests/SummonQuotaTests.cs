using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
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
