using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;

public sealed class BattleRelease7RunesTests
{
    [Fact]
    public void TwoTurnCooldownEffectRollsOnceAndNeverPartiallyAppliesOneTurn()
    {
        var attack = S("hero.s3", 3, "one_enemy", true);
        var enemyBasic = S("enemy.s1", 1, "self");
        var cooldown = S("enemy.s2", 2, "self");
        cooldown.cooldownTurns = 4;
        var increase = E(attack.id, 2, "after_hit", "extend_cooldown_once", "targets", 2);
        increase.chanceBp = 7500;
        var data = D([attack, enemyBasic, cooldown], [
            E(attack.id, 1, "impact", "damage"), increase, E(enemyBasic.id, 1, "impact", "readiness_fixed", "self", 1),
            E(cooldown.id, 1, "impact", "readiness_fixed", "self", 1)]);
        var counts = new HashSet<int>();
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var result = Act(F(data, seed: seed), attack.id, "enemy");
            counts.Add(result.Snapshot.GetUnit("enemy").GetCooldown(cooldown.id));
        }
        Assert.Equal(new[] {0, 2}, counts.Order());
    }

    [Theory]
    [InlineData(19999, false)]
    [InlineData(20000, true)]
    public void AttackDamageCapHonorsTheHoldersEffectiveResistanceThreshold(int resistance, bool capped)
    {
        var incoming = S("enemy.s1", 1, "one_enemy", true);
        incoming.attackRateBp = 40000;
        var guard = S("hero.s2", 2, "passive");
        var cap = E(guard.id, 2, "damage_guard", "attack_damage_limit", "self", 3500);
        cap.condition = "caster_resistance_at_least_two_hundred_percent";
        var data = D([incoming, guard], [E(incoming.id, 1, "impact", "damage"),
            E(guard.id, 1, "passive", "passive_effect_resistance_fixed", "self", resistance), cap]);
        var result = Act(F(data, first: "enemy"), incoming.id, "hero");
        int loss = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount;
        if (capped) Assert.Equal(3500, loss); else Assert.True(loss > 3500);
    }

    [Theory]
    [InlineData(10000, 500, 0)]
    [InlineData(9500, 0, 500)]
    [InlineData(9800, 0, 200)]
    public void FalconerBarrierSamplesHealthBeforeHealingAndBothRecipientsGetIndependentRuneValues(
        int start, int barrier, int selfHeal)
    {
        var passive = S("hero.s2", 2, "passive");
        var shield = E(passive.id, 1, "turn_start", "caster_health_barrier", "self", 500, turns: 2);
        shield.condition = "caster_health_at_least_9999_bp";
        var recover = E(passive.id, 2, "turn_start", "heal_target_health", "self", 500);
        recover.condition = "caster_health_below_9999_bp";
        var data = D([passive], [shield, recover,
            E(passive.id, 3, "turn_start", "heal_target_health_fixed", "allies", 200)]);
        BattleUnit Unit(string id, BattleSide side, int slot, int health, int speed, string[] skills)
        {
            var form = new BattleUnitForm("normal", id, skills);
            var unit = BattleUnit.CreateMonster(id, new MonsterDefinition(id,id,BattleElement.Dark,form), new BattleSlot(side,slot),
                60, MonsterRank.Normal, new BattleStats(1000,10000,300,speed,0,15000));
            unit.ApplyDamage(10000-health);
            return unit;
        }
        var formation = new BattleFormation([Unit("hero", BattleSide.Ally, 1, start, 501, [passive.id]),
            Unit("ally", BattleSide.Ally, 2, 5000, 1, []), Unit("enemy", BattleSide.Enemy, 1, 10000, 1, [])]);
        var match = new BattleMatch("b07-falconer", BattlePreviewFactory.RulesVersion, 17, formation,
            new BattleSkillResolver(data, randomDualChanceBp: 0));
        Assert.Equal(barrier, match.Snapshot.GetUnit("hero").Barrier);
        Assert.Equal(10000, match.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(selfHeal, match.OpeningEvents.Where(e => e.Kind == BattleFlowEventKind.Healing && e.TargetId == "hero").Sum(e => e.Amount));
        Assert.Equal(200, Assert.Single(match.OpeningEvents, e => e.Kind == BattleFlowEventKind.Healing && e.TargetId == "ally").Amount);
        Assert.Equal(5200, match.Snapshot.GetUnit("ally").CurrentHealth);
    }

    [Fact]
    public void FixedRuneDamageJoinsTheSameMultiplierAsNormalSkillEnhancement()
    {
        var attack = S("hero.s1", 1, "one_enemy", true);
        var data = D([attack], [E(attack.id, 1, "impact", "damage"),
            E(attack.id, 2, "impact", "skill_damage_enhancement_bp", "self", 1000),
            E(attack.id, 3, "impact", "normal_hit_only", "self", 1)]);
        data.enhancements = [new BattleCatalogData.EnhancementRow {skillId=attack.id, step=1, kind="damage_bp", value=2000}];
        var result = Act(F(data, rank: 1), attack.id, "enemy");
        int expected = EpicSevenCombatMath.Damage(1000, 0, 10000, 10000, 10000, 0, 3000, 0, BattleHitKind.Normal, 15000);
        Assert.Equal(expected, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
    }
    [Theory]
    [InlineData(BattleElement.Light, true)]
    [InlineData(BattleElement.Fire, false)]
    public void EnemyTurnEndReadinessUsesTheActualEndingEnemyElement(BattleElement element, bool expected)
    {
        var wait = S("enemy.s1", 1, "self");
        var passive = S("hero.s1", 1, "self");
        var data = D([wait, passive], [E(wait.id, 1, "impact", "readiness_fixed", "self", 1),
            E(passive.id, 1, "after_light_enemy_turn", "readiness_fixed", "self", 3000)]);
        var match = RuneMatch(data, element);
        var result = Act(match, wait.id);
        Assert.Equal(expected ? 1 : 0,
            result.Events.Count(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero"));
    }

    [Theory]
    [InlineData(BattleElement.Light, true)]
    [InlineData(BattleElement.Ice, false)]
    public void LightPrimaryAttackOnAnotherAllyCanCounterWithOwnSecondSkill(BattleElement element, bool expected)
    {
        var attack = S("enemy.s1", 1, "one_enemy", true);
        var passive = S("hero.s1", 1, "self");
        var counter = S("hero.s2", 2, "all_enemies", true);
        counter.cooldownTurns = 3;
        var offTurnCooldown = E(counter.id, 2, "after_hit", "extend_cooldown_once", value: 1);
        offTurnCooldown.condition = "caster_own_turn_recipient_light";
        var next = S("enemy.s2", 2, "self");
        next.cooldownTurns = 4;
        var data = D([attack, passive, counter, next], [
            E(attack.id, 1, "impact", "damage"),
            E(passive.id, 1, "on_light_ally_attacked", "counter_with_skill", "self", 2),
            E(counter.id, 1, "impact", "damage"), offTurnCooldown,
            E(next.id, 1, "impact", "readiness_fixed", "self", 1)]);
        var match = RuneMatch(data, element);
        var result = Act(match, attack.id, "ally");
        var reaction = result.Events.Where(e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.Counter).ToArray();
        Assert.Equal(expected ? 1 : 0, reaction.Length);
        if (expected) Assert.Equal(counter.id, reaction[0].SkillId);
        Assert.Equal(0, result.Snapshot.GetUnit("enemy").GetCooldown(next.id));
    }

    [Theory]
    [InlineData(BattleElement.Light, true)]
    [InlineData(BattleElement.Ice, false)]
    public void ReadinessAfterLightAttackOnlyPushesTheHoldersOtherAlliesOnceBeforeTheirNextTurn(
        BattleElement element, bool expected)
    {
        var attack = S("enemy.s1", 1, "one_enemy", true);
        var passive = S("hero.s1", 1, "self");
        var data = D([attack, passive], [E(attack.id, 1, "impact", "damage"),
            E(passive.id, 1, "on_light_attacked", "readiness_fixed", "other_allies", 1000)]);
        var match = RuneMatch(data, element);
        var first = Act(match, attack.id, "hero");
        var pushed = first.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero").ToArray();
        Assert.Equal(expected ? 1 : 0, pushed.Length);
        if (expected) Assert.Equal("ally", pushed[0].TargetId);
        Assert.Equal("enemy", match.Snapshot.CurrentActorId);
        var next = Act(match, attack.id, "hero");
        Assert.DoesNotContain(next.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero");
    }

    [Fact]
    public void InjuredTargetPoolAddsToAttackBaseDamageOnTheFollowingAttack()
    {
        var wound = S("hero.s1", 1, "one_enemy", true);
        wound.attackRateBp = 2000;
        var attack = S("hero.s2", 2, "one_enemy", true);
        attack.attackRateBp = 2000;
        var enemy = S("enemy.s1", 1, "self");
        var data = D([wound, attack, enemy], [
            E(wound.id, 1, "impact", "damage"),
            E(wound.id, 2, "after_attack", "injury", value:1000),
            E(attack.id, 1, "impact", "damage"),
            E(attack.id, 2, "impact", "injury_base_damage_bp", "self", 4000),
            E(attack.id, 3, "impact", "normal_hit_only", "self", 1),
            E(enemy.id, 1, "impact", "readiness_fixed", "self", 1)]);
        var match = Match(data, rules: new BattleFlowRules(mode: BattleMode.Pvp), enemyHero:true);
        var woundEvent = Act(match, wound.id, "enemy");
        var targetBefore = woundEvent.Snapshot.GetUnit("enemy");
        Assert.True(targetBefore.InjuryAmount > 0);
        var result = Act(match, attack.id, "enemy");
        var expected = EpicSevenCombatMath.Damage(1000,targetBefore.Stats.Defense,10000,2000,10000,0,0,0,
            BattleHitKind.Normal,15000,additionalBaseDamage: targetBefore.InjuryAmount * 0.4m);
        Assert.Equal(expected, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
    }

    [Fact]
    public void TurnEndReadinessIsAnAuthoritativeLifecycleEventBehindItsChanceRoll()
    {
        var wait = S("hero.s1", 1, "self");
        var passive = S("hero.s2", 2, "passive");
        var push = E(passive.id, 1, "turn_end", "readiness_roll", "self", 5000);
        push.chanceBp = 1000;
        var data = D([wait, passive], [
            E(wait.id, 1, "impact", "readiness_fixed", "self", 0), push]);
        var outcomes = new HashSet<bool>();
        for (ulong seed = 1; seed <= 64; seed++)
        {
            var result = Act(F(data, seed:seed), wait.id);
            outcomes.Add(result.Events.Any(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero" && e.Amount == 5000));
        }
        Assert.Equal(2,outcomes.Count);
    }

    [Fact]
    public void CommanderSkillEnhancementDoesNotIncreaseFixedRuneDualChance()
    {
        var leader = S("hero.s1", 1, "one_enemy", true);
        var helper = S("ally0.s1", 1, "one_enemy", true);
        var passive = S("ally0.s2", 2, "passive");
        var data = D([leader, helper, passive], [
            E(leader.id, 1, "impact", "damage"), E(helper.id, 1, "impact", "damage"),
            E(passive.id, 1, "passive", "passive_dual_chance_fixed", "self", 2700),
            E(passive.id, 2, "after_caster_attack", "stack_attack_momentum", "self", 1000, "AttackMomentum", 5)]);
        data.enhancements = Enumerable.Range(1,5).Select(step => new BattleCatalogData.EnhancementRow {
            skillId=passive.id, step=step, kind="passive_stat_bp", value=100
        }).ToArray();
        int successes = 0;
        for (ulong seed = 1; seed <= 64; seed++)
        {
            BattleCommandResult Cast(int rank) => Act(F(data, allies:1, seed:seed, rank:rank), leader.id, "enemy");
            var baseResult = Cast(0);
            var enhanced = Cast(5);
            bool hasDual(BattleCommandResult result) => result.Events.Any(e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.DualAttack);
            Assert.Equal(hasDual(baseResult), hasDual(enhanced));
            if (!hasDual(baseResult)) continue;
            successes++;
            Assert.Equal(1000, baseResult.Snapshot.GetUnit("ally0").GetStatus(BattleStatusKind.AttackMomentum).Strength);
            Assert.Equal(1500, enhanced.Snapshot.GetUnit("ally0").GetStatus(BattleStatusKind.AttackMomentum).Strength);
        }
        Assert.InRange(successes, 1, 63);
    }

    private static BattleMatch RuneMatch(BattleCatalogData data, BattleElement element)
    {
        BattleUnit Unit(string id, BattleSide side, int slot, int speed, BattleElement attribute)
        {
            var skills = data.skills.Where(s => s.heroId == id).OrderBy(s => s.slot).Select(s => s.id);
            var form = new BattleUnitForm("normal", id, skills);
            return BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, attribute, form), new BattleSlot(side, slot),
                60, MonsterRank.Normal, new BattleStats(1000, 30000, 300, speed, 0, 15000));
        }
        return new BattleMatch("b07-rune-events", BattlePreviewFactory.RulesVersion, 17,
            new BattleFormation([Unit("hero", BattleSide.Ally, 1, 1, BattleElement.Dark),
                Unit("ally", BattleSide.Ally, 2, 1, BattleElement.Dark), Unit("enemy", BattleSide.Enemy, 1, 501, element)]),
            new BattleSkillResolver(data, randomDualChanceBp: 0));
    }
}


