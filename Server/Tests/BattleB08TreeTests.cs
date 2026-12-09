using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;

public sealed class BattleB08TreeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResistanceAuraSurvivesItsProvidersDeathWithinOneAttackButNotTheNext(bool provider)
    {
        bool firstWithoutProvider = false, secondAfterDeath = false;
        for (ulong seed = 1; seed <= 128; ++seed)
        {
            var attack = S("enemy.s1", 1, "all_enemies", true);
            var aura = S("hero.s2", 2, "passive");
            var personal = S("ally0.s2", 2, "passive");
            var data = D([attack, aura, personal], [E(attack.id, 1, "impact", "damage"),
                E(attack.id, 2, "after_hit", "apply_status", status: "Stun", turns: 2),
                E(aura.id, 1, "passive", "allied_resistance_aura", "allies", provider ? 500 : 0),
                E(personal.id, 1, "passive", "passive_effect_resistance_fixed", "self", 9500)]);
            var match = F(data, first: "enemy", seed: seed, allies: 1, heroHealth: 1);
            var first = Act(match, attack.id);
            Assert.False(first.Snapshot.GetUnit("hero").IsAlive);
            bool applied = first.Events.Any(e => e.Kind == BattleFlowEventKind.StatusApplied && e.TargetId == "ally0");
            if (provider) Assert.False(applied);
            else firstWithoutProvider |= applied;
            var second = Act(match, attack.id);
            secondAfterDeath |= second.Events.Any(e => e.Kind == BattleFlowEventKind.StatusApplied && e.TargetId == "ally0");
        }
        if (!provider) Assert.True(firstWithoutProvider);
        Assert.True(secondAfterDeath);
    }
    [Theory]
    [InlineData(0, 2)]
    [InlineData(10000, 3)]
    public void OriginalOptionalThreeThenGuaranteedTwoTurnsNeverAddsTheDurations(int chance, int expected)
    {
        var skill = S("hero.s2", 2, "all_allies");
        var longer = E(skill.id, 1, "impact", "apply_status", "targets", 3000, "SpeedUp", 3);
        longer.chanceBp = chance;
        var guaranteed = E(skill.id, chance == 0 ? 1 : 2, "impact", "apply_status", "targets", 3000, "SpeedUp", 2);
        var result = Act(F(D([skill], chance == 0 ? [guaranteed] : [longer, guaranteed]), allies: 2), skill.id);
        foreach (var id in new[] { "hero", "ally0", "ally1" })
        {
            var applied = Assert.Single(result.Snapshot.GetUnit(id).Statuses, s => s.Kind == BattleStatusKind.SpeedUp);
            Assert.Equal(expected, applied.RemainingTurns);
        }
    }

    [Fact]
    public void TenPercentLongerSpeedBuffActuallyExercisesBothDurations()
    {
        var skill = S("hero.s2", 2, "all_allies");
        var longer = E(skill.id, 1, "impact", "apply_status", "targets", 3000, "SpeedUp", 3);
        longer.chanceBp = 1000;
        var guaranteed = E(skill.id, 2, "impact", "apply_status", "targets", 3000, "SpeedUp", 2);
        var data = D([skill], [longer, guaranteed]);
        var observed = new HashSet<int>();
        for (ulong seed = 1; seed <= 64; seed++)
            observed.Add(Act(F(data, seed: seed), skill.id).Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.SpeedUp)!.RemainingTurns);
        Assert.Equal(new[] { 2, 3 }, observed.OrderBy(x => x));
    }

    [Fact]
    public void TurnStartCooldownResetUsesItsOwnFiftyPercentRoll()
    {
        var active = S("hero.s2", 2, "self"); active.cooldownTurns = 3;
        var reset = E(active.id, 3, "turn_start", "reset_cooldown_roll", "self", 2);
        reset.chanceBp = 5000; reset.condition = "caster_debuff_free";
        var data = D([active], [E(active.id, 1, "impact", "readiness", "self"),
            E(active.id, 2, "battle_start", "opening_max_cooldown", "self"), reset]);
        var observed = new HashSet<int>();
        for (ulong seed = 1; seed <= 32; seed++) observed.Add(F(data, seed: seed).Snapshot.GetUnit("hero").GetCooldown(active.id));
        Assert.Equal(new[] { 0, 3 }, observed.OrderBy(x => x));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ActiveBasicSkillCanSuppressDualEvenWithAGuaranteedHelper(bool suppress)
    {
        var skill = S("hero.s1", 1, "one_enemy", true);
        var helper = S("ally0.s1", 1, "one_enemy", true);
        var passive = S("ally0.s2", 2, "passive");
        var effects = new List<BattleCatalogData.EffectRow> { E(skill.id, 1, "impact", "damage"),
            E(helper.id, 1, "impact", "damage"), E(passive.id, 1, "passive", "passive_dual_chance", "self", 10000) };
        if (suppress) effects.Add(E(skill.id, 2, "impact", "suppress_dual", "self", 1));
        var result = Act(F(D([skill, helper, passive], effects.ToArray()), allies: 1), skill.id, "enemy");
        Assert.Equal(suppress ? 0 : 1, result.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.DualAttack));
    }

    [Fact]
    public void NonFireAlliedAttackAuraOnAnActiveSlotAppliesOnceFromTheStrongestProvider()
    {
        var basic = S("hero.s1", 1, "one_enemy", true);
        var support = S("ally0.s1", 1, "self");
        var weaker = S("ally1.s1", 1, "self");
        var data = D([basic, support, weaker], [E(basic.id, 1, "impact", "damage"), E(basic.id, 2, "impact", "normal_hit_only", "self", 1),
            E(support.id, 1, "passive", "allied_attack_aura", "allies", 500),
            E(weaker.id, 1, "passive", "allied_attack_aura", "allies", 300)]);
        var damage = Assert.Single(Act(F(data, allies: 2), basic.id, "enemy").Events, e => e.Kind == BattleFlowEventKind.Damage);
        Assert.Equal(EpicSevenCombatMath.Damage(1050, 0, 10000, 10000, 10000, 0, 0, 0, BattleHitKind.Normal, 15000), damage.Amount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ResistanceThresholdIncludesTheAlliedFivePercentAura(bool aura)
    {
        var skill = S("hero.s2", 2, "self");
        var own = S("hero.s3", 3, "passive");
        var support = S("ally0.s1", 1, "self");
        var row = E(skill.id, 2, "after_attack", "readiness", "self", 1000);
        row.condition = "caster_resistance_at_least_one_hundred_percent";
        var data = D([skill, own, support], [E(skill.id, 1, "impact", "readiness", "self"), row,
            E(own.id, 1, "passive", "passive_effect_resistance_fixed", "self", 9500),
            E(support.id, 1, "passive", "allied_resistance_aura", "allies", aura ? 500 : 0)]);
        var result = Act(F(data, allies: 1), skill.id);
        Assert.Equal(aura, result.Events.Any(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero"));
    }

    [Theory]
    [InlineData(MonsterRank.Normal, true)]
    [InlineData(MonsterRank.Elite, false)]
    [InlineData(MonsterRank.Boss, false)]
    public void SpecialtyGuardChecksTheAttackersRankRatherThanTheRecipient(MonsterRank rank, bool reduced)
    {
        var incoming = S("enemy.s1", 1, "one_enemy", true);
        var guard = S("hero.s2", 2, "self");
        var row = E(guard.id, 1, "damage_guard", "damage_reduction", "self", 2500);
        row.condition = "attacker_not_elite_or_boss";
        var data = D([incoming, guard], [E(incoming.id, 1, "impact", "damage"), E(incoming.id, 2, "impact", "normal_hit_only", "self", 1), row]);
        BattleUnit U(string id, BattleSide side, int speed, MonsterRank monsterRank) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", id, data.skills.Where(s => s.heroId == id).Select(s => s.id))),
            new BattleSlot(side, 1), 60, monsterRank, new BattleStats(1000, 20000, 0, speed));
        var match = new BattleMatch("b08-guard", BattlePreviewFactory.RulesVersion, 17,
            new BattleFormation([U("hero", BattleSide.Ally, 1, MonsterRank.Boss), U("enemy", BattleSide.Enemy, 501, rank)]),
            new BattleSkillResolver(data, randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0));
        var actual = Assert.Single(Act(match, incoming.id, "hero").Events, e => e.Kind == BattleFlowEventKind.Damage).Amount;
        int expected = EpicSevenCombatMath.Damage(1000, 0, 10000, 10000, 10000, 0, 0, 0, BattleHitKind.Normal, 15000,
            damageMultiplier: reduced ? .75m : 1m);
        Assert.Equal(expected, actual);
    }
}
