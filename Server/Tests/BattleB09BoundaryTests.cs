using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB09DeathTests;
using static BattleBatch06MechanicsTests;

public sealed class BattleB09BoundaryTests
{
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void UniversalEffectivenessAuraAppliesToDarkAlliesForAttackAndNonAttackChecks(bool attack)
    {
        bool witnessed = false;
        for (ulong seed = 1; seed <= 128; seed++)
        {
            BattleCommandResult Run(bool reference)
            {
                var skill = S("hero.s1", 1, "one_enemy", attack);
                var aura = S("ally0.s2", 2, "passive"); var resist = S("enemy.s2", 2, "passive");
                var effects = new List<BattleCatalogData.EffectRow> {
                    E(skill.id, attack ? 2 : 1, attack ? "after_hit" : "impact", "apply_status", "targets", 0, "Stun", 2),
                    E(aura.id, 1, "passive", "allied_effectiveness_aura", "allies", reference ? 0 : 500),
                    E(resist.id, 1, "passive", "passive_effect_resistance_fixed", "self", 10000) };
                if (attack) effects.Insert(0, E(skill.id, 1, "impact", "damage"));
                var data = D([skill, aura, resist], effects.ToArray());
                if (reference) Opening(data, "hero", "EffectivenessUp", 3, 500);
                return Act(F(data, allies: 1, seed: seed), skill.id, "enemy");
            }
            bool expected = Run(true).Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Stun) != null;
            witnessed |= expected;
            Assert.Equal(expected, Run(false).Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Stun) != null);
        }
        Assert.True(witnessed, "Control must exercise the positive five-percent effectiveness margin.");
    }
    [Theory]
    [InlineData(0, 1)] [InlineData(2, 1)] [InlineData(3, 2)] [InlineData(6, 2)]
    public void ThirdAwakeningSelectsExactlyOneOriginalDurationBranch(int awakening, int duration)
    {
        var skill = S("hero.s1", 1, "self");
        var basic = E(skill.id, 1, "impact", "apply_status", "self", 5000, "AttackUp", 1); basic.condition = "caster_skill_unawakened";
        var upgraded = E(skill.id, 2, "impact", "apply_status", "self", 5000, "AttackUp", 2); upgraded.condition = "caster_skill_awakened";
        var result = Act(BattleB09ReactiveTests.Match(D([skill], [basic, upgraded]), awakening: awakening), skill.id);
        Assert.Equal(duration, result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp)!.RemainingTurns);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied && e.TargetId == "hero");
    }
    [Theory]
    [InlineData(0, 0)] [InlineData(1, 1)] [InlineData(2, 0)]
    public void DispelReadinessRequiresAnActualDispelNotANullifierConsumedByDamage(int setup, int pushes)
    {
        var hit = S("hero.s1", 1, "one_enemy", true);
        var data = D([hit], [E(hit.id, 1, "impact", "damage"), E(hit.id, 2, "impact", "ignore_resistance", "self", 1),
            E(hit.id, 3, "after_hit", "dispel", value: 1), E(hit.id, 4, "after_attack", "readiness_if_dispelled", "self", 2500)]);
        var match = F(data);
        if (setup > 0) Seed(match, "enemy", setup == 1 ? BattleStatusKind.AttackUp : BattleStatusKind.SkillNullifier, 2, 5000);
        var result = Act(match, hit.id, "enemy");
        Assert.Equal(pushes, result.Events.Count(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero"));
    }

    [Theory]
    [InlineData(7999, 0)] [InlineData(8000, 2000)] [InlineData(10000, 2000)]
    public void EightyPercentGuardUsesInclusiveHealthBeforeTheAttack(int health, int reduction)
    {
        BattleCommandResult Run(bool conditional)
        {
            var hit = S("enemy.s1", 1, "one_enemy", true); var passive = S("hero.s7", 7, "passive");
            var guard = E(passive.id, 1, "damage_guard", "damage_reduction", "self", conditional ? 2000 : reduction);
            if (conditional) guard.condition = "caster_health_at_least_eighty";
            return Act(F(D([hit, passive], [E(hit.id, 1, "impact", "damage"), guard]), first: "enemy", heroHealth: health), hit.id, "hero");
        }
        Assert.Equal(Assert.Single(Run(false).Events, e => e.Kind == BattleFlowEventKind.Damage).Amount,
            Assert.Single(Run(true).Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
    }

    [Fact]
    public void TeamReductionKeepsTheSameAliveCountUntilTheWholeAoeFinishes()
    {
        var hit = S("enemy.s1", 1, "all_enemies", true);
        var passive = S("ally1.s2", 2, "passive");
        var data = D([hit, passive], [E(hit.id, 1, "impact", "damage"), E(hit.id, 2, "impact", "normal_hit_only", "self", 1),
            E(passive.id, 1, "passive", "surviving_team_damage_reduction", "self", 1000)]);
        var match = BattleB09ReactiveTests.Match(data, first: "enemy", allies: 2); SetHealth(match, "hero", 1);
        var first = Act(match, hit.id);
        Assert.False(first.Snapshot.GetUnit("hero").IsAlive);
        Assert.Equal(EpicSevenCombatMath.Damage(1000, 0, 20000, 10000, 10000, 0, 0, 0,
            BattleHitKind.Normal, 15000, damageMultiplier: .7m),
            Assert.Single(first.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "ally1").Amount);
        var second = Act(match, hit.id);
        Assert.Equal(EpicSevenCombatMath.Damage(1000, 0, 20000, 10000, 10000, 0, 0, 0,
            BattleHitKind.Normal, 15000, damageMultiplier: .8m),
            Assert.Single(second.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "ally1").Amount);
    }

    [Theory]
    [InlineData(BattleStatusKind.Stun, 5)] [InlineData(BattleStatusKind.Bind, 4)]
    public void FocusDoesNotSpendFiveWhenItCannotFollowUp(BattleStatusKind block, int remaining)
    {
        var hit = S("enemy.s1", 1, "all_enemies", true); var passive = S("hero.s2", 2, "passive");
        var follow = S("hero.s6", 6, "all_enemies", true); follow.hidden = true;
        var trigger = E(passive.id, 1, "after_team_attacked", "focus_response", "self", 6); trigger.turns = 1;
        var data = D([hit, passive, follow], [E(hit.id, 1, "impact", "damage"), trigger, E(follow.id, 1, "impact", "damage")]);
        var match = BattleB09ReactiveTests.Match(data, first: "enemy", allies: 1, opening: 4);
        Seed(match, "hero", block, 2);
        var result = Act(match, hit.id);
        Assert.Equal(remaining, result.Snapshot.GetUnit("hero").Resource!.Amount);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SourceId == "hero");
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void OncePerTurnCleanseSpendsItsGateOnlyWhenThereIsADebuffToCleanse(bool firstDebuffed)
    {
        var hit = S("enemy.s1", 1, "one_enemy", true); var passive = S("hero.s6", 6, "passive"); passive.cooldownTurns = 1;
        var data = D([hit, passive], [E(hit.id, 1, "impact", "damage"),
            E(passive.id, 1, "on_attacked_cleanse_once", "cleanse", "self", 1)]);
        var match = F(data, first: "enemy");
        if (firstDebuffed) Seed(match, "hero", BattleStatusKind.AttackDown, 2);
        var first = Act(match, hit.id, "hero");
        Assert.Equal(firstDebuffed ? 1 : 0, first.Snapshot.GetUnit("hero").GetCooldown(passive.id));
        Assert.Null(first.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackDown));
        Seed(match, "hero", BattleStatusKind.DefenseDown, 2);
        var second = Act(match, hit.id, "hero");
        Assert.Equal(firstDebuffed, second.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.DefenseDown) != null);
    }

    [Theory]
    [InlineData("borrow_highest_allied_attack")] [InlineData("war_god_penetration")]
    public void ActiveSkillModifiersAreInertProgramRowsOutsideTheirDamageCalculation(string operation)
    {
        var hit = S("hero.s3", 3, "one_enemy", true);
        var data = D([hit], [E(hit.id, 1, "impact", "damage"), E(hit.id, 2, "impact", operation, "self", 5000)]);
        var result = Act(F(data), hit.id, "enemy");
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
    }
}
