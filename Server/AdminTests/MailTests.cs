using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace AstralOath.Admin.Tests;

public sealed class MailTests
{
    private sealed class MailDirectoryFactAttribute : FactAttribute
    {
        public MailDirectoryFactAttribute()
        {
            foreach (var key in new[] { "ASTRAL_MAIL_QA_DB", "ASTRAL_ADMIN_SERVER_DLL", "ASTRAL_ADMIN_DOTNET" })
                if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(key)))
                    Skip = "Requires a populated isolated mail database and the game CLI.";
        }
    }

    /// <summary>无参数，返回 Task。用内存 HTTP 服务和真实 Host 子进程核对目录字段及预览拦截。</summary>
    [MailDirectoryFact]
    public async Task OperatorDirectoryComesFromTheTargetServer()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        AdminMail.Map(app, Environment.GetEnvironmentVariable("ASTRAL_MAIL_QA_DB")!);
        await app.StartAsync(timeout.Token);
        using var client = app.GetTestClient();
        var catalog = await client.GetFromJsonAsync<AdminMail.DirectoryData>("/api/mail/catalog", AdminMail.Strict, timeout.Token);
        Assert.Contains(catalog!.Resources, entry => entry.Kind == "material" && entry.Key == "ma_m8011");
        Assert.Contains(catalog.Resources, entry => entry.Kind == "currency" && entry.Key == "conquest");
        Assert.Contains(catalog.Resources, entry => entry.Kind == "artifact" && entry.MaxQuantity == 10);
        var overLimit = JsonSerializer.Deserialize<JsonElement>(Valid.Replace("material", "hero").Replace("gold", "c1112"));
        using var reply = await client.PostAsJsonAsync("/api/mail/preview", overLimit, timeout.Token);
        Assert.Equal(HttpStatusCode.BadRequest, reply.StatusCode);
        await app.StopAsync(timeout.Token);
    }

    [Fact]
    public void CustomEquipmentRequiresAnExplicitCatalogAndACompleteStrictSpecification()
    {
        const string spec = """
        {"slot":"weapon","setId":"speed","itemLevel":85,"enhanceLevel":0,"grade":"epic","mainKind":"attack",
        "name":"试炼长剑","description":"试炼奖励","icon":"icon_eq_weapon_complete003",
        "substats":[{"kind":"speed","value":3,"enhancementCount":0},{"kind":"health","value":180,"enhancementCount":0},
        {"kind":"attack_percent","value":600,"enhancementCount":0},{"kind":"crit_rate","value":400,"enhancementCount":0}]}
        """;
        string custom = Valid.Replace("\"kind\":\"material\",\"key\":\"gold\",\"quantity\":100",
            "\"kind\":\"equipment\",\"key\":\"custom\",\"quantity\":1,\"equipment\":" + spec);
        string json = JsonSerializer.Serialize(Live, AdminMail.Strict)
            .Replace("\"resources\":[", "\"resources\":[{\"kind\":\"equipment\",\"key\":\"custom\",\"name\":\"定制装备\",\"maxQuantity\":10},");
        var catalog = JsonSerializer.Deserialize<AdminMail.DirectoryData>(json, AdminMail.Strict)!;
        var draft = JsonSerializer.Deserialize<AdminMail.Preview>(custom, AdminMail.Strict)!.Draft;
        Assert.True(AdminMail.ValidAttachments(draft, catalog));
        var roundTrip = JsonSerializer.SerializeToElement(draft, AdminMail.Strict)
            .GetProperty("attachments")[0].GetProperty("equipment");
        Assert.Equal("试炼长剑", roundTrip.GetProperty("name").GetString());
        Assert.Equal(600, roundTrip.GetProperty("substats")[2].GetProperty("value").GetInt32());
        Assert.False(AdminMail.ValidAttachments(draft, Live));
        Assert.False(AdminMail.ValidAttachments(draft with {Attachments = [new("equipment", "custom", 1)]}, catalog));
        Assert.False(Accepted(custom.Replace("\"equipment\",\"key\":\"custom\"", "\"material\",\"key\":\"gold\"")));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<AdminMail.Preview>(
            custom.Replace("\"itemLevel\":85", "\"itemLevel\":85,\"mainValue\":99999"), AdminMail.Strict));
        Assert.False(JsonSerializer.Serialize(JsonSerializer.Deserialize<AdminMail.Preview>(Valid, AdminMail.Strict)!.Draft,
            AdminMail.Strict).Contains("\"equipment\"", StringComparison.Ordinal));
    }

    private const string Valid = """
        {"realmId":"undying-memory","playerIds":["11112222333344445555666677778888"],
         "draft":{"title":"补给","senderId":"courier","letterType":"standard","body":"请查收。","expiresInDays":7,
         "attachments":[{"kind":"material","key":"gold","quantity":100}]}}
        """;

    private static readonly AdminMail.DirectoryData Live = JsonSerializer.Deserialize<AdminMail.DirectoryData>("""
        {"realmId":"undying-memory","letterTypes":[{"id":"standard"}],"senders":[{"id":"courier"}],
         "templates":[],"resources":[{"kind":"material","key":"gold","name":"金币","maxQuantity":1000000},
         {"kind":"hero","key":"c1112","name":"佛里蒂丝","maxQuantity":10},
         {"kind":"material","key":"ma_m8011","name":"初始企鹅","maxQuantity":1000000}]}
        """, AdminMail.Strict)!;

    /// <summary>string json 是浏览器提交的预览。返回 bool，验证格式与当次服务端目录。</summary>
    private static bool Accepted(string json)
    {
        try
        {
            var preview = JsonSerializer.Deserialize<AdminMail.Preview>(json, AdminMail.Strict);
            return AdminMail.ValidEnvelope(preview) && AdminMail.ValidAttachments(preview!.Draft, Live);
        }
        catch (JsonException) { return false; }
    }

    [Fact]
    public void OnlyExplicitRealmRecipientsCanBePreviewed()
    {
        Assert.True(Accepted(Valid));
        Assert.False(Accepted(Valid.Replace("undying-memory", "other")));
        Assert.False(Accepted(Valid.Replace("\"realmId\"", "\"allInRealm\":true,\"realmId\"")));
        const string id = "\"11112222333344445555666677778888\"";
        Assert.False(Accepted(Valid.Replace(id, "")));
        Assert.False(Accepted(Valid.Replace(id, "null")));
        Assert.False(Accepted(Valid.Replace(id, "\"--all-in-realm\"")));
        Assert.False(Accepted(Valid.Replace(id, "\"00000000000000000000000000000000\"")));
        Assert.False(Accepted(Valid.Replace(id, string.Join(",", Enumerable.Repeat(id, 51)))));
    }

    [Fact]
    public void RejectAmbiguousDraftsAndUnboundedQuantitiesBeforeCallingTheHost()
    {
        Assert.False(Accepted(Valid.Replace("补给", " ")));
        Assert.False(Accepted(Valid.Replace("补给", new string('一', 121))));
        Assert.False(Accepted(Valid.Replace("\"expiresInDays\":7", "\"expiresInDays\":91")));
        Assert.False(Accepted(Valid.Replace("\"quantity\":100", "\"quantity\":0")));
        Assert.False(Accepted(Valid.Replace("\"quantity\":100", "\"quantity\":1,\"quantity\":3")));
        Assert.False(Accepted(Valid.Replace("\"quantity\":100", "\"quantity\":1000001")));
        Assert.False(Accepted(Valid.Replace("\"title\"", "\"templateFile\":\"x\",\"title\"")));
        Assert.False(Accepted(Valid.Replace("material", "equipment")));
    }

    // 无参数，返回 Task。使用回环随机端口和真实 Kestrel 请求体上限。逻辑 Host 仅供管理会话校验。
    [Fact]
    public async Task MailAndCampaignRequestsPreserveTheBodyLimitStatus()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
        var ct = timeout.Token;
        const int limit = 64 * 1024;
        const int logicalPort = 32491;
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(server =>
        {
            server.Listen(IPAddress.Loopback, 0);
            server.Limits.MaxRequestBodySize = limit;
        });
        await using var app = builder.Build();
        string secret = Guid.NewGuid().ToString("N");
        AdminSession.Install(app, logicalPort, secret);
        AdminMail.Map(app, "must-not-open");
        MailCampaignApi.Map(app, "must-not-open");
        await app.StartAsync(ct);
        using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { BaseAddress = new Uri(app.Urls.Single()) };
        client.DefaultRequestHeaders.Host = $"127.0.0.1:{logicalPort}";
        client.DefaultRequestHeaders.Add("Origin", $"http://127.0.0.1:{logicalPort}");
        using var login = await client.PostAsJsonAsync("/api/session", new { password = secret }, ct);
        login.EnsureSuccessStatusCode();
        var session = await login.Content.ReadFromJsonAsync<JsonElement>(ct);
        client.DefaultRequestHeaders.Add("X-Admin-CSRF", session.GetProperty("csrf").GetString());
        // 边界内空数组按无效参数返回 400，不调用数据库或 CLI。多一个字节应在读取请求体时拒绝。
        foreach (string route in new[] { "preview", "confirm", "retry", "campaigns/preview", "campaigns/save", "campaigns/toggle" })
        foreach (int bytes in new[] { limit, limit + 1 })
        {
            using var content = new StringContent("[]".PadLeft(bytes), System.Text.Encoding.UTF8, "application/json");
            using var response = await client.PostAsync("/api/mail/" + route, content, ct);
            Assert.Equal(bytes > limit ? HttpStatusCode.RequestEntityTooLarge : HttpStatusCode.BadRequest, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("error").GetString()));
        }
        await app.StopAsync(ct);
    }

    [Fact]
    public async Task InvalidMailActionsReturnStructuredErrorsWithoutOpeningTheStore()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        await using var app = builder.Build();
        AdminMail.Map(app, "database-must-not-open");
        await app.StartAsync(timeout.Token);
        using var client = app.GetTestClient();
        foreach (var (action, payload) in new (string, object)[]
        {
            ("preview", new { allInRealm = true }),
            ("confirm", new { previewId = new string('1', 32), draft = new { title = "修改" } }),
            ("retry", new { batchId = "invalid" })
        })
        {
            using var reply = await client.PostAsJsonAsync("/api/mail/" + action, payload, timeout.Token);
            Assert.Equal(HttpStatusCode.BadRequest, reply.StatusCode);
            var data = await reply.Content.ReadFromJsonAsync<JsonElement>(timeout.Token);
            Assert.False(string.IsNullOrEmpty(data.GetProperty("error").GetString()));
        }
        await app.StopAsync(timeout.Token);
    }

    /// <summary>无参数，返回 void。管理页按服务端最新目录校验注册材料和英雄实例上限，目录外条目不放行。</summary>
    [Fact]
    public void PreviewUsesServerDirectoryAndItsQuantityLimits()
    {
        Assert.True(Accepted(Valid.Replace("gold", "ma_m8011")));
        Assert.False(Accepted(Valid.Replace("gold", "ma_m8012")));
        string hero = Valid.Replace("material", "hero").Replace("gold", "c1112");
        Assert.True(Accepted(hero.Replace("100", "10")));
        Assert.False(Accepted(hero.Replace("100", "11")));
    }
}
