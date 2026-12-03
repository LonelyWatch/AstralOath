using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Xunit;

public sealed class HeroVisibilityTests
{
    private const string Tower = "/api/arena/tower";
    private const string ClosedHero = "c1034";

    [MySqlFact]
    public async Task ExistingClosedHeroStaysOwnedButIsHiddenAndCannotStartNewCombat()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, owner) = await fixture.Guest();
        using var originalClient = session;
        await using var trialHost = fixture.Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["BattlePreview:Enabled"] = "true" })));
        using var client = trialHost.CreateBattleClient();
        client.DefaultRequestHeaders.Authorization = originalClient.DefaultRequestHeaders.Authorization;

        var starters = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        using var originalSave = await client.PutAsJsonAsync(Tower + "/squads/1",
            new { number = 1, name = "原队伍", heroInstanceIds = new[] { starters[0], "", "", "" } });
        Assert.Equal(HttpStatusCode.OK, originalSave.StatusCode);
        var squadsBefore = await SocialFixture.Get(client, Tower + "/squads");
        var towerBefore = await SocialFixture.Get(client, Tower);
        var profileBefore = await SocialFixture.Get(client, "/api/profile/me");
        var mailBefore = await SocialFixture.Get(client, "/api/mail/summary");

        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        string closedInstance = await SeedOwnedHero(db, owner);
        await Execute(db, "UPDATE arena_player SET avatar_id=@avatar WHERE id=@owner",
            ("@avatar", ClosedHero), ("@owner", owner));
        var profile = await SocialFixture.Get(client, "/api/profile/me");
        Assert.Equal(starters[0], profile.GetProperty("representativeHero").GetProperty("instanceId").GetString());
        await Execute(db, """
            INSERT INTO arena_tower_squad_member(player_id,realm_id,number,slot,instance_id)
            VALUES(@owner,'undying-memory',1,2,@instance)
            """, ("@owner", owner), ("@instance", closedInstance));
        await SocialFixture.Get(client, "/api/summon");
        string storageInstance = await SeedClosedStorage(db, owner);
        var visible = await InventoryTests.Read(client, default);
        Assert.Equal(starters, InventoryTests.AssertStarters(visible));
        Assert.Equal(visible.GetProperty("heroes").GetArrayLength(), visible.GetProperty("used").GetInt32());
        Assert.DoesNotContain(visible.GetProperty("heroes").EnumerateArray(),
            hero => hero.GetProperty("templateId").GetString() == ClosedHero);
        Assert.Equal("", (await SocialFixture.Get(client, Tower + "/squads"))
            .GetProperty("squads")[0].GetProperty("heroInstanceIds")[1].GetString());

        using var growth = await client.GetAsync($"/api/inventory/heroes/{closedInstance}/growth");
        await AssertError(growth, HttpStatusCode.NotFound, "hero_not_found");

        var overflow = await SocialFixture.Get(client, "/api/summon/storage");
        Assert.DoesNotContain(overflow.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("instanceId").GetString() == storageInstance);
        using var claim = await client.PostAsJsonAsync("/api/summon/storage/claim", new { instanceIds = new[] { storageInstance } });
        await AssertError(claim, HttpStatusCode.NotFound, "summon_storage_item_missing");

        using var trial = await client.PostAsJsonAsync("/api/battle-preview/owned-trial",
            new { heroInstanceIds = new[] { closedInstance } });
        await AssertUnavailable(trial);
        using var challenge = await client.PostAsJsonAsync(Tower + "/stages/1/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = new[] { starters[0], "", closedInstance, "" } });
        await AssertUnavailable(challenge);
        using var save = await client.PutAsJsonAsync(Tower + "/squads/1",
            new { number = 1, name = "新队伍", heroInstanceIds = new[] { starters[0], closedInstance, "", "" } });
        await AssertUnavailable(save);

        Assert.Equal(squadsBefore.GetRawText(), (await SocialFixture.Get(client, Tower + "/squads")).GetRawText());
        Assert.Equal(towerBefore.GetProperty("flags").GetInt32(),
            (await SocialFixture.Get(client, Tower)).GetProperty("flags").GetInt32());
        Assert.Equal(profileBefore.GetProperty("rank").GetProperty("experience").GetInt64(),
            (await SocialFixture.Get(client, "/api/profile/me")).GetProperty("rank").GetProperty("experience").GetInt64());
        Assert.Equal(mailBefore.GetProperty("energy").GetProperty("balance").GetInt32(),
            (await SocialFixture.Get(client, "/api/mail/summary")).GetProperty("energy").GetProperty("balance").GetInt32());
        using var preserved = new MySqlCommand("""
            SELECT COUNT(*) FROM inventory_hero
            WHERE player_id=@owner AND instance_id=@id AND template_id=@template AND level=37 AND stars=5
            """, db);
        preserved.Parameters.AddWithValue("@owner", owner);
        preserved.Parameters.AddWithValue("@id", closedInstance);
        preserved.Parameters.AddWithValue("@template", ClosedHero);
        Assert.Equal(1, Convert.ToInt32(await preserved.ExecuteScalarAsync()));
        Assert.Equal(1, await fixture.Count("""
            SELECT COUNT(*) FROM arena_tower_squad_member WHERE player_id=@p AND number=1 AND slot=2
            """, owner));
        Assert.Equal(1, await fixture.Count("""
            SELECT COUNT(*) FROM summon_storage WHERE player_id=@p AND template_id='c1034' AND kind='hero'
            """, owner));
        Assert.Equal(starters.Length + 1, await fixture.Count("SELECT COUNT(*) FROM inventory_hero WHERE player_id=@p", owner));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM arena_tower_battle WHERE player_id=@p", owner));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM battle_record WHERE ally_id=@p", owner));
        Assert.Equal(1, await fixture.Count("""
            SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='arena.squad.save'
            """, owner));
    }

    [MySqlFact]
    public async Task OldUnconfirmedMailCannotSendANowClosedHero()
    {
        await using var fixture = await SocialFixture.Create();
        var (session, owner) = await fixture.Guest();
        using var client = session;
        const string operatorId = "hero-launch-qa";
        string connection = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        var store = new MailStore(connection, MailCatalog.Load());
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync();
        await Execute(db, """
            INSERT INTO player_realm_membership(realm_id,player_id,first_entered_at,last_entered_at,registered)
            VALUES('undying-memory',@owner,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),TRUE)
            ON DUPLICATE KEY UPDATE registered=TRUE
            """, ("@owner", owner));
        var draft = new MailDraft(TemplateId: "maintenance", Attachments: [new("hero", "c1001", 1)]);
        var self = await store.PreviewSelf(owner, draft, default);
        var batch = await store.PreviewOperator(new("undying-memory", operatorId, "ids", [owner], [], draft), default);

        try
        {
            using var markClosed = new MySqlCommand("""
                UPDATE mail_preview SET frozen=JSON_SET(frozen,'$.rewards[0].key',@template,'$.attachments[0].key',@template)
                WHERE preview_id IN (@self,@batch)
                """, db);
            markClosed.Parameters.AddWithValue("@template", ClosedHero);
            markClosed.Parameters.AddWithValue("@self", self.PreviewId);
            markClosed.Parameters.AddWithValue("@batch", batch.PreviewId);
            Assert.Equal(2, await markClosed.ExecuteNonQueryAsync());

            var send = new MailSendInput(SocialFixture.Id(), self.PreviewId);
            var selfError = await Record.ExceptionAsync(() => store.SendSelf(owner, send, default));
            var batchError = await Record.ExceptionAsync(() => store.ConfirmOperator(batch.PreviewId, operatorId, default));
            foreach (var failure in new[] { selfError, batchError })
            {
                var problem = Assert.IsType<EntryProblem>(failure);
                Assert.Equal(400, problem.Status);
                Assert.Equal("invalid_mail_spec", problem.Code);
            }
            using var batchCount = new MySqlCommand("SELECT COUNT(*) FROM mail_batch WHERE preview_id IN (@self,@batch)", db);
            batchCount.Parameters.AddWithValue("@self", self.PreviewId);
            batchCount.Parameters.AddWithValue("@batch", batch.PreviewId);
            Assert.Equal(0, Convert.ToInt32(await batchCount.ExecuteScalarAsync()));
            Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM mail_operation WHERE player_id=@p", owner));
            Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM mail_delivery WHERE player_id=@p", owner));
        }
        finally
        {
            await Execute(db, """
                DELETE target FROM mail_batch_target target JOIN mail_batch batch USING(batch_id)
                WHERE batch.preview_id IN (@self,@batch);
                DELETE FROM mail_batch WHERE preview_id IN (@self,@batch);
                DELETE FROM mail_preview_recipient WHERE preview_id IN (@self,@batch);
                DELETE FROM mail_preview WHERE preview_id IN (@self,@batch)
                """, ("@self", self.PreviewId), ("@batch", batch.PreviewId));
        }
    }

    private static Task AssertUnavailable(HttpResponseMessage response) =>
        AssertError(response, HttpStatusCode.Conflict, "hero_not_available");

    private static async Task AssertError(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(code, error.GetProperty("code").GetString());
    }

    private static async Task<string> SeedOwnedHero(MySqlConnection db, string owner)
    {
        using var insert = new MySqlCommand("""
            INSERT INTO inventory_hero(instance_id,player_id,realm_id,template_id,level,stars)
            VALUES(@id,@owner,'undying-memory',@template,37,5)
            """, db);
        string id = SocialFixture.Id();
        insert.Parameters.AddWithValue("@id", id);
        insert.Parameters.AddWithValue("@owner", owner);
        insert.Parameters.AddWithValue("@template", ClosedHero);
        Assert.Equal(1, await insert.ExecuteNonQueryAsync());
        return id;
    }

    private static async Task<string> SeedClosedStorage(MySqlConnection db, string owner)
    {
        string request = SocialFixture.Id(), instance = SocialFixture.Id();
        await Execute(db, """
            INSERT INTO summon_receipt(player_id,realm_id,request_id,receipt)
            VALUES(@owner,'undying-memory',@request,JSON_OBJECT());
            INSERT INTO summon_storage(instance_id,player_id,realm_id,request_id,draw_position,kind,template_id,stars)
            VALUES(@instance,@owner,'undying-memory',@request,1,'hero',@template,5)
            """, ("@request", request), ("@instance", instance), ("@owner", owner), ("@template", ClosedHero));
        return instance;
    }

    private static async Task Execute(MySqlConnection db, string sql, params (string Name, object Value)[] parameters)
    {
        using var command = new MySqlCommand(sql, db);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }
}
