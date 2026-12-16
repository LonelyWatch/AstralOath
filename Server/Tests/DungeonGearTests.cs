using System.Net.Http.Headers;
using System.Text.Json;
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

    [Fact]
    public void EveryDungeonGearTemplateIdentifiesTheSameCardAcrossDifferentStatRolls()
    {
        var templates = new HashSet<string>(StringComparer.Ordinal);
        foreach (int level in new[] { 30, 44, 58, 70, 75, 78, 85 })
        foreach (string set in new[] { "speed", "critical" })
        foreach (string grade in new[] { "normal", "good", "rare", "heroic", "epic" })
        foreach (string slot in new[] { "weapon", "helmet", "armor", "boots", "necklace", "ring" })
        {
            var first = DungeonEquipFactory.Make(level, grade, slot, set, _ => 0);
            var last = DungeonEquipFactory.Make(level, grade, slot, set, limit => limit - 1);
            Assert.False(string.IsNullOrWhiteSpace(first.TemplateId));
            Assert.True(templates.Add(first.TemplateId), first.TemplateId);
            foreach (var item in new[] { first, last })
            {
                var reward = DungeonEquipmentReward.From(SocialFixture.Id(), item);
                var wire = JsonSerializer.SerializeToElement(reward, JsonSerializerOptions.Web);
                Assert.Equal((first.TemplateId, set, slot, grade, level), CardKey(wire));
            }
        }
        Assert.Equal(420, templates.Count);
    }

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
            await SetSweepRank(f, owner);
            var grants = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (string stage in new[] { "equipment_1", "accessory_1" })
            {
                string path = Api + "/stages/" + stage;
                for (int run = 0; run < 2; run++)
                {
                    var invite = await SocialFixture.Post(client, path + "/start",
                        new { requestId = SocialFixture.Id(), heroInstanceIds = heroes });
                    string id = invite.GetProperty("roomId").GetString()!;
                    using var frozen = JsonDocument.Parse(await f.Text(
                        "SELECT CAST(frozen AS CHAR) FROM dungeon_battle WHERE id=@id", ("@id", id)));
                    var grant = Assert.Single(frozen.RootElement.GetProperty("equipment").EnumerateArray());
                    await Win(client, id, invite.GetProperty("contentHash").GetString()!,
                        invite.GetProperty("opening").GetProperty("snapshot"));
                    var result = await SocialFixture.Get(client, Api + "/battles/" + id + "/result");
                    var drop = Assert.Single(result.GetProperty("rewards").GetProperty("equipment").EnumerateArray());
                    Assert.Equal(CardKey(grant), CardKey(drop));
                    await CheckSource(drop, "dungeon:" + id, 0);
                }

                var page = await SocialFixture.Get(client, Api);
                var input = new { requestId = SocialFixture.Id(), count = 3, revision = page.GetProperty("revision").GetUInt64() };
                var sweep = await SocialFixture.Post(client, path + "/sweep", input);
                var drops = sweep.GetProperty("rewards").GetProperty("equipment");
                Assert.Equal(input.count, drops.GetArrayLength());
                for (int i = 0; i < input.count; i++)
                    await CheckSource(drops[i], "dungeon:sweep:" + input.requestId, i);
            }

            await using var restarted = f.Social.Restart();
            using var returned = restarted.CreateBattleClient();
            var login = await SocialFixture.Post(returned, "/api/entry/login", new { account = username, password });
            Assert.Equal(owner, await Enter(returned, login));
            var inventory = await SocialFixture.Get(returned, "/api/inventory/equipment");
            var items = inventory.GetProperty("items").EnumerateArray().ToDictionary(row => row.GetProperty("instanceId").GetString()!);
            Assert.Equal(10, grants.Count);
            foreach (var (id, receipt) in grants)
                Assert.Equal(CardKey(receipt), CardKey(items[id]));

            async Task CheckSource(JsonElement drop, string source, int index)
            {
                string instance = await f.Text("""
                    SELECT instance_id FROM inventory_equipment
                    WHERE player_id=@player AND realm_id=@realm AND source_ref=@source AND source_index=@idx
                    """, ("@player", owner), ("@source", source), ("@idx", index));
                Assert.Equal(instance, drop.GetProperty("instanceId").GetString());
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
