using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Xunit;

namespace AstralOath.Admin.Tests;

public sealed class MailTests
{
    private const string Valid = """
        {"realmId":"undying-memory","playerIds":["11112222333344445555666677778888"],
         "draft":{"title":"补给","senderId":"courier","letterType":"standard","body":"请查收。","expiresInDays":7,
         "attachments":[{"kind":"material","key":"gold","quantity":100}]}}
        """;

    private static bool Accepted(string json)
    {
        try
        {
            var preview = JsonSerializer.Deserialize<AdminMail.Preview>(json, AdminMail.Strict);
            return AdminMail.ValidPreview(preview);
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

    // 无参数，返回 void。检查管理页嵌入的物品、模板和月光自选箱展示名称与实际键一致。
    [Fact]
    public void CatalogIncludesKnownResourcesAndTemplatesWithoutFilePaths()
    {
        var catalog = JsonSerializer.SerializeToElement(AdminMail.Catalog(), JsonSerializerOptions.Web);
        Assert.Equal("undying-memory", catalog.GetProperty("realmId").GetString());
        var resources = catalog.GetProperty("resources").EnumerateArray().ToArray();
        var box = Assert.Single(resources, x => x.GetProperty("key").GetString() == "moonlight_hero_choice");
        Assert.Equal("material", box.GetProperty("kind").GetString());
        Assert.Equal("5★月光英雄自选箱", box.GetProperty("name").GetString());
        Assert.Contains(resources, x => x.GetProperty("key").GetString() == "freeCovenant");
        Assert.Contains(resources, x => x.GetProperty("kind").GetString() == "bundle");
        Assert.Contains(resources, x => x.GetProperty("kind").GetString() == "hero" &&
            x.GetProperty("maxQuantity").GetInt32() == 10);
        Assert.Contains(catalog.GetProperty("templates").EnumerateArray(), x => x.GetProperty("id").GetString() == "maintenance");
    }
}
