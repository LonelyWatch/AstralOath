using System.Text.Json;
using Xunit;

public sealed partial class DungeonHttpTests
{
    // 无参数。返回 Task，完成时验证实际开战和已成交扫荡按玩家、区服及副本类型更新最近关卡，查看和重试不改变记录。
    [MySqlFact]
    public async Task RecentStageTracksStartsAndSweepsPerOwnerRealmAndType()
    {
        await using var f = await Fixture.Create();
        await f.UseWaves();
        var (client, owner, heroes) = await f.Player();
        using var player = client;
        var (other, _, _) = await f.Player();
        using var stranger = other;
        // JsonElement page 是目录响应，返回 string[] 最近关卡编号，按编号排序仅用于比较。
        static string[] Recent(JsonElement page) => page.GetProperty("stages").EnumerateArray()
            .Where(s => s.TryGetProperty("recent", out var flag) && flag.GetBoolean())
            .Select(s => s.GetProperty("id").GetString()!).Order(StringComparer.Ordinal).ToArray();

        await SocialFixture.Get(player, Api + "/stages/gold_1");
        var page = await SocialFixture.Get(player, Api);
        Assert.Empty(Recent(page));
        var input = new { requestId = SocialFixture.Id(), count = 1, revision = page.GetProperty("revision").GetUInt64() };
        await RejectSweep(player, SweepGold, input, "dungeon_sweep_locked");
        Assert.Empty(Recent(await SocialFixture.Get(player, Api)));

        await SweepAttempt(player, heroes, "gold_1");
        Assert.Equal(["gold_1"], Recent(await SocialFixture.Get(player, Api)));
        await SweepAttempt(player, heroes, "gold_starter", abandon: true);
        var start = await PostWithBody(player, Api + "/stages/equipment_1/start",
            new { requestId = SocialFixture.Id(), heroInstanceIds = heroes });
        Assert.Equal(["equipment_1", "gold_starter"], Recent(await SocialFixture.Get(player, Api)));
        await Win(player, start.GetProperty("roomId").GetString()!, start.GetProperty("contentHash").GetString()!,
            start.GetProperty("opening").GetProperty("snapshot"));
        await PostWithBody(player, SweepGold, input);
        page = await SocialFixture.Get(player, Api);
        Assert.Equal(["equipment_1", "gold_1"], Recent(page));
        AssertProgress(page, "gold_1", 1, true, true);
        AssertProgress(page, "gold_starter", 0, false, false);
        await SweepAttempt(player, heroes, "gold_starter");
        await PostWithBody(player, SweepGold, input);
        await f.Execute("""
            INSERT INTO dungeon_sweep(player_id,realm_id,request_id,receipt,created_at)
            VALUES(@player,'other-realm',@id,JSON_OBJECT('stageId','gold_1'),UTC_TIMESTAMP(6) + INTERVAL 1 DAY)
            """, ("@player", owner), ("@id", SocialFixture.Id()));
        Assert.Equal(["equipment_1", "gold_starter"], Recent(await SocialFixture.Get(player, Api)));
        Assert.Empty(Recent(await SocialFixture.Get(stranger, Api)));
    }
}
