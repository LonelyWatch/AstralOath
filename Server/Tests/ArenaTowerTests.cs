using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using AstralOath.Server.Inventory;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class ArenaTowerTests
{
    private const string Tower = "/api/arena/tower";

    [Fact]
    public void EveryTwentyStagesIncreaseBaseConquestPointsByOne()
    {
        var stages = new TowerCatalog().Stages;
        Assert.Equal(100, stages.Length);
        foreach (var stage in stages)
            Assert.Equal(1 + (stage.Stage - 1) / 20, stage.Reward);
    }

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
        Assert.Equal(HttpStatusCode.NotFound, (await player.GetAsync(path + "/reward")).StatusCode);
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
    public async Task ConcurrentVictoriesFreezeOneFormationAndRewardEveryBattleExactlyOnce()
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
        var invitations = await Task.WhenAll(formations.Select(team => SocialFixture.Post(player, Tower + "/stages/1/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = team })));
        await Task.WhenAll(invitations.Select(invite => Win(player, invite)));
        long points = await f.Count("SELECT balance FROM arena_tower_wallet WHERE player_id=@p AND currency_id='conquest_point'", playerId);
        Assert.Equal(3, points);
        Assert.Equal(1, initial.GetProperty("stages")[0].GetProperty("reward").GetInt32());
        Assert.Equal(0, initial.GetProperty("nextWinBonus").GetInt32());
        var receipts = await Task.WhenAll(invitations.Select(i => SocialFixture.Get(player, RewardPath(i))));
        var ordered = receipts.OrderBy(r => r.GetProperty("winStreak").GetInt32()).ToArray();
        AssertReward(ordered[0], 1, 1, 0, 1);
        AssertReward(ordered[1], 1, 1, 1, 2);
        var state = await SocialFixture.Get(player, Tower);
        Assert.Equal(2,state.GetProperty("winStreak").GetInt32());
        Assert.Equal(2,state.GetProperty("nextWinBonus").GetInt32());
        Assert.Equal(3,state.GetProperty("flags").GetInt32());
        Assert.Equal(20,await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@p",playerId));
        Assert.Equal(1,state.GetProperty("playerRank").GetInt32());
        Assert.Equal(1, state.GetProperty("highestCleared").GetInt32());
        Assert.Equal(2, state.GetProperty("currentStage").GetInt32());
        var record = await SocialFixture.Get(player, Tower + "/stages/1/clear-team");
        Assert.Equal(initial.GetProperty("stages")[0].GetProperty("heroIds").EnumerateArray().Select(v => v.GetString()), record.GetProperty("defenderHeroIds").EnumerateArray().Select(id => id.GetString()));
        string[] frozen = record.GetProperty("heroes").EnumerateArray().Select(h => h.GetProperty("instanceId").GetString()!).ToArray();
        Assert.Contains(formations, team => team.SequenceEqual(frozen));
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM arena_tower_clear WHERE player_id=@p", playerId));
        for (int streak = 3; streak <= 5; streak++)
        {
            var repeat = await SocialFixture.Post(player, Tower + "/stages/1/challenge",
                new { requestId = SocialFixture.Id(), heroInstanceIds = formations.First(v => !frozen.SequenceEqual(v)) });
            await Win(player, repeat);
            AssertReward(await SocialFixture.Get(player, RewardPath(repeat)), 1, 1, streak == 3 ? 2 : 3, streak);
        }
        var final = await SocialFixture.Get(player, Tower);
        Assert.Equal(14, final.GetProperty("conquestPoints").GetInt64());
        Assert.Equal(3, final.GetProperty("nextWinBonus").GetInt32());
        Assert.Equal(50, await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@p", playerId));
        Assert.Equal(1, await f.Count("SELECT credited_points FROM arena_tower_clear WHERE player_id=@p", playerId));
        Assert.True(JsonElement.DeepEquals(receipts[0], await SocialFixture.Get(player, RewardPath(invitations[0]))));
        var (second, _) = await f.Guest(); using var other = second;
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(RewardPath(invitations[0]))).StatusCode);
        Assert.Equal(record.GetRawText(), (await SocialFixture.Get(player, Tower + "/stages/1/clear-team")).GetRawText());
    }

    [MySqlFact]
    public async Task FourthVictoryAtStage100CreditsEightPointsExactlyOnce()
    {
        await using var f = await SocialFixture.Create();
        var (account, playerId) = await f.Guest(); using var player = account;
        string hero = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await SocialFixture.Post(player, "/api/development/gm/actions", new
            { requestId = SocialFixture.Id(), action = "towerSkip", key = "stage", value = 100 });
        await SocialFixture.Get(player, "/api/inventory/equipment");

        // Only boost the test attacker. Stage 100 keeps its actual defenders, level and reward.
        await using (var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")))
        {
            await db.OpenAsync();
            await using var tx = await db.BeginTransactionAsync();
            var weapon = new EquipmentGrant("test-weapon", "weapon", "speed", 85, 0, "epic",
                new("attack", 500000), [new("speed", 2000, 0), new("health", 200000, 0)]);
            var id = Assert.Single(await InventoryStore.InsertEquipment(db, tx, playerId, 1, [weapon], "test-tower", default));
            using var setup = new MySqlCommand("""
                INSERT INTO inventory_equipment_loadout(player_id,realm_id,hero_order,slot,instance_id)
                SELECT player_id,realm_id,acquisition_order,'weapon',@weapon FROM inventory_hero
                WHERE player_id=@player AND instance_id=@hero;
                INSERT INTO arena_tower_player(player_id,realm_id,flag_clock,win_streak)
                VALUES(@player,'undying-memory',UTC_TIMESTAMP(6),3) ON DUPLICATE KEY UPDATE win_streak=3;
                """, db, tx);
            setup.Parameters.AddWithValue("@weapon", id);
            setup.Parameters.AddWithValue("@player", playerId);
            setup.Parameters.AddWithValue("@hero", hero);
            await setup.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }
        var before = await SocialFixture.Get(player, Tower);
        Assert.Equal(3, before.GetProperty("winStreak").GetInt32());
        Assert.Equal(3, before.GetProperty("nextWinBonus").GetInt32());
        Assert.Equal(5, before.GetProperty("stages")[99].GetProperty("reward").GetInt32());
        Assert.Equal(0, before.GetProperty("conquestPoints").GetInt64());
        var invite = await SocialFixture.Post(player, Tower + "/stages/100/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = new[] { hero } });
        await Win(player, invite);
        AssertReward(await SocialFixture.Get(player, RewardPath(invite)), 100, 5, 3, 4);
        var after = await SocialFixture.Get(player, Tower);
        Assert.Equal(4, after.GetProperty("winStreak").GetInt32());
        Assert.Equal(8, after.GetProperty("conquestPoints").GetInt64());
        Assert.Equal(8, await f.Count("SELECT balance FROM arena_tower_wallet WHERE player_id=@p AND currency_id='conquest_point'", playerId));
        Assert.Equal(8, await f.Count("SELECT credited_points FROM arena_tower_clear WHERE player_id=@p AND stage=100", playerId));
        Assert.Equal(10, await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@p", playerId));
        await using var restart = f.Restart();
        using var client = restart.CreateBattleClient();
        client.DefaultRequestHeaders.Authorization = player.DefaultRequestHeaders.Authorization;
        var restored = await SocialFixture.Get(client, Tower + "/battles/" + invite.GetProperty("roomId").GetString());
        string recordId = (await SocialFixture.Get(client, "/api/battle-records?scope=mine")).GetProperty("records")[0].GetProperty("id").GetString()!;
        var record = await SocialFixture.Get(client, "/api/battle-records/" + recordId);
        var defense = record.GetProperty("configuration").GetProperty("formation").GetProperty("defense");
        Assert.Equal(new[] { "efk03", "efh04", "efm01", "efr01" },
            defense.GetProperty("defenders").EnumerateArray().Select(d => d.GetProperty("artifactId").GetString()));
        Assert.True(JsonElement.DeepEquals(record.GetProperty("result"), restored.GetProperty("snapshot")));
    }

    private static string RewardPath(JsonElement invite) => Tower + "/battles/" + invite.GetProperty("roomId").GetString() + "/reward";

    private static async Task Win(HttpClient player, JsonElement invite)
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
            if (snapshot.GetProperty("outcome").GetInt32() == (int)BattleOutcome.AllyVictory)
            {
                var replay = await SocialFixture.Post(player, Tower + "/battles/" + room + "/commands", command);
                Assert.Equal((int)BattleCommandStatus.Duplicate, replay.GetProperty("status").GetInt32());
            }
        }
        Assert.Equal((int)BattleOutcome.AllyVictory, snapshot.GetProperty("outcome").GetInt32());
    }

    [MySqlFact]
    public async Task DefeatClearsStreakWithoutAwardingConquestPointsOrExperience()
    {
        await using var f = await SocialFixture.Create();
        var (account, playerId) = await f.Guest(); using var player = account;
        var heroes = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        await SocialFixture.Post(player, "/api/development/gm/actions", new
            { requestId = SocialFixture.Id(), action = "towerSkip", key = "stage", value = 100 });
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var seed = new MySqlCommand("""
            INSERT INTO arena_tower_player(player_id,realm_id,flag_clock,win_streak)
            VALUES(@player,'undying-memory',UTC_TIMESTAMP(6),4) ON DUPLICATE KEY UPDATE win_streak=4
            """, db);
        seed.Parameters.AddWithValue("@player", playerId);
        await seed.ExecuteNonQueryAsync();
        var invite = await SocialFixture.Post(player, Tower + "/stages/100/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = new[] { heroes[0] } });
        Assert.Equal((int)BattleOutcome.EnemyVictory, invite.GetProperty("opening").GetProperty("snapshot").GetProperty("outcome").GetInt32());
        var receipt = await SocialFixture.Get(player, Tower + "/battles/" + invite.GetProperty("roomId").GetString() + "/reward");
        AssertReward(receipt, 100, 0, 0, 0);
        var page = await SocialFixture.Get(player, Tower);
        Assert.Equal(0, page.GetProperty("winStreak").GetInt32());
        Assert.Equal(0, page.GetProperty("nextWinBonus").GetInt32());
        Assert.Equal(0, page.GetProperty("conquestPoints").GetInt64());
        Assert.Equal(0, await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@p", playerId));
    }

    private static void AssertReward(JsonElement receipt, int stage, int points, int bonus, int streak)
    {
        Assert.Equal(stage, receipt.GetProperty("stage").GetInt32());
        Assert.Equal(points, receipt.GetProperty("basePoints").GetInt32());
        Assert.Equal(bonus, receipt.GetProperty("streakBonus").GetInt32());
        Assert.Equal(points + bonus, receipt.GetProperty("creditedPoints").GetInt32());
        Assert.Equal(streak, receipt.GetProperty("winStreak").GetInt32());
    }
}
