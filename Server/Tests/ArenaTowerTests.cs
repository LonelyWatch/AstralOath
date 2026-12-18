using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class ArenaTowerTests
{
    private const string Tower = "/api/arena/tower";

    [Theory]
    [InlineData(1)]
    [InlineData(44)]
    public void OpeningEnemyActionsIncludeTheirStartingFormationUntilTheFirstPlayerCommand(int level)
    {
        var tower = new TowerCatalog();
        int[] slots = [1, 3, 4];
        var attackers = new[] { "c1001", "c1005", "c1062" }.Select((hero, i) =>
            new TowerHero("starter-" + i, hero, slots[i], level, level == 44 ? 5 : i == 0 ? 3 : 4, 0, null, 0, [])).ToArray();
        var gear = new[] { new EquipmentPiece("speed", new EquipmentStat("attack", 40),
            [new EquipmentStat("health", 166), new EquipmentStat("defense", 24), new EquipmentStat("speed", 3)]) };
        var defenders = new[] { ("c1002", 5), ("c1047", 5), ("c1022", 5), ("c1039", 5) }
            .Select(h => new TowerDefender(h.Item1, h.Item2, 0, gear)).ToArray();
        var room = tower.CreateRoom("opening-actions", 791, attackers, new TowerStage(1, 17, 0, defenders));
        var update = room.Read(0);
        var wire = JsonSerializer.SerializeToElement(update, TowerCatalog.Json);
        Assert.True(wire.TryGetProperty("openingSnapshot", out var opening), "The player must see the NPCs' first actions from their starting positions.");
        Assert.Equal((int)BattleOutcome.InProgress, opening.GetProperty("outcome").GetInt32());
        var allies = opening.GetProperty("units").EnumerateArray().Where(u => u.GetProperty("slot").GetProperty("side").GetInt32() == 0).ToArray();
        Assert.Equal(slots, allies.Select(u => u.GetProperty("slot").GetProperty("position").GetInt32()).Order());
        Assert.All(allies, u => Assert.True(u.GetProperty("isAlive").GetBoolean()));
        var cursor = opening.GetProperty("lastEventSequence").GetUInt64();
        var events = update.Events.Where(e => e.Sequence > cursor).ToArray();
        Assert.Equal(Enumerable.Range(1, events.Length).Select(i => cursor + (ulong)i), events.Select(e => e.Sequence));
        Assert.Contains(events, e => e.Kind == BattleFlowEventKind.Action);
        Assert.Equal(update.Snapshot.LastEventSequence, events[^1].Sequence);
        var reconnect = JsonSerializer.SerializeToElement(room.Read(update.Snapshot.LastEventSequence), TowerCatalog.Json);
        Assert.Empty(reconnect.GetProperty("events").EnumerateArray());
        foreach (var unit in reconnect.GetProperty("snapshot").GetProperty("units").EnumerateArray())
        {
            string id = unit.GetProperty("instanceId").GetString()!;
            var stats = unit.GetProperty("contribution");
            Assert.Equal(events.Where(e => e.Kind == BattleFlowEventKind.Damage && e.SourceId == id).Sum(e => (long)e.Amount), stats.GetProperty("damage").GetInt64());
            Assert.Equal(events.Where(e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == id).Sum(e => (long)e.Amount), stats.GetProperty("damageTaken").GetInt64());
            Assert.Equal(events.Count(e => e.Kind == BattleFlowEventKind.UnitDefeated && e.SourceId == id), stats.GetProperty("kills").GetInt32());
        }
        Assert.False(JsonSerializer.SerializeToElement(room.Read(events[0].Sequence), TowerCatalog.Json).TryGetProperty("openingSnapshot", out _));
        if (level == 1)
        {
            Assert.Equal(BattleOutcome.EnemyVictory, update.Snapshot.Outcome);
            Assert.Contains(events, e => e.Kind == BattleFlowEventKind.UnitDefeated);
            return;
        }
        var policy = new BattleAiPolicy(ArenaBattleCatalog.ReadEmbeddedCatalog().Item1);
        var choice = policy.ChooseAction(update.Snapshot);
        Assert.NotNull(choice);
        var reply = room.Submit(BattleSide.Ally, new BattlePreviewCommand(update.Snapshot.RulesVersion,
            update.Snapshot.LastCommandSequence + 1, "first", update.Snapshot.CurrentActorId,
            choice.SkillId, choice.TargetId, choice.UseSoulBurn, tower.RulesHash));
        Assert.Equal(BattleCommandStatus.Accepted, reply?.Status);
        Assert.False(JsonSerializer.SerializeToElement(room.Read(0), TowerCatalog.Json).TryGetProperty("openingSnapshot", out _));
    }

    [Fact]
    public void FullyEquippedTowerHasFourDistinctHeroesAndNoBrokenSets()
    {
        var tower = new TowerCatalog();
        Assert.Equal(1, tower.Stage(1).Level);
        Assert.Equal(60, tower.Stage(100).Level);
        var sets = new HashSet<string>();
        var (data, _) = ArenaBattleCatalog.ReadEmbeddedCatalog();
        var skills = data.skills.ToLookup(s => s.heroId);
        var presets = data.growthPresets.ToDictionary(preset => preset.id, preset => preset.nativeStars);
        var native = data.heroes.ToDictionary(hero => hero.id, hero => presets[hero.growthPresetId]);
        var ranks = data.enhancements.GroupBy(s => s.skillId).ToDictionary(g => g.Key, g => g.Max(s => s.step));
        foreach (var stage in tower.Stages)
        {
            Assert.Equal(4, stage.HeroIds.Distinct().Count());
            Assert.True(stage.Stage == 1 || stage.Level >= tower.Stage(stage.Stage - 1).Level);
            foreach (var defender in stage.Defenders)
            {
                Assert.Equal(Math.Max((stage.Level + 9) / 10, native[defender.HeroId]), defender.Stars);
                Assert.Equal(stage.Level / 10, defender.Awakenings);
                Assert.Equal(6, defender.Equipment.Length);
                Assert.Equal(15, defender.Enhance);
                Assert.InRange(defender.ItemLevel, 1, 85);
                foreach (var skill in skills[defender.HeroId].Where(s => ranks.ContainsKey(s.id)))
                    Assert.Equal(ranks[skill.id], defender.SkillRanks![skill.id]);
                var active = EquipmentStatCalculator.ActiveSets(defender.Equipment);
                Assert.Equal(6, active.Sum(set => set.Value * EquipmentSets.Pieces(set.Key)));
                sets.UnionWith(active.Keys);
            }
        }
        Assert.Contains("counter", sets);
        Assert.Contains("penetration", sets);
        Assert.Contains("protection", sets);
        Assert.Contains("c1112", tower.Stages.SelectMany(s => s.HeroIds));
    }

    [Fact]
    public void StartingRosterCanClearTheFirstStageWithNoGearAtLevelOne()
    {
        var tower = new TowerCatalog();
        var (catalog, _) = ArenaBattleCatalog.ReadEmbeddedCatalog();
        var policy = new BattleAiPolicy(catalog);
        var attackers = new[] { "c1001", "c1005", "c1062" }.Select((hero, i) =>
            new TowerHero("starter-" + i, hero, i + 1, 1, i == 0 ? 3 : 4, 0, null, 0, [])).ToArray();
        var first = tower.Stage(1);
        for (ulong seed = 1; seed <= 10; seed++)
        {
            var room = tower.CreateRoom($"newcomer-{first.Stage}-{seed}", seed, attackers, first);
            var snapshot = room.Read(0).Snapshot;
            for (int turn = 0; turn < 100 && snapshot.Outcome == BattleOutcome.InProgress; turn++)
            {
                var action = policy.ChooseAction(snapshot);
                Assert.NotNull(action);
                var reply = room.Submit(BattleSide.Ally, new BattlePreviewCommand(snapshot.RulesVersion,
                    snapshot.LastCommandSequence + 1, "action-" + turn, snapshot.CurrentActorId, action.SkillId,
                    action.TargetId, action.UseSoulBurn, tower.RulesHash));
                Assert.Equal(BattleCommandStatus.Accepted, reply?.Status);
                snapshot = reply!.Snapshot;
            }
            Assert.True(snapshot.Outcome == BattleOutcome.AllyVictory, $"Stage {first.Stage} seed {seed}: {snapshot.Outcome}");
        }
        foreach (var stage in tower.Stages)
        {
            var opening = tower.CreateRoom("opening-" + stage.Stage, 1, attackers, stage).Read(0).Snapshot;
            Assert.Equal(stage.HeroIds.Length, opening.Units.Count(unit => unit.Slot.Side == BattleSide.Enemy));
        }
        Assert.Equal("master", tower.Rank(54));
        Assert.Equal("challenger", tower.Rank(55));
        Assert.Equal("legend", tower.Rank(100));
    }

    [MySqlFact]
    public async Task FirstStageCanStartWithStartersAndOtherPlayersCannotReadOrSkipIt()
    {
        await using var f = await SocialFixture.Create();
        var (first, _) = await f.Guest(); using var player = first;
        var (second, _) = await f.Guest(); using var other = second;
        var list = await SocialFixture.Get(player, Tower);
        Assert.Equal(1, list.GetProperty("currentStage").GetInt32());
        Assert.Equal(100, list.GetProperty("stages").GetArrayLength());
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        var body = new { requestId = SocialFixture.Id(), heroInstanceIds = new[] { ids[0], "", ids[1], ids[2] } };
        Assert.Equal(HttpStatusCode.NotFound, (await player.PostAsJsonAsync(Tower + "/stages/1/quick", body)).StatusCode);
        Assert.Equal(list.GetProperty("flags").GetInt32(), (await SocialFixture.Get(player, Tower)).GetProperty("flags").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsJsonAsync(Tower + "/stages/2/challenge", body)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(Tower + "/stages/1/challenge", body)).StatusCode);
        var opening = await SocialFixture.Post(player, Tower + "/stages/1/challenge", body);
        var room = opening.GetProperty("roomId").GetString();
        Assert.Equal(room, (await SocialFixture.Post(player, Tower + "/stages/1/challenge", body)).GetProperty("roomId").GetString());
        string path = Tower + "/battles/" + room;
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(path)).StatusCode);
        await using var restart = f.Restart();
        using var client = restart.CreateBattleClient();
        client.DefaultRequestHeaders.Authorization = player.DefaultRequestHeaders.Authorization;
        var snapshot = (await SocialFixture.Get(client, path)).GetProperty("snapshot");
        Assert.Equal(room, snapshot.GetProperty("battleId").GetString());
        var allies = snapshot.GetProperty("units").EnumerateArray().Select(u => u.GetProperty("slot"))
            .Where(s => s.GetProperty("side").GetInt32() == (int)BattleSide.Ally);
        Assert.Equal(new[] { 1, 3, 4 }, allies.Select(s => s.GetProperty("position").GetInt32()).Order());
        Assert.Equal(list.GetProperty("flags").GetInt32() - 1, (await SocialFixture.Get(client, Tower)).GetProperty("flags").GetInt32());
        Assert.Equal(list.GetProperty("stages")[0].GetProperty("heroIds").GetArrayLength(), snapshot.GetProperty("units").EnumerateArray().Count(u => u.GetProperty("slot").GetProperty("side").GetInt32() == (int)BattleSide.Enemy));
    }

    [MySqlFact]
    public async Task ConcurrentFirstWinsFreezeOneFormationAndPayOnlyOnce()
    {
        await using var f = await SocialFixture.Create();
        var (c, playerId) = await f.Guest(); using var player = c;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        // Bring two real account instances to level 60 so a seed or miss cannot decide the fixture.
        await using (var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")))
        {
            await db.OpenAsync();
            using var q = new MySqlCommand("UPDATE inventory_hero SET stars=6,level=60 WHERE player_id=@player", db);
            q.Parameters.AddWithValue("@player", playerId);
            await q.ExecuteNonQueryAsync();
        }
        var formations = new[] { new[] { ids[0] }, new[] { ids[1], ids[0] } };
        var initial = await SocialFixture.Get(player, Tower);
        int reward = initial.GetProperty("stages")[0].GetProperty("reward").GetInt32();
        var invitations = await Task.WhenAll(formations.Select(team => SocialFixture.Post(player, Tower + "/stages/1/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = team })));
        await Task.WhenAll(invitations.Select(Win));
        long points = await f.Count("SELECT balance FROM arena_tower_wallet WHERE player_id=@p AND currency_id='conquest_point'", playerId);
        Assert.Equal(reward, points);
        var state = await SocialFixture.Get(player, Tower);
        Assert.Equal(2,state.GetProperty("winStreak").GetInt32());
        Assert.Equal(3,state.GetProperty("flags").GetInt32());
        await using var rankDb = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await rankDb.OpenAsync();
        var accountRules = await AstralOath.Server.Entry.PlayerRank.Read(rankDb, null, default);
        var xp=accountRules.VictoryExperience(1,true)+accountRules.VictoryExperience(1,false);
        Assert.Equal(xp,await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@p",playerId));
        Assert.Equal(accountRules.Level(xp),state.GetProperty("playerRank").GetInt32());
        Assert.Equal(1, state.GetProperty("highestCleared").GetInt32());
        Assert.Equal(2, state.GetProperty("currentStage").GetInt32());
        var record = await SocialFixture.Get(player, Tower + "/stages/1/clear-team");
        Assert.Equal(initial.GetProperty("stages")[0].GetProperty("heroIds").EnumerateArray().Select(v => v.GetString()), record.GetProperty("defenderHeroIds").EnumerateArray().Select(id => id.GetString()));
        string[] frozen = record.GetProperty("heroes").EnumerateArray().Select(h => h.GetProperty("instanceId").GetString()!).ToArray();
        Assert.Contains(formations, team => team.SequenceEqual(frozen));
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM arena_tower_clear WHERE player_id=@p", playerId));
        var repeat = await SocialFixture.Post(player, Tower + "/stages/1/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = formations.First(v => !frozen.SequenceEqual(v)) });
        await Win(repeat);
        Assert.Equal(record.GetRawText(), (await SocialFixture.Get(player, Tower + "/stages/1/clear-team")).GetRawText());

        async Task Win(JsonElement invite)
        {
            var snapshot = invite.GetProperty("opening").GetProperty("snapshot");
            string room = invite.GetProperty("roomId").GetString()!;
            for (int turn = 0; turn < 40 && snapshot.GetProperty("outcome").GetInt32() == 0; turn++)
            {
                string actor = snapshot.GetProperty("currentActorId").GetString()!;
                var units = snapshot.GetProperty("units").EnumerateArray().ToArray();
                var actorRow = units.Single(u => u.GetProperty("instanceId").GetString() == actor);
                var command = new { battleId = room, rulesVersion = BattlePreviewFactory.RulesVersion,
                    sequence = 1 + snapshot.GetProperty("lastCommandSequence").GetUInt64(), commandId = SocialFixture.Id(), actorId = actor,
                    skillId = actorRow.GetProperty("form").GetProperty("skillIds")[0].GetString(),
                    targetId = units.First(u => u.GetProperty("isAlive").GetBoolean() && u.GetProperty("slot").GetProperty("side").GetInt32() == 1).GetProperty("instanceId").GetString(),
                    contentHash = invite.GetProperty("contentHash").GetString() };
                var result = await SocialFixture.Post(player, Tower + "/battles/" + room + "/commands", command);
                Assert.Equal((int)BattleCommandStatus.Accepted, result.GetProperty("status").GetInt32());
                snapshot = result.GetProperty("snapshot");
            }
            Assert.Equal((int)BattleOutcome.AllyVictory, snapshot.GetProperty("outcome").GetInt32());
        }
    }
}
