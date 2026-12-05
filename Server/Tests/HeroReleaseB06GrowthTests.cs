// Independent B06 raw numeric goldens: SourceNumericGolden.json SHA256 48c75d1583d6cd909e696503576f967a6906615b676136091938f0649ab72815
// Fixed pack15r4262 rank-3 source mapping; no runtime catalog or migration derives these expectations.
using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Server.Foundation;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class HeroReleaseB06GrowthTests
{
    private static readonly string[] Heroes = ["c3061", "c3062", "c3063", "c3064", "c3065", "c3071", "c3072", "c3073", "c3074", "c3075"];
    private static string AwakenedSkill(string hero) => hero switch
    {
        "c3061" => "c3061.s3",
        "c3062" => "c3062.s3",
        "c3063" => "c3063.s3",
        "c3064" => "c3064.s3",
        "c3065" => "c3065.s3",
        "c3071" => "c3071.s2",
        "c3072" => "c3072.s3",
        "c3073" => "c3073.s3",
        "c3074" => "c3074.s1",
        "c3075" => "c3075.s3",
        _ => throw new ArgumentOutOfRangeException(nameof(hero))
    };
    private sealed record Price(string Skill, int Step, int Gold, int Mola);

    [Fact]
    public void B06AppendSeedContainsOnlyIts150PublicSkillCostsAnd60SourceAwakenings()
    {
        string sql = Seed();
        var costs = Prices(sql);
        Assert.Equal(GoldenPrices().OrderBy(p => p.Skill).ThenBy(p => p.Step), costs.OrderBy(p => p.Skill).ThenBy(p => p.Step));
        var awakenings = Regex.Matches(sql, @"\('(?<hero>c\d{4})',(?<rank>[1-6]),(?:NULL|'(?<skill>c\d{4}\.s[123])'),")
            .Cast<Match>().ToArray();
        Assert.Equal(150, costs.Length);
        Assert.Equal(60, awakenings.Length);
        Assert.Equal(Heroes.Order(), costs.Select(c => c.Skill.Split('.')[0]).Distinct().Order());
        Assert.Equal(Heroes.Order(), awakenings.Select(a => a.Groups["hero"].Value).Distinct().Order());
        Assert.All(costs, c => { Assert.True(c.Gold > 0); Assert.True(c.Mola > 0); });
        Assert.DoesNotContain(costs, c => c.Skill.EndsWith(".s4", StringComparison.Ordinal));
        foreach (string hero in Heroes)
        {
            Assert.Equal(15, costs.Count(c => c.Skill.StartsWith(hero + ".", StringComparison.Ordinal)));
            var rows = awakenings.Where(a => a.Groups["hero"].Value == hero).ToArray();
            Assert.Equal(Enumerable.Range(1, 6), rows.Select(a => int.Parse(a.Groups["rank"].Value)).Order());
            Assert.Equal(AwakenedSkill(hero),
                Assert.Single(rows, a => a.Groups["rank"].Value == "3").Groups["skill"].Value);
        }
        // Fixed native g3_2_1/2: 14000/250 and 24000/650 gold/Stigma, project ceil(Stigma/500).
        foreach (string twoStepSkill in new[] { "c3061.s3", "c3062.s3", "c3063.s3", "c3064.s3" })
        {
            Assert.Equal(new[] { 14000, 24000 }, costs.Where(c => c.Skill == twoStepSkill).Select(c => c.Gold));
            Assert.Equal(new[] { 1, 2 }, costs.Where(c => c.Skill == twoStepSkill).Select(c => c.Mola));
        }
        Assert.DoesNotContain("INSERT INTO hero_growth_level_config", sql);
        Assert.DoesNotContain("INSERT INTO hero_growth_item_config", sql);
        Assert.DoesNotContain("INSERT INTO hero_growth_promotion_config", sql);
    }

    [MySqlFact]
    public async Task AllTenHeroesHaveThe150DatabasePricesAndCanSpendEveryStepAndAwakenIndependently()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, playerId) = await fixture.Guest();
        using var player = session;
        await InventoryTests.Read(player, default);
        var prices = GoldenPrices();
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        var stored = await PricesInDatabase(db);
        Assert.Equal(prices.OrderBy(p => p.Skill).ThenBy(p => p.Step), stored);
        await Grant(player, "gold", prices.Sum(p => p.Gold) + 100000);
        await Grant(player, "ma_moragora1", prices.Sum(p => p.Mola) + 100);
        await Grant(player, "ma_awakenjump_1", 10);
        string untouchedDuplicate = await AddHero(db, playerId, "c3074");
        int spent = 0, awakeningRows = 0;
        foreach (string hero in Heroes)
        {
            string instance = await AddHero(db, playerId, hero);
            string path = PathFor(instance);
            var state = await SocialFixture.Get(player, path);
            var skills = state.GetProperty("skills").EnumerateArray().ToArray();
            Assert.Equal(new[] { hero + ".s1", hero + ".s2", hero + ".s3" }, skills.Select(s => s.GetProperty("skillId").GetString()));
            Assert.Equal(6, state.GetProperty("awakeningSteps").GetArrayLength());
            foreach (var step in state.GetProperty("awakeningSteps").EnumerateArray())
            {
                int rank = step.GetProperty("rank").GetInt32();
                int[] expectedStats = SourceAwakenings[hero][rank - 1];
                foreach (var (key, expected) in new (string, int)[] {
                    ("attackFlat", expectedStats[0]), ("healthFlat", expectedStats[1]),
                    ("attackPercentBp", expectedStats[2]), ("healthPercentBp", expectedStats[3]),
                    ("defensePercentBp", expectedStats[4]), ("speedFlat", expectedStats[5]),
                    ("critChanceBp", expectedStats[6]), ("critDamageBp", expectedStats[7]),
                    ("effectivenessBp", expectedStats[8]), ("effectResistanceBp", expectedStats[9]) })
                    Assert.Equal(expected, step.GetProperty(key).GetInt32());
                awakeningRows++;
            }
            Assert.Equal(AwakenedSkill(hero), state.GetProperty("awakeningSteps")[2].GetProperty("skillId").GetString());
            Assert.Contains("强化技能", state.GetProperty("awakeningSteps")[2].GetProperty("description").GetString());
            foreach (var skill in skills)
            {
                string id = skill.GetProperty("skillId").GetString()!;
                var expected = prices.Where(p => p.Skill == id).OrderBy(p => p.Step).ToArray();
                Assert.True(expected.Length > 0);
                Assert.Equal(expected.Length, skill.GetProperty("maxRank").GetInt32());
                Assert.Equal(expected.Length, skill.GetProperty("steps").GetArrayLength());
                foreach (var price in expected)
                {
                    var previous = state;
                    int gold = state.GetProperty("gold").GetInt32();
                    int mola = Material(state, "ma_moragora1");
                    var request = new { requestId = SocialFixture.Id(), action = "skill", skillId = id };
                    state = await SocialFixture.Post(player, path, request);
                    Assert.Equal(price.Step, SkillRank(state, id));
                    Assert.Equal(gold - price.Gold, state.GetProperty("gold").GetInt32());
                    Assert.Equal(mola - price.Mola, Material(state, "ma_moragora1"));
                    Assert.Equal(previous.GetProperty("awakenings").GetInt32(), state.GetProperty("awakenings").GetInt32());
                    // Retry the real request: no second charge, rank increment or audit row.
                    var retried = await SocialFixture.Post(player, path, request);
                    Assert.Equal(price.Step, SkillRank(retried, id));
                    Assert.Equal(state.GetProperty("gold").GetInt32(), retried.GetProperty("gold").GetInt32());
                    Assert.Equal(Material(state, "ma_moragora1"), Material(retried, "ma_moragora1"));
                    spent++;
                }
            }
            state = await SocialFixture.Post(player, path,
                new { requestId = SocialFixture.Id(), action = "awaken", itemId = "ma_awakenjump_1", quantity = 1 });
            Assert.Equal(6, state.GetProperty("awakenings").GetInt32());
            Assert.Equal(60, state.GetProperty("level").GetInt32());
            Assert.Equal(6, state.GetProperty("stars").GetInt32());
        }
        Assert.Equal(150, spent);
        Assert.Equal(60, awakeningRows);
        Assert.Equal(150L, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='inventory.hero.skill'", playerId));
        var untouched = await SocialFixture.Get(player, PathFor(untouchedDuplicate));
        Assert.Equal("c3074", untouched.GetProperty("heroId").GetString());
        Assert.Equal(0, untouched.GetProperty("awakenings").GetInt32());
        Assert.All(untouched.GetProperty("skills").EnumerateArray(), s => Assert.Equal(0, s.GetProperty("rank").GetInt32()));
        Assert.Equal(0L, await fixture.Count("SELECT COUNT(*) FROM inventory_hero_skill WHERE instance_id=@p", untouchedDuplicate));
    }

    [MySqlFact]
    public async Task Reapplying048TwicePreservesLiveConfigurationOverridesAndAllOwnedInstances()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, playerId) = await fixture.Guest();
        using var player = session;
        await InventoryTests.Read(player, default);
        await Grant(player, "gold", 1000000);
        await Grant(player, "ma_moragora1", 100);
        await Grant(player, "ma_awakenjump_1", 1);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        string instance = await AddHero(db, playerId, "c3061");
        string duplicate = await AddHero(db, playerId, "c3061");
        await SocialFixture.Post(player, PathFor(instance), new { requestId = SocialFixture.Id(), action = "skill", skillId = "c3061.s1" });
        await SocialFixture.Post(player, PathFor(instance), new { requestId = SocialFixture.Id(), action = "awaken", itemId = "ma_awakenjump_1", quantity = 1 });
        // Override sentinels and both seed applications are uncommitted. Other test
        // collections never observe temporary live config changes; rollback restores them.
        await using var transaction = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        try
        {
            using (var changed = new MySqlCommand("""
                UPDATE hero_growth_skill_cost_config SET gold_cost=gold_cost+7,mola_count=mola_count+1
                WHERE skill_id='c3061.s1' AND step=1;
                UPDATE hero_growth_awakening_config SET description=CONCAT(description,' [fixture]')
                WHERE hero_id='c3061' AND `rank`=3;
                """, db, transaction))
                Assert.Equal(2, await changed.ExecuteNonQueryAsync());
            var configuration = await ConfigurationRows(db, transaction);
            var inventory = await InstanceRows(db, transaction, playerId);
            for (int repeat = 0; repeat < 2; repeat++)
            {
                using var command = new MySqlCommand(Seed(), db, transaction);
                await command.ExecuteNonQueryAsync();
                Assert.Equal(configuration, await ConfigurationRows(db, transaction));
                Assert.Equal(inventory, await InstanceRows(db, transaction, playerId));
            }
        }
        finally { await transaction.RollbackAsync(); }
        var progressed = await SocialFixture.Get(player, PathFor(instance));
        var untouched = await SocialFixture.Get(player, PathFor(duplicate));
        Assert.Equal(1, SkillRank(progressed, "c3061.s1"));
        Assert.Equal(6, progressed.GetProperty("awakenings").GetInt32());
        Assert.Equal(0, SkillRank(untouched, "c3061.s1"));
        Assert.Equal(0, untouched.GetProperty("awakenings").GetInt32());
    }

    // Fixed r4262 native skill_upgrade.db gold/Stigma, using the existing project ceil(Stigma/500) policy.
    // This expected data comes from the independent B06 DataDraft, never the runtime catalog or SQL seed.
    private static Price[] GoldenPrices()
    {
        var profiles = new Dictionary<int, (int Gold, int Mola)[]>
        {
            [2] = [(14000,1), (24000,2)],
            [3] = [(13000,1), (21000,1), (37000,2)],
            [5] = [(2000,1), (4000,1), (22000,1), (30000,2), (40000,3)],
            [6] = [(2000,1), (3000,1), (10000,1), (18000,2), (32000,2), (48000,3)],
            [7] = [(1000,1), (2000,1), (4000,1), (21000,1), (29000,2), (39000,2), (50000,3)],
        };
        var lengths = new Dictionary<string, int>
        {
            ["c3061.s1"] = 6,
            ["c3061.s2"] = 7,
            ["c3061.s3"] = 2,
            ["c3062.s1"] = 6,
            ["c3062.s2"] = 7,
            ["c3062.s3"] = 2,
            ["c3063.s1"] = 7,
            ["c3063.s2"] = 6,
            ["c3063.s3"] = 2,
            ["c3064.s1"] = 6,
            ["c3064.s2"] = 7,
            ["c3064.s3"] = 2,
            ["c3065.s1"] = 6,
            ["c3065.s2"] = 3,
            ["c3065.s3"] = 6,
            ["c3071.s1"] = 5,
            ["c3071.s2"] = 5,
            ["c3071.s3"] = 5,
            ["c3072.s1"] = 5,
            ["c3072.s2"] = 5,
            ["c3072.s3"] = 5,
            ["c3073.s1"] = 6,
            ["c3073.s2"] = 3,
            ["c3073.s3"] = 6,
            ["c3074.s1"] = 6,
            ["c3074.s2"] = 3,
            ["c3074.s3"] = 6,
            ["c3075.s1"] = 5,
            ["c3075.s2"] = 5,
            ["c3075.s3"] = 5,
        };
        return lengths.SelectMany(s => profiles[s.Value].Select((p,i) => new Price(s.Key,i+1,p.Gold,p.Mola))).ToArray();
    }
    // Raw zodiac_stone_2 rows; ten fields in the same order asserted by the HTTP panel check.
    private static readonly Dictionary<string, int[][]> SourceAwakenings = new()
    {
        ["c3061"] = [[20,60,0,0,0,0,400,0,0,0], [20,60,300,0,0,0,0,0,0,0], [20,60,0,0,0,0,0,0,0,0], [30,80,0,0,0,0,0,1000,0,0], [30,80,0,0,0,0,800,0,0,0], [30,80,600,0,0,0,0,0,0,0]],
        ["c3062"] = [[20,60,300,0,0,0,0,0,0,0], [20,60,0,0,0,0,400,0,0,0], [20,60,0,0,0,0,0,0,0,0], [30,80,0,0,0,4,0,0,0,0], [30,80,600,0,0,0,0,0,0,0], [30,80,0,0,0,0,800,0,0,0]],
        ["c3063"] = [[20,60,0,0,0,2,0,0,0,0], [20,60,0,0,0,0,0,0,600,0], [20,60,0,0,0,0,0,0,0,0], [30,80,0,0,0,0,0,0,1200,0], [30,80,0,0,0,4,0,0,0,0], [30,80,0,0,0,0,0,0,1200,0]],
        ["c3064"] = [[20,60,0,0,0,2,0,0,0,0], [20,60,0,0,0,2,0,0,0,0], [20,60,0,0,0,0,0,0,0,0], [30,80,600,0,0,0,0,0,0,0], [30,80,0,0,0,4,0,0,0,0], [30,80,0,0,0,4,0,0,0,0]],
        ["c3065"] = [[20,60,0,0,0,0,0,0,600,0], [20,60,300,0,0,0,0,0,0,0], [20,60,0,0,0,0,0,0,0,0], [30,80,600,0,0,0,0,0,0,0], [30,80,0,0,0,0,0,0,1200,0], [30,80,600,0,0,0,0,0,0,0]],
        ["c3071"] = [[20,60,300,0,0,0,0,0,0,0], [20,60,0,0,0,0,0,0,600,0], [20,60,0,0,0,0,0,0,0,0], [30,80,0,600,0,0,0,0,0,0], [30,80,600,0,0,0,0,0,0,0], [30,80,0,0,0,0,0,0,1200,0]],
        ["c3072"] = [[20,60,300,0,0,0,0,0,0,0], [20,60,300,0,0,0,0,0,0,0], [20,60,0,0,0,0,0,0,0,0], [30,80,0,0,0,0,800,0,0,0], [30,80,600,0,0,0,0,0,0,0], [30,80,600,0,0,0,0,0,0,0]],
        ["c3073"] = [[20,60,0,0,0,0,0,0,0,600], [20,60,0,0,0,0,0,0,600,0], [20,60,0,0,0,0,0,0,0,0], [30,80,0,0,0,4,0,0,0,0], [30,80,0,0,0,0,0,0,0,1200], [30,80,0,0,0,0,0,0,1200,0]],
        ["c3074"] = [[20,60,300,0,0,0,0,0,0,0], [20,60,300,0,0,0,0,0,0,0], [20,60,0,0,0,0,0,0,0,0], [30,80,0,0,0,0,800,0,0,0], [30,80,600,0,0,0,0,0,0,0], [30,80,600,0,0,0,0,0,0,0]],
        ["c3075"] = [[20,60,0,0,0,2,0,0,0,0], [20,60,0,0,0,0,0,0,0,600], [20,60,0,0,0,0,0,0,0,0], [30,80,0,0,0,0,0,0,1200,0], [30,80,0,0,0,4,0,0,0,0], [30,80,0,0,0,0,0,0,0,1200]],
    };

    private static string Seed()
    {
        var assembly = typeof(DatabaseMigrator).Assembly;
        string name = Assert.Single(assembly.GetManifestResourceNames(), n => n.EndsWith("048HeroReleaseGrowth.sql", StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
    private static Price[] Prices(string sql) => Regex.Matches(sql, @"\('(?<skill>c\d{4}\.s[123])',(?<step>\d+),(?<gold>\d+),(?<mola>\d+)\)")
        .Cast<Match>().Select(m => new Price(m.Groups["skill"].Value, int.Parse(m.Groups["step"].Value), int.Parse(m.Groups["gold"].Value), int.Parse(m.Groups["mola"].Value))).ToArray();
    private static async Task<Price[]> PricesInDatabase(MySqlConnection db)
    {
        string placeholders = string.Join(',', Heroes.Select((_, i) => "@h" + i));
        using var command = new MySqlCommand($"SELECT skill_id,step,gold_cost,mola_count FROM hero_growth_skill_cost_config WHERE SUBSTRING_INDEX(skill_id,'.',1) IN ({placeholders}) ORDER BY skill_id,step", db);
        for (int i = 0; i < Heroes.Length; i++) command.Parameters.AddWithValue("@h" + i, Heroes[i]);
        await using var rows = await command.ExecuteReaderAsync();
        var found = new List<Price>();
        while (await rows.ReadAsync()) found.Add(new(rows.GetString(0), rows.GetInt32(1), rows.GetInt32(2), rows.GetInt32(3)));
        return found.ToArray();
    }
    private static async Task<string[]> ConfigurationRows(MySqlConnection db, MySqlTransaction transaction)
    {
        using var command = new MySqlCommand("""
            SELECT CONCAT('skill/',skill_id,'/',step,'/',gold_cost,'/',mola_count,'/',material_id) FROM hero_growth_skill_cost_config
            UNION ALL
            SELECT CONCAT('awakening/',hero_id,'/',`rank`,'/',COALESCE(skill_id,''),'/',description) FROM hero_growth_awakening_config
            ORDER BY 1
            """, db, transaction);
        return await Strings(command);
    }
    private static async Task<string[]> InstanceRows(MySqlConnection db, MySqlTransaction transaction, string player)
    {
        using var command = new MySqlCommand("""
            SELECT CONCAT('hero/',h.instance_id,'/',h.template_id,'/',h.level,'/',h.stars,'/',COALESCE(g.experience,0),'/',COALESCE(g.awakenings,0))
            FROM inventory_hero h LEFT JOIN inventory_hero_growth g ON g.instance_id=h.instance_id WHERE h.player_id=@player
            UNION ALL
            SELECT CONCAT('skill/',s.instance_id,'/',s.skill_id,'/',s.skill_rank) FROM inventory_hero_skill s
            JOIN inventory_hero h ON h.instance_id=s.instance_id WHERE h.player_id=@player
            ORDER BY 1
            """, db, transaction);
        command.Parameters.AddWithValue("@player", player);
        return await Strings(command);
    }
    private static async Task<string[]> Strings(MySqlCommand command)
    {
        await using var rows = await command.ExecuteReaderAsync();
        var found = new List<string>();
        while (await rows.ReadAsync()) found.Add(rows.GetString(0));
        return found.ToArray();
    }
    private static async Task<string> AddHero(MySqlConnection db, string player, string hero)
    {
        string id = SocialFixture.Id();
        using var command = new MySqlCommand("""
            INSERT INTO inventory_hero(instance_id,player_id,realm_id,template_id,level,stars)
            VALUES(@id,@player,'undying-memory',@hero,60,6)
            """, db);
        command.Parameters.AddWithValue("@id", id); command.Parameters.AddWithValue("@player", player); command.Parameters.AddWithValue("@hero", hero);
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
        return id;
    }
    private static string PathFor(string id) => "/api/inventory/heroes/" + id + "/growth";
    private static int Material(JsonElement state, string id) => state.GetProperty("items").EnumerateArray().Single(i => i.GetProperty("itemId").GetString() == id).GetProperty("quantity").GetInt32();
    private static int SkillRank(JsonElement state, string id) => state.GetProperty("skills").EnumerateArray().Single(s => s.GetProperty("skillId").GetString() == id).GetProperty("rank").GetInt32();
    private static Task<JsonElement> Grant(HttpClient player, string key, int value) => SocialFixture.Post(player, "/api/development/gm/actions", new { requestId = SocialFixture.Id(), action = "set", key, value });
}
