using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;
using static BattleBatch04PrimitivesTests;

public sealed class BattleB14Tests
{
    [Theory]
    [InlineData("c1104", 1)]
    [InlineData("c1104", 3)]
    [InlineData("c5050", 1)]
    [InlineData("c5050", 3)]
    [InlineData("c4071", 1)]
    [InlineData("c4071", 2)]
    [InlineData("c4071", 3)]
    [InlineData("c5004", 1)]
    [InlineData("c5004", 3)]
    [InlineData("c1112", 1)]
    [InlineData("c1112", 3)]
    public void AllActiveSkillsResolveInAnOwnedDuel(string hero, int slot) =>
        BattleB12DataTests.VerifyOwnedAction(hero, slot, fullResource: hero == "c5004" && slot == 3);

    [Theory]
    [InlineData("{}", 15000)]
    [InlineData("{\"critDamageBp\":1000}", 16000)]
    public void SpecialtyCriticalDamageIsAddedOnceAndOldRowsDefaultToZero(string json, int expected)
    {
        var profile = JsonSerializer.Deserialize<BattleCatalogData.SpecialtyRow>(json, new JsonSerializerOptions { IncludeFields = true })!;
        var preset = new HeroGrowthPreset("test", 3, 40200, 171800, 52800, 95625);
        Assert.Equal(expected, HeroStatCalculator.Calculate(preset, 30, 4, 0, [], profile.ToStats()).CritDamageBp);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(35001)]
    public void SpecialtyCriticalDamageRejectsOutOfRangeValues(int value)
    {
        var row = JsonSerializer.Deserialize<BattleCatalogData.SpecialtyRow>("{\"critDamageBp\":" + value + "}",
            new JsonSerializerOptions { IncludeFields = true })!;
        Assert.Throws<ArgumentOutOfRangeException>(() => row.ToStats());
    }

    [Theory]
    [InlineData(false, 0, 1500)]
    [InlineData(true, 0, 3000)]
    [InlineData(false, 1, 1500)]
    public void EnemyReadinessInhibitionUsesStrongestActiveSource(bool sealedSource, int other, int expected)
    {
        var boost = S("hero.s1", 1, "self");
        var aura = S("enemy.s2", 2, "passive");
        var second = S("other0.s2", 2, "passive");
        var m = Start(D([boost, aura, second], [E(boost.id, 1, "impact", "readiness", "self", 3000),
            E(aura.id, 1, "passive", "enemy_readiness_gain_reduction", "self", 5000),
            E(second.id, 1, "passive", "enemy_readiness_gain_reduction", "self", 5000)]), enemies: other);
        if (sealedSource) Seed(m, "enemy", BattleStatusKind.Seal, 2);
        var r = Cast(m, boost.id);
        Assert.Equal(expected, Assert.Single(r.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged).Amount);
    }

