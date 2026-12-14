using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

public sealed class BattleB13ReactionTests
{
    private static BattleCatalogData.EffectRow When(BattleCatalogData.EffectRow effect, string condition)
    {
        effect.condition = condition;
        return effect;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewlyEarnedTorrentSurvivesItsKillingBlowAndIsSpentOnNextAttack(bool basic)
    {
        var normal = S("hero.s1", 1, "one_enemy", true);
        var finisher = S("hero.s2", 2, "one_enemy", true);
        var alternative = S("hero.s3", 3, "one_enemy", true);
        var data = D([normal, finisher, alternative], [
            E(normal.id, 1, "impact", "damage"),
            E(finisher.id, 1, "impact", "damage"),
            E(finisher.id, 2, "impact", "extinction", "self", 1),
            When(E(finisher.id, 3, "after_attack", "apply_status", "self", 7000, "Torrent", 1), "defeated_target"),
            E(alternative.id, 1, "impact", "damage")
        ]);
        var m = Start(data, enemies: 1, enemyHealth: 1);
        var kind = BattleStatusKind.Torrent;
        Seed(m, "enemy", BattleStatusKind.ReviveBuff, 2, 3000);
        Cast(m, finisher.id, "enemy");
        Assert.True(m.Snapshot.GetUnit("enemy").IsExtinct);
        Assert.Equal(7000, m.Snapshot.GetUnit("hero").GetStatus(kind)?.Strength);
        var result = Cast(m, basic ? normal.id : alternative.id, "other0");
        var hits = result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).ToArray();
        Assert.Equal(basic ? 2 : 1, hits.Length);
        if (basic)
        {
            Assert.Equal(BattleHitKind.None, hits[1].HitKind);
            Assert.Equal((int)Math.Round(hits[0].Amount * 0.7m, MidpointRounding.AwayFromZero), hits[1].Amount);
        }
        Assert.Null(m.Snapshot.GetUnit("hero").GetStatus(kind));
    }

