using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Entry;
using Microsoft.AspNetCore.Mvc.Testing;
using MySqlConnector;
using Xunit;

public sealed class WalletExchangeTests
{
    [Theory]
    [InlineData("/api/wallet/exchanges", "GET")]
    [InlineData("/api/wallet/exchanges", "POST")]
    [InlineData("/api/shop/catalog?category=normal", "GET")]
    [InlineData("/api/shop/exchanges", "POST")]
    public async Task ResourcePurchasesRequireAuthenticatedPlayer(string path, string method)
    {
        using var app = new WebApplicationFactory<Program>();
        using var http = app.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (method == "POST") request.Content = JsonContent.Create(new
            { requestId = SocialFixture.Id(), offerId = "energy.skystones", quantity = 1, revision = "unknown" });
        using var response = await http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [MySqlFact]
    public async Task QuotedQuantitiesCommitOncePreserveOverflowAndRejectChangedIntent()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, player) = await fixture.Guest();
        using (http)
        {
            var first = await SocialFixture.Get(http, "/api/wallet/exchanges");
            Assert.Equal(4, first.GetProperty("offers").GetArrayLength());
            await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
            await db.OpenAsync();
            using (var seed = new MySqlCommand("""
                INSERT INTO summon_wallet(player_id,realm_id,bookmarks,epic_bookmarks)
                  VALUES(@player,'undying-memory',0,0) ON DUPLICATE KEY UPDATE player_id=@player;
                INSERT INTO summon_wallet_materials(player_id,realm_id,skystones)
                  VALUES(@player,'undying-memory',120) ON DUPLICATE KEY UPDATE skystones=120;
                INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance)
                  VALUES(@player,'undying-memory','friendship',200),(@player,'undying-memory','leif',2)
                  ON DUPLICATE KEY UPDATE balance=VALUES(balance);
                UPDATE arena_tower_player SET flags=5,flag_clock=UTC_TIMESTAMP(6)
                  WHERE player_id=@player AND realm_id='undying-memory';
                """, db))
            {
                seed.Parameters.AddWithValue("@player", player);
                await seed.ExecuteNonQueryAsync();
            }
            var quote = await SocialFixture.Get(http, "/api/wallet/exchanges");
            string revision = quote.GetProperty("revision").GetString()!;
            var flags = Offer(quote, "flags.skystones");
            Assert.Equal(30, flags.GetProperty("price").GetInt32());
            Assert.Equal(5, flags.GetProperty("quantity").GetInt32());
            var command = new { requestId = SocialFixture.Id(), offerId = "flags.skystones", quantity = 2, revision };
            var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ =>
                http.PostAsJsonAsync("/api/wallet/exchanges", command)));
            try
            {
                foreach (var response in responses) response.EnsureSuccessStatusCode();
                var receipts = await Task.WhenAll(responses.Select(response => response.Content.ReadAsStringAsync()));
                Assert.All(receipts, receipt => Assert.Equal(receipts[0], receipt));
            }
            finally { foreach (var response in responses) response.Dispose(); }
            var after = await SocialFixture.Get(http, "/api/wallet/exchanges");
            Assert.Equal(60, Currency(after, "skystones"));
            Assert.Equal(15, Currency(after, "flags"));
            var summary = await SocialFixture.Get(http, "/api/mail/summary");
            Assert.Equal(15, summary.GetProperty("balances").GetProperty("flags").GetInt32());
            var tower = await SocialFixture.Get(http, "/api/arena/tower");
            Assert.Equal(15, tower.GetProperty("flags").GetInt32());
            await Reject(new { command.requestId, command.offerId, quantity = 1, revision }, "request_conflict");
            await Reject(new { requestId = SocialFixture.Id(), command.offerId, quantity = 0, revision }, "invalid_quantity", HttpStatusCode.BadRequest);
            await Reject(new { requestId = SocialFixture.Id(), command.offerId, quantity = 3, revision }, "insufficient_currency");
            await Reject(new { requestId = SocialFixture.Id(), command.offerId, quantity = 1, revision = "stale" }, "quote_changed");
            var leaf = Offer(after, "energy.leaf");
            Assert.Equal(1, leaf.GetProperty("price").GetInt32());
            Assert.Equal(80, leaf.GetProperty("quantity").GetInt32());
            long beforeEnergy = Currency(after, "energy");
            await SocialFixture.Post(http, "/api/wallet/exchanges", new
                { requestId = SocialFixture.Id(), offerId = "energy.leaf", quantity = 2, revision });
            var recharged = await SocialFixture.Get(http, "/api/wallet/exchanges");
            Assert.Equal(beforeEnergy + 160, Currency(recharged, "energy"));
            Assert.Equal(0, Currency(recharged, "leaf"));
            var cash = await SocialFixture.Get(http, "/api/shop/catalog?category=skystones");
            Assert.Equal(6, cash.GetProperty("offers").GetArrayLength());
            Assert.All(cash.GetProperty("offers").EnumerateArray(), offer =>
            {
                Assert.Equal("exchange", offer.GetProperty("payment").GetString());
                Assert.Equal("voucher", offer.GetProperty("currency").GetString());
                Assert.Equal(0, offer.GetProperty("maxQuantity").GetInt32());
            });
            foreach (var cashOffer in cash.GetProperty("offers").EnumerateArray())
            {
                using var attempted = await http.PostAsJsonAsync("/api/shop/exchanges", new
                    { requestId = SocialFixture.Id(), offerId = cashOffer.GetProperty("id").GetString(), quantity = 1, revision = cash.GetProperty("revision").GetString() });
                Assert.Equal(HttpStatusCode.Conflict, attempted.StatusCode);
                Assert.Equal("insufficient_currency", (await attempted.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
            }
            Assert.Equal(60, Currency(await SocialFixture.Get(http, "/api/wallet/exchanges"), "skystones"));

            async Task Reject(object input, string code, HttpStatusCode status = HttpStatusCode.Conflict)
            {
                using var response = await http.PostAsJsonAsync("/api/wallet/exchanges", input);
                Assert.Equal(status, response.StatusCode);
                Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
            }
        }
    }

    static JsonElement Offer(JsonElement page, string id) => page.GetProperty("offers").EnumerateArray()
        .Single(offer => offer.GetProperty("id").GetString() == id);
    static long Currency(JsonElement page, string id) => page.GetProperty("currencies").EnumerateArray()
        .Single(currency => currency.GetProperty("id").GetString() == id).GetProperty("balance").GetInt64();

    [MySqlFact]
    public async Task HeaderAndNormalShopShareTheSameFlagQuoteAndDailyQuota()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, player) = await fixture.Guest();
        using (http)
        {
            var wallet = await SocialFixture.Get(http, "/api/wallet/exchanges");
            var normal = await SocialFixture.Get(http, "/api/shop/catalog?category=normal");
            Assert.Equal(wallet.GetProperty("revision").GetString(), normal.GetProperty("revision").GetString());
            Assert.Equal(Offer(wallet, "flags.friendship").GetRawText(), Offer(normal, "flags.friendship").GetRawText());
            Assert.Equal(1, Offer(normal, "flags.friendship").GetProperty("limit").GetInt32());
            await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
            await db.OpenAsync();
            using (var seed = new MySqlCommand("""
                INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance)
                  VALUES(@player,'undying-memory','friendship',300)
                  ON DUPLICATE KEY UPDATE balance=VALUES(balance);
                """, db))
            {
                seed.Parameters.AddWithValue("@player", player);
                await seed.ExecuteNonQueryAsync();
            }
            string revision = wallet.GetProperty("revision").GetString()!;
            await SocialFixture.Post(http, "/api/wallet/exchanges", new
                { requestId = SocialFixture.Id(), offerId = "flags.friendship", quantity = 1, revision });
            var remaining = await SocialFixture.Get(http, "/api/shop/catalog?category=normal");
            Assert.Equal(0, Offer(remaining, "flags.friendship").GetProperty("remaining").GetInt32());
            Assert.Equal(0, Offer(remaining, "flags.friendship").GetProperty("maxQuantity").GetInt32());
            using var duplicate = await http.PostAsJsonAsync("/api/shop/exchanges", new
                { requestId = SocialFixture.Id(), offerId = "flags.friendship", quantity = 1, revision });
            Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
            Assert.Equal("shop_limit", (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
            Assert.Equal(200, Currency(await SocialFixture.Get(http, "/api/wallet/exchanges"), "friendship"));
        }
    }

    [MySqlFact]
    public async Task SpendingPurchasedFlagsRetainsOverflowAndStartsFreshRecoveryBelowCap()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, player) = await fixture.Guest();
        using (http)
        {
            await SocialFixture.Get(http, "/api/wallet/exchanges");
            await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
            await db.OpenAsync();
            await using var tx = await db.BeginTransactionAsync();
            using (var owner = new MySqlCommand("SELECT id FROM arena_player WHERE id=@player FOR UPDATE;", db, tx))
            {
                owner.Parameters.AddWithValue("@player", player);
                Assert.NotNull(await owner.ExecuteScalarAsync());
            }
            async Task Seed(int flags)
            {
                using var seed = new MySqlCommand("UPDATE arena_tower_player SET flags=@flags,flag_clock=DATE_SUB(UTC_TIMESTAMP(6),INTERVAL 10 HOUR) WHERE player_id=@player;", db, tx);
                seed.Parameters.AddWithValue("@player", player); seed.Parameters.AddWithValue("@flags", flags);
                await seed.ExecuteNonQueryAsync();
            }
            await Seed(15);
            Assert.Equal(15, await PlayerFlags.Read(db, tx, player, default));
            await PlayerFlags.Change(db, tx, player, -1, default);
            Assert.Equal(14, await PlayerFlags.Read(db, tx, player, default));
            await Seed(5);
            await PlayerFlags.Change(db, tx, player, -1, default);
            Assert.Equal(4, await PlayerFlags.Read(db, tx, player, default));
            await tx.RollbackAsync();
        }
    }
}
