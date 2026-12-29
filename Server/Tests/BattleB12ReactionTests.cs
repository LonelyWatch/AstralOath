using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

public sealed class BattleB12ReactionTests
{
    private static BattleCatalogData.EffectRow When(BattleCatalogData.EffectRow effect, string condition)
    {
        effect.condition = condition;
        return effect;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReactiveStrikeCleansesAndUsesOneRandomLivingEnemy(bool attacking)
    {
        var move = S("enemy.s1", 1, attacking ? "all_enemies" : "self", attacking);
        var passive = S("hero.s2", 2, "passive");
        passive.cooldownTurns = 2;
        var strike = S("hero.s4", 4, "one_enemy", true);
        strike.hidden = true;
        strike.soulGain = 10;
        var data = D([move, passive, strike], [
            attacking ? E(move.id, 1, "impact", "damage") : E(move.id, 1, "impact", "readiness", "self", 100),
            E(passive.id, 1, "battle_start", "initial_status", "self", 0, "Stealth", 2),
            E(passive.id, 2, "after_enemy_non_attack_trigger", "trigger_random_skill", "self", 4),
            E(strike.id, 1, "impact", "damage"),
            E(strike.id, 2, "impact", "inherit_skill_ranks", "self", 2),
            E(strike.id, 3, "after_attack", "readiness", "self", 3000)
        ]);
        data.enhancements = [new() { skillId = passive.id, kind = "damage_bp", step = 1, value = 3000 }];
        var seen = new HashSet<string>();
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var m = Start(data, "enemy", enemies: 1, seed: seed);
            Assert.Equal(2, m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Stealth).RemainingTurns);
            Seed(m, "hero", BattleStatusKind.AttackDown, 2, 5000);
            var outcome = Cast(m, move.id, attacking ? "hero" : "enemy");
            var actions = outcome.Events.Where(x => x.Kind == BattleFlowEventKind.Action && x.SkillId == strike.id);
            if (attacking) { Assert.Empty(actions); continue; }
            var action = Assert.Single(actions);
            var damage = Assert.Single(outcome.Events, x => x.Kind == BattleFlowEventKind.Damage && x.SourceId == "hero");
            Assert.Equal(action.TargetId, damage.TargetId);
            seen.Add(damage.TargetId);
            Assert.Equal(EpicSevenCombatMath.Damage(1000, 0, 10000, 10000, 10000, 0, 3000,
                0, damage.HitKind, 15000), damage.Amount);
            Assert.Null(m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackDown));
            Assert.Equal(2, m.Snapshot.GetUnit("hero").GetCooldown(passive.id));
            Assert.Equal(40, m.Snapshot.GetSoul(BattleSide.Ally));
            Assert.DoesNotContain(Cast(m, move.id, "enemy").Events, e => e.SkillId == strike.id);
        }
        if (!attacking) Assert.Equal(2, seen.Count);
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    [InlineData(false, false, true)]
    public void ReviveBanCoversBothSidesAndDoesNotDependOnAuraOwnerSurvivalOrder(
        bool ownSide, bool auraFirst, bool ordinary)
    {
        var sweep = S("enemy.s1", 1, "all_enemies", true);
        var ban = S(ownSide ? "enemy.s2" : auraFirst ? "hero.s2" : "ally0.s2", 2, "passive");
        var data = D([sweep, ban], [E(sweep.id, 1, "impact", "damage"),
            E(ban.id, 1, "passive", ordinary ? "block_enemy_revive" : "block_all_revive", "self")]);
        var m = Start(data, "enemy", allies: 1, heroHealth: 1, allyHealth: 1);
        Seed(m, "hero", BattleStatusKind.ReviveBuff, 3, 3000);
        Seed(m, "ally0", BattleStatusKind.ReviveBuff, 3, 3000);
        var result = Cast(m, sweep.id, "hero");
        Assert.Equal(ordinary ? 2 : 0, result.Events.Count(x => x.Kind == BattleFlowEventKind.UnitRevived));
        var notices = result.Events.Where(IsRevivalBlocked).ToArray();
        Assert.Equal(ordinary ? 0 : 2, notices.Length);
        if (!ordinary)
        {
            var deaths = result.Events.Where(e => e.Kind == BattleFlowEventKind.UnitDefeated).ToArray();
            Assert.Equal(deaths.Select(e => e.TargetId), notices.Select(e => e.TargetId));
            Assert.True(deaths[0].Sequence < notices[0].Sequence && notices[0].Sequence < deaths[1].Sequence);
            Assert.True(deaths[1].Sequence < notices[1].Sequence);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AccuracyBonusCanOvercomeEvasionAndAdditionalDamageRequiresAnActualHit(bool ranked)
    {
        var attack = S("hero.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var data = D([attack, passive], [E(attack.id, 1, "impact", "damage"),
            When(E(attack.id, 2, "after_hit", "attacker_scaled_damage", "targets", 3000), "target_hit_landed"),
            E(passive.id, 1, "passive", "passive_hit_chance", "self", 3500)]);
        if (ranked) data.enhancements = [new() { skillId = passive.id, kind = "passive_stat_bp", step = 1, value = 1500 }];
        int misses = 0;
        for (ulong seed = 1; seed <= 40; seed++)
        {
            var m = Start(data, seed: seed);
            Seed(m, "enemy", BattleStatusKind.EvasionUp, 2, 5000);
            var events = Cast(m, attack.id, "enemy").Events.Where(x => x.Kind == BattleFlowEventKind.Damage).ToArray();
            bool miss = events[0].HitKind == BattleHitKind.Miss;
            if (miss) misses++;
            Assert.Equal(miss ? 1 : 2, events.Length);
        }
        if (ranked) Assert.Equal(0, misses);
        else Assert.InRange(misses, 1, 20);
    }

    [Fact]
    public void EnhancementMustNotLeakToTheFixedChanceThirdEffect()
    {
        var attack = S("hero.s3", 3, "one_enemy", true);
        attack.soulBurnKind = "ignore_resistance";
        attack.soulBurnCost = 20;
        var fixedRow = E(attack.id, 3, "after_hit", "apply_status_fixed_chance", "targets", 0, "Unbuffable", 2);
        fixedRow.chanceBp = 7500;
        var regular = E(attack.id, 2, "after_hit", "apply_status", "targets", 7000, "DefenseDown", 2);
        regular.chanceBp = 5000;
        var data = D([attack], [E(attack.id, 1, "impact", "damage"), regular, fixedRow]);
        data.enhancements = [new() { skillId = attack.id, step = 1, kind = "effect_chance_bp", value = 2500 }];
        int normalCount = 0, fixedCount = 0;
        for (ulong seed = 1; seed <= 64; seed++)
        {
            var m = Start(data, seed: seed, resistance: 30000);
            Cast(m, attack.id, "enemy", true);
            if (m.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.DefenseDown) != null) normalCount++;
            if (m.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Unbuffable) != null) fixedCount++;
        }
        Assert.InRange(normalCount, 30, 62);
        Assert.InRange(fixedCount, 30, 62);
    }

    [Theory]
    [InlineData(false, 2, 0)]
    [InlineData(true, 1, 2100)]
    public void TeamBarrierOnlyOnAreaAndItsCooldownDoesNotThrottlePersonalReduction(bool area, int firstCooldown, int shield)
    {
        var hit = S("enemy.s1", 1, area ? "all_enemies" : "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        passive.cooldownTurns = 1;
        var ult = S("hero.s3", 3, "self");
        ult.cooldownTurns = 3;
        var data = D([hit, passive, ult], [E(hit.id, 1, "impact", "damage"),
            E(passive.id, 1, "on_attacked", "third_cooldown_response", "self", 1),
            E(passive.id, 2, "on_attacked", "team_barrier_on_area", "allies", 1400, "none", 2),
            E(ult.id, 1, "impact", "readiness", "self")]);
        data.enhancements = [new() { skillId = passive.id, step = 1, kind = "barrier_multiplier_bp", value = 5000 }];
        var m = Start(data, allies: 1, enemySpeed: 490, defense: 3000);
        Cast(m, ult.id, "hero");
        var first = Cast(m, hit.id, "hero");
        Assert.DoesNotContain(first.Events, x => x.Kind == BattleFlowEventKind.BarrierAbsorbed);
        Assert.Equal(shield, m.Snapshot.GetUnit("ally0").Barrier);
        Assert.Equal(shield, m.Snapshot.GetUnit("hero").Barrier);
        Assert.Equal(firstCooldown - 1, m.Snapshot.GetUnit("hero").GetCooldown(ult.id));
    }

    [Fact]
    public void PersonalSkillDamageGrowsAfterUseAndDoesNotIncreaseBasicOrAttackStat()
    {
        var basic = S("hero.s1", 1, "one_enemy", true);
        var ult = S("hero.s3", 3, "one_enemy", true);
        var data = D([basic, ult], [E(basic.id, 1, "impact", "damage"), E(ult.id, 1, "impact", "damage"),
            E(ult.id, 2, "after_attack", "stack_skill_damage", "self", 2000, "SkillDamageMomentum", 3)]);
        var m = Start(data, defense: 3000);
        int Damage(string id) => Assert.Single(Cast(m, id, "enemy").Events, e => e.Kind == BattleFlowEventKind.Damage).Amount;
        var d = Damage(ult.id);
        for (int i = 1; i <= 4; i++)
        {
            Assert.Equal(d, Damage(basic.id));
            Assert.InRange(Damage(ult.id), (int)(d * (1 + .2 * Math.Min(i, 3))) - 2,
                (int)(d * (1 + .2 * Math.Min(i, 3))) + 2);
        }
    }

    private static BattleMatch ResourceMatch(BattleCatalogData data, BattleResourceKind kind, int initial, bool incoming,
        int enemies = 1, int defense = 300)
    {
        var form = new BattleUnitForm("normal", "hero", data.skills.Where(s => s.heroId == "hero").Select(s => s.id));
        var resource = new BattleResourceDefinition(kind, kind == BattleResourceKind.Focus ? 5 : 100, openingGain: initial);
        var hero = new HeroDefinition("hero", "hero", BattleElement.Dark, "thief", "leo", form,
            new HeroGrowthPreset("fixture", 5, 50000, 250000, 50000, incoming ? 1000 : 300000), [], resource);
        var units = new List<BattleUnit> { BattleUnit.CreateHero("hero", hero, new BattleSlot(BattleSide.Ally, 1), 60, 6, 0) };
        for (int i = 0; i < enemies; i++)
        {
            string id = i == 0 ? "enemy" : "other";
            var target = new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", id, ["enemy.s1"]));
            units.Add(BattleUnit.CreateMonster(id, target, new BattleSlot(BattleSide.Enemy, 1 + i),
                60, MonsterRank.Normal, new BattleStats(1000, 500000, defense, incoming ? 500 : 1)));
        }
        return new BattleMatch("reaction-12", BattlePreviewFactory.RulesVersion, 19, new BattleFormation(units),
            new BattleSkillResolver(data, randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0));
    }

    [Theory]
    [InlineData(false, 3, false)]
    [InlineData(false, 4, true)]
    [InlineData(true, 3, false)]
    [InlineData(true, 4, true)]
    public void FullFocusAfterAttackOrEvasionTriggersExactlyOneResourcePaidCast(bool incoming, int initial, bool triggers)
    {
        var lead = S("hero.s1", 1, "one_enemy", true);
        lead.resourceGain = 1;
        var passive = S("hero.s2", 2, "passive");
        var follow = S("hero.s4", 4, "one_enemy", true);
        follow.resourceCost = 5;
        follow.hidden = true;
        follow.soulGain = 3;
        var enemy = S("enemy.s1", 1, "one_enemy", true);
        var data = D([lead, passive, follow, enemy], [
            E(lead.id, 1, "impact", "damage"),
            E(passive.id, 1, "passive", "passive_evasion", "self", 10000),
            E(passive.id, 2, "on_attacked", "resource_on_evasion", "self", 1),
            E(passive.id, 3, "on_attacked", "trigger_full_resource", "self", 4),
            E(passive.id, 4, "after_caster_attack", "trigger_full_resource", "self", 4),
            E(follow.id, 1, "impact", "damage"), E(enemy.id, 1, "impact", "damage")
        ]);
        var m = ResourceMatch(data, BattleResourceKind.Focus, initial, incoming);
        var result = Cast(m, incoming ? enemy.id : lead.id, incoming ? "hero" : "enemy");
        Assert.Equal(triggers ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == follow.id));
        Assert.Equal(triggers ? 0 : initial + 1, m.Snapshot.GetUnit("hero").Resource.Amount);
        Assert.Equal(triggers ? 3 : 0, m.Snapshot.GetSoul(BattleSide.Ally));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 40)]
    public void ResourceGainUsesTargetsOriginalBuffAndExcludesIntrinsicEnemyStatuses(bool intrinsicOnly, int bonus)
    {
        var hit = S("hero.s1", 1, "one_enemy", true);
        hit.resourceGain = 20;
        var passive = S("hero.s2", 2, "passive");
        var data = D([hit, passive], [
            E(hit.id, 1, "impact", "damage"),
            When(E(hit.id, 2, "after_attack", "resource_gain", "self", 20), "selected_started_buffed"),
            E(passive.id, 1, "turn_start", "resource_per_enemy_buff", "self", 10),
            E(passive.id, 2, "after_caster_attack", "stack_attack_momentum", "self", 1500, "AttackMomentum", 3)
        ]);
        var m = ResourceMatch(data, BattleResourceKind.FightingSpirit, 0, false, enemies: 2);
        Seed(m, "other", BattleStatusKind.AttackMomentum, 1, 1500);
        if (!intrinsicOnly)
        {
            Seed(m, "enemy", BattleStatusKind.AttackUp, 2, 5000);
            Seed(m, "other", BattleStatusKind.SpeedUp, 2, 3000);
        }
        Cast(m, hit.id, "enemy");
        Assert.Equal(20 + bonus, m.Snapshot.GetUnit("hero").Resource.Amount);
        Assert.Equal(1500, m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackMomentum).Strength);
    }

    [Fact]
    public void FullResourceSnapshotDrivesPenetrationAndConsumptionBeforeTurnStartBuffIncome()
    {
        var ult = S("hero.s3", 3, "all_enemies", true);
        ult.cooldownTurns = 5;
        var passive = S("hero.s2", 2, "passive");
        var data = D([ult, passive], [
            E(ult.id, 1, "impact", "damage"),
            When(E(ult.id, 2, "impact", "defense_penetration", "self", 5000), "resource_full"),
            When(E(ult.id, 3, "after_attack", "resource_spend_all", "self"), "resource_full"),
            E(passive.id, 1, "turn_start", "resource_per_enemy_buff", "self", 10),
            When(E(passive.id, 2, "turn_start", "reset_cooldown", "self", 3), "resource_full")
        ]);
        int Damage(int initial, int remaining)
        {
            var m = ResourceMatch(data, BattleResourceKind.FightingSpirit, initial, false);
            Seed(m, "enemy", BattleStatusKind.AttackUp, 2, 5000);
            var result = Cast(m, ult.id, "enemy");
            Assert.Equal(remaining, m.Snapshot.GetUnit("hero").Resource.Amount);
            if (remaining == 100) Assert.Equal(0, m.Snapshot.GetUnit("hero").GetCooldown(ult.id));
            else Assert.True(m.Snapshot.GetUnit("hero").GetCooldown(ult.id) > 0);
            return Assert.Single(result.Events, x => x.Kind == BattleFlowEventKind.Damage).Amount;
        }
        var standard = Damage(90, 100);
        var enhanced = Damage(100, 10);
        Assert.InRange(enhanced * 3 - standard * 4, -4, 4);
    }
}
