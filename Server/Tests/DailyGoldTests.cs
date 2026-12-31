using System.Text.Json;
using Xunit;

public sealed partial class DungeonHttpTests
{
    /// <summary>无参数，返回 Task。验证三胜解锁后每日任务只发固定金币，存量加成只影响有效期内的新结算。</summary>
    [MySqlFact]
    public async Task DailyMailPaysFlatGoldAndOnlyAnExistingBoostAffectsLaterSettlements()
    {
        await using var f = await Fixture.Create();
        using var client = f.Social.Factory.CreateBattleClient();
        await using var account = await DailyQuestTests.Register(f.Social.Factory, client);
        await DailyQuestTests.Enter(client);
        var heroes = InventoryTests.AssertStarters(await InventoryTests.Read(client, default));
        await SetRankTen(f, account.Id);
        long before = await f.Balance(account.Id, "gold");
        await SweepAttempt(client, heroes);
        Assert.Equal(before + 10000, await f.Balance(account.Id, "gold"));

        var mail = Assert.Single((await SocialFixture.Get(client, "/api/mail/inbox")).GetProperty("items").EnumerateArray(),
            item => item.GetProperty("templateId").GetString() == "dailyQuest");
        await SocialFixture.Post(client, "/api/mail/claim",
            new { requestId = SocialFixture.Id(), deliveryId = mail.GetProperty("deliveryId").GetString() });
        long claimed = before + 10000 + 300000;
        Assert.Equal(claimed, await f.Balance(account.Id, "gold"));
        await SweepAttempt(client, heroes);
        Assert.Equal(claimed + 10000, await f.Balance(account.Id, "gold"));
        await SweepAttempt(client, heroes);
        Assert.Equal(claimed + 20000, await f.Balance(account.Id, "gold"));

        // Previously activated boosts still apply to new settlements until they expire.
        await f.Execute("""
            INSERT INTO daily_gold_boost(player_id,realm_id,expires_at)
            VALUES(@player,@realm,UTC_TIMESTAMP(6) + INTERVAL 1 HOUR)
            """, ("@player", account.Id));

        var page = await SocialFixture.Get(client, Api);
        ulong revision = page.GetProperty("revision").GetUInt64();
        var sweep = new { requestId = SocialFixture.Id(), count = 2, revision };
        Assert.Equal(22000, Quantity(await SocialFixture.Post(client, SweepGold, sweep)));
        await f.Execute("UPDATE daily_gold_boost SET expires_at=UTC_TIMESTAMP(6) - INTERVAL 1 SECOND WHERE player_id=@player",
            ("@player", account.Id));
        Assert.Equal(22000, Quantity(await SocialFixture.Post(client, SweepGold, sweep)));
        Assert.Equal(10000, Quantity(await SocialFixture.Post(client, SweepGold, new { requestId = SocialFixture.Id(), count = 1, revision })));
        Assert.Equal(claimed + 20000 + 22000 + 10000, await f.Balance(account.Id, "gold"));

        static int Quantity(JsonElement receipt) => receipt.GetProperty("rewards").GetProperty("materials")
            .EnumerateArray().Single(r => r.GetProperty("id").GetString() == "gold").GetProperty("quantity").GetInt32();
    }
}
