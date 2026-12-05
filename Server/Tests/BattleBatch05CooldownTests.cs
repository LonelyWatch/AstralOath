using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch05CooldownTests
{
    [Theory]
    [InlineData(0, false, 5)]
    [InlineData(3, false, 4)]
    [InlineData(0, true, 4)]
    [InlineData(3, true, 3)]
    public void RealKawerikMaxCooldownUsesJechtAwakeningAndEnhancement(int awakening, bool enhanced, int expected)
    {
        var data = BattleBatch02Tests.Catalog();
        Assert.Equal(5, data.skills.Single(s => s.id == "c3053.s3").cooldownTurns);
        var enemy = data.heroes.Single(h => h.id == "c1073");
        var preset = new BattleCatalogData.GrowthRow
        {
            id = "b05-cooldown-fast-kawerik", nativeStars = 5,
            attackCoefficientMilli = 1000, healthCoefficientMilli = 100000000,
            defenseCoefficientMilli = 60000, speedMilli = 500000
        };
        data.growthPresets = data.growthPresets.Append(preset).ToArray();
        enemy.growthPresetId = preset.id;
        int rank = enhanced ? data.enhancements.Count(e => e.skillId == "c3053.s3") : 0;
        var owned = new BattleOwnedHero("c3053", 60, 6, awakening, null, 0, null,
            new Dictionary<string, int> { ["c3053.s3"] = rank });
        var match = BattlePreviewFactory.CreateOwnedDuel("b05-max-cooldown", 17, data,
            [owned], [new BattleOwnedHero("c1073", 60, 6, 0)]);
        Assert.Equal("enemy-1", match.Snapshot.CurrentActorId);
        var result = BattleBatch04CatalogTests.Use(match, "c1073.s2", "ally-1");
        var reset = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.CooldownChanged &&
            e.TargetId == "ally-1" && e.SkillId == "c3053.s3");
        Assert.Equal(expected, reset.Amount);
    }
}
