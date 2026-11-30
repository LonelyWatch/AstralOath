using System.Net;
using System.Net.Http.Json;
using MySqlConnector;
using Xunit;

[CollectionDefinition("Hero growth configuration", DisableParallelization = true)]
public sealed class HeroGrowthConfigurationCollection { }

[Collection("Hero growth configuration")]
public sealed class HeroGrowthLimitsTests
{
    [MySqlFact]
    public async Task StarLimitsApplyToExistingHeroesAndAllGrowthRequestsReadTheSameConfig()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, _) = await fixture.Guest();
        using var player = account;
        string hero = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        string path = "/api/inventory/heroes/" + hero + "/growth";
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var read = new MySqlCommand("SELECT level_cap FROM hero_growth_star_limit_config WHERE stars=3", db);
        int originalCap = Convert.ToInt32(await read.ExecuteScalarAsync());
        read.CommandText = "SELECT level_cap FROM hero_growth_star_limit_config WHERE stars=4";
        int nextCap = Convert.ToInt32(await read.ExecuteScalarAsync());
        async Task Write(string sql, int value)
        {
            using var q = new MySqlCommand(sql, db);
            q.Parameters.AddWithValue("@v", value);
            q.Parameters.AddWithValue("@id", hero);
            await q.ExecuteNonQueryAsync();
        }
        Task SetCap(int cap) => Write("UPDATE hero_growth_star_limit_config SET level_cap=@v WHERE stars=3", cap);
        var request = (string action, string? item) => new { requestId=SocialFixture.Id(), action, itemId=item, quantity=1 };
        try
        {
            var before = await SocialFixture.Get(player, path);
            Assert.Equal(originalCap, before.GetProperty("levelCap").GetInt32());
            await Assert.ThrowsAsync<MySqlException>(() => SetCap(31));
            await SetCap(25);
            await Write("UPDATE hero_growth_star_limit_config SET level_cap=@v WHERE stars=4", 37);
            await Write("UPDATE inventory_hero SET level=@v WHERE instance_id=@id", 25);
            var reduced = await SocialFixture.Get(player, path);
            Assert.Equal(25, reduced.GetProperty("levelCap").GetInt32());
            var previewCaps = reduced.GetProperty("starLevelCaps");
            Assert.Equal(6, previewCaps.GetArrayLength());
            Assert.Equal(37, previewCaps[3].GetInt32());
            Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync(path, request("level", "ma_m8011"))).StatusCode);
            // A hero above a newly lowered cap keeps their level and can still promote.
            await SetCap(24);
            var promotion = reduced.GetProperty("promotion");
            foreach (var (key, amount) in new[] { ("gold", promotion.GetProperty("gold").GetInt32()),
                (promotion.GetProperty("itemId").GetString()!, promotion.GetProperty("quantity").GetInt32()) })
                await SocialFixture.Post(player, "/api/development/gm/actions", new { requestId=SocialFixture.Id(), action="set", key, value=amount });
            var promoted = await SocialFixture.Post(player, path, request("promote", null));
            Assert.Equal(4, promoted.GetProperty("stars").GetInt32());
            Assert.Equal(previewCaps[3].GetInt32(), promoted.GetProperty("levelCap").GetInt32());
            Assert.Equal(25, promoted.GetProperty("level").GetInt32());
            await Write("DELETE FROM hero_growth_star_limit_config WHERE stars=3", 0);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await player.GetAsync(path)).StatusCode);
        }
        finally
        {
            await Write("INSERT INTO hero_growth_star_limit_config(stars,level_cap) VALUES(3,@v) ON DUPLICATE KEY UPDATE level_cap=@v", originalCap);
            await Write("UPDATE hero_growth_star_limit_config SET level_cap=@v WHERE stars=4", nextCap);
        }
    }
}
