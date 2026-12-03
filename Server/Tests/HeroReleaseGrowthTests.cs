using System.Text.Json;
using AstralOath.Server.Foundation;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class HeroReleaseGrowthTests
{
    private static readonly string[] Heroes = ["c2022", "c2003", "c2004", "c2005", "c2006", "c2007", "c2008", "c2011", "c2012", "c2013"];

    [MySqlFact]
    public async Task ReleasedHeroesHaveSixAwakeningsAndCanUpgradeTheirConfiguredSkills()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, playerId) = await fixture.Guest();
        using var player = session;
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        var catalog = JsonSerializer.Deserialize<BattleCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
        await InventoryTests.Read(player, default);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        await SocialFixture.Post(player, "/api/development/gm/actions", new { requestId = SocialFixture.Id(), action = "set", key = "gold", value = 2000000 });
        await SocialFixture.Post(player, "/api/development/gm/actions", new { requestId = SocialFixture.Id(), action = "set", key = "ma_moragora1", value = 100 });
        await SocialFixture.Post(player, "/api/development/gm/actions", new { requestId = SocialFixture.Id(), action = "set", key = "ma_awakenjump_1", value = 10 });
        foreach (string hero in Heroes)
        {
            string instance = SocialFixture.Id();
            using (var add = new MySqlCommand("""
                INSERT INTO inventory_hero(instance_id,player_id,realm_id,template_id,level,stars)
                VALUES(@instance,@player,'undying-memory',@hero,60,6)
                """, db))
            {
                add.Parameters.AddWithValue("@instance", instance);
                add.Parameters.AddWithValue("@player", playerId);
                add.Parameters.AddWithValue("@hero", hero);
                Assert.Equal(1, await add.ExecuteNonQueryAsync());
            }
            string path = "/api/inventory/heroes/" + instance + "/growth";
            var state = await SocialFixture.Get(player, path);
            Assert.Equal(6, state.GetProperty("awakeningSteps").GetArrayLength());
            var third = state.GetProperty("awakeningSteps")[2];
            Assert.Equal(3, third.GetProperty("rank").GetInt32());
            Assert.StartsWith(hero + ".s", third.GetProperty("skillId").GetString());
            Assert.Contains("强化技能", third.GetProperty("description").GetString());
            var skills = state.GetProperty("skills").EnumerateArray().ToArray();
            Assert.Equal(3, skills.Length);
            foreach (var skill in skills)
            {
                string identifier = skill.GetProperty("skillId").GetString()!;
                int expected = catalog.enhancements.Count(row => row.skillId == identifier);
                Assert.Equal(expected, skill.GetProperty("maxRank").GetInt32());
                Assert.Equal(expected, skill.GetProperty("steps").GetArrayLength());
                Assert.All(skill.GetProperty("steps").EnumerateArray(), row =>
                {
                    Assert.True(row.GetProperty("gold").GetInt32() > 0);
                    Assert.True(row.GetProperty("mola").GetInt32() > 0);
                });
            }
            string selected = skills.First(row => row.GetProperty("maxRank").GetInt32() > 0).GetProperty("skillId").GetString()!;
            var enhanced = await SocialFixture.Post(player, path, new { requestId = SocialFixture.Id(), action = "skill", skillId = selected });
            Assert.Equal(1, enhanced.GetProperty("skills").EnumerateArray().Single(row => row.GetProperty("skillId").GetString() == selected).GetProperty("rank").GetInt32());
            var awakened = await SocialFixture.Post(player, path, new { requestId = SocialFixture.Id(), action = "awaken", itemId = "ma_awakenjump_1", quantity = 1 });
            Assert.Equal(6, awakened.GetProperty("awakenings").GetInt32());
        }
    }

    [MySqlFact]
    public async Task ReapplyingTheReleaseSeedPreservesEveryExistingGrowthRow()
    {
        await using var fixture = await SocialFixture.Create();
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        var before = await Rows(db);
        string resource = typeof(DatabaseMigrator).Assembly.GetManifestResourceNames().Single(name => name.EndsWith("041HeroReleaseGrowth.sql", StringComparison.Ordinal));
        using var stream = typeof(DatabaseMigrator).Assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        using var command = new MySqlCommand(await reader.ReadToEndAsync(), db);
        await command.ExecuteNonQueryAsync();
        Assert.Equal(before, await Rows(db));
    }

    private static async Task<string[]> Rows(MySqlConnection db)
    {
        using var command = new MySqlCommand("""
            SELECT CONCAT(skill_id,'/',step,'/',gold_cost,'/',mola_count,'/',material_id) FROM hero_growth_skill_cost_config
            UNION ALL
            SELECT CONCAT(hero_id,'/',`rank`,'/',COALESCE(skill_id,''),'/',description) FROM hero_growth_awakening_config
            ORDER BY 1
            """, db);
        await using var reader = await command.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync()) rows.Add(reader.GetString(0));
        return rows.ToArray();
    }
}
