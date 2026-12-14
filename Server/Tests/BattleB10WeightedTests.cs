using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleBatch06MechanicsTests;
using static BattleB08RulesTests;

public sealed class BattleB10WeightedTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectedWeightedCriticalBranchChangesItsRateAndPresentationButKeepsMissGate(bool evade)
    {
        var skill = S("hero.s1", 1, "one_enemy", true);
        skill.attackRateBp = 7000;
        skill.alternatePresentationId = "critical.variant";
        var option = E(skill.id, 1, "impact", "weighted_critical_variant", "self", 10000, turns: 2);
        var data = D([skill], [option, E(skill.id, 2, "impact", "damage")]);
        if (evade) Opening(data, "enemy", "EvasionUp", 3, 10000);
        var result = Act(F(data), skill.id, "enemy");
        var action = Assert.Single(result.Events, row => row.Kind == BattleFlowEventKind.Action);
        var damage = Assert.Single(result.Events, row => row.Kind == BattleFlowEventKind.Damage);
        Assert.Equal("critical.variant", action.PresentationId);
        Assert.Equal(evade ? BattleHitKind.Miss : BattleHitKind.Critical, damage.HitKind);
        Assert.Equal(EpicSevenCombatMath.Damage(1000, 0, 10000, 10000, 10000, 0, 0, 0,
            damage.HitKind, 15000), damage.Amount);
    }

    [Fact]
    public void MixedWeightedBranchesRemainOneAttackAndDoNotLeakForcedCriticalToNormalVariant()
    {
        var seen = new HashSet<string>();
        for (ulong seed = 1; seed <= 128; seed++)
        {
            var skill = S("hero.s1", 1, "one_enemy", true);
            skill.alternatePresentationId = "critical.variant";
            var normal = E(skill.id, 1, "impact", "weighted_variant", "self", 7000, turns: 1);
            normal.chanceBp = 5000;
            var critical = E(skill.id, 2, "impact", "weighted_critical_variant", "self", 10000, turns: 2);
            critical.chanceBp = 5000;
            var data = D([skill], [normal, critical, E(skill.id, 3, "impact", "damage")]);
            var result = Act(F(data, seed: seed), skill.id, "enemy");
            var action = Assert.Single(result.Events, row => row.Kind == BattleFlowEventKind.Action);
            var damage = Assert.Single(result.Events, row => row.Kind == BattleFlowEventKind.Damage);
            seen.Add(action.PresentationId);
            if (action.PresentationId == "critical.variant") Assert.Equal(BattleHitKind.Critical, damage.HitKind);
            else Assert.NotEqual(BattleHitKind.Critical, damage.HitKind);
        }
        Assert.Equal(new[] { "critical.variant", "hero.s1.graph" }, seen.Order().ToArray());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RandomVariantDoesNotInheritTheLegacyWeightedAttacksCooldownReduction(bool critical)
    {
        int Run(bool varied)
        {
            var attack = S("hero.s1", 1, "one_enemy", true);
            attack.alternatePresentationId = "critical.variant";
            var utility = S("hero.s3", 3, "self");
            utility.cooldownTurns = 5; utility.soulBurnCost = 10; utility.soulBurnKind = "extra_turn";
            var effects = new List<BattleCatalogData.EffectRow> {
                E(utility.id, 1, "impact", "readiness", "self"), E(attack.id, varied ? 2 : 1, "impact", "damage") };
            if (varied) effects.Add(E(attack.id, 1, "impact", critical ? "weighted_critical_variant" : "weighted_variant", "self", 10000, turns: critical ? 2 : 1));
            var match = F(D([attack, utility], effects.ToArray()));
            var first = Act(match, utility.id, burn: true);
            Assert.Equal("hero", first.Snapshot.CurrentActorId);
            Assert.True(first.Snapshot.GetUnit("hero").GetCooldown(utility.id) > 0);
            return Act(match, attack.id, "enemy").Snapshot.GetUnit("hero").GetCooldown(utility.id);
        }
        Assert.Equal(Run(false), Run(true));
    }
}
