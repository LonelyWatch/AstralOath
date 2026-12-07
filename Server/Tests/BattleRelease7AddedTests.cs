using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;

public sealed class BattleRelease7AddedTests
{
    [Fact]
    public void EachDistinctCriticalTargetCreatesItsOwnSeededRandomFollowup()
    {
        var attack = S("hero.s2", 2, "all_enemies", true);
        attack.alwaysCritical = true;
        var followup = S("hero.s4", 4, "one_enemy", true);
        var data = D([attack, followup], [
            E(attack.id, 1, "impact", "damage"),
            E(attack.id, 2, "after_attack", "trigger_random_for_each_critical", "self", 4),
            E(followup.id, 1, "impact", "damage")]);
        var targets = new HashSet<string>();
        for (ulong seed=1; seed<=12; seed++)
        {
            var result = Act(F(data, seed:seed, otherEnemies:2), attack.id);
            var extra = result.Events.Where(e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.ExtraAttack).ToArray();
            Assert.Equal(3, extra.Length);
            Assert.All(extra, e => Assert.Equal(followup.id, e.SkillId));
            var damage = result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).ToArray();
            Assert.Equal(6, damage.Length);
            foreach (var hit in damage.TakeLast(3)) targets.Add(hit.TargetId);
        }
        Assert.Equal(3, targets.Count);
    }

    [Theory]
    [InlineData(BattleElement.Fire, true, 2058)]
    [InlineData(BattleElement.Fire, false, 1871)]
    [InlineData(BattleElement.Ice, true, 1871)]
    public void FireAttackAuraRequiresALivingProviderAndAFireRecipient(BattleElement element, bool providerLives, int expected)
    {
        var attack = S("hero.s1", 1, "one_enemy", true);
        var aura = S("ally.s1", 1, "self");
        var data = D([attack, aura], [E(attack.id, 1, "impact", "damage"),
            E(attack.id, 2, "impact", "normal_hit_only", "self", 1),
            E(aura.id, 1, "passive", "fire_allied_attack_aura", "allies", 1000)]);
        var formation = new BattleFormation([
            Unit("hero", BattleSide.Ally, 1, element, 10000, 10000, 501, [attack.id]),
            Unit("ally", BattleSide.Ally, 2, BattleElement.Fire, 10000, providerLives ? 10000 : 0, 1, [aura.id]),
            Unit("enemy", BattleSide.Enemy, 1, BattleElement.Dark, 50000, 50000, 1, [])]);
        var match = new BattleMatch("b07-fire-aura", BattlePreviewFactory.RulesVersion, 17, formation,
            new BattleSkillResolver(data, randomDualChanceBp:0));
        var result = Act(match, attack.id, "enemy");
        Assert.Equal(expected, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
    }

    [Fact]
    public void DamageHealingTargetsTheSingleLowestRatioAfterAnAttack()
    {
        var attack = S("hero.s1", 1, "one_enemy", true);
        var data = D([attack], [E(attack.id, 1, "impact", "damage"),
            E(attack.id, 2, "after_attack", "lowest_health_ally_lifesteal", "lowest_health_ally", 5000)]);
        var formation = new BattleFormation([
            Unit("hero", BattleSide.Ally, 1, BattleElement.Dark, 10000, 3000, 501, [attack.id]),
            Unit("ally", BattleSide.Ally, 2, BattleElement.Dark, 100000, 20000, 1, []),
            Unit("enemy", BattleSide.Enemy, 1, BattleElement.Dark, 50000, 50000, 1, [])]);
        var match = new BattleMatch("b07-damage-heal", BattlePreviewFactory.RulesVersion, 17, formation,
            new BattleSkillResolver(data, randomDualChanceBp: 0));
        var result = Act(match, attack.id, "enemy");
        var heal = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing);
        Assert.Equal("ally", heal.TargetId);
        var damage = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount;
        Assert.Equal((damage + 1) / 2, heal.Amount);
    }

    [Theory]
    [InlineData(4800,8400)]
    [InlineData(5000,6800)]
    public void HazelChecksBothNormalHealingChannelsAgainstTheSamePreCastHealth(int initial, int expected)
    {
        var skill = S("hero.s2", 2, "one_ally");
        var extraTarget = E(skill.id, 1, "impact", "heal_target_health", value:1500);
        var extraCaster = E(skill.id, 2, "impact", "heal_caster_attack", value:3000);
        extraTarget.condition = extraCaster.condition = "recipient_started_below_half";
        var data = D([skill], [extraTarget, extraCaster,
            E(skill.id, 3, "impact", "heal_caster_attack", value:3000),
            E(skill.id, 4, "impact", "heal_target_health", value:1500)]);
        var shape = new BattleFormation([
            Unit("hero",BattleSide.Ally,1,BattleElement.Fire,10000,10000,501,[skill.id]),
            Unit("ally",BattleSide.Ally,2,BattleElement.Fire,10000,initial,1,[]),
            Unit("enemy",BattleSide.Enemy,1,BattleElement.Dark,50000,50000,1,[])]);
        var match = new BattleMatch("b07-hazel-health",BattlePreviewFactory.RulesVersion,17,shape,
            new BattleSkillResolver(data,randomDualChanceBp:0));
        var result = Act(match,skill.id,"ally");
        Assert.Equal(expected,result.Snapshot.GetUnit("ally").CurrentHealth);
    }

    [Theory]
    [InlineData(BattleElement.Fire, 5000, true)]
    [InlineData(BattleElement.Fire, 0, true)]
    [InlineData(BattleElement.Ice, 5000, false)]
    public void HazelUsesTheActualAlliedFireTeamForTheIndependentRuneHeal(
        BattleElement thirdElement, int thirdHealth, bool expected)
    {
        var skill = S("hero.s2", 2, "one_ally");
        var rune = E(skill.id, 1, "after_attack", "heal_target_health_fixed", "allies", 1000);
        rune.condition = "team_all_fire";
        var data = D([skill], [rune]);
        var formation = new BattleFormation([
            Unit("hero", BattleSide.Ally, 1, BattleElement.Fire, 10000, 5000, 501, [skill.id]),
            Unit("ally", BattleSide.Ally, 2, BattleElement.Fire, 20000, 5000, 1, []),
            Unit("third", BattleSide.Ally, 3, thirdElement, 10000, thirdHealth, 1, []),
            Unit("enemy", BattleSide.Enemy, 1, BattleElement.Dark, 50000, 50000, 1, [])]);
        var match = new BattleMatch("b07-hazel-fire-team", BattlePreviewFactory.RulesVersion, 17, formation,
            new BattleSkillResolver(data, randomDualChanceBp: 0));
        var result = Act(match, skill.id, "ally");
        var healing = result.Events.Where(e => e.Kind == BattleFlowEventKind.Healing)
            .ToDictionary(e => e.TargetId, e => e.Amount);
        if (!expected)
        {
            Assert.Empty(healing);
            return;
        }
        Assert.Equal(1000, healing["hero"]);
        Assert.Equal(2000, healing["ally"]);
        Assert.Equal(thirdHealth > 0, healing.ContainsKey("third"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DingoHealsBothCasterAndSelectedAllyButBurnExtendsOnlyCasterBuffs(bool burn)
    {
        var skill = S("hero.s3", 3, "one_ally");
        skill.soulBurnKind = "extra_turn";
        skill.soulBurnCost = 20;
        var normalCaster = E(skill.id, 2, "impact", "apply_status", "self", status: "Invincible", turns: 1);
        normalCaster.condition = "no_soul_burn";
        var burnCaster = E(skill.id, 3, "impact", "apply_status", "self", status: "Invincible", turns: 2);
        burnCaster.condition = "soul_burn";
        var selected = E(skill.id, 4, "impact", "apply_status", status: "Invincible", turns: 1);
        selected.condition = "recipient_not_caster";
        var data = D([skill], [
            E(skill.id, 1, "impact", "heal_caster_attack", "caster_and_targets", 20000),
            normalCaster, burnCaster, selected]);
        var formation = new BattleFormation([
            Unit("hero", BattleSide.Ally, 1, BattleElement.Light, 10000, 5000, 501, [skill.id]),
            Unit("ally", BattleSide.Ally, 2, BattleElement.Fire, 10000, 5000, 1, []),
            Unit("enemy", BattleSide.Enemy, 1, BattleElement.Dark, 50000, 50000, 1, [])]);
        var match = new BattleMatch("b07-dingo-pair", BattlePreviewFactory.RulesVersion, 17, formation,
            new BattleSkillResolver(data, randomDualChanceBp: 0),
            new BattleFlowRules(initialAllySoul: 20, openingReadinessMaxBp: 0));
        var result = Act(match, skill.id, "ally", burn);
        var healTargets = result.Events.Where(e => e.Kind == BattleFlowEventKind.Healing)
            .OrderBy(e => e.TargetId).Select(e => (e.TargetId, e.Amount));
        Assert.Equal(new[] { ("ally", 2000), ("hero", 2000) }, healTargets);
        Assert.Equal(burn ? 2 : 1, result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Invincible)?.RemainingTurns);
        Assert.Equal(1, result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.Invincible)?.RemainingTurns);
        Assert.Equal(burn, result.Events.Any(e => e.Kind == BattleFlowEventKind.ExtraTurnGranted));
    }

    [Theory]
    [InlineData(0,1200)]
    [InlineData(1,1260)]
    [InlineData(7,1800)]
    public void MaidHealAddsOriginalRankIncrementInMaxHealthPoints(int rank,int expected)
    {
        var heal = S("hero.s2",2,"passive");
        heal.casterHealthHealBp=1200;
        var data = D([heal],[E(heal.id,1,"turn_start","heal","lowest_two_health_allies")]);
        data.enhancements = new[]{60,60,60,60,120,120,120}.Select((value,step) => new BattleCatalogData.EnhancementRow {
            skillId=heal.id,kind="passive_stat_bp",step=step+1,value=value}).ToArray();
        var match = F(data,heroHealth:5000,rank:rank);
        var actual = Assert.Single(match.OpeningEvents,e=>e.Kind==BattleFlowEventKind.Healing).Amount;
        Assert.Equal(expected,actual);
    }

    private static BattleUnit Unit(string id, BattleSide side, int slot, BattleElement element, int maximum, int health,
        int speed, string[] skills)
    {
        var form = new BattleUnitForm("normal", id, skills);
        var unit = BattleUnit.CreateMonster(id, new MonsterDefinition(id,id,element,form), new BattleSlot(side,slot),
            60, MonsterRank.Normal, new BattleStats(1000,maximum,0,speed,0,15000));
        unit.ApplyDamage(maximum - health);
        return unit;
    }
}
