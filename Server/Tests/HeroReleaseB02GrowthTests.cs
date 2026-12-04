using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Server.Foundation;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class HeroReleaseB02GrowthTests
{
    private static readonly string[] Heroes = ["c2017", "c2018", "c2020", "c2031", "c2032", "c2033", "c2035", "c2037", "c2047", "c2050"];

    [Theory]
    [InlineData("c2017")]
    [InlineData("c2018")]
    [InlineData("c2020")]
    [InlineData("c2031")]
    [InlineData("c2032")]
    [InlineData("c2033")]
    [InlineData("c2035")]
    [InlineData("c2037")]
    [InlineData("c2047")]
    [InlineData("c2050")]
    public void B02EveryHeroHasThreeSlotsFifteenEnhancementsAndSixAwakenings(string hero)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        var data = JsonSerializer.Deserialize<BattleCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
        var row = Assert.Single(data.heroes, x => x.id == hero);
        Assert.Equal(hero is "c2047" or "c2050" ? 5 : 4, Assert.Single(data.growthPresets, x => x.id == row.growthPresetId).nativeStars);
        Assert.Equal(3, data.skills.Count(x => x.heroId == hero));
        Assert.Equal(15, data.enhancements.Count(x => x.skillId.StartsWith(hero + ".s", StringComparison.Ordinal)));
        Assert.Equal(Enumerable.Range(1, 6), data.awakeningSteps.Where(x => x.heroId == hero).Select(x => x.rank).Order());
    }

    [Fact]
    public void B02AppendSeedContainsOnlyTheNew150CostsAnd60Awakenings()
    {
        var assembly = typeof(DatabaseMigrator).Assembly;
        var resource = Assert.Single(assembly.GetManifestResourceNames(), x => x.EndsWith("042HeroReleaseGrowth.sql", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var reader = new StreamReader(stream);
        string sql = reader.ReadToEnd();
        var costs = Regex.Matches(sql, @"\('(?<skill>c\d{4}\.s[123])',(?<step>\d+),(?<gold>\d+),(?<mola>\d+)\)").Cast<Match>().ToArray();
        var awakenings = Regex.Matches(sql, @"\('(?<hero>c\d{4})',(?<rank>[1-6]),(?:NULL|'(?<skill>c\d{4}\.s[123])'),").Cast<Match>().ToArray();
        Assert.Equal(150, costs.Length);
        Assert.Equal(60, awakenings.Length);
        Assert.Equal(Heroes.Order(), costs.Select(x => x.Groups["skill"].Value.Split('.')[0]).Distinct().Order());
        Assert.Equal(Heroes.Order(), awakenings.Select(x => x.Groups["hero"].Value).Distinct().Order());
        Assert.All(costs, x => { Assert.True(int.Parse(x.Groups["gold"].Value) > 0); Assert.True(int.Parse(x.Groups["mola"].Value) > 0); });
        foreach (string hero in Heroes)
        {
            var rows = awakenings.Where(x => x.Groups["hero"].Value == hero).ToArray();
            Assert.Equal(Enumerable.Range(1, 6), rows.Select(x => int.Parse(x.Groups["rank"].Value)).Order());
            Assert.StartsWith(hero + ".s", Assert.Single(rows, x => x.Groups["rank"].Value == "3").Groups["skill"].Value);
        }
        Assert.DoesNotContain("INSERT INTO hero_growth_level_config", sql);
        Assert.DoesNotContain("INSERT INTO hero_growth_item_config", sql);
        Assert.DoesNotContain("INSERT INTO hero_growth_promotion_config", sql);
    }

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
        string resource = typeof(DatabaseMigrator).Assembly.GetManifestResourceNames().Single(name => name.EndsWith("042HeroReleaseGrowth.sql", StringComparison.Ordinal));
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

