using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.Inventory;
using AstralOath.Server.Summon;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

public sealed class CommerceFlowTests
{
    const string Shop = "/api/shop/catalog?category=";
    const string Exchange = "/api/shop/exchanges";

    static long Currency(JsonElement page, string key) => page.GetProperty("currencies").EnumerateArray()
        .Single(x => x.GetProperty("id").GetString() == key).GetProperty("balance").GetInt64();
    static JsonElement Material(JsonElement page, string key) => page.GetProperty("offers").EnumerateArray()
        .First(x => x.GetProperty("material").GetString() == key);
    static object Buy(JsonElement page, JsonElement line, int quantity = 1) => new
    {
        requestId = SocialFixture.Id(),
        offerId = line.GetProperty("id").GetString(),
        revision = page.GetProperty("revision").GetString(),
        quantity
    };
    static async Task Error(HttpClient client, object input, string error)
    {
        using var failed = await client.PostAsJsonAsync(Exchange, input);
        Assert.Equal(HttpStatusCode.Conflict, failed.StatusCode);
        Assert.Equal(error, (await failed.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }
    static async Task Seed(string player, string id, int quantity)
    {
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var cmd = new MySqlCommand("""
            INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance)
            VALUES(@player,'undying-memory',@id,@amount) ON DUPLICATE KEY UPDATE balance=@amount;
            """, db);
        cmd.Parameters.AddWithValue("@player", player);
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@amount", quantity);
        await cmd.ExecuteNonQueryAsync();
    }

    [MySqlFact]
    public async Task VouchersAreBagMaterialsAndOnlyTheFirstPurchaseOfEachTierDoubles()
    {
        await using var f = await SocialFixture.Create();
        var (client, player) = await f.Guest(); using var lifetime = client;
        await SocialFixture.Get(client, "/api/wallet/exchanges");
        await Seed(player, "voucher", 5000);
        var page = await SocialFixture.Get(client, Shop + "skystones");
        var line = Material(page, "skystones");
        int price = line.GetProperty("price").GetInt32(), qty = line.GetProperty("quantity").GetInt32();
        long previous = Currency(page, "skystones");
        var buy = Buy(page, line, 2);
        var pair = await Task.WhenAll(SocialFixture.Post(client, Exchange, buy), SocialFixture.Post(client, Exchange, buy));
        foreach (var receipt in pair)
            Assert.Equal(qty * 3, receipt.GetProperty("rewards")[0].GetProperty("quantity").GetInt32());
        var now = pair[0].GetProperty("page");
        Assert.Equal(previous + 3L * qty, Currency(now, "skystones"));
        Assert.Equal(5000 - 2L * price, Currency(now, "voucher"));
        Assert.Equal(0, Material(now, "skystones").GetProperty("bonusQuantity").GetInt32());
        Assert.True(now.GetProperty("offers")[1].GetProperty("bonusQuantity").GetInt32() > 0);
        var second = await SocialFixture.Post(client, Exchange, Buy(now, Material(now, "skystones")));
        Assert.Equal(qty, second.GetProperty("rewards")[0].GetProperty("quantity").GetInt32());
        Assert.Equal(previous + 4L * qty, Currency(second.GetProperty("page"), "skystones"));
        Assert.Equal(2, await f.Count("SELECT COUNT(*) FROM commerce_exchange WHERE player_id=@p AND cost_currency='voucher'", player));
    }

    [MySqlFact]
    public async Task SharedDailyGiftGrantsAllRewardsExactlyOnce()
    {
        await using var f = await SocialFixture.Create();
        var (client, _) = await f.Guest(); using var lifetime = client;
        var page = await SocialFixture.Get(client, Shop + "normal");
        var gift = page.GetProperty("offers").EnumerateArray().Single(x => x.GetProperty("currency").GetString() == "free");
        Assert.Equal(1, gift.GetProperty("maxQuantity").GetInt32());
        var input = Buy(page, gift);
        var pair = await Task.WhenAll(SocialFixture.Post(client, Exchange, input), SocialFixture.Post(client, Exchange, input));
        var after = pair[0].GetProperty("page");
        Assert.Equal(2, pair[0].GetProperty("rewards").GetArrayLength());
        Assert.Equal(Currency(page, "energy") + 40, Currency(after, "energy"));
        Assert.Equal(Currency(page, "gold") + 150000, Currency(after, "gold"));
        await Error(client, Buy(page, gift), "shop_limit");
    }

    sealed class ShopClock(DateTimeOffset instant) : TimeProvider
    {
        internal DateTimeOffset Now = instant;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [MySqlFact]
    public async Task PowderGivesRealArtifactsRefreshesMonthlyQuotaAndRejectsStaleRotations()
    {
        await using var f = await SocialFixture.Create();
        var (owner, player) = await f.Guest(); using var lifetime = owner;
        var clock = new ShopClock(DateTimeOffset.Parse("2026-12-31T15:59:59Z"));
        using var app = f.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var client = app.CreateBattleClient();
        client.DefaultRequestHeaders.Authorization = owner.DefaultRequestHeaders.Authorization;
        await SocialFixture.Get(client, "/api/wallet/exchanges");
        await Seed(player, "powder", 100000);
        var page = await SocialFixture.Get(client, Shop + "powder");
        var pickups = page.GetProperty("offers").EnumerateArray().Where(x => x.GetProperty("period").GetString() == "banner").ToArray();
        Assert.Equal(new[] { "efk02", "efm20" }, pickups.Select(x => x.GetProperty("artifactId").GetString()).Order());
        var pickup = pickups.Single(x => x.GetProperty("artifactId").GetString() == "efm20");
        var active = page.GetProperty("offers").EnumerateArray().Where(x => x.GetProperty("period").GetString() == "rotation").ToArray();
        Assert.Equal(8, active.Select(x => x.GetProperty("artifactId").GetString()).Distinct().Count());
        var roll = Buy(page, active[0]);
        var command = Buy(page, pickup);
        await SocialFixture.Post(client, Exchange, command);
        await SocialFixture.Post(client, Exchange, command);
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM inventory_artifact WHERE player_id=@p AND template_id='efm20'", player));
        var bottle = Material(page, "bottle");
        await SocialFixture.Post(client, Exchange, Buy(page, bottle));
        await Error(client, Buy(page, bottle), "shop_limit");
        clock.Now = clock.Now.AddSeconds(1);
        var newMonth = await SocialFixture.Get(client, Shop + "powder");
        Assert.Equal(1, Material(newMonth, "bottle").GetProperty("remaining").GetInt32());
        clock.Now = clock.Now.AddDays(180);
        await Error(client, roll, "quote_changed");
        await SocialFixture.Post(client, Exchange, command);
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM inventory_artifact WHERE player_id=@p AND template_id='efm20'", player));
    }

    [MySqlFact]
    public async Task RankPacksUnlockForSevenDaysDeliverOnceAndRequireMailClaim()
    {
        await using var f = await SocialFixture.Create();
        var (client, player) = await f.Guest(); using var lifetime = client;
        var initial = await SocialFixture.Get(client, Shop + "packs");
        Assert.Equal(20, initial.GetProperty("offers").GetArrayLength());
        var first = initial.GetProperty("offers")[0];
        Assert.True(first.GetProperty("rankLocked").GetBoolean());
        await Error(client, Buy(initial, first), "shop_rank_locked");
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using (var seed = new MySqlCommand("""
            INSERT INTO player_rank_progress(player_id,realm_id,experience)
            SELECT @p,'undying-memory',experience FROM player_rank_level_config WHERE `rank`=10
            ON DUPLICATE KEY UPDATE experience=VALUES(experience);
            INSERT INTO game_operation_audit(operation,actor_type,actor_id,subject_type,subject_id,occurred_at)
            VALUES('account.rank_up','arena_player',@p,'account_rank','10',UTC_TIMESTAMP(6));
            """, db))
        {
            seed.Parameters.AddWithValue("@p", player);
            await seed.ExecuteNonQueryAsync();
        }
        var active = await SocialFixture.Get(client, Shop + "packs");
        var offer = active.GetProperty("offers").EnumerateArray().First(x => x.GetProperty("requiredRank").GetInt32() == 10);
        Assert.Equal(1, offer.GetProperty("maxQuantity").GetInt32());
        Assert.Equal(7, offer.GetProperty("durationDays").GetInt32());
        var command = Buy(active, offer);
        var pair = await Task.WhenAll(SocialFixture.Post(client, Exchange, command), SocialFixture.Post(client, Exchange, command));
        string? mail = pair[0].GetProperty("deliveryId").GetString();
        Assert.False(string.IsNullOrEmpty(mail));
        Assert.Equal(mail, pair[1].GetProperty("deliveryId").GetString());
        await Error(client, Buy(active, offer), "shop_limit");
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='heroTicket45'", player));
        var claim = new { requestId = SocialFixture.Id(), deliveryId = mail };
        await SocialFixture.Post(client, "/api/mail/claim", claim);
        await SocialFixture.Post(client, "/api/mail/claim", claim);
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='heroTicket45'", player));
        var clock = new ShopClock(DateTimeOffset.UtcNow.AddDays(8));
        using var later = f.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var expired = later.CreateBattleClient();
        expired.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        var page = await SocialFixture.Get(expired, Shop + "packs");
        Assert.DoesNotContain(page.GetProperty("offers").EnumerateArray(), x => x.GetProperty("requiredRank").GetInt32() == 10);
        await Error(expired, Buy(active, offer), "quote_changed");
        Assert.Equal(mail, (await SocialFixture.Post(expired, Exchange, command)).GetProperty("deliveryId").GetString());
    }

    [MySqlFact]
    public async Task HeroTicketCannotChooseItsTargetAndRetriesRecoverTheOriginalRoll()
    {
        await using var f = await SocialFixture.Create();
        var (client, player) = await f.Guest(); using var lifetime = client;
        await SocialFixture.Get(client, "/api/wallet/exchanges");
        await Seed(player, "heroTicket45", 1);
        const string path = "/api/inventory/choices/heroTicket45";
        var options = await SocialFixture.Get(client, path);
        var eligible = options.GetProperty("templateIds").EnumerateArray().Select(x => x.GetString()).ToArray();
        Assert.NotEmpty(eligible);
        using (var forced = await client.PostAsJsonAsync(path, new { requestId = SocialFixture.Id(), templateId = eligible[0] }))
            Assert.Equal(HttpStatusCode.BadRequest, forced.StatusCode);
        var input = new { requestId = SocialFixture.Id(), templateId = "random" };
        var pair = await Task.WhenAll(SocialFixture.Post(client, path, input), SocialFixture.Post(client, path, input));
        Assert.Equal(pair[0].GetProperty("templateId").GetString(), pair[1].GetProperty("templateId").GetString());
        Assert.Contains(pair[0].GetProperty("templateId").GetString(), eligible);
        Assert.InRange(pair[0].GetProperty("stars").GetInt32(), 4, 5);
        Assert.Equal(0, (await SocialFixture.Get(client, path)).GetProperty("quantity").GetInt32());
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='heroTicket45' AND delta=-1", player));
    }

    /// <summary>参数 itemId 是签到背包中的原始物品编号，kind 是奖励类型。返回 void，校验限次活动券和对应常驻池的资格与概率。</summary>
    [Theory]
    [InlineData("sp_herobox_3", "hero")]
    [InlineData("sp_artibox_3", "artifact")]
    public void MerurinTicketPreviewUsesConfiguredGradesAndOnlySummonableTemplates(string itemId, string kind)
    {
        var catalog = SummonCatalog.Load(ArtifactCatalogReader.Load());
        var preview = InventoryStore.PreviewChoice(itemId, 2, 15, catalog);
        Assert.Equal(kind, preview.Kind);
        Assert.Equal(2, preview.Quantity);
        Assert.NotNull(preview.Stars);
        Assert.NotNull(preview.Probabilities);
        Assert.Equal(preview.TemplateIds.Length, preview.Stars.Length);
        Assert.Equal(preview.TemplateIds.Length, preview.Probabilities.Length);
        var grades = kind == "hero" ? catalog.HeroGrades : catalog.ArtifactGrades;
        Assert.Equal(preview.TemplateIds.Select(id => grades[id]), preview.Stars);
        Assert.Equal(.15, preview.Probabilities.Where((_, i) => preview.Stars[i] == 5).Sum(), 10);
        Assert.Equal(.85, preview.Probabilities.Where((_, i) => preview.Stars[i] == 4).Sum(), 10);
        if (kind == "hero") Assert.Equal(catalog.HeroTicketCandidates(), preview.TemplateIds);
        else Assert.Equal(catalog.Artifacts.Templates.Where(item => item.CanSummon && item.Stars is 4 or 5)
            .Select(item => item.Id).Order(StringComparer.Ordinal), preview.TemplateIds);
    }

    [MySqlFact]
    public async Task TicketOddsArePublishedBeforePurchaseAndUseTheActualEligiblePool()
    {
        await using var f = await SocialFixture.Create();
        var (client, player) = await f.Guest();
        using var lifetime = client;
        foreach (string ticket in new[] { "heroTicket45", "heroTicket5", "artifactTicket5", "sp_herobox_3", "sp_artibox_3" })
        {
            string path = "/api/inventory/choices/" + ticket;
            var preview = await SocialFixture.Get(client, path);
            Assert.Equal(0, preview.GetProperty("quantity").GetInt32());
            var names = preview.GetProperty("templateIds").EnumerateArray().Select(x => x.GetString()).ToArray();
            var rates = preview.GetProperty("probabilities").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            var stars = preview.GetProperty("stars").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            Assert.Equal(names.Length, rates.Length);
            Assert.Equal(names.Length, stars.Length);
            Assert.Equal(names.Length, names.Distinct().Count());
            Assert.DoesNotContain("c5071", names);
            Assert.Equal(1d, rates.Sum(), 10);
            bool mixedGrades = ticket is "heroTicket45" or "sp_herobox_3" or "sp_artibox_3";
            Assert.Equal(mixedGrades ? .15 : 1, rates.Where((_, i) => stars[i] == 5).Sum(), 10);
            Assert.Equal(mixedGrades ? .85 : 0, rates.Where((_, i) => stars[i] == 4).Sum(), 10);
            foreach (var group in rates.Zip(stars).GroupBy(x => x.Second))
                Assert.Single(group.Select(x => x.First).Distinct());
            await Seed(player, ticket, 1);
            var result = await SocialFixture.Post(client, path, new { requestId = SocialFixture.Id(), templateId = "random" });
            int index = Array.IndexOf(names, result.GetProperty("templateId").GetString());
            Assert.InRange(index, 0, names.Length - 1);
            Assert.True(rates[index] > 0);
            Assert.Equal(stars[index], result.GetProperty("stars").GetInt32());
        }
    }

    [MySqlFact]
    public async Task EveryConfiguredShopExchangeDeliversAtLeastOnceWithItsAuthoritativeCost()
    {
        await using var f = await SocialFixture.Create();
        var (client, player) = await f.Guest();
        using var lifetime = client;
        await SocialFixture.Get(client, "/api/wallet/exchanges");
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using (var seed = new MySqlCommand("""
            INSERT INTO summon_wallet(player_id,realm_id,bookmarks,epic_bookmarks)
              VALUES(@player,'undying-memory',0,0) ON DUPLICATE KEY UPDATE player_id=@player;
            INSERT INTO summon_wallet_materials(player_id,realm_id,skystones,gold_transmit_stones)
              VALUES(@player,'undying-memory',100000,100000)
              ON DUPLICATE KEY UPDATE skystones=100000,gold_transmit_stones=100000;
            INSERT INTO player_rank_progress(player_id,realm_id,experience)
              SELECT @player,'undying-memory',experience FROM player_rank_level_config WHERE `rank`=70
              ON DUPLICATE KEY UPDATE experience=VALUES(experience);
            INSERT INTO game_operation_audit(operation,actor_type,actor_id,subject_type,subject_id,occurred_at)
              VALUES('account.rank_up','arena_player',@player,'account_rank','70',UTC_TIMESTAMP(6));
            """, db))
        {
            seed.Parameters.AddWithValue("@player", player);
            await seed.ExecuteNonQueryAsync();
        }
        foreach (string material in new[] { "leif", "friendship", "voucher", "powder", "silverTransmitStones" })
            await Seed(player, material, 100000);
        foreach (string category in new[] { "normal", "sky", "transmit", "powder", "skystones", "packs" })
        {
            var all = await SocialFixture.Get(client, Shop + category);
            Assert.NotEmpty(all.GetProperty("offers").EnumerateArray());
            foreach (var offer in all.GetProperty("offers").EnumerateArray())
            {
                string id = offer.GetProperty("id").GetString()!;
                var current = await SocialFixture.Get(client, Shop + category);
                var row = current.GetProperty("offers").EnumerateArray().Single(x => x.GetProperty("id").GetString() == id);
                Assert.True(row.GetProperty("maxQuantity").GetInt32() > 0, id);
                var receipt = await SocialFixture.Post(client, Exchange, Buy(current, row));
                var price = row.GetProperty("price").GetInt32();
                string currency = row.GetProperty("currency").GetString()!;
                if (price > 0)
                    Assert.Equal(Currency(current, currency) - price, Currency(receipt.GetProperty("page"), currency));
                int extras = row.TryGetProperty("extraRewards", out var extra) && extra.ValueKind == JsonValueKind.Array
                    ? extra.GetArrayLength() : 0;
                Assert.Equal(1 + extras, receipt.GetProperty("rewards").GetArrayLength());
                if (category == "packs")
                    await SocialFixture.Post(client, "/api/mail/claim", new
                    {
                        requestId = SocialFixture.Id(),
                        deliveryId = receipt.GetProperty("deliveryId").GetString()
                    });
            }
        }
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='stigma' AND delta=400", player));
        Assert.Equal(20, await f.Count("SELECT COUNT(*) FROM commerce_exchange WHERE player_id=@p AND category='packs' AND cost_quantity=0", player));
    }
}
