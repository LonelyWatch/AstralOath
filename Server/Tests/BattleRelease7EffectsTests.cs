using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;

public sealed class BattleRelease7EffectsTests
{
    [Fact]
    public void TargetSpeedOnlyChangesDamageAfterTheSlotAwakens()
    {
        var attack = S("hero.s3", 3, "one_enemy", true);
        attack.casterSpeedDamagePpm = 1000;
        var scale = E(attack.id, 2, "impact", "target_speed_damage_ppm", "self", 3000);
        scale.condition = "caster_skill_awakened";
        var data = D([attack], [E(attack.id, 1, "impact", "damage"), scale,
            E(attack.id, 3, "impact", "normal_hit_only", "self", 1)]);
        int Damage(int awake, int targetSpeed) => Assert.Single(
            Act(F(data, awakening: awake, enemySpeed: targetSpeed, defense: 300), attack.id, "enemy").Events,
            e => e.Kind == BattleFlowEventKind.Damage).Amount;
        Assert.Equal(Damage(2, 20), Damage(2, 100));
        Assert.True(Damage(3, 100) > Damage(3, 20));
    }

    [Fact]
    public void TurnStartHealsTwoDistinctLowestRatiosIncludingCasterIfItQualifies()
    {
        var passive = S("hero.s2", 2, "passive");
        passive.casterHealthHealBp = 1200;
        var data = D([passive], [E(passive.id, 1, "turn_start", "heal", "lowest_two_health_allies")]);
        var match = Create(data, BattleMode.Pve, false,
            [("hero", 10000, 2500, 501), ("lowest", 15000, 3000, 1), ("tie", 20000, 5000, 1)]);
        var healed = match.OpeningEvents.Where(e => e.Kind == BattleFlowEventKind.Healing).ToArray();
        Assert.Equal(new[] { "lowest", "hero" }, healed.Select(e => e.TargetId));
        Assert.All(healed, e => Assert.Equal(1200, e.Amount));
        Assert.Equal(3700, match.Snapshot.GetUnit("hero").CurrentHealth);
        Assert.Equal(4200, match.Snapshot.GetUnit("lowest").CurrentHealth);
        Assert.Equal(5000, match.Snapshot.GetUnit("tie").CurrentHealth);
    }

