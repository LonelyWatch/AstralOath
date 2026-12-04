using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleBatch03GuardTests
{
    // Primitive fixtures deliberately use existing catalog/ordinary Submit, so a missing
    // B03 hero row cannot masquerade as a gameplay failure.
    private const string Attack = "guard.fixture.attack";
    private const string Passive = "guard.fixture.passive";
    private const string Wait = "guard.fixture.wait";

    [Theory]
    [InlineData(0, 3000)][InlineData(1, 3200)][InlineData(2, 3500)]
    [InlineData(3, 4000)][InlineData(4, 4500)][InlineData(5, 5000)]
    public void CriticalReflectionUsesEachNativeRankThroughSubmit(int rank, int rate)
    {
        var match = ReflectEncounter(rank: rank);
        int health = match.Snapshot.GetUnit("attacker").CurrentHealth;
        var result = Use(match, Attack, "guard");
        var hit = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard");
        Assert.Equal(BattleHitKind.Critical, hit.HitKind);
        var reflection = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "attacker");
        int expected = Scale(hit.Amount, rate);
        Assert.True(expected > 0);
        Assert.Equal(expected, reflection.Amount);
        Assert.Equal(health - expected, reflection.RemainingHealth);
        Assert.Equal(reflection.RemainingHealth, result.Snapshot.GetUnit("attacker").CurrentHealth);
        Assert.Equal("guard", reflection.SourceId);
        Assert.Equal(BattleHitKind.None, reflection.HitKind);
        Assert.True(hit.Sequence < reflection.Sequence);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void NormalMissAndInvincibleHitsDoNotReflect(bool critical, bool evasion, bool invincible)
    {
        var match = ReflectEncounter(critical: critical, evasion: evasion, invincible: invincible);
        int health = match.Snapshot.GetUnit("attacker").CurrentHealth;
        var result = Use(match, Attack, "guard");
        var hit = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard");
        if (evasion) Assert.Equal(BattleHitKind.Miss, hit.HitKind);
        else if (!critical) Assert.NotEqual(BattleHitKind.Critical, hit.HitKind);
        if (invincible) Assert.Equal(0, hit.Amount);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "attacker");
        Assert.Equal(health, result.Snapshot.GetUnit("attacker").CurrentHealth);
    }

    [Fact]
    public void ReflectedNoneHitDoesNotRecursivelyReflectOrStartAnotherAction()
    {
        var result = Use(ReflectEncounter(reflectOnAttacker: true), Attack, "guard");
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard");
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "attacker");
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Action &&
            e.Origin != BattleActionOrigin.Primary);
    }

    // User confirmed that damage received includes shield absorption and is capped at own MaxHP.
    [Fact]
    public void ReflectionUsesReceivedDamageIncludingAbsorptionAndCapsAtOwnMaximumHealth()
    {
        var match = ReflectEncounter(rank: 5, attack: 100000, maximumHealth: 1000, barrier: 1000000);
        int beforeHealth = match.Snapshot.GetUnit("guard").CurrentHealth;
        int beforeBarrier = match.Snapshot.GetUnit("guard").Barrier;
        Assert.Equal(1000, beforeHealth);
        Assert.Equal(1000000, beforeBarrier);
        Assert.Equal(100000, match.Snapshot.GetUnit("attacker").Stats.Attack);
        Assert.Equal(10000, match.Snapshot.GetUnit("attacker").Stats.CritChanceBp);
        var result = Use(match, Attack, "guard");
        var hit = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard");
        var absorbed = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.BarrierAbsorbed && e.TargetId == "guard");
        // Flow damage is actual HP loss; the received-damage primitive also includes shield absorption.
        int received = hit.Amount + absorbed.Amount;
        Assert.True(received > 2 * beforeHealth);
        Assert.Equal(0, hit.Amount);
        Assert.Equal(beforeHealth, result.Snapshot.GetUnit("guard").CurrentHealth);
        Assert.Equal(beforeBarrier - absorbed.Amount, result.Snapshot.GetUnit("guard").Barrier);
        Assert.Equal(beforeHealth, Assert.Single(result.Events,
            e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "attacker").Amount);
    }

    [Theory]
    [InlineData(0, 1500)][InlineData(1, 1600)][InlineData(2, 1800)][InlineData(3, 2000)]
    public void OtherAllySingleAttackBoostsOnlyTheGuardByItsNativeRank(int rank, int rate)
    {
        var match = EscortEncounter(rank: rank);
        var before = match.Snapshot;
        var result = Use(match, Attack, "ward");
        var boost = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "guard");
        Assert.Equal("guard", boost.TargetId);
        Assert.Equal(before.GetUnit("guard").ReadinessBp + rate, boost.Amount);
        Assert.True(result.Events.Single(e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "ward").Sequence < boost.Sequence);
    }

    [Theory]
    [InlineData("guard", false, false)]
    [InlineData("ward", true, false)]
    [InlineData("ward", false, true)]
    public void SelfAoeAndNonAttackDamageDoNotGiveSingleAllyReadiness(string target, bool aoe, bool fixedDamage)
    {
        var match = EscortEncounter(aoe: aoe, fixedDamage: fixedDamage);
        var result = Use(match, Attack, aoe ? null : target);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == target);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.SourceId == "guard");
    }

    [Fact]
    public void EscortSharesExactlyFortyPercentOfAnOrdinaryAlliesHit()
    {
        var match = EscortEncounter();
        var before = match.Snapshot;
        var result = Use(match, Attack, "ward");
        var ward = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "ward");
        var guard = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard");
        int raw = RawDamage(before, "ward", ward.HitKind);
        int shared = Scale(raw, 4000);
        Assert.Equal(raw - shared, ward.Amount);
        Assert.Equal(shared, guard.Amount);
        Assert.Equal(before.GetUnit("ward").CurrentHealth - ward.Amount, ward.RemainingHealth);
        Assert.Equal(before.GetUnit("guard").CurrentHealth - guard.Amount, guard.RemainingHealth);
    }

    [Fact]
    public void EscortAndAuriusUseTheMaximumShareInsteadOfAddingRates()
    {
        var match = EscortEncounter(aurius: true);
        var before = match.Snapshot;
        var result = Use(match, Attack, "ward");
        int raw = RawDamage(before, "ward", result.Events.Single(e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "ward").HitKind);
        int shared = Scale(raw, 4000);
        Assert.Equal(raw - shared, Assert.Single(result.Events,
            e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "ward").Amount);
        Assert.Equal(shared, Assert.Single(result.Events,
            e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard").Amount);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "aurius");
    }

    [Fact]
    public void AGuardDoesNotShareItsOwnDirectHitBackToItself()
    {
        var match = EscortEncounter();
        var before = match.Snapshot;
        var result = Use(match, Attack, "guard");
        int raw = RawDamage(before, "guard", result.Events.Single(e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard").HitKind);
        Assert.Equal(raw, Assert.Single(result.Events,
            e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "guard").Amount);
        Assert.DoesNotContain(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "ward");
    }

    [Fact]
    public void AnAlreadyDeadGuardCannotShareOrGainReadiness()
    {
        var match = EscortEncounter(deadGuard: true);
        Assert.False(match.Snapshot.GetUnit("guard").IsAlive);
        var before = match.Snapshot;
        var result = Use(match, Attack, "ward");
        int raw = RawDamage(before, "ward", result.Events.Single(e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "ward").HitKind);
        Assert.Equal(raw, Assert.Single(result.Events,
            e => e.Kind == BattleFlowEventKind.Damage && e.TargetId == "ward").Amount);
        Assert.DoesNotContain(result.Events, e => e.TargetId == "guard" &&
            e.Kind is BattleFlowEventKind.Damage or BattleFlowEventKind.ReadinessChanged);
    }

    [Fact]
    public void EscortExistsForOneTurnAtBattleStartAndRefreshesOnTheGuardsOwnTurnEnd()
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("Escort", out var escort), "Escort must be an actual status kind.");
        var match = EscortEncounter(guardFirst: true);
        Assert.Equal("guard", match.Snapshot.CurrentActorId);
        var initial = match.Snapshot.GetUnit("guard").GetStatus(escort);
        Assert.NotNull(initial);
        Assert.Equal(4000, initial.Strength);
        Assert.Equal(1, initial.RemainingTurns);
        var result = Use(match, Wait, "guard");
        var refreshed = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied &&
            e.SourceId == "guard" && e.TargetId == "guard" && e.StatusKind == escort);
        Assert.Equal(4000, refreshed.Status.Strength);
        Assert.Equal(1, refreshed.Status.RemainingTurns);
        Assert.Equal(1, result.Snapshot.GetUnit("guard").GetStatus(escort)!.RemainingTurns);
    }

    private static BattleMatch ReflectEncounter(int rank = 0, bool critical = true, bool evasion = false,
        bool invincible = false, bool reflectOnAttacker = false, int attack = 1000,
        int maximumHealth = 100000, int barrier = 0)
    {
        var data = Catalog();
        AddAttack(data, false, false);
        AddSkill(data, Passive, "passive", Effect(Passive, 1, "passive", "reflect_on_critical", value: 3000));
        int[] increases = [200, 300, 500, 500, 500];
        AddEnhancements(data, Passive, increases);
        var guardSkills = new List<string> { Attack, Passive };
        if (evasion) AddOpening(data, guardSkills, "evasion", "EvasionUp", 10000);
        if (invincible) AddOpening(data, guardSkills, "invincible", "Invincible", 1);
        if (barrier > 0) AddOpening(data, guardSkills, "barrier", "Barrier", barrier, maximumHealth);
        var actorSkills = new List<string> { Attack };
        if (reflectOnAttacker) AddOpening(data, actorSkills, "reflect", "Reflect", 10000);
        return Make(data,
            [Monster("attacker", BattleSide.Ally, 1, actorSkills, attack, 500000, 1000, critical ? 10000 : 0),
             Monster("guard", BattleSide.Enemy, 1, guardSkills, 1, maximumHealth, 1, 0)], rank);
    }

    private static BattleMatch EscortEncounter(int rank = 0, bool aoe = false, bool fixedDamage = false,
        bool aurius = false, bool deadGuard = false, bool guardFirst = false)
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("Escort", out _), "Escort must be an actual status kind.");
        var data = Catalog();
        AddAttack(data, aoe, fixedDamage);
        AddSkill(data, Wait, "self", Effect(Wait, 1, "impact", "apply_status", status: "Immunity", turns: 1, value: 1));
        AddSkill(data, Passive, "passive",
            Effect(Passive, 1, "battle_start", "apply_status", status: "Escort", turns: 1, value: 4000),
            Effect(Passive, 2, "turn_end", "apply_status", status: "Escort", turns: 1, value: 4000),
            Effect(Passive, 3, "after_ally_damaged", "readiness_single_ally", value: 1500));
        AddEnhancements(data, Passive, [100, 200, 200]);
        var guardian = Monster("guard", BattleSide.Enemy, 1, [Attack, Wait, Passive], 1, 100000,
            guardFirst ? 2000 : 1, 0);
        if (deadGuard) guardian.ApplyDamage(guardian.CurrentHealth);
        var units = new List<BattleUnit>
        {
            Monster("attacker", BattleSide.Ally, 1, [Attack], 1000, 500000, 1000, 0),
            guardian,
            Monster("ward", BattleSide.Enemy, 2, [Attack], 1, 100000, 1, 0)
        };
        if (aurius)
        {
            using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.ArtifactCatalog")!;
            var source = JsonSerializer.Deserialize<ArtifactCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
            var artifact = new ArtifactCatalog(source).Templates.Single(a => a.Effect == "aurius");
            units.Add(BattleUnit.CreateHero("aurius", new HeroDefinition("aurius", "aurius", BattleElement.Dark,
                "knight", "libra", new BattleUnitForm("normal", "aurius", [Attack]),
                new HeroGrowthPreset("fixture", 4, 60000, 900000, 60000, 1000),
                Enumerable.Range(1, 6).Select(n => new HeroAwakeningStep(n, 0, 0))),
                new BattleSlot(BattleSide.Enemy, 3), 60, 6, 6, artifact));
        }
        return Make(data, units, rank);
    }

    private static BattleCatalogData Catalog()
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        return JsonSerializer.Deserialize<BattleCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
    }

    private static BattleMatch Make(BattleCatalogData data, IEnumerable<BattleUnit> units, int rank) =>
        new("batch03-guard", BattlePreviewFactory.RulesVersion, 14, new BattleFormation(units),
            new BattleSkillResolver(data, enhancementRank: (_, skill) => skill == Passive ? rank : 0,
                randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0));

    private static BattleUnit Monster(string id, BattleSide side, int slot, IEnumerable<string> skills,
        int attack, int health, int speed, int critical) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", id, skills)),
            new BattleSlot(side, slot), 60, MonsterRank.Normal, new BattleStats(attack, health, 0, speed, critical));

    private static void AddAttack(BattleCatalogData data, bool aoe, bool fixedDamage) =>
        AddSkill(data, Attack, aoe ? "all_enemies" : "one_enemy",
            Effect(Attack, 1, "impact", fixedDamage ? "fixed_damage" : "damage", "targets", value: fixedDamage ? 1000 : 0));

    private static void AddSkill(BattleCatalogData data, string id, string target, params BattleCatalogData.EffectRow[] effects)
    {
        data.skills = data.skills.Append(new BattleCatalogData.SkillRow
        {
            id = id, slot = target == "passive" ? 2 : 1, target = target,
            attackRateBp = 10000, powerBp = 10000, soulBurnKind = "none"
        }).ToArray();
        data.effects = data.effects.Concat(effects).ToArray();
    }

    private static BattleCatalogData.EffectRow Effect(string skill, int order, string phase, string operation,
        string recipient = "self", string status = "none", int turns = 0, int value = 0) => new()
        {
            id = skill + "." + order, skillId = skill, order = order, phase = phase,
            operation = operation, recipient = recipient, status = status, chanceBp = 10000,
            turns = turns, value = value, condition = "none"
        };

    private static void AddOpening(BattleCatalogData data, List<string> skillIds, string suffix, string status, int value, int maximumHealth = 100000)
    {
        string id = "guard.fixture.opening." + suffix;
        skillIds.Add(id);
        AddSkill(data, id, "passive", Effect(id, 1, "battle_start", "apply_status", status: status, turns: 60, value: status == "Barrier" ? 0 : value));
        if (status == "Barrier")
            data.skills.Single(row => row.id == id).casterHealthBarrierBp = checked((int)((long)value * 10000 / maximumHealth));
    }

    private static void AddEnhancements(BattleCatalogData data, string skill, int[] values) =>
        data.enhancements = data.enhancements.Concat(values.Select((value, index) => new BattleCatalogData.EnhancementRow
        {
            skillId = skill, step = index + 1,
            kind = "passive_stat_bp", value = value
        })).ToArray();

    private static int RawDamage(BattleSnapshot snapshot, string target, BattleHitKind hit) => EpicSevenCombatMath.Damage(
        snapshot.GetUnit("attacker").Stats.Attack, snapshot.GetUnit(target).Stats.Defense,
        snapshot.GetUnit("attacker").MaximumHealth, 10000, 10000, 0, 0, 0,
        hit, snapshot.GetUnit("attacker").Stats.CritDamageBp);

    private static int Scale(int amount, int basisPoints) => (int)Math.Round((decimal)amount * basisPoints / 10000, MidpointRounding.AwayFromZero);

    private static BattleCommandResult Use(BattleMatch match, string skill, string? target)
    {
        var state = match.Snapshot;
        ulong sequence = state.LastCommandSequence + 1;
        var result = match.Submit(new BattleSkillCommand(state.BattleId, state.RulesVersion, sequence,
            "guard-command-" + sequence, state.CurrentActorId, skill, target!));
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        return result;
    }
}
