using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MySqlConnector;
using Xunit;

public sealed class GrowthAuditTests
{
    // 无参数。返回 Task，验证仅成交一次的养成保留当时的模板与前后值，后续升星、失败和重试均不改写历史。
    [MySqlFact]
    public async Task CommittedGrowthRecordsTheHeroAndBothLevelsOnce()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, playerId) = await fixture.Guest();
        using var player = client;
        var hero = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        string path = $"/api/inventory/heroes/{hero}/growth";
        var initial = await SocialFixture.Get(player, path);
        const string penguin = "ma_m8011";
        var food = initial.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("itemId").GetString() == penguin);
        int cap = initial.GetProperty("levelCap").GetInt32();
        int xp = initial.GetProperty("levels").EnumerateArray().Where(x => x.GetProperty("level").GetInt32() < cap)
            .Sum(x => x.GetProperty("xp").GetInt32());
        int value = food.GetProperty("value").GetInt32(), quantity = (xp + value - 1) / value;
        foreach (var (key, count) in new[] { ("gold", 1_000_000), (penguin, quantity), ("ma_gradejump_1", 1) })
            await SocialFixture.Post(player, "/api/development/gm/actions",
                new { requestId = SocialFixture.Id(), action = "set", key, value = count });
        var feed = new { requestId = SocialFixture.Id(), action = "level", itemId = penguin, quantity };
        var results = await Task.WhenAll(SocialFixture.Post(player, path, feed), SocialFixture.Post(player, path, feed));
        Assert.All(results, r => Assert.Equal(cap, r.GetProperty("level").GetInt32()));
        using var rejected = await player.PostAsJsonAsync(path,
            new { requestId = SocialFixture.Id(), action = "promote", itemId = penguin, quantity = 1 });
        Assert.NotEqual(HttpStatusCode.OK, rejected.StatusCode);
        await SocialFixture.Post(player, path,
            new { requestId = SocialFixture.Id(), action = "ascend", itemId = "ma_gradejump_1", quantity = 1 });

        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var query = new MySqlCommand("""
            SELECT operation,result_json FROM game_operation_audit
            WHERE actor_id=@player AND subject_type='inventory_hero' AND subject_id=@hero ORDER BY id;
            """, db);
        query.Parameters.AddWithValue("@player", playerId);
        query.Parameters.AddWithValue("@hero", hero);
        await using var rows = await query.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        Assert.Equal("inventory.hero.level", rows.GetString(0));
        var level = JsonSerializer.Deserialize<JsonElement>(rows.GetString(1));
        Assert.Equal("c1001", level.GetProperty("hero").GetString());
        Assert.Equal(initial.GetProperty("level").GetInt32(), level.GetProperty("level").GetProperty("before").GetInt32());
        Assert.Equal(cap, level.GetProperty("level").GetProperty("after").GetInt32());
        Assert.Equal(results[0].GetProperty("gold").GetInt32(), level.GetProperty("gold").GetProperty("after").GetInt32());
        Assert.DoesNotContain(feed.requestId, level.GetRawText());
        Assert.DoesNotContain(playerId, level.GetRawText());
        Assert.DoesNotContain("request", level.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.True(await rows.ReadAsync());
        Assert.Equal("inventory.hero.ascend", rows.GetString(0));
        var stars = JsonSerializer.Deserialize<JsonElement>(rows.GetString(1)).GetProperty("stars");
        Assert.Equal(3, stars.GetProperty("before").GetInt32());
        Assert.Equal(6, stars.GetProperty("after").GetInt32());
        Assert.False(await rows.ReadAsync());
    }
}
