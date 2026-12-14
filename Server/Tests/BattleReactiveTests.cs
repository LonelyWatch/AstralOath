using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleB08RulesTests;

public sealed class BattleReactiveTests
{
    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    public void BasicFollowUpUsesSelectedAttackDownOrBurnOnceAndInheritsBasicRank(bool weakened, bool burn, bool expected)
    {
        var skill = S("hero.s1", 1, "one_enemy", true);
        skill.soulBurnCost = 20;
        skill.soulBurnKind = "enhance_effect";
        var follow = S("hero.s4", 4, "all_enemies", true);
        follow.hidden = true;
        var trigger = E(skill.id, 2, "after_attack", "trigger_skill", "self", 4);
        trigger.condition = "selected_attack_down_or_burn";
        var data = D([skill, follow], [E(skill.id, 1, "impact", "damage"), trigger, E(follow.id, 1, "impact", "damage"),
            E(follow.id, 2, "impact", "inherit_skill_ranks", "self", 1)]);
        data.enhancements = [new() { skillId = skill.id, step = 1, kind = "damage_bp", value = 3500 }];
        var match = F(data, otherEnemies: 1, rank: 1);
        Seed(match, weakened ? "enemy" : "other0", BattleStatusKind.AttackDown, 3, 5000);
        var result = Act(match, skill.id, "enemy", burn);
        Assert.Equal(expected ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == follow.id));
        var damage = result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).ToArray();
        Assert.Equal(expected ? 3 : 1, damage.Length);
        Assert.All(damage, e => Assert.Equal(EpicSevenCombatMath.Damage(1000, 0, 10000, 10000, 10000, 0, 3500, 0,
            e.HitKind, 15000), e.Amount));
    }

    [Theory]
    [InlineData(0, true, 1)]
    [InlineData(3, true, 2)]
    [InlineData(3, false, 0)]
    public void DefenseBreakRequiresAttackDownAndAwakeningControlsDuration(int awakening, bool weakened, int turns)
    {
        var skill = S("hero.s3", 3, "one_enemy", true);
        var basic = E(skill.id, 3, "after_hit", "apply_status", "targets", 7000, "DefenseDown", 1);
        basic.condition = "recipient_attack_down_unawakened";
        var awakened = E(skill.id, 4, "after_hit", "apply_status", "targets", 7000, "DefenseDown", 2);
        awakened.condition = "recipient_attack_down_awakened";
        var match = F(D([skill], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "impact", "ignore_resistance", "self", 1), basic, awakened]), awakening: awakening, enemyMaximum: 100000);
        if (weakened) Seed(match, "enemy", BattleStatusKind.AttackDown, 3, 5000);
        var result = Act(match, skill.id, "enemy");
        Assert.Equal(turns, result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.DefenseDown)?.RemainingTurns ?? 0);
        Assert.Equal(turns > 0 ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.StatusApplied));
    }

    [Fact]
    public void TurnStartPassiveChoosesOnlyTheEnemyWithHighestReadiness()
    {
        var passive = S("hero.s2", 2, "passive");
        var attack = S("hero.s1", 1, "one_enemy", true);
        var proc = E(passive.id, 1, "turn_start", "apply_status", "highest_readiness_enemy", 5000, "AttackDown", 2);
        proc.chanceBp = 8500;
        var data = D([attack, passive], [E(attack.id, 1, "impact", "damage"), proc]);
        data.enhancements = [new() { skillId = passive.id, step = 1, kind = "effect_chance_bp", value = 1500 }];
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var match = F(data, otherEnemies: 1, enemySpeed: 100, otherSpeed: 400, rank: 1, seed: seed);
            var row = Assert.Single(match.OpeningEvents, e => e.Kind == BattleFlowEventKind.StatusApplied || e.Kind == BattleFlowEventKind.EffectRejected);
            Assert.Equal("other0", row.TargetId);
            Assert.Equal(BattleStatusKind.AttackDown, row.StatusKind);
        }
    }

    [Theory]
    [InlineData("ally0", false, false, null, 0, 0)]
    [InlineData("ally2", false, false, null, 1, 1)]
    [InlineData("ally2", true, false, null, 1, 0)]
    [InlineData("ally2", false, true, null, 1, 1)]
    [InlineData("ally2", false, false, BattleStatusKind.Stun, 1, 0)]
    [InlineData("ally2", false, false, BattleStatusKind.Bind, 0, 0)]
    [InlineData("ally2", false, false, BattleStatusKind.Restrict, 0, 1)]
    public void BackLineRespondsOnceSeparatingReadinessAndCounter(string target, bool suppressed, bool area,
        BattleStatusKind? control, int pushes, int counters)
    {
        var hit = S("enemy.s1", 1, area ? "all_enemies" : "one_enemy", true);
        var basic = S("hero.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var effects = new List<BattleCatalogData.EffectRow> { E(hit.id, 1, "impact", "damage"),
            E(basic.id, 1, "impact", "damage"),
            E(passive.id, 1, "on_back_row_attacked", "readiness_fixed", "self", 1500),
            E(passive.id, 2, "on_back_row_attacked", "counterattack", "self", 1) };
        if (suppressed) effects.Add(E(hit.id, 2, "impact", "suppress_counter", "self", 1));
        var match = F(D([hit, basic, passive], effects.ToArray()), allies: 3, first: "enemy");
        if (control.HasValue) Seed(match, "hero", control.Value, 3);
        if (area) Seed(match, "hero", BattleStatusKind.Counter, 3, 10000);
        int before = match.Snapshot.GetUnit("hero").ReadinessBp;
        var result = Act(match, hit.id, target);
        var changes = result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero").ToArray();
        Assert.Equal(pushes, changes.Length);
        if (pushes > 0) Assert.Equal(before + 1500, changes[0].Amount);
        var reactions = result.Events.Where(e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.Counter).ToArray();
        Assert.Equal(counters, reactions.Length);
        if (counters > 0)
        {
            Assert.Equal(basic.id, reactions[0].SkillId);
            Assert.Equal("enemy", reactions[0].TargetId);
        }
    }

    [Theory]
    [InlineData(false, false, 2000)]
    [InlineData(false, true, 8000)]
    [InlineData(true, false, 4000)]
    public void StunUsesExactlyOneOwnTurnBurnOrOffTurnRate(bool offTurn, bool burn, int expectedChance)
    {
        bool Cast(ulong seed, bool control)
        {
            var hit = S("enemy.s1", 1, "one_enemy", true);
            var basic = S("hero.s1", 1, "one_enemy", true);
            basic.soulBurnCost = 10;
            basic.soulBurnKind = "enhance_effect";
            var effects = new List<BattleCatalogData.EffectRow> { E(hit.id, 1, "impact", "damage"),
                E(basic.id, 1, "impact", "damage"), E(basic.id, 2, "impact", "ignore_resistance", "self", 1) };
            void Stun(string condition, int chance)
            {
                var row = E(basic.id, effects.Count, "after_hit", "apply_status", "targets", 0, "Stun", 1);
                row.condition = condition;
                row.chanceBp = chance;
                effects.Add(row);
            }
            if (control) Stun("none", expectedChance);
            else
            {
                Stun("caster_own_turn_no_burn", 2000);
                Stun("caster_off_turn", 4000);
                Stun("soul_burn", 8000);
            }
            var match = F(D([hit, basic], effects.ToArray()), first: offTurn ? "enemy" : "hero", seed: seed);
            if (offTurn) Seed(match, "hero", BattleStatusKind.Counter, 3, 10000);
            var result = offTurn ? Act(match, hit.id, "hero") : Act(match, basic.id, "enemy", burn);
            return result.Events.Any(e => e.Kind == BattleFlowEventKind.StatusApplied && e.StatusKind == BattleStatusKind.Stun && e.TargetId == "enemy");
        }
        var outcomes = new HashSet<bool>();
        for (ulong seed = 1; seed <= 40; seed++)
        {
            bool expected = Cast(seed, true);
            Assert.Equal(expected, Cast(seed, false));
            outcomes.Add(expected);
        }
        Assert.Equal(2, outcomes.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CleanseTwoDistinctDebuffedAlliesOrRemoveEveryDebuffWithBurn(bool burn)
    {
        var hit = S("hero.s1", 1, "one_enemy", true);
        hit.soulBurnCost = 20;
        hit.soulBurnKind = "enhance_effect";
        var small = E(hit.id, 2, "after_attack", "cleanse", "two_debuffed_allies", 1);
        small.condition = "no_soul_burn";
        var all = E(hit.id, 3, "after_attack", "cleanse_all", "allies");
        all.condition = "soul_burn";
        var match = F(D([hit], [E(hit.id, 1, "impact", "damage"), small, all]), allies: 3);
        foreach (var id in new[] { "hero", "ally1", "ally2" })
        {
            Seed(match, id, BattleStatusKind.AttackDown, 3, 5000);
            Seed(match, id, BattleStatusKind.SpeedDown, 2, 3000);
        }
        var result = Act(match, hit.id, "enemy", burn);
        var cleansed = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusRemoved && e.SourceId == "hero").ToArray();
        Assert.Equal(burn ? 6 : 2, cleansed.Length);
        Assert.Equal(burn ? 3 : 2, cleansed.Select(e => e.TargetId).Distinct().Count());
        Assert.DoesNotContain(cleansed, e => e.TargetId == "ally0");
    }

    [Theory]
    [InlineData("one_enemy", null, false)]
    [InlineData("two_enemies", null, false)]
    [InlineData("all_enemies", BattleStatusKind.Bind, false)]
    [InlineData("all_enemies", BattleStatusKind.Stun, false)]
    [InlineData("all_enemies", null, true)]
    public void OnlyFullAreaDamageTriggersOneTeamCleanseAndHealWithIndependentCooldown(
        string targeting, BattleStatusKind? control, bool proc)
    {
        var hit = S("enemy.s1", 1, targeting, true);
        var passive = S("hero.s2", 2, "passive");
        var follow = S("hero.s4", 4, "all_allies");
        follow.hidden = true;
        follow.casterHealthHealBp = 2000;
        var guard = E(passive.id, 1, "damage_guard", "damage_reduction", "allies", 2500);
        guard.condition = "all_target_attack";
        var data = D([hit, passive, follow], [E(hit.id, 1, "impact", "damage"), guard,
            E(passive.id, 2, "after_team_aoe", "trigger_skill", "self", 4, turns: 2),
            E(follow.id, 1, "impact", "cleanse", "allies", 1),
            E(follow.id, 2, "impact", "heal", "allies"),
            E(follow.id, 3, "impact", "readiness_fixed", "self", 3000)]);
        var match = F(data, allies: 2, first: "enemy", heroHealth: 7000);
        if (control != null) Seed(match, "hero", control.Value, 3);
        Seed(match, "ally0", BattleStatusKind.Unhealable, 3);
        int before = match.Snapshot.GetUnit("hero").ReadinessBp;
        var result = Act(match, hit.id, "ally0");
        var actions = result.Events.Where(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == follow.id).ToArray();
        Assert.Equal(proc ? 1 : 0, actions.Length);
        Assert.Equal(proc ? 2 : 0, result.Snapshot.GetUnit("hero").GetCooldown(passive.id));
        if (!proc) return;
        Assert.Equal("hero", actions[0].TargetId);
        Assert.Equal(BattleActionOrigin.ExtraAttack, actions[0].Origin);
        var removed = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == "ally0");
        var allyHeal = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing && e.TargetId == "ally0");
        Assert.True(removed.Sequence < allyHeal.Sequence);
        Assert.Equal(before + 3000, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged).Amount);
        var second = Act(match, hit.id, "ally0");
        Assert.DoesNotContain(second.Events, e => e.Kind == BattleFlowEventKind.Action && e.SkillId == follow.id);
        Assert.Equal(2, second.Snapshot.GetUnit("hero").GetCooldown(passive.id));
    }

    [Fact]
    public void ConditionalTriggerUsesOnlyTheSelectedTargetsSilenceAndDoublesOneRoll()
    {
        bool Cast(ulong seed, bool silenced, bool control)
        {
            var basic = S("hero.s1", 1, "one_enemy", true);
            var follow = S("hero.s4", 4, "all_enemies", true);
            follow.hidden = true;
            var trigger = E(basic.id, 2, "after_attack", "trigger_skill", "self", 4);
            trigger.chanceBp = control && silenced ? 7000 : 3500;
            if (!control) { trigger.chanceBonusStatus = "Silence"; trigger.chanceBonusBp = 3500; }
            var match = F(D([basic, follow], [E(basic.id, 1, "impact", "damage"), trigger,
                E(follow.id, 1, "impact", "damage")]), otherEnemies: 1, seed: seed);
            Seed(match, silenced ? "enemy" : "other0", BattleStatusKind.Silence, 2);
            var result = Act(match, basic.id, "enemy");
            return result.Events.Any(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == follow.id);
        }
        bool sawBonus = false;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var normal = Cast(seed, false, true);
            var doubled = Cast(seed, true, true);
            Assert.Equal(normal, Cast(seed, false, false));
            Assert.Equal(doubled, Cast(seed, true, false));
            sawBonus |= doubled && !normal;
        }
        Assert.True(sawBonus);
    }

    [Fact]
    public void RandomReadinessRollsPerTargetInBoundsAndRespectsImmunity()
    {
        var skill = S("hero.s4", 4, "all_enemies", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_hit", "reduce_readiness_random", "targets", 1500, turns: 50)]);
        int[] Deltas(ulong seed)
        {
            var match = F(data, otherEnemies: 2, seed: seed, enemySpeed: 475, otherSpeed: 475);
            Seed(match, "other1", BattleStatusKind.Immunity, 3);
            var before = match.Snapshot;
            var result = Act(match, skill.id);
            var rows = result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged).ToArray();
            Assert.Equal(2, rows.Length);
            Assert.DoesNotContain(rows, e => e.TargetId == "other1");
            return rows.Select(row => before.GetUnit(row.TargetId).ReadinessBp - row.Amount).ToArray();
        }
        var values = Deltas(17);
        Assert.Equal(values, Deltas(17));
        Assert.NotEqual(values[0], values[1]);
        var all = Enumerable.Range(1, 80).SelectMany(i => Deltas((ulong)i)).ToArray();
        Assert.All(all, delta => Assert.InRange(delta, 1500, 5000));
        Assert.True(all.Min() < 2000 && all.Max() > 4500);
    }

    [Fact]
    public void BackRowCounterUsesOneRollAndNeverChainsAnotherCounter()
    {
        var hit = S("enemy.s1", 1, "one_enemy", true);
        hit.alwaysCritical = true;
        var basic = S("hero.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var counter = E(passive.id, 1, "on_back_row_attacked", "counterattack", "self", 1);
        counter.chanceBp = 3500;
        var data = D([hit, basic, passive], [E(hit.id, 1, "impact", "damage"),
            E(basic.id, 1, "impact", "damage"), counter]);
        var outcomes = new HashSet<bool>();
        for (ulong seed = 1; seed <= 64; seed++)
        {
            var match = F(data, first: "enemy", allies: 3, seed: seed);
            Seed(match, "enemy", BattleStatusKind.Counter, 3, 10000);
            var result = Act(match, hit.id, "ally2");
            var expected = EpicSevenCombatMath.Roll(new BattleRandom(seed ^ 0x9E3779B97F4A7C15UL), 3500);
            outcomes.Add(expected);
            var events = result.Events.Where(row => row.Kind == BattleFlowEventKind.Action && row.Origin == BattleActionOrigin.Counter).ToArray();
            Assert.Equal(expected ? 1 : 0, events.Length);
            if (expected) Assert.Equal("hero", events[0].SourceId);
        }
        Assert.Equal(2, outcomes.Count);
    }

    [Fact]
    public void NonPrimaryAreaHitAlsoTriggersHealingWithoutBecomingAnotherAttack()
    {
        var hit = S("enemy.s1", 1, "one_enemy", true);
        var extra = S("enemy.s4", 4, "all_enemies", true);
        extra.hidden = true;
        var passive = S("hero.s2", 2, "passive");
        var heal = S("hero.s4", 4, "all_allies");
        heal.hidden = true;
        heal.casterHealthHealBp = 2000;
        var data = D([hit, extra, passive, heal], [E(hit.id, 1, "impact", "damage"),
            E(hit.id, 2, "after_attack", "trigger_skill", "self", 4), E(extra.id, 1, "impact", "damage"),
            E(passive.id, 1, "after_team_aoe", "trigger_skill", "self", 4, turns: 2),
            E(heal.id, 1, "impact", "heal", "allies")]);
        var result = Act(F(data, first: "enemy", allies: 1), hit.id, "ally0");
        Assert.Equal(new[] { hit.id, extra.id, heal.id }, result.Events.Where(e => e.Kind == BattleFlowEventKind.Action).Select(e => e.SkillId));
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.Healing));
        Assert.Equal(2, result.Snapshot.GetUnit("hero").GetCooldown(passive.id));
    }

    [Fact]
    public void AreaHealingCooldownRequiresTwoTurnsOfItsOwnerAndDoesNotDisableDamageReduction()
    {
        var hit = S("enemy.s1", 1, "all_enemies", true);
        hit.alwaysCritical = true;
        var wait = S("hero.s1", 1, "self");
        var passive = S("hero.s2", 2, "passive");
        var heal = S("hero.s4", 4, "all_allies");
        heal.hidden = true;
        heal.casterHealthHealBp = 2000;
        var guard = E(passive.id, 1, "damage_guard", "damage_reduction", "allies", 2500);
        guard.condition = "all_target_attack";
        var data = D([hit, wait, passive, heal], [E(hit.id, 1, "impact", "damage"),
            E(wait.id, 1, "impact", "readiness", "self"), guard,
            E(passive.id, 2, "after_team_aoe", "trigger_skill", "self", 4, turns: 2),
            E(heal.id, 1, "impact", "heal", "allies"),
            E(heal.id, 2, "impact", "readiness_fixed", "self", 3000)]);
        var match = F(data, first: "enemy", heroSpeed: 400, enemySpeed: 500);
        var first = Act(match, hit.id);
        Assert.Equal(2, first.Snapshot.GetUnit("hero").GetCooldown(passive.id));
        Assert.Equal(1, Act(match, wait.id).Snapshot.GetUnit("hero").GetCooldown(passive.id));
        var second = Act(match, hit.id);
        Assert.DoesNotContain(second.Events, row => row.Kind == BattleFlowEventKind.Healing);
        Assert.Equal(0, Act(match, wait.id).Snapshot.GetUnit("hero").GetCooldown(passive.id));
        var third = Act(match, hit.id);
        Assert.Single(third.Events, row => row.Kind == BattleFlowEventKind.Healing);
        int Damage(BattleCommandResult result) => Assert.Single(result.Events, row => row.Kind == BattleFlowEventKind.Damage).Amount;
        Assert.Equal(Damage(first), Damage(second));
        Assert.Equal(Damage(second), Damage(third));
        Assert.Equal(2, third.Snapshot.GetUnit("hero").GetCooldown(passive.id));
    }
}
