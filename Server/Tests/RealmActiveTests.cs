using System.Net;
using System.Net.Http.Json;
using AstralOath.Server.Mail;
using AstralOath.Server.Social;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

[Collection("Daily quest accounts")]
public sealed class RealmActiveTests
{
    // 无参数，返回 Task。验证选服成功即计数，纯密码验证、错误区服、断线、游客均不计，跨日心跳幂等且删号清理。
    [MySqlFact]
    public async Task ConfirmedEntryAndResumedConnectionsCountOnlyOncePerDay()
    {
        await using var fixture = await SocialFixture.Create();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        using var client = fixture.Factory.CreateClient();
        const string count = "SELECT COUNT(*) FROM player_daily_activity WHERE realm_id='undying-memory' AND player_id=@p";
        string id;
        await using (var account = await DailyQuestTests.Register(fixture.Factory,client))
        {
            id = account.Id;
            using var rejected = await client.PostAsJsonAsync("/api/entry/select-realm",new { realmId="unknown", appVersion="0.1.27" },ct);
            Assert.Equal(HttpStatusCode.BadRequest,rejected.StatusCode);
            Assert.Equal(0,await fixture.Count(count,id));
            await DailyQuestTests.Enter(client);
            Assert.Equal(1,await fixture.Count(count,id));
            foreach (string path in new[] { "/api/mail/events","/api/chat/channels/9101/events" })
            {
                // 同一个仍有效的游戏令牌跨日重连。不再选服，旧自然日记录应保留，当天产生一条新记录。
                await MoveActivityToYesterday(id,ct);
                using var first = await client.GetAsync(path,HttpCompletionOption.ResponseHeadersRead,ct);
                first.EnsureSuccessStatusCode();
                using var second = await client.GetAsync(path,HttpCompletionOption.ResponseHeadersRead,ct);
                second.EnsureSuccessStatusCode();
                for (int retry = 0; retry < 60 && await fixture.Count(count,id) < 2; retry++)
                    await Task.Delay(40,ct);
                Assert.Equal(2,await fixture.Count(count,id));
                Assert.Equal(1,await fixture.Count(count+" AND active_day=DATE(UTC_TIMESTAMP(6)+INTERVAL 8 HOUR)",id));
            }
        }
        Assert.Equal(0,await fixture.Count(count,id));
        var (guest,guestId) = await fixture.Guest();
        using (guest)
        {
            using var stream = await guest.GetAsync("/api/chat/channels/9101/events",HttpCompletionOption.ResponseHeadersRead,ct);
            stream.EnsureSuccessStatusCode();
            for (int retry = 0; retry < 50 && await fixture.Count("SELECT COUNT(*) FROM player_presence WHERE player_id=@p",guestId) == 0; retry++)
                await Task.Delay(40,ct);
            Assert.Equal(0,await fixture.Count(count,guestId));
        }
    }

    // 无参数，返回 Task。离线发奖、断线收尾与过期令牌都不能使旧账号出现在当天的活跃列表。
    [MySqlFact]
    public async Task OfflineMaintenanceAndExpiredClientsNeverCount()
    {
        await using var fixture = await SocialFixture.Create();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        using var client = fixture.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(fixture.Factory,client);
        await DailyQuestTests.Enter(client);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync(ct);
        using var reset = new MySqlCommand("DELETE FROM player_daily_activity WHERE player_id=@p;",db);
        reset.Parameters.AddWithValue("@p",account.Id);
        Assert.Equal(1,await reset.ExecuteNonQueryAsync(ct));
        await fixture.Factory.Services.GetRequiredService<MailStore>().ReadSummary(account.Id,ct,activeSession: false);
        await fixture.Factory.Services.GetRequiredService<PlayerPresence>().Record(account.Id,connected: false);
        const string count = "SELECT COUNT(*) FROM player_daily_activity WHERE player_id=@p";
        Assert.Equal(0,await fixture.Count(count,account.Id));
        using var expire = new MySqlCommand("UPDATE entry_account SET arena_expires_at=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE player_id=@p",db);
        expire.Parameters.AddWithValue("@p",account.Id);
        Assert.Equal(1,await expire.ExecuteNonQueryAsync(ct));
        foreach (string path in new[] { "/api/mail/events","/api/chat/channels/9101/events","/api/mail/summary" })
        {
            using var rejected = await client.GetAsync(path,HttpCompletionOption.ResponseHeadersRead,ct);
            Assert.Equal(HttpStatusCode.Unauthorized,rejected.StatusCode);
        }
        Assert.Equal(0,await fixture.Count(count,account.Id));
    }