    [Theory]
    [InlineData(true, true, 100)]
    [InlineData(true, false, 200)]
    [InlineData(false, true, 200)]
    public void AdditionalDamageProtectionRequiresPvpAndHeroAndSurvivesEarlyProviderDeath(
        bool pvp, bool sourceHero, int expected)
    {
        var incoming = S("enemy.s1", 1, "all_enemies", true);
        var maid = S("hero.s2", 2, "passive");
        var weaker = S("guard.s2", 2, "passive");
        var strong = E(maid.id, 1, "damage_guard", "additional_damage_reduction", "allies", 5000);
        var weak = E(weaker.id, 1, "damage_guard", "additional_damage_reduction", "allies", 2500);
        strong.condition = weak.condition = "battle_pvp";
        var data = D([incoming, maid, weaker], [E(incoming.id, 1, "impact", "damage"),
            E(incoming.id, 2, "after_attack", "fixed_damage", value: 200), strong, weak]);
        var match = Create(data, pvp ? BattleMode.Pvp : BattleMode.Pve, sourceHero,
            [("hero", 10000, 10, 1), ("guard", 10000, 10000, 1)]);
        var first = Act(match, incoming.id);
        var damage = first.Events.Where(e => e.SourceId == "enemy" &&
            e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard").ToArray();
        Assert.Equal(2, damage.Length);
        Assert.InRange(damage[0].Amount, 500, 3500);
        Assert.Equal(expected, damage[1].Amount);
        Assert.True(first.Events.First(e => e.Kind == BattleFlowEventKind.UnitDefeated).Sequence < damage[1].Sequence);
        Assert.Equal("enemy", match.Snapshot.CurrentActorId);
        var next = Act(match, incoming.id);
        Assert.Equal(pvp && sourceHero ? 150 : 200,
            next.Events.Last(e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard").Amount);
    }

    [Fact]
    public void CastLocalEffectivenessChangesTheEligibleDebuffThreshold()
    {
        var shifted = false;
        for (ulong seed = 1; seed <= 32; seed++)
        {
            bool Run(int bonus)
            {
                var attack = S("enemy.s1", 1, "one_enemy", true);
                var data = D([attack], [E(attack.id, 1, "impact", "damage"),
                    E(attack.id, 2, "impact", "effectiveness_bonus", "self", bonus),
                    E(attack.id, 3, "after_hit", "apply_status", "targets", status: "Stun", turns: 1)]);
                var match = Create(data, BattleMode.Pve, false, [("hero", 10000, 10000, 1)],
                    enemySpeed: 501, resistance: 10000, seed: seed);
                return Act(match, attack.id, "hero").Events.Any(e => e.Kind == BattleFlowEventKind.StatusApplied &&
                    e.StatusKind == BattleStatusKind.Stun);
            }
            bool plain = Run(0);
            bool raised = Run(5000);
            Assert.False(plain);
            shifted |= raised;
        }
        Assert.True(shifted);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASelectedStunnedTargetPushesOtherAlliesWithoutRequiringASecondStun(bool stunned)
    {
        var attack = S("hero.s1", 1, "one_enemy", true);
        var data = D([attack], [E(attack.id, 1, "impact", "damage"),
            E(attack.id, 2, "after_attack", "readiness_fixed", "self", 1500),
            E(attack.id, 3, "after_attack", "readiness_if_selected_status", "other_allies", 1500, "Stun")]);
        if (stunned) BattleBatch06MechanicsTests.Opening(data, "enemy", "Stun", 2);
        var result = Act(F(data, allies: 1), attack.id, "enemy");
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "hero");
        Assert.Equal(stunned ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "ally0"));
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(3, false)]
    public void SharedTriggerShortensImmunityBeforeTryingUnhealable(int immunity, bool expected)
    {
        var attack = S("hero.s2", 2, "one_enemy", true);
        attack.soulBurnKind = "ignore_resistance";
        attack.soulBurnCost = 20;
        var data = D([attack], [E(attack.id, 1, "impact", "damage"),
            E(attack.id, 2, "after_hit", "shorten_then_apply", "targets", 2, "Unhealable", 2)]);
        BattleBatch06MechanicsTests.Opening(data, "enemy", "Immunity", immunity);
        var result = Act(F(data), attack.id, "enemy", burn: true);
        var enemy = result.Snapshot.GetUnit("enemy");
        Assert.Equal(immunity == 1 ? null : (int?)1, enemy.GetStatus(BattleStatusKind.Immunity)?.RemainingTurns);
        Assert.Equal(expected ? 2 : (int?)null, enemy.GetStatus(BattleStatusKind.Unhealable)?.RemainingTurns);
    }

    [Fact]
    public void SharedProcUsesOneOpeningChanceAndThenIndependentResistanceForBothEffects()
    {
        var attack = S("hero.s2", 2, "one_enemy", true);
        attack.soulBurnKind = "ignore_resistance";
        attack.soulBurnCost = 20;
        var chain = E(attack.id, 2, "after_hit", "shorten_then_apply", "targets", 2, "Unhealable", 2);
        chain.chanceBp = 6000;
        var data = D([attack], [E(attack.id, 1, "impact", "damage"), chain]);
        BattleBatch06MechanicsTests.Opening(data, "enemy", "AttackUp", 3, 5000);
        var burnedSuccesses = new HashSet<bool>();
        var separate = new HashSet<(bool Shortened, bool Unhealable)>();
        for (ulong seed = 1; seed <= 64; seed++)
        {
            (bool Shortened, bool Unhealable) Run(bool burn)
            {
                var enemy = Act(F(data, seed: seed), attack.id, "enemy", burn: burn).Snapshot.GetUnit("enemy");
                return (enemy.GetStatus(BattleStatusKind.AttackUp)?.RemainingTurns == 1,
                    enemy.GetStatus(BattleStatusKind.Unhealable) != null);
            }
            var burned = Run(true);
            Assert.Equal(burned.Shortened, burned.Unhealable);
            burnedSuccesses.Add(burned.Shortened);
            separate.Add(Run(false));
        }
        Assert.Equal(2, burnedSuccesses.Count);
        Assert.Contains((true, false), separate);
        Assert.Contains((false, true), separate);
    }

    [Fact]
    public void LovelyIgnoresUnbuffableAndOrdinaryExtensionAndDoesNotAddBuffContribution()
    {
        var skill = S("hero.s3", 3, "self");
        var data = D([skill],
        [
            E(skill.id, 1, "impact", "apply_status", "self", status: "Immunity", turns: 3),
            E(skill.id, 2, "impact", "apply_status", "self", status: "Lovely", turns: 3),
            E(skill.id, 3, "after_attack", "extend_buffs", "self", 1),
            E(skill.id, 4, "after_attack", "grant_extra_turn", "self")
        ]);
        BattleBatch06MechanicsTests.Opening(data, "hero", "Unbuffable", 2);
        var result = Act(F(data), skill.id);
        var hero = result.Snapshot.GetUnit("hero");
        var lovely = Assert.Single(hero.Statuses, status => status.Kind.ToString() == "Lovely");
        Assert.Equal(3, lovely.RemainingTurns);
        Assert.Null(hero.GetStatus(BattleStatusKind.Immunity));
        Assert.Equal(0, hero.Contribution.Buffs);
        Assert.Equal("hero", result.Snapshot.CurrentActorId);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.StatusDurationChanged && e.StatusKind.ToString() == "Lovely");
    }

    [Fact]
    public void OrdinaryDispelRemovesAttackUpButKeepsLovely()
    {
        var dispel = S("enemy.s1", 1, "one_enemy");
        var data = D([dispel], [
            E(dispel.id, 1, "impact", "ignore_resistance", "self", 1),
            E(dispel.id, 2, "impact", "dispel_all")]);
        BattleBatch06MechanicsTests.Opening(data, "hero", "Lovely", 3);
        BattleBatch06MechanicsTests.Opening(data, "hero", "AttackUp", 3, 5000);
        var result = Act(F(data, first: "enemy"), dispel.id, "hero");
        var hero = result.Snapshot.GetUnit("hero");
        Assert.Equal(3, Assert.Single(hero.Statuses, status => status.Kind.ToString() == "Lovely").RemainingTurns);
        Assert.Null(hero.GetStatus(BattleStatusKind.AttackUp));
        Assert.Equal(1, hero.Contribution.Buffs);
    }

    [Fact]
    public void LovelyForcesTheHighestAttackEligibleAllyWithoutAnExtraRandomPartner()
    {
        var basic = S("hero.s1", 1, "one_enemy", true);
        var stronger = S("higher.s1", 1, "one_enemy", true);
        var weaker = S("lower.s1", 1, "one_enemy", true);
        var force = E(basic.id, 2, "after_attack", "force_dual_exclusive", "self");
        force.condition = "caster_lovely";
        var data = D([basic, stronger, weaker], [
            E(basic.id, 1, "impact", "damage"), force,
            E(stronger.id, 1, "impact", "damage"), E(weaker.id, 1, "impact", "damage")
        ]);
        BattleBatch06MechanicsTests.Opening(data, "hero", "Lovely", 3);
        BattleBatch06MechanicsTests.Opening(data, "higher", "AttackUp", 3, 5000);
        var match = Create(data, BattleMode.Pve, false,
            [("hero", 10000, 10000, 501), ("lower", 10000, 10000, 1), ("higher", 10000, 10000, 1)],
            enemySpeed: 1, randomDualChanceBp: 10000);
        var result = Act(match, basic.id, "enemy");
        var helper = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action &&
            e.Origin == BattleActionOrigin.DualAttack);
        Assert.Equal("higher", helper.SourceId);
    }

