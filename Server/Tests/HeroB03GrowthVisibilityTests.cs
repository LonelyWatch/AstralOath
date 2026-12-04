using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class HeroB03GrowthVisibilityTests
{
    private static readonly string[] Heroes = ["c3012", "c3015"];

    [MySqlFact]
    public async Task AlexaAndSvenGrowthExposeExactlyTheThreePublicSkills()
    {
        RequireFormalHiddenSlots();
        await using var fixture = await SocialFixture.Create();
        var (session, playerId) = await fixture.Guest();
        using var player = session;
        await InventoryTests.Read(player, default);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        foreach (string hero in Heroes)
        {
            string instance = await AddOwnedHero(db, playerId, hero);
            var state = await SocialFixture.Get(player, GrowthPath(instance));
            var skills = state.GetProperty("skills").EnumerateArray()
                .Select(s => s.GetProperty("skillId").GetString()).ToArray();
            Assert.Equal(new[] { hero + ".s1", hero + ".s2", hero + ".s3" }, skills);
            Assert.DoesNotContain(hero + ".s4", skills);
        }
    }

    [MySqlFact]
    public async Task HiddenFollowupEnhancementIsUnknownAndCannotSpendGoldMolaOrCreateARank()
    {
        RequireFormalHiddenSlots();
        await using var fixture = await SocialFixture.Create();
        var (session, playerId) = await fixture.Guest();
        using var player = session;
        await InventoryTests.Read(player, default);
        await SocialFixture.Post(player, "/api/development/gm/actions",
            new { requestId = SocialFixture.Id(), action = "set", key = "gold", value = 1000000 });
        await SocialFixture.Post(player, "/api/development/gm/actions",
            new { requestId = SocialFixture.Id(), action = "set", key = "ma_moragora1", value = 100 });
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        foreach (string hero in Heroes)
        {
            string instance = await AddOwnedHero(db, playerId, hero);
            string path = GrowthPath(instance);
            var before = await SocialFixture.Get(player, path);
            var bagBefore = Balances(before);
            Assert.Equal(1000000, before.GetProperty("gold").GetInt32());
            Assert.Equal(100, before.GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("itemId").GetString() == "ma_moragora1").GetProperty("quantity").GetInt32());
            string requestId = SocialFixture.Id();
            using var response = await player.PostAsJsonAsync(path,
                new { requestId, action = "skill", skillId = hero + ".s4" });
            var after = await SocialFixture.Get(player, path);
            // Check transaction effects even when the response code is the behavior under regression.
            Assert.Equal(bagBefore, Balances(after));
            Assert.Equal(0, await fixture.Count(
                "SELECT COUNT(*) FROM inventory_hero_skill WHERE instance_id=@p AND skill_id LIKE '%.s4'", instance));
            Assert.Equal(0, await fixture.Count(
                "SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='inventory.hero.skill'", playerId));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("hero_skill_unknown", error.GetProperty("code").GetString());
        }
    }

    private static void RequireFormalHiddenSlots()
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        var catalog = JsonSerializer.Deserialize<BattleCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
        foreach (string hero in Heroes)
        {
            Assert.Contains(catalog.heroes, h => h.id == hero);
            var extra = Assert.Single(catalog.skills, s => s.heroId == hero && s.slot == 4);
            Assert.True(extra.hidden);
            Assert.DoesNotContain(catalog.enhancements, e => e.skillId == extra.id);
        }
    }

    private static async Task<string> AddOwnedHero(MySqlConnection db, string player, string hero)
    {
        string instance = SocialFixture.Id();
        using var command = new MySqlCommand("""
            INSERT INTO inventory_hero(instance_id,player_id,realm_id,template_id,level,stars)
            VALUES(@instance,@player,'undying-memory',@hero,1,3)
            """, db);
        command.Parameters.AddWithValue("@instance", instance);
        command.Parameters.AddWithValue("@player", player);
        command.Parameters.AddWithValue("@hero", hero);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
        return instance;
    }

    private static string[] Balances(JsonElement state) =>
        new[] { "gold=" + state.GetProperty("gold").GetInt32() }
            .Concat(state.GetProperty("items").EnumerateArray()
                .Select(i => i.GetProperty("itemId").GetString() + "=" + i.GetProperty("quantity").GetInt32())
                .Order(StringComparer.Ordinal)).ToArray();

    private static string GrowthPath(string instance) => "/api/inventory/heroes/" + instance + "/growth";
}
