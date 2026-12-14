using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06MechanicsTests;

public sealed class BattleB10ConditionsTests
{
    [Fact]
    public void SpendingHealthWhileLaceratedCausesInjuryOnTheActualSpend()
    {
        var d = D([S("enemy.s1", 1, "self"), S("hero.s1", 1, "self")],
            [E("hero.s1", 1, "impact", "spend_current_health", "self", 1500),
             E("enemy.s1", 1, "impact", "readiness", "self", 0)]);
        Opening(d, "hero", "Laceration", 3, 1500);
        var match = BattleBatch06PrimitivesTests.F(d, awakening: 3);
        var result = Use(match, "hero.s1");
        var spent = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.HealthSpent);
        Assert.Equal(spent.Amount, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.InjuryApplied).Amount);
    }

    [Theory]
    [InlineData("mage", 3, "CriticalResistanceUp")]
    [InlineData("thief", 3, "CriticalResistanceUp")]
    [InlineData("knight", 3, "Barrier")]
    [InlineData("soul_weaver", 3, "Barrier")]
    [InlineData("warrior", 2, null)]
    [InlineData("ranger", 6, "CriticalResistanceUp")]
    public void ProtectionUsesOnlyTheSelectedAlliesClassAfterAwakening(string job, int awakening, string? buff)
    {
        var skill = S("hero.s3", 3, "one_ally");
        var crit = E(skill.id, 1, "impact", "apply_status", "targets", 5000, "CriticalResistanceUp", 3);
        var shield = E(skill.id, 2, "impact", "caster_health_barrier", "targets", 2000, turns: 3);
        crit.condition = "awakened_target_offense";
        shield.condition = "awakened_target_support";
        var d = D([skill], [crit, shield]);
        BattleUnit U(string id, int slot, string role, int speed) => BattleUnit.CreateHero(id,
            new HeroDefinition(id, id, BattleElement.Dark, role, "leo", new BattleUnitForm("normal", id, [skill.id]),
                new HeroGrowthPreset("test", 3, 60000, 900000, 60000, speed * 1000),
                Enumerable.Range(1, 6).Select(i => new HeroAwakeningStep(i, 0, 0))),
            new BattleSlot(BattleSide.Ally, slot), 60, 6, awakening);
        var hero = U("hero", 1, "knight", 501);
        var enemy = BattleUnit.CreateMonster("enemy", new MonsterDefinition("enemy", "enemy", BattleElement.Fire,
            new BattleUnitForm("normal", "enemy", [skill.id])), new BattleSlot(BattleSide.Enemy, 1), 1, MonsterRank.Normal,
            new BattleStats(100, 10000, 100, 1));
        var match = new BattleMatch("protection", 31, 4, new BattleFormation([hero, U("friend", 2, job, 10), enemy]),
            new BattleSkillResolver(d), new BattleFlowRules(openingReadinessMaxBp: 0));
        var result = Use(match, skill.id, "friend");
        var applied = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusApplied).ToArray();
        if (buff == null) { Assert.Empty(applied); return; }
        var ev = Assert.Single(applied);
        Assert.Equal("friend", ev.TargetId);
        Assert.Equal(buff, ev.StatusKind.ToString());
        Assert.Equal(buff == "Barrier" ? hero.Stats.MaxHealth / 5 : 5000, ev.Status.Strength);
    }

    [Theory]
    [InlineData(BattleMode.Pvp, true, 2)]
    [InlineData(BattleMode.Pve, true, 2)]
    [InlineData(BattleMode.Pvp, false, 1)]
    public void FollowUpRequiresTheBuffAndOnlyPvpAttacksInflictInjury(BattleMode mode, bool active, int attacks)
    {
        var skill = S("hero.s1", 1, "one_enemy", true);
        var follow = S("hero.s4", 4, "one_enemy", true);
        var injury = E(skill.id, 2, "after_hit", "injury", value: 1000);
        var trigger = E(skill.id, 3, "after_attack", "trigger_skill", "self", 4);
        var extra = E(follow.id, 2, "after_hit", "injury", value: 1000);
        injury.condition = extra.condition = "pvp_minds_eye";
        trigger.condition = "caster_minds_eye";
        var d = D([skill, follow, S("enemy.s1", 1, "self")],
            [E(skill.id, 1, "impact", "damage"), injury, trigger, E(follow.id, 1, "impact", "damage"), extra,
             E("enemy.s1", 1, "impact", "readiness", "self")]);
        if (active)
        {
            d.skills = d.skills.Append(S("hero.s2", 2, "passive")).ToArray();
            d.effects = d.effects.Append(E("hero.s2", 1, "battle_start", "apply_status", "self", 0, "MindsEye", 2)).ToArray();
        }
        var match = Match(d, rules: new BattleFlowRules(mode: mode), enemyHero: true);
        var result = Use(match, skill.id, "enemy");
        Assert.Equal(attacks, result.Events.Count(e => e.Kind == BattleFlowEventKind.Damage));
        Assert.Equal(active && mode == BattleMode.Pvp ? attacks : 0,
            result.Events.Count(e => e.Kind == BattleFlowEventKind.InjuryApplied));
    }

    [Fact]
    public void ElementalDisadvantageIsNeutralizedOnThisSkillOnly()
    {
        var skill = S("hero.s3", 3, "one_enemy", true);
        var d = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "no_elemental_weakness", "self", 1)]);
        BattleUnit U(string id, BattleSide side, BattleElement element, int speed) =>
            BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, element, new BattleUnitForm("normal", id, [skill.id])),
                new BattleSlot(side, 1), 60, MonsterRank.Normal, new BattleStats(1000, 50000, 0, speed, 0, 15000));
        for (ulong seed = 1; seed <= 24; seed++)
        {
            var match = new BattleMatch("weakness", 31, seed, new BattleFormation([U("hero", BattleSide.Ally, BattleElement.Fire, 501),
                U("enemy", BattleSide.Enemy, BattleElement.Ice, 1)]), new BattleSkillResolver(d));
            Assert.NotEqual(BattleHitKind.Miss, Assert.Single(Use(match, skill.id, "enemy").Events, e => e.Kind == BattleFlowEventKind.Damage).HitKind);
        }
    }

    [Fact]
    public void DispelRemovesDefenseUpButPreservesMindsEye()
    {
        var skill = S("hero.s3", 3, "one_enemy");
        skill.soulBurnCost = 10;
        skill.soulBurnKind = "ignore_resistance";
        var data = D([skill], [E(skill.id, 1, "impact", "dispel_all")]);
        Opening(data, "enemy", "MindsEye", 3);
        Opening(data, "enemy", "DefenseUp", 3, 6000);
        var result = BattleBatch06PrimitivesTests.Act(BattleBatch06PrimitivesTests.F(data), skill.id, "enemy", true);
        var target = result.Snapshot.GetUnit("enemy");
        Assert.NotNull(target.GetStatus(BattleStatusKind.MindsEye));
        Assert.Null(target.GetStatus(BattleStatusKind.DefenseUp));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MarkedShotReducesOnlyTheThirdSkillCooldown(bool marked)
    {
        var first = S("hero.s1", 1, "one_enemy", true);
        var third = S("hero.s3", 3, "self");
        third.cooldownTurns = 5;
        var data = D([first, third, S("enemy.s1", 1, "self")],
            [E(first.id, 1, "impact", "damage"),
             E(first.id, 2, "after_attack", "reduce_third_on_mark", "self", 1, "Targeted"),
             E(third.id, 1, "impact", "readiness", "self"),
             E("enemy.s1", 1, "impact", "readiness", "self")]);
        if (marked) Opening(data, "enemy", "Targeted", 3, 1500);
        var match = BattleBatch06PrimitivesTests.F(data);
        Use(match, third.id);
        int before = match.Snapshot.GetUnit("hero").GetCooldown(third.id);
        var result = Use(match, first.id, "enemy");
        Assert.Equal(before - 1 - (marked ? 1 : 0), result.Snapshot.GetUnit("hero").GetCooldown(third.id));
    }
}
