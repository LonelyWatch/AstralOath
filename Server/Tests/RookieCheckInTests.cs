using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Entry;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

public sealed class RookieCheckInTests
{
    private const string Page = "/api/attendance/rookie";
    private static string Day(JsonElement page) => page.GetProperty("serviceDay").GetString()!;
    private static Task<JsonElement> Visit(HttpClient client, JsonElement page) =>
        SocialFixture.Post(client, Page + "/claim", new { serviceDay = Day(page) });

    // 无参数，返回 Task，核验 14 天主奖励与连续奖励，含断签补领、合并邮件和实际到账数量。
    [MySqlFact]
    public async Task EarnsOneLetterPerLoginAndCatchesUpAtRankWithoutDoubleGrants()
    {
        await using var fixture = await SocialFixture.Create();
        var clock = new TestClock { Now = new DateTimeOffset(2026, 12, 5, 18, 59, 59, TimeSpan.Zero) };
        await using var factory = fixture.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        var (guest, player) = await fixture.Guest();
        using var session = guest;
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Page)).StatusCode);
        client.DefaultRequestHeaders.Authorization = session.DefaultRequestHeaders.Authorization;
        var initial = await SocialFixture.Get(client, Page);
        Assert.Equal("2026-12-04", Day(initial));
        AssertPage(initial, 0, 0, true, 0);
        var rewards = initial.GetProperty("rewards").EnumerateArray().ToArray();
        Assert.Equal(new[] { 1, 4, 8, 12, 16, 20, 24, 24, 24, 24, 24, 24, 24, 24 },
            rewards.Select(r => r.GetProperty("requiredRank").GetInt32()));
        Assert.Equal(new[] { "ma_m8021", "bookmarks", "ma_moragora1", "ma_est4e", "gold", "ma_gradejump_1",
            "rookie_hero_choice", "ma_m8031", "ma_moragora1", "bookmarks", "ma_est4e", "skystones", "ma_awakenjump_1",
            "rookie_artifact_choice" }, rewards.Select(r => r.GetProperty("itemId").GetString()));
        Assert.Equal(new[] { 40, 120, 80, 48, 1200000, 4, 2, 16, 80, 120, 48, 500, 4, 2 }, rewards.Select(r => r.GetProperty("quantity").GetInt32()));
        Assert.Equal(new[] { 4, 80 }, initial.GetProperty("streakRewards").EnumerateArray()
            .Select(r => r.GetProperty("quantity").GetInt32()));
        var first = await Task.WhenAll(Visit(client, initial), Visit(client, initial), Visit(client, initial));
        Assert.All(first, p => AssertPage(p, 1, 1, false, 1));
        Assert.Equal(rewards[0].GetProperty("owned").GetInt32(), first[0].GetProperty("rewards")[0].GetProperty("owned").GetInt32());
        var firstMail = Assert.Single((await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items").EnumerateArray());
        var take = new { requestId = SocialFixture.Id(), deliveryId = firstMail.GetProperty("deliveryId").GetString() };
        await SocialFixture.Post(client, "/api/mail/claim", take);
        await SocialFixture.Post(client, "/api/mail/claim", take);
        var received = await SocialFixture.Get(client, Page);
        Assert.Equal(40, received.GetProperty("rewards")[0].GetProperty("owned").GetInt32() - rewards[0].GetProperty("owned").GetInt32());
        var (other, _) = await fixture.Guest();
        using var otherPlayer = other;
        AssertPage(await SocialFixture.Get(otherPlayer, Page), 0, 0, true, 0);
        Assert.True((await SocialFixture.Get(client, "/api/attendance/merurin")).GetProperty("canClaim").GetBoolean());

        clock.Now = clock.Now.AddSeconds(1);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Page + "/claim", new { serviceDay = Day(initial) })).StatusCode);
        var next = await SocialFixture.Get(client, Page);
        AssertPage(await Visit(client, next), 2, 1, false, 2);
        Assert.Empty((await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items").EnumerateArray());
        await SetRank(player, 4);
        var eligible = await SocialFixture.Get(client, Page);
        AssertPage(eligible, 2, 1, true, 2);
        var late = await Task.WhenAll(Visit(client, eligible), Visit(client, eligible));
        Assert.All(late, p => AssertPage(p, 2, 2, false, 2));
        var letter = Assert.Single((await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items").EnumerateArray());
        var amounts = letter.GetProperty("rewards").EnumerateArray().ToDictionary(
            r => r.GetProperty("key").GetString()!, r => r.GetProperty("quantity").GetInt32());
        Assert.Equal(120, amounts["bookmarks"]);
        Assert.Equal(80, amounts["epicBookmarks"]);
        Assert.Equal(4, amounts["leif"]);
        clock.Now = clock.Now.AddDays(3);
        for (int i = 3; i <= 14; i++)
        {
            AssertPage(await Visit(client, await SocialFixture.Get(client, Page)), i, 2, false, i - 2);
            clock.Now = clock.Now.AddDays(1);
        }
        AssertPage(await SocialFixture.Get(client, Page), 14, 2, false, 12);
        await SetRank(player, 24);
        var ready = await SocialFixture.Get(client, Page);
        AssertPage(ready, 14, 2, true, 12);
        AssertPage(await Visit(client, ready), 14, 14, false, 12);
        clock.Now = clock.Now.AddDays(1);
        AssertPage(await Visit(client, await SocialFixture.Get(client, Page)), 14, 14, false, 12);
        var mailbox = (await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items");
        Assert.Equal(2, mailbox.GetArrayLength());
        var catchUp = Assert.Single(mailbox.EnumerateArray(), x =>
            x.GetProperty("deliveryId").GetString() != letter.GetProperty("deliveryId").GetString());
        AssertAttachments(catchUp, "rookie_hero_choice", "rookie_artifact_choice", "ma_moragora1",
            "ma_est4e", "gold", "ma_gradejump_1", "ma_m8031", "bookmarks", "skystones", "ma_awakenjump_1",
            "leif", "epicBookmarks");
        await SocialFixture.Post(client, "/api/mail/claim-all", new { requestId = SocialFixture.Id(),
            deliveryIds = mailbox.EnumerateArray().Select(x => x.GetProperty("deliveryId").GetString()).ToArray() });
        Assert.Equal(960, await fixture.Count("SELECT SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND currency='epic_bookmarks' AND operation_id LIKE 'mail-%'", player));
        Assert.Equal(240, await fixture.Count("SELECT SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND currency='bookmarks' AND operation_id LIKE 'mail-%'", player));
        Assert.Equal(96, await fixture.Count("SELECT balance FROM inventory_artifact_material WHERE player_id=@p AND material_id='ma_est4e'", player));
        Assert.Equal(500, await fixture.Count("SELECT SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND currency='skystones' AND operation_id LIKE 'mail-%'", player));
        Assert.Equal(160, await fixture.Count("SELECT SUM(delta) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='ma_moragora1' AND delta=160", player));
        Assert.Equal(1200000, await fixture.Count("SELECT SUM(delta) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='gold' AND delta=1200000", player));
        var bag = (await SocialFixture.Get(client, "/api/inventory/growth")).GetProperty("items").EnumerateArray().ToArray();
        foreach (string id in new[] { "rookie_hero_choice", "rookie_artifact_choice" })
        {
            var box = Assert.Single(bag, x => x.GetProperty("itemId").GetString() == id);
            Assert.Equal(2, box.GetProperty("quantity").GetInt32());
            Assert.Equal("choice", box.GetProperty("action").GetString());
            Assert.Equal("sp_promotion_5starbox", box.GetProperty("icon").GetString());
        }
        Assert.Equal(14, await fixture.Count("SELECT COUNT(*) FROM rookie_attendance_login WHERE player_id=@p AND delivery_id IS NOT NULL", player));
        Assert.Equal(3, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='attendance.rookie.send'", player));

        var wallet = await client.GetFromJsonAsync<JsonElement>("/api/summon");
        var covenant = wallet.GetProperty("banners").EnumerateArray().Single(b => b.GetProperty("id").GetString() == "covenant");
        Assert.True(covenant.GetProperty("allowsEpicBookmarks").GetBoolean());
        // Covenant single draws must use the daily allowance before spending either bookmark balance.
        for (int remaining = wallet.GetProperty("freeRemaining").GetInt32(); remaining > 0; remaining--)
        {
            var free = await SocialFixture.Post(client, "/api/summon/draw", new
            {
                requestId = SocialFixture.Id(), bannerId = "covenant", revision = covenant.GetProperty("revision").GetString(),
                count = 1, payment = "free"
            });
            Assert.Equal(remaining - 1, free.GetProperty("freeRemaining").GetInt32());
            Assert.Equal(wallet.GetProperty("epicBookmarks").GetInt32(), free.GetProperty("epicBookmarks").GetInt32());
            Assert.Equal(wallet.GetProperty("bookmarks").GetInt32(), free.GetProperty("bookmarks").GetInt32());
        }
        using var draw = await client.PostAsJsonAsync("/api/summon/draw", new
        {
            requestId = SocialFixture.Id(), bannerId = "covenant", revision = covenant.GetProperty("revision").GetString(),
            count = 1, payment = "epic_bookmarks"
        });
        Assert.Equal(HttpStatusCode.OK, draw.StatusCode);
        var receipt = await draw.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(wallet.GetProperty("epicBookmarks").GetInt32() - 5, receipt.GetProperty("epicBookmarks").GetInt32());
        Assert.Equal(wallet.GetProperty("bookmarks").GetInt32(), receipt.GetProperty("bookmarks").GetInt32());
    }

    [MySqlFact]
    public async Task EachDailyMailShowsTheMainRewardBeforeEitherStreakBonus()
    {
        await using var fixture = await SocialFixture.Create();
        var clock = new TestClock { Now = new DateTimeOffset(2026, 12, 5, 8, 0, 0, TimeSpan.Zero) };
        await using var factory = fixture.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        var (guest, player) = await fixture.Guest();
        using var session = guest;
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = session.DefaultRequestHeaders.Authorization;
        await SetRank(player, 24);
        var seen = new HashSet<string>();
        for (int day = 1; day <= 14; day++)
        {
            var calendar = await Visit(client, await SocialFixture.Get(client, Page));
            string main = calendar.GetProperty("rewards")[day - 1].GetProperty("itemId").GetString()!;
            var inbox = (await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items");
            var letter = Assert.Single(inbox.EnumerateArray(), item =>
                !seen.Contains(item.GetProperty("deliveryId").GetString()!));
            seen.Add(letter.GetProperty("deliveryId").GetString()!);
            if (day == 1) AssertAttachments(letter, main);
            else AssertAttachments(letter, main, "leif", "epicBookmarks");
            clock.Now = clock.Now.AddDays(1);
        }
    }

    private static void AssertAttachments(JsonElement letter, params string[] keys)
    {
        var attachments = letter.GetProperty("attachments").EnumerateArray().ToArray();
        Assert.Equal(keys, attachments.Select(item => item.GetProperty("key").GetString()));
        var totals = letter.GetProperty("rewards").EnumerateArray().ToDictionary(
            item => item.GetProperty("key").GetString()!, item => item.GetProperty("quantity").GetInt32());
        Assert.Equal(attachments.Length, totals.Count);
        var lines = letter.GetProperty("body").GetString()!.Split('\n');
        Assert.Equal(attachments.Length + 1, lines.Length);
        for (int i = 0; i < attachments.Length; i++)
        {
            var name = attachments[i].GetProperty("name").GetString();
            Assert.Equal(totals[keys[i]], attachments[i].GetProperty("quantity").GetInt32());
            Assert.Equal($"{name} ×{totals[keys[i]]}", lines[i + 1]);
        }
    }

    [MySqlFact]
    public async Task MailboxFullKeepsTheLoginAndAllowsResendAfterClearingSpace()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        var initial = await SocialFixture.Get(client, Page);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var fill = new MySqlCommand("""
            INSERT INTO mail_delivery(delivery_id,realm_id,player_id,batch_id,delivered_at,expires_at,frozen)
            WITH RECURSIVE sequence_numbers(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM sequence_numbers WHERE n<100)
            SELECT REPLACE(UUID(),'-',''),@realm,@player,REPLACE(UUID(),'-',''),UTC_TIMESTAMP(6),
                   UTC_TIMESTAMP(6)+INTERVAL 1 DAY,JSON_OBJECT('templateId','test')
            FROM sequence_numbers
            """, db);
        fill.Parameters.AddWithValue("@player", player);
        fill.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        Assert.Equal(100, await fill.ExecuteNonQueryAsync());
        using var rejected = await client.PostAsJsonAsync(Page + "/claim", new { serviceDay = Day(initial) });
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        Assert.Equal("mailbox_full", (await rejected.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        AssertPage(await SocialFixture.Get(client, Page), 1, 0, true, 1);
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM mail_batch_target WHERE player_id=@p", player));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='attendance.rookie.send'", player));
        using var free = new MySqlCommand("DELETE FROM mail_delivery WHERE player_id=@player LIMIT 1", db);
        free.Parameters.AddWithValue("@player", player);
        Assert.Equal(1, await free.ExecuteNonQueryAsync());
        AssertPage(await Visit(client, initial), 1, 1, false, 1);
        AssertPage(await Visit(client, initial), 1, 1, false, 1);
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='attendance.rookie.login'", player));
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM mail_batch_target WHERE player_id=@p AND outcome='delivered'", player));
    }

    // 无参数，返回 Task，临时调整第一日配置并恢复原值，确认已经寄出的附件与日历不被重写。
    [MySqlFact]
    public async Task MissingRowBlocksWritesAndLiveReconfigurationPreservesWhatWasSent()
    {
        await using var fixture = await SocialFixture.Create();
        var (guest, player) = await fixture.Guest();
        using var client = guest;
        var initial = await SocialFixture.Get(client, Page);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        try
        {
            using var remove = new MySqlCommand("DELETE FROM rookie_attendance_reward_config WHERE day_index=1", db);
            Assert.Equal(1, await remove.ExecuteNonQueryAsync());
            using var broken = await client.GetAsync(Page);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, broken.StatusCode);
            using var visit = await client.PostAsJsonAsync(Page + "/claim", new { serviceDay = Day(initial) });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, visit.StatusCode);
            Assert.Equal("attendance_config_invalid", (await visit.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
            Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM rookie_attendance_login WHERE player_id=@p", player));
            using var replace = new MySqlCommand("""
                INSERT INTO rookie_attendance_reward_config(day_index,slot_index,item_id,quantity,required_rank)
                VALUES(1,1,'bookmarks',12345678,1)
                """, db);
            Assert.Equal(1, await replace.ExecuteNonQueryAsync());
            var configured = (await SocialFixture.Get(client, Page)).GetProperty("rewards")[0];
            Assert.Equal("bookmarks", configured.GetProperty("itemId").GetString());
            Assert.Equal(12_345_678, configured.GetProperty("quantity").GetInt32());
            AssertPage(await Visit(client, initial), 1, 1, false, 1);
        }
        finally
        {
            using var restore = new MySqlCommand("""
                INSERT INTO rookie_attendance_reward_config(day_index,slot_index,item_id,quantity,required_rank)
                VALUES(1,1,'ma_m8021',40,1) ON DUPLICATE KEY UPDATE item_id='ma_m8021',quantity=40
                """, db);
            await restore.ExecuteNonQueryAsync();
        }
        var sent = (await SocialFixture.Get(client, Page)).GetProperty("rewards")[0];
        Assert.Equal("bookmarks", sent.GetProperty("itemId").GetString());
        Assert.Equal(12_345_678, sent.GetProperty("quantity").GetInt32());
        var letter = Assert.Single((await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items").EnumerateArray());
        var reward = Assert.Single(letter.GetProperty("rewards").EnumerateArray());
        Assert.Equal("bookmarks", reward.GetProperty("key").GetString());
        Assert.Equal(12_345_678, reward.GetProperty("quantity").GetInt32());
        await SocialFixture.Post(client, "/api/mail/claim", new
        {
            requestId = SocialFixture.Id(), deliveryId = letter.GetProperty("deliveryId").GetString()
        });
        Assert.Equal(12_345_678, await fixture.Count("SELECT SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND currency='bookmarks' AND operation_id LIKE 'mail-%'", player));
    }

    // 无参数，返回 Task。连续签到补发在合并后校验数值，越界整批回滚，更正配置后按真实数量入账。
    [MySqlFact]
    public async Task CatchUpRejectsOverflowAndRetriesConfiguredGoldWithoutPerLetterCap()
    {
        await using var fixture = await SocialFixture.Create();
        var clock = new TestClock { Now = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero) };
        await using var factory = fixture.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        var (guest, player) = await fixture.Guest();
        using var session = guest;
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = session.DefaultRequestHeaders.Authorization;
        for (int i = 0; i < 5; i++)
        {
            await Visit(client, await SocialFixture.Get(client, Page));
            clock.Now = clock.Now.AddDays(1);
        }
        await SetRank(player, 16);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync(ct);
        using var set = new MySqlCommand("""
            UPDATE rookie_attendance_reward_config SET item_id=@key,quantity=@quantity WHERE day_index=0 AND slot_index=1
            """, db);
        set.Parameters.AddWithValue("@key", "gold");
        var amount = set.Parameters.AddWithValue("@quantity", 600_000_000);
        try
        {
            var page = await SocialFixture.Get(client, Page);
            foreach (int invalid in new[] { 600_000_000, 250_000_000 })
            {
                amount.Value = invalid;
                await set.ExecuteNonQueryAsync(ct);
                using var bad = await client.PostAsJsonAsync(Page + "/claim", new { serviceDay = Day(page) }, ct);
                Assert.Equal(HttpStatusCode.ServiceUnavailable, bad.StatusCode);
                Assert.Equal("attendance_config_invalid", (await bad.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());
                Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM rookie_attendance_login WHERE player_id=@p AND delivery_id IS NOT NULL", player));
            }
            amount.Value = 3_000_000;
            await set.ExecuteNonQueryAsync(ct);
            AssertPage(await Visit(client, page), 6, 5, false, 6);
            var letters = (await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(2, letters.Length);
            var gold = Assert.Single(letters.SelectMany(x => x.GetProperty("rewards").EnumerateArray()), x => x.GetProperty("key").GetString() == "gold");
            Assert.Equal(13_200_000, gold.GetProperty("quantity").GetInt32());
            await SocialFixture.Post(client, "/api/mail/claim-all", new
            {
                requestId = SocialFixture.Id(), deliveryIds = letters.Select(x => x.GetProperty("deliveryId").GetString()).ToArray()
            });
            Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='gold' AND delta=13200000", player));
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            set.Parameters["@key"].Value = "leif";
            amount.Value = 4;
            await set.ExecuteNonQueryAsync(cleanup.Token);
        }
    }

    private static async Task SetRank(string player, int rank)
    {
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var change = new MySqlCommand("""
            INSERT INTO player_rank_progress(player_id,realm_id,experience)
            VALUES(@player,@realm,(SELECT experience FROM player_rank_level_config WHERE `rank`=@rank))
            ON DUPLICATE KEY UPDATE experience=(SELECT experience FROM player_rank_level_config WHERE `rank`=@rank)
            """, db);
        change.Parameters.AddWithValue("@player", player);
        change.Parameters.AddWithValue("@realm", EntryEndpoints.RealmId);
        change.Parameters.AddWithValue("@rank", rank);
        await change.ExecuteNonQueryAsync();
    }

    private static void AssertPage(JsonElement page, int logins, int sent, bool canClaim, int streak)
    {
        Assert.Equal(logins, page.GetProperty("loginDays").GetInt32());
        Assert.Equal(sent, page.GetProperty("claimedDays").GetInt32());
        Assert.Equal(canClaim, page.GetProperty("canClaim").GetBoolean());
        Assert.Equal(sent == 14, page.GetProperty("completed").GetBoolean());
        Assert.Equal(streak, page.GetProperty("consecutiveDays").GetInt32());
        Assert.Equal(sent, page.GetProperty("rewards").EnumerateArray().Count(x => x.GetProperty("claimed").GetBoolean()));
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
