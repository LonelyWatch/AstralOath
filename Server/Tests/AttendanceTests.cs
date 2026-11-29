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
        Assert.Equal(Enumerable.Range(1, 28), rewards.EnumerateArray().Select(r => r.GetProperty("day").GetInt32()));
        var first = await Task.WhenAll(Claim(initial), Claim(initial), Claim(initial));
        Assert.All(first, p => AssertProgress(p, 1, 1, 1));
        Assert.Equal(2, await fixture.Count("SELECT balance FROM inventory_artifact_material WHERE player_id=@p AND material_id='leif'", player));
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
        Assert.Equal(400000, await fixture.Count("SELECT SUM(delta) FROM inventory_artifact_material_entry WHERE player_id=@p AND material_id='gold'", player));
        Assert.Equal(400, await fixture.Count("SELECT SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND operation_id LIKE 'merurin-%' AND currency='skystones'", player));
        Assert.Equal(5, await fixture.Count("SELECT SUM(amount) FROM summon_wallet_entry WHERE player_id=@p AND operation_id LIKE 'merurin-%' AND currency='galaxy_bookmarks'", player));
        clock.Now = clock.Now.AddDays(1);
        var freshCycle = await SocialFixture.Get(client, Page);
        Assert.Equal(2, freshCycle.GetProperty("cycle").GetInt32());
        Assert.Equal(0, freshCycle.GetProperty("claimedDays").GetInt32());
        AssertProgress(await Claim(freshCycle), 2, 1, 27);
        Assert.Equal(29, await fixture.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='attendance.merurin.claim'", player));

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
