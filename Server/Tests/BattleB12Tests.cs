using AstralOath.Shared.Battle;
using Xunit;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;
using static BattleBatch04PrimitivesTests;

public sealed class BattleB12Tests
{
    [Theory]
    [InlineData("c1107")]
    [InlineData("c1103")]
    [InlineData("c2074")]
    [InlineData("c3026")]
    [InlineData("c2024")]
    [InlineData("c5016")]
    [InlineData("c4073")]
    [InlineData("c1101")]
    [InlineData("c2070")]
    [InlineData("c1109")]
    public void EveryHeroHasThreeVisibleSkillsAndFifteenEnhancements(string id)
    {
        var data = BattleBatch02Tests.Catalog();
        var skills = data.skills.Where(s => s.heroId == id).ToArray();
        Assert.Equal([1, 2, 3], skills.Where(s => !s.hidden).Select(s => s.slot).Order().ToArray());
        Assert.Equal(id is "c2074" or "c1103" ? 1 : 0, skills.Count(s => s.hidden));
        Assert.Equal(15, data.enhancements.Count(e => e.skillId.StartsWith(id + ".", StringComparison.Ordinal)));
        Assert.All(skills, s => Assert.Contains(data.effects, e => e.skillId == s.id));
    }

    [Theory]
    [InlineData(false, 2500)]
    [InlineData(true, 1500)]
    public void HealUsesCastersMaximumAndSelectsLowestRatioEvenWhenBlocked(bool blocked, int expected)
    {
        var wait = S("hero.s1", 1, "self");
        var passive = S("hero.s2", 2, "passive");
        var match = Start(D([wait, passive], [E(wait.id, 1, "impact", "readiness", "self"),
            E(passive.id, 1, "turn_end", "heal_lowest_by_caster", "lowest_health_ally", 1000)]),
            allies: 1, heroHealth: 1200, allyHealth: 1500, allyMaxHealth: 20000);
        if (blocked) Seed(match, "ally0", BattleStatusKind.Unhealable, 2);
        var result = Cast(match, wait.id);
        Assert.Equal(expected, result.Snapshot.GetUnit("ally0").CurrentHealth);
        Assert.Equal(1200, result.Snapshot.GetUnit("hero").CurrentHealth);
    }

