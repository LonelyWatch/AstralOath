using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Summon;
using MySqlConnector;
using Xunit;

public sealed class SummonStoneTests
{
    // 参数 key 为内嵌配置名，返回 string 原始配置，供定向召唤测试构造单候选池。
    private static string Resource(string key)
    {
        using var stream = typeof(SummonCatalog).Assembly.GetManifestResourceStream(key)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // 无参数，返回 Task。用只有一名三星英雄和一件四星神器的独立卡池验证保留首份、设置粒度和收益。
    [MySqlFact]
    public async Task FirstCopiesAreKeptAndOnlyEnabledDuplicatesBecomeMaterials()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        var rules = JsonSerializer.Deserialize<SummonConfiguration>(Resource("AstralOath.SummonBanners"), SummonCatalog.JsonOptions)!;
        var artifacts = ArtifactCatalogReader.Load();
        var source = SummonCatalog.Load(artifacts);
        var hero = source.Entries(source.Active(DateTimeOffset.UtcNow).Single(b => b.Id == "covenant"), source.DefaultWishlist())
            .First(entry => entry.Kind == "hero" && entry.Stars == 3 && entry.TemplateId != "c1001").TemplateId;
        var artifact = artifacts.Templates.First(a => a.Stars == 4 && a.CanSummon);
        var basis = rules.Banners.Single(b => b.Id == "covenant") with { DailyFree = false };
        var config = rules with
        {
            DevelopmentBooks = 500,
            // 保留已配置的排除项，以免缩减测试卡池时生成悬空引用。实际可抽的三星仍只有一名。
            Heroes = rules.Heroes.Where(id => source.HeroGrades[id] != 3 || id == hero ||
                rules.CovenantExcludedHeroes?.Contains(id) == true).ToArray(),
            Banners = [
                basis with { Id = "heroes", Groups = [new("hero", 3, "all", 10000)] },
                basis with { Id = "artifacts", FeaturedArtifact = artifact.Id, Groups = [new("artifact", 4, "featured", 10000)] }
            ]
        };
        var catalog = new SummonCatalog(JsonSerializer.Serialize(config), Resource("AstralOath.BattleCatalog"), artifacts);
        var store = new SummonStore(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"), catalog, true, TimeProvider.System);
        var state = await store.Read(player, default);
        int bit = Array.IndexOf(new[] { "fire", "ice", "wind", "light", "dark" }, source.HeroElements[hero]);
        int mask = (1 << bit) | (1 << 11);
        await store.SaveSettings(player, mask, default);
        foreach (var banner in state.Banners)
        {
            var request = new SummonRequest(SocialFixture.Id(), banner.Id, banner.Revision, 10, "bookmarks", AutoMask: mask);
            var receipt = await store.Draw(player, request, default);
            Assert.False(receipt.Results[0].Converted);
            Assert.All(receipt.Results.Skip(1), item => Assert.True(item.Converted && !item.InStorage));
            bool heroes = banner.Id == "heroes";
            Assert.Equal(9 * (heroes ? 600 : artifact.SellGold), receipt.ConvertedMaterials!["gold"]);
            Assert.Equal(9 * (heroes ? 1 : artifact.SellPowder), receipt.ConvertedMaterials[heroes ? "silverTransmitStones" : "powder"]);
            var results = JsonSerializer.SerializeToElement(receipt, SummonCatalog.JsonOptions).GetProperty("results");
            Assert.True(!results[0].TryGetProperty("conversion", out var first) || first.ValueKind == JsonValueKind.Null);
            foreach (var card in results.EnumerateArray().Skip(1))
            {
                Assert.True(card.TryGetProperty("conversion", out var conversion), "卡片缺少实际折算明细");
                Assert.Equal(heroes ? 600 : artifact.SellGold, conversion.GetProperty("gold").GetInt32());
                Assert.Equal(heroes ? 0 : artifact.SellPowder, conversion.GetProperty("powder").GetInt32());
                Assert.Equal(heroes ? 1 : 0, conversion.GetProperty("silverTransmitStones").GetInt32());
                Assert.Equal(heroes ? "ma_elemental_1" : null, conversion.GetProperty("flowerId").GetString());
                Assert.Equal(heroes ? 4 : 0, conversion.GetProperty("flowers").GetInt32());
            }
            var retry = await store.Draw(player, request, default);
            Assert.Equal(receipt.DrawTotal, retry.DrawTotal);
            Assert.Equal(receipt.Results, retry.Results);
            var single = await store.Draw(player, request with { RequestId = SocialFixture.Id(), Count = 1 }, default);
            Assert.True(Assert.Single(single.Results).Converted);
            var singleCard = JsonSerializer.SerializeToElement(single, SummonCatalog.JsonOptions).GetProperty("results")[0];
            Assert.Equal(results[1].GetProperty("conversion").GetRawText(), singleCard.GetProperty("conversion").GetRawText());
        }
        Assert.Equal(10, await fixture.Count("SELECT COUNT(*) FROM inventory_hero_transfer WHERE player_id=@p", player));
        int other = 1 << ((bit + 1) % 5);
        await store.SaveSettings(player, other, default);
        var offer = state.Banners.Single(b => b.Id == "heroes");
        var kept = await store.Draw(player, new SummonRequest(SocialFixture.Id(), offer.Id, offer.Revision, 1, "bookmarks", AutoMask: other), default);
        Assert.False(Assert.Single(kept.Results).Converted);
        Assert.Null(kept.ConvertedMaterials);
    }

    // 无参数，返回 void。旧凭证只有折算标志和总额，读回时不得把整单收益附到单卡上。
    [Fact]
    public void EarlierReceiptsKeepAggregateBenefitsWithoutInventingCardAmounts()
    {
        const string json = """
            {"requestId":"past","results":[{"kind":"hero","stars":3,"converted":true}],"convertedMaterials":{"gold":1234}}
            """;
        var receipt = JsonSerializer.Deserialize<SummonReceipt>(json, SummonCatalog.JsonOptions)!;
        var result = Assert.Single(receipt.Results);
        Assert.True(result.Converted);
        Assert.Equal(1234, receipt.ConvertedMaterials!["gold"]);
        var card = JsonSerializer.SerializeToElement(result, SummonCatalog.JsonOptions);
        Assert.True(!card.TryGetProperty("conversion", out var detail) || detail.ValueKind == JsonValueKind.Null);
    }

    // 无参数，返回 Task。验证免费、史诗和普通书签共享累积进度，重试及并发领取不重复计数。
    [MySqlFact]
    public async Task DrawsAccumulateOnceAndEachCompletedBlockCanBeClaimedOnce()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        var initial = await client.GetFromJsonAsync<SummonState>("/api/summon");
        var pool = initial!.Banners.Single(b => b.Id == "covenant");
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var fund = new MySqlCommand("UPDATE summon_wallet SET epic_bookmarks=150,bookmarks=50 WHERE player_id=@p", db);
        fund.Parameters.AddWithValue("@p", player);
        await fund.ExecuteNonQueryAsync();

        // 参数 count 为抽数，payment 为支付类型，返回本次和重试共用的 SummonRequest。
        SummonRequest Request(int count, string payment) => new(SocialFixture.Id(), pool.Id, pool.Revision, count, payment);
        const string draw = "/api/summon/draw", claim = "/api/summon/stone";
        await SocialFixture.Post(client, draw, Request(1, "free"));
        var ten = Request(10, "epic_bookmarks");
        var receipts = await Task.WhenAll(SocialFixture.Post(client, draw, ten), SocialFixture.Post(client, draw, ten));
        Assert.All(receipts, r => Assert.Equal(100, r.GetProperty("epicBookmarks").GetInt32()));
        using var early = await client.PostAsJsonAsync(claim, new { ordinal = 1 });
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        await SocialFixture.Post(client, draw, Request(10, "bookmarks"));
        var first = await Task.WhenAll(SocialFixture.Post(client, claim, new { ordinal = 1 }),
            SocialFixture.Post(client, claim, new { ordinal = 1 }));
        Assert.All(first, r => Assert.Equal(initial.GoldTransmitStones + 1, r.GetProperty("goldTransmitStones").GetInt32()));
        await SocialFixture.Post(client, draw, Request(10, "epic_bookmarks"));
        await SocialFixture.Post(client, draw, Request(10, "epic_bookmarks"));
        var again = await SocialFixture.Post(client, claim, new { ordinal = 1 });
        Assert.Equal(1, again.GetProperty("stoneClaimed").GetInt32());
        var second = await SocialFixture.Post(client, claim, new { ordinal = 2 });
        Assert.Equal(initial.GoldTransmitStones + 2, second.GetProperty("goldTransmitStones").GetInt32());
        var state = await SocialFixture.Get(client, "/api/summon");
        Assert.Equal(41, state.GetProperty("drawTotal").GetInt32());
        Assert.Equal(2, state.GetProperty("stoneClaimed").GetInt32());
        Assert.Equal(2, await fixture.Count("SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='gold_transmit_stones' AND amount=1", player));
    }

