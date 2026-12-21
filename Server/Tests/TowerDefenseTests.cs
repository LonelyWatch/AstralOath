using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.ArenaTower;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class TowerDefenseTests
{
    [Fact]
    public void PublishedSpeedsIncludeAwakeningsSpecialtyAndSets()
    {
        var tower = new TowerCatalog();
        using var stream = typeof(TowerCatalog).Assembly.GetManifestResourceStream("AstralOath.ArenaTower")!;
        using var catalog = JsonDocument.Parse(stream);
        TowerHero[] allies = [new("starter", "c1001", 1, 60, 6, 6, null, 0, [])];
        foreach (var stage in tower.Stages)
        {
            var authored = catalog.RootElement.GetProperty("stages")[stage.Stage - 1].GetProperty("defenders");
            var update = tower.CreateRoom("stats", 42, allies, stage).Read(0);
            var opening = update.OpeningSnapshot ?? update.Snapshot;
            foreach (var defender in opening.Units.Where(unit => unit.Slot.Side == BattleSide.Enemy))
            {
                Assert.Equal(authored[defender.Slot.Position - 1].GetProperty("speed").GetInt32(), defender.Stats.Speed);
                Assert.InRange(defender.Stats.CritChanceBp, 0, 10000);
            }
        }
    }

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

        void Check(int number, int level, int itemLevel, string grade)
        {
            var stage = tower.Stage(number);
            Assert.Equal(level, stage.Level);
            Assert.All(stage.Defenders, d => { Assert.Equal(itemLevel, d.ItemLevel); Assert.Equal(grade, d.Grade); });
        }
    }

    [Fact]
    public void FinalDefenseAppliesRealGearAndArtifactsWhileOldSnapshotsStayArtifactFree()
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
