using Xunit;
using AstralOath.Shared.Battle;
using AstralOath.Server.Inventory;

public sealed class HeroImprintBattleTests
{
    // 界面图标中的菱形按前、下、上、后编号，逐图核对两处亮点。
    [Theory]
    [InlineData("12", 1, 2)]
    [InlineData("13", 1, 3)]
    [InlineData("14", 1, 4)]
    [InlineData("23", 2, 3)]
    [InlineData("24", 2, 4)]
    [InlineData("34", 3, 4)]
    public void TeamImprintMatchesTheHighlightedDiamondsOnBothSides(string direction, int first, int second)
    {
        var data = BattleBatch02Tests.Catalog();
        var owner = Enumerable.Range(1, 4).First(slot => slot != first && slot != second);
        BattleSnapshot Start(bool enabled)
        {
            var team = Enumerable.Range(1, 4)
                .Select(slot => new BattleOwnedHero("c100" + slot, 60, 6, 6, null, 0, null, null,
                    enabled && slot == owner ? new BattleImprint(1, false, direction, "health", 150) : null)).ToArray();
            return BattlePreviewFactory.CreateOwnedDuel("imprint-direction", 1, data, team, team).Snapshot;
        }

        var baseline = Start(false);
        var release = Start(true);
        foreach (var unit in release.Units)
        {
            int before = baseline.GetUnit(unit.InstanceId).Stats.MaxHealth;
            bool applied = unit.Slot.Position == first || unit.Slot.Position == second;
            Assert.Equal(before + (applied ? 150 : 0), unit.Stats.MaxHealth);
        }
    }

    [Fact]
    public void ReleaseExcludesOwnerAndEnemiesWhileFocusOnlyBenefitsOwner()
    {
        BattleSnapshot Start(int rank, bool self)
        {
            var owner = new BattleOwnedHero("c1001", 60, 6, 6, null, 0, null, null, HeroImprints.Read("c1001", rank, self));
            var other = new BattleOwnedHero("c1002", 60, 6, 6);
            return BattlePreviewFactory.CreateOwnedDuel("imprint", 1, BattleBatch02Tests.Catalog(),
                [owner, other], [other], [2,4]).Snapshot;
        }
        var unmarked = Start(0, false);
        var release = Start(1, false);
        var focus = Start(1, true);
        foreach (string id in new[] { "ally-2", "ally-4", "enemy-1" })
        {
            int baseline = unmarked.GetUnit(id).MaximumHealth;
            Assert.Equal(baseline + (id == "ally-4" ? 150 : 0), release.GetUnit(id).MaximumHealth);
            Assert.Equal(baseline + (id == "ally-2" ? 230 : 0), focus.GetUnit(id).MaximumHealth);
        }
    }
}
