using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

public sealed class AttendanceTests
{
    private const string Page = "/api/attendance/merurin";

    // 无参数，返回 Task，验证普通签到按最新配置发放大额货币，改表后仍能回读旧的领取凭据。
    [MySqlFact]
    public async Task LiveConfigurationControlsPreviewAndGrantAndPreservesEarlierReceipts()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        using var client = account;
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        var initial = await SocialFixture.Get(client, Page);
        var original = initial.GetProperty("rewards")[0];
        Assert.Equal("leif", original.GetProperty("itemId").GetString());
        try
        {
            await SetDay("bookmarks", 12_345_678);
            var updated = await SocialFixture.Get(client, Page);
            var configured = updated.GetProperty("rewards")[0];
            Assert.Equal("bookmarks", configured.GetProperty("itemId").GetString());
            Assert.Equal(12_345_678, configured.GetProperty("quantity").GetInt32());
            await SocialFixture.Post(client, Page + "/claim", new { serviceDay = Day(updated) });
            await SetDay("leif", 4);
            var retry = await SocialFixture.Post(client, Page + "/claim", new { serviceDay = Day(updated) });
            var receipt = retry.GetProperty("rewards")[0];
            Assert.Equal("bookmarks", receipt.GetProperty("itemId").GetString());
            Assert.Equal(12_345_678, receipt.GetProperty("quantity").GetInt32());
            var (other, _) = await fixture.Guest();
            using var otherClient = other;
            var next = await SocialFixture.Get(otherClient, Page);
            Assert.Equal(4, next.GetProperty("rewards")[0].GetProperty("quantity").GetInt32());
            Assert.Equal(12_345_678, await fixture.Count("SELECT SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND operation_id LIKE 'merurin-%' AND currency='bookmarks'", player));
            Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM merurin_attendance_claim WHERE player_id=@p", player));
        }
        finally { await SetDay("leif", original.GetProperty("quantity").GetInt32()); }