    // 无参数，返回 Task。模拟两条流都失败后，客户端只用旧游戏令牌刷新邮箱摘要，按数据库日期补点。
    [MySqlFact]
    public async Task SummaryFallbackCrossesMidnightWithoutEitherStream()
    {
        await using var fixture = await SocialFixture.Create();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        using var client = fixture.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(fixture.Factory,client);
        await DailyQuestTests.Enter(client);
        await MoveActivityToYesterday(account.Id,ct);
        foreach (var response in await Task.WhenAll(client.GetAsync("/api/mail/summary",ct),client.GetAsync("/api/mail/summary",ct)))
            using (response) response.EnsureSuccessStatusCode();
        Assert.Equal(2,await fixture.Count("SELECT COUNT(*) FROM player_daily_activity WHERE player_id=@p",account.Id));
    }

    // 无参数，返回 Task。保持同一邮件订阅，期间持续到达新事件，心跳仍须按数据库日界登记，不依赖主机日期缓存。
    [MySqlFact]
    public async Task ActiveStreamRechecksDatabaseDayEvenWithIncomingMessages()
    {
        await using var fixture = await SocialFixture.Create();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        var ct = timeout.Token;
        using var client = fixture.Factory.CreateClient();
        await using var account = await DailyQuestTests.Register(fixture.Factory,client);
        await DailyQuestTests.Enter(client);
        using var stream = await client.GetAsync("/api/mail/events",HttpCompletionOption.ResponseHeadersRead,ct);
        stream.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(ct));
        Assert.Contains("\"sync\"",await reader.ReadLineAsync(ct));
        var hub = fixture.Factory.Services.GetRequiredService<MailEventHub>();
        long version = 1_000_000;
        hub.Publish(account.Id,++version);
        Assert.Contains("\"mail\"",await reader.ReadLineAsync(ct));
        await MoveActivityToYesterday(account.Id,ct);
        bool heartbeat = false;
        for (int index = 0; index < 4 && !heartbeat; index++)
        {
            await Task.Delay(5000,ct);
            hub.Publish(account.Id,++version);
            heartbeat = (await reader.ReadLineAsync(ct))?.Contains("\"heartbeat\"") == true;
        }
        Assert.True(heartbeat);
        Assert.Equal(2,await fixture.Count("SELECT COUNT(*) FROM player_daily_activity WHERE player_id=@p",account.Id));
    }

    // string player 为测试账号，CancellationToken ct 控制取消。返回 Task，仅移动隔离库中该账号的活跃行，保留原令牌。
    private static async Task MoveActivityToYesterday(string player, CancellationToken ct)
    {
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync(ct);
        using var shift = new MySqlCommand("""
            DELETE FROM player_daily_activity WHERE player_id=@p AND active_day<DATE(UTC_TIMESTAMP(6)+INTERVAL 8 HOUR);
            UPDATE player_daily_activity SET active_day=DATE(UTC_TIMESTAMP(6)+INTERVAL 8 HOUR)-INTERVAL 1 DAY WHERE player_id=@p;
            """,db);
        shift.Parameters.AddWithValue("@p",player);
        await shift.ExecuteNonQueryAsync(ct);
    }
}
