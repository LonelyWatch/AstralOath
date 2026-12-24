using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Entry;
using AstralOath.Server.Mail;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

// These tests create real credentials. Isolate registration fixtures sharing the email expiry sweep.
[CollectionDefinition("Daily quest accounts", DisableParallelization = true)]
public sealed class DailyQuestAccounts;

[Collection("Daily quest accounts")]
public sealed class DailyQuestTests
{
    private const string Inbox = "/api/mail/inbox";
    private const string Summary = "/api/mail/summary";
    private const string SelectRealm = "/api/entry/select-realm";
    private const string Password = "isolated daily quest player";
    private static readonly object Realm = new { realmId = EntryEndpoints.RealmId, appVersion = "0.1.27" };

    [MySqlFact]
    public async Task RealmEntrySendsOneStandardLetterAndOnlyClaimCreditsItsRewards()
    {
        await using var f = await SocialFixture.Create();
        await using var host = WithClock(f, new Clock());
        using var client = host.CreateClient();
        await using var account = await Register(host, client);
        using var wrong = await client.PostAsJsonAsync(SelectRealm, new { realmId = "unknown" });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM mail_delivery WHERE player_id=@p", account.Id));

        await Enter(client);
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM mail_delivery WHERE player_id=@p", account.Id));
        var letter = Assert.Single((await SocialFixture.Get(client, Inbox)).GetProperty("items").EnumerateArray());
        Assert.Equal("dailyQuest", letter.GetProperty("templateId").GetString());
        Assert.Equal("standard", letter.GetProperty("letterType").GetString());
        Assert.True(letter.GetProperty("bulkEligible").GetBoolean());
        var rewards = new Dictionary<string, int>
        {
            ["friendship"] = 200, ["gold"] = 300000, ["skystones"] = 100, ["bookmarks"] = 10,
            ["silverTransmitStones"] = 10, ["goldTransmitStones"] = 1
        };
        var attachments = letter.GetProperty("attachments").EnumerateArray().ToArray();
        Assert.Equal(rewards.Count, attachments.Length);
        Assert.Equal(rewards.Keys, attachments.Select(item => item.GetProperty("key").GetString()));
        var body = letter.GetProperty("body").GetString();
        Assert.DoesNotContain("声誉", body);
        Assert.DoesNotContain("增益", body);
        Assert.DoesNotContain("10%", body);
        foreach (var reward in attachments)
            Assert.Equal(rewards[reward.GetProperty("key").GetString()!], reward.GetProperty("quantity").GetInt32());
        var before = await Balances(client);
        Assert.Equal(JsonValueKind.Null, (await SocialFixture.Get(client, Summary)).GetProperty("dailyGoldBoostUntil").ValueKind);
        string id = letter.GetProperty("deliveryId").GetString()!;
        var input = new { requestId = SocialFixture.Id(), deliveryIds = new[] { id } };
        var result = await SocialFixture.Post(client, "/api/mail/claim-all", input);
        Assert.Equal(id, Assert.Single(result.GetProperty("claimed").EnumerateArray()).GetString());
        Assert.Equal(rewards.Keys.Order(), result.GetProperty("rewards").EnumerateArray()
            .Select(item => item.GetProperty("key").GetString()).Order());
        await SocialFixture.Post(client, "/api/mail/claim-all", input);
        var after = await Balances(client);
        foreach (var (key, amount) in rewards)
            Assert.Equal(before.GetValueOrDefault(key) + amount, after[key]);
        Assert.Equal(before["reputation"], after["reputation"]);
        var summary = await SocialFixture.Get(client, Summary);
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("dailyGoldBoostUntil").ValueKind);
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE subject_id=@p AND operation='mail.claim'", id));

