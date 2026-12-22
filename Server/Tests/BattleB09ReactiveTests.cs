using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleB08RulesTests;

public sealed class BattleB09ReactiveTests
{
    [Theory]
    [InlineData(1, 4)]
    [InlineData(3, 2)]
    public void SeasideGainsWithoutAttackingAgainOnHerOwnCast(int slot, int opening)
    {
        var catalog = BattleBatch02Tests.Catalog();
        var skills = catalog.skills.Where(row => row.heroId == "c5071").ToArray();
        foreach (var row in skills) { row.heroId = "hero"; row.id = row.id.Replace("c5071.", "hero."); }
        var effects = catalog.effects.Where(row => row.skillId.StartsWith("c5071.")).ToArray();
        foreach (var row in effects) row.skillId = row.skillId.Replace("c5071.", "hero.");
        var result = Act(Match(D(skills, effects), opening: opening), $"hero.s{slot}", slot == 1 ? "enemy" : null);
        Assert.Equal(5, result.Snapshot.GetUnit("hero").Resource!.Amount);
        Assert.DoesNotContain(result.Events, e => e.SkillId == "hero.s6");
        Assert.Equal(BattleFlowEventKind.ResourceChanged, result.Events.First(e =>
            e.Kind is BattleFlowEventKind.Damage or BattleFlowEventKind.ResourceChanged).Kind);
    }

    [Theory]
    [InlineData(null, 5, 0)]
    [InlineData(BattleStatusKind.Invincible, 5, 0)]
    [InlineData(BattleStatusKind.Invincible, 4, 0)]
    [InlineData(BattleStatusKind.Invincible, 0, 1)]
    [InlineData(BattleStatusKind.Barrier, 4, 0)]
    public void TeamFocusCountsAnAttackEvenWhenItDealsNoHealthLoss(BattleStatusKind? protection, int opening, int remaining)
    {
        var hit = S("enemy.s1", 1, "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var follow = S("hero.s6", 6, "all_enemies", true); follow.hidden = true; follow.resourceCost = 5;
        var trigger = E(passive.id, 1, "after_team_attacked", "focus_response", "self", 6); trigger.turns = 1;
        var data = D([hit, passive, follow], [E(hit.id, 1, "impact", "damage"), trigger, E(follow.id, 1, "impact", "damage")]);
        var match = Match(data, first: "enemy", opening: opening, allies: 1);
        if (protection.HasValue) Seed(match, "ally0", protection.Value, 2, protection == BattleStatusKind.Barrier ? 50000 : 0);
        int health = match.Snapshot.GetUnit("ally0").CurrentHealth;
        var result = Act(match, hit.id, "ally0");
        if (protection.HasValue) Assert.Equal(health, result.Snapshot.GetUnit("ally0").CurrentHealth);
        Assert.Equal(remaining, result.Snapshot.GetUnit("hero").Resource!.Amount);
        Assert.Equal(remaining == 0 ? 1 : 0, result.Events.Count(e => e.SkillId == follow.id && e.Kind == BattleFlowEventKind.Action));
        if (remaining == 0)
        {
            var sequence = result.Events.SkipWhile(e => e.SkillId != follow.id).ToArray();
            Assert.Equal(BattleFlowEventKind.ResourceChanged, sequence[1].Kind);
            Assert.Equal(0, sequence[1].Amount);
            Assert.Contains(sequence.Skip(2), e => e.Kind == BattleFlowEventKind.Damage);
        }
        if (protection == BattleStatusKind.Invincible)
            Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.Amount == 0 && e.StatusKind == BattleStatusKind.Invincible);
    }

    [Fact]
    public void LethalDamageReportsTheSameValueRegardlessOfRemainingHp()
    {
        var hit = S("enemy.s1", 1, "one_enemy", true);
        var data = D([hit], [E(hit.id, 1, "impact", "damage")]);
        BattleFlowEvent Strike(int hp)
        {
            var match = BattleBatch04PrimitivesTests.Match(data, incoming: true, health: hp);
            var result = Act(match, hit.id, "hero");
            var damage = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
            Assert.Equal(Math.Max(0, hp - damage.Amount), result.Snapshot.GetUnit("hero").CurrentHealth);
            return damage;
        }
        var full = Strike(10000);
        var lethal = Strike(7);
        Assert.True(full.Amount > 7);
        Assert.Equal(full.Amount, lethal.Amount);
        Assert.Equal(0, lethal.RemainingHealth);
    }

