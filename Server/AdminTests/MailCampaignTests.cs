using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace AstralOath.Admin.Tests;

public sealed class MailCampaignTests
{
    // 检查活动查询和写入沿用管理会话、来源及防伪校验，不允许从 URL 传入可执行命令。无参数，返回 Task，验证后停止测试主机。
    [Fact]
    public async Task CampaignRoutesRequireTheLocalSessionAndCsrf()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = timeout.Token;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        string secret = Guid.NewGuid().ToString("N");
        AdminSession.Install(app, 7729, secret);
        MailCampaignApi.Map(app, "not-a-database");
        await app.StartAsync(ct);
        using var http = app.GetTestClient();
        http.BaseAddress = new Uri("http://127.0.0.1:7729");
        const string route = "/api/mail/campaigns";
        using var denied = await http.GetAsync(route, ct);
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        http.DefaultRequestHeaders.Add("Origin", "http://127.0.0.1:7729");
        using var login = await http.PostAsJsonAsync("/api/session", new { password = secret }, ct);
        login.EnsureSuccessStatusCode();
        http.DefaultRequestHeaders.Add("Cookie", login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        foreach (var path in new[] { "/save", "/toggle", "/preview" })
        {
            using var response = await http.PostAsJsonAsync(route + path, new { }, ct);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
        string? csrf = (await login.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("csrf").GetString();
        http.DefaultRequestHeaders.Add("X-Admin-CSRF", csrf);
        using var invalid = await http.GetAsync(route + "/unknown-command", ct);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var body = await http.PostAsJsonAsync(route + "/save", new[] { "not an object" }, ct);
        Assert.Equal(HttpStatusCode.BadRequest, body.StatusCode);
        await app.StopAsync(ct);
    }
}
