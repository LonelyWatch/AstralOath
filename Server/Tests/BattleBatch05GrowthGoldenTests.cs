// B05 independent golden validation from fixed source rows and the pinned endpoint model.
// Golden inputs: fixed r4262 raw awakening rows + approved pinned calc.source endpoint model.
// GrowthProof SHA256: a50659c458910685e9c3597f0e0403e036d185f0819faaa1a1f84fcf0112d373
// Independently checked by Fraction arithmetic; this does not claim original UNIT.calc was decoded.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch05GrowthGoldenTests
{
    public static IEnumerable<object[]> Endpoints()
    {
        yield return new object[] { "c3041", 1, 3, 0, new[] { 53, 214, 73, 95, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3041", 60, 6, 0, new[] { 608, 4030, 662, 95, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3041", 60, 6, 6, new[] { 849, 4450, 662, 101, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3042", 1, 3, 0, new[] { 34, 218, 74, 98, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3042", 60, 6, 0, new[] { 390, 4111, 669, 98, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3042", 60, 6, 6, new[] { 540, 4900, 729, 98, 1500, 15000, 0, 1200 } };
        yield return new object[] { "c3043", 1, 3, 0, new[] { 72, 186, 67, 110, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3043", 60, 6, 0, new[] { 816, 3505, 606, 110, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3043", 60, 6, 6, new[] { 1039, 3925, 606, 114, 2700, 15000, 0, 0 } };
        yield return new object[] { "c3044", 1, 3, 0, new[] { 34, 220, 73, 96, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3044", 60, 6, 0, new[] { 390, 4152, 666, 96, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3044", 60, 6, 6, new[] { 540, 5319, 705, 96, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3045", 1, 3, 0, new[] { 65, 226, 68, 106, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3045", 60, 6, 0, new[] { 735, 4273, 617, 106, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3045", 60, 6, 6, new[] { 885, 4693, 617, 110, 1500, 15000, 1800, 1800 } };
        yield return new object[] { "c3051", 1, 3, 0, new[] { 72, 186, 67, 110, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3051", 60, 6, 0, new[] { 816, 3505, 606, 110, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3051", 60, 6, 6, new[] { 1039, 3925, 606, 114, 2700, 15000, 0, 0 } };
        yield return new object[] { "c3052", 1, 3, 0, new[] { 76, 216, 66, 101, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3052", 60, 6, 0, new[] { 862, 4071, 599, 101, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3052", 60, 6, 6, new[] { 1063, 4491, 599, 101, 2700, 15000, 1800, 0 } };
        yield return new object[] { "c3053", 1, 3, 0, new[] { 58, 186, 66, 101, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3053", 60, 6, 0, new[] { 662, 3505, 599, 101, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3053", 60, 6, 6, new[] { 812, 3925, 599, 107, 1500, 15000, 1200, 1800 } };
        yield return new object[] { "c3054", 1, 3, 0, new[] { 34, 218, 74, 98, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3054", 60, 6, 0, new[] { 390, 4111, 669, 98, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3054", 60, 6, 6, new[] { 540, 4900, 729, 98, 1500, 15000, 0, 1200 } };
        yield return new object[] { "c3055", 1, 3, 0, new[] { 69, 229, 64, 105, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3055", 60, 6, 0, new[] { 780, 4313, 585, 105, 1500, 15000, 0, 0 } };
        yield return new object[] { "c3055", 60, 6, 6, new[] { 930, 5121, 585, 115, 1500, 15000, 0, 0 } };
    }

    [Theory]
    [MemberData(nameof(Endpoints))]
    public void NativeGrowthAndAwakeningsMatchTheThreeIndependentGoldenEndpoints(
        string hero, int level, int stars, int rank, int[] expected)
    {
        var data = Catalog();
        var h = Assert.Single(data.heroes, h => h.id == hero);
        var p = Assert.Single(data.growthPresets, p => p.id == h.growthPresetId);
        var growth = new HeroGrowthPreset(p.id, p.nativeStars, p.attackCoefficientMilli,
            p.healthCoefficientMilli, p.defenseCoefficientMilli, p.speedMilli);
        var steps = data.awakeningSteps.Where(s => s.heroId == hero).OrderBy(s => s.rank)
            .Select(s => new HeroAwakeningStep(s.rank, s.attackFlat, s.healthFlat, s.attackPercentBp,
                s.healthPercentBp, s.defensePercentBp, s.speedFlat, s.critChanceBp,
                s.critDamageBp, s.effectivenessBp, s.effectResistanceBp)).ToArray();
        var actual = HeroStatCalculator.Calculate(growth, level, stars, rank, steps);
        Assert.Equal(expected, new[] { actual.Attack, actual.MaxHealth, actual.Defense, actual.Speed,
            actual.CritChanceBp, actual.CritDamageBp, actual.EffectivenessBp, actual.EffectResistanceBp });
    }

    public static IEnumerable<object[]> AwakeningSourceRows()
    {
        yield return new object[] { "c3041", 1, new[] { 20, 60, 300, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3041", 2, new[] { 20, 60, 0, 0, 0, 2, 0, 0, 0, 0 } };
        yield return new object[] { "c3041", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3041", 4, new[] { 30, 80, 600, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3041", 5, new[] { 30, 80, 600, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3041", 6, new[] { 30, 80, 0, 0, 0, 4, 0, 0, 0, 0 } };
        yield return new object[] { "c3042", 1, new[] { 20, 60, 0, 300, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3042", 2, new[] { 20, 60, 0, 0, 300, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3042", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3042", 4, new[] { 30, 80, 0, 0, 0, 0, 0, 0, 0, 1200 } };
        yield return new object[] { "c3042", 5, new[] { 30, 80, 0, 600, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3042", 6, new[] { 30, 80, 0, 0, 600, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3043", 1, new[] { 20, 60, 300, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3043", 2, new[] { 20, 60, 0, 0, 0, 0, 400, 0, 0, 0 } };
        yield return new object[] { "c3043", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3043", 4, new[] { 30, 80, 0, 0, 0, 4, 0, 0, 0, 0 } };
        yield return new object[] { "c3043", 5, new[] { 30, 80, 600, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3043", 6, new[] { 30, 80, 0, 0, 0, 0, 800, 0, 0, 0 } };
        yield return new object[] { "c3044", 1, new[] { 20, 60, 0, 300, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3044", 2, new[] { 20, 60, 0, 300, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3044", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3044", 4, new[] { 30, 80, 0, 0, 600, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3044", 5, new[] { 30, 80, 0, 600, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3044", 6, new[] { 30, 80, 0, 600, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3045", 1, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 600 } };
        yield return new object[] { "c3045", 2, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 600, 0 } };
        yield return new object[] { "c3045", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3045", 4, new[] { 30, 80, 0, 0, 0, 4, 0, 0, 0, 0 } };
        yield return new object[] { "c3045", 5, new[] { 30, 80, 0, 0, 0, 0, 0, 0, 0, 1200 } };
        yield return new object[] { "c3045", 6, new[] { 30, 80, 0, 0, 0, 0, 0, 0, 1200, 0 } };
        yield return new object[] { "c3051", 1, new[] { 20, 60, 300, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3051", 2, new[] { 20, 60, 0, 0, 0, 0, 400, 0, 0, 0 } };
        yield return new object[] { "c3051", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3051", 4, new[] { 30, 80, 0, 0, 0, 4, 0, 0, 0, 0 } };
        yield return new object[] { "c3051", 5, new[] { 30, 80, 600, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3051", 6, new[] { 30, 80, 0, 0, 0, 0, 800, 0, 0, 0 } };
        yield return new object[] { "c3052", 1, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 600, 0 } };
        yield return new object[] { "c3052", 2, new[] { 20, 60, 0, 0, 0, 0, 400, 0, 0, 0 } };
        yield return new object[] { "c3052", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3052", 4, new[] { 30, 80, 600, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3052", 5, new[] { 30, 80, 0, 0, 0, 0, 0, 0, 1200, 0 } };
        yield return new object[] { "c3052", 6, new[] { 30, 80, 0, 0, 0, 0, 800, 0, 0, 0 } };
        yield return new object[] { "c3053", 1, new[] { 20, 60, 0, 0, 0, 2, 0, 0, 0, 0 } };
        yield return new object[] { "c3053", 2, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 600 } };
        yield return new object[] { "c3053", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3053", 4, new[] { 30, 80, 0, 0, 0, 0, 0, 0, 1200, 0 } };
        yield return new object[] { "c3053", 5, new[] { 30, 80, 0, 0, 0, 4, 0, 0, 0, 0 } };
        yield return new object[] { "c3053", 6, new[] { 30, 80, 0, 0, 0, 0, 0, 0, 0, 1200 } };
        yield return new object[] { "c3054", 1, new[] { 20, 60, 0, 300, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3054", 2, new[] { 20, 60, 0, 0, 300, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3054", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3054", 4, new[] { 30, 80, 0, 0, 0, 0, 0, 0, 0, 1200 } };
        yield return new object[] { "c3054", 5, new[] { 30, 80, 0, 600, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3054", 6, new[] { 30, 80, 0, 0, 600, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3055", 1, new[] { 20, 60, 0, 0, 0, 2, 0, 0, 0, 0 } };
        yield return new object[] { "c3055", 2, new[] { 20, 60, 0, 300, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3055", 3, new[] { 20, 60, 0, 0, 0, 0, 0, 0, 0, 0 } };
        yield return new object[] { "c3055", 4, new[] { 30, 80, 0, 0, 0, 4, 0, 0, 0, 0 } };
        yield return new object[] { "c3055", 5, new[] { 30, 80, 0, 0, 0, 4, 0, 0, 0, 0 } };
        yield return new object[] { "c3055", 6, new[] { 30, 80, 0, 600, 0, 0, 0, 0, 0, 0 } };
    }

    [Theory]
    [MemberData(nameof(AwakeningSourceRows))]
    public void AllSixtyAwakeningRowsRetainTheirExactNativeMainAndSubStats(string hero, int rank, int[] expected)
    {
        var row = Assert.Single(Catalog().awakeningSteps, r => r.heroId == hero && r.rank == rank);
        Assert.Equal(expected, new[] { row.attackFlat, row.healthFlat, row.attackPercentBp,
            row.healthPercentBp, row.defensePercentBp, row.speedFlat, row.critChanceBp,
            row.critDamageBp, row.effectivenessBp, row.effectResistanceBp });
    }

    [Fact]
    public void OnlyTheTwoProvenNativeIdentityPairsShareGrowthPresetsWithinThisBatch()
    {
        var data = Catalog();
        var expected = new Dictionary<string, string>
        {
            ["c3041"] = "soul_weaver_aquarius_3",
            ["c3042"] = "soul_weaver_pisces_3",
            ["c3043"] = "mage_sagittarius_3",
            ["c3044"] = "soul_weaver_cancer_3",
            ["c3045"] = "mage_taurus_3",
            ["c3051"] = "mage_sagittarius_3",
            ["c3052"] = "mage_aries_3",
            ["c3053"] = "soul_weaver_sagittarius_3",
            ["c3054"] = "soul_weaver_pisces_3",
            ["c3055"] = "mage_pisces_3",
        };
        Assert.Equal(8, expected.Values.Distinct().Count());
        foreach (var pair in expected)
            Assert.Equal(pair.Value, Assert.Single(data.heroes, h => h.id == pair.Key).growthPresetId);
    }

    private static BattleCatalogData Catalog()
    {
        using var input = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")
            ?? throw new InvalidOperationException("The actual server battle catalog is required.");
        return JsonSerializer.Deserialize<BattleCatalogData>(input,
            new JsonSerializerOptions { IncludeFields = true })!
            ?? throw new InvalidOperationException("The battle catalog was null.");
    }
}
