using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Entry;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;
using static SocialFixture;

public sealed class PresenceTests
{
    private const string Events = "/api/chat/channels/9101/events";

    // 无参数，返回 Task。实测同一账号切换设备时，在线通知与断线重连的明确原因一致。
    [MySqlFact]
    public async Task OnlyCommittedReplacementNotifiesOldConnectionAndReconnect()
    {
        await using var f = await Create();
        var store = f.Factory.Services.GetRequiredService<EntryStore>();
        string name = "online" + Id()[..10], email = name + "@example.test";
        string secret = Id();
        var (code, digest) = await store.ReserveCode(email, default);
        await store.EnableCode(email, digest, default);
        var registered = await store.Register(name, email, secret, code, default);
        using var device = f.Factory.CreateClient();
        using var other = f.Factory.CreateClient();

        async Task<string> Enter(HttpClient client, string entryToken)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", entryToken);
            var session = await Post(client, "/api/entry/select-realm", new { realmId = "undying-memory", appVersion = "0.4.1" });
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
            return session.GetProperty("player").GetProperty("id").GetString()!;
        }

        string id = await Enter(device, registered.Token);
        f.Track(id);
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            using var stream = await device.GetAsync(Events, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            using var reader = new StreamReader(await stream.Content.ReadAsStreamAsync(deadline.Token));
            Assert.Equal("{\"kind\":\"sync\"}", await reader.ReadLineAsync(deadline.Token));
            var second = await store.Login(name, false, secret, default);
            await Get(device, "/api/profile/me");
            Assert.Equal(id, await Enter(other, second.Token));
            await Get(other, "/api/profile/me");
            using var retry = await device.GetAsync(Events, deadline.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, retry.StatusCode);
            var error = await retry.Content.ReadFromJsonAsync<JsonElement>(deadline.Token);
            Assert.Equal("session_replaced", error.GetProperty("code").GetString());
            Assert.Equal("{\"kind\":\"session_replaced\"}", await reader.ReadLineAsync(deadline.Token));
            Assert.Null(await reader.ReadLineAsync(deadline.Token));
            await Execute(id, "UPDATE entry_replaced_session SET expires_at=UTC_TIMESTAMP(6)-INTERVAL 1 SECOND WHERE player_id=@p");
            using var expired = await device.GetAsync(Events, deadline.Token);
            Assert.Equal("unauthorized", (await expired.Content.ReadFromJsonAsync<JsonElement>(deadline.Token)).GetProperty("code").GetString());
            using var fresh = await other.GetAsync(Events, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
            using var invalid = f.Factory.CreateClient();
            invalid.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Id() + Id());
            using var denied = await invalid.GetAsync(Events, deadline.Token);
            Assert.Equal("unauthorized", (await denied.Content.ReadFromJsonAsync<JsonElement>(deadline.Token)).GetProperty("code").GetString());
        }
        finally
        {
            await Execute(id, "DELETE FROM entry_account WHERE player_id=@p");
        }
    }

    // 无参数，返回 Task。四小时前登录的在线角色只在最后的订阅断开后显示刚刚离线。
    [MySqlFact]
    public async Task FriendsAndProfileUseLastDisconnectAfterManyHoursOnline()
    {
        await using var f = await Create();
        string name = Name();
        var (a, _) = await f.Guest();
        var (b, id) = await f.Guest(name);
        using var observer = a;
        using var target = b;
        await Execute(id, """
            INSERT INTO player_realm_membership VALUES ('undying-memory',@p,UTC_TIMESTAMP(6)-INTERVAL 5 HOUR,
                UTC_TIMESTAMP(6)-INTERVAL 4 HOUR,TRUE);
            """);
        async Task<JsonElement> Profile() => await Get(observer, "/api/profile/players/" + id);
        Assert.InRange((await Profile()).GetProperty("lastActiveSeconds").GetInt64(), 14400, 14460);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        using var one = await target.GetAsync(Events, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        using var two = await target.GetAsync(Events, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        Assert.True((await Profile()).GetProperty("online").GetBoolean());
        one.Dispose();
        Assert.True((await Profile()).GetProperty("online").GetBoolean());
        // 模拟连接长时间存活。最后断开的记录必须覆盖此前登录时和心跳时保存的旧值。
        await Execute(id, "UPDATE player_presence SET last_seen_at=UTC_TIMESTAMP(6)-INTERVAL 2 HOUR WHERE player_id=@p");
        two.Dispose();
        JsonElement profile;
        int attempts = 0;
        do
        {
            await Task.Delay(35, deadline.Token);
            profile = await Profile();
        } while (profile.GetProperty("online").GetBoolean() ||
            (profile.GetProperty("lastActiveSeconds").GetInt64() > 60 && ++attempts < 25));
        Assert.InRange(profile.GetProperty("lastActiveSeconds").GetInt64(), 0, 60);
        var result = await Post(observer, "/api/friends/search", new { mode = "nickname", query = name });
        var row = Assert.Single(result.GetProperty("players").EnumerateArray());
        Assert.False(row.GetProperty("online").GetBoolean());
        Assert.InRange(row.GetProperty("lastActiveSeconds").GetInt64(), 0, 60);
        Assert.InRange(await f.Count("SELECT TIMESTAMPDIFF(SECOND,last_entered_at,UTC_TIMESTAMP(6)) FROM player_realm_membership WHERE player_id=@p", id), 14400, 14460);
    }

    // player 为 string 测试账号，sql 为 string 参数化语句。返回 Task，隔离准备和释放。
    private static async Task Execute(string player, string sql)
    {
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var query = new MySqlCommand(sql, db);
        query.Parameters.AddWithValue("@p", player);
        await query.ExecuteNonQueryAsync();
    }
}
