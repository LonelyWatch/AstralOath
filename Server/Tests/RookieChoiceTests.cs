using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using AstralOath.Server.Summon;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

public sealed class RookieChoiceTests
{
    private const string Root = "/api/inventory/choices/";
    private const string Hero = "rookie_hero_choice";
    private const string Artifact = "rookie_artifact_choice";

    [MySqlFact]
    public async Task OnlyOwnedBoxesCanGrantEligibleFiveStarTemplatesOnce()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, player) = await fixture.Guest();
        using var session = client;
        using var anonymous = fixture.Factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync(Root + Hero)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Root + "ma_moragora1")).StatusCode);

        var catalog = fixture.Factory.Services.GetRequiredService<SummonCatalog>();
        var heroes = await SocialFixture.Get(client, Root + Hero);
        var artifacts = await SocialFixture.Get(client, Root + Artifact);
        Assert.Equal(0, heroes.GetProperty("quantity").GetInt32());
        Assert.Equal("hero", heroes.GetProperty("kind").GetString());
        Assert.Equal("artifact", artifacts.GetProperty("kind").GetString());
        Assert.Equal(catalog.WishHeroCandidates,
            heroes.GetProperty("templateIds").Deserialize<string[]>());
        Assert.Equal(catalog.WishArtifactCandidates, artifacts.GetProperty("templateIds").Deserialize<string[]>());
        await Seed(player);

        var (other, _) = await fixture.Guest();
        using var otherSession = other;
        var choose = new { requestId = SocialFixture.Id(), templateId = "c1007" };
        await Rejected(other, Hero, choose, HttpStatusCode.Conflict);
        foreach (var templateId in new[] { "c5071", "c2049", "c1001", "efw01", "c9999", "C1007", "" })
            await Rejected(client, Hero, new { requestId = SocialFixture.Id(), templateId }, HttpStatusCode.BadRequest);
        await Rejected(client, Artifact, new { requestId = SocialFixture.Id(), templateId = "ef301" }, HttpStatusCode.BadRequest);
        await Rejected(client, Hero, new { requestId = Guid.Empty.ToString("N"), choose.templateId }, HttpStatusCode.BadRequest);
        await Rejected(client, Hero, new { choose.requestId, choose.templateId, quantity = 2 }, HttpStatusCode.BadRequest);
        Assert.Equal(1, await Balance(client, Hero));

        var concurrent = await Task.WhenAll(Enumerable.Range(0, 3)
            .Select(_ => SocialFixture.Post(client, Root + Hero, choose)));
        Assert.All(concurrent, receipt =>
        {
            Assert.Equal(choose.requestId, receipt.GetProperty("requestId").GetString());
            Assert.Equal(Hero, receipt.GetProperty("itemId").GetString());
            Assert.Equal(choose.templateId, receipt.GetProperty("templateId").GetString());
            Assert.Equal(5, receipt.GetProperty("stars").GetInt32());
        });
        await Rejected(client, Hero, new { choose.requestId, templateId = "c1002" }, HttpStatusCode.Conflict);
        await Rejected(client, Hero, new { requestId = SocialFixture.Id(), choose.templateId }, HttpStatusCode.Conflict);
        await Rejected(client, Artifact, new { choose.requestId, templateId = "efw01" }, HttpStatusCode.Conflict);
        Assert.Equal(0, await Balance(client, Hero));

        var race = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            client.PostAsJsonAsync(Root + Artifact, new { requestId = SocialFixture.Id(), templateId = "efw01" })));
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(race, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(0, await Balance(client, Artifact));
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM inventory_hero WHERE player_id=@p AND template_id='c1007' AND stars=5 AND level=1", player));
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM inventory_artifact WHERE player_id=@p AND template_id='efw01' AND source='rookie-choice'", player));
        Assert.Equal(2, await fixture.Count("SELECT COUNT(*) FROM summon_collection WHERE player_id=@p AND template_id IN ('c1007','efw01')", player));
        Assert.Equal(2, await fixture.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id IN ('rookie_hero_choice','rookie_artifact_choice') AND delta=-1", player));
        Assert.Equal(2, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='inventory.choice.redeem'", player));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM summon_receipt WHERE player_id=@p", player));
    }

    [MySqlFact]
    public async Task FullBagsRollBackBothTheDebitAndRequestSoRetryCanSucceed()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, player) = await fixture.Guest();
        using var session = client;
        await SocialFixture.Get(client, "/api/inventory/heroes");
        await Seed(player);
        await Sql(player, """
            UPDATE inventory_capacity SET capacity=3 WHERE player_id=@player AND realm_id=@realm;
            INSERT INTO inventory_artifact(instance_id,player_id,realm_id,template_id,source)
            WITH RECURSIVE slots(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM slots WHERE n < @capacity)
            SELECT REPLACE(UUID(),'-',''),@player,@realm,'ef301','fixture' FROM slots;
            """);
        var hero = new { requestId = SocialFixture.Id(), templateId = "c1007" };
        var artifact = new { requestId = SocialFixture.Id(), templateId = "efw01" };
        await Rejected(client, Hero, hero, HttpStatusCode.Conflict);
        await Rejected(client, Artifact, artifact, HttpStatusCode.Conflict);
        Assert.Equal(1, await Balance(client, Hero));
        Assert.Equal(1, await Balance(client, Artifact));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='inventory.choice.redeem'", player));
        await Sql(player, """
            UPDATE inventory_capacity SET capacity=4 WHERE player_id=@player AND realm_id=@realm;
            DELETE FROM inventory_artifact WHERE player_id=@player AND realm_id=@realm AND source='fixture' LIMIT 1;
            """);
        await SocialFixture.Post(client, Root + Hero, hero);
        await SocialFixture.Post(client, Root + Artifact, artifact);
        await SocialFixture.Post(client, Root + Artifact, artifact);
        Assert.Equal(0, await Balance(client, Hero));
        Assert.Equal(0, await Balance(client, Artifact));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM summon_storage WHERE player_id=@p", player));
    }

    /// <summary>无参数，返回 Task。验证自选箱预览、非法目标拒绝与塔玛林尔重复请求只扣发一次。</summary>
    [MySqlFact]
    public async Task RookieBoxCanGrantTamarinneOnceButCannotGrantPolitis()
    {
        await using var fixture = await SocialFixture.Create();
        var (client, player) = await fixture.Guest();
        using var session = client;
        await SocialFixture.Get(client, "/api/inventory/heroes");
        await Seed(player);
        var preview = await SocialFixture.Get(client, Root + Hero);
        var ids = preview.GetProperty("templateIds").Deserialize<string[]>()!;
        Assert.Contains("c1067", ids);
        Assert.DoesNotContain("c1112", ids);
        await Rejected(client, Hero, new { requestId = SocialFixture.Id(), templateId = "c1112" }, HttpStatusCode.BadRequest);
        Assert.Equal(1, await Balance(client, Hero));
        var request = new { requestId = SocialFixture.Id(), templateId = "c1067" };
        for (int i = 0; i < 2; i++)
        {
            var receipt = await SocialFixture.Post(client, Root + Hero, request);
            Assert.Equal("c1067", receipt.GetProperty("templateId").GetString());
        }
        Assert.Equal(0, await Balance(client, Hero));
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM inventory_hero WHERE player_id=@p AND template_id='c1067' AND stars=5", player));
    }

    private static async Task<int> Balance(HttpClient client, string item) =>
        (await SocialFixture.Get(client, Root + item)).GetProperty("quantity").GetInt32();

    private static async Task Rejected(HttpClient client, string item, object body, HttpStatusCode expected)
    {
        using var result = await client.PostAsJsonAsync(Root + item, body);
        Assert.Equal(expected, result.StatusCode);
    }

    private static Task Seed(string player) => Sql(player, """
        INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance)
        SELECT @player,@realm,item_id,1 FROM hero_growth_item_config
        WHERE action_id='choice' AND item_id IN ('rookie_hero_choice','rookie_artifact_choice');
        """);

    private static async Task Sql(string player, string sql)
    {
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var command = new MySqlCommand(sql, db);
        command.Parameters.AddWithValue("@player", player);
        command.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        command.Parameters.AddWithValue("@capacity", InventoryStore.ArtifactCapacity);
        await command.ExecuteNonQueryAsync();
    }
}
