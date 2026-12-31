using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Foundation;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Xunit;

public sealed class GmProgressTests
{
    const string Route = "/api/development/gm";

    [MySqlFact]
    public async Task ItemCardOwnedCountsMatchThisPlayersInventoryAndIdempotentGrants()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = deadline.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        await using var app = App(database); using var http = app.CreateClient();
        string player = await InventoryTests.OpenGuest(http, "grid" + Guid.NewGuid().ToString("N")[..7], ct);
        try
        {
            // The normal equipment endpoint owns its one-time starter grant. Establish that
            // ordinary inventory before comparing the delta of a later GM grant.
            using var initialEquipment = await http.GetAsync("/api/inventory/equipment", ct);
            initialEquipment.EnsureSuccessStatusCode();
            var state = await http.GetFromJsonAsync<JsonElement>(Route, ct);
            foreach (var item in new[] { (Kind: "hero", Field: "heroes", Table: "inventory_hero"),
                (Kind: "artifact", Field: "artifacts", Table: "inventory_artifact"), (Kind: "equipment", Field: "equipment", Table: "inventory_equipment") })
            {
                string key = state.GetProperty(item.Field)[0].GetString()!;
                await using var db = new MySqlConnection(database); await db.OpenAsync(ct);
                using var count = new MySqlCommand($"SELECT COUNT(*) FROM {item.Table} WHERE player_id=@player AND realm_id=@realm AND template_id=@key", db);
                count.Parameters.AddWithValue("@player", player); count.Parameters.AddWithValue("@realm", state.GetProperty("realmId").GetString()); count.Parameters.AddWithValue("@key", key);
                int before = Convert.ToInt32(await count.ExecuteScalarAsync(ct));
                Assert.Equal(before, Owned(state, item.Kind, key));
                var action = new { requestId = Guid.NewGuid().ToString("N"), action = item.Kind, key, value = 2 };
                using var first = await http.PostAsJsonAsync(Route + "/actions", action, ct); first.EnsureSuccessStatusCode();
                var granted = await first.Content.ReadFromJsonAsync<JsonElement>(ct);
                Assert.Equal(before + 2, Owned(granted, item.Kind, key));
                using var replay = await http.PostAsJsonAsync(Route + "/actions", action, ct); replay.EnsureSuccessStatusCode();
                state = await replay.Content.ReadFromJsonAsync<JsonElement>(ct);
                Assert.Equal(before + 2, Owned(state, item.Kind, key));
                Assert.Equal(before + 2, Convert.ToInt32(await count.ExecuteScalarAsync(ct)));
            }
        }
        finally { await Delete(database, player); }
    }

    static int Owned(JsonElement state, string kind, string key)
    {
        var row = state.GetProperty("owned").EnumerateArray().SingleOrDefault(item => item.GetProperty("kind").GetString() == kind && item.GetProperty("key").GetString() == key);
        return row.ValueKind == JsonValueKind.Undefined ? 0 : row.GetProperty("count").GetInt32();
    }

    [MySqlFact]
    public async Task ResourceDirectoryIncludesAllThreeSearchablePenguinsWithTheirRealIcons()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        await DatabaseMigrator.ApplyAsync(database, deadline.Token);
        await using var app = App(database);
        using var http = app.CreateClient();
        string player = await InventoryTests.OpenGuest(http, "penguin" + Guid.NewGuid().ToString("N")[..6], deadline.Token);
        try
        {
            var directory = await http.GetFromJsonAsync<JsonElement>(Route, deadline.Token);
            foreach (string id in new[] { "ma_m8011", "ma_m8021", "ma_m8031" })
            {
                var row = directory.GetProperty("resources").EnumerateArray().Single(item => item.GetProperty("key").GetString() == id);
                Assert.Contains("企鹅", row.GetProperty("name").GetString());
                Assert.Equal("icon_" + id, row.GetProperty("icon").GetString());
                Assert.InRange(row.GetProperty("rarity").GetInt32(), 2, 4);
            }
        }
        finally { await Delete(database, player); }
    }

    /// <summary>无参数，返回 Task。验证本人可开发跳关至 131 和 200，回退请求不降进度，越界拒绝且不发奖励。</summary>
    [MySqlFact]
    public async Task TowerSkipOnlyUnlocksThisPlayersConfiguredStageWithoutCreatingClearsOrRewards()
    {
        string database = Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = deadline.Token;
        await DatabaseMigrator.ApplyAsync(database, ct);
        await using var app = App(database);
        using var owner = app.CreateClient(); using var stranger = app.CreateClient();
        string player = await InventoryTests.OpenGuest(owner, "skip" + Guid.NewGuid().ToString("N")[..7], ct);
        string other = await InventoryTests.OpenGuest(stranger, "other" + Guid.NewGuid().ToString("N")[..7], ct);
        try
        {
            var gm = await owner.GetFromJsonAsync<JsonElement>(Route, ct);
            Assert.Equal(200, gm.GetProperty("towerMaxStage").GetInt32());
            var before = await owner.GetFromJsonAsync<JsonElement>("/api/arena/tower", ct);
            var strangerBefore = await stranger.GetFromJsonAsync<JsonElement>("/api/arena/tower", ct);
            var action = new { requestId = Guid.NewGuid().ToString("N"), action = "towerSkip", key = "stage", value = 131 };
            foreach (var response in await Task.WhenAll(owner.PostAsJsonAsync(Route + "/actions", action, ct), owner.PostAsJsonAsync(Route + "/actions", action, ct)))
                using (response) response.EnsureSuccessStatusCode();
            using var conflict = await owner.PostAsJsonAsync(Route + "/actions", action with { value = 132 }, ct);
            Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
            foreach (int invalid in new[] { 0, 201 })
            {
                using var rejected = await owner.PostAsJsonAsync(Route + "/actions", action with { requestId = Guid.NewGuid().ToString("N"), value = invalid }, ct);
                Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            }
            using var foreign = await owner.PostAsJsonAsync(Route + "/actions", new { requestId = Guid.NewGuid().ToString("N"), action = "towerSkip", key = "stage", value = 40, playerId = other }, ct);
            Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
            var after = await owner.GetFromJsonAsync<JsonElement>("/api/arena/tower", ct);
            Assert.Equal(131, after.GetProperty("currentStage").GetInt32());
            Assert.Equal(before.GetProperty("highestCleared").GetInt32(), after.GetProperty("highestCleared").GetInt32());
            foreach (string field in new[] { "rankId", "division", "score", "flags", "conquestPoints", "gold", "crystals", "playerRank", "winStreak" })
                Assert.Equal(before.GetProperty(field).ToString(), after.GetProperty(field).ToString());
            var stages = after.GetProperty("stages").EnumerateArray().ToArray();
            Assert.True(stages.Single(row => row.GetProperty("stage").GetInt32() == 131).GetProperty("unlocked").GetBoolean());
            Assert.False(stages.Single(row => row.GetProperty("stage").GetInt32() == 132).GetProperty("unlocked").GetBoolean());
            Assert.All(stages, row => Assert.False(row.GetProperty("cleared").GetBoolean()));
            var otherAfter = await stranger.GetFromJsonAsync<JsonElement>("/api/arena/tower", ct);
            Assert.Equal(strangerBefore.GetProperty("currentStage").GetInt32(), otherAfter.GetProperty("currentStage").GetInt32());
            using var last = await owner.PostAsJsonAsync(Route + "/actions", action with { requestId = Guid.NewGuid().ToString("N"), value = 200 }, ct);
            last.EnsureSuccessStatusCode();
            using var lower = await owner.PostAsJsonAsync(Route + "/actions", action with { requestId = Guid.NewGuid().ToString("N"), value = 12 }, ct);
            lower.EnsureSuccessStatusCode();
            var unchanged = await owner.GetFromJsonAsync<JsonElement>(Route, ct);
            Assert.Equal(200, unchanged.GetProperty("towerStage").GetInt32());
            Assert.Equal(200, unchanged.GetProperty("towerMaxStage").GetInt32());
            var full = await owner.GetFromJsonAsync<JsonElement>("/api/arena/tower", ct);
            Assert.Equal(200, full.GetProperty("currentStage").GetInt32());
            Assert.Equal(0, full.GetProperty("score").GetInt32());
            Assert.Equal(before.GetProperty("flags").GetInt32(), full.GetProperty("flags").GetInt32());
            Assert.All(full.GetProperty("stages").EnumerateArray(), row => Assert.True(row.GetProperty("unlocked").GetBoolean()));
            await using var db = new MySqlConnection(database); await db.OpenAsync(ct);
            using var rows = new MySqlCommand("SELECT (SELECT COUNT(*) FROM arena_tower_clear WHERE player_id=@player),(SELECT COUNT(*) FROM arena_tower_battle WHERE player_id=@player),(SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@player AND operation='development.gm.towerSkip')", db);
            rows.Parameters.AddWithValue("@player", player);
            await using var reader = await rows.ExecuteReaderAsync(ct); Assert.True(await reader.ReadAsync(ct));
            Assert.Equal(0, reader.GetInt32(0)); Assert.Equal(0, reader.GetInt32(1)); Assert.Equal(3, reader.GetInt32(2));
        }
        finally { await Delete(database, player, other); }
    }

    static WebApplicationFactory<Program> App(string database) => new WebApplicationFactory<Program>().WithWebHostBuilder(host =>
    {
        host.UseEnvironment("Development");
        host.ConfigureAppConfiguration((_, settings) => settings.AddInMemoryCollection(new Dictionary<string, string?>
        { ["ConnectionStrings:MySql"] = database, ["Entry:AllowLegacyArenaGuests"] = "true" }));
    });
    static async Task Delete(string database, params string[] players)
    {
        await using var db = new MySqlConnection(database); await db.OpenAsync();
        foreach (string player in players) { using var command = new MySqlCommand("DELETE FROM arena_player WHERE id=@player", db); command.Parameters.AddWithValue("@player", player); await command.ExecuteNonQueryAsync(); }
    }
}
