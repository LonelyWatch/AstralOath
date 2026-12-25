using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Shared.Battle;
using AstralOath.Server.Dungeons;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

public sealed partial class DungeonHttpTests
{
    private static (string Template, string Set, string Slot, string Grade, int Level) CardKey(JsonElement item) =>
        (item.GetProperty("templateId").GetString()!, item.GetProperty("setId").GetString()!,
         item.GetProperty("slot").GetString()!, item.GetProperty("grade").GetString()!,
         item.GetProperty("itemLevel").GetInt32());

    private static void AssertGearDrops(JsonElement drops, int runs = 1)
    {
        Assert.InRange(drops.GetArrayLength(), 2 * runs, 3 * runs);
        Assert.True(drops.EnumerateArray().Count(item => CardKey(item).Set == "speed") >= runs);
        foreach (var item in drops.EnumerateArray())
        {
            var key = CardKey(item);
            Assert.Contains(key.Slot, new[] { "weapon", "helmet", "armor", "boots" });
            Assert.Equal(0, item.GetProperty("enhanceLevel").GetInt32());
            Assert.False(string.IsNullOrEmpty(item.GetProperty("enhancementProfileId").GetString()));
            var stats = item.GetProperty("substats");
            Assert.Equal(EquipmentEnhancementCatalog.Qualities.Single(q => q.Grade == key.Grade).InitialSubstats,
                stats.GetArrayLength());
            foreach (var stat in stats.EnumerateArray())
            {
                string kind = stat.GetProperty("kind").GetString()!;
                int unit = kind is "attack" or "health" or "defense" or "speed" ? 1 : 100;
                int max = EquipmentEnhancementEngine.Distribution(key.Level, key.Grade, kind)
                    .Where(row => row.Weight > 0).Max(row => row.Value);
                Assert.InRange(stat.GetProperty("value").GetInt32(), (4 * max / 5) * unit, max * unit);
                Assert.Equal(0, stat.GetProperty("enhancementCount").GetInt32());
            }
        }
    }

    private static void AssertSameGear(JsonElement expected, JsonElement actual)
    {
        Assert.Equal(CardKey(expected), CardKey(actual));
        Assert.True(JsonElement.DeepEquals(expected.GetProperty("mainStat"), actual.GetProperty("mainStat")));
        Assert.True(JsonElement.DeepEquals(expected.GetProperty("substats"), actual.GetProperty("substats")));
    }

    [Fact]
    public void EveryDungeonGearTemplateIdentifiesTheSameCardAcrossDifferentStatRolls()
    {
        var templates = new HashSet<string>(StringComparer.Ordinal);
        foreach (int level in new[] { 30, 44, 58, 70, 75, 78, 85 })
        foreach (string set in EquipmentSets.Ids)
        foreach (string grade in new[] { "normal", "good", "rare", "heroic", "epic" })
        foreach (string slot in new[] { "weapon", "helmet", "armor", "boots", "necklace", "ring" })
        {
            var first = DungeonEquipFactory.Make(level, grade, slot, set, _ => 0);
            var last = DungeonEquipFactory.Make(level, grade, slot, set, limit => limit - 1);
            Assert.InRange(first.TemplateId.Length, 1, 48);
            Assert.True(templates.Add(first.TemplateId), first.TemplateId);
            foreach (var item in new[] { first, last })
            {
                var reward = DungeonEquipmentReward.From(SocialFixture.Id(), item);
                var wire = JsonSerializer.SerializeToElement(reward, JsonSerializerOptions.Web);
                Assert.Equal((first.TemplateId, set, slot, grade, level), CardKey(wire));
            }
        }
        Assert.Equal(5040, templates.Count);
    }

