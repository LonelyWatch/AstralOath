using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Mail;
using MySqlConnector;
using Xunit;

[Collection("Daily quest accounts")]
public sealed class MoonlightChoiceTests
{
    private const string Book = "moonlight_hero_choice";
    private const string Icon = "sp_heromselect_3";
    private const string Choice = "/api/inventory/choices/" + Book;
    private static string Database => Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;

    // 无参数，返回 Task。通过管理服务发布注册活动，验证新号领书、自选六人范围、重复操作和独立召唤历史。
    [MySqlFact]
    public async Task RegistrationMailGrantsOneBookAndRedeemsOneOfTheFirstSixWithoutDrawing()
    {
        await using var fixture = await SocialFixture.Create();
        using var client = fixture.Factory.CreateBattleClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var ct = timeout.Token;
        var mail = new MailStore(Database, MailCatalog.Load());
        var id = SocialFixture.Id();
        var draft = new MailDraft(SenderId: "courier", Title: id, Body: "新手自选", ExpiresInDays: 30,
            Attachments: [new("material", Book, 1)]);
        var edit = new MailCampaignEdit(id, 0, "新手自选", "registeredLogin",
            DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 3600), null, true, draft);
        try
        {
            var saved = Assert.IsType<MailCampaignView>(await mail.Campaign("save",
                JsonSerializer.Serialize(edit, MailCatalog.Json), "test", ct));
            Assert.Equal(Icon, Assert.Single(saved.Frozen.Attachments).Icon);
            await using var account = await DailyQuestTests.Register(fixture.Factory, client);
            await DailyQuestTests.Enter(client);
            var resources = (await SocialFixture.Get(client, "/api/mail/catalog")).GetProperty("resources");
            var resource = Assert.Single(resources.EnumerateArray(), x => x.GetProperty("key").GetString() == Book);
            Assert.Equal("material", resource.GetProperty("kind").GetString());
            Assert.Equal(Icon, resource.GetProperty("icon").GetString());

            var inbox = (await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items");
            var letter = Assert.Single(inbox.EnumerateArray(), x => x.GetProperty("title").GetString() == id);
            var item = Assert.Single(letter.GetProperty("attachments").EnumerateArray());
            Assert.Equal(Book, item.GetProperty("key").GetString());
            Assert.Equal(1, item.GetProperty("quantity").GetInt32());
            Assert.Equal(Icon, item.GetProperty("icon").GetString());
            Assert.Equal(5, item.GetProperty("stars").GetInt32());
            Assert.Equal(0, (await SocialFixture.Get(client, Choice)).GetProperty("quantity").GetInt32());
            var claim = new { requestId = SocialFixture.Id(), deliveryId = letter.GetProperty("deliveryId").GetString() };
            await SocialFixture.Post(client, "/api/mail/claim", claim);
            await SocialFixture.Post(client, "/api/mail/claim", claim);

            var bag = (await SocialFixture.Get(client, "/api/inventory/growth")).GetProperty("items");
            var book = Assert.Single(bag.EnumerateArray(), x => x.GetProperty("itemId").GetString() == Book);
            Assert.Equal(1, book.GetProperty("quantity").GetInt32());
            Assert.Equal("choice", book.GetProperty("action").GetString());
            Assert.Equal(5, book.GetProperty("rarity").GetInt32());
            Assert.Equal(Icon, book.GetProperty("icon").GetString());
            Assert.Equal(resource.GetProperty("name").GetString(), book.GetProperty("name").GetString());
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
