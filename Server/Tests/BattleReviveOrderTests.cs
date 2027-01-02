using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

public sealed class BattleReviveOrderTests
{
    // kind 是 BattleStatusKind 致死状态，revive 是 bool 是否携带苏醒，version 是 uint 规则版本。返回 void，验证续回合及技能提交。
    [Theory]
    [InlineData(BattleStatusKind.Burn, true, 45u)]
    [InlineData(BattleStatusKind.Poison, true, 45u)]
    [InlineData(BattleStatusKind.Poison, false, 45u)]
    [InlineData(BattleStatusKind.Burn, true, 44u)]
    public void LethalTickKeepsTheSamePlayableTurnOnlyAfterCurrentRevival(BattleStatusKind kind, bool revive, uint version)
    {
        var wait = S("hero.s1", 1, "self");
        var attack = S("enemy.s1", 1, "one_enemy", true);
        var data = D([wait, attack], [
            E(wait.id, 1, "impact", "readiness", "self"),
            E(attack.id, 1, "impact", "damage")]);
        var match = Start(data, enemies: 1, enemyHealth: 100, enemySpeed: 400, rulesVersion: version);
        if (revive) Seed(match, "enemy", BattleStatusKind.ReviveBuff, 2, 3000);
        Seed(match, "enemy", kind, 2, 500, "hero");
        Seed(match, "enemy", BattleStatusKind.Poison, 2, 500, "hero");

        var result = Cast(match, wait.id, "hero");
        var fallen = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated);
        Assert.Equal(kind, fallen.StatusKind);
        var unit = result.Snapshot.GetUnit("enemy");
        Assert.Equal(revive ? 3000 : 0, unit.CurrentHealth);
        if (!revive || version == 44u)
        {
            Assert.Equal("hero", result.Snapshot.CurrentActorId);
            Assert.Equal(3, result.Snapshot.TurnNumber);
            if (revive) Assert.Equal(6000, unit.ReadinessBp);
            return;
        }

        Assert.Equal("enemy", result.Snapshot.CurrentActorId);
        Assert.Equal(fallen.TurnNumber, result.Snapshot.TurnNumber);
        Assert.Equal(10000, unit.ReadinessBp);
        Assert.Empty(unit.Statuses);
        var action = Cast(match, attack.id, "hero");
        Assert.Contains(action.Events, e => e.Kind == BattleFlowEventKind.Action &&
            e.SourceId == "enemy" && e.SkillId == attack.id && e.TurnNumber == fallen.TurnNumber);
    }

    // version 是 uint 规则版本，status 是 BattleStatusKind 复活来源，expected 是 int 预期行动条万分比。返回 void，验证显式推条叠加。
    [Theory]
    [InlineData(45u, BattleStatusKind.ReviveBuff, 8000)]
    [InlineData(45u, BattleStatusKind.SpiritlordProtection, 13000)]
    [InlineData(44u, BattleStatusKind.ReviveBuff, 0)]
    [InlineData(44u, BattleStatusKind.SpiritlordProtection, 5000)]
    public void ReviveKeepsReadinessBeforeAddingExplicitPush(uint version, BattleStatusKind status, int expected)
    {
        var hit = S("hero.s1", 1, "one_enemy", true);
        var data = D([hit], [
            E(hit.id, 1, "impact", "damage"),
            E(hit.id, 2, "after_attack", "readiness", "self", 10000)]);
        var match = Start(data, enemySpeed: 400, enemyHealth: 1, rulesVersion: version);
        Seed(match, "enemy", status, 2, 3000);
        Assert.Equal(8000, match.Snapshot.GetUnit("enemy").ReadinessBp);
        var result = Cast(match, hit.id, "enemy");
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
        Assert.Equal(expected, result.Snapshot.GetUnit("enemy").ReadinessBp);
        Assert.Equal(expected > 10000 ? "enemy" : "hero", result.Snapshot.CurrentActorId);
    }

    // 无参数，无返回值。主动复活保留队友阵亡时的进度，阵亡期间不随其他角色推条。
    [Fact]
    public void ActiveRevivalResumesThePositionFrozenAtDeath()
    {
        var hit = S("enemy.s1", 1, "one_enemy", true);
        var revive = S("hero.s3", 3, "all_allies");
        var data = D([hit, revive], [
            E(hit.id, 1, "impact", "damage"),
            E(revive.id, 1, "impact", "revive", "dead_allies", 3000),
            E(revive.id, 2, "after_attack", "readiness", "self", 10000)]);
        var match = Start(data, "enemy", allies: 1, allyHealth: 1, heroSpeed: 400);
        int before = match.Snapshot.GetUnit("ally0").ReadinessBp;
        Assert.True(before > 0);
        var death = Cast(match, hit.id, "ally0");
        Assert.False(death.Snapshot.GetUnit("ally0").IsAlive);
        var result = Cast(match, revive.id, "hero");
        var ally = result.Snapshot.GetUnit("ally0");
        Assert.True(ally.IsAlive);
        Assert.Equal(before, ally.ReadinessBp);
    }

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

    // 无参数，返回 void。多人同次苏醒时逐人先移除旧增益和减益，随后才能复活并获得同名新增益。
    [Fact]
    public void RevivalClearsPreviousLifeBeforeRestoringEachTarget()
    {
        var skill = S("hero.s3", 3, "all_enemies", true);
        var passive = S("enemy.s2", 2, "passive");
        passive.cooldownTurns = 5;
        var data = D([skill, passive], [
            E(skill.id, 1, "impact", "damage"),
            E(passive.id, 1, "on_defeated", "self_revive", "self", 7000),
            E(passive.id, 2, "on_defeated", "apply_status", "self", 5000, "AttackUp", 2)]);
        var match = Start(data, enemies: 1, enemyHealth: 1, otherHealth: 1);
        Seed(match, "enemy", BattleStatusKind.AttackUp, 2, 3000);
        Seed(match, "other0", BattleStatusKind.ReviveBuff, 2, 3000);
        Seed(match, "other0", BattleStatusKind.Poison, 2, 500, "hero");

        var result = Cast(match, skill.id, "enemy");
        foreach (var id in new[] { "enemy", "other0" })
        {
            var events = result.Events.Where(e => e.TargetId == id).ToArray();
            var death = Assert.Single(events, e => e.Kind == BattleFlowEventKind.UnitDefeated);
            var revival = Assert.Single(events, e => e.Kind == BattleFlowEventKind.UnitRevived);
            var removed = events.Where(e => e.Kind == BattleFlowEventKind.StatusRemoved).ToArray();
            Assert.Equal(id == "enemy" ? 1 : 2, removed.Length);
            Assert.All(removed, e => Assert.True(death.Sequence < e.Sequence && e.Sequence < revival.Sequence,
                $"{id} {e.StatusKind} removal {e.Sequence} must precede revival {revival.Sequence}"));
            if (id == "enemy")
                Assert.Contains(events, e => e.Kind == BattleFlowEventKind.StatusApplied &&
                    e.StatusKind == BattleStatusKind.AttackUp && e.Sequence > revival.Sequence);
        }
        Assert.Empty(result.Snapshot.GetUnit("other0").Statuses);
        Assert.Equal(5000, Assert.Single(result.Snapshot.GetUnit("enemy").Statuses).Strength);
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
