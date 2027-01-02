using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using AstralOath.Server.Inventory;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class ArenaTowerTests
{
    private const string Tower = "/api/arena/tower";

    /// <summary>无参数，返回 void。核对普通竞技场和开发跳关的共同上限，以及每一关的基础征服点。</summary>
    [Fact]
    public void EveryStageAwardsTwentyBaseConquestPoints()
    {
        var stages = new TowerCatalog().Stages;
        Assert.Equal(200, stages.Length);
        Assert.Equal(200, GmTowerProgress.MaxStage);
        foreach (var stage in stages)
            Assert.Equal(20, stage.Reward);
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

    /// <summary>无参数，返回 void。校验 200 关全部守方、套装、原末关衔接与越界拒绝。</summary>
    [Fact]
    public void FullyEquippedTowerHasFourDistinctHeroesAndNoBrokenSets()
    {
        var tower = new TowerCatalog();
        Assert.Equal(1, tower.Stage(1).Level);
        Assert.Equal(60, tower.Stage(100).Level);
        Assert.Equal(60, tower.Stage(101).Level);
        Assert.Equal(60, tower.Stage(130).Level);
        Assert.Equal(60, tower.Stage(131).Level);
        Assert.Equal(60, tower.Stage(200).Level);
        foreach (int number in new[] { 0, 201 })
        {
            var unknown = Assert.Throws<EntryProblem>(() => tower.Stage(number));
            Assert.Equal((404, "tower_stage_not_found"), (unknown.Status, unknown.Code));
        }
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
    }

    /// <summary>无参数，返回 void。验证初始周奖、旧末关段位及新开放四档的积分、晋阶奖和周奖。</summary>
    [Fact]
    public void InitialDivisionHasWeeklyRewardsOnlyAndAllStagesReachGoldV()
    {
        var tower = new TowerCatalog();
        Assert.Equal(new TowerRank("bronze", 5, 0, 0, 150, 25), tower.RankAt(0));
        Assert.Equal(10, TowerCatalog.ScorePerClear);
        Assert.Equal(2000, tower.Stages.Length * TowerCatalog.ScorePerClear);
        foreach (int clears in new[] { 100, 101, 119 })
            Assert.Equal(new TowerRank("silver", 5, 1000, 120, 225, 40), tower.RankAt(clears * TowerCatalog.ScorePerClear));
        foreach (int clears in new[] { 120, 130, 131, 139 })
            Assert.Equal(new TowerRank("silver", 4, 1200, 120, 240, 43), tower.RankAt(clears * TowerCatalog.ScorePerClear));
        Assert.Equal(480, tower.Ranks.Where(r => r.RequiredScore <= 1300).Sum(r => r.Skystones));
        Assert.Equal(new TowerRank("silver", 3, 1400, 120, 255, 46), tower.RankAt(140 * TowerCatalog.ScorePerClear));
        Assert.Equal(new TowerRank("silver", 2, 1600, 120, 270, 49), tower.RankAt(160 * TowerCatalog.ScorePerClear));
        Assert.Equal(new TowerRank("silver", 1, 1800, 120, 285, 52), tower.RankAt(180 * TowerCatalog.ScorePerClear));
        Assert.Equal(new TowerRank("gold", 5, 2000, 180, 300, 55), tower.RankAt(200 * TowerCatalog.ScorePerClear));
        Assert.Equal(1020, tower.Ranks.Where(r => r.RequiredScore <= 2000).Sum(r => r.Skystones));
    }

    [Fact]
    public void AllDivisionThresholdsAndBothRewardColumnsMatchTheArenaInformationTable()
    {
        var tower = new TowerCatalog();
        var expected = new List<TowerRank>();
        void AddTier(string id, int start, int step, params (int First, int Weekly, int Medals)[] rewards)
        {
            for (int i = 0; i < rewards.Length; i++)
                expected.Add(new TowerRank(id, rewards.Length - i, start + step * i,
                    rewards[i].First, rewards[i].Weekly, rewards[i].Medals));
        }
        AddTier("bronze", 0, 200, (0, 150, 25), (60, 165, 28), (60, 180, 31), (60, 195, 34), (60, 210, 37));
        AddTier("silver", 1000, 200, (120, 225, 40), (120, 240, 43), (120, 255, 46), (120, 270, 49), (120, 285, 52));
        AddTier("gold", 2000, 200, (180, 300, 55), (180, 315, 60), (180, 330, 65), (180, 345, 70), (180, 360, 75));
        AddTier("master", 3000, 200, (240, 450, 82), (240, 460, 87), (240, 470, 92), (240, 480, 97), (240, 490, 102));
        AddTier("challenger", 4000, 200, (300, 600, 110), (300, 610, 117), (300, 620, 124), (300, 630, 131), (300, 640, 138));
        AddTier("champion", 5000, 50, (400, 800, 145), (400, 810, 147), (400, 820, 150), (500, 830, 152), (500, 840, 155));
        AddTier("emperor", 5250, 50, (500, 850, 157), (500, 860, 160), (500, 870, 162), (600, 880, 165), (600, 900, 167));
        AddTier("legend", 5500, 50, (900, 1000, 180), (1000, 1050, 190), (1100, 1100, 200),
            (1200, 1200, 220), (1300, 1500, 275), (1500, 1800, 330));
        Assert.Equal(expected, tower.Ranks);
        for (int i = 1; i < expected.Count; i++)
        {
            int score = expected[i].RequiredScore;
            Assert.Equal(expected[i - 1], tower.RankAt(score - 1));
            Assert.Equal(expected[i], tower.RankAt(score));
        }
        Assert.Equal(expected[^1], tower.RankAt(int.MaxValue));
    }

    /// <summary>无参数，返回 Task。检查首次访问返回完整的 200 关列表，初始英雄可挑战首关且他人不能越权访问或跳关。</summary>
    [MySqlFact]
    public async Task FirstStageCanStartWithStartersAndOtherPlayersCannotReadOrSkipIt()
    {
        await using var f = await SocialFixture.Create();
        var (first, _) = await f.Guest(); using var player = first;
        var (second, _) = await f.Guest(); using var other = second;
        var list = await SocialFixture.Get(player, Tower);
        Assert.Equal(1, list.GetProperty("currentStage").GetInt32());
        Assert.Equal(200, list.GetProperty("stages").GetArrayLength());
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

    // 无参数，返回 Task。验证并发首通、重打与重试的入账次序和连胜上限。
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
        Assert.Equal(41, points);
        Assert.Equal(20, initial.GetProperty("stages")[0].GetProperty("reward").GetInt32());
        Assert.Equal(0, initial.GetProperty("nextWinBonus").GetInt32());
        var receipts = await Task.WhenAll(invitations.Select(i => SocialFixture.Get(player, RewardPath(i))));
        using var surrender = await player.PostAsJsonAsync(Tower + "/battles/" + invitations[0].GetProperty("roomId").GetString() + "/surrender", new { });
        Assert.Equal(HttpStatusCode.Conflict, surrender.StatusCode);
        var ordered = receipts.OrderBy(r => r.GetProperty("winStreak").GetInt32()).ToArray();
        AssertReward(ordered[0], 1, 20, 0, 1);
        AssertReward(ordered[1], 1, 20, 1, 2);
        var state = await SocialFixture.Get(player, Tower);
        int start = initial.GetProperty("score").GetInt32();
        Assert.Equal(10, initial.GetProperty("scorePerClear").GetInt32());
        AssertScore(ordered[0], start, 10);
        AssertScore(ordered[1], start + 10, 0);
        Assert.Equal(start + 10, state.GetProperty("score").GetInt32());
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
            AssertReward(await SocialFixture.Get(player, RewardPath(repeat)), 1, 20, streak - 1, streak);
        }
        var final = await SocialFixture.Get(player, Tower);
        Assert.Equal(start + 10, final.GetProperty("score").GetInt32());
        Assert.Equal(110, final.GetProperty("conquestPoints").GetInt64());
        Assert.Equal(5, final.GetProperty("nextWinBonus").GetInt32());
        Assert.Equal(50, await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@p", playerId));
        Assert.Equal(20, await f.Count("SELECT credited_points FROM arena_tower_clear WHERE player_id=@p", playerId));
        Assert.True(JsonElement.DeepEquals(receipts[0], await SocialFixture.Get(player, RewardPath(invitations[0]))));
        var (second, _) = await f.Guest(); using var other = second;
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(RewardPath(invitations[0]))).StatusCode);
        Assert.Equal(record.GetRawText(), (await SocialFixture.Get(player, Tower + "/stages/1/clear-team")).GetRawText());
    }

    /// <summary>旧战局重启后沿用开战时的基础点数，连胜加成按终局计算，新战局使用新的基础点数。</summary>
    [MySqlFact]
    public async Task PendingBattlePreservesFrozenBaseAndUsesCurrentStreakBonusAtSettlement()
    {
        await using var f = await SocialFixture.Create();
        var (account, playerId) = await f.Guest(); using var player = account;
        string hero = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var boost = new MySqlCommand("UPDATE inventory_hero SET stars=6,level=60 WHERE player_id=@p", db);
        boost.Parameters.AddWithValue("@p", playerId);
        await boost.ExecuteNonQueryAsync();
        Task<JsonElement> Challenge(HttpClient http) => SocialFixture.Post(http, Tower + "/stages/1/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = new[] { hero } });
        var pending = await Challenge(player);
        using var setup = new MySqlCommand("""
            UPDATE arena_tower_battle SET defense=JSON_SET(defense,'$.reward',8)
              WHERE player_id=@p AND id=@id AND outcome=0;
            UPDATE arena_tower_player SET win_streak=5 WHERE player_id=@p;
            """, db);
        setup.Parameters.AddWithValue("@p", playerId);
        setup.Parameters.AddWithValue("@id", pending.GetProperty("roomId").GetString());
        Assert.Equal(2, await setup.ExecuteNonQueryAsync());

        await using var restart = f.Restart();
        using var client = restart.CreateBattleClient();
        client.DefaultRequestHeaders.Authorization = player.DefaultRequestHeaders.Authorization;
        await Win(client, pending);
        AssertReward(await SocialFixture.Get(client, RewardPath(pending)), 1, 8, 5, 6);
        var next = await Challenge(client);
        await Win(client, next);
        AssertReward(await SocialFixture.Get(client, RewardPath(next)), 1, 20, 5, 7);
        Assert.Equal(38, (await SocialFixture.Get(client, Tower)).GetProperty("conquestPoints").GetInt64());
    }

    /// <summary>仅为测试进攻者配备武器，预设六连胜，不改真实守方和胜利奖励。</summary>
    /// <param name="player">HttpClient，已登录测试玩家的客户端。</param>
    /// <param name="playerId">string，测试玩家编号。</param>
    /// <param name="hero">string，将佩戴测试武器的英雄实例编号。</param>
    /// <returns>Task，完成时武器和连胜数据已在测试库中提交。</returns>
    private static async Task PrepareWinStreak(HttpClient player, string playerId, string hero)
    {
        await SocialFixture.Get(player, "/api/inventory/equipment");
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
                VALUES(@player,'undying-memory',UTC_TIMESTAMP(6),6) ON DUPLICATE KEY UPDATE win_streak=6;
                """, db, tx);
            setup.Parameters.AddWithValue("@weapon", id);
            setup.Parameters.AddWithValue("@player", playerId);
            setup.Parameters.AddWithValue("@hero", hero);
            await setup.ExecuteNonQueryAsync();
            await tx.CommitAsync();
        }
    }

    /// <summary>无参数，返回 Task。满连胜时第 100 关发放二十点基础及五点加成并开放第 101 关，终局重试不重复入账。</summary>
    [MySqlFact]
    public async Task SeventhVictoryAtStage100CreditsTwentyFivePointsExactlyOnce()
    {
        await using var f = await SocialFixture.Create();
        var (account, playerId) = await f.Guest(); using var player = account;
        string hero = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await SocialFixture.Post(player, "/api/development/gm/actions", new
            { requestId = SocialFixture.Id(), action = "towerSkip", key = "stage", value = 100 });
        await PrepareWinStreak(player, playerId, hero);
        var before = await SocialFixture.Get(player, Tower);
        Assert.Equal(6, before.GetProperty("winStreak").GetInt32());
        Assert.Equal(5, before.GetProperty("nextWinBonus").GetInt32());
        Assert.Equal(20, before.GetProperty("stages")[99].GetProperty("reward").GetInt32());
        Assert.Equal(0, before.GetProperty("conquestPoints").GetInt64());
        var invite = await SocialFixture.Post(player, Tower + "/stages/100/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = new[] { hero } });
        await Win(player, invite);
        AssertReward(await SocialFixture.Get(player, RewardPath(invite)), 100, 20, 5, 7);
        var after = await SocialFixture.Get(player, Tower);
        Assert.Equal(before.GetProperty("score").GetInt32() + 10, after.GetProperty("score").GetInt32());
        Assert.False(after.GetProperty("stages")[98].GetProperty("cleared").GetBoolean());
        Assert.True(after.GetProperty("stages")[99].GetProperty("cleared").GetBoolean());
        Assert.Equal(101, after.GetProperty("currentStage").GetInt32());
        Assert.True(after.GetProperty("stages")[100].GetProperty("unlocked").GetBoolean());
        Assert.False(after.GetProperty("stages")[101].GetProperty("unlocked").GetBoolean());
        Assert.Equal(7, after.GetProperty("winStreak").GetInt32());
        Assert.Equal(25, after.GetProperty("conquestPoints").GetInt64());
        Assert.Equal(25, await f.Count("SELECT balance FROM arena_tower_wallet WHERE player_id=@p AND currency_id='conquest_point'", playerId));
        Assert.Equal(25, await f.Count("SELECT credited_points FROM arena_tower_clear WHERE player_id=@p AND stage=100", playerId));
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

    /// <summary>无参数，返回 Task。核对并发投降、迟到出招、战报终帧、重启重读和跨账号隔离。</summary>
    [MySqlFact]
    public async Task TowerSurrenderEndsOnceAndPersistsThroughRestart()
    {
        await using var f = await SocialFixture.Create();
        var (account, playerId) = await f.Guest(); using var player = account;
        var (second, _) = await f.Guest(); using var other = second;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        var before = await SocialFixture.Get(player, Tower);
        var request = new { requestId = SocialFixture.Id(), heroInstanceIds = ids.Take(3).ToArray() };
        var invite = await SocialFixture.Post(player, Tower + "/stages/1/challenge", request);
        var id = invite.GetProperty("roomId").GetString()!;
        string path = Tower + "/battles/" + id;
        var command = BasicAttack(invite, invite.GetProperty("opening").GetProperty("snapshot"));
        var reply = await SocialFixture.Post(player, path + "/commands", command);
        var snapshot = reply.GetProperty("snapshot");
        Assert.Equal(0, snapshot.GetProperty("outcome").GetInt32());
        ulong cursor = snapshot.GetProperty("lastEventSequence").GetUInt64();
        var late = BasicAttack(invite, snapshot);
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var streak = new MySqlCommand("UPDATE arena_tower_player SET win_streak=@wins WHERE player_id=@player", db);
        streak.Parameters.AddWithValue("@player", playerId);
        streak.Parameters.AddWithValue("@wins", 4);
        Assert.Equal(1, await streak.ExecuteNonQueryAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync(path + "/surrender", new { })).StatusCode);
        var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => SocialFixture.Post(player, path + "/surrender", new { })));
        Assert.All(results, r => Assert.True(r.GetProperty("surrendered").GetBoolean()));
        var receipt = await SocialFixture.Get(player, path + "/reward");
        AssertReward(receipt, 1, 0, 0, 0);
        AssertScore(receipt, before.GetProperty("score").GetInt32(), 0);
        Assert.True(receipt.GetProperty("surrendered").GetBoolean());
        var page = await SocialFixture.Get(player, Tower);
        Assert.Equal(0, page.GetProperty("winStreak").GetInt32());
        Assert.Equal(0, page.GetProperty("conquestPoints").GetInt32());
        Assert.Equal(0, page.GetProperty("highestCleared").GetInt32());
        Assert.Equal(before.GetProperty("flags").GetInt32() - 1, page.GetProperty("flags").GetInt32());
        Assert.Equal(0, await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@p", playerId));
        var delta = await SocialFixture.Get(player, path + "?after=" + cursor);
        var end = Assert.Single(delta.GetProperty("events").EnumerateArray());
        Assert.Equal((int)BattleFlowEventKind.BattleEnded, end.GetProperty("kind").GetInt32());
        Assert.Equal(cursor + 1, end.GetProperty("sequence").GetUInt64());
        Assert.Equal((int)BattleOutcome.EnemyVictory, end.GetProperty("outcome").GetInt32());
        var terminal = delta.GetProperty("snapshot");
        Assert.Equal((int)BattleOutcome.EnemyVictory, terminal.GetProperty("outcome").GetInt32());
        Assert.Equal(cursor + 1, terminal.GetProperty("lastEventSequence").GetUInt64());
        Assert.True(JsonElement.DeepEquals(snapshot.GetProperty("units"), terminal.GetProperty("units")));
        await using var restart = f.Restart();
        using var client = restart.CreateBattleClient();
        client.DefaultRequestHeaders.Authorization = player.DefaultRequestHeaders.Authorization;
        var last = await SocialFixture.Get(client, path + "?after=" + (cursor + 1));
        Assert.False(last.GetProperty("snapshotReset").GetBoolean());
        Assert.Empty(last.GetProperty("events").EnumerateArray());
        Assert.True(JsonElement.DeepEquals(terminal, last.GetProperty("snapshot")));
        var repeated = await SocialFixture.Post(client, Tower + "/stages/1/challenge", request);
        Assert.True(JsonElement.DeepEquals(terminal, repeated.GetProperty("opening").GetProperty("snapshot")));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync(path + "/commands", late)).StatusCode);
        streak.Parameters["@wins"].Value = 2;
        await streak.ExecuteNonQueryAsync();
        await SocialFixture.Post(client, path + "/surrender", new { });
        Assert.Equal(2, (await SocialFixture.Get(client, Tower)).GetProperty("winStreak").GetInt32());
        var recordId = await f.Count("SELECT id FROM battle_record WHERE source_id=@p AND completed_at IS NOT NULL", id);
        var recordPath = "/api/battle-records/" + recordId;
        var details = await SocialFixture.Get(client, recordPath);
        Assert.True(JsonElement.DeepEquals(terminal, details.GetProperty("result")));
        var tape = (await SocialFixture.Get(client, recordPath + "/replay")).GetProperty("steps");
        Assert.Equal(snapshot.GetProperty("lastCommandSequence").GetInt32() + 2, tape.GetArrayLength());
        var final = tape[tape.GetArrayLength() - 1].GetProperty("update");
        Assert.True(JsonElement.DeepEquals(terminal, final.GetProperty("snapshot")));
        Assert.True(JsonElement.DeepEquals(end, Assert.Single(final.GetProperty("events").EnumerateArray())));
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE subject_id=@p AND operation='arena.tower.surrender'", id));
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE subject_id=@p AND operation='arena.tower.finish'", id));
    }

    /// <summary>无参数，返回 Task。投降和第一条出招消息同时到达，只有先于投降生效的操作可以进入战报。</summary>
    [MySqlFact]
    public async Task TowerSurrenderSerializesWithFirstCommand()
    {
        await using var f = await SocialFixture.Create();
        var (account, _) = await f.Guest(); using var player = account;
        var ids = InventoryTests.AssertStarters(await InventoryTests.Read(player, default));
        var invite = await SocialFixture.Post(player, Tower + "/stages/1/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = ids.Take(3).ToArray() });
        string id = invite.GetProperty("roomId").GetString()!;
        string path = Tower + "/battles/" + id;
        var snapshot = invite.GetProperty("opening").GetProperty("snapshot");
        var command = player.PostAsJsonAsync(path + "/commands", BasicAttack(invite, snapshot));
        var surrender = SocialFixture.Post(player, path + "/surrender", new { });
        await Task.WhenAll(command, surrender);
        using var response = await command;
        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.OK, HttpStatusCode.Conflict });
        bool accepted = response.StatusCode == HttpStatusCode.OK;
        if (accepted) snapshot = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("snapshot");
        var delta = await SocialFixture.Get(player, path + "?after=" + snapshot.GetProperty("lastEventSequence").GetUInt64());
        Assert.Equal((int)BattleOutcome.EnemyVictory, delta.GetProperty("snapshot").GetProperty("outcome").GetInt32());
        Assert.Equal((int)BattleFlowEventKind.BattleEnded, Assert.Single(delta.GetProperty("events").EnumerateArray()).GetProperty("kind").GetInt32());
        Assert.Equal(accepted ? 1 : 0, await f.Count("SELECT COUNT(*) FROM arena_tower_command WHERE battle_id=@p", id));
        Assert.Equal(snapshot.GetProperty("lastCommandSequence").GetInt32() + 2,
            await f.Count("SELECT COUNT(*) FROM battle_replay_step WHERE record_id=(SELECT id FROM battle_record WHERE source_id=@p)", id));
    }

    private static string RewardPath(JsonElement invite) => Tower + "/battles/" + invite.GetProperty("roomId").GetString() + "/reward";

    /// <summary>invite 提供战斗 ID 及规则摘要，snapshot 为本次操作前的快照。返回 object，表示有效的首技能指令。</summary>
    private static object BasicAttack(JsonElement invite, JsonElement snapshot)
    {
        string actor = snapshot.GetProperty("currentActorId").GetString()!;
        var units = snapshot.GetProperty("units").EnumerateArray().ToArray();
        var actorRow = units.Single(u => u.GetProperty("instanceId").GetString() == actor);
        return new { battleId = invite.GetProperty("roomId").GetString(), rulesVersion = BattlePreviewFactory.RulesVersion,
            sequence = 1 + snapshot.GetProperty("lastCommandSequence").GetUInt64(), commandId = SocialFixture.Id(), actorId = actor,
            skillId = actorRow.GetProperty("form").GetProperty("skillIds")[0].GetString(),
            targetId = units.First(u => u.GetProperty("isAlive").GetBoolean() && u.GetProperty("slot").GetProperty("side").GetInt32() == 1).GetProperty("instanceId").GetString(),
            contentHash = invite.GetProperty("contentHash").GetString() };
    }

    private static async Task Win(HttpClient player, JsonElement invite)
    {
        var snapshot = invite.GetProperty("opening").GetProperty("snapshot");
        string room = invite.GetProperty("roomId").GetString()!;
        for (int turn = 0; turn < 40 && snapshot.GetProperty("outcome").GetInt32() == 0; turn++)
        {
            var command = BasicAttack(invite, snapshot);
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
        var opening = invite.GetProperty("opening");
        var recordId = await f.Count("SELECT id FROM battle_record WHERE source_id=@p", invite.GetProperty("roomId").GetString()!);
        var steps = (await SocialFixture.Get(player, "/api/battle-records/" + recordId + "/replay")).GetProperty("steps");
        Assert.Equal(1 + opening.GetProperty("snapshot").GetProperty("lastCommandSequence").GetInt32(), steps.GetArrayLength());
        Assert.True(JsonElement.DeepEquals(opening.GetProperty("openingSnapshot"), steps[0].GetProperty("update").GetProperty("snapshot")));
        Assert.True(JsonElement.DeepEquals(opening.GetProperty("snapshot"), steps[steps.GetArrayLength() - 1].GetProperty("update").GetProperty("snapshot")));
        var log = steps.EnumerateArray().SelectMany(step => step.GetProperty("update").GetProperty("events").EnumerateArray()).ToArray();
        Assert.True(JsonElement.DeepEquals(opening.GetProperty("events"), JsonSerializer.SerializeToElement(log)));
        foreach (var step in steps.EnumerateArray().Skip(1))
        {
            Assert.Equal((int)BattleSide.Enemy, step.GetProperty("side").GetInt32());
            Assert.Equal(0, step.GetProperty("decisionMilliseconds").GetInt32());
            Assert.Equal(step.GetProperty("index").GetInt32(), step.GetProperty("update").GetProperty("snapshot").GetProperty("lastCommandSequence").GetInt32());
        }
        var receipt = await SocialFixture.Get(player, Tower + "/battles/" + invite.GetProperty("roomId").GetString() + "/reward");
        AssertReward(receipt, 100, 0, 0, 0);
        using var surrender = await player.PostAsJsonAsync(Tower + "/battles/" + invite.GetProperty("roomId").GetString() + "/surrender", new { });
        Assert.Equal(HttpStatusCode.Conflict, surrender.StatusCode);
        Assert.True(JsonElement.DeepEquals(receipt, await SocialFixture.Get(player, RewardPath(invite))));
        var page = await SocialFixture.Get(player, Tower);
        AssertScore(receipt, page.GetProperty("score").GetInt32(), 0);
        Assert.Equal(0, page.GetProperty("winStreak").GetInt32());
        Assert.Equal(0, page.GetProperty("nextWinBonus").GetInt32());
        Assert.Equal(0, page.GetProperty("conquestPoints").GetInt64());
        Assert.Equal(0, await f.Count("SELECT experience FROM player_rank_progress WHERE player_id=@p", playerId));
    }

    private static void AssertScore(JsonElement receipt, int before, int gain, int skystones = 0)
    {
        Assert.Equal(before, receipt.GetProperty("scoreBefore").GetInt32());
        Assert.Equal(gain, receipt.GetProperty("scoreGain").GetInt32());
        Assert.Equal(before + gain, receipt.GetProperty("scoreAfter").GetInt32());
        Assert.Equal(skystones, receipt.GetProperty("rankSkystones").GetInt32());
    }

    internal static async Task SeedHistoricalClears(string playerId, int first, int last)
    {
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var seed = new MySqlCommand("""
            UPDATE inventory_hero SET stars=6,level=60 WHERE player_id=@player;
            INSERT INTO arena_tower_battle(id,player_id,realm_id,request_id,stage,seed,rules_hash,allies,defense,outcome,created_at)
            WITH RECURSIVE stages(n) AS (SELECT @first UNION ALL SELECT n+1 FROM stages WHERE n<@last)
            SELECT CONCAT('tower-',REPLACE(UUID(),'-','')),@player,'undying-memory',REPLACE(UUID(),'-',''),n,
                1,REPEAT('0',64),JSON_ARRAY(),JSON_OBJECT(),1,UTC_TIMESTAMP(6) FROM stages;
            INSERT INTO arena_tower_clear(player_id,realm_id,stage,first_battle_id,credited_points,cleared_at)
            SELECT player_id,realm_id,stage,id,1,created_at FROM arena_tower_battle WHERE player_id=@player;
            """, db);
        seed.Parameters.AddWithValue("@player", playerId);
        seed.Parameters.AddWithValue("@first", first);
        seed.Parameters.AddWithValue("@last", last);
        await seed.ExecuteNonQueryAsync();
    }

    // 无参数。返回 Task，校验旧首通只开放本人的奖励领取资格，无自动入账。
    [MySqlFact]
    public async Task HistoricalClearsUnlockIndividualClaimsWithoutAutomaticGrantsOrCrossPlayerAccess()
    {
        await using var f = await SocialFixture.Create();
        var (c, playerId) = await f.Guest(); using var player = c;
        var (second, _) = await f.Guest(); using var other = second;
        await SeedHistoricalClears(playerId, 1, 100);
        var page = await SocialFixture.Get(player, Tower);
        Assert.Equal(1000, page.GetProperty("score").GetInt32());
        Assert.Equal(101, page.GetProperty("currentStage").GetInt32());
        Assert.True(page.GetProperty("stages")[100].GetProperty("unlocked").GetBoolean());
        Assert.Equal("silver", page.GetProperty("rankId").GetString());
        Assert.Equal(5, page.GetProperty("division").GetInt32());
        Assert.Equal(0, page.GetProperty("crystals").GetInt64());
        Assert.Equal(41, page.GetProperty("ranks").GetArrayLength());
        var highest = page.GetProperty("ranks")[40];
        Assert.Equal("legend", highest.GetProperty("rankId").GetString());
        Assert.Equal(1, highest.GetProperty("division").GetInt32());
        Assert.Equal(5750, highest.GetProperty("requiredScore").GetInt32());
        Assert.Equal(1500, highest.GetProperty("skystones").GetInt32());
        Assert.Equal(1800, highest.GetProperty("weeklySkystones").GetInt32());
        Assert.Equal(330, highest.GetProperty("weeklyMedals").GetInt32());
        var silverV = page.GetProperty("ranks")[5];
        Assert.Equal(225, silverV.GetProperty("weeklySkystones").GetInt32());
        Assert.Equal(40, silverV.GetProperty("weeklyMedals").GetInt32());
        Assert.All(page.GetProperty("ranks").EnumerateArray(), r => Assert.False(r.GetProperty("claimed").GetBoolean()));
        const string silver = Tower + "/ranks/silver/5/claim";
        Assert.Equal(HttpStatusCode.Conflict, (await other.PostAsync(silver, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsync(Tower + "/ranks/silver/4/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsync(Tower + "/ranks/legend/6/claim", null)).StatusCode);
        var first = await SocialFixture.Post(player, silver, new { });
        Assert.Equal(120, first.GetProperty("crystals").GetInt64());
        Assert.True(first.GetProperty("ranks")[5].GetProperty("claimed").GetBoolean());
        Assert.False(first.GetProperty("ranks")[4].GetProperty("claimed").GetBoolean());
        await Task.WhenAll(Enumerable.Range(1, 4).Select(i =>
            SocialFixture.Post(player, Tower + "/ranks/bronze/" + i + "/claim", new { })));
        var replay = await SocialFixture.Post(player, silver, new { });
        Assert.Equal(360, replay.GetProperty("crystals").GetInt64());
        Assert.Equal(5, replay.GetProperty("ranks").EnumerateArray().Count(r => r.GetProperty("claimed").GetBoolean()));
        Assert.Equal(360, (await SocialFixture.Get(player, "/api/summon")).GetProperty("skystones").GetInt32());
        Assert.Equal(5, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='arena.tower.claim_rank'", playerId));
        Assert.Equal(0, (await SocialFixture.Get(other, Tower)).GetProperty("crystals").GetInt64());
    }

    /// <summary>无参数，返回 Task。验证旧进度挑战 131 并胜利后解锁 132，保留银牌 IV 奖励，跳关和跨关复用请求均不扣旗。</summary>
    [MySqlFact]
    public async Task OriginalTowerProgressOpensStage131AndWinningItPreservesSilverRewards()
    {
        await using var f = await SocialFixture.Create();
        var (account, playerId) = await f.Guest(); using var player = account;
        string hero = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await SeedHistoricalClears(playerId, 1, 130);
        await PrepareWinStreak(player, playerId, hero);
        var page = await SocialFixture.Get(player, Tower);
        Assert.Equal(130, page.GetProperty("highestCleared").GetInt32());
        Assert.Equal(131, page.GetProperty("currentStage").GetInt32());
        Assert.Equal(1300, page.GetProperty("score").GetInt32());
        Assert.Equal("silver", page.GetProperty("rankId").GetString());
        Assert.Equal(4, page.GetProperty("division").GetInt32());
        var stages = page.GetProperty("stages").EnumerateArray().ToArray();
        Assert.Equal(200, stages.Length);
        Assert.All(stages, row =>
        {
            int stage = row.GetProperty("stage").GetInt32();
            Assert.Equal(stage <= 130, row.GetProperty("cleared").GetBoolean());
            Assert.Equal(stage <= 131, row.GetProperty("unlocked").GetBoolean());
        });
        const string claim = Tower + "/ranks/silver/4/claim";
        var claimed = await SocialFixture.Post(player, claim, new { });
        Assert.True(claimed.GetProperty("ranks")[6].GetProperty("claimed").GetBoolean());
        Assert.Equal(120, (await SocialFixture.Post(player, claim, new { })).GetProperty("crystals").GetInt64());
        using var next = await player.PostAsync(Tower + "/ranks/silver/3/claim", null);
        Assert.Equal(HttpStatusCode.Conflict, next.StatusCode);
        var body = new { requestId = SocialFixture.Id(), heroInstanceIds = new[] { hero } };
        using var locked = await player.PostAsJsonAsync(Tower + "/stages/132/challenge", body);
        Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
        Assert.Equal("tower_stage_locked", (await locked.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        int flags = page.GetProperty("flags").GetInt32();
        Assert.Equal(flags, (await SocialFixture.Get(player, Tower)).GetProperty("flags").GetInt32());
        var attempt = await SocialFixture.Post(player, Tower + "/stages/131/challenge", body);
        var retry = await SocialFixture.Post(player, Tower + "/stages/131/challenge", body);
        Assert.Equal(attempt.GetProperty("roomId").GetString(), retry.GetProperty("roomId").GetString());
        using var conflict = await player.PostAsJsonAsync(Tower + "/stages/130/challenge", body);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal("request_conflict", (await conflict.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var after = await SocialFixture.Get(player, Tower);
        Assert.Equal(flags - 1, after.GetProperty("flags").GetInt32());
        Assert.Equal(1300, after.GetProperty("score").GetInt32());

        await Win(player, attempt);
        var reward = await SocialFixture.Get(player, RewardPath(attempt));
        AssertReward(reward, 131, 20, 5, 7);
        AssertScore(reward, 1300, 10);
        var won = await SocialFixture.Get(player, Tower);
        Assert.Equal(131, won.GetProperty("highestCleared").GetInt32());
        Assert.Equal(132, won.GetProperty("currentStage").GetInt32());
        Assert.Equal(1310, won.GetProperty("score").GetInt32());
        Assert.Equal(120, won.GetProperty("crystals").GetInt64());
        Assert.Equal(flags - 1, won.GetProperty("flags").GetInt32());
    }

    /// <summary>无参数，返回 Task。验证金牌 V 的首次晋阶、四档幂等奖励、末关重打与越界不扣旗。</summary>
    [MySqlFact]
    public async Task Stage200AwardsGoldVOnceAndCanBeReplayedButStage201IsRejected()
    {
        await using var f = await SocialFixture.Create();
        var (account, playerId) = await f.Guest(); using var player = account;
        string hero = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        await SeedHistoricalClears(playerId, 1, 199);
        await PrepareWinStreak(player, playerId, hero);
        var before = await SocialFixture.Get(player, Tower);
        Assert.Equal(199, before.GetProperty("highestCleared").GetInt32());
        Assert.Equal(200, before.GetProperty("currentStage").GetInt32());
        Assert.Equal(1990, before.GetProperty("score").GetInt32());
        Assert.Equal("silver", before.GetProperty("rankId").GetString());
        Assert.Equal(1, before.GetProperty("division").GetInt32());
        using var early = await player.PostAsync(Tower + "/ranks/gold/5/claim", null);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);

        var body = new { requestId = SocialFixture.Id(), heroInstanceIds = new[] { hero } };
        const string challenge = Tower + "/stages/200/challenge";
        var first = await SocialFixture.Post(player, challenge, body);
        await Win(player, first);
        var reward = await SocialFixture.Get(player, RewardPath(first));
        AssertReward(reward, 200, 20, 5, 7);
        AssertScore(reward, 1990, 10, 180);
        var page = await SocialFixture.Get(player, Tower);
        Assert.Equal(200, page.GetProperty("highestCleared").GetInt32());
        Assert.Equal(200, page.GetProperty("currentStage").GetInt32());
        Assert.Equal(2000, page.GetProperty("score").GetInt32());
        Assert.Equal("gold", page.GetProperty("rankId").GetString());
        Assert.Equal(5, page.GetProperty("division").GetInt32());
        Assert.All(page.GetProperty("stages").EnumerateArray(), stage => Assert.True(stage.GetProperty("cleared").GetBoolean()));
        Assert.Equal(0, page.GetProperty("crystals").GetInt64());
        foreach (var (path, balance) in new[] { ("silver/3", 120), ("silver/2", 240), ("silver/1", 360), ("gold/5", 540) })
        {
            string claim = Tower + "/ranks/" + path + "/claim";
            Assert.Equal(balance, (await SocialFixture.Post(player, claim, new { })).GetProperty("crystals").GetInt64());
            Assert.Equal(balance, (await SocialFixture.Post(player, claim, new { })).GetProperty("crystals").GetInt64());
        }
        using var next = await player.PostAsync(Tower + "/ranks/gold/4/claim", null);
        Assert.Equal(HttpStatusCode.Conflict, next.StatusCode);
        using var invalid = await player.PostAsJsonAsync(Tower + "/stages/201/challenge", body with { requestId = SocialFixture.Id() });
        Assert.Equal(HttpStatusCode.NotFound, invalid.StatusCode);
        Assert.Equal("tower_stage_not_found", (await invalid.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        Assert.Equal(before.GetProperty("flags").GetInt32() - 1, (await SocialFixture.Get(player, Tower)).GetProperty("flags").GetInt32());
        var replay = await SocialFixture.Post(player, challenge, body with { requestId = SocialFixture.Id() });
        await Win(player, replay);
        var repeat = await SocialFixture.Get(player, RewardPath(replay));
        AssertReward(repeat, 200, 20, 5, 8);
        AssertScore(repeat, 2000, 0);
        var after = await SocialFixture.Get(player, Tower);
        Assert.Equal(2000, after.GetProperty("score").GetInt32());
        Assert.Equal(200, after.GetProperty("currentStage").GetInt32());
        Assert.Equal(50, after.GetProperty("conquestPoints").GetInt64());
        Assert.Equal(before.GetProperty("flags").GetInt32() - 2, after.GetProperty("flags").GetInt32());
        Assert.Equal(540, after.GetProperty("crystals").GetInt64());
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM arena_tower_clear WHERE first_battle_id=@p AND stage=200", first.GetProperty("roomId").GetString()!));
        Assert.Equal(4, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@p AND operation='arena.tower.claim_rank'", playerId));
    }

    [MySqlFact]
    public async Task RankClaimAtWalletLimitKeepsUnclaimedRewardAvailable()
    {
        await using var f = await SocialFixture.Create();
        var (c, playerId) = await f.Guest(); using var player = c;
        await SeedHistoricalClears(playerId, 1, 20);
        await SocialFixture.Get(player, "/api/summon");
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var balance = new MySqlCommand("""
            INSERT INTO summon_wallet_materials(player_id,realm_id,skystones)
            VALUES(@player,'undying-memory',@amount) ON DUPLICATE KEY UPDATE skystones=@amount
            """, db);
        balance.Parameters.AddWithValue("@player", playerId);
        balance.Parameters.AddWithValue("@amount", 999_999_941);
        await balance.ExecuteNonQueryAsync();
        const string claim = Tower + "/ranks/bronze/4/claim";
        using var overflow = await player.PostAsync(claim, null);
        Assert.Equal(HttpStatusCode.Conflict, overflow.StatusCode);
        Assert.Equal("resource_overflow", (await overflow.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        var current = await SocialFixture.Get(player, Tower);
        Assert.False(current.GetProperty("ranks")[1].GetProperty("claimed").GetBoolean());
        Assert.Equal(999_999_941, current.GetProperty("crystals").GetInt64());
        balance.Parameters["@amount"].Value = 999_999_940;
        await balance.ExecuteNonQueryAsync();
        var accepted = await SocialFixture.Post(player, claim, new { });
        Assert.True(accepted.GetProperty("ranks")[1].GetProperty("claimed").GetBoolean());
        Assert.Equal(1_000_000_000, accepted.GetProperty("crystals").GetInt64());
    }

    /// <summary>无参数，返回 Task。按页面关卡总数核对晋阶门槛，验证手动领奖、重试和重启后保持单次入账。</summary>
    [MySqlFact]
    public async Task RankRewardsRequireManualClaimAndOnlyCreditOnceAcrossRetriesAndRestarts()
    {
        await using var f = await SocialFixture.Create();
        var (c, playerId) = await f.Guest(); using var player = c;
        string hero = InventoryTests.AssertStarters(await InventoryTests.Read(player, default))[0];
        var initial = await SocialFixture.Get(player, Tower);
        Assert.Equal("bronze", initial.GetProperty("rankId").GetString());
        Assert.Equal(5, initial.GetProperty("division").GetInt32());
        Assert.Equal(0, initial.GetProperty("ranks")[0].GetProperty("skystones").GetInt32());
        var next = initial.GetProperty("ranks")[1];
        string claim = Tower + "/ranks/" + next.GetProperty("rankId").GetString() + "/" + next.GetProperty("division").GetInt32() + "/claim";
        int threshold = next.GetProperty("requiredScore").GetInt32();
        int amount = next.GetProperty("skystones").GetInt32();
        Assert.True(amount > 0);
        Assert.Equal(HttpStatusCode.NotFound, (await player.PostAsync(Tower + "/ranks/unknown/1/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsync(Tower + "/ranks/bronze/5/claim", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsync(claim, null)).StatusCode);
        int clears = (threshold - initial.GetProperty("score").GetInt32()) / 10;
        Assert.InRange(clears, 2, initial.GetProperty("stages").GetArrayLength());
        // Simulate historical first clears with a hole: the next win on stage 1 must count.
        await SeedHistoricalClears(playerId, 2, clears);
        var before = await SocialFixture.Get(player, Tower);
        Assert.Equal(threshold - 10, before.GetProperty("score").GetInt32());
        Assert.False(before.GetProperty("stages")[0].GetProperty("cleared").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, (await player.PostAsync(claim, null)).StatusCode);
        var invite = await SocialFixture.Post(player, Tower + "/stages/1/challenge",
            new { requestId = SocialFixture.Id(), heroInstanceIds = new[] { hero } });
        await Win(player, invite);
        var receipt = await SocialFixture.Get(player, RewardPath(invite));
        AssertScore(receipt, threshold - 10, 10, amount);
        var earned = await SocialFixture.Get(player, Tower);
        Assert.Equal(threshold, earned.GetProperty("score").GetInt32());
        Assert.Equal(next.GetProperty("division").GetInt32(), earned.GetProperty("division").GetInt32());
        Assert.Equal(next.GetProperty("rankId").GetString(), earned.GetProperty("rankId").GetString());
        Assert.Equal(earned.GetProperty("division").GetInt32(), receipt.GetProperty("division").GetInt32());
        Assert.Equal(earned.GetProperty("rankId").GetString(), receipt.GetProperty("rankId").GetString());
        Assert.False(earned.GetProperty("ranks")[1].GetProperty("claimed").GetBoolean());
        long balance = initial.GetProperty("crystals").GetInt64();
        Assert.Equal(balance, earned.GetProperty("crystals").GetInt64());
        await using var restart = f.Restart();
        using var client = restart.CreateBattleClient();
        client.DefaultRequestHeaders.Authorization = player.DefaultRequestHeaders.Authorization;
        var results = await Task.WhenAll(SocialFixture.Post(player, claim, new { }), SocialFixture.Post(client, claim, new { }));
        foreach (var page in results.Append(await SocialFixture.Get(client, Tower)))
        {
            Assert.Equal(balance + amount, page.GetProperty("crystals").GetInt64());
            Assert.True(page.GetProperty("ranks")[1].GetProperty("claimed").GetBoolean());
            Assert.Equal(threshold, page.GetProperty("score").GetInt32());
        }
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM summon_wallet_entry WHERE player_id=@p AND currency='skystones' AND operation_id LIKE 'tower-rank-%'", playerId));
        Assert.True(JsonElement.DeepEquals(receipt, await SocialFixture.Get(client, RewardPath(invite))));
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
