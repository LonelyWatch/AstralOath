using AstralOath.Shared.Battle;
using Xunit;

public sealed class SpecialtyStatsTests
{
    private static readonly BattleCatalogData Catalog = BattleBatch02Tests.Catalog();

    // Lv60, six stars, six awakenings. The ordinary definitions provide the fixed-pack growth
    // and awakening steps. Expected specialty panels are from the pinned Fribbels cache.
    [Theory]
    [InlineData("c3003", 0, 0, 500, 9, 703, 5914, 625, 114)]
    [InlineData("c3013", 0, 2000, 0, 9, 1081, 5402, 494, 120)]
    [InlineData("c3025", 0, 2500, 1500, 0, 1144, 6013, 624, 101)]
    [InlineData("c3035", 2000, 0, 0, 0, 1313, 4895, 543, 101)]
    [InlineData("c3041", 0, 2000, 0, 10, 849, 5256, 662, 111)]
    public void FullTreeMatchesTheFiveSpecialtyPanels(string baseHeroId, int attackBp, int healthBp,
        int defenseBp, int speedFlat, int attack, int health, int defense, int speed)
    {
        var (preset, steps) = Growth(baseHeroId);
        var stats = HeroStatCalculator.Calculate(preset, 60, 6, 6, steps, new HeroSpecialtyStats(attackBp, healthBp, defenseBp, speedFlat));
        Assert.Equal((attack, health, defense, speed), (stats.Attack, stats.MaxHealth, stats.Defense, stats.Speed));
    }

    [Theory]
    [InlineData(0, 6, 60, 1011)]
    [InlineData(5, 5, 50, 1013)]
    [InlineData(6, 6, 60, 1313)]
    public void FullTreeScalesUnawakenedGrowthAtTheRequestedProgression(
        int awakenings, int stars, int level, int attack)
    {
        var (preset, steps) = Growth("c3035");
        Assert.Equal(attack, HeroStatCalculator.Calculate(preset, level, stars, awakenings, steps, new HeroSpecialtyStats(2000, 0, 0, 0)).Attack);
    }

    [Fact]
    public void SpeedSetUsesThePanelIncludingTheSpecialtySpeedButExcludesFlatGearSpeedFromItsBasis()
    {
        var (preset, steps) = Growth("c3041");
        var plain = HeroStatCalculator.Calculate(preset, 60, 6, 6, steps);
        var specialty = HeroStatCalculator.Calculate(preset, 60, 6, 6, steps, new HeroSpecialtyStats(0, 2000, 0, 10));
        EquipmentPiece[] gear = [
            Piece("speed", "speed", 30),
            Piece("speed", "health", 0),
            Piece("speed", "health", 0),
            Piece("speed", "health", 0)
        ];

        Assert.Equal(156, EquipmentStatCalculator.Calculate(plain, gear).Speed);
        Assert.Equal(168, EquipmentStatCalculator.Calculate(specialty, gear).Speed);
    }

    [Fact]
    public void GearAttackPercentUsesTheSpecialtyPanelAndGearFlatAttackIsAddedAfterPercent()
    {
        var (preset, steps) = Growth("c3035");
        var plain = HeroStatCalculator.Calculate(preset, 60, 6, 6, steps);
        var specialty = HeroStatCalculator.Calculate(preset, 60, 6, 6, steps, new HeroSpecialtyStats(2000, 0, 0, 0));
        var gear = new[] { Piece("critical", "attack", 200, new EquipmentStat("attackPct", 4500)) };

        Assert.Equal(1858, EquipmentStatCalculator.Calculate(plain, gear).Attack);
        Assert.Equal(2103, EquipmentStatCalculator.Calculate(specialty, gear).Attack);
    }

