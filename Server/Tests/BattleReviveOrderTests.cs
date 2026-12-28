using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

public sealed class BattleReviveOrderTests
{
    [Theory]
    [InlineData(39, true)]
    [InlineData(40, true)]
    [InlineData(41, false)]
    public void ReviveBuffCannotBeHitByTheRemainderOfTheAttack(int version, bool legacy)
    {
        var skill = S("hero.s3", 3, "one_enemy", true);
        var data = D([skill], [
            E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_attack", "fixed_damage", value: 100),
            E(skill.id, 3, "after_attack", "reduce_readiness", value: 5000)]);
        BattleUnit Unit(string id, BattleSide side, int speed) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", id, [skill.id])),
            new BattleSlot(side, 1), 60, MonsterRank.Normal, new BattleStats(1000, 10000, 0, speed));
        var enemy = Unit("enemy", BattleSide.Enemy, 1);
        enemy.ApplyDamage(9999);
        var match = new BattleMatch("revive_order", (uint)version, 37,
            new BattleFormation([Unit("hero", BattleSide.Ally, 500), enemy]),
            new BattleSkillResolver(data, randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0));
        Seed(match, "enemy", BattleStatusKind.ReviveBuff, 2, 3000);
        var result = Cast(match, skill.id, "enemy");
        var revived = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
        Assert.Equal(legacy, result.Events.Any(e => e.Kind == BattleFlowEventKind.Damage &&
            e.TargetId == "enemy" && e.Sequence > revived.Sequence));
        Assert.Equal(legacy ? 2900 : 3000, result.Snapshot.GetUnit("enemy").CurrentHealth);
    }

    [Fact]
    public void MultipleSelfRevivalsWaitForAllTargetsAndIgnoreTheRemainingEffects()
    {
        var skill = S("hero.s3", 3, "all_enemies", true);
        var passive = S("enemy.s2", 2, "passive");
        passive.cooldownTurns = 5;
        var data = D([skill, passive], [
            E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_attack", "fixed_damage", "targets", 200),
            E(passive.id, 1, "on_defeated", "self_revive", "self", 7000),
            E(passive.id, 2, "on_defeated", "apply_status", "self", 5000, "AttackUp", 2)]);
        var match = Start(data, enemies: 2, enemyHealth: 1, otherHealth: 1);
        Seed(match, "enemy", BattleStatusKind.ReviveBuff, 2, 3000);
        Seed(match, "other0", BattleStatusKind.ReviveBuff, 2, 3000);
        Seed(match, "other1", BattleStatusKind.SpiritlordProtection, 2, 5000);
        var result = Cast(match, skill.id, "enemy");
        var revived = result.Events.Where(e => e.Kind == BattleFlowEventKind.UnitRevived).ToArray();
        Assert.Equal(new[] { "enemy", "other0", "other1" }, revived.Select(e => e.TargetId));
        Assert.True(result.Events.Last(e => e.Kind == BattleFlowEventKind.Damage).Sequence < revived[0].Sequence);
        Assert.Equal(7000, result.Snapshot.GetUnit("enemy").CurrentHealth);
        Assert.NotNull(result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.AttackUp));
        Assert.Equal(3000, result.Snapshot.GetUnit("other0").CurrentHealth);
        Assert.Equal(5000, result.Snapshot.GetUnit("other1").CurrentHealth);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "other1" &&
            e.Sequence > revived[2].Sequence);
    }

    [Fact]
    public void ActiveRevivalCannotReceiveIncidentalHealingFromTheSameAction()
    {
        var skill = S("hero.s3", 3, "all_allies");
        var data = D([skill], [
            E(skill.id, 1, "impact", "revive", "dead_allies", 3000),
            E(skill.id, 2, "after_attack", "heal_target_health", "allies", 5000)]);
        var match = Start(data, allies: 2, allyHealth: 0, heroHealth: 2000);
        var result = Cast(match, skill.id, "hero");
        Assert.Equal(7000, result.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(3000, result.Snapshot.GetUnit("ally0").CurrentHealth);
        Assert.Equal(3000, result.Snapshot.GetUnit("ally1").CurrentHealth);
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.UnitRevived));
        Assert.True(result.Events.Last(e => e.Kind == BattleFlowEventKind.Healing).Sequence <
            result.Events.First(e => e.Kind == BattleFlowEventKind.UnitRevived).Sequence);
    }

    [Theory]
    [InlineData("c1022", 3, BattleStatusKind.Invincible)]
    [InlineData("c2017", 2, BattleStatusKind.Immortality)]
    [InlineData("c2049", 3, BattleStatusKind.DefenseUp)]
    public void ExplicitRevivalBenefitsArePreserved(string hero, int slot, BattleStatusKind status)
    {
        var match = BattleBatch02Tests.Encounter(hero, 3, allySetup: unit => unit.ApplyDamage(unit.Stats.MaxHealth));
        var result = BattleBatch02Tests.Use(match, hero + ".s" + slot, hero == "c2049" ? "hero" : "ally");
        var revived = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied && e.StatusKind == status &&
            e.TargetId == "ally" && e.Sequence > revived.Sequence);
        Assert.Null(result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.ReviveBuff));
    }
}
