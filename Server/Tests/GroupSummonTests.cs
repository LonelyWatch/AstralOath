using System.Net;
using System.Net.Http.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Summon;
using Xunit;

[Collection("Daily quest accounts")]
public sealed class GroupSummonTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 0, 0, 0, TimeSpan.Zero);

    // 检查首期自选组合召唤的入口、计费和启动窗口。无参数，返回 void，失败时报告对应断言。
    [Fact]
    public void GroupStartsWithNoPityAndNoFreePull()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        Assert.DoesNotContain(catalog.Active(Start.AddTicks(-1)), b => b.Id == "group");
        var group = Assert.Single(catalog.Active(Start), b => b.Id == "group");
        Assert.Equal(Start.AddDays(21), group.EndUtc);
        Assert.Equal(("bookmarks", 5, 0, false, false, false), (group.Payment, group.BookmarksPerDraw, group.PityMisses,
            group.UsesWishlist, group.AllowsEpicBookmarks, group.DailyFree));
        Assert.Empty(catalog.Entries(group, catalog.DefaultWishlist()));
    }

    private static string Database => Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;

    // 核对组合限定配对、当期普通 UP 和常驻隔离，防止仅改展示而未改抽取名单。
    [Fact]
    public void LimitedArtifactsOnlyAppearForSelectedPairs()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var active = catalog.Active(Start.AddDays(5));
        var group = Assert.Single(active, b => b.Id == "group");
        var selected = group.GroupCandidates![..3];
        Assert.Equal(new[] { "c5071:efr10", "c1076:efh10", "c5050:efm19" },
            selected.Select(x => x.HeroId + ":" + x.ArtifactId));
        Assert.Equal("efm20", Assert.Single(active, b => b.Id == "politis").FeaturedArtifact);
        var ordinary = catalog.Entries(Assert.Single(active, b => b.Id == "covenant"), catalog.DefaultWishlist());
        var entries = catalog.Entries(group, catalog.DefaultWishlist(), targets: selected);
        foreach (var pair in selected)
        {
            Assert.DoesNotContain(pair.ArtifactId, catalog.WishArtifactCandidates);
            Assert.DoesNotContain(ordinary, x => x.TemplateId == pair.ArtifactId);
            Assert.True(Assert.Single(entries, x => x.TemplateId == pair.ArtifactId).Featured);
        }
        Assert.DoesNotContain(entries, x => x.TemplateId is "efw11" or "efm08" or "ef501" or "ef403");
        Assert.False(Assert.Single(entries, x => x.TemplateId == "efr01").Featured);
        Assert.Contains("efr01", catalog.WishArtifactCandidates);
    }

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = Start;

        // 返回 DateTimeOffset 类型的可控服务器时间，用于精确断言个人活动边界。无参数。
        public override DateTimeOffset GetUtcNow() => Now;
    }

    // 参数 state 为玩家召唤状态。返回 SummonBannerView，要求首期组合池唯一存在。
    private static SummonBannerView Offer(SummonState state) => Assert.Single(state.Banners, b => b.Id == "group");

    // 核验每种组合的总权重、三位英雄的均分精度、绑定神器及限定隔离。无参数，返回 void。
    [Fact]
    public void EverySelectionHasExactlyThreeFeaturedHeroesAndMatchingArtifacts()
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var banner = Assert.Single(catalog.Active(Start), b => b.Id == "group");
        var pairs = banner.GroupCandidates!;
        Assert.Contains(pairs, pair => pair is { HeroId: "c5071", Limited: true });
        Assert.All(pairs.Where(p => p.Limited), p => Assert.DoesNotContain(p.HeroId, catalog.WishHeroCandidates));
        for (int i = 0; i < pairs.Length; ++i)
        for (int j = i + 1; j < pairs.Length; ++j)
        for (int k = j + 1; k < pairs.Length; ++k)
        {
            GroupCandidate[] selected = [pairs[i], pairs[j], pairs[k]];
            var entries = catalog.Entries(banner, catalog.DefaultWishlist(), targets: selected);
            Assert.Equal(SummonCatalog.TotalWeight, entries.Sum(x => x.Weight));
            var heroes = entries.Where(x => x.Kind == "hero" && x.Stars == 5).ToArray();
            Assert.Equal(selected.Select(x => x.HeroId), heroes.Select(x => x.TemplateId));
            Assert.All(heroes, x => Assert.InRange(x.Weight, 33_333, 33_334));
            Assert.Equal(100_000, heroes.Sum(x => x.Weight));
            var artifacts = entries.Where(x => x.Kind == "artifact" && x.Featured).ToArray();
            Assert.Equal(selected.Select(x => x.ArtifactId).Order(), artifacts.Select(x => x.TemplateId).Order());
            Assert.All(artifacts, x => Assert.Equal(35_000, x.Weight));
            Assert.Equal(70_000, entries.Where(x => x is { Kind: "artifact", Stars: 5, Featured: false }).Sum(x => x.Weight));
            int misses = 999;
            var any = SummonCatalog.Select(entries, banner, ref misses, n => n - 1);
            Assert.False(any.Featured);
            Assert.Equal(999, misses);
        }
    }

    // 验证未登录拦截、实际新账号进服后的内嵌排期和选人路由。无参数，返回 Task，以响应中的服务器时间确定当前开放期。
    [MySqlFact]
    public async Task GroupEndpointsAuthenticateAndValidateInput()
    {
        await using var fixture = await SocialFixture.Create();
        using var anonymous = fixture.Factory.CreateBattleClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        using var save = await anonymous.PutAsJsonAsync("/api/summon/group", new { }, ct);
        using var buy = await anonymous.PostAsJsonAsync("/api/summon/group/exchange", new { }, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, save.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, buy.StatusCode);
        using var client = fixture.Factory.CreateBattleClient();
        await using var account = await DailyQuestTests.Register(fixture.Factory, client);
        await DailyQuestTests.Enter(client);
        var state = (await client.GetFromJsonAsync<SummonState>("/api/summon", ct))!;
        Assert.Equal(SummonCatalog.Load(ArtifactCatalogReader.Load()).Active(state.ServerTimeUtc).Select(b => b.Id),
            state.Banners.Select(b => b.Id));
        if (state.ServerTimeUtc >= Start && state.ServerTimeUtc < Start.AddDays(21))
        {
            var banner = Offer(state);
            Assert.False(banner.Group!.Locked);
            Assert.Empty(banner.Group.HeroIds);
            Assert.Empty(banner.Entries);
            var ids = banner.Group.Candidates.Take(3).Select(x => x.HeroId).ToArray();
            using var response = await client.PutAsJsonAsync("/api/summon/group",
                new { bannerId = banner.Id, revision = banner.Revision, heroIds = ids }, ct);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var updated = (await response.Content.ReadFromJsonAsync<SummonState>(ct))!;
            Assert.Equal(ids, Offer(updated).Group!.HeroIds);
        }
        using var bad = await client.PutAsJsonAsync("/api/summon/group", new { heroIds = new[] { "c5071" } }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
    }

    // 老玩家首抽后锁定的英雄与神器仍应和自己的概率表、兑换商店一致。
    [MySqlFact]
    public async Task LockedTargetsDisplayTheirOriginalArtifactAfterScheduleEdit()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var store = new SummonStore(Database, SummonCatalog.Load(ArtifactCatalogReader.Load()), true, new Clock());
        var banner = Offer(await store.Read(player, ct));
        var ids = banner.Group!.Candidates.Take(3).Select(x => x.HeroId).ToArray();
        var selected = Offer(await store.SaveGroup(player, new("group", banner.Revision, ids), ct));
        await store.DevelopmentGm(player, new(SocialFixture.Id(), "set", "bookmarks", 5), new(Database), ct);
        await store.Draw(player, new(SocialFixture.Id(), "group", selected.Revision, 1, "bookmarks"), ct);
        await using var db = new MySqlConnector.MySqlConnection(Database);
        await db.OpenAsync(ct);
        using var legacy = new MySqlConnector.MySqlCommand(
            "UPDATE summon_group_progress SET heroes=REPLACE(heroes,'efr10','efr01') WHERE player_id=@player", db);
        legacy.Parameters.AddWithValue("@player", player);
        Assert.Equal(1, await legacy.ExecuteNonQueryAsync(ct));
        var locked = Offer(await store.Read(player, ct)).Group!;
        Assert.True(locked.Locked);
        Assert.Equal(1, locked.Coins);
        Assert.Contains(locked.Offers, o => o.Id == "coins:efr01");
        Assert.Equal("efr01", locked.Candidates.Single(x => x.HeroId == "c5071").ArtifactId);
    }

    // 无参数。返回 Task，验证限定英雄兑换只发一次、计入持有记录且不进入愿望单，关联的神器和材料有各自的限购。
    [MySqlFact]
    public async Task CoinPurchasesKeepLimitedHeroesOutOfTheCovenantWishlist()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        var store = new SummonStore(Database, SummonCatalog.Load(ArtifactCatalogReader.Load()), true, new Clock());
        var initial = Offer(await store.Read(player, ct));
        var ids = initial.Group!.Candidates.Where(x => x.Limited).Take(3).Select(x => x.HeroId).ToArray();
        var selected = Offer(await store.SaveGroup(player, new("group", initial.Revision, ids), ct));
        await store.DevelopmentGm(player, new(SocialFixture.Id(), "set", "bookmarks", 5), new(Database), ct);
        var draw = await store.Draw(player, new(SocialFixture.Id(), "group", selected.Revision, 1, "bookmarks"), ct);
        var hero = draw.Group!.Offers.First(x => x.Kind == "hero" && x.TemplateId != draw.Results[0].TemplateId);
        Assert.Equal((120, 0), (hero.Price, hero.Limit));
        var artifact = draw.Group.Offers.First(x => x.Kind == "artifact" && x.Currency == "coins");
        Assert.Equal((100, 1), (artifact.Price, artifact.Limit));
        await using var db = new MySqlConnector.MySqlConnection(Database);
        await db.OpenAsync(ct);
        using var setCoins = new MySqlConnector.MySqlCommand("UPDATE summon_group_progress SET coins=320 WHERE player_id=@player", db);
        setCoins.Parameters.AddWithValue("@player", player);
        Assert.Equal(1, await setCoins.ExecuteNonQueryAsync(ct));
        var exchange = new GroupExchange("group", selected.Revision, SocialFixture.Id(), hero.Id);
        var states = await Task.WhenAll(store.ExchangeGroup(player, exchange, ct), store.ExchangeGroup(player, exchange, ct));
        foreach (var state in states)
        {
            Assert.Contains(hero.TemplateId, state.OwnedWishIds);
            Assert.Contains(hero.TemplateId, state.AcquiredWishIds);
            Assert.DoesNotContain(hero.TemplateId, state.WishHeroCandidates);
            Assert.Equal(200, Offer(state).Group!.Coins);
        }
        var buy = exchange with { RequestId = SocialFixture.Id(), OfferId = artifact.Id };
        var bought = Offer(await store.ExchangeGroup(player, buy, ct)).Group!;
        Assert.Equal(100, bought.Coins);
        Assert.Equal(1, bought.Offers.Single(x => x.Id == buy.OfferId).Purchased);
        Assert.Equal("group_limit_reached", (await Assert.ThrowsAsync<EntryProblem>(() =>
            store.ExchangeGroup(player, buy with { RequestId = SocialFixture.Id() }, ct))).Code);
        var charms = exchange with { RequestId = SocialFixture.Id(), OfferId = "coins:ma_est6e", Quantity = 5 };
        var supplies = Offer(await store.ExchangeGroup(player, charms, ct)).Group!;
        Assert.Equal(0, supplies.Coins);
        Assert.Equal(5, supplies.Offers.Single(x => x.Id == charms.OfferId).Purchased);
        Assert.Equal(3, await fixture.Count("SELECT COUNT(*) FROM summon_group_purchase WHERE player_id=@p", player));
    }

    // 无参数。返回 Task，验证未付款可重选、过期报价拒绝、首抽锁定、按人倒计时及独立限购和幂等。
    [MySqlFact]
    public async Task OnlyACommittedFirstDrawLocksPairingsAndOpensPersonalWindows()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        var (other, second) = await fixture.Guest();
        using var alternate = other;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = timeout.Token;
        var clock = new Clock { Now = Start.AddDays(21).AddSeconds(-1) };
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var store = new SummonStore(Database, catalog, true, clock);
        var initial = Offer(await store.Read(player, ct));
        Assert.Empty(initial.Group!.HeroIds);
        Assert.Empty(initial.Group.Offers);
        Assert.Empty(initial.Entries);
        string[] ids = initial.Group.Candidates.Take(3).Select(x => x.HeroId).ToArray();
        var draw = new SummonRequest(SocialFixture.Id(), "group", initial.Revision, 10, "bookmarks");
        Assert.Equal("group_selection_required", (await Assert.ThrowsAsync<EntryProblem>(() => store.Draw(player, draw, ct))).Code);
        foreach (string[] bad in new string[][] { [ids[0], ids[0], ids[1]], [ids[0], ids[1], "c2049"], ids[..2] })
            Assert.Equal("invalid_group_selection", (await Assert.ThrowsAsync<EntryProblem>(() =>
                store.SaveGroup(player, new("group", initial.Revision, bad), ct))).Code);
        var first = Offer(await store.SaveGroup(player, new("group", initial.Revision, ids), ct));
        Assert.Equal(ids, first.FeaturedHeroes.Select(x => x.HeroId));
        Assert.Equal("banner_changed", (await Assert.ThrowsAsync<EntryProblem>(() => store.Draw(player, draw, ct))).Code);
        await store.DevelopmentGm(player, new(SocialFixture.Id(), "set", "bookmarks", 0), new(Database), ct);
        Assert.Equal("insufficient_bookmarks", (await Assert.ThrowsAsync<EntryProblem>(() =>
            store.Draw(player, draw with { Revision = first.Revision }, ct))).Code);
        Assert.False(Offer(await store.Read(player, ct)).Group!.Locked);
        var next = Offer(await store.SaveGroup(player, new("group", first.Revision, ids.Reverse().ToArray()), ct));
        var confirmed = Offer(await store.SaveGroup(player, new("group", next.Revision, ids), ct));
        Assert.NotEqual(first.Revision, confirmed.Revision);
        Assert.Empty(Offer(await store.Read(second, ct)).Group!.HeroIds);
        draw = draw with { Revision = confirmed.Revision };
        await store.DevelopmentGm(player, new(SocialFixture.Id(), "set", "bookmarks", 100), new(Database), ct);
        await store.DevelopmentGm(player, new(SocialFixture.Id(), "set", "powder", 240), new(Database), ct);
        Assert.Equal("invalid_payment", (await Assert.ThrowsAsync<EntryProblem>(() =>
            store.Draw(player, draw with { Payment = "free", Count = 1 }, ct))).Code);
        var receipts = await Task.WhenAll(store.Draw(player, draw, ct), store.Draw(player, draw, ct));
        Assert.Equal(receipts[0].Results, receipts[1].Results);
        var group = receipts[0].Group!;
        Assert.True(group.Locked);
        Assert.Equal(10, group.Coins);
        Assert.Equal(50, receipts[0].Bookmarks);
        Assert.Equal(13, group.Offers.Length);
        Assert.Equal(clock.Now.AddDays(14), group.DrawEndUtc);
        Assert.Equal(clock.Now.AddDays(21), group.ShopEndUtc);
        Assert.Equal("group_locked", (await Assert.ThrowsAsync<EntryProblem>(() =>
            store.SaveGroup(player, new("group", confirmed.Revision, ids), ct))).Code);
        clock.Now = Start.AddDays(21);
        Assert.DoesNotContain((await store.Read(second, ct)).Banners, b => b.Group != null);
        var late = await store.Draw(player, draw with { RequestId = SocialFixture.Id() }, ct);
        Assert.Equal(20, late.Group!.Coins);
        Assert.Equal(group.DrawEndUtc, late.Group.DrawEndUtc);
        var powder = group.Offers.First(x => x.Currency == "powder");
        var purchase = new GroupExchange("group", confirmed.Revision, SocialFixture.Id(), powder.Id);
        var powderState = await store.ExchangeGroup(player, purchase, ct);
        Assert.Contains(powder.TemplateId, powderState.OwnedWishIds);
        Assert.Equal(0, Offer(powderState).Group!.Powder);
        var after = Offer(await store.ExchangeGroup(player, purchase, ct)).Group!;
        Assert.Equal(1, after.Offers.Single(x => x.Id == powder.Id).Purchased);
        Assert.Equal(0, after.Offers.Single(x => x.Currency == "coins" && x.TemplateId == powder.TemplateId).Purchased);
        Assert.Equal("group_limit_reached", (await Assert.ThrowsAsync<EntryProblem>(() =>
            store.ExchangeGroup(player, purchase with { RequestId = SocialFixture.Id() }, ct))).Code);
        Assert.Equal("group_request_conflict", (await Assert.ThrowsAsync<EntryProblem>(() =>
            store.ExchangeGroup(player, purchase with { OfferId = "coins:leaf" }, ct))).Code);
        var leaf = purchase with { OfferId = "coins:leaf", Quantity = 2, RequestId = SocialFixture.Id() };
        clock.Now = group.DrawEndUtc;
        var shop = Offer(await store.Read(player, ct)).Group!;
        Assert.True(shop.ShopOnly);
        Assert.DoesNotContain(shop.Offers, x => x.Currency == "powder");
        Assert.Equal("banner_unavailable", (await Assert.ThrowsAsync<EntryProblem>(() =>
            store.Draw(player, draw with { RequestId = SocialFixture.Id() }, ct))).Code);
        Assert.Equal("insufficient_group_coins", (await Assert.ThrowsAsync<EntryProblem>(() =>
            store.ExchangeGroup(player, leaf with { Quantity = 3 }, ct))).Code);
        var paid = Offer(await store.ExchangeGroup(player, leaf, ct)).Group!;
        Assert.Equal(0, paid.Coins);
        Assert.Equal(2, paid.Offers.Single(x => x.Id == "coins:leaf").Purchased);
        Assert.Equal(4, await fixture.Count("SELECT SUM(delta) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='leif'", player));
        clock.Now = group.ShopEndUtc!.Value;
        Assert.DoesNotContain((await store.Read(player, ct)).Banners, b => b.Group != null);
        Assert.Equal("group_shop_closed", (await Assert.ThrowsAsync<EntryProblem>(() =>
            store.ExchangeGroup(player, leaf with { RequestId = SocialFixture.Id() }, ct))).Code);
        Assert.DoesNotContain((await store.ExchangeGroup(player, leaf, ct)).Banners, b => b.Group != null);
    }
}
