using System.Reflection;
using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleBatch06MechanicsTests;

public sealed class BattleB08TurnTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 3000)]
    public void HiddenAoeResponseInheritsOnlyTheConfiguredPublicPassiveRanks(int rank, int bonus)
    {
        var incoming = S("enemy.s1", 1, "all_enemies", true);
        var basic = S("hero.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var response = S("hero.s4", 4, "one_enemy", true); response.hidden = true; response.attackRateBp = 7000;
        var gate = S("hero.s5", 5, "passive"); gate.hidden = true; gate.cooldownTurns = 2;
        var data = D([incoming, basic, passive, response, gate], [E(incoming.id, 1, "impact", "damage"),
            E(basic.id, 1, "impact", "damage"), E(basic.id, 2, "impact", "normal_hit_only", "self", 1),
            E(response.id, 1, "impact", "damage"), E(response.id, 2, "impact", "normal_hit_only", "self", 1),
            E(response.id, 3, "impact", "target_health_rate_bonus", "targets", 400),
            E(response.id, 4, "impact", "inherit_skill_ranks", "self", 2),
            E(gate.id, 1, "after_received_aoe", "trigger_skill", "attacker", 4)]);
        data.enhancements = new[] { 500, 500, 500, 500, 1000 }.Select((value, i) =>
            new BattleCatalogData.EnhancementRow { skillId = passive.id, step = i + 1, kind = "damage_bp", value = value }).ToArray();
        var result = Act(F(data, first: "enemy", rank: rank), incoming.id);
        Assert.Equal(EpicSevenCombatMath.Damage(1000, 0, 10000, 7000, 10000, 0, bonus, 0, BattleHitKind.Normal, 15000,
            additionalBaseDamage: 800), Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.SourceId == "hero").Amount);
        var own = Act(F(data, rank: rank), basic.id, "enemy");
        Assert.Equal(1871, Assert.Single(own.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
    }
    [Fact]
    public void OtherAllyTurnEndPushesHolderButOwnAndEnemyTurnsDoNot()
    {
        var wait = S("ally0.s1", 1, "self");
        var own = S("hero.s1", 1, "self");
        var enemy = S("enemy.s1", 1, "self");
        var passive = S("hero.s2", 2, "passive");
        var data = D([wait, own, enemy, passive], [E(wait.id, 1, "impact", "readiness", "self"),
            E(own.id, 1, "impact", "readiness", "self"), E(enemy.id, 1, "impact", "readiness", "self"),
            E(passive.id, 1, "other_ally_turn_end", "readiness", "self", 1000)]);
        foreach (var first in new[] { "hero", "enemy", "ally0" })
        {
            var result = Act(F(data, first: first, allies: 1), first + ".s1");
            Assert.Equal(first == "ally0" ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero"));
        }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void EnemyTurnEndReadyListenerReadsItsActiveSkillsCurrentCooldown(bool cooling, bool expected)
    {
        var wait = S("enemy.s1", 1, "self");
        var listener = S("hero.s2", 2, "all_enemies", true);
        listener.cooldownTurns = 3;
        var row = E(listener.id, cooling ? 3 : 2, "enemy_turn_end", "readiness", "self", 1000);
        row.condition = "own_skill_ready";
        var effects = new List<BattleCatalogData.EffectRow> { E(wait.id, 1, "impact", "readiness", "self"),
            E(listener.id, 1, "impact", "damage"), row };
        if (cooling) effects.Add(E(listener.id, 2, "battle_start", "opening_max_cooldown", "self"));
        var data = D([wait, listener], effects.ToArray());
        var result = Act(F(data, first: "enemy"), wait.id);
        Assert.Equal(expected, result.Events.Any(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero"));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10000, 900)]
    [InlineData(25000, 2250)]
    public void OpeningEffectivenessConversionIsFixedOnceAndHasNoInventedCap(int effectiveness, int bonus)
    {
        var skill = S("hero.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var data = D([skill, passive], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "normal_hit_only", "self", 1),
            E(passive.id, 1, "battle_start", "opening_attack_from_effectiveness", "self", 900)]);
        var match = Build(data, effectiveness: effectiveness);
        Assert.Equal(bonus, match.Snapshot.GetUnit("hero").OpeningAttackBonus);
        Assert.Equal(bonus == 0 ? 0 : 1, match.OpeningEvents.Count(e => e.Kind == BattleFlowEventKind.OpeningAttackBonusApplied));
        var result = Act(match, skill.id, "enemy");
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.OpeningAttackBonusApplied);
        Assert.Equal(EpicSevenCombatMath.Damage(1000 + bonus, 0, 10000, 10000, 10000, 0, 0, 0, BattleHitKind.Normal, 15000),
            Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
    }

    [Fact]
    public void HiddenCooldownGroupsAreIndependentAndOnlyTickOnTheirOwnersTurns()
    {
        var enemy = S("enemy.s1", 1, "all_enemies", true);
        var utility = S("enemy.s2", 2, "self");
        var wait = S("hero.s1", 1, "self");
        var response = S("hero.s4", 4, "one_enemy", true); response.hidden = true;
        var aoeGate = S("hero.s5", 5, "passive"); aoeGate.hidden = true; aoeGate.cooldownTurns = 2;
        var nonAttackGate = S("hero.s6", 6, "passive"); nonAttackGate.hidden = true; nonAttackGate.cooldownTurns = 2;
        var data = D([enemy, utility, wait, response, aoeGate, nonAttackGate], [E(enemy.id, 1, "impact", "damage"),
            E(utility.id, 1, "impact", "readiness", "self"), E(wait.id, 1, "impact", "readiness", "self"),
            E(response.id, 1, "impact", "damage"), E(aoeGate.id, 1, "after_received_aoe", "trigger_skill", "attacker", 4),
            E(nonAttackGate.id, 1, "after_enemy_non_attack_ready", "readiness", "self", 2000)]);
        var match = Build(data, first: "enemy", enemySpeed: 50, heroSpeed: 1);
        var replay = Build(data, first: "enemy", enemySpeed: 50, heroSpeed: 1);
        BattleCommandResult Use(string skill)
        {
            var actual = Act(match, skill);
            var reproduced = Act(replay, skill);
            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(actual), System.Text.Json.JsonSerializer.Serialize(reproduced));
            return actual;
        }
        var first = Use(enemy.id);
        Assert.Single(first.Events, e => e.Kind == BattleFlowEventKind.Action && e.SourceId == "hero" && e.SkillId == response.id);
        Assert.Equal(2, first.Snapshot.GetUnit("hero").GetCooldown(aoeGate.id));
        var second = Use(utility.id);
        Assert.Equal(2, second.Snapshot.GetUnit("hero").GetCooldown(aoeGate.id));
        Assert.Equal(2, second.Snapshot.GetUnit("hero").GetCooldown(nonAttackGate.id));
        Assert.Single(second.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero");
        var third = Use(utility.id);
        Assert.DoesNotContain(third.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero");
        Assert.Equal(2, third.Snapshot.GetUnit("hero").GetCooldown(nonAttackGate.id));
        for (int i = 0; match.Snapshot.CurrentActorId != "hero" && i < 600; ++i) Use(utility.id);
        Assert.Equal("hero", match.Snapshot.CurrentActorId);
        Assert.Equal(2, match.Snapshot.GetUnit("hero").GetCooldown(aoeGate.id));
        Assert.Equal(2, match.Snapshot.GetUnit("hero").GetCooldown(nonAttackGate.id));
        var own = Use(wait.id);
        Assert.Equal(1, own.Snapshot.GetUnit("hero").GetCooldown(aoeGate.id));
        Assert.Equal(1, own.Snapshot.GetUnit("hero").GetCooldown(nonAttackGate.id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RomanticCancelChecksFullResourceAfterGainAndExtendsBuffBeforeTheExtraTurn(bool counter)
    {
        var basic = S("hero.s1", 1, "one_enemy", true); basic.resourceGain = 20;
        var incoming = S("enemy.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var data = D([basic, incoming, passive], [E(basic.id, 1, "impact", "damage"),
            E(basic.id, 2, "after_attack", "romantic_cancel", "self"), E(incoming.id, 1, "impact", "damage"),
            E(passive.id, 1, "on_attacked", "counterattack", "self")]);
        Opening(data, "hero", "AttackUp", 2, 5000);
        var match = Build(data, first: counter ? "enemy" : "hero", resource: 80);
        var result = Act(match, counter ? incoming.id : basic.id, counter ? "hero" : "enemy");
        Assert.Equal(counter ? 100 : 0, result.Snapshot.GetUnit("hero").Resource!.Amount);
        Assert.Equal(!counter, result.Events.Any(e => e.Kind == BattleFlowEventKind.ExtraTurnGranted));
        var extensions = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusDurationChanged && e.TargetId == "hero" && e.StatusKind == BattleStatusKind.AttackUp && e.Status!.RemainingTurns == 3).ToArray();
        if (counter) Assert.Empty(extensions);
        else
        {
            var extension = Assert.Single(extensions);
            Assert.True(extension.Sequence < result.Events.Single(e => e.Kind == BattleFlowEventKind.ExtraTurnGranted).Sequence);
            Assert.Equal(2, result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp)!.RemainingTurns);
        }
    }

    [Fact]
    public void OneUnresistableBleedDoesNotBypassResistanceForTheOtherTwoInstances()
    {
        var skill = S("hero.s2", 2, "one_enemy", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_hit", "apply_status", status: "Bleed", turns: 2, value: 3000),
            E(skill.id, 3, "after_hit", "apply_status", status: "Bleed", turns: 2, value: 3000),
            E(skill.id, 4, "after_hit", "apply_status_unresistable", status: "Bleed", turns: 2, value: 3000)]);
        var result = Act(Build(data, enemyResistance: 20000), skill.id, "enemy");
        Assert.Single(result.Snapshot.GetUnit("enemy").Statuses, s => s.Kind == BattleStatusKind.Bleed);
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.EffectRejected && e.EffectRejection == BattleEffectRejection.Resisted));
    }

    [Fact]
    public void LifecycleBarrierTargetsWholeTeamAtOpeningAndLowestRatioAtOwnTurnEnd()
    {
        var wait = S("hero.s1", 1, "self");
        var passive = S("hero.s2", 2, "passive"); passive.casterHealthBarrierBp = 1000;
        var data = D([wait, passive], [E(wait.id, 1, "impact", "readiness", "self"),
            E(passive.id, 1, "battle_start", "apply_status", "allies", status: "Barrier", turns: 2),
            E(passive.id, 2, "turn_end", "apply_status", "lowest_health_ally", status: "Barrier", turns: 2)]);
        var match = Build(data, ally: true);
        Assert.Equal(2, match.OpeningEvents.Count(e => e.Kind == BattleFlowEventKind.StatusApplied && e.StatusKind == BattleStatusKind.Barrier));
        var result = Act(match, wait.id);
        Assert.Equal("ally0", Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied && e.StatusKind == BattleStatusKind.Barrier).TargetId);
    }

    private static BattleMatch Build(BattleCatalogData data, string first = "hero", int effectiveness = 0,
        int enemyResistance = 0, int heroSpeed = 501, int enemySpeed = 1, int? resource = null, bool ally = false)
    {
        BattleUnit U(string id, BattleSide side, int position)
        {
            var visible = data.skills.Where(s => s.heroId == id && !s.hidden).Select(s => s.id).ToArray();
            if (visible.Length == 0) visible = [data.skills.First(s => !s.hidden).id];
            var hidden = data.skills.Where(s => s.heroId == id && s.hidden).Select(s => s.id).ToArray();
            var form = (BattleUnitForm)Activator.CreateInstance(typeof(BattleUnitForm), BindingFlags.Instance | BindingFlags.NonPublic,
                null, ["normal", id, visible, hidden], null)!;
            int speed = id == "hero" ? heroSpeed : id == "enemy" ? enemySpeed : 1;
            if (first == "enemy" && heroSpeed == 501 && enemySpeed == 1) speed = id == "enemy" ? 501 : 1;
            BattleUnit unit;
            if (id == "hero" && resource.HasValue)
            {
                unit = BattleUnit.CreateHero(id, new HeroDefinition(id, id, BattleElement.Dark, "warrior", "leo", form,
                    new HeroGrowthPreset("b08.fixture", 3, 60000, 900000, 60000, speed * 1000), Array.Empty<HeroAwakeningStep>(),
                    new BattleResourceDefinition(BattleResourceKind.FightingSpirit, 100, openingGain: resource.Value)),
                    new BattleSlot(side, position), 60, 6, 0);
            }
            else unit = BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, BattleElement.Dark, form),
                new BattleSlot(side, position), 60, MonsterRank.Normal,
                new BattleStats(1000, 20000, 0, speed, effectivenessBp: effectiveness, effectResistanceBp: id == "enemy" ? enemyResistance : 0));
            if (id == "ally0") unit.ApplyDamage(1000);
            return unit;
        }
        var units = new List<BattleUnit> { U("hero", BattleSide.Ally, 1), U("enemy", BattleSide.Enemy, 1) };
        if (ally) units.Add(U("ally0", BattleSide.Ally, 2));
        return new BattleMatch("b08-turns", BattlePreviewFactory.RulesVersion, 17, new BattleFormation(units),
            new BattleSkillResolver(data, randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0));
    }
}