    [Fact]
    public void HolidayBasicHitsTheWholeTeamOnOwnTurn()
    {
        var basic = S("hero.s1", 1, "all_enemies", true);
        var area = E(basic.id, 2, "impact", "off_turn_single", "self", 1);
        var match = Start(D([basic], [E(basic.id, 1, "impact", "damage"), area]), enemies: 1);
        var result = Cast(match, basic.id);
        Assert.True(result.Snapshot.GetUnit("other0").CurrentHealth < 10000);
    }
    [Fact]
    public void CounterUsesSingleTargetAndBaseAnimationEvenWithASecondOpponent()
    {
        var hit = S("enemy.s1", 1, "one_enemy", true);
        var basic = S("hero.s1", 1, "all_enemies", true);
        var alternate = S("hero.s2", 2, "passive");
        var presentation = E(basic.id, 3, "impact", "presentation_from_slot", "self", 2);
        presentation.condition = "caster_own_turn";
        var data = D([basic, alternate, hit], [E(hit.id, 1, "impact", "damage"), E(basic.id, 1, "impact", "damage"),
            E(basic.id, 2, "impact", "off_turn_single", "self", 1), presentation]);
        var m = Start(data, "enemy", enemies: 1);
        Seed(m, "hero", BattleStatusKind.Counter, 2, 10000);
        var result = Cast(m, hit.id, "hero");
        var action = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.Counter);
        Assert.Equal(basic.presentationId, action.PresentationId);
        Assert.Equal(10000, result.Snapshot.GetUnit("other0").CurrentHealth);
        Assert.True(result.Snapshot.GetUnit("enemy").CurrentHealth < 10000);
    }

    [Theory]
    [InlineData(0, 1400, 1000)]
    [InlineData(3, 1820, 1150)]
    [InlineData(6, 1820, 1450)]
    public void KizunaBarrierAndHealingUseDifferentEnhancementCurves(int rank, int shield, int heal)
    {
        var m = BattleBatch02Tests.Encounter("c1107", rank: rank,
            actorSetup: actor => actor.ApplyDamage(actor.Stats.MaxHealth / 2));
        int maximum = m.Snapshot.GetUnit("hero").MaximumHealth;
        int Expected(int rate) => (int)Math.Round(maximum * (decimal)rate / 10000, MidpointRounding.AwayFromZero);
        var result = Cast(m, "c1107.s3");
        Assert.Equal(Expected(shield), result.Snapshot.GetUnit("ally").Barrier);
        Assert.Equal(Expected(heal), Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing).Amount);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void TieriaResetsOnlyAfterAnAwakenedKillingBlow(int awakenings, bool reset)
    {
        var m = BattleBatch02Tests.Encounter("c3026", awakening: awakenings,
            tune: data => data.skills.Single(s => s.id == "c3026.s2").attackRateBp = 1000000000);
        var result = Cast(m, "c3026.s2");
        Assert.Equal(0, result.Snapshot.GetUnit("enemy1").CurrentHealth);
        Assert.Equal(0, result.Snapshot.GetUnit("enemy2").CurrentHealth);
        Assert.Equal(reset, result.Snapshot.GetUnit("hero").GetCooldown("c3026.s2") == 0);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 2)]
    public void SleepRuneExtendsOnlySuccessAndEachTargetAddsReadinessOnce(bool lands, int expected)
    {
        var m = BattleBatch02Tests.Encounter("c4073", tune: data =>
        {
            foreach (var row in data.effects.Where(e => e.skillId == "c4073.s2"))
            {
                if (row.operation == "extend_sleep") row.chanceBp = 10000;
                if (row.operation == "apply_status") row.chanceBp = 10000;
            }
            data.effects = [.. data.effects, E("c4073.s2", 7, "impact", "ignore_resistance", "self", 1)];
        });
        if (!lands)
            foreach (var id in new[] { "enemy1", "enemy2" }) Seed(m, id, BattleStatusKind.Immunity, 2);
        var result = Cast(m, "c4073.s2");
        foreach (var id in new[] { "enemy1", "enemy2" })
            Assert.Equal(expected, result.Snapshot.GetUnit(id).GetStatus(BattleStatusKind.Sleep)?.RemainingTurns ?? 0);
        Assert.Equal(3000 + expected * 1000, result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged &&
            e.SourceId == "hero").Last().Amount);
    }

    [Theory]
    [InlineData(0, -3500)]
    [InlineData(1000, -3000)]
    [InlineData(2000, -2500)]
    public void TeamReadinessProtectionUsesTheOwnerRankAndStrongestReduction(int increase, int expected)
    {
        var hit = S("enemy.s1", 1, "one_enemy");
        var guard = S("ally0.s2", 2, "passive");
        var own = S("hero.s2", 2, "passive");
        var data = D([hit, guard, own], [E(hit.id, 1, "impact", "ignore_resistance", "self", 1),
            E(hit.id, 2, "impact", "reduce_readiness", value: 5000),
            E(guard.id, 1, "passive", "team_readiness_reduction_resistance", "allies", 3000),
            E(own.id, 1, "passive", "readiness_reduction_resistance", "self", 2500)]);
        if (increase != 0)
            data.enhancements = [new() { skillId = guard.id, step = 1, kind = "passive_stat_bp", value = increase }];
        var match = Start(data, "enemy", allies: 1, heroSpeed: 400);
        int before = match.Snapshot.GetUnit("hero").ReadinessBp;
        var result = Cast(match, hit.id, "hero");
        Assert.Equal(expected, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged).Amount - before);
    }

    [Fact]
    public void FullFocusIncreasesHealthScalingConsumesFocusAndResetsOnlyTheSecondSkill()
    {
        int Damage(int initial)
        {
            var data = BattleBatch02Tests.Catalog();
            var form = new BattleUnitForm("normal", "c1101", ["c1101.s1", "c1101.s2", "c1101.s3"]);
            var focus = new BattleResourceDefinition(BattleResourceKind.Focus, 5, openingGain: initial);
            var definition = new HeroDefinition("c1101", "hero", BattleElement.Dark, "warrior", "leo", form,
                new HeroGrowthPreset("fixture", 5, 50000, 250000, 50000, 300000), [], focus);
            var hero = BattleUnit.CreateHero("hero", definition, new BattleSlot(BattleSide.Ally, 1), 60, 6, 0);
            var foe = new MonsterDefinition("enemy", "enemy", BattleElement.Dark, new BattleUnitForm("normal", "enemy", ["c1001.s1"]));
            var enemy = BattleUnit.CreateMonster("enemy", foe, new BattleSlot(BattleSide.Enemy, 1), 60, MonsterRank.Normal,
                new BattleStats(1000, 500000, 300, 1));
            var m = new BattleMatch("focus", BattlePreviewFactory.RulesVersion, 19, new BattleFormation([hero, enemy]),
                new BattleSkillResolver(data, randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0));
            var result = Cast(m, "c1101.s2", "enemy");
            var actor = result.Snapshot.GetUnit("hero");
            Assert.Equal(initial == 5 ? 0 : initial, actor.Resource.Amount);
            Assert.Equal(initial == 5, actor.GetCooldown("c1101.s2") == 0);
            return Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount;
        }
        Assert.True(Damage(5) > Damage(4));
    }

    [Theory]
    [InlineData(true, true, false, 1)]
    [InlineData(true, false, false, 0)]
    [InlineData(false, true, false, 0)]
    [InlineData(true, true, true, 0)]
    public void CounterRequiresCoolingUltimateAndAnotherAllyAndCannotRepeat(bool cooling, bool area, bool suppress, int count)
    {
        var first = S("hero.s1", 1, "one_enemy", true);
        var ult = S("hero.s3", 3, "self");
        ult.cooldownTurns = cooling ? 5 : 0;
        var hit = S("enemy.s1", 1, area ? "all_enemies" : "one_enemy", true);
        var data = D([first, ult, hit], [
            E(first.id, 1, "impact", "damage"),
            E(ult.id, 1, "impact", "readiness", "self"),
            E(ult.id, 2, "on_other_ally_attacked", "counter_while_cooling", "self"),
            E(hit.id, 1, "impact", "damage"),
            E(hit.id, 2, "impact", "suppress_counter", "self", suppress ? 1 : 0)
        ]);
        var match = Start(data, allies: 2, enemySpeed: 400);
        Cast(match, ult.id);
        Assert.Equal("enemy", match.Snapshot.CurrentActorId);
        var result = Cast(match, hit.id, "hero");
        Assert.Equal(count, result.Events.Count(e => e.Kind == BattleFlowEventKind.Action &&
            e.SkillId == first.id && e.Origin == BattleActionOrigin.Counter));
    }

    [Fact]
    public void HolidayEvasionChangesAtHalfHealthIndependentlyOfPassiveRank()
    {
        var hit = S("enemy.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var data = D([hit, passive], [E(hit.id, 1, "impact", "damage"),
            E(passive.id, 1, "passive", "passive_evasion_fixed", "self", 3500),
            E(passive.id, 2, "passive", "evasion_above_half", "self", 3500)]);
        bool Miss(int hp, ulong seed, bool enhanced)
        {
            data.enhancements = enhanced ? [new() { skillId = passive.id, step = 1, kind = "passive_stat_bp", value = 2000 }] : [];
            var result = Cast(Start(data, "enemy", heroHealth: hp, seed: seed), hit.id, "hero");
            return Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).HitKind == BattleHitKind.Miss;
        }
        int lower = 0, higher = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            bool below = Miss(4999, seed, false);
            bool threshold = Miss(5000, seed, false);
            Assert.Equal(below, Miss(4999, seed, true));
            Assert.Equal(threshold, Miss(5001, seed, true));
            if (below) lower++;
            if (threshold) higher++;
        }
        Assert.InRange(lower, 1, higher - 1);
        Assert.InRange(higher, lower + 1, 39);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SleepAtTheStartOfTheAttackControlsTheDefenseDebuffEvenAfterWakeUp(bool asleep)
    {
        var m = BattleBatch02Tests.Encounter("c4073");
        if (asleep) Seed(m, "enemy1", BattleStatusKind.Sleep, 2);
        var result = Cast(m, "c4073.s3", "enemy1", true);
        Assert.Equal(asleep, result.Snapshot.GetUnit("enemy1").GetStatus(BattleStatusKind.DefenseDown) != null);
        Assert.Null(result.Snapshot.GetUnit("enemy1").GetStatus(BattleStatusKind.Sleep));
        Assert.NotNull(result.Snapshot.GetUnit("enemy1").GetStatus(BattleStatusKind.Stun));
    }
}
