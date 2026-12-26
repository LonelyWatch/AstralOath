using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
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