    // 无参数，返回 Task。验证一次领取全部完整期次、保留剩余抽数，并发及旧请求只发一次。
    [MySqlFact]
    public async Task ClaimCollectsEveryReadyStoneInOneTransactionAndKeepsRemainder()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        var initial = (await client.GetFromJsonAsync<SummonState>("/api/summon"))!;
        var pool = initial.Banners.Single(b => b.Id == "covenant");
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var fund = new MySqlCommand("UPDATE summon_wallet SET bookmarks=350 WHERE player_id=@p", db);
        fund.Parameters.AddWithValue("@p", player);
        await fund.ExecuteNonQueryAsync();
        const string draw = "/api/summon/draw", claim = "/api/summon/stone";
        await SocialFixture.Post(client, draw, new SummonRequest(SocialFixture.Id(), pool.Id, pool.Revision, 1, "free"));
        for (int i = 0; i < 5; i++)
            await SocialFixture.Post(client, draw, new SummonRequest(SocialFixture.Id(), pool.Id, pool.Revision, 10, "bookmarks"));
        using var skip = await client.PostAsJsonAsync(claim, new { ordinal = 2 });
        Assert.Equal(HttpStatusCode.Conflict, skip.StatusCode);
        var replies = await Task.WhenAll(SocialFixture.Post(client, claim, new { ordinal = 1 }),
            SocialFixture.Post(client, claim, new { ordinal = 1 }));
        Assert.All(replies, reply =>
        {
            Assert.Equal(2, reply.GetProperty("stoneClaimed").GetInt64());
            Assert.Equal(initial.GoldTransmitStones + 2, reply.GetProperty("goldTransmitStones").GetInt32());
            Assert.Equal(51, reply.GetProperty("drawTotal").GetInt64());
        });
        Assert.Equal(new[] { 0, 2 }, replies.Select(r => r.GetProperty("granted").GetInt32()).Order());
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='gold_transmit_stones' AND amount=2", player));
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='summon.stone.claimed'", player));
        await SocialFixture.Post(client, draw, new SummonRequest(SocialFixture.Id(), pool.Id, pool.Revision, 10, "bookmarks"));
        var replay = await SocialFixture.Post(client, claim, new { ordinal = 1 });
        Assert.Equal(0, replay.GetProperty("granted").GetInt32());
        Assert.Equal(2, replay.GetProperty("stoneClaimed").GetInt64());
        var next = await SocialFixture.Post(client, claim, new { ordinal = 3 });
        Assert.Equal(1, next.GetProperty("granted").GetInt32());
        Assert.Equal(initial.GoldTransmitStones + 3, next.GetProperty("goldTransmitStones").GetInt32());
    }

    // 无参数，返回 Task。验证金光传承石余额只能容纳一颗时，两颗奖励整批拒绝，进度与账本不变。
    [MySqlFact]
    public async Task ClaimRejectsOverflowWithoutPartiallyCreditingOrAdvancing()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        await SocialFixture.Get(client, "/api/summon");
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var prepare = new MySqlCommand("""
            INSERT INTO summon_preferences(player_id,realm_id,draw_total)
              SELECT player_id,realm_id,40 FROM summon_wallet WHERE player_id=@p
              ON DUPLICATE KEY UPDATE draw_total=40;
            INSERT INTO summon_wallet_materials(player_id,realm_id,gold_transmit_stones)
              SELECT player_id,realm_id,999999999 FROM summon_wallet WHERE player_id=@p
              ON DUPLICATE KEY UPDATE gold_transmit_stones=999999999;
            """, db);
        prepare.Parameters.AddWithValue("@p", player);
        await prepare.ExecuteNonQueryAsync();
        using var rejected = await client.PostAsJsonAsync("/api/summon/stone", new { ordinal = 1 });
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        var state = await SocialFixture.Get(client, "/api/summon");
        Assert.Equal(0, state.GetProperty("stoneClaimed").GetInt64());
        Assert.Equal(999999999, state.GetProperty("goldTransmitStones").GetInt32());
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='gold_transmit_stones'", player));
    }

    // 无参数，返回 Task。验证重复处理默认关闭、非法掩码拒绝、跨会话读回和过期设置禁止误操作。
    [MySqlFact]
    public async Task SettingsArePersistedAndNeverSilentlyAppliedToAStaleDraw()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, _) = await fixture.Guest();
        using var client = guest;
        var initial = await client.GetFromJsonAsync<SummonState>("/api/summon");
        var pool = initial!.Banners.Single(b => b.Id == "covenant");
        const string route = "/api/summon/settings";
        using var bad = await client.PutAsJsonAsync(route, new { autoMask = 4096 });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        using var saved = await client.PutAsJsonAsync(route, new { autoMask = 1057 });
        saved.EnsureSuccessStatusCode();
        var state = await SocialFixture.Get(client, "/api/summon");
        Assert.Equal(1057, state.GetProperty("autoMask").GetInt32());
        using var stale = await client.PostAsJsonAsync("/api/summon/draw",
            new SummonRequest(SocialFixture.Id(), pool.Id, pool.Revision, 1, "free"));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.True((await SocialFixture.Get(client, "/api/summon")).GetProperty("freeAvailable").GetBoolean());
    }
}
