using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch06PrimitivesTests;

public sealed class BattleRelease7CatalogTests
{
    private static readonly string[] ReleaseHeroes =
        ["c4003", "c4035", "c2014", "c2049", "c4025", "c4013", "c2038", "c2028", "c4041", "c2021"];

    private static readonly int[][] RankCounts =
        [[6, 6, 3], [5, 5, 5], [6, 3, 6], [7, 7, 1], [4, 4, 7],
         [5, 5, 5], [5, 5, 5], [7, 7, 1], [4, 4, 7], [5, 5, 5]];

    public static IEnumerable<object[]> PublicSkillEndpoints()
    {
        foreach (string hero in ReleaseHeroes)
        foreach (int slot in new[] { 1, 2, 3 })
        foreach (int awakenings in new[] { 0, 3 })
        foreach (bool maximumRank in new[] { false, true })
            yield return new object[] { hero, slot, awakenings, maximumRank };
    }

    [Fact]
    public void ReleaseHasThirtyPublicSlotsOneNativeHiddenSlotAndAllSourceRanks()
    {
        var data = BattleBatch02Tests.Catalog();
        Assert.DoesNotContain(data.heroes, hero => hero.id is "c3084" or "c3006");
        for (int i = 0; i < ReleaseHeroes.Length; i++)
        {
            string hero = ReleaseHeroes[i];
            Assert.Single(data.heroes, row => row.id == hero);
            var skills = data.skills.Where(row => row.heroId == hero).ToArray();
            Assert.Equal(new[] { 1, 2, 3 }, skills.Where(row => !row.hidden).Select(row => row.slot).Order());
            Assert.Equal(Enumerable.Range(1, 6), data.awakeningSteps
                .Where(row => row.heroId == hero).Select(row => row.rank).Order());
            if (hero == "c2021")
                Assert.Equal("c2021.s4", Assert.Single(skills, row => row.hidden).id);
            else
                Assert.DoesNotContain(skills, row => row.hidden);

            foreach (var skill in skills.Where(row => !row.hidden))
                Assert.Equal(Enumerable.Range(1, RankCounts[i][skill.slot - 1]),
                    data.enhancements.Where(row => row.skillId == skill.id).Select(row => row.step).Order());
        }
        Assert.Equal(150, RankCounts.Sum(ranks => ranks.Sum()));
    }

    [Theory]
    [MemberData(nameof(PublicSkillEndpoints))]
    public void EachPublicSlotUsesTheOwnedCatalogAtBothAwakeningAndRankEndpoints(
        string hero, int slot, int awakenings, bool maximumRank)
    {
        var data = BattleBatch02Tests.Catalog();
        var skill = Assert.Single(data.skills, row => row.heroId == hero && row.slot == slot && !row.hidden);
        int rank = maximumRank ? data.enhancements.Count(row => row.skillId == skill.id) : 0;
        var match = OwnedEncounter(data, hero, skill.id, awakenings, rank);
        string? target = skill.target switch
        {
            "one_enemy" => "enemy-1",
            "one_ally" or "one_other_ally" => "ally-2",
            _ => null
        };
        var result = BattleBatch04CatalogTests.Submit(match, skill.id, target);
        if (skill.target == "passive")
        {
            Assert.Equal(BattleCommandStatus.InvalidAction, result.Status);
            Assert.Empty(result.Events);
            return;
        }
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        var action = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action &&
            e.Origin == BattleActionOrigin.Primary);
        Assert.Equal(skill.id, action.SkillId);
        Assert.Equal(skill.presentationId, action.PresentationId);
        Assert.Equal(data.effects.Any(row => row.skillId == skill.id && row.operation == "damage"),
            result.Events.Any(e => e.Kind == BattleFlowEventKind.Damage && e.SourceId == "ally-1"));
    }

    [Theory]
    [InlineData("c4003.s3", 2, 6, "enemy")]
    [InlineData("c4035.s3", 3, 4, "enemy")]
    [InlineData("c2014.s3", 3, 4, "enemy")]
    [InlineData("c2049.s3", 1, 5, null)]
    [InlineData("c4013.s2", 3, 4, "enemy")]
    [InlineData("c4013.s3", 3, 5, null)]
    [InlineData("c2028.s3", 1, 5, null)]
    [InlineData("c4041.s3", 4, 4, "ally")]
    [InlineData("c2021.s3", 3, 5, "ally")]
    public void OriginalCooldownRankRemovesExactlyOneTurn(string id, int step, int baseTurns, string? target)
    {
        var data = BattleBatch02Tests.Catalog();
        var skill = Assert.Single(data.skills, row => row.id == id);
        var enhancement = Assert.Single(data.enhancements, row => row.skillId == id && row.kind == "cooldown_turns");
        Assert.Equal(step, enhancement.step);
        Assert.Equal(1, enhancement.value);
        Assert.Equal(baseTurns, skill.cooldownTurns);

        foreach (int rank in new[] { step - 1, step })
        {
            var formation = new BattleFormation([
                Unit("hero", skill.heroId, BattleSide.Ally, 1, 501, [id]),
                Unit("ally", "fixture", BattleSide.Ally, 2, 1, ["c1001.s1"]),
                Unit("enemy", "fixture", BattleSide.Enemy, 1, 1, ["c1001.s1"])]);
            var match = new BattleMatch("b07-cooldown-rank", BattlePreviewFactory.RulesVersion, 17, formation,
                new BattleSkillResolver(data, enhancementRank: (_, key) => key == id ? rank : 0, randomDualChanceBp: 0),
                new BattleFlowRules(openingReadinessMaxBp: 0));
            var result = Act(match, id, target);
            var firstChange = result.Events.First(e => e.Kind == BattleFlowEventKind.CooldownChanged && e.SkillId == id);
            Assert.Equal(rank == step ? baseTurns - 1 : baseTurns, firstChange.Amount);
        }
    }

    private static BattleUnit Unit(string id, string heroId, BattleSide side, int slot, int speed, string[] skills)
    {
        var form = new BattleUnitForm("normal", heroId, skills);
        return BattleUnit.CreateMonster(id, new MonsterDefinition(heroId, heroId, BattleElement.Light, form),
            new BattleSlot(side, slot), 60, MonsterRank.Normal, new BattleStats(1000, 50000, 0, speed, 0, 15000));
    }

    private static BattleMatch OwnedEncounter(BattleCatalogData data, string heroId, string skillId, int awakenings, int rank)
    {
        var hero = Assert.Single(data.heroes, row => row.id == heroId);
        var original = Assert.Single(data.growthPresets, row => row.id == hero.growthPresetId);
        var fastPreset = new BattleCatalogData.GrowthRow {
            id = "b07-fast-fixture", nativeStars = original.nativeStars, speedMilli = 500000,
            attackCoefficientMilli = original.attackCoefficientMilli, healthCoefficientMilli = original.healthCoefficientMilli,
            defenseCoefficientMilli = original.defenseCoefficientMilli
        };
        data.growthPresets = data.growthPresets.Append(fastPreset).ToArray();
        hero.growthPresetId = fastPreset.id;
        var ranks = new Dictionary<string, int> { [skillId] = rank };
        var owner = new BattleOwnedHero(heroId, 60, 6, awakenings, null, 0, null, ranks);
        var companion = new BattleOwnedHero("c1001", 60, 6, 0);
        var match = BattlePreviewFactory.CreateOwnedDuel("b07-catalog-endpoints", 17, data, [owner, companion], [companion]);
        Assert.Equal("ally-1", match.Snapshot.CurrentActorId);
        return match;
    }
}
