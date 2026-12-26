using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AstralOath.Server.Foundation;
using Xunit;

public sealed partial class DungeonHttpTests
{
    private static readonly string[] StatKeys =
    [
        "attack", "maxHealth", "defense", "speed", "critChanceBp",
        "critDamageBp", "effectivenessBp", "effectResistanceBp"
    ];

    private static string DungeonMigration(string name)
    {
        using var stream = typeof(DatabaseMigrator).Assembly.GetManifestResourceStream(
            $"AstralOath.Server.Foundation.Migrations.{name}.sql");
        Assert.NotNull(stream);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    // 直接读取 092 已发布的增强版敌阵，避免用当前生成器作为历史值的判断依据。
    private static JsonNode PublishedData(string name, int index)
    {
        var rows = Regex.Matches(DungeonMigration(name), @"CONVERT\(0x([0-9A-F]+) USING utf8mb4\)");
        return JsonNode.Parse(Convert.FromHexString(rows[index].Groups[1].Value))!;
    }

    private static JsonNode PublishedBossWaves() => PublishedData("092DungeonBoss", 2);
    private static JsonNode DungeonSummons()
    {
        var registry = PublishedData("092DungeonBoss", 3);
        var old = PublishedData("056DungeonWaves", 2);
        var anchors = old["statProfiles"]![0]!["anchors"]!.AsArray();
        Assert.Equal(7, anchors.Count);
        registry["statProfiles"]![0]!["anchors"] = anchors.DeepClone();
        return registry;
    }

    [Fact]
    public void DungeonStatsRemoveOnlyTheGlobalTwentyPercentIncrease()
    {
        var original = PublishedBossWaves();
        var current = JsonNode.Parse(Fixture.Source("Enemies.json"))!;
        var templates = original["templates"]!.AsArray();
        Assert.Equal(100, templates.Count);
        for (int i = 0; i < templates.Count; ++i)
        {
            var stats = templates[i]!["stats"]!;
            Assert.Equal(StatKeys.Length, stats.AsObject().Count);
            foreach (string field in StatKeys)
            {
                // 正向检查原有的整数四舍五入，避免直接除以 1.2 截断造成小怪数值偏差。
                int adjusted = current["templates"]![i]!["stats"]![field]!.GetValue<int>();
                Assert.Equal(stats[field]!.GetValue<int>(), (adjusted * 120 + 50) / 100);
                stats[field] = adjusted;
            }
        }
        Assert.True(JsonNode.DeepEquals(original, current));
        Assert.True(JsonNode.DeepEquals(PublishedData("092DungeonBoss", 3),
            JsonNode.Parse(Fixture.Source("../Monsters/Catalog.json"))));
    }

    [MySqlFact]
    public async Task DungeonStatsMigrationRestoresDefaultsByIdAndKeepsOperatorEdits()
    {
        string sql = DungeonMigration("096DungeonStats");
        await using var f = await Fixture.Create();
        var previous = PublishedBossWaves();
        var expected = JsonNode.Parse(Fixture.Source("Enemies.json"))!;
        var custom = previous["templates"]![0]!.DeepClone();
        custom["id"] = "operator_guard";
        foreach (var waves in new[] { previous, expected })
        {
            var templates = waves["templates"]!.AsArray();
            for (int i = 0; i < StatKeys.Length; ++i)
                templates[i]!["stats"]![StatKeys[i]] = 111 + i;
            templates[0]!["level"] = 25;
            var moved = templates[0]!;
            templates.RemoveAt(0);
            templates.Add(moved);
            templates.Insert(0, custom.DeepClone());
        }
        var registry = PublishedData("092DungeonBoss", 3);
        var summons = DungeonSummons();
        var otherProfile = registry["statProfiles"]![0]!.DeepClone();
        otherProfile["id"] = "operator_summons";
        foreach (var monsters in new[] { registry, summons })
        {
            var profiles = monsters["statProfiles"]!.AsArray();
            var anchors = profiles[0]!["anchors"]!.AsArray();
            for (int i = 0; i < StatKeys.Length; ++i)
                anchors[i % anchors.Count]![StatKeys[i]] = 222 + i;
            var moved = anchors[0]!;
            anchors.RemoveAt(0);
            anchors.Add(moved);
            profiles.Insert(0, otherProfile.DeepClone());
        }
        await f.Execute("UPDATE dungeon_config SET enemies=@enemies,monsters=@monsters WHERE realm_id=@realm",
            ("@enemies", previous.ToJsonString()), ("@monsters", registry.ToJsonString()));
        const string revision = "SELECT revision FROM dungeon_config WHERE realm_id=@realm";
        const string unchanged = "SELECT CAST(catalog AS CHAR) FROM dungeon_config WHERE realm_id=@realm";
        long before = await f.Count(revision);
        string other = await f.Text(unchanged);
        Assert.Equal(1, await f.Execute(sql));
        Assert.Equal(0, await f.Execute(sql));
        Assert.Equal(before + 1, await f.Count(revision));
        Assert.Equal(other, await f.Text(unchanged));
        var actual = JsonNode.Parse(await f.Text("SELECT CAST(enemies AS CHAR) FROM dungeon_config WHERE realm_id=@realm"));
        Assert.True(JsonNode.DeepEquals(expected, actual));
        var result = JsonNode.Parse(await f.Text("SELECT CAST(monsters AS CHAR) FROM dungeon_config WHERE realm_id=@realm"));
        Assert.True(JsonNode.DeepEquals(summons, result));
    }

    [MySqlFact]
    public async Task DungeonStatsMigrationPreservesExistingBattleSnapshots()
    {
        await using var f = await Fixture.Create();
        await f.Execute("UPDATE dungeon_config SET enemies=@enemies,monsters=@monsters WHERE realm_id=@realm",
            ("@enemies", PublishedBossWaves().ToJsonString()), ("@monsters", PublishedData("092DungeonBoss", 3).ToJsonString()));
        var (client, _, heroes) = await f.Player();
        using var account = client;
        var invitation = await SocialFixture.Post(client, Api + "/stages/gold_1/start",
            new { requestId = SocialFixture.Id(), heroInstanceIds = heroes });
        string id = invitation.GetProperty("roomId").GetString()!;
        const string frozen = "SELECT CAST(frozen AS CHAR) FROM dungeon_battle WHERE id=@id";
        string before = await f.Text(frozen, ("@id", id));
        Assert.Equal(1, await f.Execute(DungeonMigration("096DungeonStats")));
        Assert.Equal(before, await f.Text(frozen, ("@id", id)));
        var resumed = await SocialFixture.Get(client, Api + "/battles/" + id);
        Assert.Equal(invitation.GetProperty("opening").GetProperty("snapshot").GetRawText(),
            resumed.GetProperty("snapshot").GetRawText());
    }
}