        // string item 为物品键，int amount 为数量。返回 Task，等待第一天奖励配置更新。
        async Task SetDay(string item, int amount)
        {
            using var cmd = new MySqlCommand("UPDATE merurin_attendance_reward_config SET item_id=@item, quantity=@amount WHERE day_index=1", db);
            cmd.Parameters.AddWithValue("@item", item);
            cmd.Parameters.AddWithValue("@amount", amount);
            await cmd.ExecuteNonQueryAsync();
        }
    }

    [MySqlFact]
    public async Task IncompleteCalendarRefusesPreviewAndClaimWithoutWriting()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        using var client = account;
        var initial = await SocialFixture.Get(client, Page);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var remove = new MySqlCommand("DELETE FROM merurin_attendance_reward_config WHERE day_index=28", db);
        Assert.Equal(1, await remove.ExecuteNonQueryAsync());
        try
        {
            using var preview = await client.GetAsync(Page);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, preview.StatusCode);
            using var claim = await client.PostAsJsonAsync(Page + "/claim", new { serviceDay = Day(initial) });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, claim.StatusCode);
            Assert.Equal("attendance_config_invalid", (await claim.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
            Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM merurin_attendance_claim WHERE player_id=@p", player));
            Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='leif'", player));
            Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='attendance.merurin.claim'", player));
        }
        finally
        {
            var last = initial.GetProperty("rewards")[27];
            using var restore = new MySqlCommand("INSERT INTO merurin_attendance_reward_config(day_index,item_id,quantity) VALUES(28,@item,@amount)", db);
            restore.Parameters.AddWithValue("@item", last.GetProperty("itemId").GetString());
            restore.Parameters.AddWithValue("@amount", last.GetProperty("quantity").GetInt32());
            await restore.ExecuteNonQueryAsync();
        }
    }

    // 无参数，返回 Task。核验 28 格奖励与实际流水、重复登录、跨日及周期切换。
    [MySqlFact]
    public async Task ClaimsAreIsolatedAndIdempotentAcrossDailyResetGapsAndCalendarCycles()
    {
        await using var fixture = await SocialFixture.Create();
        var clock = new TestClock { Now = new DateTimeOffset(2026, 11, 29, 18, 59, 59, TimeSpan.Zero) };
        await using var factory = fixture.Factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        var (guest, player) = await fixture.Guest();
        using var session = guest;
        using var client = factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Page)).StatusCode);
        client.DefaultRequestHeaders.Authorization = session.DefaultRequestHeaders.Authorization;
        var initial = await SocialFixture.Get(client, Page);
        Assert.Equal("2026-11-28", Day(initial));
        Assert.True(initial.GetProperty("canClaim").GetBoolean());
        var rewards = initial.GetProperty("rewards");
        Assert.Equal(28, rewards.GetArrayLength());
        Assert.Equal("被誉为神之点心的天上食材。可换取各种入场券。", rewards[0].GetProperty("description").GetString());
        Assert.Equal("4-5★神器召唤券", rewards[13].GetProperty("name").GetString());
        Assert.Equal("可随机召唤1名4-5★英雄。", rewards[20].GetProperty("description").GetString());
        Assert.Equal(0, await fixture.Count("""
            SELECT COUNT(*) FROM merurin_attendance_item_config m
            JOIN hero_growth_item_config g ON m.item_id=g.item_id
            WHERE @p IS NOT NULL AND (m.description<>g.description OR m.display_name<>g.display_name)
            """,player));
        Assert.Equal(Enumerable.Range(1, 28), rewards.EnumerateArray().Select(r => r.GetProperty("day").GetInt32()));
        (string Id, int Quantity)[] expected =
        [
            ("leif",4), ("gold",400_000), ("ma_est4e",6), ("bookmarks",20), ("ma_moragora1",3), ("skystones",200), ("ma_elemental_2",8),
            ("leif",4), ("gold",400_000), ("ma_est4e",6), ("mysticMedals",100), ("ma_moragora1",3), ("skystones",200), ("sp_artibox_3",2),
            ("leif",4), ("gold",400_000), ("ma_est4e",6), ("bookmarks",20), ("ma_moragora1",3), ("skystones",200), ("sp_herobox_3",2),
            ("leif",4), ("gold",400_000), ("ma_est4e",6), ("mysticMedals",100), ("ma_moragora1",3), ("skystones",200), ("galaxyBookmarks",10)
        ];
        Assert.Equal(expected, rewards.EnumerateArray().Select(r => (r.GetProperty("itemId").GetString()!, r.GetProperty("quantity").GetInt32())));
        var first = await Task.WhenAll(Claim(initial), Claim(initial), Claim(initial));
        Assert.All(first, p => AssertProgress(p, 1, 1, 1));
        Assert.Equal(4, await fixture.Count("SELECT balance FROM inventory_artifact_material WHERE player_id=@p AND material_id='leif'", player));
        Assert.Equal(1, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='attendance.merurin.claim'", player));
        var (other, _) = await fixture.Guest();
        using var otherSession = other;
        using var second = factory.CreateClient();
        second.DefaultRequestHeaders.Authorization = other.DefaultRequestHeaders.Authorization;
        Assert.True((await SocialFixture.Get(second, Page)).GetProperty("canClaim").GetBoolean());
        clock.Now = clock.Now.AddSeconds(1);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(Page + "/claim", new { serviceDay = Day(initial) })).StatusCode);
        var next = await SocialFixture.Get(client, Page);
        Assert.Equal("2026-11-29", Day(next));
        AssertProgress(await Claim(next), 1, 2, 2);
        clock.Now = clock.Now.AddDays(3);
        AssertProgress(await Claim(await SocialFixture.Get(client, Page)), 1, 3, 1);
        for (int i = 4; i <= 28; ++i)
        {
            clock.Now = clock.Now.AddDays(1);
            AssertProgress(await Claim(await SocialFixture.Get(client, Page)), 1, i, i - 2);
        }
        Assert.False((await SocialFixture.Get(client, Page)).GetProperty("canClaim").GetBoolean());
        Assert.Equal(12, await fixture.Count("SELECT SUM(delta) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='ma_moragora1'", player));
        Assert.Equal(1_600_000, await fixture.Count("SELECT SUM(delta) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='gold'", player));
        Assert.Equal(800, await fixture.Count("SELECT SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND operation_id LIKE 'merurin-%' AND currency='skystones'", player));
        Assert.Equal(10, await fixture.Count("SELECT SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND operation_id LIKE 'merurin-%' AND currency='galaxy_bookmarks'", player));
        clock.Now = clock.Now.AddDays(1);
        var freshCycle = await SocialFixture.Get(client, Page);
        Assert.Equal(2, freshCycle.GetProperty("cycle").GetInt32());
        Assert.Equal(0, freshCycle.GetProperty("claimedDays").GetInt32());
        AssertProgress(await Claim(freshCycle), 2, 1, 27);
        Assert.Equal(29, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='attendance.merurin.claim'", player));

        // JsonElement before 为上次读取的日历。返回 Task<JsonElement>，包含签到完成后的日历快照。
        Task<JsonElement> Claim(JsonElement before) =>
            SocialFixture.Post(client, Page + "/claim", new { serviceDay = Day(before) });
    }

    [MySqlFact]
    public async Task OverflowKeepsTheDayAvailableAndRollsBackAllGrantWrites()
    {
        await using var fixture = await SocialFixture.Create();
        var (account, player) = await fixture.Guest();
        using var client = account;
        var page = await SocialFixture.Get(client, Page);
        await InventoryTests.Read(client, default);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var full = new MySqlCommand("""
            INSERT INTO inventory_artifact_material(player_id,realm_id,material_id,balance)
            VALUES(@p,@realm,'leif',1000000000)
            """, db);
        full.Parameters.AddWithValue("@p", player);
        full.Parameters.AddWithValue("@realm", AstralOath.Server.Entry.EntryEndpoints.RealmId);
        await full.ExecuteNonQueryAsync();
        using var denied = await client.PostAsJsonAsync(Page + "/claim", new { serviceDay = Day(page) });
        Assert.Equal(HttpStatusCode.Conflict, denied.StatusCode);
        Assert.True((await SocialFixture.Get(client, Page)).GetProperty("canClaim").GetBoolean());
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM merurin_attendance_claim WHERE player_id=@p", player));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='leif'", player));
        Assert.Equal(0, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='attendance.merurin.claim'", player));
    }

    private static string Day(JsonElement page) => page.GetProperty("serviceDay").GetString()!;

    private static void AssertProgress(JsonElement page, int cycle, int claimed, int consecutive)
    {
        Assert.Equal(cycle, page.GetProperty("cycle").GetInt32());
        Assert.Equal(claimed, page.GetProperty("claimedDays").GetInt32());
        Assert.Equal(consecutive, page.GetProperty("consecutiveDays").GetInt32());
        Assert.False(page.GetProperty("canClaim").GetBoolean());
    }

    private sealed class TestClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
