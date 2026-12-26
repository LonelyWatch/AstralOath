using AstralOath.Server.Inventory;
using Xunit;

public class ReforgeTests
{
    /// <summary>返回带有五次真实强化分配的 +15 装备样本，无参数。</summary>
    private static OwnedEquipment Weapon() => new("id", "weapon", "weapon", "speed", 85, 15, "epic",
        new("attack", 500), [new("attackPct", 2200, 3), new("effectivenessBp", 700, 0),
            new("healthPct", 1000, 1), new("speed", 6, 1)], "worn", 82032, true, Locked: true);

    /// <summary>无参数。断言录屏里的四条增幅及不符合条件的装备，不返回值。</summary>
    [Fact]
    public void ReforgeRequiresFullLevelAndKnownRolls()
    {
        var piece = Weapon();
        var plan = Assert.IsType<ReforgePreview>(EquipmentReforge.Preview(piece));
        Assert.Equal(525, plan.MainValue);
        Assert.Equal(new[] {2700,800,1300,7}, plan.Values);
        Assert.Null(EquipmentReforge.Preview(piece with { EnhanceLevel = 14 }));
        Assert.Null(EquipmentReforge.Preview(piece with { ItemLevel = 90 }));
        Assert.Null(EquipmentReforge.Preview(piece with { ItemLevel = 88 }));
        Assert.Null(EquipmentReforge.Preview(piece with { EnhancementSupported = false }));
        Assert.Null(EquipmentReforge.Preview(piece with { MainStat = new("attack", 514) }));
        Assert.Null(EquipmentReforge.Preview(piece with { Substats = piece.Substats.Take(3).ToArray() }));
        foreach (int? count in new int?[]{null, -1, 0, 5, 6})
        {
            var invalid = piece.Substats.ToArray();
            invalid[0] = invalid[0] with { EnhancementCount = count };
            Assert.Null(EquipmentReforge.Preview(piece with { Substats = invalid }));
        }
        foreach (var source in EquipmentEnhancementCatalog.Rules.Profiles.Where(row=>row.ItemLevel == 85))
        {
            var quality = EquipmentEnhancementCatalog.Qualities.Single(q=>q.Grade == source.Grade);
            var values = EquipmentEnhancementEngine.LegalSubstats(source.Slot, source.MainKind).Take(4)
                .Select((k,index)=>new OwnedEquipmentStat(k, 10, index == 0 ? 5-quality.AddMilestones.Length : 0)).ToArray();
            var instance = piece with { Grade = source.Grade, Slot = source.Slot, Xp = source.XpThresholds[15],
                MainStat = new(source.MainKind, source.MainValues[15]), Substats = values };
            var result = Assert.IsType<ReforgePreview>(EquipmentReforge.Preview(instance));
            Assert.True(result.MainValue > instance.MainStat.Value);
        }
    }

    /// <summary>kind 为词条，amounts 为强化零至五次的增量。验证固定值、基点和速度上限，不返回值。</summary>
    [Theory]
    [InlineData("speed", 0, 1, 2, 3, 4, 4)]
    [InlineData("attack", 11, 22, 33, 44, 55, 66)]
    [InlineData("defense", 9, 18, 27, 36, 45, 54)]
    [InlineData("health", 56, 112, 168, 224, 280, 336)]
    [InlineData("attackPct", 100, 300, 400, 500, 700, 800)]
    [InlineData("healthPct", 100, 300, 400, 500, 700, 800)]
    [InlineData("defensePct", 100, 300, 400, 500, 700, 800)]
    [InlineData("effectivenessBp", 100, 300, 400, 500, 700, 800)]
    [InlineData("resistanceBp", 100, 300, 400, 500, 700, 800)]
    [InlineData("critChanceBp", 100, 200, 300, 400, 500, 600)]
    [InlineData("critDamageBp", 100, 200, 300, 400, 600, 700)]
    public void ReforgeIncrements(string kind, params int[] amounts)
    {
        Assert.Equal(amounts, Enumerable.Range(0, 6).Select(i=>EquipmentReforge.Increment(kind, i)));
    }
}