    [Fact]
    public void LovelyEffectChanceReadsCasterStatusNotRecipientStatus()
    {
        var attack = S("hero.s2", 2, "one_enemy", true);
        attack.soulBurnKind = "ignore_resistance";
        attack.soulBurnCost = 20;
        var debuff = E(attack.id, 2, "after_hit", "apply_status", "targets", status: "Unhealable", turns: 2);
        debuff.chanceBp = 6000;
        debuff.chanceBonusStatus = "Lovely";
        debuff.chanceBonusBp = 2000;
        int boosted = 0;
        for (ulong seed = 1; seed <= 32; seed++)
        {
            bool Cast(string? lovelyHolder)
            {
                var data = D([attack], [E(attack.id, 1, "impact", "damage"), debuff]);
                if (lovelyHolder != null) BattleBatch06MechanicsTests.Opening(data, lovelyHolder, "Lovely", 3);
                return Act(F(data, seed: seed), attack.id, "enemy", burn: true).Snapshot
                    .GetUnit("enemy").GetStatus(BattleStatusKind.Unhealable) != null;
            }
            var plain = Cast(null);
            var other = Cast("enemy");
            var own = Cast("hero");
            Assert.Equal(plain, other);
            Assert.False(plain && !own);
            if (own && !plain) boosted++;
        }
        Assert.True(boosted > 0);
    }

    private static BattleMatch Create(BattleCatalogData data, BattleMode mode, bool sourceHero,
        (string id, int maximum, int health, int speed)[] allies, int enemySpeed = 501, int resistance = 0, ulong seed = 17, int randomDualChanceBp = 0)
    {
        BattleUnit CreateUnit(string id, BattleSide side, int slot, int maximum, int health, int speed)
        {
            var form = new BattleUnitForm("normal", id, data.skills.Where(s => s.heroId == id).Select(s => s.id));
            var position = new BattleSlot(side, slot);
            if (sourceHero && id == "enemy")
                return BattleUnit.CreateHero(id, new HeroDefinition(id, id, BattleElement.Dark, "knight", "aries", form,
                    new HeroGrowthPreset("b07-attacker", 3, 60000, 900000, 60000, 501000),
                    Enumerable.Range(1, 6).Select(i => new HeroAwakeningStep(i, 0, 0))), position, 60, 6, 0);
            var unit = BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, BattleElement.Dark, form), position,
                60, MonsterRank.Normal, new BattleStats(1000, maximum, 300, speed, 0, 15000, 0, id == "hero" ? resistance : 0));
            unit.ApplyDamage(maximum - health);
            return unit;
        }
        var units = allies.Select((ally, i) => CreateUnit(ally.id, BattleSide.Ally, i + 1, ally.maximum, ally.health,
            ally.speed)).Append(CreateUnit("enemy", BattleSide.Enemy, 1, 10000, 10000, enemySpeed));
        return new BattleMatch("b07-effects", BattlePreviewFactory.RulesVersion, seed, new BattleFormation(units),
            new BattleSkillResolver(data, randomDualChanceBp: randomDualChanceBp), new BattleFlowRules(mode: mode));
    }
}

