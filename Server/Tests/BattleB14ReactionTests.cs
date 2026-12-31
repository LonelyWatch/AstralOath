using AstralOath.Shared.Battle;
using Xunit;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

public sealed class BattleB14ReactionTests
{
    private static BattleMatch Encounter(string id, bool enemyFirst = false, int rank = 0, int awakening = 3,
        ulong seed = 17, int resistance = 0, bool enemyIsHero = true, int otherHealth = 10000, Action<BattleCatalogData>? tune = null,
        int initialFocus = 0, string opponent = "c1001", uint version = BattlePreviewFactory.RulesVersion)
    {
        var data = BattleBatch02Tests.Catalog();
        tune?.Invoke(data);
        BattleUnit Actor(string key, string template, BattleSide side, int position, int speed, int hp)
        {
            var skills = data.skills.Where(s => s.heroId == template).OrderBy(s => s.slot).ToArray();
            Assert.NotEmpty(skills);
            var form = (BattleUnitForm)Activator.CreateInstance(typeof(BattleUnitForm),
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null,
                ["normal", template, skills.Where(s => !s.hidden).Select(s => s.id),
                    skills.Where(s => s.hidden).Select(s => s.id)], null)!;
            var slot = new BattleSlot(side, position);
            if (key == "enemy" && !enemyIsHero || key == "other")
                return BattleUnit.CreateMonster(key, new MonsterDefinition(template, template, BattleElement.Dark, form), slot,
                    60, MonsterRank.Normal, new BattleStats(100, otherHealth, 650, speed, effectResistanceBp: resistance));
            return BattleUnit.CreateHero(key, new HeroDefinition(template, template, BattleElement.Dark, "warrior", "leo",
                form, new HeroGrowthPreset("test", 5, 60000, hp, 60000, speed * 1000),
                Enumerable.Range(1, 6).Select(n => new HeroAwakeningStep(n, 0, 0)),
                template == "c5004" ? new BattleResourceDefinition(BattleResourceKind.Focus, 5, openingGain: initialFocus) : null), slot, 60, 6, key == "hero" ? awakening : 0);
        }
        return new BattleMatch("reactions", version, seed, new BattleFormation([
            Actor("hero", id, BattleSide.Ally, 1, enemyFirst ? 1 : 500, 900000),
            Actor("ally", "c1001", BattleSide.Ally, 2, 1, 1400000),
            Actor("enemy", opponent, BattleSide.Enemy, 1, enemyFirst ? 500 : 1, 1100000),
            Actor("other", "c1001", BattleSide.Enemy, 2, 1, 1)
        ]), new BattleSkillResolver(data, enhancementRank: (_, skill) =>
            Math.Min(rank, data.enhancements.Count(r => r.skillId == skill)), randomDualChanceBp: 0),
            new BattleFlowRules(initialAllySoul: 40, openingReadinessMaxBp: 0));
    }