    [MySqlFact]
    public async Task DungeonSetUpgradeFindsBothPoolsByTypePreservesLocalTuningAndIsIdempotent()
    {
        await using var f = await Fixture.Create();
        var expected = JsonNode.Parse(f.Catalog)!;
        expected["stages"]![0]!["energyCost"] = 11;
        var types = expected["types"]!.AsArray();
        var moved = types[0];
        types.RemoveAt(0);
        types.Add(moved);
        var before = expected.DeepClone();
        foreach (var type in before["types"]!.AsArray().Where(t => t!["equipmentSelection"] != null))
            type!["equipmentSelection"]!["sets"] = JsonNode.Parse("""
                [{"id":"critical","weightBp":4000},{"id":"speed","weightBp":6000}]
                """);
        await f.Execute("UPDATE dungeon_config SET catalog=@catalog WHERE realm_id=@realm", ("@catalog", before.ToJsonString()));
        var assembly = typeof(AstralOath.Server.Foundation.DatabaseMigrator).Assembly;
        using var script = new StreamReader(assembly.GetManifestResourceStream(
            "AstralOath.Server.Foundation.Migrations.067DungeonSets.sql")!);
        string sql = await script.ReadToEndAsync();
        const string revision = "SELECT revision FROM dungeon_config WHERE realm_id=@realm";
        long start = await f.Count(revision);
        await f.Execute(sql);
        await f.Execute(sql);
        Assert.Equal(start + 1, await f.Count(revision));
        string actual = await f.Text("SELECT CAST(catalog AS CHAR) FROM dungeon_config WHERE realm_id=@realm");
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(actual)));
        Assert.Equal(11, DungeonCatalog.Parse(actual).Stage("equipment_1").EnergyCost);
    }

    /// <summary>无参数，返回 Task。验证装备和饰品分别三胜解锁扫荡，重新登录后逐件比对实战和扫荡的掉落。</summary>
    [MySqlFact]
    public async Task BattleAndSweepCardKeysMatchEachGrantedInstanceAfterLogin()
    {
        await using var f = await Fixture.Create();
        await f.UseWaves();
        var store = f.Social.Factory.Services.GetRequiredService<EntryStore>();
        string username = "gear" + SocialFixture.Id()[..12], email = username + "@example.test";
        string password = SocialFixture.Id();
        var (code, digest) = await store.ReserveCode(email, default);
        await store.EnableCode(email, digest, default);
        using var client = f.Social.Factory.CreateBattleClient();
        var registered = await SocialFixture.Post(client, "/api/entry/register", new { username, email, password, code });
        string owner = await Enter(client, registered);
        f.Social.Track(owner);
        try
        {
            var heroes = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
            await SetRankTen(f, owner);
            var grants = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (string stage in new[] { "equipment_1", "accessory_1" })
            {
                string path = Api + "/stages/" + stage;
                for (int run = 0; run < 3; run++)
                {
                    var invite = await SocialFixture.Post(client, path + "/start",
                        new { requestId = SocialFixture.Id(), heroInstanceIds = heroes });
                    string id = invite.GetProperty("roomId").GetString()!;
                    using var frozen = JsonDocument.Parse(await f.Text(
                        "SELECT CAST(frozen AS CHAR) FROM dungeon_battle WHERE id=@id", ("@id", id)));
                    var planned = frozen.RootElement.GetProperty("equipment");
                    await Win(client, id, invite.GetProperty("contentHash").GetString()!,
                        invite.GetProperty("opening").GetProperty("snapshot"));
                    var result = await SocialFixture.Get(client, Api + "/battles/" + id + "/result");
                    var awarded = result.GetProperty("rewards").GetProperty("equipment");
                    if (stage == "equipment_1") AssertGearDrops(awarded);
                    else Assert.Single(awarded.EnumerateArray());
                    Assert.Equal(planned.GetArrayLength(), awarded.GetArrayLength());
                    for (int i = 0; i < awarded.GetArrayLength(); i++)
                    {
                        AssertSameGear(planned[i], awarded[i]);
                        await CheckSource(awarded[i], "dungeon:" + id, i);
                    }
                }

                var page = await SocialFixture.Get(client, Api);
                var input = new { requestId = SocialFixture.Id(), count = 3, revision = page.GetProperty("revision").GetUInt64() };
                var sweep = await SocialFixture.Post(client, path + "/sweep", input);
                var drops = sweep.GetProperty("rewards").GetProperty("equipment");
                if (stage == "equipment_1") AssertGearDrops(drops, input.count);
                else Assert.Equal(input.count, drops.GetArrayLength());
                for (int i = 0; i < drops.GetArrayLength(); i++)
                    await CheckSource(drops[i], "dungeon:sweep:" + input.requestId, i);
            }

            await using var restarted = f.Social.Restart();
            using var returned = restarted.CreateBattleClient();
            var login = await SocialFixture.Post(returned, "/api/entry/login", new { account = username, password });
            Assert.Equal(owner, await Enter(returned, login));
            var inventory = await SocialFixture.Get(returned, "/api/inventory/equipment");
            var items = inventory.GetProperty("items").EnumerateArray().ToDictionary(row => row.GetProperty("instanceId").GetString()!);
            Assert.InRange(grants.Count, 18, 24);
            foreach (var (id, receipt) in grants)
                AssertSameGear(receipt, items[id]);

            async Task CheckSource(JsonElement drop, string source, int index)
            {
                string instance = await f.Text("""
                    SELECT instance_id FROM inventory_equipment
                    WHERE player_id=@player AND realm_id=@realm AND source_ref=@source AND source_index=@idx
                    """, ("@player", owner), ("@source", source), ("@idx", index));
                Assert.Equal(instance, drop.GetProperty("instanceId").GetString());
                Assert.Contains(CardKey(drop).Set, EquipmentSets.Ids);
                grants.Add(instance, drop);
            }
        }
        finally
        {
            await f.Execute("DELETE FROM entry_account WHERE player_id=@player", ("@player", owner));
        }

        static async Task<string> Enter(HttpClient connection, JsonElement account)
        {
            connection.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", account.GetProperty("token").GetString());
            var session = await SocialFixture.Post(connection, "/api/entry/select-realm", new { realmId = Realm });
            connection.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
            return session.GetProperty("player").GetProperty("id").GetString()!;
        }
    }
}
