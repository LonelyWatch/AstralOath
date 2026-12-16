using System.Text.Json;
using AstralOath.Shared.Battle;
using AstralOath.Server.Dungeons;
using AstralOath.Server.Inventory;
using Xunit;

public sealed class DungeonLootTests
{
    [Fact]
    public void AllFortyNineConfiguredStagesHaveAnEquipmentCompatibleEntryGate()
    {
        var catalog = ReadCatalog();
        Assert.Equal(49, catalog.Stages.Length);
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
        for (ulong seed = 0; seed < 100; seed++)
        {
            var first = Assert.Single(DungeonStore.FreezeEquipment(catalog, stage, seed));
            var second = Assert.Single(DungeonStore.FreezeEquipment(catalog, stage, seed));
            Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(second));
            Assert.Equal(0, first.EnhanceLevel);
            Assert.False(string.IsNullOrEmpty(first.TemplateId));
            Assert.False(string.IsNullOrEmpty(first.EnhancementProfileId));
            Assert.True(first.MainStat.Value > 0);
            Assert.Contains(first.Slot, selection.Slots.Select(slot => slot.Id));
            Assert.Contains(first.SetId, selection.Sets.Select(set => set.Id));
            Assert.Contains(table.Rows, row => row.ItemLevel == first.ItemLevel && row.Grade == first.Grade && row.ProbabilityBp > 0);
            Assert.True(DungeonEquipFactory.CanGenerate(first.ItemLevel, first.Grade, first.Slot, first.SetId));
            Assert.Equal(first.Substats.Length, first.Substats.Select(stat => stat.Kind).Distinct().Count());
            Assert.DoesNotContain(first.Substats, stat => stat.Kind == first.MainStat.Kind);
            Assert.All(first.Substats, stat => Assert.True(stat.Value > 0));
        }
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
                remaining.Remove(Assert.Single(DungeonStore.FreezeEquipment(catalog, stage, seed)).SetId);
            Assert.Empty(remaining);
        }
    }

    [Fact]
    public void NormalAndGoodItemsRemainReachableAtEveryConfiguredEquipmentTier()
    {
        var catalog = ReadCatalog();
        var stages = catalog.Stages.Where(stage => stage.TypeId is "equipment" or "accessory").ToArray();
        Assert.Equal(14, stages.Length);
        foreach (var stage in stages)
        {
            var table = catalog.EquipmentDropTables.Single(drop => drop.Id == stage.EquipmentDropTableId);
            Assert.Contains(table.Rows, row => row.Grade == "normal" && row.ProbabilityBp > 0);
            Assert.Contains(table.Rows, row => row.Grade == "good" && row.ProbabilityBp > 0);
            var remaining = new HashSet<string>(StringComparer.Ordinal) { "normal", "good" };
            // Deterministic reachability search, not an assertion that100 random rolls guarantee either quality.
            for (ulong seed = 0; seed < 8192 && remaining.Count != 0; seed++)
                remaining.Remove(Assert.Single(DungeonStore.FreezeEquipment(catalog, stage, seed)).Grade);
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
