using System.Reflection;
using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleB08RulesTests;

public sealed class BattleB09DeathTests
{
    [Fact]
    public void ActualOtherAllyDeathGrantsWarGodAndResetsOnlyUltimateCooldown()
    {
        var incoming = S("enemy.s1", 1, "one_enemy", true);
        var ultimate = S("hero.s3", 3, "one_enemy", true); ultimate.cooldownTurns = 5;
        var passive = S("hero.s8", 8, "passive"); passive.hidden = true;
        var data = D([incoming, ultimate, passive], [E(incoming.id, 1, "impact", "damage"),
            E(ultimate.id, 1, "battle_start", "opening_max_cooldown", "self"), E(ultimate.id, 2, "impact", "damage"),
            E(passive.id, 1, "after_unit_defeated", "war_god_ally_death", "self", 3)]);
        var match = BattleB09ReactiveTests.Match(data, first: "enemy", allies: 1);
        SetHealth(match, "ally0", 1);
        var result = Act(match, incoming.id, "ally0");
        Assert.False(result.Snapshot.GetUnit("ally0").IsAlive);
        Assert.Contains(result.Snapshot.GetUnit("hero").Statuses, s => s.Kind.ToString() == "WarGod");
        Assert.Equal(0, result.Snapshot.GetUnit("hero").GetCooldown(ultimate.id));
    }

    [Theory]
    [InlineData(1, false)] [InlineData(3, true)]
    public void WarGodOnlyPenetratesAndConsumesOnUltimate(int slot, bool consumed)
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("WarGod", out var god), "WarGod requires its own intrinsic state.");
        BattleCommandResult Run(bool reference)
        {
            var hit = S("hero.s" + slot, slot, "one_enemy", true);
            if (reference && slot == 3) hit.defensePenetrationBp = 5000;
            var data = D([hit], [E(hit.id, 1, "impact", "damage"), E(hit.id, 2, "impact", "normal_hit_only", "self", 1),
                E(hit.id, 3, "passive", "war_god_penetration", "self", reference ? 0 : 5000)]);
            var match = BattleB09ReactiveTests.Match(data, defense: 600);
            if (!reference) Seed(match, "hero", god, int.MaxValue, 5000);
            return Act(match, hit.id, "enemy");
        }
        var expected = Run(true); var actual = Run(false);
        Assert.Equal(Assert.Single(expected.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount,
            Assert.Single(actual.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount);
        Assert.Equal(!consumed, actual.Snapshot.GetUnit("hero").Statuses.Any(s => s.Kind == god));
    }

    // awakening 是 int 觉醒数，hp 是 int 复活生命，push 是 bool 是否推条。返回 void，核对复活对象和基于原进度的加成。
    [Theory]
    [InlineData(0, 3000, false)] [InlineData(3, 6000, true)]
    public void KillRevivesOneRandomNonExtinctAllyAndAppliesFollowupToTheRevivedUnit(int awakening, int hp, bool push)
    {
        var hit = S("hero.s3", 3, "one_enemy", true);
        var baseRevival = E(hit.id, 2, "after_attack", "revive_random_ally_on_kill", "self", 1500);
        baseRevival.condition = "caster_skill_unawakened";
        var awakenedRevival = E(hit.id, 3, "after_attack", "revive_random_ally_on_kill", "self", 3000);
        awakenedRevival.condition = "caster_skill_awakened";
        var data = D([hit], [E(hit.id, 1, "impact", "damage"), baseRevival, awakenedRevival]);
        var match = BattleB09ReactiveTests.Match(data, allies: 2, otherEnemies: 1, awakening: awakening);
        SetHealth(match, "ally0", 0); SetHealth(match, "ally1", 0); SetHealth(match, "enemy", 1);
        var before = match.Snapshot;
        var result = Act(match, hit.id, "enemy");
        var revived = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
        Assert.Equal(hp, revived.Amount);
        Assert.StartsWith("ally", revived.TargetId);
        Assert.NotNull(result.Snapshot.GetUnit(revived.TargetId).GetStatus(BattleStatusKind.SkillNullifier));
        Assert.Null(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.SkillNullifier));
        var gains = result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == revived.TargetId);
        if (push) Assert.Equal(before.GetUnit(revived.TargetId).ReadinessBp + 10000, Assert.Single(gains).Amount);
        else Assert.Empty(gains);
    }

    // revive 为 bool 是否立即复活。验证转盾致死只触发一次敌方阵亡监听。返回 void。
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LethalBarrierConversionTriggersEnemyDefeatedListenerOnceEvenOnImmediateRevival(bool revive)
    {
        var convert = S("hero.s7", 7, "all_enemies");
        var listener = S("ally0.s2", 2, "passive");
        var data = D([convert, listener], [E(convert.id, 1, "impact", "barrier_conversion"),
            E(listener.id, 1, "after_enemy_defeated", "readiness_fixed", "self", 1000)]);
        var match = BattleB09ReactiveTests.Match(data, allies: 1, otherEnemies: 1, mode: BattleMode.Pvp, enemyHero: true);
        SetHealth(match, "enemy", 500);
        Seed(match, "enemy", BattleStatusKind.Barrier, 2, 1000);
        if (revive) Seed(match, "enemy", BattleStatusKind.ReviveBuff, 2, 3000);

        int expectedReadiness = match.Snapshot.GetUnit("ally0").ReadinessBp + 1000;
        var result = Act(match, convert.id);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated && e.TargetId == "enemy");
        Assert.Equal(revive ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.UnitRevived && e.TargetId == "enemy"));
        Assert.Equal(revive, result.Snapshot.GetUnit("enemy").IsAlive);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged &&
            e.SourceId == "ally0" && e.TargetId == "ally0" && e.Amount == expectedReadiness);
    }

    internal static void SetHealth(BattleMatch match, string id, int health)
    {
        var states = (System.Collections.IDictionary)typeof(BattleMatch).GetField("byId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(match)!;
        states[id]!.GetType().GetProperty("Health")!.SetValue(states[id], health);
        var snapshot = typeof(BattleMatch).GetMethod("Capture", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(match, null);
        typeof(BattleMatch).GetProperty("Snapshot")!.SetValue(match, snapshot);
    }
}
