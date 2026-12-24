using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Mail;
using AstralOath.Server.Summon;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

[Collection("Daily quest accounts")]
public sealed class MoonlightChoiceTests
{
    private const string Box = "moonlight_hero_choice";
    private const string CurrentName = "5★月光英雄自选箱";
    private const string LegacyName = "5★月光英雄自选书";
    private const string Icon = "sp_heromselect_3";
    private const string Choice = "/api/inventory/choices/" + Box;
    private static string Database => Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;

    // 无参数，返回 Task。通过同一活动验证改名前后冻结的两份邮件、实际到账、自选六人范围和独立召唤历史。
    [MySqlFact]
    public async Task RegistrationMailGrantsOneBoxAndRedeemsOneOfTheFirstSixWithoutDrawing()
    {
        await using var fixture = await SocialFixture.Create();
        using var client = fixture.Factory.CreateBattleClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var ct = timeout.Token;
        var mail = new MailStore(Database, MailCatalog.Load());
        using var reader = new StreamReader(typeof(MailCatalog).Assembly.GetManifestResourceStream("AstralOath.MailCatalog")!);
        var legacyCatalog = (await reader.ReadToEndAsync(ct)).Replace(CurrentName, LegacyName, StringComparison.Ordinal);
        var legacy = new MailStore(Database, new MailCatalog(legacyCatalog, fixture.Factory.Services.GetRequiredService<SummonCatalog>()));
        var id = SocialFixture.Id();
        var draft = new MailDraft(SenderId: "courier", Title: id, Body: "新手自选", ExpiresInDays: 30,
            Attachments: [new("material", Box, 1)]);
        var edit = new MailCampaignEdit(id, 0, "新手自选", "registeredLogin",
            DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 3600), null, true, draft);
        try
        {
            var saved = Assert.IsType<MailCampaignView>(await legacy.Campaign("save",
                JsonSerializer.Serialize(edit, MailCatalog.Json), "test", ct));
            Assert.Equal(LegacyName, Assert.Single(saved.Frozen.Attachments).Name);
            await using var account = await DailyQuestTests.Register(fixture.Factory, client);
            await DailyQuestTests.Enter(client);
            var payload = JsonSerializer.Serialize(edit with { Version = saved.Version }, MailCatalog.Json);
            var preview = Assert.IsType<MailCampaignView>(await mail.Campaign("preview", payload, "test", ct));
            Assert.Equal(CurrentName, Assert.Single(preview.Frozen.Attachments).Name);
            var published = Assert.IsType<MailCampaignView>(await mail.Campaign("save", payload, "test", ct));
            Assert.True(published.TriggerLocked);
            Assert.Equal(1, published.DeliveredCount);
            Assert.Equal(CurrentName, Assert.Single(published.Frozen.Attachments).Name);
            using var fresh = fixture.Factory.CreateBattleClient();
            await using var newPlayer = await DailyQuestTests.Register(fixture.Factory, fresh);
            await DailyQuestTests.Enter(fresh);
            var newInbox = (await SocialFixture.Get(fresh, "/api/mail/inbox")).GetProperty("items");
            var current = Assert.Single(newInbox.EnumerateArray(), x => x.GetProperty("title").GetString() == id);
            Assert.Equal(CurrentName, Assert.Single(current.GetProperty("attachments").EnumerateArray()).GetProperty("name").GetString());
            var resources = (await SocialFixture.Get(client, "/api/mail/catalog")).GetProperty("resources");
            var resource = Assert.Single(resources.EnumerateArray(), x => x.GetProperty("key").GetString() == Box);
            Assert.Equal("material", resource.GetProperty("kind").GetString());
            Assert.Equal(CurrentName, resource.GetProperty("name").GetString());
            Assert.Equal(Icon, resource.GetProperty("icon").GetString());

            var inbox = (await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items");
            var letter = Assert.Single(inbox.EnumerateArray(), x => x.GetProperty("title").GetString() == id);
            var item = Assert.Single(letter.GetProperty("attachments").EnumerateArray());
            Assert.Equal(Box, item.GetProperty("key").GetString());
            Assert.Equal(LegacyName, item.GetProperty("name").GetString());
            Assert.Equal(1, item.GetProperty("quantity").GetInt32());
            Assert.Equal(Icon, item.GetProperty("icon").GetString());
            Assert.Equal(5, item.GetProperty("stars").GetInt32());
            Assert.Equal(0, (await SocialFixture.Get(client, Choice)).GetProperty("quantity").GetInt32());
            var claim = new { requestId = SocialFixture.Id(), deliveryId = letter.GetProperty("deliveryId").GetString() };
            await SocialFixture.Post(client, "/api/mail/claim", claim);
            await SocialFixture.Post(client, "/api/mail/claim", claim);

            var bag = (await SocialFixture.Get(client, "/api/inventory/growth")).GetProperty("items");
            var box = Assert.Single(bag.EnumerateArray(), x => x.GetProperty("itemId").GetString() == Box);
            Assert.Equal(1, box.GetProperty("quantity").GetInt32());
            Assert.Equal("choice", box.GetProperty("action").GetString());
            Assert.Equal(5, box.GetProperty("rarity").GetInt32());
            Assert.Equal(Icon, box.GetProperty("icon").GetString());
            Assert.Equal(resource.GetProperty("name").GetString(), box.GetProperty("name").GetString());
            var choices = await SocialFixture.Get(client, Choice);
            Assert.Equal("hero", choices.GetProperty("kind").GetString());
            Assert.Equal(new[] { "c2007", "c2012", "c2047", "c1022", "c2006", "c2050" },
                choices.GetProperty("templateIds").Deserialize<string[]>());
            foreach (string invalid in new[] { "c1007", "c2049", "random" })
            {
                using var denied = await client.PostAsJsonAsync(Choice, new { requestId = SocialFixture.Id(), templateId = invalid }, ct);
                Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
            }
            var pick = new { requestId = SocialFixture.Id(), templateId = "c2050" };
            var results = await Task.WhenAll(SocialFixture.Post(client, Choice, pick), SocialFixture.Post(client, Choice, pick));
            Assert.All(results, r =>
            {
                Assert.Equal(pick.templateId, r.GetProperty("templateId").GetString());
                Assert.Equal(5, r.GetProperty("stars").GetInt32());
            });
            using var empty = await client.PostAsJsonAsync(Choice, new { requestId = SocialFixture.Id(), templateId = "c2007" }, ct);
            Assert.Equal(HttpStatusCode.Conflict, empty.StatusCode);
            Assert.Equal(0, (await SocialFixture.Get(client, Choice)).GetProperty("quantity").GetInt32());
            Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM inventory_hero WHERE player_id=@p AND template_id='c2050' AND stars=5 AND level=1", account.Id));
            Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM summon_collection WHERE player_id=@p AND template_id='c2050'", account.Id));
            Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM summon_receipt WHERE player_id=@p", account.Id));
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await using var db = new MySqlConnection(Database);
            await db.OpenAsync(cleanup.Token);
            using var delete = new MySqlCommand("DELETE FROM mail_campaign WHERE id=@id", db);
            delete.Parameters.AddWithValue("@id", id);
            await delete.ExecuteNonQueryAsync(cleanup.Token);
        }
    }
}
