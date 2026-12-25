using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using AstralOath.Server.Summon;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using Xunit;

public sealed class DevelopmentGmTests
{
    private const string Route = "/api/development/gm";

    /// <summary>environment 为运行环境，bindAddress 为监听地址。返回 Task，检查非本机开发服不会暴露开发入口或沿用测试游客开关。</summary>
    [Theory]
    [InlineData("Production", "127.0.0.1")]
    [InlineData("Development", "0.0.0.0")]
    public async Task ServiceDoesNotPublishGmOutsideLoopbackDevelopment(string environment, string bindAddress)
    {
        await using var app = new ListenerFactory(environment, bindAddress);
        using var http = app.CreateClient();
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(Route)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await http.PostAsJsonAsync(Route + "/actions", new {})).StatusCode);
        using var echo = await http.PostAsync("/api/foundation/echo", null);
        Assert.Equal(HttpStatusCode.NotFound, echo.StatusCode);
        using var socket = await http.GetAsync("/ws/foundation");
        Assert.Equal(HttpStatusCode.NotFound, socket.StatusCode);
        using var guest = await http.PostAsJsonAsync("/api/arena/sessions", new { displayName = "Release" });
        Assert.Equal(HttpStatusCode.Forbidden, guest.StatusCode);
        Assert.Equal("account_required", (await guest.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
    }

    /// <summary>environment 和 bindAddress 指定启动条件，database 可选隔离测试库。创建带有遗留开发开关的测试宿主工厂。</summary>
    private sealed class ListenerFactory(string environment, string bindAddress, string? database = null) : WebApplicationFactory<Program>
    {
        /// <summary>builder 为测试宿主构建器。返回 IHost，在监听配置读取前注入本次测试的环境和地址。</summary>
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["environment"] = environment,
                ["Server:BindAddress"] = bindAddress, ["Server:CertificatePath"] = "testserver-only.pfx"
            }));
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:MySql"] = database,
                ["Entry:AllowLegacyArenaGuests"] = "true",
                ["Inventory:DevelopmentEquipmentGrant"] = "true"
            }));
            return base.CreateHost(builder);
        }
    }

    /// <summary>无参数，返回 Task。验证生产及非回环开发宿主忽略测试库里的 GM 跳关记录，且不会发训练装备或开发书签。</summary>
    [MySqlFact]
    public async Task DevelopmentUnlocksAndStarterGrantsStayOnLoopbackDevelopment()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = timeout.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        await using var local = App(database);
        using var client = local.CreateClient();
        await using var db = new MySqlConnection(database);
        await db.OpenAsync(ct);
        foreach (var (environment, address) in new[] { ("Production", "127.0.0.1"), ("Development", "0.0.0.0") })
        {
            var player = await InventoryTests.OpenGuest(client, "local" + Guid.NewGuid().ToString("N")[..8], ct);
            try
            {
                await using (var tx = await db.BeginTransactionAsync(ct))
                {
                    await GmTowerProgress.Unlock(db, tx, player, 37, ct);
                    await tx.CommitAsync(ct);
                }
                await using var remote = new ListenerFactory(environment, address, database);
                var services = remote.Services;
                var tower = services.GetRequiredService<TowerStore>();
                var page = JsonSerializer.SerializeToElement(await tower.List(player, ct));
                Assert.Equal(1, page.GetProperty("currentStage").GetInt32());
                Assert.False(page.GetProperty("stages")[36].GetProperty("unlocked").GetBoolean());
                var request = new TowerChallenge(Guid.NewGuid().ToString("N"), [Guid.NewGuid().ToString("N")]);
                var error = await Assert.ThrowsAsync<EntryProblem>(() => tower.Challenge(player, 37, request, ct));
                Assert.Equal("tower_stage_locked", error.Code);
                Assert.Empty((await services.GetRequiredService<InventoryStore>().ReadEquipment(player, ct)).Items);
                Assert.Equal(0, (await services.GetRequiredService<SummonStore>().Read(player, ct)).Bookmarks);
                Assert.Equal(37, await GmTowerProgress.Read(db, null, player, ct));
            }
            finally
            {
                using var cleanup = new MySqlCommand("DELETE FROM arena_player WHERE id=@player", db);
                cleanup.Parameters.AddWithValue("@player", player);
                await cleanup.ExecuteNonQueryAsync();
            }
        }
    }

    [Fact]
    public async Task AnAnonymousDevelopmentClientCannotReadOrWrite()
    {
        await using var factory = App(null);
        using var http = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.GetAsync(Route)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await http.PostAsJsonAsync(Route + "/actions",
            new { requestId = Guid.NewGuid().ToString("N"), action = "set", key = "gold", value = 30 })).StatusCode);
    }

    [MySqlFact]
    public async Task AccountWritesAreIsolatedAndRetryable()
    {
        var database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = deadline.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        await using var factory = App(database);
        using var a = factory.CreateClient();
        using var b = factory.CreateClient();
        var ids = new List<string>();
        try
        {
            foreach (var http in new[] { a, b })
            {
                using var login = await http.PostAsJsonAsync("/api/arena/sessions",
                    new { displayName = "GM测试" + Guid.NewGuid().ToString("N")[..6] }, ct);
                login.EnsureSuccessStatusCode();
                var session = await login.Content.ReadFromJsonAsync<JsonElement>(ct);
                http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.GetProperty("token").GetString());
                ids.Add(session.GetProperty("player").GetProperty("id").GetString()!);
            }
            var initial = await b.GetFromJsonAsync<JsonElement>(Route, ct);
            var resources = initial.GetProperty("resources");
            var gold = resources.EnumerateArray().Single(x => x.GetProperty("key").GetString() == "gold").GetProperty("value").GetInt32();
            var template = initial.GetProperty("heroes")[0].GetString();
            var request = new { action = "hero", key = template, value = 2, requestId = Guid.NewGuid().ToString("N") };
            foreach (var reply in await Task.WhenAll(a.PostAsJsonAsync(Route + "/actions", request, ct), a.PostAsJsonAsync(Route + "/actions", request, ct)))
                using (reply) reply.EnsureSuccessStatusCode();
            using var conflict = await a.PostAsJsonAsync(Route + "/actions", request with { value = 3 }, ct);
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            using var change = await a.PostAsJsonAsync(Route + "/actions", new { requestId = Guid.NewGuid().ToString("N"), action = "set", key = "gold", value = 13 }, ct);
            change.EnsureSuccessStatusCode();
            foreach ((string action, string key) in new[]
            {
                ("artifact", initial.GetProperty("artifacts")[0].GetString()!),
                ("equipment", initial.GetProperty("equipment")[0].GetString()!),
                ("set", "skystones"), ("set", "bookmarks")
            })
            {
                using var reply = await a.PostAsJsonAsync(Route + "/actions",
                    new { action, key, value = 2, requestId = Guid.NewGuid().ToString("N") }, ct);
                reply.EnsureSuccessStatusCode();
            }
            using var invalid = await a.PostAsJsonAsync(Route + "/actions",
                new { action = "equipment", key = "invalid", value = 2, requestId = Guid.NewGuid().ToString("N") }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
            var own = await a.GetFromJsonAsync<JsonElement>(Route, ct);
            Assert.Equal(13, own.GetProperty("resources").EnumerateArray().Single(x => x.GetProperty("key").GetString() == "gold").GetProperty("value").GetInt32());
            var after = await b.GetFromJsonAsync<JsonElement>(Route, ct);
            Assert.Equal(gold, after.GetProperty("resources").EnumerateArray().Single(x => x.GetProperty("key").GetString() == "gold").GetProperty("value").GetInt32());
            await using var db = new MySqlConnection(database);
            await db.OpenAsync(ct);
            using var count = new MySqlCommand("SELECT COUNT(*) FROM game_operation_audit WHERE operation='development.gm.hero' AND actor_id=@player", db);
            count.Parameters.AddWithValue("@player", ids[0]);
            Assert.Equal(1, Convert.ToInt32(await count.ExecuteScalarAsync(ct)));
            using var grants = new MySqlCommand("""
                SELECT (SELECT COUNT(*) FROM inventory_equipment WHERE player_id=@player AND source_ref LIKE 'gm-%'),
                       (SELECT COUNT(*) FROM inventory_artifact WHERE player_id=@player AND source='development-gm'),
                       (SELECT COUNT(*) FROM inventory_hero WHERE player_id=@player);
                """, db);
            grants.Parameters.AddWithValue("@player", ids[0]);
            await using var read = await grants.ExecuteReaderAsync(ct);
            Assert.True(await read.ReadAsync(ct));
            Assert.Equal(2, read.GetInt32(0));
            Assert.Equal(2, read.GetInt32(1));
            Assert.Equal(5, read.GetInt32(2)); // three starters plus the deduplicated grant
        }
        finally
        {
            await using var db = new MySqlConnection(database);
            await db.OpenAsync();
            foreach (string id in ids)
            {
                using var delete = new MySqlCommand("DELETE FROM arena_player WHERE id=@player", db);
                delete.Parameters.AddWithValue("@player", id);
                await delete.ExecuteNonQueryAsync();
            }
        }
    }

    [MySqlFact]
    public async Task ForgingUsesOnlyTheCurrentAccountAndCommitsOneVersionAndAuditPerRequest()
    {
        var database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = deadline.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        await using var factory = App(database);
        using var owner = factory.CreateClient();
        using var stranger = factory.CreateClient();
        var player = await InventoryTests.OpenGuest(owner, "forge" + Guid.NewGuid().ToString("N")[..7], ct);
        var other = await InventoryTests.OpenGuest(stranger, "other" + Guid.NewGuid().ToString("N")[..7], ct);
        await using var db = new MySqlConnection(database);
        await db.OpenAsync(ct);
        try
        {
            var gm = await owner.GetFromJsonAsync<JsonElement>(Route, ct);
            Assert.Equal(6, gm.GetProperty("forgeRules").GetProperty("slots").GetArrayLength());
            var rare = gm.GetProperty("forgeRules").GetProperty("grades").EnumerateArray()
                .Single(g => g.GetProperty("grade").GetString() == "rare");
            Assert.Equal(2, rare.GetProperty("initialSubstats").GetInt32());
            Assert.Equal(new[] { 0, 0, 9, 12 }, rare.GetProperty("unlockEnhancements").EnumerateArray().Select(n => n.GetInt32()));
            var equipment = "/api/inventory/equipment";
            var before = await owner.GetFromJsonAsync<JsonElement>(equipment, ct);
            var strangerBefore = await stranger.GetFromJsonAsync<JsonElement>(equipment, ct);
            var forge = new { itemLevel = 85, enhanceLevel = 3, grade = "good", setId = "critical", mainKind = "speed",
                substats = new[] { new { kind = "attackPct", value = 500, rolls = 1 }, new { kind = "healthPct", value = 500, rolls = 1 } } };
            var input = new { action = "forgeEquipment", key = "boots", value = 2, requestId = Guid.NewGuid().ToString("N"), forge };

            foreach (var reply in await Task.WhenAll(owner.PostAsJsonAsync(Route + "/actions", input, ct),
                owner.PostAsJsonAsync(Route + "/actions", input, ct)))
                using (reply) reply.EnsureSuccessStatusCode();
            var after = await owner.GetFromJsonAsync<JsonElement>(equipment, ct);
            Assert.Equal(before.GetProperty("version").GetInt64() + 1, after.GetProperty("version").GetInt64());
            var forged = after.GetProperty("items").EnumerateArray().Where(x => x.GetProperty("templateId").GetString() == "gm_forge_boots").ToList();
            Assert.Equal(2, forged.Count);
            Assert.All(forged, item =>
            {
                Assert.Equal(85, item.GetProperty("itemLevel").GetInt32());
                Assert.Equal(3, item.GetProperty("enhanceLevel").GetInt32());
                Assert.Equal("good", item.GetProperty("grade").GetString());
                Assert.Equal(2, item.GetProperty("substats").GetArrayLength());
                Assert.Equal("speed", item.GetProperty("mainStat").GetProperty("kind").GetString());
            });
            using var conflict = await owner.PostAsJsonAsync(Route + "/actions", input with { forge = forge with { setId = "speed" } }, ct);
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            using var cap = new MySqlCommand("UPDATE inventory_equipment_capacity SET capacity=@used WHERE player_id=@player", db);
            cap.Parameters.AddWithValue("@used", after.GetProperty("used").GetInt32());
            cap.Parameters.AddWithValue("@player", player);
            await cap.ExecuteNonQueryAsync(ct);
            using var full = await owner.PostAsJsonAsync(Route + "/actions", input with { requestId = Guid.NewGuid().ToString("N") }, ct);
            Assert.Equal(HttpStatusCode.Conflict, full.StatusCode);
            var strangerAfter = await stranger.GetFromJsonAsync<JsonElement>(equipment, ct);
            Assert.Equal(strangerBefore.GetProperty("used").GetInt32(), strangerAfter.GetProperty("used").GetInt32());
            var end = await owner.GetFromJsonAsync<JsonElement>(equipment, ct);
            Assert.Equal(after.GetProperty("version").GetInt64(), end.GetProperty("version").GetInt64());
            using var audits = new MySqlCommand("SELECT COUNT(*) FROM game_operation_audit WHERE operation='development.gm.forgeEquipment' AND actor_id=@player", db);
            audits.Parameters.AddWithValue("@player", player);
            Assert.Equal(1, Convert.ToInt32(await audits.ExecuteScalarAsync(ct)));
        }
        finally
        {
            using var cleanup = new MySqlCommand("DELETE FROM arena_player WHERE id IN (@player,@other)", db);
            cleanup.Parameters.AddWithValue("@player", player);
            cleanup.Parameters.AddWithValue("@other", other);
            await cleanup.ExecuteNonQueryAsync();
        }
    }

    private static WebApplicationFactory<Program> App(string? connection) => new WebApplicationFactory<Program>()
        .WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Development");
            host.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string,string?>
            {
                ["ConnectionStrings:MySql"] = connection, ["Entry:AllowLegacyArenaGuests"] = "true"
            }));
        });
}
