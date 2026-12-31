using System.Net;
using System.Text.Json;
using AstralOath.Admin;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Xunit;

namespace AstralOath.Admin.Tests;

public sealed class QueryTests
{
    private static WebApplication StartApp(string connection)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        AdminQueries.Map(app, connection);
        return app;
    }

    // 无参数，无返回值。验证操作详情使用成交快照中的模板与数值，缺少历史快照时不得从当前等级推断。
    [Fact]
    public void AuditUsesOnlyTheRecordedCatalogKeysAndChanges()
    {
        const string level = """{"hero":"c1001","level":{"before":20,"after":24},"opaque":"private"}""";
        Assert.Equal("拉斯 · 英雄升级 · Lv.20 → Lv.24", AdminQueries.Describe("inventory.hero.level", level));
        Assert.Equal("拉斯 · 技能强化 · S2 +1 → +2", AdminQueries.Describe("inventory.hero.skill",
            """{"hero":"c1001","skill":2,"skillRank":{"before":1,"after":2}}"""));
        Assert.Equal("拉斯 · 武器 · 装备强化 · 强化 +5 → +7 · 消耗金币 7200", AdminQueries.Describe("inventory.equipment.enhance",
            """{"hero":"c1001","slot":"weapon","enhancement":{"before":5,"after":7},"goldSpent":7200}"""));
        Assert.Equal("鲜血圣杯 · 神器强化 · Lv.3 → Lv.5", AdminQueries.Describe("inventory.artifact.enhance",
            """{"artifact":"ef301","level":{"before":3,"after":5}}"""));
        Assert.Equal("未记录", AdminQueries.Describe("inventory.hero.level", null));
        Assert.Equal("未记录", AdminQueries.Describe("inventory.hero.level", """{"level":{"after":25}}"""));
        Assert.Equal("未记录", AdminQueries.Describe("unknown", level));
        Assert.Equal("拉斯 ×2、鲜血圣杯", AdminQueries.SummonNames("""["c1001","ef301","c1001"]"""));
    }

    [Fact]
    public async Task InvalidScopeIdentifierAndPageNeverOpenDatabase()
    {
        await using var app = StartApp("deliberately invalid");
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        foreach (string path in new[] { "/api/list/players?page=0", "/api/list/mail?size=101",
            "/api/list/audit?q=" + new string('a',129), "/api/players/not-a-player",
            "/api/overview?realm=unknown" })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/list/entry_account")).StatusCode);
    }

    private sealed class QueryDatabaseFactAttribute : FactAttribute
    {
        public QueryDatabaseFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ASTRAL_ADMIN_QA_DB")))
                Skip = "Requires ASTRAL_ADMIN_QA_DB with an isolated, populated game database.";
        }
    }

    // 无参数。返回 Task，完成时验证总览、档案及分类查询只包含白名单字段，名称检索与结果一致。
    [QueryDatabaseFact]
    public async Task IsolatedDatabaseListsAndDetailsExposeOnlyDeclaredColumns()
    {
        string connection = Environment.GetEnvironmentVariable("ASTRAL_ADMIN_QA_DB")!;
        await using var app = StartApp(connection);
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        async Task<JsonElement> Get(string path)
        {
            string body = await client.GetStringAsync(path);
            foreach (string field in new[] { "password", "email", "token_hash", "frozen", "initial_snapshot", "entry_hash" })
                Assert.DoesNotContain("\"" + field + "\"", body, StringComparison.OrdinalIgnoreCase);
            return JsonSerializer.Deserialize<JsonElement>(body);
        }
        var dashboard = await Get("/api/overview");
        foreach (var row in dashboard.GetProperty("recent").EnumerateArray())
            Assert.Equal(JsonValueKind.String, row.GetProperty("detail").ValueKind);
        Assert.Equal(7, dashboard.GetProperty("trend").GetArrayLength());
        Assert.Equal(6, dashboard.GetProperty("metrics").GetArrayLength());
        string realm = dashboard.GetProperty("realms")[0].GetString()!;
        foreach (string kind in new[] { "players", "heroes", "equipment", "artifacts", "arena", "mail",
            "audit", "battles", "shop", "summons", "wallet", "dungeons" })
        {
            var result = await Get($"/api/list/{kind}?page=1&size=2&realm={realm}");
            string[] keys = result.GetProperty("columns").EnumerateArray()
                .Select(c => c.GetProperty("key").GetString()!).ToArray();
            Assert.Contains("name", keys);
            Assert.Contains("playerId", keys);
            if (kind == "audit") Assert.Contains("detail", keys);
            if (kind == "summons") Assert.Contains("rewards", keys);
            Assert.InRange(result.GetProperty("rows").GetArrayLength(), 0, 2);
            foreach (var row in result.GetProperty("rows").EnumerateArray())
                Assert.Equal(keys, row.EnumerateObject().Select(c => c.Name));
            var matching = await Get($"/api/list/{kind}?q=拉斯");
            if (kind is "heroes" or "equipment" or "artifacts" or "summons" or "audit")
                foreach (var row in matching.GetProperty("rows").EnumerateArray())
                    Assert.Contains(row.EnumerateObject(), field =>
                        field.Name is "name" or "hero" or "wearer" or "artifact" or "detail" or "rewards"
                        && field.Value.ValueKind == JsonValueKind.String && field.Value.GetString()!.Contains("拉斯"));
            var none = await Get($"/api/list/{kind}?q=%27%20OR%201%3D1%20%2D%2D");
            Assert.Equal(0, none.GetProperty("total").GetInt64());
        }
        var byTemplate = await Get("/api/list/heroes?q=c1001&size=100");
        var byName = await Get("/api/list/heroes?q=拉斯&size=100");
        foreach (var row in byTemplate.GetProperty("rows").EnumerateArray())
        {
            if (row.GetProperty("name").GetString()?.Contains("c1001", StringComparison.OrdinalIgnoreCase) == true) continue;
            Assert.Equal("拉斯", row.GetProperty("hero").GetString());
            if (byName.GetProperty("total").GetInt64() <= 100)
                Assert.Contains(byName.GetProperty("rows").EnumerateArray(), r =>
                    r.GetProperty("instanceId").GetString() == row.GetProperty("instanceId").GetString());
        }
        var player = (await Get("/api/list/players?size=1")).GetProperty("rows")[0];
        string? id = player.GetProperty("playerId").GetString();
        var detail = await Get($"/api/players/{id}?realm={realm}");
        Assert.Equal(id, detail.GetProperty("playerId").GetString());
        Assert.Equal(player.GetProperty("registered").GetBoolean(),detail.GetProperty("registered").GetBoolean());
        Assert.True(detail.GetProperty("sections").GetArrayLength() >= 10);
        Assert.Equal(detail.GetProperty("hasAccount").GetBoolean(),
            detail.GetProperty("registrationEmail").ValueKind == JsonValueKind.String);
        Assert.Equal(1, (await Get("/api/list/players?q=" + id)).GetProperty("total").GetInt64());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/players/" + new string('0',32))).StatusCode);
    }
}
