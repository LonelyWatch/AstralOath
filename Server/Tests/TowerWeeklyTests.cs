using AstralOath.Server.ArenaTower;
using AstralOath.Server.Mail;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using Xunit;

// 与会启动全服投递器的邮件用例隔离，防止模拟跨周重启时其他宿主抢先处理同一期批次。
[Collection("Daily quest accounts")]
public sealed class TowerWeeklyTests
{
    [MySqlFact]
    public async Task WeeklyPayoutCatchesUpOfflineOnceAndUsesOnlyClearsBeforeEachCutoff()
    {
        await using var f = await SocialFixture.Create();
        var services = f.Factory.Services;
        var worker = Assert.Single(services.GetServices<IHostedService>().OfType<TowerWeekly>());
        var mail = services.GetRequiredService<MailStore>();
        var first = new DateTimeOffset(2010, 1, 4, 3, 0, 0, TimeSpan.FromHours(8));
        var (c, id) = await f.Guest(); using var client = c;
        var (other, later) = await f.Guest(); using var next = other;
        var (g, guest) = await f.Guest(); using var unregistered = g;
        await ArenaTowerTests.SeedHistoricalClears(id, 1, 20);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var seed = new MySqlCommand("""
            INSERT INTO player_realm_membership(realm_id,player_id,first_entered_at,last_entered_at,registered)
            VALUES ('undying-memory',@p,@before,@before,TRUE), ('undying-memory',@later,@cutoff,@cutoff,TRUE),
                   ('undying-memory',@guest,@before,@before,FALSE)
            ON DUPLICATE KEY UPDATE first_entered_at=IF(player_id=@later,@cutoff,@before),registered=player_id<>@guest;
            UPDATE arena_tower_clear SET cleared_at=IF(stage=20,@cutoff,@before) WHERE player_id=@p;
            """, db);
        seed.Parameters.AddWithValue("@p", id);
        seed.Parameters.AddWithValue("@later", later);
        seed.Parameters.AddWithValue("@guest", guest);
        seed.Parameters.AddWithValue("@before", first.UtcDateTime.AddSeconds(-1));
        seed.Parameters.AddWithValue("@cutoff", first.UtcDateTime);
        await seed.ExecuteNonQueryAsync();

        async Task<MailItem[]> Inbox(string player) =>
            (await mail.ReadPage(player, false, null, 100, default)).Items.Where(x => x.TemplateId == "towerWeekly").ToArray();
        try
        {
            Assert.Equal(first, await worker.Settle(first, first.AddTicks(-1), default));
            await mail.ProcessPending(default);
            Assert.Empty(await Inbox(id));
            await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => worker.Settle(first, first.ToUniversalTime(), default)));
            await mail.ProcessPending(default);
            Assert.Empty(await Inbox(later));
            var letter = Assert.Single(await Inbox(id));
            AssertRewards(letter, 150, 25);
            var input = new MailClaimInput(SocialFixture.Id(), letter.DeliveryId);
            await mail.Claim(id, input, default);
            await mail.Claim(id, input, default);
            Assert.Equal(150, await f.Count("SELECT skystones FROM summon_wallet_materials WHERE player_id=@p", id));
            Assert.Equal(25, await f.Count("SELECT mystic_medals FROM summon_wallet_materials WHERE player_id=@p", id));

            // All 100 slots are occupied when the next two settlements are published.
            using var fill = new MySqlCommand("""
                INSERT INTO mail_delivery(delivery_id,realm_id,player_id,batch_id,delivered_at,expires_at,frozen)
                WITH RECURSIVE copies(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM copies WHERE n<100)
                SELECT REPLACE(UUID(),'-',''),realm_id,@later,REPLACE(UUID(),'-',''),delivered_at,expires_at,
                       JSON_SET(frozen,'$.templateId','fixture')
                FROM mail_delivery JOIN copies WHERE delivery_id=@id
                """, db);
            fill.Parameters.AddWithValue("@id", letter.DeliveryId);
            fill.Parameters.AddWithValue("@later", later);
            Assert.Equal(100, await fill.ExecuteNonQueryAsync());
            await using var restart = f.Restart();
            var resumed = Assert.Single(restart.Services.GetServices<IHostedService>().OfType<TowerWeekly>());
            Assert.Equal(first.AddDays(21), await resumed.Settle(first, first.AddDays(15), default));
            await worker.Settle(first, first.AddDays(15), default);
            await mail.ProcessPending(default);
            var due = await Inbox(id);
            Assert.Equal(2, due.Length);
            Assert.All(due, item => AssertRewards(item, 165, 28));
            Assert.Empty(await Inbox(guest));
            Assert.Empty(await Inbox(later));
            var full = await mail.ReadPage(later, false, null, 100, default);
            await mail.ClaimAll(later, new MailClaimAllInput(SocialFixture.Id(), [full.Items[0].DeliveryId]), default);
            await mail.ProcessPending(default);
            Assert.Single(await Inbox(later));
            using var expire = new MySqlCommand("UPDATE mail_delivery SET expires_at=UTC_TIMESTAMP(6) WHERE delivery_id=@id", db);
            expire.Parameters.AddWithValue("@id", full.Items[1].DeliveryId);
            Assert.Equal(1, await expire.ExecuteNonQueryAsync());
            await mail.ReadSummary(later, default, activeSession: false);
            await mail.ProcessPending(default);
            var recovered = await Inbox(later);
            Assert.Equal(2, recovered.Length);
            Assert.All(recovered, item => AssertRewards(item, 150, 25));
        }
        finally
        {
            foreach (var rank in services.GetRequiredService<TowerCatalog>().Ranks.Take(2))
            for (int i = 0; i < 3; i++)
            {
                using var clean = new MySqlCommand("""
                    DELETE FROM mail_batch_target WHERE batch_id=@batch;
                    DELETE FROM mail_batch WHERE batch_id=@batch;
                    DELETE FROM mail_preview_recipient WHERE preview_id=@batch;
                    DELETE FROM mail_preview WHERE preview_id=@batch;
                    """, db);
                clean.Parameters.AddWithValue("@batch", TowerWeekly.BatchId(first.AddDays(i * 7), rank));
                await clean.ExecuteNonQueryAsync();
            }
        }
    }

    private static void AssertRewards(MailItem item, int stones, int medals)
    {
        Assert.True(item.BulkEligible);
        Assert.Equal(2, item.Rewards.Length);
        Assert.Contains(item.Rewards, r => r.Key == "skystones" && r.Quantity == stones);
        Assert.Contains(item.Rewards, r => r.Key == "mysticMedals" && r.Quantity == medals);
    }
}