        var session = await SocialFixture.Post(client, "/api/entry/login", new { account = account.Name, password = Password });
        client.DefaultRequestHeaders.Authorization = Bearer(session);
        await Enter(client);
        Assert.Empty((await SocialFixture.Get(client, Inbox)).GetProperty("items").EnumerateArray());
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM mail_delivery WHERE player_id=@p", account.Id));
    }

    [MySqlFact]
    public async Task ResumedSessionUsesServiceDayAcrossConcurrentHostsAndSkipsMissedDays()
    {
        await using var f = await SocialFixture.Create();
        var clock = new Clock();
        await using var host = WithClock(f, clock);
        using var first = host.CreateClient();
        await using var account = await Register(host, first);
        await Enter(first);
        await using var restarted = WithClock(f, clock);
        using var other = restarted.CreateClient();
        other.DefaultRequestHeaders.Authorization = first.DefaultRequestHeaders.Authorization;
        Assert.Equal(1, (await SocialFixture.Get(other, Summary)).GetProperty("effectiveCount").GetInt32());
        clock.Now = clock.Now.AddSeconds(1);
        await Task.WhenAll(SocialFixture.Get(first, Summary), SocialFixture.Get(other, Inbox),
            SocialFixture.Get(other, Summary), SocialFixture.Get(first, Inbox));
        Assert.Equal(2, await f.Count("SELECT COUNT(*) FROM mail_delivery WHERE player_id=@p", account.Id));
        clock.Now = clock.Now.AddDays(3);
        Assert.Equal(3, (await SocialFixture.Get(first, Inbox)).GetProperty("items").GetArrayLength());
        Assert.Equal(3, await f.Count("SELECT COUNT(*) FROM daily_quest_mail WHERE player_id=@p AND delivery_id IS NOT NULL", account.Id));
        var (guest, _) = await f.Guest();
        using (guest)
        {
            Assert.Empty((await SocialFixture.Get(guest, Inbox)).GetProperty("items").EnumerateArray());
        }
    }

    [MySqlFact]
    public async Task ExpiryWorkerAndGmDraftsCannotIssueDailyRewardsOrReviveAnExpiredLetter()
    {
        await using var f = await SocialFixture.Create();
        var clock = new Clock();
        await using var host = WithClock(f, clock);
        using var client = host.CreateClient();
        await using var account = await Register(host, client);
        await Enter(client);
        const string preview = "/api/development/gm/mail/preview";
        using var template = await client.PostAsJsonAsync(preview, new { templateId = "dailyQuest" });
        Assert.Equal(HttpStatusCode.BadRequest, template.StatusCode);
        using var boost = await client.PostAsJsonAsync(preview, new
        {
            title = "test", attachments = new[] { new { kind = "buff", key = "dailyGoldBoost", quantity = 1 } }
        });
        Assert.Equal(HttpStatusCode.BadRequest, boost.StatusCode);

        await using var db = await Open();
        using var expire = new MySqlCommand("UPDATE mail_delivery SET expires_at=UTC_TIMESTAMP(6) WHERE player_id=@p", db);
        expire.Parameters.AddWithValue("@p", account.Id);
        Assert.Equal(1, await expire.ExecuteNonQueryAsync());
        Assert.Empty((await SocialFixture.Get(client, Inbox)).GetProperty("items").EnumerateArray());
        clock.Now = clock.Now.AddDays(1);
        await host.Services.GetRequiredService<MailStore>().ReadSummary(account.Id, default, activeSession: false);
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM daily_quest_mail WHERE player_id=@p", account.Id));
        Assert.Single((await SocialFixture.Get(client, Inbox)).GetProperty("items").EnumerateArray());
    }

    [MySqlFact]
    public async Task OverflowDoesNotConsumeMailOrGrantCurrency()
    {
        await using var f = await SocialFixture.Create();
        await using var host = WithClock(f, new Clock());
        using var client = host.CreateClient();
        await using var account = await Register(host, client);
        await Enter(client);
        var letter = Assert.Single((await SocialFixture.Get(client, Inbox)).GetProperty("items").EnumerateArray());
        var input = new { requestId = SocialFixture.Id(), deliveryId = letter.GetProperty("deliveryId").GetString() };
        await using var db = await Open();
        using var cap = new MySqlCommand("""
            INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance)
            VALUES(@player,@realm,'friendship',1000000000) ON DUPLICATE KEY UPDATE balance=1000000000
            """, db);
        cap.Parameters.AddWithValue("@player", account.Id);
        cap.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        await cap.ExecuteNonQueryAsync();
        var before = await Balances(client);
        using var rejected = await client.PostAsJsonAsync("/api/mail/claim", input);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Equal("resource_overflow", (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(before, await Balances(client));
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM daily_gold_boost WHERE player_id=@p", account.Id));
        Assert.Single((await SocialFixture.Get(client, Inbox)).GetProperty("items").EnumerateArray());
        using var clear = new MySqlCommand("UPDATE inventory_artifact_material SET balance=0 WHERE player_id=@p AND material_id='friendship'", db);
        clear.Parameters.AddWithValue("@p", account.Id);
        Assert.Equal(1, await clear.ExecuteNonQueryAsync());
        await SocialFixture.Post(client, "/api/mail/claim", input);
        Assert.Equal(200, (await Balances(client))["friendship"]);
    }

    [MySqlFact]
    public async Task ConcurrentDailyClaimsCreditBothLettersOnceWithoutStartingABoost()
    {
        await using var f = await SocialFixture.Create();
        var clock = new Clock();
        await using var host = WithClock(f, clock);
        using var client = host.CreateClient();
        await using var account = await Register(host, client);
        await Enter(client);
        clock.Now = clock.Now.AddDays(1);
        var letters = (await SocialFixture.Get(client, Inbox)).GetProperty("items").EnumerateArray();
        var ids = letters.Select(m => m.GetProperty("deliveryId").GetString()).ToArray();
        Assert.Equal(2, ids.Length);
        var input = new { requestId = SocialFixture.Id(), deliveryIds = ids };
        var before = await Balances(client);
        const string claim = "/api/mail/claim-all";
        await Task.WhenAll(SocialFixture.Post(client, claim, input), SocialFixture.Post(client, claim, input));
        var summary = await SocialFixture.Get(client, Summary);
        Assert.Equal(JsonValueKind.Null, summary.GetProperty("dailyGoldBoostUntil").ValueKind);
        var after = await Balances(client);
        Assert.Equal(600000, after["gold"] - before["gold"]);
        Assert.Equal(before["reputation"], after["reputation"]);
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM daily_gold_boost WHERE player_id=@p", account.Id));
    }

    [MySqlFact]
    public async Task NewLetterDoesNotReplaceFrozenRewardsOrExtendAPreviousBoost()
    {
        await using var f = await SocialFixture.Create();
        var clock = new Clock();
        await using var host = WithClock(f, clock);
        using var client = host.CreateClient();
        await using var account = await Register(host, client);
        await Enter(client);
        var before = await Balances(client);

        // Recreate a letter already frozen by the previous daily configuration.
        await using var db = await Open();
        using var read = new MySqlCommand("SELECT frozen FROM mail_delivery WHERE player_id=@p", db);
        read.Parameters.AddWithValue("@p", account.Id);
        var old = JsonSerializer.Deserialize<MailFrozen>((string)(await read.ExecuteScalarAsync())!, MailCatalog.Json)!;
        MailReward[] items = [.. old.Attachments,
            new("material", "reputation", 80, "声誉", "token_clan", []),
            new("buff", "dailyGoldBoost", 1, "每日成就增益", "sp_daily_achieve_1", [])];
        using var write = new MySqlCommand("UPDATE mail_delivery SET frozen=@frozen WHERE player_id=@p", db);
        write.Parameters.AddWithValue("@p", account.Id);
        write.Parameters.AddWithValue("@frozen", JsonSerializer.Serialize(old with
            { Attachments = items, Rewards = MailCatalog.Merge(items) }, MailCatalog.Json));
        Assert.Equal(1, await write.ExecuteNonQueryAsync());

        clock.Now = clock.Now.AddDays(1);
        var inbox = (await SocialFixture.Get(client, Inbox)).GetProperty("items").EnumerateArray().ToArray();
        Assert.Equal(2, inbox.Length);
        async Task<DateTime> Claim(int count)
        {
            var letter = inbox.Single(m => m.GetProperty("attachments").GetArrayLength() == count);
            await SocialFixture.Post(client, "/api/mail/claim",
                new { requestId = SocialFixture.Id(), deliveryId = letter.GetProperty("deliveryId").GetString() });
            return (await SocialFixture.Get(client, Summary)).GetProperty("dailyGoldBoostUntil").GetDateTime();
        }
        var expires = await Claim(items.Length);
        Assert.Equal(expires, await Claim(old.Attachments.Length));
        Assert.Equal(80, (await Balances(client))["reputation"] - before["reputation"]);
    }

    [MySqlFact]
    public async Task FullInboxPreservesDailyRewardWithoutBlockingLoginOrDuplicatingOnRetry()
    {
        await using var f = await SocialFixture.Create();
        var clock = new Clock();
        await using var host = WithClock(f, clock);
        using var client = host.CreateClient();
        await using var account = await Register(host, client);
        var admission = client.DefaultRequestHeaders.Authorization;
        await Enter(client);
        var first = Assert.Single((await SocialFixture.Get(client, Inbox)).GetProperty("items").EnumerateArray());
        string id = first.GetProperty("deliveryId").GetString()!;
        await using var db = await Open();
        using var fill = new MySqlCommand("""
            INSERT INTO mail_delivery(delivery_id,realm_id,player_id,batch_id,delivered_at,expires_at,frozen)
            WITH RECURSIVE copies(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM copies WHERE n<99)
            SELECT REPLACE(UUID(),'-',''),realm_id,player_id,REPLACE(UUID(),'-',''),delivered_at,expires_at,frozen
            FROM mail_delivery JOIN copies WHERE delivery_id=@id
            """, db);
        fill.Parameters.AddWithValue("@id", id);
        Assert.Equal(99, await fill.ExecuteNonQueryAsync());

        clock.Now = clock.Now.AddDays(1);
        client.DefaultRequestHeaders.Authorization = admission;
        await Enter(client);
        Assert.Equal(100, (await SocialFixture.Get(client, Summary)).GetProperty("effectiveCount").GetInt32());
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM daily_quest_mail WHERE player_id=@p AND delivery_id IS NULL", account.Id));
        await SocialFixture.Post(client, "/api/mail/claim", new { requestId = SocialFixture.Id(), deliveryId = id });
        await Task.WhenAll(SocialFixture.Get(client, Summary), SocialFixture.Get(client, Inbox));
        Assert.Equal(2, await f.Count("SELECT COUNT(*) FROM daily_quest_mail WHERE player_id=@p AND delivery_id IS NOT NULL", account.Id));
        Assert.Equal(100, await f.Count("SELECT COUNT(*) FROM mail_delivery WHERE player_id=@p AND outcome='active'", account.Id));
    }

    /// <summary>参数 client 是已认证玩家客户端。返回 Task 包含的余额字典，同时核对背包与召唤钱包。</summary>
    private static async Task<Dictionary<string, int>> Balances(HttpClient client)
    {
        var result = (await SocialFixture.Get(client, "/api/inventory/growth")).GetProperty("items").EnumerateArray()
            .ToDictionary(item => item.GetProperty("itemId").GetString()!, item => item.GetProperty("quantity").GetInt32());
        result["goldTransmitStones"] = (await client.GetFromJsonAsync<JsonElement>("/api/summon"))
            .GetProperty("goldTransmitStones").GetInt32();
        return result;
    }

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = new(2026, 12, 21, 18, 59, 59, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static WebApplicationFactory<Program> WithClock(SocialFixture f, Clock clock) =>
        f.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));

    private static AuthenticationHeaderValue Bearer(JsonElement response) => new("Bearer", response.GetProperty("token").GetString());

    internal static async Task Enter(HttpClient client) =>
        client.DefaultRequestHeaders.Authorization = Bearer(await SocialFixture.Post(client, SelectRealm, Realm));

    private static async Task<MySqlConnection> Open()
    {
        var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        return db;
    }

    internal static async Task<Account> Register(WebApplicationFactory<Program> host, HttpClient client)
    {
        var store = host.Services.GetRequiredService<EntryStore>();
        string name = "daily" + SocialFixture.Id()[..12], email = name + "@example.test";
        var (code, digest) = await store.ReserveCode(email, default);
        await store.EnableCode(email, digest, default);
        var session = await store.Register(name, email, Password, code, default);
        client.DefaultRequestHeaders.Authorization = new("Bearer", session.Token);
        await using var db = await Open();
        using var query = new MySqlCommand("SELECT player_id FROM entry_account WHERE email=@email", db);
        query.Parameters.AddWithValue("@email", email);
        return new Account(name, (string)(await query.ExecuteScalarAsync())!);
    }

    internal sealed record Account(string Name, string Id) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await using var db = await Open();
            using var cleanup = new MySqlCommand("DELETE FROM entry_account WHERE player_id=@p; DELETE FROM arena_player WHERE id=@p;", db);
            cleanup.Parameters.AddWithValue("@p", Id);
            await cleanup.ExecuteNonQueryAsync();
        }
    }
}
