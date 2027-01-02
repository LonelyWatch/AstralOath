using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class TowerDefenseTests
{
    // 无参数，返回 void。核对原有实战回复、自动行动录制、单步事件连续性及相同指令重试。
    [Fact]
    public void ReplayCapturesEachAutomaticOperationWithoutChangingLiveResponsesOrRetryingCommands()
    {
        var tower = new TowerCatalog();
        var stage = tower.Stage(20);
        TowerHero[] allies = [new("starter", "c1001", 1, 60, 6, 6, null, 0, [])];
        var opening = new List<BattlePreviewUpdate>();
        var recorded = tower.CreateRoom("tower-recorded", 42, allies, stage, openingSteps: opening);
        var original = tower.CreateRoom("tower-recorded", 42, allies, stage);
        var start = original.Read(0);
        Assert.Equal(0UL, opening[0].Snapshot.LastCommandSequence);
        Assert.Equal(start.Snapshot.LastCommandSequence + 1, (ulong)opening.Count);
        Assert.Equal(start.Events.Select(e => e.Sequence), opening.SelectMany(s => s.Events).Select(e => e.Sequence));
        var state = start.Snapshot;
        var actor = state.GetUnit(state.CurrentActorId);
        var target = state.Units.First(u => u.Slot.Side == BattleSide.Enemy && u.IsAlive);
        var command = new BattlePreviewCommand(state.RulesVersion, state.LastCommandSequence + 1, "attack",
            actor.InstanceId, actor.Form.SkillIds[0], target.InstanceId, false, original.ContentHash);
        var steps = new List<BattlePreviewUpdate>();
        var reply = recorded.SubmitRecorded(BattleSide.Ally, command, steps)!;
        Assert.Equal(BattleCommandStatus.Accepted, reply.Status);
        var expected = original.Submit(BattleSide.Ally, command)!;
        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(reply));
        Assert.True(steps.Count > 1);
        Assert.Same(reply.Snapshot, steps[^1].Snapshot);
        Assert.Equal(reply.Events, steps.SelectMany(s => s.Events));
        foreach (var step in steps)
        {
            Assert.Equal(state.LastCommandSequence + 1, step.Snapshot.LastCommandSequence);
            Assert.Equal(state.LastEventSequence + 1, step.Events[0].Sequence);
            Assert.Equal(step.Snapshot.LastEventSequence, step.Events[^1].Sequence);
            Assert.Equal(state.CurrentActorId, step.Events[0].SourceId);
            state = step.Snapshot;
        }
        steps.Clear();
        Assert.Equal(BattleCommandStatus.Duplicate, recorded.SubmitRecorded(BattleSide.Ally, command, steps)!.Status);
        Assert.Empty(steps);
    }

    /// <summary>无参数，返回 void。逐个核对 800 名守方的真实开局速度、站位及 131 关起的配装档次。</summary>
    [Fact]
    public void PublishedSpeedsIncludeAwakeningsSpecialtyAndSets()
    {
        var tower = new TowerCatalog();
        using var stream = typeof(TowerCatalog).Assembly.GetManifestResourceStream("AstralOath.ArenaTower")!;
        using var catalog = JsonDocument.Parse(stream);
        TowerHero[] allies = [new("starter", "c1001", 1, 60, 6, 6, null, 0, [])];
        // 独立验收时按固定种子导出真实开局快照。默认测试只做断言，不写文件。
        bool report = Environment.GetEnvironmentVariable("ASTRALOATH_TOWER_REPORT") == "1";
        var positions = new HashSet<(int Stage, int Slot)>();
        foreach (var stage in tower.Stages)
        {
            var authored = catalog.RootElement.GetProperty("stages")[stage.Stage - 1].GetProperty("defenders");
            var update = tower.CreateRoom("stats", 42, allies, stage).Read(0);
            var opening = update.OpeningSnapshot ?? update.Snapshot;
            foreach (var defender in opening.Units.Where(unit => unit.Slot.Side == BattleSide.Enemy))
            {
                var stats = defender.Stats;
                int slot = defender.Slot.Position;
                Assert.InRange(slot, 1, 4);
                var row = authored[slot - 1];
                Assert.Equal(row.GetProperty("speed").GetInt32(), stats.Speed);
                if (stage.Stage >= 131)
                {
                    int tier = 33 + (stage.Stage - 131) / 10;
                    Assert.EndsWith($"-{tier}", row.GetProperty("buildId").GetString(), StringComparison.Ordinal);
                }
                Assert.True(positions.Add((stage.Stage, slot)));
                Assert.Equal(stage.Defenders[slot - 1].HeroId, defender.DefinitionId);
                Assert.InRange(stats.CritChanceBp, 0, 10000);
                Assert.True(stats.MaxHealth > 0 && stats.Attack > 0 && stats.Defense > 0 && stats.Speed > 0);
                if (report)
                    Console.WriteLine($"TowerOpening,{stage.Stage},{slot},{defender.DefinitionId},{stats.Attack},{stats.MaxHealth}," +
                        $"{stats.Defense},{stats.Speed},{stats.CritChanceBp},{stats.CritDamageBp},{stats.EffectivenessBp},{stats.EffectResistanceBp}");
            }
        }
        Assert.Equal(800, positions.Count);
    }

    /// <summary>无参数，返回 void。核对训练队至 200 关的装备、星级、觉醒和适配职业的神器成长。</summary>
    [Fact]
    public void DefenseProgressesFromTrainingThroughFullyGearedTeams()
    {
        var tower = new TowerCatalog();
        Check(1, 1, 1, "normal");
        Check(20, 9, 19, "normal");
        Check(40, 27, 30, "good");
        Check(60, 42, 58, "heroic");
        Check(80, 55, 85, "epic");
        Check(90, 60, 85, "epic");
        Check(100, 60, 85, "epic");
        for (int number = 101; number <= 200; number++)
        {
            Check(number, 60, 85, "epic");
            Assert.All(tower.Stage(number).Defenders, d =>
                Assert.Equal((6, 6, 15, 30), (d.Stars, d.Awakenings, d.Enhance, d.ArtifactLevel)));
        }
        var heroes = ArenaBattleCatalog.ReadEmbeddedCatalog().Item1.heroes.ToDictionary(h => h.id);
        var artifacts = ArtifactCatalogReader.Load();
        int previousLevel = 0, previousArtifact = 0;
        foreach (var stage in tower.Stages)
        {
            foreach (var defender in stage.Defenders)
            {
                if (stage.Stage <= 60)
                {
                    Assert.Null(defender.ArtifactId);
                    Assert.Equal(0, defender.ArtifactLevel);
                    continue;
                }
                Assert.True(defender.ItemLevel >= previousLevel);
                Assert.NotNull(defender.ArtifactId);
                Assert.True(artifacts.TryGet(defender.ArtifactId, out var item));
                Assert.False(string.IsNullOrEmpty(item.Effect));
                Assert.Equal(heroes[defender.HeroId].heroClass, item.HeroClass);
                var level = defender.ArtifactLevel;
                Assert.InRange(level, Math.Max(3, previousArtifact), 30);
                previousLevel = defender.ItemLevel;
                previousArtifact = level;
            }
        }
        Assert.Equal(30, previousArtifact);

        // 按关号校验守方成长。number（int）为关号，level（int）为预期英雄等级，
        // itemLevel（int）和 grade（string）分别为预期装备等级和品级。返回 void。
        void Check(int number, int level, int itemLevel, string grade)
        {
            var stage = tower.Stage(number);
            Assert.Equal(level, stage.Level);
            Assert.All(stage.Defenders, d => { Assert.Equal(itemLevel, d.ItemLevel); Assert.Equal(grade, d.Grade); });
        }
    }

    // 无参数，核对第 100 关装备与神器及旧快照的冻结行为。返回 void。
    [Fact]
    public void Stage100AppliesRealGearAndArtifactsWhileOldSnapshotsStayArtifactFree()
    {
        var tower = new TowerCatalog();
        var final = tower.Stage(100);
        var roster = Open(final);
        Assert.True(roster["c2042"].MaxHealth >= 22000);
        Assert.True(roster["c1091"].EffectResistanceBp >= 16000);
        Assert.True(roster["c2015"].Speed >= 270);
        Assert.True(roster["c1109"].Attack >= 3800);
        Assert.InRange(roster["c1109"].CritChanceBp, 9500, 10000);

        var serialized = JsonSerializer.SerializeToNode(final, TowerCatalog.Json)!;
        foreach (var row in serialized["defenders"]!.AsArray())
        {
            row!.AsObject().Remove("artifactId");
            row.AsObject().Remove("artifactLevel");
        }
        var legacy = Open(serialized.Deserialize<TowerStage>(TowerCatalog.Json)!);
        var catalog = ArtifactCatalogReader.Load();
        foreach (var defender in final.Defenders)
        {
            var stat = roster[defender.HeroId];
            var old = legacy[defender.HeroId];
            var item = catalog.Get(defender.ArtifactId!);
            Assert.Equal(old.MaxHealth + item.HealthAt(30), stat.MaxHealth);
            Assert.Equal(old.Attack + item.AttackAt(30), stat.Attack);
        }
        Dictionary<string, BattleStats> Open(TowerStage stage)
        {
            TowerHero[] allies = [new("starter", "c1001", 1, 60, 6, 6, null, 0, [])];
            var update = tower.CreateRoom("stats", 42, allies, stage).Read(0);
            return (update.OpeningSnapshot ?? update.Snapshot).Units.Where(u => u.Slot.Side == BattleSide.Enemy)
                .ToDictionary(u => u.DefinitionId, u => u.Stats);
        }
    }
}
