using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

public sealed class SquadUniqueTests
{
    private const string Tower = "/api/arena/tower";

    [MySqlFact]
    public async Task OwnedTrialAlsoRejectsAnotherCopyOfTheSameConfiguredHero()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, owner) = await fixture.Guest(); using var client = account;
        string[] starters = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        string clone = await AddHero(owner, "c1001", 3);
        var inventory = fixture.Factory.Services.GetRequiredService<InventoryStore>();
        var problem = await Assert.ThrowsAsync<EntryProblem>(() => inventory.ReadTrialFormation(owner,
            new[] { starters[0], clone }, default));
        Assert.Equal(400, problem.Status);
        Assert.Equal("trial_formation_invalid", problem.Code);
        var valid = await inventory.ReadTrialFormation(owner, new[] { clone, starters[1] }, default);
        Assert.Equal(new[] { "c1001", "c1005" }, valid.Select(h => h.HeroId));
    }

    [MySqlFact]
    public async Task SavingAnotherInstanceOfTheSameHeroIsRejectedWithoutChangingTheSavedSquad()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, owner) = await fixture.Guest(); using var client = account;
        string[] starters = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        string clone = await AddHero(owner, "c1001", 3);
        string[] valid = [starters[0], "", starters[1], ""];
        using var saved = await client.PutAsJsonAsync(Tower + "/squads/1", new { number = 1, name = "原队伍", heroInstanceIds = valid });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        long audits = await Saves(fixture, owner);
        using var duplicate = await client.PutAsJsonAsync(Tower + "/squads/1", new
        { number = 1, name = "非法队伍", heroInstanceIds = new[] { starters[0], clone, starters[1], "" } });
        await Rejected(duplicate);
        var squads = await SocialFixture.Get(client, Tower + "/squads");
        Assert.Equal("原队伍", squads.GetProperty("squads")[0].GetProperty("name").GetString());
        Assert.Equal(valid, Ids(squads.GetProperty("squads")[0]));
        Assert.Equal(audits, await Saves(fixture, owner));
    }

    [MySqlFact]
    public async Task DirectChallengeRejectsDuplicateDefinitionsBeforeSpendingFlagsOrCreatingBattleRecords()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, owner) = await fixture.Guest(); using var client = account;
        string[] starters = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        string clone = await AddHero(owner, "c1001", 3);
        int flags = (await SocialFixture.Get(client, Tower)).GetProperty("flags").GetInt32();
        string request = SocialFixture.Id();
        using var duplicate = await client.PostAsJsonAsync(Tower + "/stages/1/challenge", new
        { requestId = request, heroInstanceIds = new[] { starters[0], "", clone, starters[1] } });
        await Rejected(duplicate);
        Assert.Equal(flags, (await SocialFixture.Get(client, Tower)).GetProperty("flags").GetInt32());
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM arena_tower_battle WHERE player_id=@p", owner));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM battle_record WHERE ally_id=@p", owner));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='arena.tower.challenge'", owner));
        var valid = await SocialFixture.Post(client, Tower + "/stages/1/challenge", new
        { requestId = request, heroInstanceIds = new[] { starters[0], "", starters[1], starters[2] } });
        string battle = valid.GetProperty("roomId").GetString()!;
        Assert.Equal(flags - 1, (await SocialFixture.Get(client, Tower)).GetProperty("flags").GetInt32());
        await using var restart = fixture.Restart();
        using var returned = restart.CreateBattleClient();
        returned.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        var restored = await SocialFixture.Get(returned, Tower + "/battles/" + battle);
        var allies = restored.GetProperty("snapshot").GetProperty("units").EnumerateArray()
            .Where(u => u.GetProperty("slot").GetProperty("side").GetInt32() == 0).ToArray();
        Assert.Equal(3, allies.Select(u => u.GetProperty("definitionId").GetString()).Distinct().Count());
        Assert.Equal(new[] { 1, 3, 4 }, allies.Select(u => u.GetProperty("slot").GetProperty("position").GetInt32()).Order());
    }

    [MySqlFact]
    public async Task ExistingInvalidPresetRemainsEditableButCannotStartAnotherBattle()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, owner) = await fixture.Guest(); using var client = account;
        string[] starters = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        string clone = await AddHero(owner, "c1001", 3);
        using var save = await client.PutAsJsonAsync(Tower + "/squads/1", new
        { number = 1, name = "旧队伍", heroInstanceIds = new[] { starters[0], "", "", "" } });
        Assert.Equal(HttpStatusCode.OK, save.StatusCode);
        await using (var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")))
        {
            await db.OpenAsync();
            using var old = new MySqlCommand("INSERT INTO arena_tower_squad_member VALUES(@owner,'undying-memory',1,3,@clone)", db);
            old.Parameters.AddWithValue("@owner", owner); old.Parameters.AddWithValue("@clone", clone);
            await old.ExecuteNonQueryAsync();
        }
        var before = (await SocialFixture.Get(client, Tower + "/squads")).GetRawText();
        using var challenge = await client.PostAsJsonAsync(Tower + "/stages/1/challenge", new
        { requestId = SocialFixture.Id(), heroInstanceIds = new[] { starters[0], "", clone, "" } });
        await Rejected(challenge);
        Assert.Equal(before, (await SocialFixture.Get(client, Tower + "/squads")).GetRawText());
        using var repaired = await client.PutAsJsonAsync(Tower + "/squads/1", new
        { number = 1, name = "旧队伍", heroInstanceIds = new[] { "", "", clone, "" } });
        Assert.Equal(HttpStatusCode.OK, repaired.StatusCode);
        await SocialFixture.Post(client, Tower + "/stages/1/challenge", new
        { requestId = SocialFixture.Id(), heroInstanceIds = new[] { "", "", clone, "" } });
    }

    [MySqlFact]
    public async Task DifferentConfiguredHeroesAndTheSameHeroInDifferentSquadsAreAllowed()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, owner) = await fixture.Guest(); using var client = account;
        string[] starters = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        string mercedes = starters[1];
        string celestial = await AddHero(owner, "c1003", 4);
        foreach (int number in new[] { 1, 2 })
        {
            using var saved = await client.PutAsJsonAsync(Tower + "/squads/" + number, new
            { number, name = "形态队", heroInstanceIds = new[] { mercedes, "", celestial, "" } });
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        }
        var invitation = await SocialFixture.Post(client, Tower + "/stages/1/challenge", new
        { requestId = SocialFixture.Id(), heroInstanceIds = new[] { mercedes, "", celestial, "" } });
        var allies = invitation.GetProperty("opening").GetProperty("snapshot").GetProperty("units").EnumerateArray()
            .Where(u => u.GetProperty("slot").GetProperty("side").GetInt32() == 0);
        Assert.Equal(new[] { "c1003", "c1005" }, allies.Select(u => u.GetProperty("definitionId").GetString()).Order());
    }

    private static string[] Ids(JsonElement squad) => squad.GetProperty("heroInstanceIds").EnumerateArray().Select(v => v.GetString()!).ToArray();
    private static Task<long> Saves(SocialFixture fixture, string owner) => fixture.Count(
        "SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='arena.squad.save'", owner);
    private static async Task Rejected(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("trial_formation_invalid", body.GetProperty("code").GetString());
    }
    private static async Task<string> AddHero(string owner, string template, int stars)
    {
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        string id = SocialFixture.Id();
        using var insert = new MySqlCommand("""
            INSERT INTO inventory_hero(instance_id,player_id,realm_id,template_id,level,stars)
            VALUES(@id,@owner,'undying-memory',@template,1,@stars)
            """, db);
        insert.Parameters.AddWithValue("@id", id); insert.Parameters.AddWithValue("@owner", owner);
        insert.Parameters.AddWithValue("@template", template); insert.Parameters.AddWithValue("@stars", stars);
        await insert.ExecuteNonQueryAsync();
        return id;
    }
}