    [Fact]
    public void GearHealthAndDefensePercentEachUseTheirSpecialtyPanel()
    {
        var (preset, steps) = Growth("c3025");
        var specialty = HeroStatCalculator.Calculate(preset, 60, 6, 6, steps, new HeroSpecialtyStats(0, 2500, 1500, 0));
        var gear = new[] { Piece("critical", "health", 500, new EquipmentStat("healthPct", 2000),
            new EquipmentStat("defensePct", 2000), new EquipmentStat("defense", 100)) };

        var stats = EquipmentStatCalculator.Calculate(specialty, gear);

        Assert.Equal((7715, 848), (stats.MaxHealth, stats.Defense));
    }

    [Fact]
    public void NullAndEmptyProfilesPreserveTheOriginal130PanelsAtMultipleGrowthPoints()
    {
        // The release catalog appends each new batch after the frozen 130 entries.
        var legacyHeroes = Catalog.heroes.Take(130).ToArray();
        Assert.Equal(130, legacyHeroes.Length);
        Assert.Equal("c3075", legacyHeroes[^1].id);
        foreach (var row in legacyHeroes)
        {
            var (preset, steps) = Growth(row.id);
            foreach (var (level, stars, awakenings) in new[] { (row.level, row.stars, row.awakenings),
                (1, preset.NativeStars, 0), (15, row.stars, 1) })
            {
                var legacy = Panel(HeroStatCalculator.Calculate(preset, level, stars, awakenings, steps));
                Assert.Equal(legacy, Panel(HeroStatCalculator.Calculate(preset, level, stars, awakenings, steps, null)));
                Assert.Equal(legacy, Panel(HeroStatCalculator.Calculate(preset, level, stars, awakenings, steps, new HeroSpecialtyStats(0, 0, 0, 0))));
            }
        }
    }

    [Theory]
    [InlineData(-1, 0, 0, 0, "attackPercentBp")]
    [InlineData(10001, 0, 0, 0, "attackPercentBp")]
    [InlineData(0, -1, 0, 0, "healthPercentBp")]
    [InlineData(0, 10001, 0, 0, "healthPercentBp")]
    [InlineData(0, 0, -1, 0, "defensePercentBp")]
    [InlineData(0, 0, 10001, 0, "defensePercentBp")]
    [InlineData(0, 0, 0, -1, "speedFlat")]
    [InlineData(0, 0, 0, 1001, "speedFlat")]
    public void ProfileRejectsValuesOutsideTheSupportedRange(
        int attackBp, int healthBp, int defenseBp, int speedFlat, string parameter)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            new HeroSpecialtyStats(attackBp, healthBp, defenseBp, speedFlat));
        Assert.Equal(parameter, error.ParamName);
    }

    private static (HeroGrowthPreset, HeroAwakeningStep[]) Growth(string id)
    {
        var hero = Catalog.heroes.Single(row => row.id == id);
        var growth = Catalog.growthPresets.Single(row => row.id == hero.growthPresetId);
        var preset = new HeroGrowthPreset(growth.id, growth.nativeStars, growth.attackCoefficientMilli,
            growth.healthCoefficientMilli, growth.defenseCoefficientMilli, growth.speedMilli);
        var steps = Catalog.awakeningSteps.Where(row => row.heroId == id).OrderBy(row => row.rank)
            .Select(row => new HeroAwakeningStep(row.rank, row.attackFlat, row.healthFlat, row.attackPercentBp,
                row.healthPercentBp, row.defensePercentBp, row.speedFlat, row.critChanceBp,
                row.critDamageBp, row.effectivenessBp, row.effectResistanceBp))
            .ToArray();
        return (preset, steps);
    }

    private static EquipmentPiece Piece(string set, string kind, int value, params EquipmentStat[] substats) =>
        new(set, new EquipmentStat(kind, value), substats);

    private static (int, int, int, int, int, int, int, int) Panel(BattleStats stats) =>
        (stats.Attack, stats.MaxHealth, stats.Defense, stats.Speed, stats.CritChanceBp,
            stats.CritDamageBp, stats.EffectivenessBp, stats.EffectResistanceBp);
}
