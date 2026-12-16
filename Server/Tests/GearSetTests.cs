using AstralOath.Shared.Battle;
using Xunit;

namespace AstralOath.Server.Tests;

public sealed class GearSetTests
{
    private static EquipmentPiece[] Wear(string id, int n) =>
        Enumerable.Repeat(new EquipmentPiece(id, new("attack", 0), []), n).ToArray();

    [Theory]
    [InlineData("attack", 4)]
    [InlineData("health", 2)]
    [InlineData("defense", 2)]
    [InlineData("critical", 2)]
    [InlineData("hit", 2)]
    [InlineData("resistance", 2)]
    [InlineData("speed", 4)]
    [InlineData("destruction", 4)]
    [InlineData("lifesteal", 4)]
    [InlineData("counter", 4)]
    [InlineData("unity", 2)]
    [InlineData("immunity", 2)]
    [InlineData("rage", 4)]
    [InlineData("revenge", 4)]
    [InlineData("injury", 4)]
    [InlineData("penetration", 2)]
    [InlineData("protection", 4)]
    [InlineData("torrent", 2)]
    [InlineData("revenant", 4)]
    [InlineData("riposte", 4)]
    [InlineData("opener", 4)]
    [InlineData("chase", 2)]
    [InlineData("weak", 4)]
    [InlineData("might", 2)]
    public void OnlyWholeSetsAreCounted(string id, int count)
    {
        Assert.Empty(EquipmentStatCalculator.ActiveSets(Wear(id, count - 1)));
        var active = Assert.Single(EquipmentStatCalculator.ActiveSets(Wear(id, 6)));
        Assert.Equal(id, active.Key);
        Assert.Equal(6 / count, active.Value);
    }

    [Fact]
    public void SetsScaleBaseStatsBeforeFlatStatsAndDoNotConfuseDifferentPairs()
    {
        var bare = new BattleStats(1000, 5000, 500, 100);
        BattleStats Pair(string one, string two) =>
            EquipmentStatCalculator.Calculate(bare, [.. Wear(one, 4), .. Wear(two, 2)]);
        Assert.Equal(1450, Pair("attack", "defense").Attack);
        Assert.Equal(600, Pair("attack", "defense").Defense);
        Assert.Equal(21000, Pair("destruction", "health").CritDamageBp);
        Assert.Equal(6000, Pair("destruction", "health").MaxHealth);
        Assert.Equal(115, Pair("weak", "hit").Speed);
        Assert.Equal(2000, Pair("weak", "hit").EffectivenessBp);
        Assert.Equal(112, Pair("revenge", "resistance").Speed);
        Assert.Equal(2000, Pair("revenge", "resistance").EffectResistanceBp);
        Assert.Equal(115, Pair("revenant", "critical").Speed);
        Assert.Equal(5500, Pair("opener", "torrent").MaxHealth);
        Assert.Equal(3500, Pair("torrent", "torrent").MaxHealth);
        Assert.Equal(8000, Pair("health", "health").MaxHealth);
        Assert.Throws<ArgumentException>(() => Wear("dummy", 1));
    }
}
