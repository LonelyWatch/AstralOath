using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch04SupportTests
{
    [Theory]
    [InlineData(0UL, 0, true, false)]
    [InlineData(5UL, 0, true, true)]
    [InlineData(0UL, 3, true, true)]
    [InlineData(5UL, 3, true, true)]
    [InlineData(0UL, 3, false, false)]
    [InlineData(5UL, 0, false, false)]
    public void HelgaCriticalExtensionRollsItsActualChanceAndAwakening(ulong seed, int awakening,
        bool critical, bool extended)
    {
        var attack = S("hero.s1", 1, "one_enemy", damage: true);
        attack.alwaysCritical = critical;
        var setup = S("hero.prepare", 2, "all_allies");
        var plain = E(attack.id, 3, "after_attack", "extend_buffs", "allies", 1);
        plain.chanceBp = 5000; plain.condition = "attack_critical_unawakened";
        var awakened = E(attack.id, 4, "after_attack", "extend_buffs", "allies", 1);
        awakened.condition = "attack_critical_after_skill_awakening";
        var effects = new List<BattleCatalogData.EffectRow>
        {
            E(attack.id, 1, "impact", "damage"), plain, awakened,
            E(setup.id, 1, "impact", "apply_status", "targets", 5000, "AttackUp", 3),
            E(setup.id, 2, "impact", "apply_status", "targets", 5000, "DefenseUp", 3),
            E(setup.id, 3, "after_attack", "grant_extra_turn", "self")
        };
        if (!critical) effects.Add(E(attack.id, 2, "impact", "normal_hit_only", "self", 1));
        var match = Match(Data(attack, setup, effects), seed, awakening);
        Use(match, setup.id);
        Assert.Equal("hero", match.Snapshot.CurrentActorId);
        Assert.Equal(3, match.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp).RemainingTurns);
        Assert.Equal(3, match.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.DefenseUp).RemainingTurns);
        var result = Use(match, attack.id, "enemy");
        Assert.Equal(critical, Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage).HitKind == BattleHitKind.Critical);
        // Command2 has a fresh deterministic stream. Seed0 first5000bp roll=5679;
        // seed5=3063. Both buffs on one recipient share the same effect check.
        foreach (var kind in new[] { BattleStatusKind.AttackUp, BattleStatusKind.DefenseUp })
        {
            var raised = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusDurationChanged &&
                e.TargetId == "hero" && e.StatusKind == kind && e.Status!.RemainingTurns == 4).ToArray();
            Assert.Equal(extended ? 1 : 0, raised.Length);
            Assert.Equal(extended ? 3 : 2, result.Snapshot.GetUnit("hero").GetStatus(kind).RemainingTurns);
        }
        if (awakening >= 3 && critical)
            Assert.All(new[] { BattleStatusKind.AttackUp, BattleStatusKind.DefenseUp }, kind =>
                Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.StatusDurationChanged &&
                    e.TargetId == "ally" && e.StatusKind == kind && e.Status!.RemainingTurns == 4));
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.StatusDurationChanged && e.TargetId == "enemy");
    }

    [Fact]
    public void RikorisReducesEveryAlliedDebuffInstanceBeforeDamageAndKeepsBuffs()
    {
        var attack = S("hero.s1", 1, "one_enemy", damage: true); attack.alwaysCritical = true;
        var setup = S("hero.prepare", 2, "all_allies"); setup.soulBurnKind = "ignore_resistance"; setup.soulBurnCost = 1;
        var effects = new List<BattleCatalogData.EffectRow>
        {
            E(attack.id, 1, "before_attack", "reduce_debuff_durations", "allies", 1),
            E(attack.id, 2, "impact", "damage"),
            E(setup.id, 1, "impact", "apply_status", "targets", 5000, "AttackDown", 1),
            E(setup.id, 2, "impact", "apply_status", "targets", 3000, "SpeedDown", 3),
            E(setup.id, 3, "impact", "apply_status", "targets", 500, "Poison", 2),
            E(setup.id, 4, "impact", "apply_status", "targets", 500, "Poison", 4),
            E(setup.id, 5, "impact", "apply_status", "targets", 5000, "DefenseUp", 3),
            E(setup.id, 6, "after_attack", "grant_extra_turn", "self")
        };
        var match = Match(Data(attack, setup, effects), 17, 0);
        var prepared = Use(match, setup.id, soulBurn: true);
        Assert.DoesNotContain(prepared.Events, e => e.Kind == BattleFlowEventKind.EffectRejected);
        Assert.Equal("hero", match.Snapshot.CurrentActorId);
        var before = new[] { "hero", "ally" }.ToDictionary(id => id, id => match.Snapshot.GetUnit(id).Statuses.ToArray());
        foreach (string id in before.Keys)
        {
            var poisons = before[id].Where(s => s.Kind == BattleStatusKind.Poison).ToArray();
            Assert.Equal(2, poisons.Length);
            Assert.Equal(2, poisons.Select(s => s.InstanceId).Distinct().Count());
            Assert.Equal(1, Assert.Single(before[id], s => s.Kind == BattleStatusKind.AttackDown).RemainingTurns);
            Assert.Equal(3, Assert.Single(before[id], s => s.Kind == BattleStatusKind.DefenseUp).RemainingTurns);
        }
        var result = Use(match, attack.id, "enemy");
        var damage = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "enemy");
        var prefix = result.Events.Where(e => e.Sequence < damage.Sequence).ToArray();
        foreach (string id in before.Keys)
        foreach (var status in before[id].Where(s => s.Kind != BattleStatusKind.DefenseUp))
        {
            if (status.RemainingTurns == 1)
                Assert.Contains(prefix, e => e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == id &&
                    e.StatusKind == status.Kind && e.Status!.InstanceId == status.InstanceId);
            else
                Assert.Contains(prefix, e => e.Kind == BattleFlowEventKind.StatusDurationChanged && e.TargetId == id &&
                    e.StatusKind == status.Kind && e.Status!.InstanceId == status.InstanceId && e.Status.RemainingTurns == status.RemainingTurns - 1);
        }
        Assert.DoesNotContain(prefix, e => (e.Kind == BattleFlowEventKind.StatusRemoved || e.Kind == BattleFlowEventKind.StatusDurationChanged) &&
            e.StatusKind == BattleStatusKind.DefenseUp);
        Assert.Equal(3, result.Snapshot.GetUnit("ally").GetStatus(BattleStatusKind.DefenseUp).RemainingTurns);
        Assert.DoesNotContain(prefix, e => e.TargetId == "enemy" &&
            (e.Kind == BattleFlowEventKind.StatusRemoved || e.Kind == BattleFlowEventKind.StatusDurationChanged));
    }

    [Theory]
    [InlineData(0UL, false, false)]
    [InlineData(5UL, false, true)]
    [InlineData(0UL, true, true)]
    [InlineData(5UL, true, true)]
    public void RikorisSpeedAndNotSpeedChanceConditionsAreMutuallyExclusive(ulong seed, bool speed, bool applied)
    {
        var attack = S("hero.s1", 1, "one_enemy", damage: true); attack.alwaysCritical = true;
        attack.soulBurnKind = "ignore_resistance"; attack.soulBurnCost = 1;
        var setup = S("hero.prepare", 2, "self");
        var slow = E(attack.id, 2, "after_hit", "apply_status", "targets", 5000, "HitChanceDown", 2);
        slow.chanceBp = 5000; slow.condition = "caster_not_speed_buffed";
        var fast = E(attack.id, 3, "after_hit", "apply_status", "targets", 5000, "HitChanceDown", 2);
        fast.chanceBp = 7500; fast.condition = "caster_speed_buffed";
        var effects = new List<BattleCatalogData.EffectRow>
        {
            E(attack.id, 1, "impact", "damage"), slow, fast,
            E(setup.id, 2, "after_attack", "grant_extra_turn", "self")
        };
        if (speed) effects.Add(E(setup.id, 1, "impact", "apply_status", "self", 3000, "SpeedUp", 3));
        var match = Match(Data(attack, setup, effects), seed, 0);
        Use(match, setup.id);
        Assert.Equal(speed, match.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.SpeedUp) != null);
        var result = Use(match, attack.id, "enemy", soulBurn: true);
        Assert.Equal(applied ? 1 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.StatusApplied &&
            e.TargetId == "enemy" && e.StatusKind == BattleStatusKind.HitChanceDown));
        // ChanceFailed is intentionally silent; real resistance/immunity would emit rejection.
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.EffectRejected &&
            e.TargetId == "enemy" && e.StatusKind == BattleStatusKind.HitChanceDown);
    }

    private static BattleCatalogData.SkillRow S(string id, int slot, string target, bool damage = false) => new()
    {
        id = id, heroId = id.Split('.')[0], slot = slot, target = target, soulBurnKind = "none",
        attackRateBp = damage ? 10000 : null, powerBp = damage ? 10000 : null, presentationId = id + ".graph"
    };
    private static BattleCatalogData.EffectRow E(string id, int order, string phase, string operation,
        string recipient = "targets", int value = 0, string status = "none", int turns = 0) => new()
    {
        id = id + "." + order, skillId = id, order = order, phase = phase, operation = operation,
        recipient = recipient, value = value, status = status, turns = turns, chanceBp = 10000,
        condition = "none", chanceBonusStatus = "none"
    };
    private static BattleCatalogData Data(BattleCatalogData.SkillRow attack, BattleCatalogData.SkillRow prepare,
        IEnumerable<BattleCatalogData.EffectRow> effects)
    {
        var wait = S("enemy.s1", 1, "self"); var allyWait = S("ally.s1", 1, "self");
        return new BattleCatalogData
        {
            schemaVersion = 2, skills = new[] { attack, prepare, wait, allyWait }, enhancements = [],
            effects = effects.Concat(new[] { E(wait.id, 1, "impact", "readiness", "self"), E(allyWait.id, 1, "impact", "readiness", "self") })
                .GroupBy(effect => effect.skillId).SelectMany(group => group.OrderBy(effect => effect.order)
                    .Select((effect, index) =>
                    {
                        effect.order = index + 1;
                        effect.id = effect.skillId + "." + effect.order;
                        return effect;
                    })).ToArray()
        };
    }
    private static BattleMatch Match(BattleCatalogData data, ulong seed, int awakening)
    {
        var ids = data.skills.Where(s => s.heroId == "hero").Select(s => s.id);
        var hero = BattleUnit.CreateHero("hero", new HeroDefinition("hero", "hero", BattleElement.Dark, "warrior", "aries",
            new BattleUnitForm("normal", "hero", ids), new HeroGrowthPreset("fixture.hero", 3, 60000, 900000, 60000, 501000),
            Enumerable.Range(1, 6).Select(n => new HeroAwakeningStep(n, 0, 0))), new BattleSlot(BattleSide.Ally, 1), 60, 6, awakening);
        BattleUnit Other(string id, BattleSide side) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", id, new[] { id + ".s1" })),
            new BattleSlot(side, id == "ally" ? 2 : 1), 60, MonsterRank.Normal, new BattleStats(1000, 5000000, 300, 1));
        return new BattleMatch("batch04-support", BattlePreviewFactory.RulesVersion, seed,
            new BattleFormation(new[] { hero, Other("ally", BattleSide.Ally), Other("enemy", BattleSide.Enemy) }),
            new BattleSkillResolver(data, randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0, initialAllySoul: 20));
    }
    private static BattleCommandResult Use(BattleMatch match, string skill, string? target = null, bool soulBurn = false)
    {
        var s = match.Snapshot; ulong sequence = s.LastCommandSequence + 1;
        var result = match.Submit(new BattleSkillCommand(s.BattleId, s.RulesVersion, sequence,
            "support-" + sequence, s.CurrentActorId, skill, target!, soulBurn));
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        return result;
    }
}
