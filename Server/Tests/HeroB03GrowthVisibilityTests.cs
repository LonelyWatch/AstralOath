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
            var bagBefore = await Balances(db, playerId);
            Assert.Equal(1000000, before.GetProperty("gold").GetInt32());
            Assert.Equal(100, before.GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("itemId").GetString() == "ma_moragora1").GetProperty("quantity").GetInt32());
            string requestId = SocialFixture.Id();
            using var response = await player.PostAsJsonAsync(path,
                new { requestId, action = "skill", skillId = hero + ".s4" });
            var after = await SocialFixture.Get(player, path);
            // Check transaction effects even when the response code is the behavior under regression.
            Assert.Equal(bagBefore, await Balances(db, playerId));
            Assert.Equal(1000000, after.GetProperty("gold").GetInt32());
            Assert.Equal(100, after.GetProperty("items").EnumerateArray()
                .Single(i => i.GetProperty("itemId").GetString() == "ma_moragora1").GetProperty("quantity").GetInt32());
            Assert.Equal(0, await fixture.Count(
                "SELECT COUNT(*) FROM inventory_hero_skill WHERE instance_id=@p AND skill_id LIKE '%.s4'", instance));
            Assert.Equal(0, await fixture.Count(
                "SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='inventory.hero.skill'", playerId));
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("hero_skill_unknown", error.GetProperty("code").GetString());
        }
    }

    [MySqlFact]
    public async Task PersistedBalanceSnapshotDetectsOwnGoldMolaAndZeroRows()
    {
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
        string zeroItem = "qs_" + SocialFixture.Id()[..18];
        async Task Run(string sql)
        {
            using var command = new MySqlCommand(sql, db);
            command.Parameters.AddWithValue("@player", playerId);
            command.Parameters.AddWithValue("@realm", "undying-memory");
            command.Parameters.AddWithValue("@zero", zeroItem);
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }
        var original = await Balances(db, playerId);
        Assert.Contains("material:gold=1000000", original);
        Assert.Contains("material:ma_moragora1=100", original);
        await Run("UPDATE inventory_artifact_material SET balance=balance-1 WHERE player_id=@player AND realm_id=@realm AND material_id='gold'");
        var lessGold = await Balances(db, playerId);
        Assert.Contains("material:gold=999999", lessGold);
        Assert.False(original.SequenceEqual(lessGold, StringComparer.Ordinal));
        await Run("UPDATE inventory_artifact_material SET balance=balance+1 WHERE player_id=@player AND realm_id=@realm AND material_id='gold'");
        Assert.Equal(original, await Balances(db, playerId));
        await Run("UPDATE inventory_artifact_material SET balance=balance-1 WHERE player_id=@player AND realm_id=@realm AND material_id='ma_moragora1'");
        var lessMola = await Balances(db, playerId);
        Assert.Contains("material:ma_moragora1=99", lessMola);
        Assert.False(original.SequenceEqual(lessMola, StringComparer.Ordinal));
        await Run("UPDATE inventory_artifact_material SET balance=balance+1 WHERE player_id=@player AND realm_id=@realm AND material_id='ma_moragora1'");
        Assert.Equal(original, await Balances(db, playerId));
        await Run("INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance) VALUES(@player,@realm,@zero,0)");
        var withZero = await Balances(db, playerId);
        Assert.Contains("material:" + zeroItem + "=0", withZero);
        Assert.False(original.SequenceEqual(withZero, StringComparer.Ordinal));
        await Run("DELETE FROM inventory_artifact_material WHERE player_id=@player AND realm_id=@realm AND material_id=@zero");
        var withoutZero = await Balances(db, playerId);
        Assert.Equal(original, withoutZero);
        Assert.False(withZero.SequenceEqual(withoutZero, StringComparer.Ordinal));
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

    private static async Task<string[]> Balances(MySqlConnection db, string player)
    {
        // The API projects the live global catalog, including zero-owned items.
        // Check this player's persisted rows so another fixture's catalog edit cannot change this snapshot.
        using var query = new MySqlCommand("""
            SELECT CONCAT('material:',material_id),CAST(balance AS SIGNED)
            FROM inventory_artifact_material WHERE player_id=@player AND realm_id=@realm
            UNION ALL SELECT 'wallet:bookmarks',CAST(bookmarks AS SIGNED)
                FROM summon_wallet WHERE player_id=@player AND realm_id=@realm
            UNION ALL SELECT 'wallet:epicBookmarks',CAST(epic_bookmarks AS SIGNED)
                FROM summon_wallet WHERE player_id=@player AND realm_id=@realm
            UNION ALL SELECT 'walletMaterial:goldTransmitStones',CAST(gold_transmit_stones AS SIGNED)
                FROM summon_wallet_materials WHERE player_id=@player AND realm_id=@realm
            UNION ALL SELECT 'walletMaterial:galaxyBookmarks',CAST(galaxy_bookmarks AS SIGNED)
                FROM summon_wallet_materials WHERE player_id=@player AND realm_id=@realm
            UNION ALL SELECT 'walletMaterial:mysticMedals',CAST(mystic_medals AS SIGNED)
                FROM summon_wallet_materials WHERE player_id=@player AND realm_id=@realm
            UNION ALL SELECT 'walletMaterial:skystones',CAST(skystones AS SIGNED)
                FROM summon_wallet_materials WHERE player_id=@player AND realm_id=@realm
            """, db);
        query.Parameters.AddWithValue("@player", player);
        query.Parameters.AddWithValue("@realm", "undying-memory");
        var values = new List<string>();
        await using var reader = await query.ExecuteReaderAsync();
        while (await reader.ReadAsync()) values.Add(reader.GetString(0) + "=" + reader.GetInt64(1));
        return values.Order(StringComparer.Ordinal).ToArray();
    }

    private static string GrowthPath(string instance) => "/api/inventory/heroes/" + instance + "/growth";
}