    // kind 为普通或转移挑衅，revive 控制施加者是否在同一次行动末复活。返回 void，核对退场、追击与状态事件。
    [Theory]
    [InlineData(BattleStatusKind.Provoke, false)]
    [InlineData(BattleStatusKind.Provoke, true)]
    [InlineData(BattleStatusKind.RedirectedProvoke, false)]
    [InlineData(BattleStatusKind.RedirectedProvoke, true)]
    public void ProvokerDefeatReleasesEveryVictimBeforeResponsesAndRevival(BattleStatusKind kind, bool revive)
    {
        var match = Encounter("c5050", enemyFirst: true);
        BattleB09DeathTests.SetHealth(match, "ally", 1);
        if (revive) Seed(match, "ally", BattleStatusKind.ReviveBuff, 2, 3000);
        Seed(match, "enemy", kind, 3, source: "ally");
        Seed(match, "other", kind, 3, source: "ally");
        Seed(match, "other", BattleStatusKind.AttackDown, 3, 5000, source: "ally");
        var before = match.Snapshot;
        var result = Cast(match, "c1001.s1", "ally");
        var death = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated && e.TargetId == "ally");
        Assert.Equal(revive, result.Snapshot.GetUnit("ally").IsAlive);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SkillId == "c5050.s4");
        foreach (var id in new[] { "enemy", "other" })
        {
            Assert.Null(result.Snapshot.GetUnit(id).GetStatus(kind));
            var removal = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusRemoved && e.StatusKind == kind && e.TargetId == id);
            Assert.Equal("ally", removal.SourceId);
            Assert.Equal(before.GetUnit(id).GetStatus(kind).InstanceId, removal.Status.InstanceId);
            Assert.True(removal.Sequence > death.Sequence);
            if (revive) Assert.True(removal.Sequence < result.Events.Single(e => e.Kind == BattleFlowEventKind.UnitRevived).Sequence);
        }
        Assert.NotNull(result.Snapshot.GetUnit("other").GetStatus(BattleStatusKind.AttackDown));
    }

    // 无参数。返回 void，挑衅的施加者与实际承伤的高生命角色并非同一人。
    [Fact]
    public void RedirectedProvokeSurvivesDeathOfTheForcedTargetWhenItsSourceLives()
    {
        var match = Encounter("c5050", enemyFirst: true);
        BattleB09DeathTests.SetHealth(match, "ally", 1);
        Seed(match, "enemy", BattleStatusKind.RedirectedProvoke, 3, source: "hero");
        Seed(match, "other", BattleStatusKind.Provoke, 3, source: "ally");
        var result = Cast(match, "c1001.s1", "ally");
        Assert.False(result.Snapshot.GetUnit("ally").IsAlive);
        Assert.Equal("hero", result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.RedirectedProvoke).SourceId);
        Assert.Null(result.Snapshot.GetUnit("other").GetStatus(BattleStatusKind.Provoke));
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SkillId == "c5050.s4");
    }

    // version 为规则号，immortal 控制不死保护。返回 void，验证存活和旧存档仍保留挑衅。
    [Theory]
    [InlineData(42u, false)]
    [InlineData(BattlePreviewFactory.RulesVersion, true)]
    public void ProvokeRemainsForLegacyRulesOrIfCasterSurvives(uint version, bool immortal)
    {
        var match = Encounter("c5050", enemyFirst: true, version: version);
        BattleB09DeathTests.SetHealth(match, "ally", 1);
        if (immortal) Seed(match, "ally", BattleStatusKind.Immortality, 2);
        Seed(match, "enemy", BattleStatusKind.Provoke, 3, source: "ally");
        var result = Cast(match, "c1001.s1", "ally");
        Assert.Equal(immortal, result.Snapshot.GetUnit("ally").IsAlive);
        Assert.Equal("ally", result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Provoke).SourceId);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SkillId == "c5050.s4");
    }

    [Fact]
    public void RedirectedProvokeForcesHighestMaximumHealthEvenWhenHidden()
    {
        var m = Encounter("c5050", enemyFirst: true);
        Seed(m, "enemy", BattleStatusKind.RedirectedProvoke, 2);
        Seed(m, "ally", BattleStatusKind.Stealth, 2);
        var state = m.Snapshot;
        var ai = new BattleAiPolicy(BattleBatch02Tests.Catalog());
        Assert.True(ai.IsForcedAction(state));
        Assert.Equal("c1001.s1", ai.ChooseAction(state)?.SkillId);
        Assert.Equal("ally", ai.ChooseAction(state)?.TargetId);
        var invalid = new BattleSkillCommand(state.BattleId, state.RulesVersion, 1, "wrong", "enemy", "c1001.s1", "hero");
        Assert.NotEqual(BattleCommandStatus.Accepted, m.Submit(invalid).Status);
        Cast(m, "c1001.s1", "ally");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShuffleOnlyHitsProvokedTargetsWithExtraHealthDamage(bool provoked)
    {
        var m = Encounter("c5050", enemyFirst: true);
        if (provoked) Seed(m, "enemy", BattleStatusKind.RedirectedProvoke, 2);
        var max = m.Snapshot.GetUnit("enemy").MaximumHealth;
        var result = Cast(m, "c1001.s1", "ally");
        var attacks = result.Events.Where(x => x.Kind == BattleFlowEventKind.Action && x.SkillId == "c5050.s4").ToArray();
        Assert.Equal(provoked ? 1 : 0, attacks.Length);
        if (!provoked) return;
        Assert.Equal(BattleActionOrigin.ExtraAttack, attacks.Single().Origin);
        var hit = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage &&
            e.SourceId == "hero" && e.HitKind == BattleHitKind.None);
        Assert.Equal("enemy", hit.TargetId);
        Assert.Equal((int)Math.Round(max * 0.15m, MidpointRounding.AwayFromZero), hit.Amount);
        Assert.Equal(1, m.Snapshot.GetUnit("hero").GetCooldown("c5050.s2"));
        var next = Cast(m, "c1001.s1", "ally");
        Assert.DoesNotContain(next.Events, x => x.SkillId == "c5050.s4");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void TeaPartyDispelPrecedesProvokeAndRespectsImmunity(int awakening)
    {
        var m = Encounter("c5050", awakening: awakening);
        Seed(m, "enemy", BattleStatusKind.Immunity, 2);
        var result = Cast(m, "c5050.s3");
        var enemy = m.Snapshot.GetUnit("enemy");
        Assert.Equal(awakening < 3, enemy.GetStatus(BattleStatusKind.Immunity) != null);
        if (awakening < 3) Assert.Null(enemy.GetStatus(BattleStatusKind.RedirectedProvoke));
        Assert.DoesNotContain(result.Events, e => e.StatusKind == BattleStatusKind.Barrier);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CounterSuppressionAffectsOtherHeroesButNotMonsters(bool enemyIsHero)
    {
        var m = Encounter("c1104", enemyIsHero: enemyIsHero);
        Seed(m, "enemy", BattleStatusKind.Counter, 2, 10000);
        var result = Cast(m, "c1104.s1", "enemy");
        Assert.Equal(!enemyIsHero, result.Events.Any(e => e.Origin == BattleActionOrigin.Counter && e.SourceId == "enemy"));
    }

    [Theory]
    [InlineData(0, 1200)]
    [InlineData(5, 1800)]
    public void CounterGrantsGraceToAlliesAndUsesOnlyGraceCooldown(int rank, int barrier)
    {
        var m = Encounter("c1104", enemyFirst: true, rank: rank);
        Seed(m, "hero", BattleStatusKind.Counter, 2, 10000);
        var result = Cast(m, "c1001.s1", "hero");
        Assert.Single(result.Events, x => x.Kind == BattleFlowEventKind.Action && x.SkillId == "c1104.s4");
        var hero = m.Snapshot.GetUnit("hero");
        var expected = (int)Math.Round(hero.MaximumHealth * barrier / 10000m, MidpointRounding.AwayFromZero);
        Assert.Equal(expected, hero.Barrier);
        Assert.Equal(expected, m.Snapshot.GetUnit("ally").Barrier);
        Assert.NotNull(hero.GetStatus(BattleStatusKind.SpeedUp));
        Assert.Equal(3, hero.GetCooldown("c1104.s2"));
        var next = Cast(m, "c1001.s1", "hero");
        Assert.Single(next.Events, e => e.Kind == BattleFlowEventKind.Action && e.Origin == BattleActionOrigin.Counter);
        Assert.DoesNotContain(next.Events, e => e.SkillId == "c1104.s4");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void BurnGuaranteedDefenseDownIgnoresResistanceOnlyBelowCastersMaxHealth(int rank)
    {
        var m = Encounter("c1104", rank: rank, resistance: 50000);
        Cast(m, "c1104.s1", "other", burn: true);
        Assert.True(m.Snapshot.GetUnit("other").IsAlive);
        Assert.NotNull(m.Snapshot.GetUnit("other").GetStatus(BattleStatusKind.DefenseDown));
    }

    [Fact]
    public void FearCanClearBeforeSkippingAndBlocksCounterattacks()
    {
        var outcomes = new HashSet<bool>();
        for (ulong seed = 1; seed <= 24 && outcomes.Count < 2; seed++)
        {
            var m = Encounter("c5050", seed: seed);
            Seed(m, "hero", BattleStatusKind.Fear, 2);
            Seed(m, "enemy", BattleStatusKind.Fear, 2);
            Seed(m, "enemy", BattleStatusKind.Counter, 2, 10000);
            var result = Cast(m, "c5050.s1", "enemy");
            Assert.DoesNotContain(result.Events, x => x.Origin == BattleActionOrigin.Counter);
            outcomes.Add(result.Events.Any(x => x.Kind == BattleFlowEventKind.TurnSkipped && x.StatusKind == BattleStatusKind.Fear));
        }
        Assert.Equal(2, outcomes.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SuppressedCounterAuraIsCheckedAtResponseTime(bool sealedOwner)
    {
        var m = Encounter("c1104");
        if (sealedOwner) Seed(m, "hero", BattleStatusKind.Seal, 2);
        Seed(m, "enemy", BattleStatusKind.Counter, 2, 10000);
        var result = Cast(m, "c1104.s1", "enemy");
        Assert.Equal(sealedOwner, result.Events.Any(x => x.Origin == BattleActionOrigin.Counter && x.SourceId == "enemy"));
    }

    // version 为 uint 规则版本。返回 void。用拉斯的指定夹攻验证魔勒只反击一次，反击后的额外技能仍按独立来源结算。
    [Theory]
    [InlineData(45u)]
    [InlineData(BattlePreviewFactory.RulesVersion)]
    public void MortRespondsToRasDualAttackOnceWhileOldBattlesRetainTheirOrder(uint version)
    {
        var match = Encounter("c1104", enemyFirst: true, version: version, tune: data =>
            data.effects.Single(row => row.operation == "counter_any_ally").chanceBp = 10000);
        var actions = Cast(match, "c1001.s2", "ally").Events.Where(e => e.Kind == BattleFlowEventKind.Action).ToArray();
        Assert.Equal(new[] { ("enemy", BattleActionOrigin.Primary), ("other", BattleActionOrigin.DualAttack) },
            actions.Take(2).Select(e => (e.SourceId, e.Origin)));
        var counters = actions.Where(e => e.Origin == BattleActionOrigin.Counter).ToArray();
        Assert.Equal(version == 45 ? new[] { "other", "enemy" } : new[] { "enemy" }, counters.Select(e => e.TargetId));
        Assert.All(counters, e => Assert.Equal("c1104.s1", e.SkillId));
        var support = Assert.Single(actions, e => e.SkillId == "c1104.s4" && e.Origin == BattleActionOrigin.ExtraAttack);
        Assert.True(support.Sequence > counters[0].Sequence);
    }

    [Fact]
    public void AreaAttackOnlyGrantsOneCounterEvenWithASecondSource()
    {
        var m = Encounter("c1104", enemyFirst: true, tune: data =>
            data.effects.Single(e => e.operation == "counter_any_ally").chanceBp = 10000);
        Seed(m, "hero", BattleStatusKind.Counter, 2, 10000);
        var result = Cast(m, "c1001.s3");
        Assert.Equal(2, result.Events.Count(x => x.SourceId == "enemy" && x.Kind == BattleFlowEventKind.Damage));
        Assert.Single(result.Events, x => x.Origin == BattleActionOrigin.Counter && x.Kind == BattleFlowEventKind.Action);
        Assert.Single(result.Events, x => x.SkillId == "c1104.s4" && x.Kind == BattleFlowEventKind.Action);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AllyAttackCanTriggerCounterUnlessSuppressed(bool suppressed)
    {
        var m = Encounter("c1104", enemyFirst: true, tune: data =>
        {
            data.effects.Single(e => e.operation == "counter_any_ally").chanceBp = 10000;
            if (suppressed)
                data.effects = [.. data.effects, new BattleCatalogData.EffectRow
                {
                    id = "test.suppress", skillId = "c1001.s1", order = 3, phase = "impact",
                    recipient = "self", operation = "suppress_counter", condition = "none", chanceBp = 10000, value = 1
                }];
        });
        var result = Cast(m, "c1001.s1", "ally");
        Assert.Equal(!suppressed, result.Events.Any(x => x.Origin == BattleActionOrigin.Counter));
        Assert.Equal(!suppressed, result.Events.Any(x => x.SkillId == "c1104.s4"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TauntGroupResponseHonorsSealAndAcceptsRegularProvoke(bool sealedOwner)
    {
        var m = Encounter("c5050", enemyFirst: true);
        Seed(m, "enemy", BattleStatusKind.Provoke, 2);
        if (sealedOwner) Seed(m, "hero", BattleStatusKind.Seal, 2);
        var result = Cast(m, "c1001.s1", "ally");
        Assert.Equal(!sealedOwner, result.Events.Any(x => x.SkillId == "c5050.s4"));
        Assert.Equal(sealedOwner ? 0 : 1, m.Snapshot.GetUnit("hero").GetCooldown("c5050.s2"));
    }

    // version 为战斗规则版本，provoked 表示攻击前是否已受挑衅。返回 void，验证反击不能倒推原攻击的条件。
    [Theory]
    [InlineData(BattlePreviewFactory.RulesVersion, false)]
    [InlineData(BattlePreviewFactory.RulesVersion, true)]
    [InlineData(BattlePreviewFactory.LegacyReactionRulesVersion, false)]
    [InlineData(BattlePreviewFactory.LegacyReactionRulesVersion, true)]
    public void CounterProvokeOnlyQualifiesAnAlreadyProvokedAttackForShuffle(uint version, bool provoked)
    {
        var m = Encounter("c5050", enemyFirst: true, version: version, tune: data =>
        {
            var row = data.effects.Single(e => e.skillId == "c5050.s1" && e.operation == "apply_status");
            row.operation = "apply_status_unresistable";
            row.chanceBp = 10000;
        });
        if (provoked) Seed(m, "enemy", BattleStatusKind.Provoke, 2, source: "hero");
        Seed(m, "hero", BattleStatusKind.Counter, 2, 10000);
        var result = Cast(m, "c1001.s1", "hero");
        var counter = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action &&
            e.Origin == BattleActionOrigin.Counter && e.SkillId == "c5050.s1");
        Assert.Contains(result.Events, e => e.Sequence > counter.Sequence && e.Kind == BattleFlowEventKind.StatusApplied &&
            e.StatusKind == BattleStatusKind.RedirectedProvoke && e.TargetId == "enemy");
        var shuffles = result.Events.Where(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == "c5050.s4").ToArray();
        Assert.Equal(provoked ? 1 : 0, shuffles.Length);
        Assert.Equal(provoked ? 1 : 0, result.Snapshot.GetUnit("hero").GetCooldown("c5050.s2"));
        if (provoked) Assert.Equal(version > BattlePreviewFactory.LegacyReactionRulesVersion, shuffles[0].Sequence > counter.Sequence);
    }

    [Fact]
    public void SuccessfulRedirectReplacesRegularProvokeAndGivesExtraTurnOnBurn()
    {
        var m = Encounter("c5050", tune: data =>
        {
            var row = data.effects.Single(e => e.skillId == "c5050.s1" && e.operation == "apply_status");
            row.operation = "apply_status_unresistable";
            row.chanceBp = 10000;
        });
        Seed(m, "enemy", BattleStatusKind.Provoke, 2);
        var result = Cast(m, "c5050.s1", "enemy", burn: true);
        Assert.Single(result.Events, x => x.Kind == BattleFlowEventKind.ExtraTurnGranted);
        Assert.Null(m.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Provoke));
        Assert.NotNull(m.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.RedirectedProvoke));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MaximumHealthBypassDoesNotBypassImmunityOrEqualOrHigherHealth(bool immune)
    {
        var m = Encounter("c1104", rank: 5, resistance: 50000, otherHealth: immune ? 10000 : 300000);
        if (immune) Seed(m, "other", BattleStatusKind.Immunity, 2);
        Cast(m, "c1104.s1", "other", burn: true);
        Assert.True(m.Snapshot.GetUnit("other").IsAlive);
        Assert.Null(m.Snapshot.GetUnit("other").GetStatus(BattleStatusKind.DefenseDown));
    }

    [Theory]
    [InlineData(BattleStatusKind.Fear, false, false)]
    [InlineData(BattleStatusKind.Stun, false, false)]
    [InlineData(BattleStatusKind.Sleep, false, false)]
    [InlineData(BattleStatusKind.Silence, false, true)]
    [InlineData(BattleStatusKind.Fear, true, true)]
    public void ImmobilizationProtectionOnlyBlocksSkipEffectsAndRespectsSeal(BattleStatusKind status,
        bool sealedOwner, bool applied)
    {
        var m = Encounter("c1104", enemyFirst: true, tune: data =>
        {
            var row = data.effects.Single(e => e.skillId == "c1001.s1" && e.order == 2);
            row.operation = "apply_status_unresistable";
            row.condition = "none";
            row.status = status.ToString();
            row.chanceBp = 10000;
            row.turns = 2;
            row.value = 0;
        });
        if (sealedOwner) Seed(m, "hero", BattleStatusKind.Seal, 2);
        Cast(m, "c1001.s1", "hero");
        Assert.Equal(applied, m.Snapshot.GetUnit("hero").GetStatus(status) != null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SealingBeforeImpactTriggersOneEruptionUnlessCasterIsSealed(bool disabled)
    {
        var m = Encounter("c5004", rank: 6);
        if (disabled) Seed(m, "hero", BattleStatusKind.Seal, 3);
        var r = Cast(m, "c5004.s1", "enemy", true);
        Assert.NotNull(r.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Seal));
        Assert.Equal(disabled ? 0 : 1, r.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == "c5004.s4"));
        Assert.Equal(disabled ? 1 : 2, r.Snapshot.GetUnit("hero").Resource!.Amount);
        Assert.Equal(disabled ? 0 : 2, r.Events.Count(e => e.Kind == BattleFlowEventKind.Damage && e.HitKind == BattleHitKind.None));
    }

    [Fact]
    public void CheckmateRequiresAndSpendsAllFiveFocus()
    {
        var shortOne = Encounter("c5004", initialFocus: 4);
        var s = shortOne.Snapshot;
        var result = shortOne.Submit(new BattleSkillCommand(s.BattleId, s.RulesVersion, 1, "no-focus", "hero", "c5004.s3", null!));
        Assert.NotEqual(BattleCommandStatus.Accepted, result.Status);
        Assert.Equal(4, shortOne.Snapshot.GetUnit("hero").Resource!.Amount);
        var full = Encounter("c5004", initialFocus: 5);
        var r = Cast(full, "c5004.s3");
        Assert.Equal(0, r.Snapshot.GetUnit("hero").Resource!.Amount);
        Assert.Single(r.Events, e => e.Kind == BattleFlowEventKind.ExtraTurnGranted);
        Assert.Equal(2, r.Events.Count(e => e.Kind == BattleFlowEventKind.Damage));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TranquilityCountersFlansNonAttackWithoutRemovingItsDebuffs(bool disabled)
    {
        var m = Encounter("c1112", enemyFirst: true, opponent: "c1110");
        Seed(m, "hero", BattleStatusKind.DefenseDown, 2);
        if (disabled) Seed(m, "hero", BattleStatusKind.Seal, 2);
        var r = Cast(m, "c1110.s2", "enemy");
        Assert.Equal(disabled ? 0 : 1, r.Events.Count(e => e.Kind == BattleFlowEventKind.Action && e.SkillId == "c1112.s4"));
        Assert.NotNull(r.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.DefenseDown));
        Assert.Equal(disabled ? 0 : 2, r.Snapshot.GetUnit("hero").GetCooldown("c1112.s2"));
        Assert.Contains(r.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged &&
            e.TargetId == "enemy" && e.Amount == (disabled ? 3000 : 1500));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CarmaineroseOnlyBoostsHerselfAndHighestOtherAllyAfterSuccessfulDispel(bool buff)
    {
        var m = Encounter("c4071");
        if (buff) Seed(m, "enemy", BattleStatusKind.DefenseUp, 3);
        int before = m.Snapshot.GetUnit("ally").ReadinessBp;
        var r = Cast(m, "c4071.s3", "enemy", true);
        // ReadinessChanged reports the resulting value. Allies already advanced before this turn.
        var gains = r.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged).ToArray();
        Assert.Equal(buff ? new[] { "ally", "hero" } : Array.Empty<string>(), gains.Select(e => e.TargetId).Order().ToArray());
        foreach (var gain in gains)
            Assert.Equal(2000 + (gain.TargetId == "hero" ? 0 : before), gain.Amount);
        Assert.NotNull(r.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.DefenseUp));
    }
}