    [Fact]
    public void FullFocusFromOwnActiveSkillPaysTheHiddenAttackCostOnlyOnce()
    {
        var skill = S("hero.s1", 1, "one_enemy", true); skill.resourceGain = 1;
        var follow = S("hero.s6", 6, "all_enemies", true); follow.hidden = true; follow.resourceCost = 5;
        var data = D([skill, follow], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "impact", "spend_full_trigger", "self", 6), E(follow.id, 1, "impact", "damage")]);
        var result = Act(Match(data, opening: 4), skill.id, "enemy");
        Assert.Equal(0, result.Snapshot.GetUnit("hero").Resource!.Amount);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SkillId == follow.id);
    }
    [Theory]
    [InlineData(0, false, 1, 0, 0)]
    [InlineData(0, true, 2, 0, 0)]
    [InlineData(4, true, 0, 1, 0)]
    [InlineData(4, true, 0, 1, 5)]
    public void FocusCountsEachAttackedTeamMemberAndSpendsFiveOnceAfterAttack(int opening, bool aoe, int expected, int responses, int resourceCost)
    {
        var hit = S("enemy.s1", 1, aoe ? "all_enemies" : "one_enemy", true);
        var passive = S("hero.s2", 2, "passive");
        var follow = S("hero.s6", 6, "all_enemies", true); follow.hidden = true; follow.resourceCost = resourceCost;
        var trigger = E(passive.id, 1, "after_team_attacked", "focus_response", "self", 6); trigger.turns = 1;
        var data = D([hit, passive, follow], [E(hit.id, 1, "impact", "damage"), trigger, E(follow.id, 1, "impact", "damage")]);
        var match = Match(data, first: "enemy", allies: 1, opening: opening);
        var result = Act(match, hit.id, aoe ? null : "hero");
        Assert.Equal(expected, result.Snapshot.GetUnit("hero").Resource!.Amount);
        Assert.Equal(responses, result.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.SourceId == "hero" && e.SkillId == follow.id));
    }

    [Theory]
    [InlineData(BattleMode.Pve, 0, true)]
    [InlineData(BattleMode.Pvp, 2000, false)]
    public void BarrierConversionOnlyConsumesAndDamagesInPvp(BattleMode mode, int damage, bool barrierRemains)
    {
        var skill = S("hero.s7", 7, "all_enemies");
        var data = D([skill], [E(skill.id, 1, "impact", "barrier_conversion")]);
        var match = Match(data, mode: mode); Seed(match, "enemy", BattleStatusKind.Barrier, 2, 2000);
        var result = Act(match, skill.id);
        Assert.Equal(damage, result.Events.Where(e => e.Kind == BattleFlowEventKind.Damage).Sum(e => e.Amount));
        Assert.Equal(barrierRemains, result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Barrier) != null);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void BarrierReactionChecksTheEnemyCasterAfterItsSkillAndHasOwnCooldown(bool casterGetsBarrier, bool expected)
    {
        var utility = S("enemy.s1", 1, "self"); utility.casterHealthBarrierBp = 1000;
        var passive = S("hero.s5", 5, "passive"); passive.hidden = true; passive.cooldownTurns = 2;
        var response = S("hero.s7", 7, "all_enemies"); response.hidden = true;
        var data = D([utility, passive, response], [casterGetsBarrier
                ? E(utility.id, 1, "impact", "apply_status", "self", 0, "Barrier", 2)
                : E(utility.id, 1, "impact", "readiness", "self"),
            E(passive.id, 1, "after_enemy_skill_barrier", "trigger_skill", "self", 7),
            E(response.id, 1, "impact", "barrier_conversion")]);
        var match = Match(data, first: "enemy", otherEnemies: 1, mode: BattleMode.Pvp);
        Seed(match, "other0", BattleStatusKind.Barrier, 2, 1000);
        var result = Act(match, utility.id);
        Assert.Equal(expected, result.Events.Any(e => e.Kind == BattleFlowEventKind.Action && e.SourceId == "hero" && e.SkillId == response.id));
        Assert.Equal(expected ? 2 : 0, result.Snapshot.GetUnit("hero").GetCooldown(passive.id));
    }

    internal static BattleMatch Match(BattleCatalogData data, string first = "hero", int allies = 0, int otherEnemies = 0,
        int opening = 0, BattleMode mode = BattleMode.Pve, int awakening = 0, int defense = 0,
        int resourceMaximum = 5, BattleResourceKind resourceKind = BattleResourceKind.Focus, int attackedSpend = 0, int rank = 0)
    {
        BattleUnit Unit(string id, BattleSide side, int slot)
        {
            var publicIds = data.skills.Where(s => s.heroId == id && !s.hidden).Select(s => s.id).ToArray();
            var hiddenIds = data.skills.Where(s => s.heroId == id && s.hidden).Select(s => s.id).ToArray();
            if (publicIds.Length == 0) publicIds = [data.skills[0].id];
            var form = new BattleUnitForm("normal", id, publicIds.Concat(hiddenIds));
            if (id == "hero") return BattleUnit.CreateHero(id, new HeroDefinition(id, id, BattleElement.Dark, "warrior", "leo", form,
                new HeroGrowthPreset("b09.fixture", 3, 60000, 900000, 60000, (id == first ? 501 : 1) * 1000), Enumerable.Range(1, 6).Select(i => new HeroAwakeningStep(i, 0, 0)),
                new BattleResourceDefinition(resourceKind, resourceMaximum, openingGain: opening, attackedSpend: attackedSpend)),
                new BattleSlot(side, slot), 60, 6, awakening);
            return BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, BattleElement.Dark, form), new BattleSlot(side, slot),
                60, MonsterRank.Normal, new BattleStats(1000, 20000, defense, id == first ? 501 : 1));
        }
        var units = new List<BattleUnit> { Unit("hero", BattleSide.Ally, 1), Unit("enemy", BattleSide.Enemy, 1) };
        for (int i = 0; i < allies; i++) units.Add(Unit("ally" + i, BattleSide.Ally, i + 2));
        for (int i = 0; i < otherEnemies; i++) units.Add(Unit("other" + i, BattleSide.Enemy, i + 2));
        return new BattleMatch("b09-reactive", BattlePreviewFactory.RulesVersion, 17, new BattleFormation(units),
            new BattleSkillResolver(data, enhancementRank: (_, skill) => Math.Min(rank, data.enhancements.Count(e => e.skillId == skill)), randomDualChanceBp: 0),
            new BattleFlowRules(openingReadinessMaxBp: 0, mode: mode));
    }
}
