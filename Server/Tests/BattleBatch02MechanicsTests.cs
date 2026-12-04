using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch02MechanicsTests
{
    // r4262 skill_player/cs_player: this fixture changes stats and initial states only.
    // Every assertion resolves the shipped skill/effect/enhancement rows through BattleMatch.Submit.
    [Theory]
    [InlineData(0, false)][InlineData(5, false)][InlineData(5, true)]
    public void GuiderAitherHealsThirtyFiveAndShieldsSixtyPercentOfCasterAttack(int rank, bool attackBuff)
    {
        var setup = attackBuff ? new[] { new Opening("hero", "AttackUp", 5000) } : Array.Empty<Opening>();
        var match = Encounter("c2018", rank: rank, openings: setup);
        var before = match.Snapshot;
        decimal attack = before.GetUnit("hero").Stats.Attack * (attackBuff ? 1.5m : 1m);
        var result = Use(match, "c2018.s2", "enemy");
        var damage = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
        Assert.Equal(EpicSevenCombatMath.Damage(attack, 300, before.GetUnit("hero").MaximumHealth,
            15000, 9000, 0, rank == 5 ? 4000 : 0, 0, damage.HitKind,
            before.GetUnit("hero").Stats.CritDamageBp), damage.Amount);
        foreach (string id in new[] { "hero", "ally", "other" })
        {
            var heal = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Healing && e.TargetId == id);
            var shield = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied &&
                e.TargetId == id && e.StatusKind == BattleStatusKind.Barrier);
            Assert.Equal(Scale(attack, 3500), heal.Amount);
            Assert.Equal(Scale(attack, 6000), shield.Status.Strength);
            Assert.Equal(2, shield.Status.RemainingTurns);
            Assert.Equal(before.GetUnit(id).CurrentHealth + heal.Amount, heal.RemainingHealth);
            Assert.True(damage.Sequence < heal.Sequence && heal.Sequence < shield.Sequence);
        }
        Assert.True(result.Events.Where(e => e.Kind == BattleFlowEventKind.Healing).Max(e => e.Sequence) <
            result.Events.Where(e => e.StatusKind == BattleStatusKind.Barrier).Min(e => e.Sequence));
    }

    [Fact]
    public void GuiderAitherStillShieldsAnUnhealableAllyWithoutInventingHealing()
    {
        var match = Encounter("c2018", openings: new[] { new Opening("ally", "Unhealable") });
        Assert.NotNull(match.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.Unhealable));
        int attack = match.Snapshot.GetUnit("hero").Stats.Attack;
        var result = Use(match, "c2018.s2", "enemy");
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Healing && e.TargetId == "ally");
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.EffectRejected &&
            e.TargetId == "ally" && e.EffectRejection == BattleEffectRejection.HealingPrevented);
        Assert.Equal(Scale(attack, 6000), result.Snapshot.GetUnit("ally").Barrier);
    }

    [Theory]
    [InlineData(true, 2)][InlineData(true, 3)][InlineData(false, 3)]
    public void GuiderAitherFindsTheHighestAttackLivingAllyIncludingHimself(bool casterHighest, int awakening)
    {
        var match = Encounter("c2018", awakening: awakening, allyAttack: casterHighest ? 1 : 100000,
            deadHighAttackAlly: true);
        string selected = casterHighest ? "hero" : "ally";
        var before = match.Snapshot;
        var result = Use(match, "c2018.s3", "enemy");
        var buff = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied &&
            e.StatusKind == BattleStatusKind.AttackUp);
        Assert.Equal(selected, buff.TargetId);
        Assert.Equal(2, buff.Status.RemainingTurns);
        Assert.Equal(5000, buff.Status.Strength);
        var boosts = result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero").ToArray();
        if (awakening < 3) Assert.Empty(boosts);
        else
        {
            var boost = Assert.Single(boosts);
            Assert.Equal(selected, boost.TargetId);
            Assert.Equal((selected == "hero" ? 0 : before.GetUnit(selected).ReadinessBp) + 5000, boost.Amount);
            Assert.True(buff.Sequence < boost.Sequence);
        }
        Assert.DoesNotContain(result.Events, e => e.TargetId == "dead" &&
            (e.Kind == BattleFlowEventKind.StatusApplied || e.Kind == BattleFlowEventKind.ReadinessChanged));
    }

    [Fact]
    public void GuiderAitherDispelsTheWholeBuffGroupAfterDamageAndBeforeBoostingHisAlly()
    {
        int successes = 0;
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var match = Encounter("c2018", seed: seed, openings: new[]
            {
                new Opening("enemy", "AttackUp", 5000), new Opening("enemy", "DefenseUp", 5000),
                new Opening("enemy", "CriticalChanceUp", 5000)
            });
            var result = Use(match, "c2018.s3", "enemy");
            var removed = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == "enemy").ToArray();
            Assert.Contains(removed.Length, new[] { 0, 3 });
            if (removed.Length == 0) continue;
            successes++;
            ulong damage = result.Events.Single(e => e.Kind == BattleFlowEventKind.Damage).Sequence;
            ulong buff = result.Events.Single(e => e.Kind == BattleFlowEventKind.StatusApplied &&
                e.TargetId == "hero" && e.StatusKind == BattleStatusKind.AttackUp).Sequence;
            Assert.All(removed, e => Assert.True(damage < e.Sequence && e.Sequence < buff));
        }
        Assert.True(successes > 0);
    }

    [Fact]
    public void GuiderAithersOnHitDispelDoesNotRemoveBuffsWhenTheAttackMisses()
    {
        var match = Encounter("c2018", openings: new[]
        {
            new Opening("enemy", "EvasionUp", 10000), new Opening("enemy", "AttackUp", 5000)
        });
        var result = Use(match, "c2018.s3", "enemy");
        Assert.Equal(BattleHitKind.Miss, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).HitKind);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == "enemy");
        Assert.NotNull(result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.AttackUp));
    }

    [Theory]
    [InlineData(0)][InlineData(300)][InlineData(10000)]
    public void WatcherSchuriUsesFullDefensePenetrationBeforeTheDamageFormula(int defense)
    {
        var match = Encounter("c2020", enemyDefense: defense);
        var actor = match.Snapshot.GetUnit("hero");
        var hit = Assert.Single(Use(match, "c2020.s3", "enemy").Events, e => e.Kind == BattleFlowEventKind.Damage);
        Assert.Equal(EpicSevenCombatMath.Damage(actor.Stats.Attack, 0, actor.MaximumHealth, 8000, 9500,
            0, 0, 0, hit.HitKind, actor.Stats.CritDamageBp), hit.Amount);
    }

    [Theory]
    [InlineData(2, 10000, true)][InlineData(3, 5000, false)][InlineData(3, 10000, true)]
    public void WatcherSchuriGainsExactlyFiftyPercentHitChanceOnlyAfterAwakening(int awakening, int evasion, bool missesPossible)
    {
        int misses = 0;
        for (ulong seed = 1; seed <= 32; seed++)
        {
            var match = Encounter("c2020", awakening: awakening, seed: seed,
                openings: new[] { new Opening("enemy", "EvasionUp", evasion) });
            var hit = Assert.Single(Use(match, "c2020.s3", "enemy").Events, e => e.Kind == BattleFlowEventKind.Damage);
            if (hit.HitKind == BattleHitKind.Miss) misses++;
        }
        if (!missesPossible) Assert.Equal(0, misses);
        else if (awakening == 2) Assert.Equal(32, misses);
        else Assert.InRange(misses, 1, 31);
    }

    [Theory]
    [InlineData(0, 8000)][InlineData(1, 8500)][InlineData(2, 9000)][InlineData(3, 10000)]
    public void AuxiliaryLotsRejectsSelfAndBoostsOnlyTheChosenOtherAlly(int rank, int boostBp)
    {
        var match = Encounter("c2031", rank: rank);
        var rejected = Submit(match, "c2031.s2", "hero");
        Assert.Equal(BattleCommandStatus.InvalidAction, rejected.Status);
        Assert.Equal(0UL, rejected.Snapshot.LastCommandSequence);
        int readiness = match.Snapshot.GetUnit("ally").ReadinessBp;
        var result = Use(match, "c2031.s2", "ally");
        var boost = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero");
        Assert.Equal("ally", boost.TargetId);
        Assert.Equal(readiness + boostBp, boost.Amount);
        Assert.Equal(5000, result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.AttackUp).Strength);
        Assert.DoesNotContain(result.Events, e => e.TargetId is "hero" or "other" &&
            (e.Kind == BattleFlowEventKind.StatusApplied || e.Kind == BattleFlowEventKind.ReadinessChanged));
    }

    [Theory]
    [InlineData(2, false)][InlineData(3, true)]
    public void AuxiliaryLotsAwakeningAddsTwentyPercentWeaknessExploitAfterTheReadinessBoost(int awakening, bool expected)
    {
        var result = Use(Encounter("c2031", awakening: awakening), "c2031.s2", "ally");
        var effect = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusApplied &&
            e.StatusKind?.ToString() == "WeaknessExploit").ToArray();
        Assert.Equal(expected ? 1 : 0, effect.Length);
        if (!expected) return;
        Assert.Equal("ally", effect[0].TargetId);
        Assert.Equal(2000, effect[0].Status.Strength);
        Assert.True(result.Events.Single(e => e.Kind == BattleFlowEventKind.ReadinessChanged &&
            e.SourceId == "hero").Sequence < effect[0].Sequence);
    }

    [Fact]
    public void FighterMayaUsesOneRollForOneDebuffRemovalAndTwoTurnDefenseBuff()
    {
        int successes = 0, failures = 0, fixtures = 0;
        for (ulong seed = 1; seed <= 64; seed++)
        {
            var match = Encounter("c2032", incoming: true, seed: seed, openings: Debuffs());
            Assert.Equal(2, match.Snapshot.GetUnit("hero").Statuses.Count);
            fixtures++;
            var result = Use(match, "probe.attack", "hero");
            var removed = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == "hero").ToArray();
            var defense = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusApplied &&
                e.TargetId == "hero" && e.StatusKind == BattleStatusKind.DefenseUp).ToArray();
            Assert.Equal(removed.Length, defense.Length);
            Assert.InRange(removed.Length, 0, 1);
            if (removed.Length == 0) { failures++; continue; }
            successes++;
            Assert.Equal(5000, defense[0].Status.Strength);
            Assert.Equal(2, defense[0].Status.RemainingTurns);
            Assert.True(result.Events.Single(e => e.Kind == BattleFlowEventKind.Damage).Sequence < removed[0].Sequence);
            Assert.True(removed[0].Sequence < defense[0].Sequence);
            Assert.Single(result.Snapshot.GetUnit("hero").Statuses, e =>
                e.Kind is BattleStatusKind.Unhealable or BattleStatusKind.DefenseDown);
        }
        Assert.InRange(fixtures, 30, 64);
        Assert.True(successes > 0 && failures > 0, $"successes={successes}, failures={failures}");
    }

    [Theory]
    [InlineData(2, 1)][InlineData(3, 2)]
    public void FighterMayaAwakeningRemovesTheOneTurnPassiveCooldown(int awakening, int activations)
    {
        var match = Encounter("c2032", awakening: awakening, rank: 5, incoming: true, openings: Debuffs());
        Assert.Equal(2, match.Snapshot.GetUnit("hero").Statuses.Count);
        var first = Use(match, "probe.attack", "hero");
        var second = Use(match, "probe.attack", "hero");
        Assert.Equal(activations, first.Events.Concat(second.Events).Count(e =>
            e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == "hero"));
        Assert.Equal(activations, first.Events.Concat(second.Events).Count(e =>
            e.Kind == BattleFlowEventKind.StatusApplied && e.TargetId == "hero" && e.StatusKind == BattleStatusKind.DefenseUp));
    }

    [Fact]
    public void FighterMayaStillGainsDefenseWhenThereIsNoDebuffToRemove()
    {
        var result = Use(Encounter("c2032", rank: 5, incoming: true), "probe.attack", "hero");
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == "hero");
        var defense = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied &&
            e.TargetId == "hero" && e.StatusKind == BattleStatusKind.DefenseUp);
        Assert.Equal(5000, defense.Status.Strength);
        Assert.Equal(2, defense.Status.RemainingTurns);
    }

    [Fact]
    public void FighterMayaDoesNotCleanseOrGainDefenseWhenOnlyAnotherAllyIsAttacked()
    {
        var match = Encounter("c2032", rank: 5, incoming: true, openings: Debuffs());
        var result = Use(match, "probe.attack", "ally");
        Assert.DoesNotContain(result.Events, e => e.TargetId == "hero" &&
            (e.Kind == BattleFlowEventKind.StatusRemoved || e.Kind == BattleFlowEventKind.StatusApplied));
    }

    [Fact]
    public void AssassinColisMaxPassiveAppliesAttackAtStartAndStealthAfterTheOwnAction()
    {
        var match = Encounter("c2033", rank: 4);
        var attack = Assert.Single(match.OpeningEvents, e => e.Kind == BattleFlowEventKind.StatusApplied &&
            e.TargetId == "hero" && e.StatusKind == BattleStatusKind.AttackUp);
        Assert.Equal(5000, attack.Status.Strength);
        Assert.Equal(1, attack.Status.RemainingTurns);
        Assert.Null(match.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Stealth));
        var result = Use(match, "c2033.s1", "enemy");
        var stealth = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied &&
            e.TargetId == "hero" && e.StatusKind == BattleStatusKind.Stealth);
        Assert.Equal(1, stealth.Status.RemainingTurns);
        Assert.True(result.Events.Single(e => e.Kind == BattleFlowEventKind.Damage).Sequence < stealth.Sequence);
        Assert.True(stealth.Sequence < result.Events.Single(e => e.Kind == BattleFlowEventKind.TurnEnded && e.SourceId == "hero").Sequence);
    }

    [Fact]
    public void AssassinColiDoesNotApplyHerOwnLifecycleBuffsDuringTheEnemyTurn()
    {
        var match = Encounter("c2033", rank: 4, incoming: true);
        Assert.Null(match.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp));
        Assert.Null(match.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Stealth));
        var result = Use(match, "probe.attack", "ally");
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied && e.TargetId == "hero");
    }

    [Fact]
    public void AssassinColiDoesNotGainEitherPassiveBuffWhileADebuffRemains()
    {
        var match = Encounter("c2033", rank: 4, openings: new[] { new Opening("hero", "Unhealable") });
        Assert.NotNull(match.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Unhealable));
        Assert.Null(match.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp));
        var result = Use(match, "c2033.s1", "enemy");
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied &&
            e.TargetId == "hero" && e.StatusKind is BattleStatusKind.AttackUp or BattleStatusKind.Stealth);
    }

    [Fact]
    public void AssassinColisBaseStartAndEndChancesAreIndependent()
    {
        var pairs = new HashSet<(bool Attack, bool Stealth)>();
        for (ulong seed = 1; seed <= 64; seed++)
        {
            var match = Encounter("c2033", seed: seed);
            bool attack = match.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp) != null;
            var result = Use(match, "c2033.s1", "enemy");
            bool stealth = result.Events.Any(e => e.Kind == BattleFlowEventKind.StatusApplied &&
                e.TargetId == "hero" && e.StatusKind == BattleStatusKind.Stealth);
            pairs.Add((attack, stealth));
        }
        Assert.Equal(4, pairs.Count);
    }

    [Theory]
    [InlineData(0, 1000)][InlineData(1, 1100)][InlineData(2, 1300)][InlineData(3, 1500)]
    public void GeneralPurrgisPushesEveryLivingAllyByTheSourceEnhancedAmountAfterBeingAttacked(int rank, int boostBp)
    {
        var match = Encounter("c2035", rank: rank, incoming: true, deadHighAttackAlly: true);
        var before = match.Snapshot;
        var result = Use(match, "probe.attack", "hero");
        var hit = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
        var boosts = result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero").ToArray();
        Assert.Equal(new[] { "ally", "hero", "other" }, boosts.Select(e => e.TargetId).OrderBy(id => id));
        foreach (var boost in boosts)
        {
            Assert.Equal(before.GetUnit(boost.TargetId).ReadinessBp + boostBp, boost.Amount);
            Assert.True(hit.Sequence < boost.Sequence);
        }
        Assert.DoesNotContain(boosts, e => e.TargetId == "dead");
    }

    [Fact]
    public void GeneralPurrgisDoesNotPushTheTeamWhenOnlyAnotherAllyIsAttacked()
    {
        var result = Use(Encounter("c2035", rank: 3, incoming: true), "probe.attack", "ally");
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero");
    }

    [Fact]
    public void GeneralPurrgisCannotPushARestrictedAllyButStillPushesTheOtherAllies()
    {
        var match = Encounter("c2035", rank: 3, incoming: true,
            openings: new[] { new Opening("ally", "Restrict") });
        Assert.NotNull(match.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.Restrict));
        var result = Use(match, "probe.attack", "hero");
        var boosts = result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "hero").ToArray();
        Assert.Equal(new[] { "hero", "other" }, boosts.Select(e => e.TargetId).OrderBy(id => id));
    }

    private sealed record Opening(string Target, string Status, int Value = 0);
    private static Opening[] Debuffs() => new[] { new Opening("hero", "Unhealable"), new Opening("hero", "DefenseDown", 7000) };
    private static int Scale(decimal number, int bp) => (int)Math.Round(number * bp / 10000m, MidpointRounding.AwayFromZero);

    private static BattleMatch Encounter(string hero, int awakening = 3, int rank = 0, ulong seed = 17,
        bool incoming = false, int allyAttack = 10, int enemyDefense = 300,
        bool deadHighAttackAlly = false, Opening[]? openings = null)
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        var data = JsonSerializer.Deserialize<BattleCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
        Assert.Equal(3, data.skills.Count(s => s.heroId == hero));
        data.skills = data.skills.Append(new BattleCatalogData.SkillRow
        {
            id = "probe.attack", slot = 1, target = "one_enemy", attackRateBp = 10000,
            powerBp = 10000, soulBurnKind = "none"
        }).ToArray();
        data.effects = data.effects.Append(new BattleCatalogData.EffectRow
        {
            id = "probe.attack.1", skillId = "probe.attack", order = 1, phase = "impact", operation = "damage",
            recipient = "targets", status = "none", chanceBp = 10000, condition = "none"
        }).ToArray();
        // Opening harmful effects may roll the innate 15% resistance. Install them through
        // a real nonattack preparation skill with ignore-resistance Soul Burn instead.
        var harmful = (openings ?? Array.Empty<Opening>()).Where(IsHarmful).GroupBy(o => o.Target).ToArray();
        foreach (var group in harmful)
        {
            string id = "fixture.prepare." + group.Key;
            data.skills = data.skills.Append(new BattleCatalogData.SkillRow
            {
                id = id, slot = 4, target = incoming ? "one_enemy" : "one_ally", soulBurnCost = 1,
                soulBurnKind = "ignore_resistance"
            }).ToArray();
            var statuses = group.ToArray();
            data.effects = data.effects.Concat(statuses.Select((status, index) => new BattleCatalogData.EffectRow
            {
                id = id + "." + (index + 1), skillId = id, order = index + 1, phase = "impact",
                operation = "apply_status", recipient = "targets", status = status.Status, chanceBp = 10000,
                turns = 60, value = status.Value, condition = "none"
            })).Append(new BattleCatalogData.EffectRow
            {
                id = id + ".extra", skillId = id, order = statuses.Length + 1, phase = "after_attack",
                operation = "grant_extra_turn", recipient = "self", status = "none", chanceBp = 10000, condition = "none"
            }).ToArray();
        }
        var prepareIds = harmful.Select(group => "fixture.prepare." + group.Key).ToArray();
        var heroSkills = new List<string> { hero + ".s1", hero + ".s2", hero + ".s3" };
        if (!incoming) heroSkills.AddRange(prepareIds);
        AddOpening(heroSkills, "hero");
        var actor = BattleUnit.CreateHero("hero", new HeroDefinition(hero, hero, BattleElement.Light, "mage", "cancer",
            new BattleUnitForm("normal", hero, heroSkills), new HeroGrowthPreset("fixture", 4, 60000, 900000, 60000,
                incoming ? 100000 : 500000), Enumerable.Range(1, 6).Select(n => new HeroAwakeningStep(n, 0, 0))),
            new BattleSlot(BattleSide.Ally, 1), 60, 6, awakening);
        actor.ApplyDamage(10000);
        BattleUnit Other(string id, BattleSide side, int slot, int attack, int speed, int defense = 300)
        {
            var skills = new List<string> { "probe.attack" };
            if (incoming && id == "enemy") skills.AddRange(prepareIds);
            AddOpening(skills, id);
            var unit = BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, BattleElement.Fire,
                new BattleUnitForm("normal", id, skills)), new BattleSlot(side, slot), 60, MonsterRank.Normal,
                new BattleStats(attack, 500000, defense, speed));
            if (side == BattleSide.Ally) unit.ApplyDamage(10000);
            return unit;
        }
        var units = new List<BattleUnit>
        {
            actor, Other("ally", BattleSide.Ally, 2, allyAttack, 1), Other("other", BattleSide.Ally, 3, 1, 1),
            Other("enemy", BattleSide.Enemy, 1, 1000, incoming ? 1000 : 499, enemyDefense)
        };
        if (deadHighAttackAlly)
        {
            var dead = Other("dead", BattleSide.Ally, 4, 1000000, 1);
            dead.ApplyDamage(dead.CurrentHealth);
            units.Add(dead);
        }
        var match = new BattleMatch("batch02-mechanics", BattlePreviewFactory.RulesVersion, seed,
            new BattleFormation(units), new BattleSkillResolver(data,
                enhancementRank: (_, skill) => skill.StartsWith(hero + ".", StringComparison.Ordinal)
                    ? Math.Min(rank, data.enhancements.Count(e => e.skillId == skill)) : 0,
                randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0, initialAllySoul: 20, initialEnemySoul: 20));
        Assert.Equal(incoming ? "enemy" : "hero", match.Snapshot.CurrentActorId);
        foreach (var group in harmful)
        {
            Use(match, "fixture.prepare." + group.Key, group.Key, burn: true);
            foreach (var status in group)
                Assert.NotNull(match.Snapshot.GetUnit(group.Key).GetStatus(Enum.Parse<BattleStatusKind>(status.Status)));
            Assert.Equal(incoming ? "enemy" : "hero", match.Snapshot.CurrentActorId);
        }
        return match;

        void AddOpening(List<string> ids, string unit)
        {
            var statuses = (openings ?? Array.Empty<Opening>()).Where(o => o.Target == unit && !IsHarmful(o)).ToArray();
            if (statuses.Length == 0) return;
            string id = "fixture.opening." + unit;
            ids.Add(id);
            data.skills = data.skills.Append(new BattleCatalogData.SkillRow { id = id, slot = 4, target = "passive" }).ToArray();
            data.effects = data.effects.Concat(statuses.Select((status, index) => new BattleCatalogData.EffectRow
            {
                id = id + "." + (index + 1), skillId = id, order = index + 1, phase = "battle_start",
                operation = "apply_status", recipient = "self", status = status.Status, chanceBp = 10000,
                turns = 60, value = status.Value, condition = "none"
            })).ToArray();
        }
    }

    private static bool IsHarmful(Opening status) => status.Status is "Unhealable" or "DefenseDown" or "Restrict";

    private static BattleCommandResult Submit(BattleMatch match, string skill, string? target, bool burn = false)
    {
        var state = match.Snapshot;
        ulong next = state.LastCommandSequence + 1;
        return match.Submit(new BattleSkillCommand(state.BattleId, state.RulesVersion, next, "mechanics-" + next,
            state.CurrentActorId, skill, target!, burn));
    }

    private static BattleCommandResult Use(BattleMatch match, string skill, string? target, bool burn = false)
    {
        var result = Submit(match, skill, target, burn);
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        return result;
    }
}

