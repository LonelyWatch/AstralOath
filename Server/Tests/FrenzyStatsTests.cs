using System.Reflection;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class FrenzyStatsTests
{
    [Fact]
    public void StageHealthReductionUsesTheFrozenFinalPermanentPanelAndClampsWithoutDamage()
    {
        BattleUnit ally = Unit("ally", BattleSide.Ally, 120, 1733);
        BattleUnit enemy = Unit("enemy", BattleSide.Enemy, 100, 2711);
        var match = Match(new Resolver(_ => Array.Empty<BattleChange>()), Profile(health: 2500), ally, enemy);
        BattleSnapshot opening = match.Snapshot;
        BattleCommandResult result = Act(match, "wait");
        Assert.Equal(1299, result.Snapshot.GetUnit("ally").MaximumHealth);
        Assert.Equal(2033, result.Snapshot.GetUnit("enemy").MaximumHealth);
        Assert.Equal(1299, result.Snapshot.GetUnit("ally").CurrentHealth);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
        Assert.Equal(1733, ally.Stats.MaxHealth);
        Assert.Equal(1733, opening.GetUnit("ally").MaximumHealth);
        Assert.Equal(1733, result.Snapshot.GetUnit("ally").Stats.MaxHealth);
    }

    [Theory]
    [InlineData(700, 250)]
    [InlineData(50, 50)]
    public void GlobalHealingIsReducedExactlyOnceBeforeTheMissingHealthCap(int missing, int actual)
    {
        var resolver = new Resolver(command => command.Sequence == 1
            ? new[] { BattleChange.Damage("ally", "enemy", missing) }
            : new[] { BattleChange.Healing("enemy", "enemy", 500) });
        BattleMatch match = Match(resolver, Profile(healing: 5000));
        Act(match, "wait");
        BattleCommandResult result = Act(match, "wait");
        Assert.Equal(1000 - missing + actual, result.Snapshot.GetUnit("enemy").CurrentHealth);
        var heal = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing);
        Assert.Equal(actual, heal.Amount);
        var wire = System.Text.Json.JsonSerializer.SerializeToElement(heal, System.Text.Json.JsonSerializerOptions.Web);
        Assert.Equal(250, wire.GetProperty("calculatedHealing").GetInt32());
    }

    [Fact]
    public void AStageDoesNotShrinkAnExistingShieldAndNewShieldRequestsAreReducedBeforeReplacement()
    {
        var resolver = new Resolver(command => command.Sequence == 1
            ? new[] { BattleChange.ApplyStatus("ally", "ally", BattleStatusKind.Barrier, 6, 200) }
            : new[]
            {
                BattleChange.ApplyStatus("enemy", "ally", BattleStatusKind.Barrier, 4, 100),
                BattleChange.ApplyStatus("enemy", "enemy", BattleStatusKind.Barrier, 4, 500)
            });
        BattleMatch match = Match(resolver, Profile(barrier: 6000));
        BattleUnitSnapshot oldShield = Act(match, "wait").Snapshot.GetUnit("ally");
        Assert.Equal(200, oldShield.Barrier);
        BattleCommandResult result = Act(match, "wait");
        Assert.Equal(200, result.Snapshot.GetUnit("ally").Barrier);
        Assert.Equal(oldShield.GetStatus(BattleStatusKind.Barrier).RemainingTurns,
            result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.Barrier).RemainingTurns);
        Assert.Equal(200, result.Snapshot.GetUnit("enemy").Barrier);
    }

    [Fact]
    public void RealSkillAttackAppliesFrenzyAfterTheExistingAttackBuffWithoutChangingThePermanentStats()
    {
        BattleCatalogData catalog = Catalog(BattleStatusKind.AttackUp, 5000);
        BattleMatch match = Match(new BattleSkillResolver(catalog, randomDualChanceBp: 0), Profile(attack: 10000),
            Unit("ally", BattleSide.Ally, 120, 100000), Unit("enemy", BattleSide.Enemy, 100, 100000));
        Act(match, "wait");
        Act(match, "wait");
        BattleCommandResult result = Act(match, "strike");
        BattleFlowEvent damage = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
        Assert.Equal(EpicSevenCombatMath.Damage(3000, 300, 100000, 10000, 10000, 0, 0, 0,
            damage.HitKind, 15000), damage.Amount);
        Assert.Equal(1000, result.Snapshot.GetUnit("ally").Stats.Attack);
    }

    [Fact]
    public void ContinuousHealingUsesTheSameGlobalReductionAsSubmittedHealing()
    {
        BattleUnit ally = Unit("ally", BattleSide.Ally, 120, 1000);
        ally.ApplyDamage(600);
        BattleMatch match = Match(new BattleSkillResolver(Catalog(BattleStatusKind.ContinuousHealing, 4000),
            randomDualChanceBp: 0), Profile(healing: 5000), ally, Unit("enemy", BattleSide.Enemy, 100, 1000));
        Act(match, "wait");
        BattleCommandResult result = Act(match, "wait");
        BattleFlowEvent heal = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing);
        Assert.Equal(200, heal.Amount);
        Assert.Equal(600, result.Snapshot.GetUnit("ally").CurrentHealth);
    }

    [Fact]
    public void RealShieldProjectionDoesNotApplyFrenzyAgainToTheOldShield()
    {
        BattleCatalogData catalog = Catalog(BattleStatusKind.Barrier, 0);
        catalog.skills[0].casterHealthBarrierBp = 5000;
        BattleMatch match = Match(new BattleSkillResolver(catalog, randomDualChanceBp: 0), Profile(barrier: 5000));
        Assert.Equal(500, Act(match, "wait").Snapshot.GetUnit("ally").Barrier);
        Assert.Equal(250, Act(match, "wait").Snapshot.GetUnit("enemy").Barrier);
        Assert.Equal(500, Act(match, "wait").Snapshot.GetUnit("ally").Barrier);
    }

    [Fact]
    public void EffectivenessBonusChangesRealDebuffResistanceWithoutBypassingTheExistingResistanceRule()
    {
        BattleCatalogData catalog = Catalog(BattleStatusKind.AttackUp, 0);
        catalog.skills[1].attackRateBp = catalog.skills[1].powerBp = null;
        catalog.effects[1].operation = "apply_status";
        catalog.effects[1].status = nameof(BattleStatusKind.DefenseDown);
        catalog.effects[1].turns = 2;
        catalog.effects[1].value = 7000;
        var profile = new BattleFrenzyRules("project.eff.v1", new[] { new BattleFrenzyStage(1, 1, 0, 20000, 0, 0, 0) });
        BattleMatch match = Match(new BattleSkillResolver(catalog, randomDualChanceBp: 0), profile,
            Unit("ally", BattleSide.Ally, 120, 1000), Unit("enemy", BattleSide.Enemy, 100, 1000, 20000));
        Act(match, "wait"); Act(match, "wait");
        BattleCommandResult result = Act(match, "strike");
        Assert.NotNull(result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.DefenseDown));
        Assert.Equal(8500, EpicSevenCombatMath.EffectSuccessBp(20000, 20000));
        Assert.Equal(0, result.Snapshot.GetUnit("ally").Stats.EffectivenessBp);
    }

    [Fact]
    public void TheRealHeroEquipmentAndArtifactPanelIsPreservedBeforeHealthReduction()
    {
        ArtifactTemplate book = ArtifactCatalogReader.Load().Get("efm03");
        var preset = new HeroGrowthPreset("test.growth", 3, 1000, 5000, 1000, 100000);
        var definition = new HeroDefinition("test", "test", BattleElement.Fire, book.HeroClass, "test.zodiac",
            new BattleUnitForm("base", "test", new[] { "wait", "strike" }), preset, Array.Empty<HeroAwakeningStep>());
        EquipmentPiece[] gear = { new("critical", new EquipmentStat("healthPct", 5000), Array.Empty<EquipmentStat>()),
            new("critical", new EquipmentStat("health", 123), Array.Empty<EquipmentStat>()) };
        MethodInfo creator = typeof(BattleUnit).GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
            .Single(method => method.Name == "CreateHero" && method.GetParameters().Length == 9);
        var hero = (BattleUnit)creator.Invoke(null, new object[]
            { "ally", definition, new BattleSlot(BattleSide.Ally, 1), 1, 3, 0, book, 30, gear })!;
        BattleStats bare = HeroStatCalculator.Calculate(preset, 1, 3, 0, Array.Empty<HeroAwakeningStep>());
        int finalHealth = EquipmentStatCalculator.Calculate(bare, gear).MaxHealth + book.HealthAt(30);
        Assert.Equal(finalHealth, hero.Stats.MaxHealth);
        Assert.True(finalHealth > bare.MaxHealth);
        var match = Match(new Resolver(_ => Array.Empty<BattleChange>()), Profile(health: 2500), hero);
        BattleCommandResult result = Act(match, "wait");
        Assert.Equal(finalHealth * 7500L / 10000, result.Snapshot.GetUnit("ally").MaximumHealth);
        Assert.Equal(finalHealth, result.Snapshot.GetUnit("ally").Stats.MaxHealth);
    }

    private static BattleFrenzyRules Profile(int attack = 0, int health = 0, int healing = 0, int barrier = 0) =>
        new("project.math.v1", new[] { new BattleFrenzyStage(1, 1, attack, 0, health, healing, barrier) });

    private static BattleCatalogData Catalog(BattleStatusKind status, int strength) => new()
    {
        schemaVersion = 2,
        skills = new[]
        {
            new BattleCatalogData.SkillRow { id = "wait", heroId = "test", slot = 1, target = "self", soulBurnKind = "none",
                casterHealthBarrierBp = 0, presentationId = "test.wait" },
            new BattleCatalogData.SkillRow { id = "strike", heroId = "test", slot = 2, target = "one_enemy", soulBurnKind = "none",
                attackRateBp = 10000, powerBp = 10000, presentationId = "test.strike" }
        },
        effects = new[]
        {
            new BattleCatalogData.EffectRow { id = "wait.effect", skillId = "wait", order = 1, phase = "impact", operation = "apply_status",
                recipient = "self", status = status.ToString(), turns = 6, value = strength, chanceBp = 10000, condition = "none" },
            new BattleCatalogData.EffectRow { id = "strike.effect", skillId = "strike", order = 1, phase = "impact", operation = "damage",
                recipient = "targets", status = "none", chanceBp = 10000, condition = "none" }
        },
        enhancements = Array.Empty<BattleCatalogData.EnhancementRow>()
    };

    private static BattleMatch Match(IBattleActionResolver resolver, BattleFrenzyRules profile,
        BattleUnit? ally = null, BattleUnit? enemy = null) => new("frenzy.stats", 21, 42,
        new BattleFormation(new[] { ally ?? Unit("ally", BattleSide.Ally, 120, 1000), enemy ?? Unit("enemy", BattleSide.Enemy, 100, 1000) }),
        resolver, new BattleFlowRules(frenzy: profile));

    private static BattleUnit Unit(string id, BattleSide side, int speed, int permanentFinalHealth, int resistance = 0) => BattleUnit.CreateMonster(id,
        new MonsterDefinition("test", "test", BattleElement.Fire, new BattleUnitForm("base", "test", new[] { "wait", "strike" })),
        new BattleSlot(side, 1), 60, MonsterRank.Normal, new BattleStats(1000, permanentFinalHealth, 300, speed, critChanceBp: 0, effectResistanceBp: resistance));

    private static BattleCommandResult Act(BattleMatch match, string skill)
    {
        BattleSnapshot state = match.Snapshot;
        string actor = state.CurrentActorId;
        string target = skill == "wait" ? actor : state.Units.First(unit => unit.Slot.Side != state.GetUnit(actor).Slot.Side).InstanceId;
        var result = match.Submit(new BattleSkillCommand(state.BattleId, state.RulesVersion, state.LastCommandSequence + 1,
            "stats-" + state.LastCommandSequence, actor, skill, target));
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        return result;
    }

    private sealed class Resolver : IBattleActionResolver
    {
        private readonly Func<BattleSkillCommand, BattleChange[]> resolve;
        public Resolver(Func<BattleSkillCommand, BattleChange[]> resolve) => this.resolve = resolve;
        public bool TryResolve(BattleActionContext context, BattleSkillCommand command, BattleRandom random,
            out BattleActionResolution resolution)
        {
            resolution = new BattleActionResolution(resolve(command));
            return true;
        }
    }
}
