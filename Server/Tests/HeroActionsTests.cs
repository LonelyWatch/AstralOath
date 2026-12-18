using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MySqlConnector;
using Xunit;

public sealed class HeroActionsTests
{
    private const string Path = "/api/inventory/heroes/actions";
    private static object Request(string kind, bool enabled, params string[] instanceIds) =>
        new { requestId = SocialFixture.Id(), kind, enabled, instanceIds };

    [MySqlFact]
    public async Task FlagsStayOnSingleCopyAndRepresentativeChangesProfile()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, owner) = await fixture.Guest();
        using var session = client;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        string clone = await Clone(owner);
        await SocialFixture.Post(client, Path, Request("favorite", true, clone));
        await SocialFixture.Post(client, Path, Request("lock", true, clone));
        await SocialFixture.Post(client, Path, Request("representative", true, clone));
        var profile = await SocialFixture.Get(client, "/api/profile/me");
        Assert.True(profile.GetProperty("representativeConfigured").GetBoolean());
        Assert.Equal(clone, profile.GetProperty("representativeHero").GetProperty("instanceId").GetString());
        var entries = (await InventoryTests.Read(client, default)).GetProperty("heroes").EnumerateArray().ToArray();
        foreach (var key in new[] { "locked", "favorite", "representative" })
            Assert.Equal(clone, Assert.Single(entries, h => h.GetProperty(key).GetBoolean()).GetProperty("instanceId").GetString());
        await SocialFixture.Post(client, Path, Request("representative", true, ids[1]));
        Assert.Equal("c1005", (await SocialFixture.Get(client, "/api/profile/me")).GetProperty("avatarId").GetString());
        await Rejected(client, Request("transfer", false, clone), HttpStatusCode.Conflict);
        await SocialFixture.Post(client, Path, Request("lock", false, clone));
        await Rejected(client, Request("transfer", false, clone), HttpStatusCode.Conflict);
        await SocialFixture.Post(client, Path, Request("favorite", false, clone));
        await Rejected(client, Request("transfer", false, ids[1]), HttpStatusCode.Conflict);
        Assert.Equal(4, (await InventoryTests.Read(client, default)).GetProperty("used").GetInt32());
    }

    [MySqlFact]
    public async Task TransferRejectsForeignDuplicateAndDeployedCopiesAndGrantsOnlyOnce()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, owner) = await fixture.Guest();
        using var session = client;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        string clone = await Clone(owner);
        var (other, _) = await fixture.Guest();
        using var another = other;
        await Rejected(other, Request("transfer", false, clone), HttpStatusCode.NotFound);
        await Rejected(client, Request("transfer", false, clone, clone), HttpStatusCode.BadRequest);
        await Rejected(client, Request("transfer", false, Enumerable.Range(1,13).Select(_=>SocialFixture.Id()).ToArray()), HttpStatusCode.BadRequest);
        using var save = await client.PutAsJsonAsync("/api/arena/tower/squads/1",
            new { number = 1, name = "测试", heroInstanceIds = new[] { ids[1], "", "", "" } });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        await Rejected(client, Request("transfer", false, clone, ids[1]), HttpStatusCode.Conflict);
        var op = Request("transfer", false, clone);
        var receipts = await Task.WhenAll(SocialFixture.Post(client, Path, op), SocialFixture.Post(client, Path, op));
        Assert.Equal(receipts[0].GetRawText(),receipts[1].GetRawText());
        var items = receipts[0].GetProperty("rewards").EnumerateArray()
            .ToDictionary(x => x.GetProperty("itemId").GetString()!, x => x.GetProperty("quantity").GetInt32());
        Assert.Equal(800, items["gold"]);
        Assert.Equal(1, items["silverTransmitStones"]);
        Assert.Equal(4, items["ma_elemental_1"]);
        Assert.Equal(ids,InventoryTests.AssertStarters(await InventoryTests.Read(client,default)));
        Assert.Equal(1,await fixture.Count("SELECT balance FROM inventory_artifact_material WHERE material_id='silverTransmitStones' AND player_id=@p", owner));
        Assert.Equal(1,await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='inventory.hero.transfer' AND actor_id=@p", owner));
        await Rejected(client,Request("transfer",false,clone),HttpStatusCode.NotFound);
    }

    [MySqlFact]
    public async Task BatchTransferRetainsOneHeroAndAggregatesRewards()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, _) = await fixture.Guest();
        using var session = client;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        await Rejected(client, Request("transfer", false, ids), HttpStatusCode.Conflict);
        var receipt = await SocialFixture.Post(client, Path, Request("transfer", false, ids[1], ids[2]));
        var rewards = receipt.GetProperty("rewards").EnumerateArray()
            .ToDictionary(x => x.GetProperty("itemId").GetString()!, x => x.GetProperty("quantity").GetInt32());
        Assert.Equal(6000, rewards["gold"]);
        Assert.Equal(20, rewards["silverTransmitStones"]);
        Assert.Equal(8, rewards["ma_elemental_2"]);
        var roster = await InventoryTests.Read(client, default);
        Assert.Equal(ids[0], Assert.Single(roster.GetProperty("heroes").EnumerateArray()).GetProperty("instanceId").GetString());
    }

    [MySqlFact]
    public async Task MaxSkillsRetainTheirMaterialAndContributeToRosterTotal()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, _) = await fixture.Guest();
        using var session = client;
        string starter = InventoryTests.AssertStarters(await InventoryTests.Read(client, default))[0];
        string path = "/api/inventory/heroes/" + starter + "/growth";
        var skill = (await SocialFixture.Get(client, path)).GetProperty("skills")[0];
        string material = skill.GetProperty("materialId").GetString()!;
        int total = skill.GetProperty("maxRank").GetInt32();
        Assert.True(total > 0);
        foreach (var key in new[] { "gold", material })
            await SocialFixture.Post(client, "/api/development/gm/actions", new
            { requestId = SocialFixture.Id(), action = "set", key, value = key == "gold" ? 1000000 : 100 });
        for (int n = 0; n < total; ++n)
            skill = (await SocialFixture.Post(client, path, new
            { requestId = SocialFixture.Id(), action = "skill", skillId = skill.GetProperty("skillId").GetString() })).GetProperty("skills")[0];
        Assert.Equal(material, skill.GetProperty("materialId").GetString());
        Assert.Equal(total, (await InventoryTests.Read(client,default)).GetProperty("heroes")[0].GetProperty("skillPlus").GetInt32());
    }

    private static async Task Rejected(HttpClient client, object command, HttpStatusCode expected)
    {
        using var result = await client.PostAsJsonAsync(Path, command);
        Assert.Equal(expected, result.StatusCode);
    }

    private static async Task<string> Clone(string owner)
    {
        string clone = SocialFixture.Id();
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var sql = new MySqlCommand("""
            INSERT INTO inventory_hero(instance_id, player_id, realm_id, template_id, level, stars)
            VALUES(@id, @owner, 'undying-memory', 'c1001', 5, 3);
            """, db);
        sql.Parameters.AddWithValue("@owner",owner);
        sql.Parameters.AddWithValue("@id",clone);
        await sql.ExecuteNonQueryAsync();
        return clone;
    }
}
