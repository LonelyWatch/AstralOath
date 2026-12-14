using AstralOath.Shared.Battle;
using Xunit;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;
using static BattleBatch04PrimitivesTests;

public sealed class BattleB11Tests
{
    [Theory]
    [InlineData("c2042", 2, "effect_chance_bp", 2500)]
    [InlineData("c2065", 2, "readiness_bp", 1000)]
    [InlineData("c4023", 1, "effect_chance_bp", 1500)]
    [InlineData("c2009", 2, "passive_stat_bp", 500)]
    [InlineData("c1102", 2, "healing_bp", 5500)]
    [InlineData("c2062", 2, "healing_bp", 5000)]
    [InlineData("c5001", 3, "damage_bp", 3000)]
    [InlineData("c1105", 3, "effect_chance_bp", 2500)]
    [InlineData("c2039", 2, "barrier_multiplier_bp", 3500)]
    [InlineData("c1090", 2, "barrier_multiplier_bp", 5000)]
    public void ThreePublicSlotsAndFifteenRanks(string id, int slot, string kind, int expected)
    {
        var data = BattleBatch02Tests.Catalog();
        var skills = data.skills.Where(row => row.heroId == id).ToArray();
        Assert.Equal([1, 2, 3], skills.Where(s => !s.hidden).Select(s => s.slot).Order().ToArray());
        Assert.Equal(id == "c2039" ? 1 : 0, skills.Count(s => s.hidden));
        var ranks = data.enhancements.Where(e => e.skillId.StartsWith(id + ".")).ToArray();
        Assert.Equal(15, ranks.Length);
        Assert.Equal(expected, ranks.Where(e => e.skillId == $"{id}.s{slot}" && e.kind == kind).Sum(e => e.value));
        Assert.All(skills, skill => Assert.Contains(data.effects, e => e.skillId == skill.id));
    }

    [Theory]
    [InlineData(6999, true)]
    [InlineData(7000, true)]
    [InlineData(7001, false)]
    public void EnemyTurnEndChecksHealthBeforeGrantingBothBuffs(int health, bool shouldGrant)
    {
        var wait = S("enemy.s1", 1, "self");
        var passive = S("hero.s2", 2, "passive");
        var hide = E(passive.id, 1, "enemy_turn_end", "apply_status", "self", 0, "Stealth", 1);
        var drain = E(passive.id, 2, "enemy_turn_end", "apply_status", "self", 3000, "Lifesteal", 1);
        hide.condition = drain.condition = "caster_health_at_most_seventy";
        var m = Match(D([wait, passive], [E(wait.id, 1, "impact", "readiness", "self"), hide, drain]), incoming: true, health: health);
        Use(m, wait.id);
        var unit = m.Snapshot.GetUnit("hero");
        Assert.Equal(shouldGrant, unit.Statuses.Any(s => s.Kind == BattleStatusKind.Lifesteal));
        Assert.Equal(shouldGrant, unit.Statuses.Any(s => s.Kind == BattleStatusKind.Stealth));
    }

    [Theory]
    [InlineData(true, "hero", true)]
    [InlineData(true, "ally0", false)]
    [InlineData(false, "hero", false)]
    public void CleanseNeedsAnAttackedHolderAndAtLeastOneDebuffedTeammate(bool debuffed, string victim, bool fires)
    {
        var passive = S("hero.s2", 2, "passive");
        passive.cooldownTurns = 1;
        var hit = S("enemy.s1", 1, "one_enemy", true);
        var cleanse = E(passive.id, 1, "on_team_debuffed", "cleanse", "allies", 1);
        cleanse.chanceBp = 7500;
        var data = D([hit, passive], [E(hit.id, 1, "impact", "damage"), cleanse,
            E(passive.id, 2, "on_team_debuffed", "apply_status", "self", 2000, "Rage", 1)]);
        data.enhancements = [new() { skillId = passive.id, step = 1, kind = "effect_chance_bp", value = 2500 }];
        var match = Start(data, "enemy", allies: 1);
        if (debuffed)
        {
            Seed(match, "ally0", BattleStatusKind.AttackDown, 2);
            Seed(match, "ally0", BattleStatusKind.DefenseDown, 2);
        }
        var result = Cast(match, hit.id, victim);
        Assert.Equal(fires, result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Rage) != null);
        Assert.Equal(debuffed ? fires ? 1 : 2 : 0, result.Snapshot.GetUnit("ally0").Statuses.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SleepingPrimaryIsCapturedBeforeDamageAndAppliesToTheOtherEnemy(bool primary)
    {
        var hit = S("hero.s2", 2, "one_enemy", true);
        var defense = E(hit.id, 2, "after_attack", "apply_status", "enemies", 7000, "DefenseDown", 2);
        defense.condition = "selected_started_asleep";
        var data = D([hit], [E(hit.id, 1, "impact", "damage"), defense]);
        var match = Start(data, enemies: 1);
        Seed(match, primary ? "enemy" : "other0", BattleStatusKind.Sleep, 2);
        var end = Cast(match, hit.id, "enemy").Snapshot;
        Assert.Null(end.GetUnit("enemy").GetStatus(BattleStatusKind.Sleep));
        Assert.Equal(primary, end.GetUnit("other0").GetStatus(BattleStatusKind.DefenseDown) != null);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, true)]
    public void QueensLifestealRequiresAwakening(int awakening, bool healed)
    {
        var m = BattleBatch02Tests.Encounter("c2009", awakening, actorSetup: unit => unit.ApplyDamage(500));
        int hp = m.Snapshot.GetUnit("hero").CurrentHealth;
        var r = Cast(m, "c2009.s3", "enemy1");
        Assert.Equal(healed, r.Snapshot.GetUnit("hero").CurrentHealth > hp);
        Assert.Contains(r.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "enemy2");
    }

