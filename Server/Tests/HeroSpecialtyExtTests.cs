using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class HeroSpecialtyExtTests
{
    private static readonly HeroGrowthPreset Preset = new("specialty-test", 3, 40200, 171800, 52800, 95625);
    private static readonly JsonSerializerOptions JsonOptions = new() { IncludeFields = true };

    [Theory]
    [InlineData("c4034", 1000, 1000, 0, 2500, 1000, 0)]
    [InlineData("c4042", 0, 0, 4000, 1500, 0, 4000)]
    public void FullTreeJsonContributesFlatBasisPointsToTheGrowthPanel(string heroId, int crit, int effectiveness,
        int resistance, int expectedCrit, int expectedEffectiveness, int expectedResistance)
    {
        var specialty = ReadRow(ProfileJson(heroId, crit, effectiveness, resistance)).ToStats();

        var panel = HeroStatCalculator.Calculate(Preset, 30, 4, 0, Array.Empty<HeroAwakeningStep>(), specialty);

        Assert.Equal((295, 2315, 307, 95, expectedCrit, 15000, expectedEffectiveness, expectedResistance), Panel(panel));
    }

    [Fact]
    public void FlatBasisPointsAddToAwakeningWithoutUsingAttackHealthOrDefenseMultipliers()
    {
        var specialty = ReadRow("""
            {"heroId":"test","attackPercentBp":5000,"healthPercentBp":4000,"defensePercentBp":2000,"speedFlat":10,
             "critChanceBp":1000,"effectivenessBp":1000,"effectResistanceBp":4000}
            """).ToStats();
        HeroAwakeningStep[] steps =
        [
            new(1, 20, 60, attackPercentBp: 300, healthPercentBp: 300, defensePercentBp: 300, speedFlat: 2,
                critChanceBp: 700, effectivenessBp: 300, effectResistanceBp: 1200)
        ];

        var panel = HeroStatCalculator.Calculate(Preset, 30, 4, 1, steps, specialty);

        // Pre-awakening 295/2315/307; specialty and awakening share this basis, then add flat bonuses.
        Assert.Equal((471, 3370, 377, 107, 3200, 15000, 1300, 5200), Panel(panel));
    }

    [Theory]
    [InlineData("c4034", 1000, 1000, 0, 2500, 1000, 0)]
    [InlineData("c4042", 0, 0, 4000, 1500, 0, 4000)]
    public void InitialBattleUnitUsesTheSameFullTreePanelBeforeAnyPassiveExecutes(string heroId, int crit,
        int effectiveness, int resistance, int expectedCrit, int expectedEffectiveness, int expectedResistance)
    {
        var specialty = ReadRow(ProfileJson(heroId, crit, effectiveness, resistance)).ToStats();
        var steps = Array.Empty<HeroAwakeningStep>();
        var definition = new HeroDefinition(heroId, "hero.test", BattleElement.Fire, "warrior", "aries",
            new BattleUnitForm("default", "skin.test", new[] { "skill.test" }), Preset, steps, null, specialty);

        var panel = HeroStatCalculator.Calculate(Preset, 30, 4, 0, steps, specialty);
        var unit = BattleUnit.CreateHero("unit.test", definition, new BattleSlot(BattleSide.Ally, 1), 30, 4, 0);

        Assert.Equal((295, 2315, 307, 95, expectedCrit, 15000, expectedEffectiveness, expectedResistance), Panel(unit.Stats));
        Assert.Equal(Panel(panel), Panel(unit.Stats));
        Assert.Equal(2315, unit.CurrentHealth);
    }

    [Fact]
    public void LegacyFourArgumentProfileKeepsItsPublishedCalculation()
    {
        var specialty = new HeroSpecialtyStats(5000, 4000, 2000, 10);
        HeroAwakeningStep[] steps =
        [
            new(1, 20, 60, attackPercentBp: 300, healthPercentBp: 300, defensePercentBp: 300, speedFlat: 2,
                critChanceBp: 700, effectivenessBp: 300, effectResistanceBp: 1200)
        ];

        var panel = HeroStatCalculator.Calculate(Preset, 30, 4, 1, steps, specialty);

        Assert.Equal((471, 3370, 377, 107, 2200, 15000, 300, 1200), Panel(panel));
    }

    [Fact]
    public void MissingNewJsonFieldsAndExplicitZerosKeepTheLegacyPanel()
    {
        var legacy = ReadRow("""
            {"heroId":"test","attackPercentBp":0,"healthPercentBp":0,"defensePercentBp":0,"speedFlat":0}
            """).ToStats();
        var zeros = ReadRow(ProfileJson("test", 0, 0, 0)).ToStats();

        var legacyPanel = HeroStatCalculator.Calculate(Preset, 30, 4, 0, Array.Empty<HeroAwakeningStep>(), legacy);
        var zeroPanel = HeroStatCalculator.Calculate(Preset, 30, 4, 0, Array.Empty<HeroAwakeningStep>(), zeros);

        Assert.Equal((295, 2315, 307, 95, 1500, 15000, 0, 0), Panel(legacyPanel));
        Assert.Equal((295, 2315, 307, 95, 1500, 15000, 0, 0), Panel(zeroPanel));
    }

    [Theory]
    [InlineData("critChanceBp", -1)]
    [InlineData("critChanceBp", 10001)]
    [InlineData("effectivenessBp", -1)]
    [InlineData("effectivenessBp", 100001)]
    [InlineData("effectResistanceBp", -1)]
    [InlineData("effectResistanceBp", 100001)]
    public void InvalidFlatBasisPointsAreRejectedWhenJsonBecomesAProfile(string field, int value)
    {
        var fields = new Dictionary<string, object>
        {
            ["heroId"] = "test", ["attackPercentBp"] = 0, ["healthPercentBp"] = 0,
            ["defensePercentBp"] = 0, ["speedFlat"] = 0,
            ["critChanceBp"] = 0, ["effectivenessBp"] = 0, ["effectResistanceBp"] = 0
        };
        fields[field] = value;
        var row = ReadRow(JsonSerializer.Serialize(fields));

        Assert.Throws<ArgumentOutOfRangeException>(() => row.ToStats());
    }

    [Fact]
    public void LegalUpperBoundsRemainRawPanelValuesRatherThanEarlyCombatClamps()
    {
        var specialty = ReadRow(ProfileJson("test", 10000, 100000, 100000)).ToStats();

        var panel = HeroStatCalculator.Calculate(Preset, 30, 4, 0, Array.Empty<HeroAwakeningStep>(), specialty);

        Assert.Equal((11500, 100000, 100000), (panel.CritChanceBp, panel.EffectivenessBp, panel.EffectResistanceBp));
    }

    private static BattleCatalogData.SpecialtyRow ReadRow(string json) =>
        JsonSerializer.Deserialize<BattleCatalogData.SpecialtyRow>(json, JsonOptions)!;

    private static string ProfileJson(string heroId, int crit, int effectiveness, int resistance) =>
        JsonSerializer.Serialize(new
        {
            heroId, attackPercentBp = 0, healthPercentBp = 0, defensePercentBp = 0, speedFlat = 0,
            critChanceBp = crit, effectivenessBp = effectiveness, effectResistanceBp = resistance
        });

    private static (int, int, int, int, int, int, int, int) Panel(BattleStats stats) =>
        (stats.Attack, stats.MaxHealth, stats.Defense, stats.Speed, stats.CritChanceBp,
            stats.CritDamageBp, stats.EffectivenessBp, stats.EffectResistanceBp);
}
