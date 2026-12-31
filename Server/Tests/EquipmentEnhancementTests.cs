using System.Net;
using System.Text.Json;
using AstralOath.Server.Inventory;
using AstralOath.Server.Entry;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

public sealed class EquipmentEnhancementTests
{
    [Fact]
    public void ExistingSubstatCountsAdvanceForEveryMilestoneWhileUnselectedStatsKeepZero()
    {
        var item = EpicWeapon() with { Substats = [new("healthPct", 400, 0), new("speed", 2, 0),
            new("critChanceBp", 300, 0), new("critDamageBp", 400, 0)] };
        var after = EquipmentEnhancementEngine.Calculate(item, [new("ma_est6e", 7)], _ => 0).After;
        var rows = JsonSerializer.SerializeToElement(after.Substats, JsonSerializerOptions.Web);
        Assert.Equal(5, rows[0].GetProperty("enhancementCount").GetInt32());
        Assert.True(rows[0].GetProperty("enhancementCountKnown").GetBoolean());
        Assert.All(rows.EnumerateArray().Skip(1), stat => Assert.Equal(0, stat.GetProperty("enhancementCount").GetInt32()));
    }

    [Fact]
    public void UnknownExistingCountsStayUnknownButNewlyUnlockedSubstatsStartAtZero()
    {
        var item = EpicWeapon() with { Grade = "rare", Substats = [new("healthPct", 400), new("speed", 2)] };
        var after = EquipmentEnhancementEngine.Calculate(item, [new("ma_est6e", 7)], _ => 0).After;
        var rows = JsonSerializer.SerializeToElement(after.Substats, JsonSerializerOptions.Web);
        Assert.False(rows[0].TryGetProperty("enhancementCount", out _));
        Assert.False(rows[0].GetProperty("enhancementCountKnown").GetBoolean());
        Assert.False(rows[1].TryGetProperty("enhancementCount", out _));
        Assert.Equal(0, rows[2].GetProperty("enhancementCount").GetInt32());
        Assert.Equal(0, rows[3].GetProperty("enhancementCount").GetInt32());
    }

    [Fact]
    public void LegacyCountsRequireCompleteHistoryButWitnessedUnlocksCanRecoverIndependently()
    {
        var item = EpicWeapon() with { Grade = "rare", EnhanceLevel = 15 };
        EquipmentEnhancementStep[] history = [new(3, "healthPct", 400, 800, false), new(6, "healthPct", 800, 1200, false),
            new(9, "critChanceBp", 0, 300, true), new(12, "critDamageBp", 0, 400, true), new(15, "healthPct", 1200, 1600, false)];
        var complete = EquipmentEnhancementEngine.RecoverEnhancementCounts(item, history);
        Assert.Equal(new int?[] { 3, 0, 0, 0 }, complete.Substats.Select(stat => stat.EnhancementCount));
        var incomplete = EquipmentEnhancementEngine.RecoverEnhancementCounts(item, history.Skip(1).ToArray());
        Assert.Equal(new int?[] { null, null, 0, 0 }, incomplete.Substats.Select(stat => stat.EnhancementCount));
        var missingLater = EquipmentEnhancementEngine.RecoverEnhancementCounts(item, history.Take(4).ToArray());
        Assert.All(missingLater.Substats, stat => Assert.Null(stat.EnhancementCount));
        Assert.All(EquipmentEnhancementEngine.RecoverEnhancementCounts(EpicWeapon(), []).Substats,
            stat => Assert.Equal(0, stat.EnhancementCount));
        Assert.All(EquipmentEnhancementEngine.RecoverEnhancementCounts(EpicWeapon() with { EnhanceLevel = 6 }, []).Substats,
            stat => Assert.Null(stat.EnhancementCount));
    }

    [Fact]
    public void FutureOrDuplicateHistoryCannotSupplyAKnownCount()
    {
        var item = EpicWeapon() with { EnhanceLevel = 3 };
        EquipmentEnhancementStep[] future = [new(3, "healthPct", 0, 400, true), new(6, "healthPct", 400, 800, false)];
        Assert.Null(EquipmentEnhancementEngine.RecoverEnhancementCounts(item, future).Substats[0].EnhancementCount);
        EquipmentEnhancementStep[] duplicate = [new(3, "healthPct", 400, 800, false), new(3, "speed", 2, 4, false)];
        Assert.All(EquipmentEnhancementEngine.RecoverEnhancementCounts(item, duplicate).Substats,
            stat => Assert.Null(stat.EnhancementCount));
    }

