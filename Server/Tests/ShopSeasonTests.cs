using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Server.Shop;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class ShopSeasonTests
{
    const string Shop = "/api/shop/arena";
    const string Buy = "/api/shop/exchanges";
    const string Bag = "/api/inventory/equipment";
    const string Seed = """
        INSERT INTO arena_tower_wallet(player_id,realm_id,currency_id,balance)
        VALUES(@p,'undying-memory','conquest_point',12000);
        """;

    static JsonElement Line(JsonElement page, string id) => page.GetProperty("offers").EnumerateArray()
        .Single(row => row.GetProperty("id").GetString() == id);

    static async Task Execute(string player, string sql, object? value = null)
    {
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var command = new MySqlCommand(sql, db);
        command.Parameters.AddWithValue("@p", player);
        if (value != null) command.Parameters.AddWithValue("@value", value);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    static async Task Error(HttpResponseMessage response, string code, HttpStatusCode status = HttpStatusCode.Conflict)
    {
        using (response)
        {
            Assert.Equal(status, response.StatusCode);
            Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
    }

    [MySqlFact]
    public async Task SeasonPurchasesGrantSixDistinctUpgradeableSpeedPiecesWithExactInitialStats()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, player) = await fixture.Guest();
        using var lifetime = http;
        await Execute(player, Seed);
        var initial = await SocialFixture.Get(http, Shop);
        var catalog = await SocialFixture.Get(http, "/api/shop/catalog?category=arena");
        var page = catalog;
        Assert.Equal(initial.GetProperty("revision").GetString(), page.GetProperty("revision").GetString());
        Assert.Equal(12, page.GetProperty("offers").GetArrayLength());
        Assert.Equal(0, Line(page, "energy").GetProperty("listPrice").GetInt32());
        Assert.Equal(JsonValueKind.Null, Line(initial, "energy").GetProperty("equipment").ValueKind);
        Assert.Equal(JsonValueKind.Null, Line(catalog, "energy").GetProperty("equipment").ValueKind);
        int balance = 12000;
        foreach (char suffix in "whanrb")
        {
            string offer = "s1_speed_" + suffix, template = "eah31" + suffix;
            var line = Line(page, offer);
            Assert.Equal(template, line.GetProperty("material").GetString());
            Assert.Equal("conquest_point", line.GetProperty("currency").GetString());
            Assert.Equal("exchange", line.GetProperty("payment").GetString());
            Assert.Equal(1800, line.GetProperty("listPrice").GetInt32());
            Assert.Equal(1800, line.GetProperty("price").GetInt32());
            Assert.Equal(1, line.GetProperty("maxQuantity").GetInt32());
            Assert.Equal(0, line.GetProperty("owned").GetInt32());
            var input = new { requestId = SocialFixture.Id(), offerId = offer, quantity = 1,
                revision = page.GetProperty("revision").GetString(), price = 1, material = "gold" };
            var pair = await Task.WhenAll(SocialFixture.Post(http, Buy, input), SocialFixture.Post(http, Buy, input));
            Assert.True(JsonElement.DeepEquals(pair[0], pair[1]));
            var reward = Assert.Single(pair[0].GetProperty("rewards").EnumerateArray());
            Assert.Equal(template, reward.GetProperty("id").GetString());
            Assert.Equal(1, reward.GetProperty("quantity").GetInt32());
            page = pair[0].GetProperty("page");
            balance -= 1800;
            Assert.Equal(balance, page.GetProperty("balance").GetInt32());
            Assert.Equal(1, Line(page, offer).GetProperty("owned").GetInt32());
            Assert.Equal(0, Line(page, offer).GetProperty("remaining").GetInt32());
            Assert.Equal(0, Line(page, offer).GetProperty("maxQuantity").GetInt32());
            await Error(await http.PostAsJsonAsync(Buy, input with { requestId = SocialFixture.Id() }), "shop_limit");
        }
        var bag = await SocialFixture.Get(http, Bag);
        Assert.Equal(6, bag.GetProperty("version").GetInt64());
        Assert.Equal(6, bag.GetProperty("used").GetInt32());
        Check("w", "weapon", "荣耀斗士战斧", "attack:103", "attackPct:800,critDamageBp:700,critChanceBp:500,speed:5");
        Check("h", "helmet", "荣耀斗士头盔", "health:553", "attackPct:800,critDamageBp:700,critChanceBp:500,speed:5");
        Check("a", "armor", "荣耀斗士胸甲", "defense:62", "healthPct:800,critDamageBp:700,critChanceBp:500,speed:5");
        Check("n", "necklace", "荣耀斗士颈甲", "critDamageBp:1400", "attackPct:800,healthPct:800,critChanceBp:500,speed:5");
        Check("r", "ring", "荣耀斗士拳套", "attackPct:1300", "healthPct:800,critDamageBp:700,critChanceBp:500,speed:5");
        Check("b", "boots", "荣耀斗士战靴", "speed:9", "attackPct:900,critDamageBp:800,critChanceBp:500,healthPct:800");
        Assert.Equal(6, await fixture.Count("""
            SELECT COUNT(*) FROM commerce_exchange WHERE player_id=@p AND period_key='all' AND category='arena'
              AND cost_currency='conquest_point' AND cost_quantity=1800 AND grant_quantity=1 AND purchase_quantity=1
            """, player));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM inventory_artifact_material WHERE player_id=@p AND material_id LIKE 'eah31%'", player));
        await SocialFixture.Post(http, "/api/development/gm/actions",
            new { requestId = SocialFixture.Id(), action = "set", key = "gold", value = 2_000_000 });
        await SocialFixture.Post(http, "/api/development/gm/actions",
            new { requestId = SocialFixture.Id(), action = "set", key = "ma_est6e", value = 7 });
        var axe = bag.GetProperty("items")[0].GetProperty("instanceId").GetString();
        await SocialFixture.Post(http, $"{Bag}/{axe}/enhance", new { requestId = SocialFixture.Id(),
            expectedVersion = bag.GetProperty("version").GetInt64(), materials = new[] { new { kind = "ma_est6e", quantity = 7 } } });
        var enhanced = (await SocialFixture.Get(http, Bag)).GetProperty("items")[0];
        Assert.Equal(axe, enhanced.GetProperty("instanceId").GetString());
        Assert.Equal(15, enhanced.GetProperty("enhanceLevel").GetInt32());
        Assert.Equal(515, enhanced.GetProperty("mainStat").GetProperty("value").GetInt32());
        Assert.Equal(5, enhanced.GetProperty("substats").EnumerateArray().Sum(s => s.GetProperty("enhancementCount").GetInt32()));
        var refreshed = await SocialFixture.Get(http, Shop);
        Assert.True(JsonElement.DeepEquals(Line(initial, "s1_speed_w").GetProperty("equipment"),
            Line(refreshed, "s1_speed_w").GetProperty("equipment")));

        void Check(string suffix, string slot, string name, string main, string subs)
        {
            var line = Line(initial, "s1_speed_" + suffix);
            Assert.Equal(name, line.GetProperty("name").GetString());
            Assert.EndsWith("Arena026", line.GetProperty("icon").GetString());
            var piece = Assert.Single(bag.GetProperty("items").EnumerateArray(), x => x.GetProperty("templateId").GetString() == "eah31" + suffix);
            var equipment = line.GetProperty("equipment");
            Assert.True(JsonElement.DeepEquals(equipment, Line(catalog, "s1_speed_" + suffix).GetProperty("equipment")));
            Assert.True(JsonElement.DeepEquals(equipment, Line(page, "s1_speed_" + suffix).GetProperty("equipment")));
            Assert.Equal("", equipment.GetProperty("instanceId").GetString());
            static EquipmentStat Value(JsonElement stat) => new(stat.GetProperty("kind").GetString()!, stat.GetProperty("value").GetInt32());
            Assert.Equal(39, EquipmentScoreCalculator.Calculate(Value(equipment.GetProperty("mainStat")),
                equipment.GetProperty("substats").EnumerateArray().Select(Value).ToArray()));
            foreach (var property in piece.EnumerateObject())
                if (property.Name != "instanceId")
                    Assert.True(JsonElement.DeepEquals(property.Value, equipment.GetProperty(property.Name)), property.Name);
            Assert.Equal(slot, piece.GetProperty("slot").GetString());
            Assert.Equal("speed", piece.GetProperty("setId").GetString());
            Assert.Equal("epic", piece.GetProperty("grade").GetString());
            Assert.Equal(88, piece.GetProperty("itemLevel").GetInt32());
            Assert.Equal(0, piece.GetProperty("enhanceLevel").GetInt32());
            Assert.True(piece.GetProperty("enhancementSupported").GetBoolean());
            Assert.Equal(main, Stat(piece.GetProperty("mainStat")));
            var stats = piece.GetProperty("substats").EnumerateArray();
            Assert.Equal(subs, string.Join(",", stats.Select(Stat)));
            Assert.All(stats, stat => Assert.Equal(0, stat.GetProperty("enhancementCount").GetInt32()));
            string preview = "88级传说 · 速度套装\n主属性  " + Label(piece.GetProperty("mainStat")) +
                "\n副属性  " + string.Join(" · ", stats.Select(Label));
            Assert.Equal(preview, line.GetProperty("description").GetString());
            static string Stat(JsonElement stat) => stat.GetProperty("kind").GetString() + ":" + stat.GetProperty("value").GetInt32();
            static string Label(JsonElement stat)
            {
                string kind = stat.GetProperty("kind").GetString()!;
                string name = kind switch
                {
                    "attack" or "attackPct" => "攻击力", "health" or "healthPct" => "生命值", "defense" => "防御力",
                    "speed" => "速度", "critDamageBp" => "暴击伤害", "critChanceBp" => "暴击率", _ => throw new InvalidDataException()
                };
                int value = stat.GetProperty("value").GetInt32();
                return name + " +" + (kind is "attack" or "health" or "defense" or "speed" ? value.ToString() : value / 100 + "%");
            }
        }
    }

    [MySqlFact]
    public async Task PreSeasonReceiptReplaysBeforeQuoteValidationWithoutAnotherDebit()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, player) = await fixture.Guest();
        using var lifetime = http;
        await Execute(player, Seed);
        var page = await SocialFixture.Get(http, Shop);
        var input = new CommerceBuy(SocialFixture.Id(), "gear1", 1, page.GetProperty("revision").GetString()!);
        await SocialFixture.Post(http, Buy, input);
        // Model a committed order from the previous catalog, before listPrice and equipment existed.
        var old = input with { Revision = "previous" };
        byte[] fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(old, CommerceCatalog.Json));
        await Execute(player, """
            UPDATE commerce_exchange SET fingerprint=@value,
                receipt=JSON_SET(JSON_REMOVE(receipt,'$.page.offers[2].listPrice','$.page.offers[6].equipment'),'$.page.revision','previous')
            WHERE player_id=@p
            """, fingerprint);
        var replay = (await SocialFixture.Post(http, Buy, old)).GetProperty("page");
        Assert.Equal("previous", replay.GetProperty("revision").GetString());
        Assert.Equal(0, Line(replay, "gear1").GetProperty("listPrice").GetInt32());
        Assert.Equal(JsonValueKind.Null, Line(replay, "s1_speed_w").GetProperty("equipment").ValueKind);
        await Error(await http.PostAsJsonAsync(Buy, old with { RequestId = SocialFixture.Id() }), "quote_changed");
        Assert.Equal(11970, (await SocialFixture.Get(http, Shop)).GetProperty("balance").GetInt32());
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM commerce_exchange WHERE player_id=@p", player));
    }

    [MySqlFact]
    public async Task LegacyArenaOrderIdCannotBeChargedAgainUnderAFreshQuote()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, player) = await fixture.Guest();
        using var lifetime = http;
        await Execute(player, Seed);
        string request = SocialFixture.Id();
        await Execute(player, """
            INSERT INTO shop_exchange(player_id,realm_id,request_id,shop_id,offer_id,period_key,price,material_id,quantity)
            VALUES(@p,'undying-memory',@value,'arena','gear1','all',30,'ma_est2e',1)
            """, request);
        var page = await SocialFixture.Get(http, Shop);
        var order = new CommerceBuy(request, "gear1", 1, page.GetProperty("revision").GetString()!);
        await Error(await http.PostAsJsonAsync(Buy, order), "request_conflict");
        await Error(await http.PostAsJsonAsync(Buy, order with { OfferId = "s1_speed_w" }), "request_conflict");
        Assert.Equal(12000, (await SocialFixture.Get(http, Shop)).GetProperty("balance").GetInt32());
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM commerce_exchange WHERE player_id=@p", player));
    }

    [MySqlFact]
    public async Task SeasonQuotaAndEquipmentCapacityRemainAtomicOnContentionAndRetry()
    {
        await using var fixture = await SocialFixture.Create();
        var (http, player) = await fixture.Guest();
        using var lifetime = http;
        var page = await SocialFixture.Get(http, Shop);
        var order = new { requestId = SocialFixture.Id(), offerId = "s1_speed_w", quantity = 1, revision = page.GetProperty("revision").GetString() };
        await Error(await http.PostAsJsonAsync(Buy, order), "insufficient_currency");
        await Execute(player, Seed);
        await Execute(player, "UPDATE arena_tower_wallet SET balance=1620 WHERE player_id=@p AND currency_id='conquest_point'");
        await Error(await http.PostAsJsonAsync(Buy, order), "insufficient_currency");
        var shortfall = await SocialFixture.Get(http, Shop);
        Assert.Equal(1620, shortfall.GetProperty("balance").GetInt32());
        Assert.Equal(0, Line(shortfall, order.offerId).GetProperty("maxQuantity").GetInt32());
        Assert.Equal(1, Line(shortfall, order.offerId).GetProperty("remaining").GetInt32());
        await Execute(player, "UPDATE arena_tower_wallet SET balance=12000 WHERE player_id=@p AND currency_id='conquest_point'");
        await Error(await http.PostAsJsonAsync(Buy, order with { revision = "old" }), "quote_changed");
        await Error(await http.PostAsJsonAsync(Buy, order with { quantity = 2 }), "shop_limit");
        await Error(await http.PostAsJsonAsync("/api/wallet/exchanges", order), "invalid_shop_offer", HttpStatusCode.BadRequest);
        var contender = order with { requestId = SocialFixture.Id() };
        var pair = await Task.WhenAll(http.PostAsJsonAsync(Buy, order), http.PostAsJsonAsync(Buy, contender));
        using var success = Assert.Single(pair, response => response.IsSuccessStatusCode);
        await Error(Assert.Single(pair, response => !response.IsSuccessStatusCode), "shop_limit");
        var winner = pair[0] == success ? order : contender;
        await Error(await http.PostAsJsonAsync(Buy, winner with { offerId = "s1_speed_h" }), "request_conflict");
        await Execute(player, "UPDATE inventory_equipment_capacity SET capacity=1 WHERE player_id=@p");
        var retry = order with { requestId = SocialFixture.Id(), offerId = "s1_speed_h" };
        var full = await SocialFixture.Get(http, Shop);
        Assert.Equal(0, Line(full, retry.offerId).GetProperty("maxQuantity").GetInt32());
        await Error(await http.PostAsJsonAsync(Buy, retry), "equipment_inventory_full");
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM commerce_exchange WHERE player_id=@p", player));
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM inventory_equipment WHERE player_id=@p", player));
        var after = await SocialFixture.Get(http, Shop);
        Assert.Equal(10200, after.GetProperty("balance").GetInt32());
        Assert.Equal(1, Line(after, retry.offerId).GetProperty("remaining").GetInt32());
        await Execute(player, "UPDATE inventory_equipment_capacity SET capacity=2 WHERE player_id=@p");
        var next = await SocialFixture.Post(http, Buy, retry);
        Assert.Equal(8400, next.GetProperty("page").GetProperty("balance").GetInt32());
        await SocialFixture.Post(http, Buy, winner);
        Assert.Equal(2, await fixture.Count("SELECT COUNT(*) FROM inventory_equipment WHERE player_id=@p", player));
        Assert.Equal(8400, (await SocialFixture.Get(http, Shop)).GetProperty("balance").GetInt32());
    }
}
