using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

public sealed class BattleB11SpecialtyTests
{
    [Theory]
    [InlineData(4999, false)]
    [InlineData(5000, true)]
    [InlineData(8100, true)]
    public void TurnStartChecksThresholdOnAnActiveSkillRune(int health, bool expected)
    {
        var skill = S("hero.s1", 1, "self");
        var status = E(skill.id, 2, "turn_start", "apply_status", "self", 5000, "CriticalChanceUp", 1);
        status.condition = "caster_health_at_least_half";
        var m = Start(D([skill], [E(skill.id, 1, "impact", "readiness", "self"), status]), heroHealth: health);
        var actual = m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.CriticalChanceUp);
        Assert.Equal(expected ? 1 : 0, actual?.RemainingTurns ?? 0);
    }

    [Theory]
    [InlineData(true, 10000)]
    [InlineData(false, 10000)]
    [InlineData(false, 0)]
    public void WindRosterIncludesDefeatedMembersAndChoosesJustOneBranch(bool fullWind, int allyHealth)
    {
        var skill = S("hero.s2", 2, "one_enemy", true);
        var normal = E(skill.id, 2, "after_hit", "apply_status", "targets", 7000, "DefenseDown", 2);
        normal.condition = "team_not_all_wind";
        normal.chanceBp = 7500;
        var improved = E(skill.id, 3, "after_hit", "apply_status", "targets", 7000, "DefenseDown", 2);
        improved.condition = "team_all_wind";
        var push = E(skill.id, 4, "after_attack", "readiness_fixed", "highest_attack_ally", 3000);
        push.condition = "team_all_wind";
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), normal, improved, push]);
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var m = Start(data, allies: 1, allyHealth: allyHealth, seed: seed, wind: true, mixed: !fullWind);
            var result = Cast(m, skill.id, "enemy");
            var changes = result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged).ToArray();
            Assert.Equal(fullWind ? 1 : 0, changes.Length);
            if (fullWind)
            {
                Assert.Equal("ally0", changes[0].TargetId);
                Assert.Equal(3020, changes[0].Amount);
            }
            var reference = E(skill.id, 2, "after_hit", "apply_status", "targets", 7000, "DefenseDown", 2);
            reference.chanceBp = fullWind ? 10000 : 7500;
            var control = D([skill], [E(skill.id, 1, "impact", "damage"), reference]);
            var baseline = Cast(Start(control, allies: 1, allyHealth: allyHealth, seed: seed, wind: true, mixed: !fullWind),
                skill.id, "enemy");
            Assert.Equal(baseline.Events.Where(e => e.StatusKind == BattleStatusKind.DefenseDown).Select(e => e.Kind),
                result.Events.Where(e => e.StatusKind == BattleStatusKind.DefenseDown).Select(e => e.Kind));
        }
    }

    [Theory]
    [InlineData(false, 0, 2, 2)]
    [InlineData(false, 10000, 3, 2)]
    [InlineData(true, 0, 3, 3)]
    [InlineData(true, 10000, 4, 3)]
    public void RuneAndBurnStackOnlyOnMatchingGrant(bool burn, int chance, int attack, int effectiveness)
    {
        var skill = S("hero.s3", 3, "all_allies");
        skill.soulBurnKind = "extend_granted_buffs";
        skill.soulBurnTurns = 1;
        skill.soulBurnCost = 10;
        var bonus = E(skill.id, 1, "impact", "granted_duration_bonus", "allies", 1, "AttackUp");
        bonus.chanceBp = chance;
        var data = D([skill], [bonus, E(skill.id, 2, "impact", "apply_status", "allies", 5000, "AttackUp", 2),
            E(skill.id, 3, "impact", "apply_status", "allies", 5000, "EffectivenessUp", 2)]);
        if (chance == 0)
        {
            data.effects = data.effects.Skip(1).ToArray();
            data.effects[0].order = 1;
            data.effects[1].order = 2;
        }
        var m = Start(data, allies: 2);
        Seed(m, "ally0", BattleStatusKind.SpeedUp, 2, 3000);
        var result = Cast(m, skill.id, burn: burn);
        Assert.Equal(2, result.Snapshot.GetUnit("ally0").GetStatus(BattleStatusKind.SpeedUp)!.RemainingTurns);
        foreach (string id in new[] { "ally0", "ally1" })
        {
            var ally = result.Snapshot.GetUnit(id);
            Assert.Equal(attack, ally.GetStatus(BattleStatusKind.AttackUp)!.RemainingTurns);
            Assert.Equal(effectiveness, ally.GetStatus(BattleStatusKind.EffectivenessUp)!.RemainingTurns);
        }
    }

    [Fact]
    public void DurationBonusRollIsSharedByAllRecipientsAndNotCachedBetweenMatches()
    {
        var skill = S("hero.s3", 3, "all_allies");
        var bonus = E(skill.id, 1, "impact", "granted_duration_bonus", "allies", 1, "AttackUp");
        bonus.chanceBp = 1000;
        var data = D([skill], [bonus, E(skill.id, 2, "impact", "apply_status", "allies", 5000, "AttackUp", 2)]);
        var durations = new HashSet<int>();
        for (ulong seed = 1; seed <= 48; seed++)
        {
            var result = Cast(Start(data, allies: 3, seed: seed), skill.id);
            int duration = Assert.Single(Enumerable.Range(0, 3).Select(i =>
                result.Snapshot.GetUnit("ally" + i).GetStatus(BattleStatusKind.AttackUp)!.RemainingTurns).Distinct());
            durations.Add(duration);
        }
        Assert.True(durations.SetEquals([2, 3]));
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 1)]
    public void DualAttackIsPrecededByImmunityForOnlyCasterAndStrongestOtherAlly(bool burn, int cooldown)
    {
        var skill = S("hero.s2", 2, "one_enemy", true);
        var helper = S("ally0.s1", 1, "one_enemy", true);
        skill.cooldownTurns = 3;
        skill.soulBurnKind = "reduce_cooldown";
        skill.soulBurnTurns = 2;
        skill.soulBurnCost = 10;
        var m = Start(D([skill, helper], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_attack", "apply_status", "self", 0, "Immunity", 2),
            E(skill.id, 3, "after_attack", "apply_status", "highest_attack_other_ally", 0, "Immunity", 2),
            E(skill.id, 4, "after_attack", "dual_attack"), E(helper.id, 1, "impact", "damage")]),
            allies: 2, enemySpeed: 400);
        var result = Cast(m, skill.id, "enemy", burn);
        var actions = result.Events.ToList();
        int dual = actions.FindIndex(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == helper.id);
        Assert.True(dual > 0);
        Assert.Equal(2, actions.Take(dual).Count(e => e.StatusKind == BattleStatusKind.Immunity));
        Assert.Null(result.Snapshot.GetUnit("ally1").GetStatus(BattleStatusKind.Immunity));
        Assert.Equal(cooldown, actions.First(e => e.Kind == BattleFlowEventKind.CooldownChanged && e.SkillId == skill.id).Amount);
        Assert.Equal(cooldown - 1, result.Snapshot.GetUnit("hero").GetCooldown(skill.id));
    }

    [Fact]
    public void BackRowBarrierUsesCasterMaxHealthAndCanBeSpentOnlyOnce()
    {
        var rune = S("hero.s1", 1, "self");
        var hit = S("enemy.s1", 1, "one_enemy", true);
        var shield = E(rune.id, 2, "on_back_row_attacked", "back_row_barrier_once", "targets", 4000, turns: 3);
        shield.condition = "recipient_health_at_most_half";
        var data = D([rune, hit], [E(rune.id, 1, "impact", "readiness", "self"), shield,
            E(hit.id, 1, "impact", "damage")]);
        var m = Start(data, "enemy", allies: 3, allyHealth: 9000, heroHealth: 6000, allyMaxHealth: 15000);
        Assert.Null(Cast(m, hit.id, "ally0").Snapshot.GetUnit("ally0").GetStatus(BattleStatusKind.Barrier));
        var first = Cast(m, hit.id, "ally2");
        var barrier = first.Snapshot.GetUnit("ally2").GetStatus(BattleStatusKind.Barrier);
        Assert.NotNull(barrier);
        Assert.Equal(4000, barrier.Strength);
        Assert.Equal(3, barrier.RemainingTurns);
        var again = Cast(m, hit.id, "ally2");
        Assert.InRange(again.Snapshot.GetUnit("ally2").GetStatus(BattleStatusKind.Barrier)!.Strength, 1, 3999);
        var final = Cast(m, hit.id, "ally2");
        Assert.Null(final.Snapshot.GetUnit("ally2").GetStatus(BattleStatusKind.Barrier));
    }
}