    [Fact]
    public void AccuracyBuffOffsetsEvasion()
    {
        var basic = S("hero.s1", 1, "one_enemy", true);
        var data = D([basic], [E(basic.id, 1, "impact", "damage")]);
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var m = Start(data, seed: seed);
            Seed(m, "enemy", BattleStatusKind.EvasionUp, 2, 5000);
            Seed(m, "hero", BattleStatusKind.HitChanceUp, 2, 5000);
            var hit = Assert.Single(Cast(m, basic.id, "enemy").Events, x => x.Kind == BattleFlowEventKind.Damage);
            Assert.NotEqual(BattleHitKind.Miss, hit.HitKind);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void CoverShieldUsesCasterHealthAndCannotFallBackToCaster(int allies)
    {
        var basic = S("hero.s1", 1, "one_enemy", true);
        var data = D([basic], [E(basic.id, 1, "impact", "damage"),
            E(basic.id, 2, "after_attack", "barrier_lowest_other_by_caster", "self", 800, "Barrier", 2)]);
        var m = Start(data, allies: allies, heroHealth: 100, allyHealth: 12000, allyMaxHealth: 15000);
        Cast(m, basic.id, "enemy");
        Assert.Null(m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Barrier));
        if (allies == 0) return;
        var shielded = Assert.Single(m.Snapshot.Units, x => x.GetStatus(BattleStatusKind.Barrier) != null);
        Assert.Equal(800, shielded.GetStatus(BattleStatusKind.Barrier).Strength);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void TurnEndReadinessAndCleanseChooseIndependently(int allies)
    {
        var basic = S("hero.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var data = D([basic, passive], [E(basic.id, 1, "impact", "damage"),
            E(passive.id, 1, "turn_end", "readiness", "highest_attack_other_ally", 1500),
            E(passive.id, 2, "turn_end", "cleanse_debuffed_ally_group", "allies", 1)]);
        data.enhancements = [new() { skillId = passive.id, kind = "readiness_bp", step = 1, value = 500 }];
        var m = Start(data, allies: allies);
        Seed(m, "hero", BattleStatusKind.AttackDown, 3, 5000);
        Seed(m, "hero", BattleStatusKind.DefenseDown, 3, 7000);
        var before = allies == 0 ? 0 : m.Snapshot.GetUnit("ally0").ReadinessBp;
        var result = Cast(m, basic.id, "enemy");
        Assert.Single(m.Snapshot.GetUnit("hero").Statuses);
        if (allies == 0) return;
        var boost = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero");
        Assert.Equal("ally0", boost.TargetId);
        Assert.Equal(before + 2000, boost.Amount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DarkCriticalGuardAndTeamEffectsRequireTheHolderToBeHit(bool wind)
    {
        var attack = S("enemy.s1", 1, "one_enemy", true);
        var passive = S("hero.s1", 1, "one_enemy", true);
        var data = D([attack, passive], [E(attack.id, 1, "impact", "damage"),
            E(passive.id, 1, "impact", "damage"),
            E(passive.id, 2, "damage_guard", "dark_critical_reduction", "self", 3000),
            E(passive.id, 3, "on_attacked", "team_heal_after_dark", "allies", 200),
            E(passive.id, 4, "on_attacked", "team_defense_after_dark", "allies", 6000, "DefenseUp", 1)]);
        var m = Start(data, "enemy", allies: 1, allyHealth: 7500, wind: wind);
        var first = Cast(m, attack.id, "ally0");
        Assert.DoesNotContain(first.Events, e => e.Kind == BattleFlowEventKind.Healing);
        int reference = Assert.Single(first.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount;
        var second = Cast(m, attack.id, "hero");
        int amount = Assert.Single(second.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount;
        Assert.InRange(amount - (wind ? reference : reference * 7 / 10), -1, 1);
        Assert.Equal(wind ? 0 : 400, second.Events.Where(e => e.Kind == BattleFlowEventKind.Healing).Sum(e => e.Amount));
        Assert.Equal(wind ? 0 : 2, m.Snapshot.Units.Count(u => u.GetStatus(BattleStatusKind.DefenseUp) != null));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(10000, 1)]
    public void SameTargetFollowUpDoesNotRetargetWhenPrimaryDied(int health, int expected)
    {
        var basic = S("hero.s1", 1, "one_enemy", true);
        var extra = S("hero.s4", 4, "one_enemy", true);
        extra.hidden = true;
        var data = D([basic, extra], [E(basic.id, 1, "impact", "damage"),
            E(basic.id, 2, "after_attack", "trigger_same_target", "self", 4),
            E(extra.id, 1, "impact", "damage"), E(extra.id, 2, "impact", "inherit_skill_ranks", "self", 1)]);
        data.enhancements = [new() { skillId = basic.id, kind = "damage_bp", step = 1, value = 3000 }];
        var m = Start(data, enemies: 1, enemyHealth: health);
        var result = Cast(m, basic.id, "enemy");
        Assert.Equal(expected, result.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == extra.id));
        var hits = result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).ToArray();
        Assert.Equal(expected + 1, hits.Length);
        Assert.All(hits, e => Assert.Equal("enemy", e.TargetId));
        if (expected > 0) Assert.Equal(hits[0].Amount, hits[1].Amount);
    }

    [Theory]
    [InlineData(500, 5000)]
    [InlineData(400, 7500)]
    [InlineData(200, 10000)]
    public void OnlySpeedAdvantageImprovesPenetrationUpToFull(int enemySpeed, int penetration)
    {
        var ult = S("hero.s3", 3, "one_enemy", true);
        ult.defensePenetrationBp = 5000;
        var data = D([ult], [E(ult.id, 1, "impact", "damage"),
            E(ult.id, 2, "impact", "speed_advantage_penetration", "self", 25)]);
        var m = Start(data, defense: 1200, enemySpeed: enemySpeed);
        var damage = Assert.Single(Cast(m, ult.id, "enemy").Events, e => e.Kind == BattleFlowEventKind.Damage);
        Assert.Equal(EpicSevenCombatMath.Damage(1000, 1200 * (10000 - penetration) / 10000, 10000,
            10000, 10000, 0, 0, 0, damage.HitKind, 15000), damage.Amount);
    }

    [Fact]
    public void TorrentCannotBeDispelledAndDoesNotTickOnSupportTurn()
    {
        var support = S("hero.s3", 3, "self");
        var strip = S("enemy.s1", 1, "one_enemy", true);
        var data = D([support, strip], [E(support.id, 1, "impact", "extend_buffs", "self", 2),
            E(strip.id, 1, "impact", "damage"), E(strip.id, 2, "after_hit", "dispel_all")]);
        var m = Start(data);
        Seed(m, "hero", BattleStatusKind.Torrent, 1, 7000);
        Cast(m, support.id);
        Assert.Equal(1, m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Torrent)?.RemainingTurns);
        m = Start(data, "enemy");
        Seed(m, "hero", BattleStatusKind.Torrent, 1, 7000);
        Seed(m, "hero", BattleStatusKind.AttackUp, 2, 5000);
        for (int i = 0; i < 3 && m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp) != null; i++)
            Cast(m, strip.id, "hero");
        Assert.Null(m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp));
        Assert.NotNull(m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Torrent));
    }

    [Fact]
    public void DefeatClearsTorrentFromFallenHolder()
    {
        var strike = S("enemy.s1", 1, "one_enemy", true);
        var data = D([strike], [E(strike.id, 1, "impact", "damage")]);
        var m = Start(data, "enemy", allies: 1, heroHealth: 1);
        Seed(m, "hero", BattleStatusKind.Torrent, 1, 7000);
        var result = Cast(m, strike.id, "hero");
        Assert.Contains(result.Events, x => x.Kind == BattleFlowEventKind.UnitDefeated && x.TargetId == "hero");
        Assert.Null(m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Torrent));
    }

    [Theory]
    [InlineData(1, false, true, 1)]
    [InlineData(4000, false, false, 2)]
    [InlineData(4000, true, true, 2)]
    public void BonusCannotReachAnotherLifeAndUsesDamageBeforeShieldAbsorption(
        int health, bool shielded, bool alive, int hits)
    {
        var basic = S("hero.s1", 1, "one_enemy", true);
        var data = D([basic], [E(basic.id, 1, "impact", "damage")]);
        var m = Start(data, enemies: 1, enemyHealth: health);
        Seed(m, "hero", BattleStatusKind.Torrent, 1, 7000);
        if (health == 1) Seed(m, "enemy", BattleStatusKind.ReviveBuff, 2, 3000);
        if (shielded) Seed(m, "enemy", BattleStatusKind.Barrier, 2, 3000);
        var result = Cast(m, basic.id, "enemy");
        Assert.Equal(alive, m.Snapshot.GetUnit("enemy").IsAlive);
        var damage = result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).ToArray();
        Assert.Equal(hits, damage.Length);
        if (shielded)
        {
            // Damage reports HP loss only. Both strikes must account for the shield they consumed.
            var absorbed = result.Events.Where(e => e.Kind == BattleFlowEventKind.BarrierAbsorbed).ToArray();
            Assert.Equal(2, absorbed.Length);
            Assert.Equal(0, damage[0].Amount);
            Assert.Equal(3000, absorbed.Sum(e => e.Amount));
            Assert.Equal((int)Math.Round(absorbed[0].Amount * 0.7m, MidpointRounding.AwayFromZero),
                absorbed[1].Amount + damage[1].Amount);
        }
        Assert.Null(m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Torrent));
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void FormalShieldAndCleansingFollowAwakening(int awakening, bool cleanses)
    {
        var m = BattleBatch02Tests.Encounter("c3104", awakening, rank: 5,
            actorSetup: actor => actor.ApplyDamage(4000), allySetup: ally => ally.ApplyDamage(4000));
        Seed(m, "ally", BattleStatusKind.Unhealable, 2);
        Seed(m, "ally", BattleStatusKind.AttackDown, 2, 5000);
        var before = m.Snapshot.GetUnit("ally").CurrentHealth;
        var cleanse = Cast(m, "c3104.s2", burn: true);
        Assert.Equal(before, cleanse.Snapshot.GetUnit("ally").CurrentHealth);
        Assert.Contains(cleanse.Events, e => e.Kind == BattleFlowEventKind.Healing && e.TargetId == "hero");
        Assert.Equal(cleanses, cleanse.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.Unhealable) == null);
        Assert.Equal(cleanses, cleanse.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.AttackDown) == null);
        Cast(m, "c3104.s1", "enemy1");
        Assert.NotNull(m.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.Barrier));
        Assert.Null(m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Barrier));
    }

    [Theory]
    [InlineData(2, 0, 1500, false)]
    [InlineData(3, 5, 2000, true)]
    public void FormalSupportAppliesOneCleanseAtTurnEnd(int tier, int rank, int amount, bool cleanses)
    {
        var m = BattleBatch02Tests.Encounter("c3105", tier, rank);
        Seed(m, "hero", BattleStatusKind.AttackDown, 3, 5000);
        var before = m.Snapshot.GetUnit("ally").ReadinessBp;
        var result = Cast(m, "c3105.s1", "enemy1", true);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "ally" && e.Amount == before + amount);
        Assert.Equal(cleanses, m.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackDown) == null);
    }

    [Theory]
    [InlineData(2, 3500)]
    [InlineData(3, 5000)]
    public void FormalSpecialtyCleansesTwoBeforeHealingAndPushing(int tier, int amount)
    {
        var m = BattleBatch02Tests.Encounter("c4044", tier, rank: 5, allySetup: ally => ally.ApplyDamage(50000));
        Seed(m, "ally", BattleStatusKind.AttackDown, 2, 5000);
        Seed(m, "ally", BattleStatusKind.Unhealable, 2);
        Seed(m, "ally", BattleStatusKind.DefenseDown, 2, 7000);
        var before = m.Snapshot.GetUnit("ally").ReadinessBp;
        var result = Cast(m, "c4044.s3", "ally");
        Assert.Single(m.Snapshot.GetUnit("ally").Statuses);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Healing && e.TargetId == "ally");
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "ally" && e.Amount == before + amount);
    }
}