    [Theory]
    [InlineData(false, 750000)]
    [InlineData(true, 1250000)]
    public void RayCleansesBeforeImmunityAndHealsUsingTheRecipientsMaximum(bool burn, int healing)
    {
        var m = BattleBatch02Tests.Encounter("c1090", allySetup: ally => ally.ApplyDamage(3000000));
        Seed(m, "ally", BattleStatusKind.Unbuffable, 2);
        Seed(m, "ally", BattleStatusKind.Unhealable, 2);
        var ally = Cast(m, "c1090.s3", burn: burn).Snapshot.GetUnit("ally");
        Assert.Equal(2000000 + healing, ally.CurrentHealth);
        Assert.NotNull(ally.GetStatus(BattleStatusKind.Immunity));
        Assert.Null(ally.GetStatus(BattleStatusKind.Unbuffable));
    }

    [Fact]
    public void TemporaryDrainUsesEffectiveLossRatherThanOverkill()
    {
        var hit = S("hero.s1", 1, "one_enemy", true);
        var match = Start(D([hit], [E(hit.id, 1, "impact", "damage")]), heroHealth: 5000, enemyHealth: 100, enemies: 1);
        Seed(match, "hero", BattleStatusKind.Lifesteal, 1, 3000);
        Assert.Equal(5030, Cast(match, hit.id, "enemy").Snapshot.GetUnit("hero").CurrentHealth);
    }

    [Theory]
    [InlineData("c4023.s1", "skill_damage_enhancement_bp", 1000)]
    [InlineData("c5001.s1", "skill_damage_enhancement_bp", 1000)]
    [InlineData("c2065.s2", "cleanse", 10)]
    [InlineData("c2039.s3", "dispel_all", 20)]
    [InlineData("c1090.s3", "cleanse", 99)]
    public void FixedSourceOperandsPreserveLimitsAndAdditiveRunes(string skill, string operation, int value)
    {
        var row = Assert.Single(BattleBatch02Tests.Catalog().effects, e => e.skillId == skill && e.operation == operation);
        Assert.Equal(value, row.value);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void QueenBurnRaisesHitChanceBeforeCheckingCriticalAndSplash(bool burn)
    {
        var battle = BattleBatch02Tests.Encounter("c2009");
        Seed(battle, "enemy1", BattleStatusKind.EvasionUp, 2, 10000);
        var events = Cast(battle, "c2009.s3", "enemy1", burn).Events;
        var primary = Assert.Single(events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "enemy1");
        Assert.Equal(burn ? BattleHitKind.Critical : BattleHitKind.Miss, primary.HitKind);
        Assert.Equal(burn, events.Any(e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "enemy2"));
    }

    [Theory]
    [InlineData("c2042", 3)]
    [InlineData("c2065", 3)]
    [InlineData("c4023", 3)]
    [InlineData("c2009", 3)]
    [InlineData("c1102", 1)]
    [InlineData("c2062", 1)]
    [InlineData("c5001", 2)]
    [InlineData("c1105", 3)]
    [InlineData("c2039", 1)]
    [InlineData("c1090", 3)]
    public void PublicActiveSkillsAndTheirBurnBranchUseTheEmbeddedCatalog(string hero, int burnSlot)
    {
        var data = BattleBatch02Tests.Catalog();
        var skills = data.skills.Where(s => s.heroId == hero && !s.hidden && s.target != "passive").ToArray();
        Assert.Equal(burnSlot, Assert.Single(skills, s => s.soulBurnCost > 0).slot);
        foreach (var skill in skills)
        foreach (bool burn in skill.soulBurnCost > 0 ? new[] { false, true } : new[] { false })
        {
            var m = BattlePreviewFactory.Create("b11-catalog", 100, data, allyHeroIds: [hero, hero, hero, hero]);
            var actor = m.Snapshot.CurrentActorId;
            Assert.StartsWith("ally-", actor);
            if (skill.id == "c2039.s1") Seed(m, "enemy-1", BattleStatusKind.AttackUp, 3, 5000);
            if (skill.id == "c2062.s1") Seed(m, actor, BattleStatusKind.Immortality, 2);
            var result = Cast(m, skill.id, skill.target == "one_enemy" ? "enemy-1" : null, burn);
            Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SkillId == skill.id && e.SourceId == actor);
            if (skill.id == "c2039.s1" && burn) Assert.Contains(result.Events, e => e.SkillId == "c2039.s4");
            if (skill.id == "c2062.s1") Assert.Contains(result.Events, e => e.SourceId != actor && e.SkillId == skill.id);
            if (skill.id == "c5001.s2") Assert.Contains(result.Events, e => e.SkillId == "c5001.s1");
            if (skill.id == "c1102.s1") Assert.Equal(burn ? 4 : 1, result.Snapshot.Units.Count(u => u.GetStatus(BattleStatusKind.Barrier) != null));
            if (skill.id == "c1102.s3") Assert.Equal(4, result.Snapshot.Units.Count(u => u.GetStatus(BattleStatusKind.ReviveBuff) != null));
            if (skill.id == "c2062.s3") Assert.Equal(3, result.Snapshot.Units.Count(u => u.GetStatus(BattleStatusKind.SpeedUp) != null));
        }
    }
}
