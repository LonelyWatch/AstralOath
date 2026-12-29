using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleBatch06MechanicsTests;
using static BattleB08RulesTests;

public sealed class BattleB09PrimitivesTests
{
    [Fact]
    public void FixedPenetrationResistanceMatchesStatusButCannotBeDispelled()
    {
        BattleCommandResult Run(bool permanent)
        {
            var hit = S("enemy.s1", 1, "one_enemy", true); hit.defensePenetrationBp = 10000;
            var passive = S("hero.s2", 2, "passive");
            var data = D([hit, passive], [E(hit.id, 1, "impact", "damage"),
                E(hit.id, 2, "impact", "normal_hit_only", "self", 1),
                E(passive.id, 1, "passive", "passive_penetration_resistance_fixed", "self", permanent ? 3000 : 0)]);
            if (!permanent) Opening(data, "hero", "PenetrationResistanceUp", 3, 3000);
            return Act(F(data, first: "enemy", defense: 600), hit.id, "hero");
        }
        var expected = Run(false); var actual = Run(true);
        Assert.Equal(Assert.Single(expected.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount,
            Assert.Single(actual.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
        Assert.Empty(actual.Snapshot.GetUnit("hero").Statuses);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(3)]
    public void SurvivingTeamCountReductionIncludesHolderAndUsesStrongestReduction(int allies)
    {
        BattleCommandResult Run(bool counted)
        {
            var hit = S("enemy.s1", 1, "one_enemy", true);
            var passive = S("hero.s2", 2, "passive");
            var data = D([hit, passive], [E(hit.id, 1, "impact", "damage"),
                E(hit.id, 2, "impact", "normal_hit_only", "self", 1),
                E(passive.id, 1, counted ? "passive" : "damage_guard",
                    counted ? "surviving_team_damage_reduction" : "damage_reduction", "self", counted ? 1000 : (allies + 1) * 1000)]);
            return Act(F(data, first: "enemy", allies: allies), hit.id, "hero");
        }
        Assert.Equal(Assert.Single(Run(false).Events, e => e.Kind == BattleFlowEventKind.Damage).Amount,
            Assert.Single(Run(true).Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
    }

    [Fact]
    public void HighestAlliedAttackIsBorrowedAtOneHundredTenPercentWithoutAddingOwnAttack()
    {
        var skill = S("hero.s3", 3, "one_enemy", true); skill.attackRateBp = 0;
        var data = D([skill], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "impact", "normal_hit_only", "self", 1),
            E(skill.id, 3, "passive", "borrow_highest_allied_attack", "self", 11000)]);
        Opening(data, "ally0", "AttackUp", 3, 5000);
        var result = Act(F(data, allies: 1), skill.id, "enemy");
        Assert.Equal(EpicSevenCombatMath.Damage(1000, 0, 10000, 0, 10000, 0, 0, 0,
            BattleHitKind.Normal, 15000, additionalBaseDamage: 1650),
            Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
    }

    [Fact]
    public void NonAttackEnemyResponseCleansesBeforeHiddenProvokeAndBarrier()
    {
        var utility = S("enemy.s1", 1, "self");
        var passive = S("hero.s2", 2, "passive"); passive.cooldownTurns = 2;
        var response = S("hero.s4", 4, "one_enemy"); response.hidden = true;
        response.casterHealthBarrierBp = 2000;
        var data = D([utility, passive, response], [E(utility.id, 1, "impact", "readiness", "self"),
            E(passive.id, 1, "after_enemy_non_attack_trigger", "trigger_skill", "attacker", 4),
            E(response.id, 1, "impact", "apply_status", "targets", 0, "Provoke", 1),
            E(response.id, 2, "impact", "apply_status", "self", 0, "Barrier", 2)]);
        var match = F(data, first: "enemy");
        Seed(match, "hero", BattleStatusKind.Silence, 2);
        var result = Act(match, utility.id);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SourceId == "hero" && e.SkillId == response.id);
        Assert.Null(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Silence));
        Assert.Equal(2000, result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Barrier)!.Strength);
        Assert.Equal(2, result.Snapshot.GetUnit("hero").GetCooldown(passive.id));
    }

    // 无参数。返回 void，验证主击限伤不吞追加伤害，回执单独携带两次伤害及剩余生命。
    [Fact]
    public void AdditionalDamageHasIndependentBudgetAndWireMarker()
    {
        var skill = S("enemy.s1", 1, "one_enemy", true);
        skill.attackRateBp = 100000;
        var passive = S("hero.s2", 2, "passive");
        var data = D([skill, passive], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_attack", "fixed_damage", value: 700),
            E(passive.id, 1, "passive", "attack_damage_limit", "self", 5000)]);
        var result = Act(F(data, first: "enemy"), skill.id, "hero");
        var hits = result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).ToArray();
        Assert.Equal(new[] {5000, 700}, hits.Select(h => h.Amount));
        Assert.Equal(new int?[] {5000, 4300}, hits.Select(h => h.RemainingHealth));
        var json = System.Text.Json.JsonSerializer.SerializeToElement(hits, System.Text.Json.JsonSerializerOptions.Web);
        Assert.False(json[0].GetProperty("isAdditionalDamage").GetBoolean());
        Assert.True(json[1].GetProperty("isAdditionalDamage").GetBoolean());
        Assert.Equal(4300, result.Snapshot.GetUnit("hero").CurrentHealth);
    }

    [Fact]
    public void ExistingAttackCapCoversAllDamageRowsOfOneAttackAndItsEnhancement()
    {
        var skill = S("enemy.s1", 1, "one_enemy", true); skill.attackRateBp = 100000;
        var passive = S("hero.s2", 2, "passive");
        var data = D([skill, passive], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "damage"),
            E(passive.id, 1, "passive", "attack_damage_limit", "self", 5000)]);
        data.enhancements = Enumerable.Range(1, 3).Select(i => new BattleCatalogData.EnhancementRow
            { skillId = passive.id, step = i, kind = "damage_limit_reduction_bp", value = 500 }).ToArray();
        var result = Act(F(data, first: "enemy", rank: 3), skill.id, "hero");
        Assert.Equal(3500, result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).Sum(e => e.Amount));
    }
}
