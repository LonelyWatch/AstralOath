using System.Net;
using System.Net.Http.Json;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class ArenaTowerQuickTests
{
    [Theory]
    [InlineData(1, BattleOutcome.AllyVictory)]
    [InlineData(100, BattleOutcome.EnemyVictory)]
    public void QuickCommandsProduceRealReplayableWinsAndLosses(int stage, BattleOutcome expected)
    {
        var tower = new TowerCatalog();
        var attackers = new[] { "c1001", "c1005", "c1062" }.Select((hero,i) =>
            new TowerHero("starter-" + i, hero, i + 1, 1, i == 0 ? 3 : 4, 0, null, 0, [])).ToArray();
        var fight = tower.CreateRoom("test-quick", 1, attackers, tower.Stage(stage));
        var replay = tower.CreateRoom("test-quick", 1, attackers, tower.Stage(stage));
        var commands = TowerStore.ResolveQuickTurns(tower, fight, default);
        foreach (var command in commands)
        {
            Assert.True(command.IsValid());
            Assert.Equal(BattleCommandStatus.Accepted, replay.Submit(BattleSide.Ally, command)?.Status);
        }
        var result = fight.Read(0).Snapshot;
        Assert.Equal(expected, result.Outcome);
        Assert.Equal(result.Outcome, replay.Read(0).Snapshot.Outcome);
        Assert.Equal(result.LastEventSequence, replay.Read(0).Snapshot.LastEventSequence);
    }

    [MySqlFact]
    public async Task RetriedQuickFightConsumesOneFlagPaysOnceAndRestoresAfterRestart()
    {
        const string tower = "/api/arena/tower";
        await using var f = await SocialFixture.Create();
        var (c,playerId) = await f.Guest();
        using var player = c;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        var body = new { requestId = SocialFixture.Id(), heroInstanceIds = ids };
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync(tower + "/stages/2/quick", body)).StatusCode);
        var url = tower + "/stages/1/quick";
        var receipts = await Task.WhenAll(SocialFixture.Post(player, url, body), SocialFixture.Post(player, url, body));
        Assert.Equal(receipts[0].GetRawText(), receipts[1].GetRawText());
        string battleId = receipts[0].GetProperty("battleId").GetString()!;
        Assert.True(receipts[0].GetProperty("firstClear").GetBoolean());
        Assert.Equal(1, receipts[0].GetProperty("outcome").GetInt32());
        int reward = receipts[0].GetProperty("reward").GetInt32();
        Assert.True(reward > 0);
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync(tower + "/stages/1/challenge",body)).StatusCode);
        Assert.True(await f.Count("SELECT COUNT(*) FROM arena_tower_command c JOIN arena_tower_battle b ON b.id=c.battle_id WHERE b.player_id=@p", playerId)>0);
        await using var restart = f.Restart();
        using var client = restart.CreateClient();
        client.DefaultRequestHeaders.Authorization = player.DefaultRequestHeaders.Authorization;
        Assert.Equal(receipts[0].GetRawText(), (await SocialFixture.Post(client,url,body)).GetRawText());
        var restored = (await SocialFixture.Get(client,tower+"/battles/"+battleId)).GetProperty("snapshot");
        Assert.Equal(1, restored.GetProperty("outcome").GetInt32());
        var page = await SocialFixture.Get(client,tower);
        Assert.Equal(4,page.GetProperty("flags").GetInt32());
        Assert.Equal(2,page.GetProperty("currentStage").GetInt32());
        Assert.Equal(1,page.GetProperty("winStreak").GetInt32());
        Assert.Equal(reward,page.GetProperty("conquestPoints").GetInt32());
    }
}
