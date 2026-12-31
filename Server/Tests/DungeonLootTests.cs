using System.Text.Json;
using AstralOath.Shared.Battle;
using AstralOath.Server.Dungeons;
using AstralOath.Server.Inventory;
using Xunit;

public sealed class DungeonLootTests
{
    // 无参数，校验全关卡的装备容量准入条件。返回 void。
    [Fact]
    public void AllConfiguredStagesHaveAnEquipmentCompatibleEntryGate()
    {
        var catalog = ReadCatalog();
        Assert.Equal(64, catalog.Stages.Length);
        foreach (var stage in catalog.Stages)
        {
            Assert.True(DungeonStore.CanDropEquipment(catalog, stage), stage.Id);
            if (stage.TypeId is not ("equipment" or "accessory"))
                Assert.Empty(DungeonStore.FreezeEquipment(catalog, stage, 0));
        }
    }

    public static IEnumerable<object[]> EquipmentStages() => ReadCatalog().Stages
        .Where(stage => stage.TypeId is "equipment" or "accessory").Select(stage => new object[] { stage.Id });

    [Theory]
    [MemberData(nameof(EquipmentStages))]
    public void OneHundredSeedsReproduceCompleteZeroEnhancementItemsInsideConfiguredPools(string stageId)
    {
        var catalog = ReadCatalog();
        var stage = catalog.Stage(stageId);
        var selection = catalog.Types.Single(type => type.Id == stage.TypeId).EquipmentSelection!;
        var table = catalog.EquipmentDropTables.Single(drop => drop.Id == stage.EquipmentDropTableId);
        bool equipment = stage.TypeId == "equipment";
        var sizes = new HashSet<int>();
        for (ulong seed = 0; seed < 100; seed++)
        {
            var first = DungeonStore.FreezeEquipment(catalog, stage, seed);
            var second = DungeonStore.FreezeEquipment(catalog, stage, seed);
            Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(second));
            sizes.Add(first.Length);
            if (equipment) Assert.Contains(first, item => item.SetId == "speed");
            Assert.All(first, item =>
            {
                Assert.Equal(0, item.EnhanceLevel);
                Assert.False(string.IsNullOrEmpty(item.TemplateId));
                Assert.False(string.IsNullOrEmpty(item.EnhancementProfileId));
                Assert.True(item.MainStat.Value > 0);
                Assert.Contains(item.Slot, selection.Slots.Select(slot => slot.Id));
                Assert.Contains(item.SetId, selection.Sets.Select(set => set.Id));
                Assert.Contains(table.Rows, row => row.ItemLevel == item.ItemLevel && row.Grade == item.Grade && row.ProbabilityBp > 0);
                Assert.True(DungeonEquipFactory.CanGenerate(item.ItemLevel, item.Grade, item.Slot, item.SetId));
                Assert.Equal(item.Substats.Length, item.Substats.Select(stat => stat.Kind).Distinct().Count());
                Assert.DoesNotContain(item.Substats, stat => stat.Kind == item.MainStat.Kind);
                Assert.All(item.Substats, stat =>
                {
                    var values = EquipmentEnhancementEngine.Distribution(item.ItemLevel, item.Grade, stat.Kind)
                        .Select(row => row.Value).ToArray();
                    int unit = stat.Kind is "attack" or "health" or "defense" or "speed" ? 1 : 100;
                    int cutoff = values.Max() * 4 / 5;
                    int floor = equipment ? values.Where(v => v <= cutoff).DefaultIfEmpty(values.Min()).Max() : values.Min();
                    Assert.True(stat.Value > 0);
                    Assert.Contains(stat.Value, values.Where(v => v >= floor).Select(v => v * unit));
                });
            });
        }
        Assert.Equal(equipment ? new[] { 2, 3 } : new[] { 1 }, sizes.Order());
    }

    [Fact]
    public void EpicDropsIncludeTheRoundedDownPercentageAndRetainTheFullAccessoryRange()
    {
        var catalog = ReadCatalog();
        var equipment = catalog.Stages.First(s => s.TypeId == "equipment");
        var accessory = catalog.Stages.First(s => s.TypeId == "accessory");
        int[] AttackPercent(DungeonStage stage)
        {
            int index = Array.FindIndex(catalog.EquipmentDropTables, t => t.Id == stage.EquipmentDropTableId);
            catalog.EquipmentDropTables[index] = new DungeonDropTable(stage.EquipmentDropTableId!, [new(85, "epic", 10000)]);
            return Enumerable.Range(0, 256)
                .SelectMany(seed => DungeonStore.FreezeEquipment(catalog, stage, (ulong)seed))
                .SelectMany(item => item.Substats).Where(s => s.Kind == "attackPct")
                .Select(s => s.Value).Distinct().Order().ToArray();
        }
        Assert.Equal(new[] { 600, 700, 800 }, AttackPercent(equipment));
        Assert.Equal(new[] { 400, 500, 600, 700, 800 }, AttackPercent(accessory));
    }

    [Fact]
    public void SpeedFloorKeepsBothLegalTiersAndDoesNotChangeLaterEnhancementRolls()
    {
        // Epic speed rolls have weights 33223 at +4 and 332 at +5. No weight from +2/+3 is carried over.
        int Draw(int ticket) => EquipmentEnhancementEngine.RollValue(85, "epic", "speed", bound =>
        {
            Assert.Equal(33223 + 332, bound);
            return ticket;
        }, minimumPercentOfMax: 80);
        Assert.Equal(4, Draw(0));
        Assert.Equal(4, Draw(33222));
        Assert.Equal(5, Draw(33223));
        Assert.Equal(2, EquipmentEnhancementEngine.RollValue(85, "epic", "speed", _ => 0));
    }

    [Fact]
    public void EveryEquipmentAndAccessoryDifficultyCanRollEveryRegisteredSet()
    {
        var catalog = ReadCatalog();
        Assert.Equal(24, EquipmentSets.Ids.Count);
        Assert.Equal(EquipmentSets.Ids, EquipmentEnhancementSource.AllowedSets());
        foreach (var stage in catalog.Stages.Where(s => s.TypeId is "equipment" or "accessory"))
        {
            var pool = catalog.Types.Single(t => t.Id == stage.TypeId).EquipmentSelection!.Sets;
            Assert.Equal(EquipmentSets.Ids, pool.Select(row => row.Id));
            Assert.Equal(10000, pool.Sum(row => row.WeightBp));
            Assert.All(pool, row => Assert.InRange(row.WeightBp, 416, 417));
            var remaining = EquipmentSets.Ids.ToHashSet(StringComparer.Ordinal);
            for (ulong seed = 0; seed < 1024 && remaining.Count != 0; seed++)
                remaining.ExceptWith(DungeonStore.FreezeEquipment(catalog, stage, seed).Select(item => item.SetId));
            Assert.Empty(remaining);
        }
    }

    [Fact]
    public void NormalAndGoodItemsRemainReachableAtEveryConfiguredEquipmentTier()
    {
        var catalog = ReadCatalog();
        var stages = catalog.Stages.Where(stage => stage.TypeId is "equipment" or "accessory").ToArray();
        Assert.Equal(16, stages.Length);
        foreach (var stage in stages)
        {
            var table = catalog.EquipmentDropTables.Single(drop => drop.Id == stage.EquipmentDropTableId);
            Assert.Contains(table.Rows, row => row.Grade == "normal" && row.ProbabilityBp > 0);
            Assert.Contains(table.Rows, row => row.Grade == "good" && row.ProbabilityBp > 0);
            var remaining = new HashSet<string>(StringComparer.Ordinal) { "normal", "good" };
            // Deterministic reachability search, not an assertion that100 random rolls guarantee either quality.
            for (ulong seed = 0; seed < 8192 && remaining.Count != 0; seed++)
                remaining.ExceptWith(DungeonStore.FreezeEquipment(catalog, stage, seed).Select(item => item.Grade));
            Assert.True(remaining.Count == 0, stage.Id + " cannot reach configured normal/good equipment.");
        }
    }

    private static DungeonCatalog ReadCatalog()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Config", "Dungeons"))) root = root.Parent;
        return DungeonCatalog.Parse(File.ReadAllText(Path.Combine(root?.FullName ?? throw new InvalidOperationException("Repository source missing."), "Config", "Dungeons", "Catalog.json")));
    }
}