    [Fact]
    public void SealAppliesBeforeDamageAndCleanseRestoresTheOriginalPassiveForTheFollowUp()
    {
        var attack = S("hero.s1", 1, "one_enemy", true);
        attack.soulBurnCost = 10;
        attack.soulBurnKind = "ignore_resistance";
        var guard = S("enemy.s2", 2, "passive");
        var followup = S("hero.s2", 2, "one_enemy", true);
        var data = D([attack, followup, guard], [
            E(attack.id, 1, "before_attack", "apply_status", "targets", 0, "Seal", 2),
            E(attack.id, 2, "impact", "damage"),
            E(attack.id, 3, "after_attack", "cleanse", "targets", 1),
            E(attack.id, 4, "after_attack", "trigger_skill", "self", 2),
            E(followup.id, 1, "impact", "damage"),
            E(guard.id, 1, "passive", "passive_defense", "self", 10000),
            E(guard.id, 2, "damage_guard", "damage_reduction", "self", 5000)]);
        var m = Match(data, enemyHero: true, rules: new BattleFlowRules(initialAllySoul: 20, openingReadinessMaxBp: 0));
        var r = Cast(m, attack.id, "enemy", true);
        var hits = r.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).ToArray();
        Assert.Equal(2, hits.Length);
        Assert.True(hits[0].Amount > hits[1].Amount);
        Assert.Null(r.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Seal));
    }

    [Fact]
    public void ASealedSourceCannotApplyItsCachedEvasionEvenOnTheSealingHit()
    {
        var attack = S("hero.s1", 1, "one_enemy", true);
        attack.soulBurnCost = 10;
        attack.soulBurnKind = "ignore_resistance";
        var guard = S("enemy.s2", 2, "passive");
        var m = Match(D([attack, guard], [
            E(attack.id, 1, "before_attack", "apply_status", "targets", 0, "Seal", 2),
            E(attack.id, 2, "impact", "damage"),
            E(guard.id, 1, "passive", "passive_evasion", "self", 10000)]),
            enemyHero: true, rules: new BattleFlowRules(initialAllySoul: 20, openingReadinessMaxBp: 0));
        var r = Cast(m, attack.id, "enemy", true);
        Assert.NotNull(r.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Seal));
        Assert.NotEqual(BattleHitKind.Miss, Assert.Single(r.Events, e => e.Kind == BattleFlowEventKind.Damage).HitKind);
    }

    [Fact]
    public void MonstersCannotReceiveSeal()
    {
        var attack = S("hero.s1", 1, "one_enemy", true);
        var r = Cast(Start(D([attack], [E(attack.id, 1, "before_attack", "apply_status", "targets", 0, "Seal", 2),
            E(attack.id, 2, "impact", "damage")])), attack.id, "enemy");
        Assert.Contains(r.Events, e => e.StatusKind == BattleStatusKind.Seal &&
            e.EffectRejection == BattleEffectRejection.Blocked);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void TranquilityHasItsOwnCooldownAndDoesNotCleanseItsCaster(bool sealedHolder, bool stunned)
    {
        var cast = S("hero.s1", 1, "self");
        var passive = S("enemy.s2", 2, "passive");
        passive.cooldownTurns = 2;
        var follow = S("enemy.s4", 4, "all_enemies", true);
        var m = Start(D([cast, passive, follow], [
            E(cast.id, 1, "impact", "readiness", "self", 100),
            E(passive.id, 1, "after_enemy_non_attack_trigger", "trigger_area_response", "self", 4),
            E(follow.id, 1, "impact", "damage")]));
        if (sealedHolder) Seed(m, "enemy", BattleStatusKind.Seal, 2);
        if (stunned) Seed(m, "enemy", BattleStatusKind.Stun, 2);
        Seed(m, "enemy", BattleStatusKind.AttackDown, 2, 5000);
        var r = Cast(m, cast.id);
        int count = sealedHolder || stunned ? 0 : 1;
        Assert.Equal(count, r.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == follow.id));
        Assert.Equal(count, r.Events.Count(e => e.Kind == BattleFlowEventKind.CooldownChanged &&
            e.SkillId == passive.id && e.Amount == 2));
        Assert.NotNull(r.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.AttackDown));
    }

    [Fact]
    public void StrongAttackAndNormalAttackDoNotCountAsTwoBuffs()
    {
        var cast = S("hero.s1", 1, "self");
        var m = Start(D([cast], [
            E(cast.id, 1, "impact", "apply_status", "self", 5000, "AttackUp", 2),
            E(cast.id, 2, "impact", "apply_status", "self", 7500, "GreaterAttackUp", 2),
            E(cast.id, 3, "impact", "apply_status", "self", 5000, "AttackUp", 2)]));
        var actor = Cast(m, cast.id).Snapshot.GetUnit("hero");
        Assert.Null(actor.GetStatus(BattleStatusKind.AttackUp));
        Assert.NotNull(actor.GetStatus(BattleStatusKind.GreaterAttackUp));
    }

    [Theory]
    [InlineData(0, 2500)]
    [InlineData(3, 2875)]
    [InlineData(5, 3250)]
    public void VampirismScalesWithActualDamageAndHealingRanks(int rank, int rate)
    {
        var m = BattleBatch02Tests.Encounter("c4071", rank: rank, actorSetup: hero => hero.ApplyDamage(hero.Stats.MaxHealth / 2));
        var result = Cast(m, "c4071.s1", "enemy1");
        var hit = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
        var heal = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing);
        Assert.Equal("hero", heal.TargetId);
        Assert.Equal((int)Math.Round(hit.Amount * rate / 10000m, MidpointRounding.AwayFromZero), heal.Amount);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "hero" && e.Amount == 500);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, true)]
    public void SpeedEffectsOnlyUnlockWithTheThirdAwakening(int awakening, bool speed)
    {
        var m = BattleBatch02Tests.Encounter("c4071", awakening: awakening, rank: 5);
        var r = Cast(m, "c4071.s2", "enemy1");
        Assert.Equal(speed, r.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.SpeedUp) != null);
        Assert.Contains(r.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "enemy1" && e.Amount == 0);
    }

    [Fact]
    public void EnhancedStarfallKeepsTheAwakenedSecondDebuffAtItsOriginalChance()
    {
        var d = BattleBatch02Tests.Catalog();
        var rows = d.effects.Where(x => x.skillId == "c1112.s3" && x.phase == "after_hit").ToArray();
        Assert.Equal(3, rows.Length);
        Assert.All(rows, x => Assert.Equal(7500, x.chanceBp));
        var fixedChance = Assert.Single(rows, x => x.operation == "apply_status_fixed_chance");
        Assert.Equal("Unbuffable", fixedChance.status);
        Assert.Equal("caster_skill_awakened", fixedChance.condition);
        Assert.Equal(2500, d.enhancements.Where(x => x.skillId == "c1112.s3" && x.kind == "effect_chance_bp").Sum(x => x.value));
    }
}
