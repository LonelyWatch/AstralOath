using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch05PrimitivesTests;

public sealed class BattleHealingTests
{
    [Theory]
    [InlineData(false, 5000, 750)]
    [InlineData(false, 9900, 100)]
    [InlineData(false, 10000, 0)]
    [InlineData(true, 5000, 750)]
    [InlineData(true, 9900, 100)]
    [InlineData(true, 10000, 0)]
    public void ReducedHealKeepsFullDisplayAmountWhileHealthAndContributionAreCapped(
        bool periodic, int initial, int actual)
    {
        var active = S("hero.s1", 1, "self");
        var aura = S("enemy.s2", 2, "passive");
        var heal = periodic
            ? E(active.id, 1, "impact", "apply_status", "self", 1500, "ContinuousHealing", 2)
            : E(active.id, 1, "impact", "heal_target_health", "self", 1500);
        var data = D([active, aura], [heal, E(active.id, 2, "after_attack", "grant_extra_turn", "self"),
            E(aura.id, 1, "passive", "healing_received_reduction", "enemies", 5000)]);
        var result = Use(M(data, heroHealth: initial), active.id);
        var unit = result.Snapshot.GetUnit("hero");
        var applied = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing);
        Assert.Equal(actual, applied.Amount);
        Assert.Equal(actual, unit.Contribution.Healing);
        Assert.Equal(initial + actual, unit.CurrentHealth);
        Assert.Equal(unit.CurrentHealth, applied.RemainingHealth);
        Assert.Equal(periodic, applied.StatusKind == BattleStatusKind.ContinuousHealing);
        var wire = JsonSerializer.SerializeToElement(applied, JsonSerializerOptions.Web);
        Assert.Equal(actual, wire.GetProperty("amount").GetInt32());
        Assert.Equal(750, wire.GetProperty("calculatedHealing").GetInt32());
    }

    [Theory]
    [InlineData(39u, 200)]
    [InlineData(40u, 374)]
    [InlineData(41u, 374)]
    public void LifestealAtFullHealthShowsTheRuleSpecificAmountWithoutAwardingRecovery(uint version, int expected)
    {
        var match = AstralOath.Server.Tests.GearBattleTests.Duel(["lifesteal"], rulesVersion: version);
        BattleB08RulesTests.Seed(match, "enemy-1", BattleStatusKind.Barrier, 2, 871);
        var result = BattleB11ReactionTests.Cast(match, "lead.s1", "enemy-1");
        var heal = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing);
        Assert.Equal(0, heal.Amount);
        Assert.Equal(expected, heal.CalculatedHealing);
        var lead = result.Snapshot.GetUnit("ally-1");
        Assert.Equal(0, lead.Contribution.Healing);
        Assert.Equal(lead.MaximumHealth, lead.CurrentHealth);
    }

    [Fact]
    public void PresentationWireFallsBackToActualHealthForOlderHealingEvents()
    {
        var older = BattlePresentationWire.Event(1, 1, BattleFlowEventKind.Healing, "a", "a", 10,
            "heal", "heal", BattleActionOrigin.Primary, null, null, null, null, BattleHitKind.None,
            null, false, 100, 100);
        var current = BattlePresentationWire.Event(1, 1, BattleFlowEventKind.Healing, "a", "a", 10,
            "heal", "heal", BattleActionOrigin.Primary, null, null, null, null, BattleHitKind.None,
            null, false, 100, 100, calculatedHealing: 120);
        Assert.Equal(10, older.CalculatedHealing);
        Assert.Equal(120, current.CalculatedHealing);
        Assert.Equal(older.Amount, current.Amount);
        Assert.Equal(older.RemainingHealth, current.RemainingHealth);
    }

    [Fact]
    public void UnhealableAndUnbuffableLeaveOnlyTheCorrespondingRejectionAndNoRecovery()
    {
        var active = S("hero.s1", 1, "self");
        var data = D([active], [
            E(active.id, 1, "impact", "apply_status", "self", 0, "Unhealable", 2),
            E(active.id, 2, "impact", "apply_status", "self", 0, "Unbuffable", 2),
            E(active.id, 3, "impact", "heal_target_health", "self", 1500),
            E(active.id, 4, "impact", "apply_status", "self", 5000, "AttackUp", 2)]);
        var result = Use(M(data, heroHealth: 9000), active.id);
        var unit = result.Snapshot.GetUnit("hero");
        Assert.Equal(9000, unit.CurrentHealth);
        Assert.Equal(0, unit.Contribution.Healing);
        Assert.Null(unit.GetStatus(BattleStatusKind.AttackUp));
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Healing);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.EffectRejected &&
            e.StatusKind == BattleStatusKind.Unhealable && e.EffectRejection == BattleEffectRejection.HealingPrevented);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.EffectRejected &&
            e.StatusKind == BattleStatusKind.AttackUp && e.EffectRejection == BattleEffectRejection.BuffPrevented);
        Assert.DoesNotContain(result.Events, e => e.EffectRejection == BattleEffectRejection.Blocked);
    }
}
