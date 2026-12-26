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
            Assert.InRange(result.GetProperty("rows").GetArrayLength(), 0, 2);
            foreach (var row in result.GetProperty("rows").EnumerateArray())
                Assert.Equal(keys, row.EnumerateObject().Select(c => c.Name));
            await Get($"/api/list/{kind}?q=拉斯");
            var none = await Get($"/api/list/{kind}?q=%27%20OR%201%3D1%20%2D%2D");
            Assert.Equal(0, none.GetProperty("total").GetInt64());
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
