using AstralOath.Shared.Battle;
using Xunit;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;
using static BattleBatch02Tests;

public sealed class BattleB13Tests
{
    public static IEnumerable<object[]> PublicActions()
    {
        string[] heroes = ["c3101", "c3102", "c3103", "c3104", "c3105", "c1108", "c2082", "c4044", "c1110", "c2072"];
        foreach (var hero in heroes)
        for (int slot = 1; slot <= 3; slot++)
            if (hero != "c3105" || slot != 2)
                yield return [hero, slot];
    }

    [Theory]
    [MemberData(nameof(PublicActions))]
    public void AllPublicActionsResolveInAnOwnedDuel(string hero, int slot) =>
        BattleB12DataTests.VerifyOwnedAction(hero, slot);

    [Theory]
    [InlineData("c3101")]
    [InlineData("c3102")]
    [InlineData("c3103")]
    [InlineData("c3104")]
    [InlineData("c3105")]
    [InlineData("c1108")]
    [InlineData("c2082")]
    [InlineData("c4044")]
    [InlineData("c1110")]
    [InlineData("c2072")]
    public void EveryHeroHasThreePublicSlotsAndOnlyTheDocumentedFollowUp(string id)
    {
        var data = Catalog();
        var skills = data.skills.Where(s => s.heroId == id).ToArray();
        Assert.Equal([1, 2, 3], skills.Where(s => !s.hidden).Select(s => s.slot).Order().ToArray());
        Assert.Equal(id == "c2082" ? 1 : 0, skills.Count(s => s.hidden));
        Assert.Equal(15, data.enhancements.Count(e => e.skillId.StartsWith(id + ".", StringComparison.Ordinal)));
        Assert.All(skills, s => Assert.Contains(data.effects, e => e.skillId == s.id));
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void GodmotherAlwaysGivesTeamSpeedAndAddsEffectivenessAtAwakening(int tier, bool upgraded)
    {
        var m = Encounter("c3101", tier);
        var result = Cast(m, "c3101.s3");
        foreach (string id in new[] { "hero", "ally" })
        {
            var u = result.Snapshot.GetUnit(id);
            Assert.Equal(3000, u.GetStatus(BattleStatusKind.SpeedUp).Strength);
            Assert.Equal(upgraded ? 5000 : 0, u.GetStatus(BattleStatusKind.EffectivenessUp)?.Strength ?? 0);
            Assert.Null(u.GetStatus(BattleStatusKind.EvasionUp));
        }
    }

    [Fact]
    public void GodmotherUpgradesBothHarmfulChancesAndOnlyBurnGuaranteesBaseMarkRoll()
    {
        for (ulong seed = 1; seed <= 8; seed++)
        {
            var hit = Cast(Encounter("c3101", rank: 7, seed: seed), "c3101.s2", "enemy1");
            Assert.Equal(2, hit.Events.Count(e => e.TargetId == "enemy1" &&
                e.StatusKind is BattleStatusKind.AttackDown or BattleStatusKind.HitChanceDown));
            var mark = Cast(Encounter("c3101", seed: seed), "c3101.s1", "enemy1", true);
            Assert.Contains(mark.Events, e => e.StatusKind == BattleStatusKind.Targeted);
        }
    }

    [Fact]
    public void IanDispelRanksDoNotGuaranteeHitChanceReduction()
    {
        bool distinct = false;
        for (ulong seed = 1; seed <= 16; seed++)
        {
            var m = Encounter("c3102", rank: 7, seed: seed);
            Seed(m, "enemy1", BattleStatusKind.SpeedUp, 2, 3000);
            var result = Cast(m, "c3102.s3");
            Assert.Contains(result.Events, e => e.StatusKind == BattleStatusKind.SpeedUp);
            // A failed chance produces no event. Resistance, immunity and misses do.
            distinct |= result.Snapshot.GetUnit("enemy1").GetStatus(BattleStatusKind.SpeedUp) == null &&
                !result.Events.Any(e => e.TargetId == "enemy1" && e.StatusKind == BattleStatusKind.HitChanceDown);
        }
        Assert.True(distinct);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void IanNullifierIsIndependentOfHitAndBurn(int tier, bool gotNullifier)
    {
        var m = Encounter("c3102", tier);
        foreach (var id in new[] { "enemy1", "enemy2" })
            Seed(m, id, BattleStatusKind.EvasionUp, 3, 10000);
        var result = Cast(m, "c3102.s3", burn: true);
        Assert.Equal(2, result.Events.Count(e => e.Kind == BattleFlowEventKind.Damage && e.HitKind == BattleHitKind.Miss));
        Assert.Equal(gotNullifier, result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.SkillNullifier) != null);
    }

    [Fact]
    public void FlanSupportsTheSelectedAllyOnly()
    {
        var m = Encounter("c1110", rank: 7);
        var before = m.Snapshot.GetUnit("ally").ReadinessBp;
        var result = Cast(m, "c1110.s2", "ally");
        var ally = result.Snapshot.GetUnit("ally");
        Assert.Equal(7000, ally.GetStatus(BattleStatusKind.CriticalDamageUp).Strength);
        Assert.Equal(5000, ally.GetStatus(BattleStatusKind.AttackUp).Strength);
        Assert.Null(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp));
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "ally" && e.Amount == before + 4000);
    }

    [Fact]
    public void FlanBurnDoesNotCreateAnAttack()
    {
        var m = Encounter("c1110");
        var r = Cast(m, "c1110.s3", burn: true);
        Assert.DoesNotContain(r.Events, e => e.Kind == BattleFlowEventKind.Damage);
        Assert.Contains(r.Events, e => e.Kind == BattleFlowEventKind.ExtraTurnGranted);
        Assert.Equal("hero", r.Snapshot.CurrentActorId);
        Assert.Contains(r.Events, e => e.StatusKind == BattleStatusKind.DefenseDown);
    }

    [Fact]
    public void OperatorBasicCanHealTheCaster()
    {
        var m = Encounter("c2072", actorSetup: actor => actor.ApplyDamage(actor.Stats.MaxHealth / 2));
        int attack = m.Snapshot.GetUnit("hero").Stats.Attack;
        var result = Cast(m, "c2072.s1", "enemy1");
        var heal = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing);
        Assert.Equal("hero", heal.TargetId);
        Assert.Equal((int)Math.Round(attack * 0.3m, MidpointRounding.AwayFromZero), heal.Amount);
    }

    [Fact]
    public void OperatorSecondSkillTriplesPreBarrierDamageAndOnlyGrantsExtraTurnOnKill()
    {
        int Damage(bool shielded)
        {
            var m = Encounter("c2072");
            if (shielded) Seed(m, "enemy1", BattleStatusKind.Barrier, 2, 1);
            var r = Cast(m, "c2072.s2", "enemy1");
            Assert.DoesNotContain(r.Events, e => e.Kind == BattleFlowEventKind.ExtraTurnGranted);
            Assert.NotNull(r.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp));
            return 5000000 - r.Snapshot.GetUnit("enemy1").CurrentHealth + (shielded ? 1 : 0);
        }
        Assert.InRange(Math.Abs(Damage(false) * 3 - Damage(true)), 0, 2);
    }

    [Fact]
    public void ErvalenAwakenedSecondSkillGrantsImmunityAndCapsReadiness()
    {
        var m = Encounter("c1108");
        var result = Cast(m, "c1108.s2", "enemy1", burn: true);
        Assert.NotNull(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Immunity));
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "hero" && e.Amount == 3000);
    }

    // Pick exact maximum health gaps independently of rarity and the formal growth curve.
    private static BattleMatch Pair(string hero, int gap = 0, int resistance = 0, bool lethal = false, ulong seed = 17, int tier = 3)
    {
        var data = Catalog();
        var form = new BattleUnitForm("normal", hero, [hero + ".s1", hero + ".s2", hero + ".s3"]);
        var actor = BattleUnit.CreateHero("hero", new HeroDefinition(hero, hero, BattleElement.Fire, "warrior", "lion", form,
            new HeroGrowthPreset("fixture", 5, 60000, 300000, 60000, 500000),
            Enumerable.Range(1, 6).Select(n => new HeroAwakeningStep(n, 0, 0))), new BattleSlot(BattleSide.Ally, 1), 60, 6, tier);
        BattleUnit Enemy(string id, int slot) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", "c3101",
                ["c3101.s1", "c3101.s2", "c3101.s3"])), new BattleSlot(BattleSide.Enemy, slot), 60, MonsterRank.Normal,
            new BattleStats(100, actor.Stats.MaxHealth + gap, 3000, 300, effectResistanceBp: resistance));
        var target = Enemy("enemy", 1);
        if (lethal) target.ApplyDamage(target.Stats.MaxHealth - 1);
        return new BattleMatch("b13", BattlePreviewFactory.RulesVersion, seed,
            new BattleFormation([actor, target, Enemy("other", 2)]),
            new BattleSkillResolver(data, enhancementRank: (_, skill) => data.enhancements.Count(e => e.skillId == skill),
                randomDualChanceBp: 0), new BattleFlowRules(initialAllySoul: 50, openingReadinessMaxBp: 0));
    }

    [Theory]
    [InlineData(-100, 0)]
    [InlineData(0, 0)]
    [InlineData(1000, 490)]
    [InlineData(6120, 2999)]
    [InlineData(6123, 3000)]
    public void ErvalenRetainsTheSourcePpmUntilTheFinalReadinessChange(int gap, int expected)
    {
        var m = Pair("c1108", gap, tier: 2);
        var r = Cast(m, "c1108.s2", "enemy");
        Assert.Null(r.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Immunity));
        Assert.Equal(expected, r.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged &&
            e.TargetId == "hero").Sum(e => e.Amount));
    }

    [Fact]
    public void ErvalenIgnoresNegativeGapsAndCapsBonusAtSeventyPercent()
    {
        int Damage(int gap)
        {
            var m = Pair("c1108", gap);
            var r = Cast(m, "c1108.s3", "enemy");
            return Assert.Single(r.Events, e => e.Kind == BattleFlowEventKind.Damage).Amount;
        }
        int normal = Damage(0);
        Assert.Equal(normal, Damage(-100));
        Assert.InRange(Math.Abs(normal * 1.7m - Damage(7000)), 0m, 2m);
        Assert.Equal(Damage(7000), Damage(9900));
    }

    [Theory]
    [InlineData("c2072", 2)]
    [InlineData("c1108", 3)]
    public void ATargetThatImmediatelyRevivesStillGrantsTheTurn(string hero, int slot)
    {
        var m = Pair(hero, lethal: true);
        Seed(m, "enemy", BattleStatusKind.ReviveBuff, 2, 3000);
        var r = Cast(m, $"{hero}.s{slot}", "enemy");
        Assert.Contains(r.Events, e => e.Kind == BattleFlowEventKind.UnitRevived);
        Assert.Single(r.Events, e => e.Kind == BattleFlowEventKind.ExtraTurnGranted);
        if (hero == "c1108")
        {
            foreach (var kind in new[] { BattleStatusKind.Counter, BattleStatusKind.Barrier })
                Assert.Contains(r.Events, e => e.Kind == BattleFlowEventKind.StatusDurationChanged &&
                    e.StatusKind == kind && e.Status?.RemainingTurns == 3);
        }
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(3, 4)]
    public void FlanDelaysSkillsOnlyAfterAwakening(int tier, int expected)
    {
        var m = Pair("c1110", tier: tier, seed: 1);
        var result = Cast(m, "c1110.s3", burn: true);
        var events = result.Events.ToArray();
        var delays = events.Where(e => e.Kind == BattleFlowEventKind.CooldownChanged &&
            e.TargetId != "hero" && e.SkillId.StartsWith("c3101.", StringComparison.Ordinal)).ToList();
        // With this seed one of the two targets resists the cooldown increase.
        int resisted = events.TakeWhile(e => e.StatusKind != BattleStatusKind.DefenseDown)
            .Count(e => e.Kind == BattleFlowEventKind.EffectRejected && e.StatusKind == null &&
                e.EffectRejection == BattleEffectRejection.Resisted);
        Assert.Equal(expected, delays.Count + resisted * 2);
        if (tier == 3) Assert.NotEmpty(delays);
    }

    [Fact]
    public void OperatorChecksBarrierBeforeBreakingItAndKeepsTheSecondRollIndependent()
    {
        bool pushed = false, skipped = false;
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var m = Pair("c2072", resistance: 100000, seed: seed);
            Seed(m, "enemy", BattleStatusKind.Barrier, 2, 1);
            foreach (string id in new[] { "enemy", "other" })
                Seed(m, id, BattleStatusKind.AttackUp, 3, 5000);
            var r = Cast(m, "c2072.s3", burn: true);
            Assert.Equal(0, r.Snapshot.GetUnit("enemy").Barrier);
            Assert.Contains(r.Events, e => e.Kind == BattleFlowEventKind.StatusDurationChanged &&
                e.TargetId == "enemy" && e.StatusKind == BattleStatusKind.AttackUp);
            Assert.DoesNotContain(r.Events, e => e.TargetId == "other" &&
                e.Kind is BattleFlowEventKind.StatusDurationChanged or BattleFlowEventKind.ReadinessChanged);
            bool hit = r.Events.Any(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "enemy");
            pushed |= hit;
            skipped |= !hit;
        }
        Assert.True(pushed && skipped);
    }
}
