using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB09DeathTests;

public sealed class BattleB09BranchesTests
{
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void FollowupRequiresSelectedEnemyBuffRatherThanCasterBuff(bool enemyBuffed)
    {
        var skill = S("hero.s3", 3, "one_enemy", true);
        var follow = S("hero.s6", 6, "one_enemy", true); follow.hidden = true;
        var data = D([skill, follow], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_attack", "trigger_if_selected_buffed", "self", 6), E(follow.id, 1, "impact", "damage")]);
        var match = F(data); Seed(match, "hero", BattleStatusKind.AttackUp, 2, 5000);
        if (enemyBuffed) Seed(match, "enemy", BattleStatusKind.AttackUp, 2, 5000);
        var result = Act(match, skill.id, "enemy");
        Assert.Equal(enemyBuffed, result.Events.Any(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == follow.id));
    }

    [Fact]
    public void KillFollowupChoosesAnotherAliveEnemyAndCannotRecurseFromItsHiddenBranch()
    {
        var skill = S("hero.s2", 2, "one_enemy", true);
        var follow = S("hero.s4", 4, "one_enemy", true); follow.hidden = true;
        var data = D([skill, follow], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_attack", "trigger_on_kill_random", "self", 4), E(follow.id, 1, "impact", "damage")]);
        var result = Act(F(data, enemyMaximum: 1, otherEnemies: 2), skill.id, "enemy");
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.UnitDefeated));
        var triggered = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SkillId == follow.id);
        Assert.StartsWith("other", triggered.TargetId);
        Assert.Single(result.Snapshot.Units, u => u.Slot.Side == BattleSide.Enemy && u.IsAlive);
    }

    [Theory]
    [InlineData(9, 0, 0)] [InlineData(10, 0, 600)] [InlineData(50, 3, 800)]
    public void AttackedResourceHealAndPushRequireTenBeforeTheSingleResourceSpend(int opening, int rank, int healRate)
    {
        var incoming = S("enemy.s1", 1, "one_enemy", true); var passive = S("hero.s2", 2, "passive");
        var push = E(passive.id, 1, "on_attacked", "readiness", "self", 1500); push.condition = "caster_has_resource"; push.turns = 10;
        var heal = E(passive.id, 2, "on_attacked", "attacked_resource_heal", "self", 600); heal.condition = "caster_has_resource"; heal.turns = 10;
        var data = D([incoming, passive], [E(incoming.id, 1, "impact", "damage"), push, heal]);
        data.enhancements = new[] { 30, 60, 110 }.Select((v, i) => new BattleCatalogData.EnhancementRow
            { skillId = passive.id, step = i + 1, kind = "passive_stat_bp", value = v }).ToArray();
        var match = BattleB09ReactiveTests.Match(data, first: "enemy", opening: opening, resourceMaximum: 100,
            resourceKind: BattleResourceKind.FightingSpirit, attackedSpend: 10, rank: rank);
        int maximum = match.Snapshot.GetUnit("hero").MaximumHealth; SetHealth(match, "hero", maximum - 2000);
        int readinessBefore = match.Snapshot.GetUnit("hero").ReadinessBp;
        var result = Act(match, incoming.id, "hero");
        Assert.Equal(Math.Max(0, opening - 10), result.Snapshot.GetUnit("hero").Resource!.Amount);
        Assert.True((healRate > 0) == result.Events.Any(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "hero" && e.Amount == readinessBefore + 1500),
            string.Join("; ", result.Events.Select(e => $"{e.Kind}:{e.SourceId}>{e.TargetId}:{e.Amount}")));
        Assert.Equal((int)Math.Round(maximum * (decimal)healRate / 10000, MidpointRounding.AwayFromZero),
            result.Events.Where(e => e.Kind == BattleFlowEventKind.Healing).Sum(e => e.Amount));
    }
}
