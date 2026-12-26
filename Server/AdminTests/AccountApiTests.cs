using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using MySqlConnector;
using Xunit;

namespace AstralOath.Admin.Tests;

public sealed class AccountApiTests
{
    private const string Url = "http://127.0.0.1:7729";
    private const string Preview = "/api/accounts/preview";
    private const string Execute = "/api/accounts/execute";
    private readonly string secret = Guid.NewGuid().ToString("N");

    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now = DateTimeOffset.UtcNow;

        // 无参数，返回 DateTimeOffset 测试时钟，允许提前模拟预览到期。
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class IsolatedAccountFactAttribute : FactAttribute
    {
        // 无参数构造函数。仅在指定独立测试库及本地命令行环境时运行真实 CLI 回归。
        public IsolatedAccountFactAttribute()
        {
            foreach (string key in new[] {"ASTRAL_ACCOUNT_QA_DB","ASTRAL_ADMIN_SERVER_DLL","ASTRAL_ADMIN_DOTNET"})
                if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(key))) Skip = "Missing " + key;
        }
    }

    // connection 为 string 测试库，clock 为 TimeProvider 预览时钟。返回 WebApplication，仅通过 TestServer 访问。
    private WebApplication App(string connection, TimeProvider clock)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var app = builder.Build();
        AdminSession.Install(app, 7729, secret);
        AdminQueries.Map(app, connection);
        AccountApi.Map(app, connection, clock);
        return app;
    }

    // app 为 WebApplication 内存测试站，返回 Task<HttpClient>，带独立会话和请求防伪头。
    private async Task<HttpClient> Login(WebApplication app)
    {
        var http = app.GetTestClient();
        http.BaseAddress = new Uri(Url);
        http.DefaultRequestHeaders.Add("Origin", Url);
        var login = await http.PostAsJsonAsync("/api/session", new {password = secret});
        login.EnsureSuccessStatusCode();
        http.DefaultRequestHeaders.Add("Cookie",login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var result = await login.Content.ReadFromJsonAsync<JsonElement>();
        http.DefaultRequestHeaders.Add("X-Admin-CSRF",result.GetProperty("csrf").GetString());
        return http;
    }

    // 无参数，返回 Task。未登录、缺防伪头、未知动作或未预览的请求不能接触数据库。
    [Fact]
    public async Task RejectsInvalidOrUnconfirmedWritesWithoutDatabase()
    {
        await using var app = App("", TimeProvider.System);
        await app.StartAsync();
        using var anon = app.GetTestClient();
        anon.BaseAddress = new Uri(Url);
        anon.DefaultRequestHeaders.Add("Origin", Url);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostAsJsonAsync(Execute, new {})).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/players/" + new string('a', 32))).StatusCode);
        using var http = await Login(app);
        string playerId = Guid.NewGuid().ToString("N");
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync(Preview, new {playerId,action="any"})).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await http.PostAsJsonAsync(Preview, new {playerId,action="delete",all=true})).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await http.PostAsJsonAsync(Execute,
            new {playerId,action="delete",token = new string('a',64),confirmUid="1234567890"})).StatusCode);
        http.DefaultRequestHeaders.Remove("X-Admin-CSRF");
        Assert.Equal(HttpStatusCode.Forbidden, (await http.PostAsJsonAsync(Execute, new {})).StatusCode);
    }

    // 无参数，返回 Task。以临时生成的玩家测试预览绑定、时限、重复提交、真实重置及删除。
    [IsolatedAccountFact]
    public async Task ConfirmsOnceForMatchingPlayerActionUidAndAdminSession()
    {
        string connection = Environment.GetEnvironmentVariable("ASTRAL_ACCOUNT_QA_DB")!;
        var options = new MySqlConnectionStringBuilder(connection);
        Assert.Equal("127.0.0.1", options.Server);
        Assert.Equal("astral_account_test", options.Database);
        var clock = new Clock();
        await using var app = App(connection, clock);
        await app.StartAsync();
        using var http = await Login(app);
        using var second = await Login(app);
        string playerId = Guid.NewGuid().ToString("N");
        string name = "test" + playerId[..12], uid = Random.Shared.NextInt64(1000000000, 10000000000).ToString();
        await using var db = new MySqlConnection(connection);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var ct = timeout.Token;
        await db.OpenAsync(ct);
        // sql 是 string 固定测试语句。返回 MySqlCommand，绑定随机玩家信息。
        MySqlCommand Sql(string sql)
        {
            var cmd = new MySqlCommand(sql, db);
            cmd.Parameters.AddWithValue("@id", playerId);
            cmd.Parameters.AddWithValue("@uid", uid);
            cmd.Parameters.AddWithValue("@name", name);
            return cmd;
        }
        using var create = Sql("""
            INSERT INTO arena_player VALUES(@id,RANDOM_BYTES(32),@name,'c1001',UTC_TIMESTAMP(6));
            INSERT INTO player_public_identity VALUES(@id,@uid);
            INSERT INTO entry_account VALUES(@id,@name,CONCAT(@name,'@example.test'),RANDOM_BYTES(16),RANDOM_BYTES(32),
                600000,RANDOM_BYTES(32),UTC_TIMESTAMP(6),NULL,UTC_TIMESTAMP(6));
            """);
        await create.ExecuteNonQueryAsync(ct);
        try
        {
            using var profile = await http.GetAsync("/api/players/" + playerId, ct);
            profile.EnsureSuccessStatusCode();
            Assert.True(profile.Headers.CacheControl?.NoStore);
            var detail = await profile.Content.ReadFromJsonAsync<JsonElement>(ct);
            Assert.Equal(name + "@example.test", detail.GetProperty("registrationEmail").GetString());
            var list = await http.GetStringAsync("/api/list/players?q=" + playerId, ct);
            Assert.DoesNotContain("registrationEmail", list);
            Assert.DoesNotContain("@example.test", list);
            // action 为 string 预览动作。返回 Task<string> 一次性确认令牌。
            async Task<string> Token(string action)
            {
                var response = await http.PostAsJsonAsync(Preview, new {playerId, action}, ct);
                response.EnsureSuccessStatusCode();
                var item = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                Assert.Equal(uid, item.GetProperty("uid").GetString());
                Assert.Equal(name, item.GetProperty("name").GetString());
                Assert.DoesNotContain("@example.test", item.ToString());
                return item.GetProperty("token").GetString()!;
            }
            // token、action、confirmUid 是 string 确认参数，client 是 HttpClient 管理会话。返回 Task<HttpStatusCode>。
            async Task<HttpStatusCode> Send(string token, string action, string confirmUid, HttpClient client)
                => (await client.PostAsJsonAsync(Execute, new {playerId,action,token,confirmUid}, ct)).StatusCode;
            var token = await Token("reset");
            Assert.Equal(HttpStatusCode.Conflict, await Send(token, "reset", uid, second));
            Assert.Equal(HttpStatusCode.Conflict, await Send(token, "delete", uid, http));
            Assert.Equal(HttpStatusCode.Conflict, await Send(await Token("delete"), "delete", "0000000000", http));
            token = await Token("reset");
            clock.Now += TimeSpan.FromMinutes(2);
            Assert.Equal(HttpStatusCode.Conflict, await Send(token, "reset", uid, http));
            token = await Token("reset");
            var attempts = await Task.WhenAll(Send(token,"reset",uid,http), Send(token,"reset",uid,http));
            Assert.Contains(HttpStatusCode.OK, attempts);
            Assert.Contains(HttpStatusCode.Conflict, attempts);
            using var lookup = Sql("SELECT player_id FROM entry_account WHERE user_key=@name");
            string newId = (string)(await lookup.ExecuteScalarAsync(ct))!;
            Assert.NotEqual(playerId, newId);
            playerId = newId;
            var player = await http.GetFromJsonAsync<JsonElement>("/api/players/" + newId, ct);
            Assert.True(player.GetProperty("hasAccount").GetBoolean());
            Assert.Equal(name + "@example.test", player.GetProperty("registrationEmail").GetString());
            Assert.False(player.GetProperty("registered").GetBoolean());
            token = await Token("delete");
            using (var rename = Sql("UPDATE arena_player SET display_name='changed' WHERE id=@id"))
                await rename.ExecuteNonQueryAsync(ct);
            Assert.Equal(HttpStatusCode.Conflict, await Send(token,"delete",uid,http));
            using (var restore = Sql("UPDATE arena_player SET display_name=@name WHERE id=@id"))
                await restore.ExecuteNonQueryAsync(ct);
            Assert.Equal(HttpStatusCode.OK, await Send(await Token("delete"),"delete",uid,http));
            Assert.Null(await lookup.ExecuteScalarAsync(ct));
        }
        finally
        {
            using var find = Sql("SELECT player_id FROM entry_account WHERE user_key=@name");
            if (await find.ExecuteScalarAsync(ct) is string leftover)
            {
                playerId = leftover;
                using var remove = Sql("DELETE FROM entry_account WHERE player_id=@id; DELETE FROM arena_player WHERE id=@id;");
                await remove.ExecuteNonQueryAsync(ct);
            }
        }
    }
}
