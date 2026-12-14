using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleB08RulesTests;
using static BattleB11ReactionTests;

public sealed class BattleB14PhantomTests
{
    private static (BattleMatch Match, BattleAiPolicy Policy) Encounter()
    {
        var basic = S("caster.s1", 1, "one_enemy", true);
        var seal = S("caster.s2", 2, "all_enemies");
        var cleanse = S("caster.s3", 3, "all_enemies");
        var passive = S("phantom.s2", 2, "passive");
        var data = D([basic, seal, cleanse, passive], [
            E(basic.id, 1, "impact", "damage"),
            E(seal.id, 1, "impact", "apply_status_unresistable", "targets", 0, "Seal", 2),
            E(cleanse.id, 1, "impact", "cleanse", "targets", 1),
            E(passive.id, 1, "battle_start", "apply_status", "self", 0, "Phantom", 1)
        ]);
        BattleUnit Monster(string id, BattleSide side, int position, int speed) =>
            BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, BattleElement.Dark,
                new BattleUnitForm("normal", id, [basic.id, seal.id, cleanse.id])),
                new BattleSlot(side, position), 60, MonsterRank.Normal, new BattleStats(100, 50000, 300, speed));
        var phantom = BattleUnit.CreateHero("phantom",
            new HeroDefinition("phantom", "phantom", BattleElement.Dark, "mage", "taurus",
                new BattleUnitForm("normal", "phantom", [basic.id, passive.id]),
                new HeroGrowthPreset("fixture", 5, 50000, 500000, 50000, 10000), []),
            new BattleSlot(BattleSide.Enemy, 1), 60, 6, 0);
        var match = new BattleMatch("phantom", BattlePreviewFactory.RulesVersion, 37,
            new BattleFormation([Monster("caster", BattleSide.Ally, 1, 500), phantom,
                Monster("other", BattleSide.Enemy, 2, 1)]),
            new BattleSkillResolver(data, randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0));
        return (match, new BattleAiPolicy(data));
    }

    [Fact]
    public void SealedPhantomAllowsDirectAttackAndCleanseRestoresOriginalProtection()
    {
        var (match, policy) = Encounter();
        Seed(match, "phantom", BattleStatusKind.DeathGrowth, 1, 700);
        var start = match.Snapshot.GetUnit("phantom");
        var instance = start.GetStatus(BattleStatusKind.Phantom).InstanceId;
        Assert.False(policy.CanSelectTarget(match.Snapshot, "caster.s1", "phantom"));
        Cast(match, "caster.s2");
        Assert.NotNull(match.Snapshot.GetUnit("phantom").GetStatus(BattleStatusKind.Seal));
        Assert.True(policy.CanSelectTarget(match.Snapshot, "caster.s1", "phantom"));
        Cast(match, "caster.s1", "phantom");
        Cast(match, "caster.s3");
        var restored = match.Snapshot.GetUnit("phantom");
        Assert.Null(restored.GetStatus(BattleStatusKind.Seal));
        Assert.Equal(instance, restored.GetStatus(BattleStatusKind.Phantom).InstanceId);
        Assert.Equal(700, restored.GetStatus(BattleStatusKind.DeathGrowth).Strength);
        Assert.False(policy.CanSelectTarget(match.Snapshot, "caster.s1", "phantom"));
        Assert.Equal(BattleCommandStatus.InvalidAction, SubmitAttack(match, "phantom"));
    }

    [Fact]
    public void SealDoesNotDisableAnIndependentStealthBuff()
    {
        var (match, policy) = Encounter();
        Seed(match, "phantom", BattleStatusKind.Stealth, 2);
        Cast(match, "caster.s2");
        Assert.NotNull(match.Snapshot.GetUnit("phantom").GetStatus(BattleStatusKind.Seal));
        Assert.False(policy.CanSelectTarget(match.Snapshot, "caster.s1", "phantom"));
        Assert.Equal(BattleCommandStatus.InvalidAction, SubmitAttack(match, "phantom"));
        Assert.True(policy.CanSelectTarget(match.Snapshot, "caster.s1", "other"));
    }

    [Fact]
    public void SealedPhantomCountsAsExposedForTheOtherStealthedAlly()
    {
        var (match, policy) = Encounter();
        Seed(match, "other", BattleStatusKind.Stealth, 2);
        Assert.True(policy.CanSelectTarget(match.Snapshot, "caster.s1", "phantom"));
        Assert.True(policy.CanSelectTarget(match.Snapshot, "caster.s1", "other"));
        Cast(match, "caster.s2");
        Assert.True(policy.CanSelectTarget(match.Snapshot, "caster.s1", "phantom"));
        Assert.False(policy.CanSelectTarget(match.Snapshot, "caster.s1", "other"));
        Assert.Equal("phantom", policy.ChooseTarget(match.Snapshot, "caster.s1").TargetId);
        Assert.Equal(BattleCommandStatus.InvalidAction, SubmitAttack(match, "other"));
        Cast(match, "caster.s3");
        Assert.True(policy.CanSelectTarget(match.Snapshot, "caster.s1", "other"));
    }

    private static BattleCommandStatus SubmitAttack(BattleMatch match, string target)
    {
        var s = match.Snapshot;
        return match.Submit(new BattleSkillCommand(s.BattleId, s.RulesVersion, s.LastCommandSequence + 1,
            "explicit", s.CurrentActorId, "caster.s1", target)).Status;
    }
}
