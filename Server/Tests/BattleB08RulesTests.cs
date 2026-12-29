using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06PrimitivesTests;
using static BattleBatch06MechanicsTests;

public sealed class BattleB08RulesTests
{
    [Fact]
    public void SharedTransferPreservesOnlyTheInstancesRejectedByEveryTargetsResistance()
    {
        bool observedPartialResistance = false;
        for (ulong seed = 1; seed <= 64; ++seed)
        {
            var skill = S("hero.s1", 1, "two_enemies", true);
            var data = D([skill], [E(skill.id, 1, "impact", "damage"),
                E(skill.id, 2, "after_hit", "transfer_debuff_shared", value: 2)]);
            var match = F(data, seed: seed, otherEnemies: 1);
            Seed(match, "hero", BattleStatusKind.AttackDown, 3, 500);
            Seed(match, "hero", BattleStatusKind.DefenseDown, 2, 7000);
            var result = Act(match, skill.id, "enemy");
            foreach (var kind in new[] { BattleStatusKind.AttackDown, BattleStatusKind.DefenseDown })
            {
                bool first = result.Snapshot.GetUnit("enemy").GetStatus(kind) != null;
                bool second = result.Snapshot.GetUnit("other0").GetStatus(kind) != null;
                observedPartialResistance |= first != second;
                Assert.Equal(!(first || second), result.Snapshot.GetUnit("hero").GetStatus(kind) != null);
            }
        }
        Assert.True(observedPartialResistance);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    public void FullCapturedTransferSupportsAllSentinelAndExplicitCount(int maximum)
    {
        var skill = S("hero.s3", 3, "all_enemies", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_attack", maximum == 0 ? "transfer_debuff_after_attack" : "transfer_debuff_all", value: maximum), E(skill.id, 4, "after_attack", "cleanse_all", "self")]);
        var match = F(data, otherEnemies: 1);
        Seed(match, "hero", BattleStatusKind.AttackDown, 3, 5000);
        Seed(match, "hero", BattleStatusKind.Unhealable, 2);
        var result = Act(match, skill.id);
        foreach (var id in new[] { "enemy", "other0" })
        {
            Assert.NotNull(result.Snapshot.GetUnit(id).GetStatus(BattleStatusKind.AttackDown));
            Assert.NotNull(result.Snapshot.GetUnit(id).GetStatus(BattleStatusKind.Unhealable));
        }
        Assert.Empty(result.Snapshot.GetUnit("hero").Statuses);
    }

    /// <summary>验证三种技能转移减益均按目标检查闪避，命中后仍检查免疫和抗性。</summary>
    /// <param name="operation">string，转移减益的配置操作。</param>
    /// <param name="defense">BattleStatusKind，目标拥有的防御增益。</param>
    /// <param name="reason">BattleEffectRejection，预期的拒绝原因。</param>
    /// <returns>void，无返回值，由断言验证状态及拒绝事件。</returns>
    [Theory]
    [InlineData("transfer_debuff_after_attack", BattleStatusKind.EvasionUp, BattleEffectRejection.Missed)]
    [InlineData("transfer_debuff_after_attack", BattleStatusKind.Immunity, BattleEffectRejection.Blocked)]
    [InlineData("transfer_debuff_after_attack", BattleStatusKind.EffectResistanceUp, BattleEffectRejection.Resisted)]
    [InlineData("transfer_debuff_all", BattleStatusKind.EvasionUp, BattleEffectRejection.Missed)]
    [InlineData("transfer_debuff_shared", BattleStatusKind.EvasionUp, BattleEffectRejection.Missed)]
    public void PostAttackTransferChecksEvasionImmunityAndResistance(string operation, BattleStatusKind defense, BattleEffectRejection reason)
    {
        var skill = S("hero.s3", 3, "one_enemy", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "after_attack", operation, value: operation == "transfer_debuff_after_attack" ? 0 : 2)]);
        var match = F(data);
        Seed(match, "hero", BattleStatusKind.Unhealable, 3);
        Seed(match, "enemy", defense, 2, defense == BattleStatusKind.EffectResistanceUp ? 20000 : 10000);
        var result = Act(match, skill.id, "enemy");
        Assert.Null(result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Unhealable));
        Assert.NotNull(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Unhealable));
        Assert.Single(result.Events, e => e.TargetId == "enemy" && e.StatusKind == BattleStatusKind.Unhealable &&
            e.Kind == BattleFlowEventKind.EffectRejected && e.EffectRejection == reason);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TeamStealCopiesTwoOriginalBuffsToAllAlliesAndKeepsOrdinaryStealSelfOnly(bool team)
    {
        var skill = S("hero.s2", 2, "one_enemy", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"),
            E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_hit", team ? "steal_buff_team" : "steal_buff", value: 2)]);
        Opening(data, "enemy", "AttackUp", 3, 5000);
        Opening(data, "enemy", "DefenseUp", 2, 6000);
        Opening(data, "enemy", "SpeedUp", 4, 3000);
        var result = Act(F(data, allies: 2), skill.id, "enemy");
        Assert.Null(result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.AttackUp));
        Assert.Null(result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.DefenseUp));
        Assert.NotNull(result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.SpeedUp));
        var received = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusApplied && e.SourceId == "hero").ToArray();
        Assert.Equal(team ? 6 : 2, received.Length);
        foreach (var id in team ? new[] { "hero", "ally0", "ally1" } : new[] { "hero" })
        {
            Assert.Contains(received, e => e.TargetId == id && e.StatusKind == BattleStatusKind.AttackUp && e.Status!.Strength == 5000 && e.Status.RemainingTurns == 3);
            Assert.Contains(received, e => e.TargetId == id && e.StatusKind == BattleStatusKind.DefenseUp && e.Status!.Strength == 6000 && e.Status.RemainingTurns == 2);
        }
    }

    [Fact]
    public void TeamStealStillRespectsUnbuffablePerAlly()
    {
        var skill = S("hero.s2", 2, "one_enemy", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_hit", "steal_buff_team", value: 2)]);
        Opening(data, "enemy", "AttackUp", 3, 5000);
        var match = F(data, allies: 2);
        Seed(match, "ally0", BattleStatusKind.Unbuffable, 3);
        var result = Act(match, skill.id, "enemy");
        Assert.Null(result.Snapshot.GetUnit("ally0").GetStatus(BattleStatusKind.AttackUp));
        Assert.NotNull(result.Snapshot.GetUnit("ally1").GetStatus(BattleStatusKind.AttackUp));
        Assert.NotNull(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackUp));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForcedMissOverridesSleepAndGuaranteedCriticalButOnlySpecialRowsApplyDebuffs(bool sleeping)
    {
        var skill = S("hero.s3", 3, "one_enemy", true);
        skill.alwaysCritical = true;
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "forced_miss", "self", 1),
            E(skill.id, 3, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 4, "after_hit", "apply_status_on_miss", status: "AttackDown", turns: 2, value: 5000),
            E(skill.id, 5, "after_hit", "apply_status_on_miss", status: "SpeedDown", turns: 2, value: 3000),
            E(skill.id, 6, "after_hit", "apply_status_on_miss", status: "HitChanceDown", turns: 2, value: 5000),
            E(skill.id, 7, "after_hit", "apply_status", status: "Unhealable", turns: 2)]);
        var match = F(data);
        if (sleeping) Seed(match, "enemy", BattleStatusKind.Sleep, 3);
        var result = Act(match, skill.id, "enemy");
        var damage = Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage);
        Assert.Equal(BattleHitKind.Miss, damage.HitKind);
        Assert.Equal(EpicSevenCombatMath.Damage(1000, 0, 10000, 10000, 10000, 0, 0, 0, BattleHitKind.Miss, 15000), damage.Amount);
        foreach (var kind in new[] { BattleStatusKind.AttackDown, BattleStatusKind.SpeedDown, BattleStatusKind.HitChanceDown })
            Assert.NotNull(result.Snapshot.GetUnit("enemy").GetStatus(kind));
        Assert.Null(result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.Unhealable));
    }

    [Theory]
    [InlineData(false, 0, true)]
    [InlineData(false, 20000, false)]
    [InlineData(true, 0, false)]
    public void DebuffOnMissKeepsResistanceAndImmunity(bool immunity, int resistance, bool canApply)
    {
        bool applied = false;
        for (ulong seed = 1; seed <= 24; ++seed)
        {
            var skill = S("hero.s3", 3, "one_enemy", true);
            var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "forced_miss", "self", 1),
                E(skill.id, 3, "after_hit", "apply_status_on_miss", status: "AttackDown", turns: 2, value: 5000)]);
            if (immunity) Opening(data, "enemy", "Immunity", 3);
            var result = Act(Fixture(data, seed, resistance), skill.id, "enemy");
            applied |= result.Snapshot.GetUnit("enemy").GetStatus(BattleStatusKind.AttackDown) != null;
        }
        Assert.Equal(canApply, applied);
    }

    [Fact]
    public void MobileExtensionKeepsStunAndSleepButExtendsSilenceAndRestrict()
    {
        var skill = S("hero.s2", 2, "one_enemy", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_hit", "apply_status", status: "Sleep", turns: 2),
            E(skill.id, 4, "after_hit", "extend_mobile_debuffs", value: 1)]);
        var match = F(data);
        Seed(match, "enemy", BattleStatusKind.Stun, 2);
        Seed(match, "enemy", BattleStatusKind.Silence, 2);
        Seed(match, "enemy", BattleStatusKind.Restrict, 2);
        var enemy = Act(match, skill.id, "enemy").Snapshot.GetUnit("enemy");
        Assert.Equal(2, enemy.GetStatus(BattleStatusKind.Stun)!.RemainingTurns);
        Assert.Equal(2, enemy.GetStatus(BattleStatusKind.Sleep)!.RemainingTurns);
        Assert.Equal(3, enemy.GetStatus(BattleStatusKind.Silence)!.RemainingTurns);
        Assert.Equal(3, enemy.GetStatus(BattleStatusKind.Restrict)!.RemainingTurns);
    }

    [Theory]
    [InlineData("Stun", false)]
    [InlineData("Sleep", false)]
    [InlineData("HitChanceDown", false)]
    [InlineData("Silence", true)]
    [InlineData("AttackDown", true)]
    public void NamedStatusImmunityBlocksExactlyTheThreeConfiguredStatuses(string status, bool expected)
    {
        var skill = S("hero.s1", 1, "one_enemy", true);
        var passive = S("enemy.s2", 2, "passive");
        var data = D([skill, passive], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_hit", "apply_status", status: status, turns: 2),
            E(passive.id, 1, "passive", "status_immunity", "self", status: "Stun"),
            E(passive.id, 2, "passive", "status_immunity", "self", status: "Sleep"),
            E(passive.id, 3, "passive", "status_immunity", "self", status: "HitChanceDown")]);
        var enemy = Act(F(data), skill.id, "enemy").Snapshot.GetUnit("enemy");
        Assert.Equal(expected, enemy.Statuses.Any(s => s.Kind.ToString() == status));
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void UnbuffedFactIsCapturedBeforeStealingNotAfterRemoval(bool buffed, bool reduced)
    {
        var skill = S("hero.s2", 2, "one_enemy", true);
        skill.cooldownTurns = 4;
        var lower = E(skill.id, 4, "after_hit", "reduce_caster_cooldown", "targets", 2);
        lower.condition = "recipient_started_unbuffed";
        // The condition must refer to the selected attacked target, not the recipient self.
        lower.recipient = "targets";
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_hit", "steal_buff", value: 2), lower]);
        if (buffed) Opening(data, "enemy", "AttackUp", 3, 5000);
        var result = Act(F(data), skill.id, "enemy");
        Assert.Equal(reduced ? 1 : 3, result.Snapshot.GetUnit("hero").GetCooldown(skill.id));
    }

    [Theory]
    [InlineData(false, false, 2)]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 0)]
    public void CapturedTransferOffersTheSameTwoInstancesToBothTargetsThenRemovesOnlyAcceptedOnes(
        bool firstImmune, bool secondImmune, int acceptingTargets)
    {
        var skill = S("hero.s1", 1, "two_enemies", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_hit", "transfer_debuff_shared", value: 2)]);
        if (firstImmune) Opening(data, "enemy", "Immunity", 3);
        if (secondImmune) Opening(data, "other0", "Immunity", 3);
        var match = F(data, otherEnemies: 1);
        Seed(match, "hero", BattleStatusKind.AttackDown, 3, 500);
        Seed(match, "hero", BattleStatusKind.DefenseDown, 2, 7000);
        Seed(match, "hero", BattleStatusKind.Unhealable, 4);
        var result = Act(match, skill.id, "enemy");
        foreach (var id in new[] { "enemy", "other0" })
        {
            bool accepts = id == "enemy" ? !firstImmune : !secondImmune;
            Assert.Equal(accepts, result.Snapshot.GetUnit(id).GetStatus(BattleStatusKind.AttackDown) != null);
            Assert.Equal(accepts, result.Snapshot.GetUnit(id).GetStatus(BattleStatusKind.DefenseDown) != null);
        }
        Assert.Equal(acceptingTargets > 0 ? 2 : 0, result.Events.Count(e => e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == "hero"));
        Assert.Equal(acceptingTargets == 0, result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.AttackDown) != null);
        Assert.NotNull(result.Snapshot.GetUnit("hero").GetStatus(BattleStatusKind.Unhealable));
        if (acceptingTargets > 0)
            Assert.True(result.Events.Last(e => e.Kind == BattleFlowEventKind.StatusApplied && e.SourceId == "hero").Sequence <
                result.Events.First(e => e.Kind == BattleFlowEventKind.StatusRemoved && e.TargetId == "hero").Sequence);
    }

    [Fact]
    public void CapturedTransferDoesNotRemoveANewInstanceAddedDuringTheCast()
    {
        var skill = S("hero.s1", 1, "two_enemies", true);
        var data = D([skill], [E(skill.id, 1, "impact", "damage"), E(skill.id, 2, "impact", "ignore_resistance", "self", 1),
            E(skill.id, 3, "after_attack", "apply_status", "self", 400, "Bleed", 4),
            E(skill.id, 4, "after_attack", "transfer_debuff_shared", value: 2)]);
        var match = F(data, otherEnemies: 1);
        Seed(match, "hero", BattleStatusKind.Bleed, 3, 100);
        Seed(match, "hero", BattleStatusKind.Bleed, 3, 200);
        var before = match.Snapshot.GetUnit("hero").Statuses.Where(s => s.Kind == BattleStatusKind.Bleed).Select(s => s.InstanceId).ToArray();
        Assert.Equal(2, before.Length);
        var result = Act(match, skill.id, "enemy");
        var retained = Assert.Single(result.Snapshot.GetUnit("hero").Statuses, s => s.Kind == BattleStatusKind.Bleed);
        Assert.DoesNotContain(retained.InstanceId, before);
        foreach (var id in new[] { "enemy", "other0" })
            Assert.Equal(2, result.Snapshot.GetUnit(id).Statuses.Count(s => s.Kind == BattleStatusKind.Bleed));
    }

    internal static void Seed(BattleMatch match, string id, BattleStatusKind kind, int turns, int strength = 0, string? source = null)
    {
        // Explicit fixture state only: the mechanism under test still runs through Submit and typed changes.
        var byId = (System.Collections.IDictionary)typeof(BattleMatch).GetField("byId", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(match)!;
        var state = byId[id]!;
        var statuses = (List<BattleStatusSnapshot>)state.GetType().GetProperty("Statuses")!.GetValue(state)!;
        ulong instance = (ulong)match.Snapshot.Units.Sum(u => u.Statuses.Count) + 100;
        var status = (BattleStatusSnapshot)Activator.CreateInstance(typeof(BattleStatusSnapshot), System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic,
            null, [kind, turns, strength, source ?? id, instance], null)!;
        statuses.Add(status);
        var snapshot = typeof(BattleMatch).GetMethod("Capture", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(match, null);
        typeof(BattleMatch).GetProperty("Snapshot")!.SetValue(match, snapshot);
        Assert.Contains(match.Snapshot.GetUnit(id).Statuses, s => s.InstanceId == instance && s.Kind == kind);
    }

    private static BattleMatch Fixture(BattleCatalogData data, ulong seed, int resistance)
    {
        BattleUnit U(string id, BattleSide side, int speed) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", id,
                data.skills.Where(s => s.heroId == id).Select(s => s.id).DefaultIfEmpty(data.skills[0].id))),
            new BattleSlot(side, 1), 60, MonsterRank.Normal,
            new BattleStats(1000, 20000, 0, speed, effectResistanceBp: resistance));
        return new BattleMatch("b08-rules", BattlePreviewFactory.RulesVersion, seed,
            new BattleFormation([U("hero", BattleSide.Ally, 501), U("enemy", BattleSide.Enemy, 1)]),
            new BattleSkillResolver(data, randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0));
    }
}
