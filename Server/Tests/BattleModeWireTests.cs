using System.Reflection;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleModeWireTests
{
    [Theory]
    [InlineData(BattleMode.Pve)]
    [InlineData(BattleMode.Pvp)]
    public void SnapshotHydrationPreservesTheAuthoritativeMode(BattleMode mode)
    {
        // Before the new optional field exists this invokes the real legacy bridge;
        // its Pvp result must fail by returning Pve, not by missing-method/setup failure.
        var method = typeof(BattlePresentationWire).GetMethods().Single(m => m.Name == "Snapshot");
        object?[] legacy = ["wire-mode", BattlePreviewFactory.RulesVersion, 7UL, 12UL, 3, null,
            BattleOutcome.AllyVictory, 14, 6, Array.Empty<BattleUnitSnapshot>()];
        var args = method.GetParameters().Select((parameter, index) => index < legacy.Length ? legacy[index] :
            parameter.Name == "mode" ? (object)mode : parameter.DefaultValue).ToArray();
        var snapshot = Assert.IsType<BattleSnapshot>(method.Invoke(null, args));
        Assert.Equal(mode, snapshot.Mode);
        Assert.Equal("wire-mode", snapshot.BattleId);
        Assert.Equal(7UL, snapshot.LastCommandSequence);
        Assert.Equal(12UL, snapshot.LastEventSequence);
        Assert.Equal(3, snapshot.TurnNumber);
        Assert.Equal(BattleOutcome.AllyVictory, snapshot.Outcome);
        Assert.Equal(14, snapshot.AllySoul);
        Assert.Equal(6, snapshot.EnemySoul);
    }

    [Fact]
    public void ExistingSnapshotCallRemainsSourceCompatibleAndDefaultsToPve()
    {
        var snapshot = BattlePresentationWire.Snapshot("legacy-mode", BattlePreviewFactory.RulesVersion,
            0, 0, 1, null, BattleOutcome.EnemyVictory, 0, 0, Array.Empty<BattleUnitSnapshot>());
        Assert.Equal(BattleMode.Pve, snapshot.Mode);
    }
}
