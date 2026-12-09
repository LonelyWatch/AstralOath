using System.Reflection;
using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleB08RulesTests;

public sealed class BattleB08BranchTests
{
    [Fact]
    public void TeamStatusProcRollsOnceBeforeGrantingToAllRecipients()
    {
        var skill = S("hero.s2", 2, "all_allies");
        var effect = E(skill.id, 2, "after_attack", "apply_status_team_roll", "allies", 1500, "ContinuousHealing", 1);
        effect.chanceBp = 1000;
        var data = D([skill], [E(skill.id, 1, "impact", "readiness", "self"), effect]);
        var observed = new HashSet<int>();
        for (ulong seed = 1; seed <= 64; seed++)
        {
            var result = Act(F(data, seed: seed, allies: 2), skill.id);
            int applied = result.Events.Count(e => e.Kind == BattleFlowEventKind.StatusApplied && e.StatusKind == BattleStatusKind.ContinuousHealing);
            Assert.True(applied == 0 || applied == 3);
            observed.Add(applied);
        }
        Assert.Equal(new[] { 0, 3 }, observed.OrderBy(x => x));
    }
    [Fact]
    public void AlliedAreaSoulBurnUsesAllyTargetsAndKeepsTheOrdinarySingleTargetBranch()
    {
        var skill = S("hero.s3", 3, "one_ally"); skill.soulBurnKind = "all_allies"; skill.soulBurnCost = 20;
        var data = D([skill], [E(skill.id, 1, "impact", "apply_status", "targets", status: "Immunity", turns: 2)]);
        var normal = Act(F(data, allies: 1), skill.id, "ally0");
        Assert.Equal(new[] { "ally0" }, normal.Events.Where(e => e.Kind == BattleFlowEventKind.StatusApplied).Select(e => e.TargetId));
        var burned = Act(F(data, allies: 1), skill.id, burn: true);
        Assert.Equal(new[] { "ally0", "hero" }, burned.Events.Where(e => e.Kind == BattleFlowEventKind.StatusApplied).Select(e => e.TargetId).OrderBy(x => x));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SelectedStatusTriggerReadsTheTargetRatherThanTheCaster(bool burned)
    {
        var basic = S("hero.s1", 1, "one_enemy", true);
        var extra = S("hero.s4", 4, "all_enemies", true);
        var data = D([basic, extra], [E(basic.id, 1, "impact", "damage"),
            E(basic.id, 2, "after_attack", "trigger_if_selected_status", "self", 4, "Burn"),
            E(extra.id, 1, "impact", "damage")]);
        var match = F(data);
        if (burned) Seed(match, "enemy", BattleStatusKind.Burn, 2, 100);
        var result = Act(match, basic.id, "enemy");
        Assert.Equal(burned ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == extra.id));
    }

    [Fact]
    public void HighestReadinessRecipientIsSelectedBeforeItsOwnReduction()
    {
        var skill = S("hero.s3", 3, "all_enemies", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_hit", "reduce_readiness", "highest_readiness_enemy", 3000)]);
        var match = F(data, otherEnemies: 1);
        var byId = (System.Collections.IDictionary)typeof(BattleMatch).GetField("byId", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(match)!;
        var high = byId["other0"]!;
        high.GetType().GetProperty("Readiness")!.SetValue(high, 6000);
        var low = byId["enemy"]!;
        low.GetType().GetProperty("Readiness")!.SetValue(low, 2000);
        typeof(BattleMatch).GetProperty("Snapshot")!.SetValue(match,
            typeof(BattleMatch).GetMethod("Capture", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(match, null));
        var result = Act(match, skill.id);
        var changed = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged);
        Assert.Equal("other0", changed.TargetId);
        Assert.Equal(3000, changed.Amount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DebuffedCounterReadsTheIncomingAttacksAppliedDebuff(bool applies)
    {
        var incoming = S("enemy.s1", 1, "one_enemy", true);
        var basic = S("hero.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var counter = E(passive.id, 1, "on_attacked", "counterattack", "self"); counter.condition = "caster_debuffed";
        var effects = new List<BattleCatalogData.EffectRow> { E(incoming.id, 1, "impact", "damage"),
            E(incoming.id, 2, "impact", "ignore_resistance", "self", 1), E(basic.id, 1, "impact", "damage"), counter };
        if (applies) effects.Add(E(incoming.id, 3, "after_hit", "apply_status", status: "AttackDown", turns: 2, value: 5000));
        var result = Act(F(D([incoming, basic, passive], effects.ToArray()), first: "enemy"), incoming.id, "hero");
        Assert.Equal(applies ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.Counter));
    }
}