    [Fact]
    public async Task EnhancementRulesRequireAnAuthenticatedAccount()
    {
        using var app = new WebApplicationFactory<Program>();
        using var client = app.CreateClient();
        using var response = await client.GetAsync("/api/inventory/equipment/enhancement-rules");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public void SourceRulesRecalculateEpic85StatsAndMatchRecordedPercentAndExperienceAnchors()
    {
        var profile = Assert.Single(EquipmentEnhancementCatalog.Rules.Profiles,
            p => p.ItemLevel == 85 && p.Grade == "epic" && p.Slot == "helmet" && p.MainKind == "health");
        Assert.True(profile.Supported);
        Assert.Equal(16, profile.XpThresholds.Length);
        Assert.Equal(0, profile.XpThresholds[0]);
        Assert.Equal(525, profile.XpThresholds[1]);
        Assert.Equal(1969, profile.XpThresholds[3]);
        Assert.Equal(1050, profile.XpThresholds[4] - profile.XpThresholds[3]);
        Assert.Equal(540, profile.MainValues[0]);
        Assert.Equal(2700, profile.MainValues[15]);
        var percent = Assert.Single(EquipmentEnhancementCatalog.Rules.Profiles,
            p => p.ItemLevel == 85 && p.Grade == "epic" && p.Slot == "necklace" && p.MainKind == "healthPct");
        Assert.Equal(1900, percent.MainValues[3]);
        Assert.Equal(2600, percent.MainValues[6]);
        Assert.Equal(6000, percent.MainValues[15]);
    }

    [Fact]
    public void PercentageMainAtPlusNineMatchesRecorded34WhileFixedDefenseKeepsFlooredBasis()
    {
        var percent = Assert.Single(EquipmentEnhancementCatalog.Rules.Profiles,
            p => p.ItemLevel == 85 && p.Grade == "epic" && p.Slot == "boots" && p.MainKind == "healthPct");
        Assert.Equal(3400, percent.MainValues[9]); // Original 69s preview: 12% + 22%.
        var defense = Assert.Single(EquipmentEnhancementCatalog.Rules.Profiles,
            p => p.ItemLevel == 90 && p.Grade == "heroic" && p.Slot == "armor" && p.MainKind == "defense");
        Assert.Equal(62, defense.MainValues[0]);
        Assert.Equal(310, defense.MainValues[15]);
    }

    [Fact]
    public void MaterialsKeepPartialExperienceAndCostsSeparateFromTheOneSuccessRoll()
    {
        var item = EpicWeapon();
        var normal = EquipmentEnhancementEngine.Calculate(item, [new("ma_est2e", 1), new("ma_est1e", 2)], _ => 0);
        Assert.Equal(1700, normal.Result.GrantedXp);
        Assert.Equal(17600, normal.Result.ConsumedGold);
        Assert.Equal(2, normal.Result.AfterLevel);
        Assert.Equal(1700, normal.After.Xp);
        Assert.Empty(normal.Steps);
        var great = EquipmentEnhancementEngine.Calculate(item, [new("ma_est2e", 1)], limit => limit - 1);
        Assert.Equal("great", great.Result.SuccessTier);
        Assert.Equal(3000, great.Result.GrantedXp);
        Assert.Equal(14400, great.Result.ConsumedGold);
        Assert.Equal(3, great.Result.AfterLevel);
        Assert.Single(great.Steps);
        Assert.Equal(4, great.After.Substats.Count);
        Assert.Equal(160, great.After.MainStat.Value);
    }

    [Fact]
    public void MultiLevelEnhancementAppliesEachUnlockMilestoneWithoutDuplicatingStats()
    {
        var item = EpicWeapon() with { Grade = "rare", Substats = [new("healthPct", 400), new("speed", 2)] };
        var result = EquipmentEnhancementEngine.Calculate(item, [new("ma_est6e", 5)], _ => 0);
        Assert.Equal(15, result.After.EnhanceLevel);
        Assert.Equal(4, result.After.Substats.Count);
        Assert.Equal(4, result.After.Substats.Select(s => s.Kind).Distinct().Count());
        Assert.Equal(5, result.Steps.Length);
        Assert.Equal(new[] { 9, 12 }, result.Steps.Where(s => s.Added).Select(s => s.Milestone));
        Assert.DoesNotContain(result.After.Substats, s => s.Kind is "attack" or "defense" or "defensePct");
    }

    // 以确定性分位点检验已有词条的增量，同时锁定未加权的初始掉落分布。
    [Theory]
    [InlineData(15, 400, 400)]
    [InlineData(16, 500, 400)]
    [InlineData(35, 500, 500)]
    [InlineData(36, 600, 500)]
    [InlineData(55, 600, 600)]
    [InlineData(56, 700, 600)]
    [InlineData(77, 700, 700)]
    [InlineData(78, 800, 700)]
    [InlineData(99, 800, 800)]
    public void EnhancementFavorsLargerValuesWhileInitialRollsKeepTheirWeights(int percentile, int gain, int initial)
    {
        var step = SingleMilestone(EpicWeapon(), 3, 0, bound => bound * percentile / 100);
        Assert.False(step.Added);
        Assert.Equal("healthPct", step.Kind);
        Assert.Equal(gain, step.After - step.Before);
        Assert.Equal(initial, EquipmentEnhancementEngine.RollValue(85, "epic", "healthPct", bound => bound * percentile / 100));
    }

    // 稀有装备在 +9 新增副属性也属于强化，不能误用初始装备掉落权重。
    [Fact]
    public void NewlyUnlockedSubstatsUseEnhancementWeightsAndPreserveTheInitialTier()
    {
        var item = EpicWeapon() with { Grade = "rare", Substats = [new("healthPct", 400), new("speed", 2)] };
        var available = EquipmentEnhancementEngine.LegalSubstats(item.Slot, item.MainStat.Kind)
            .Except(item.Substats.Select(stat => stat.Kind)).ToArray();
        var step = SingleMilestone(item, 9, Array.IndexOf(available, "attackPct"), bound => bound * 35 / 100);
        Assert.True(step.Added);
        Assert.Equal("attackPct", step.Kind);
        Assert.Equal(500, step.After);
        Assert.Equal(400, EquipmentEnhancementEngine.RollValue(85, "rare", "attackPct", bound => bound * 35 / 100));
    }

    // 单档速度仍按原权重调用一次随机函数，不改变后续里程碑的随机序列。
    [Fact]
    public void FixedStatTierKeepsItsValueAndDrawBound()
    {
        var step = SingleMilestone(EpicWeapon() with { ItemLevel = 30 }, 3, 1, bound =>
        {
            Assert.Equal(1, bound);
            return 0;
        });
        Assert.Equal("speed", step.Kind);
        Assert.Equal(2, step.After - step.Before);
    }

    // 逐组核验原分位点前一格，覆盖固定攻击、防御、生命等非百分比词条及稀有末档。
    [Fact]
    public void AllVariableTablesReduceMinimumAndRaiseMaximumWithoutMovingEndpoints()
    {
        foreach (var group in EquipmentEnhancementSource.Rolls().GroupBy(row => (row.ItemLevel, row.Grade, row.Family)))
        {
            var (level, grade, family) = group.Key;
            string kind = family switch
            {
                "percent" => "healthPct", "crit_chance_percent" => "critChanceBp",
                "crit_damage_percent" => "critDamageBp", _ => family
            };
            int unit = family.EndsWith("percent", StringComparison.Ordinal) ? 100 : 1;
            var first = group.MinBy(row => row.Value)!;
            var last = group.MaxBy(row => row.Value)!;
            int total = group.Sum(row => row.Weight);
            int Draw(Func<int, int> pick) =>
                EquipmentEnhancementEngine.RollValue(level, grade, kind, pick, enhancing: true);
            Assert.Equal(first.Value * unit, Draw(_ => 0));
            Assert.Equal(last.Value * unit, Draw(bound => bound - 1));
            if (first.Value == last.Value) continue;

            // 取严格小于旧分界的最后一张票，避免稀有末档的整数舍入误差。
            int JustBelow(int cutoff) => Draw(bound => (int)(((long)cutoff * bound - 1) / total));
            // 配表允许多行落在同一档，例如 85 级稀有百分比的 4% 占两行。
            int low = group.Where(row => row.Value == first.Value).Sum(row => row.Weight);
            int high = group.Where(row => row.Value == last.Value).Sum(row => row.Weight);
            Assert.True(JustBelow(low) > first.Value * unit, group.Key.ToString());
            Assert.Equal(last.Value * unit, JustBelow(total - high));
        }
    }

    // 从里程碑前一经验开始，只消耗一次成功判定、一次词条选择和一次取值。
    private static EquipmentEnhancementStep SingleMilestone(OwnedEquipment basis, int level, int index, Func<int, int> value)
    {
        var profile = EquipmentEnhancementEngine.Profile(basis)!;
        var item = basis with { EnhanceLevel = level - 1, Xp = profile.XpThresholds[level] - 1,
            MainStat = basis.MainStat with { Value = profile.MainValues[level - 1] } };
        int calls = 0;
        var result = EquipmentEnhancementEngine.Calculate(item, [new("ma_est1e", 1)], bound => ++calls switch
        {
            1 when bound == 10000 => 0,
            2 => index,
            3 => value(bound),
            _ => throw new InvalidOperationException()
        });
        Assert.Equal(3, calls);
        return Assert.Single(result.Steps);
    }

    [Fact]
    public void IneligibleInputsAreRejectedBeforeRandomOrBalancesChange()
    {
        int calls = 0;
        int Random(int bound) { calls++; return 0; }
        void Reject(OwnedEquipment item, EquipmentEnhancementMaterial?[]? materials, string code) =>
            Assert.Equal(code, Assert.Throws<EntryProblem>(() => EquipmentEnhancementEngine.Calculate(item, materials, Random)).Message);
        Reject(EpicWeapon() with { EnhancementSupported = false }, [new("ma_est2e", 1)], "equipment_profile_unsupported");
        Reject(EpicWeapon() with { EnhanceLevel = 15 }, [new("ma_est2e", 1)], "equipment_enhancement_cap");
        Reject(EpicWeapon(), [new("ma_est2j", 1)], "invalid_equipment_material");
        Reject(EpicWeapon(), [new("ma_est2e", 0)], "invalid_equipment_material");
        Reject(EpicWeapon(), [new("ma_est2e", 1), new("ma_est2e", 1)], "invalid_equipment_material");
        Reject(EpicWeapon() with { MainStat = new("attack", 80) }, [new("ma_est2e", 1)], "equipment_profile_unsupported");
        Assert.Equal(0, calls);
    }

    [Fact]
    public void OverflowReturnsWholePowdersIncludingSuccessExperience()
    {
        var basis = EpicWeapon();
        var profile = EquipmentEnhancementEngine.Profile(basis)!;
        var item = basis with { EnhanceLevel = 14, Xp = profile.XpThresholds[15] - 50,
            MainStat = new("attack", profile.MainValues[14]) };
        foreach (var (random, expected) in new (Func<int,int>,int)[] { (_ => 0,14), (bound => bound - 1,29) })
        {
            var result = EquipmentEnhancementEngine.Calculate(item, [new("ma_est2e", 1)], random).Result;
            Assert.Equal(15, result.AfterLevel);
            Assert.Equal("ma_est1e", result.ReturnedPowderKind);
            Assert.Equal(expected, result.ReturnedPowderQuantity);
        }
        var onlyBonus = item with { Xp = profile.XpThresholds[15] - 2000 };
        var bonus = EquipmentEnhancementEngine.Calculate(onlyBonus, [new("ma_est2e", 1)], bound => bound - 1).Result;
        Assert.Equal(15, bonus.AfterLevel);
        Assert.Equal(10, bonus.ReturnedPowderQuantity);
    }

    private static OwnedEquipment EpicWeapon() => new("11111111111111111111111111111111", "gm_forge_weapon", "weapon",
        "speed", 85, 0, "epic", new("attack", 100),
        [new("healthPct", 400), new("speed", 2), new("critChanceBp", 300), new("critDamageBp", 400)], null,
        EnhancementSupported: true);
}
