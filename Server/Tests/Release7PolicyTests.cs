using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch06PrimitivesTests;

public sealed class Release7PolicyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DingoRejectsSelfTargetWithoutSpendingSoulCooldownOrCommandSequence(bool burn)
    {
        var data = BattleBatch02Tests.Catalog();
        var match = Dingo(data, true);
        var before = match.Snapshot;
        var rejected = Submit(match, "c2021.s3", "hero", burn);
        Assert.Equal(BattleCommandStatus.InvalidAction, rejected.Status);
        Assert.Empty(rejected.Events);
        Assert.Same(before, rejected.Snapshot);
        Assert.Equal(50, rejected.Snapshot.AllySoul);
        Assert.Equal(0, rejected.Snapshot.GetUnit("hero").GetCooldown("c2021.s3"));
        Assert.Equal(before.LastCommandSequence, rejected.Snapshot.LastCommandSequence);

        var accepted = Act(match, "c2021.s3", "ally", burn);
        Assert.Equal(before.LastCommandSequence + 1, accepted.Snapshot.LastCommandSequence);
        Assert.Equal(burn ? 32 : 52, accepted.Snapshot.AllySoul);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DingoSharedSelectionRejectsSelfAndAllowsOnlyTheLivingOtherAlly(bool burn)
    {
        var data = BattleBatch02Tests.Catalog();
        var snapshot = Dingo(data, true).Snapshot;
        var policy = new BattleAiPolicy(data);
        Assert.True(policy.IsSkillAvailable(snapshot, "c2021.s3", burn));
        Assert.False(policy.IsTargetForSkill(snapshot, "c2021.s3", "hero", burn));
        Assert.False(policy.CanSelectTarget(snapshot, "c2021.s3", "hero", burn));
        Assert.True(policy.CanSelectTarget(snapshot, "c2021.s3", "ally", burn));
        Assert.False(policy.CanSelectTarget(snapshot, "c2021.s3", "enemy", burn));
        Assert.Equal("ally", policy.ChooseTarget(snapshot, "c2021.s3", burn)?.TargetId);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DingoCannotUseTheSkillWithoutALivingOtherAlly(bool deployedDeadAlly, bool burn)
    {
        var data = BattleBatch02Tests.Catalog();
        var match = Dingo(data, false, deployedDeadAlly);
        var before = match.Snapshot;
        var policy = new BattleAiPolicy(data);
        Assert.False(policy.IsSkillAvailable(before, "c2021.s3", burn));
        Assert.Null(policy.ChooseTarget(before, "c2021.s3", burn));
        Assert.False(policy.CanSelectTarget(before, "c2021.s3", "hero", burn));
        var rejected = Submit(match, "c2021.s3", "hero", burn);
        Assert.Equal(BattleCommandStatus.InvalidAction, rejected.Status);
        Assert.Same(before, rejected.Snapshot);
    }

    [Theory]
    [InlineData("c1024", "c1024.s2")]
    [InlineData("c2031", "c2031.s2")]
    [InlineData("c3062", "c3062.s3")]
    public void ExistingOtherAllySkillsUseTheSameNoTargetAvailabilityRule(string hero, string skill)
    {
        var data = BattleBatch02Tests.Catalog();
        var actor = Unit(data, "hero", hero, BattleSide.Ally, 1, 501);
        var enemy = Unit(data, "enemy", "c1001", BattleSide.Enemy, 1, 1);
        var match = Match(data, [actor, enemy]);
        Assert.Equal("one_other_ally", Assert.Single(data.skills, row => row.id == skill).target);
        Assert.False(new BattleAiPolicy(data).IsSkillAvailable(match.Snapshot, skill));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DingoStillHealsAndBuffsBothPartnersWithItsOriginalBurnDurations(bool burn)
    {
        var match = Dingo(BattleBatch02Tests.Catalog(), true);
        var result = Act(match, "c2021.s3", "ally", burn);
        var heal = result.Events.Where(e => e.Kind == BattleFlowEventKind.Healing && e.SourceId == "hero").ToArray();
        Assert.Equal(new[] { "hero", "ally" }, heal.Select(e => e.TargetId));
        Assert.All(heal, e => Assert.True(e.Amount > 0));
        var actor = result.Snapshot.GetUnit("hero");
        var ally = result.Snapshot.GetUnit("ally");
        Assert.Equal(burn ? 2 : 1, actor.GetStatus(BattleStatusKind.Invincible)?.RemainingTurns);
        Assert.Equal(burn ? 3 : 2, actor.GetStatus(BattleStatusKind.AttackUp)?.RemainingTurns);
        Assert.Equal(1, ally.GetStatus(BattleStatusKind.Invincible)?.RemainingTurns);
        Assert.Equal(2, ally.GetStatus(BattleStatusKind.AttackUp)?.RemainingTurns);
        Assert.Equal(burn, result.Events.Any(e => e.Kind == BattleFlowEventKind.ExtraTurnGranted));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, true)]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    public void HazelChecksAllDeployedAlliesIncludingFallenNonFireHeroes(
        bool thirdIsFire, bool thirdIsDead, bool runeApplies)
    {
        var data = BattleBatch02Tests.Catalog();
        var actor = Unit(data, "hero", "c4041", BattleSide.Ally, 1, 501);
        var ally = Unit(data, "ally", "c1001", BattleSide.Ally, 2, 1);
        var third = Unit(data, "third", thirdIsFire ? "c1001" : "c1060", BattleSide.Ally, 3, 1);
        var enemy = Unit(data, "enemy", "c2014", BattleSide.Enemy, 1, 1);
        actor.ApplyDamage(90000); ally.ApplyDamage(60000);
        if (thirdIsDead) third.ApplyDamage(third.CurrentHealth);
        var result = Act(Match(data, [actor, ally, third, enemy]), "c4041.s2", "ally");
        var casterHeals = result.Events.Where(e => e.Kind == BattleFlowEventKind.Healing && e.TargetId == "hero").ToArray();
        if (runeApplies) Assert.Equal(10000, Assert.Single(casterHeals).Amount);
        else Assert.Empty(casterHeals);
        if (thirdIsDead)
        {
            Assert.False(result.Snapshot.GetUnit("third").IsAlive);
            Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Healing && e.TargetId == "third");
        }
    }

    private static BattleMatch Dingo(BattleCatalogData data, bool livingAlly, bool deadAlly = false)
    {
        var actor = Unit(data, "hero", "c2021", BattleSide.Ally, 1, 501);
        actor.ApplyDamage(50000);
        var units = new List<BattleUnit> { actor, Unit(data, "enemy", "c1001", BattleSide.Enemy, 1, 1) };
        if (livingAlly || deadAlly)
        {
            var ally = Unit(data, "ally", "c1001", BattleSide.Ally, 2, 1);
            ally.ApplyDamage(livingAlly ? 50000 : 100000);
            units.Add(ally);
        }
        return Match(data, units);
    }

    private static BattleUnit Unit(BattleCatalogData data, string id, string heroId, BattleSide side, int slot, int speed)
    {
        var row = Assert.Single(data.heroes, hero => hero.id == heroId);
        var form = new BattleUnitForm(row.variant, heroId,
            data.skills.Where(s => s.heroId == heroId && !s.hidden).OrderBy(s => s.slot).Select(s => s.id));
        var definition = new HeroDefinition(heroId, row.nameKey, Enum.Parse<BattleElement>(row.element, true), row.heroClass,
            row.zodiac, form, new HeroGrowthPreset("policy-fixture", 3, 60000, 3463204, 60000, speed * 1000),
            Enumerable.Range(1, 6).Select(i => new HeroAwakeningStep(i, 0, 0)));
        var unit = BattleUnit.CreateHero(id, definition, new BattleSlot(side, slot), 60, 6, 0);
        Assert.Equal(100000, unit.Stats.MaxHealth);
        return unit;
    }

    private static BattleMatch Match(BattleCatalogData data, IEnumerable<BattleUnit> units) =>
        new("release7-policy", BattlePreviewFactory.RulesVersion, 17, new BattleFormation(units),
            new BattleSkillResolver(data, randomDualChanceBp: 0),
            new BattleFlowRules(openingReadinessMaxBp: 0, initialAllySoul: 50, mode: BattleMode.Pvp));

    private static BattleCommandResult Submit(BattleMatch match, string skill, string target, bool burn)
    {
        var snapshot = match.Snapshot;
        return match.Submit(new BattleSkillCommand(snapshot.BattleId, snapshot.RulesVersion, snapshot.LastCommandSequence + 1,
            "policy-" + (snapshot.LastCommandSequence + 1), snapshot.CurrentActorId, skill, target, burn));
    }
}
