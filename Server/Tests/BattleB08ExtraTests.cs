using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;

public sealed class BattleB08ExtraTests
{
    [Fact]
    public void DualAttackRomanticCancelGrantsTheHelpersOwnExtraTurnAndPersistsResource()
    {
        var lead = S("lead.s1", 1, "one_enemy", true);
        var basic = S("hero.s1", 1, "one_enemy", true); basic.resourceGain = 20;
        var helper = S("hero.s2", 2, "passive");
        var data = D([lead, basic, helper], [E(lead.id, 1, "impact", "damage"), E(basic.id, 1, "impact", "damage"),
            E(basic.id, 2, "after_attack", "romantic_cancel", "self"), E(helper.id, 1, "passive", "passive_dual_chance", "self", 10000)]);
        var match = Form(new BattleSkillResolver(data, randomDualChanceBp: 0));
        var s = match.Snapshot;
        var result = match.Submit(new BattleSkillCommand(s.BattleId, s.RulesVersion, 1, "dual", "lead", lead.id, "enemy"));
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Action && e.SourceId == "hero" && e.Origin == BattleActionOrigin.DualAttack);
        Assert.Equal("hero", Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ExtraTurnGranted).SourceId);
        Assert.Equal("hero", result.Snapshot.CurrentActorId);
        Assert.Equal(0, result.Snapshot.GetUnit("hero").Resource!.Amount);
    }

    [Theory]
    [InlineData("enemy", false)]
    [InlineData("missing", false)]
    [InlineData("hero", true)]
    public void ExtraTurnStillRejectsHostileUnknownAndDeadSources(string source, bool dead)
    {
        var match = Form(new ExtraResolver(source), dead);
        var s = match.Snapshot;
        var result = match.Submit(new BattleSkillCommand(s.BattleId, s.RulesVersion, 1, "bad", "lead", "lead.s1", "enemy"));
        Assert.Equal(BattleCommandStatus.InvalidResolution, result.Status);
        Assert.Equal(0UL, result.Snapshot.LastCommandSequence);
        Assert.Equal("lead", result.Snapshot.CurrentActorId);
    }

    private static BattleMatch Form(IBattleActionResolver resolver, bool dead = false)
    {
        BattleUnit Monster(string id, BattleSide side, int slot, int speed) => BattleUnit.CreateMonster(id,
            new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", id, [id + ".s1"])),
            new BattleSlot(side, slot), 60, MonsterRank.Normal, new BattleStats(1000, 5000000, 0, speed));
        var hero = BattleUnit.CreateHero("hero", new HeroDefinition("hero", "hero", BattleElement.Dark, "warrior", "leo",
            new BattleUnitForm("normal", "hero", ["hero.s1", "hero.s2"]),
            new HeroGrowthPreset("b08.extra", 3, 60000, 900000, 60000, 1000), Array.Empty<HeroAwakeningStep>(),
            new BattleResourceDefinition(BattleResourceKind.FightingSpirit, 100, openingGain: 80)),
            new BattleSlot(BattleSide.Ally, 2), 60, 6, 0);
        if (dead) hero.ApplyDamage(hero.Stats.MaxHealth);
        return new BattleMatch("b08-extra", BattlePreviewFactory.RulesVersion, 17,
            new BattleFormation([Monster("lead", BattleSide.Ally, 1, 501), hero, Monster("enemy", BattleSide.Enemy, 1, 1)]),
            resolver, new BattleFlowRules(openingReadinessMaxBp: 0));
    }

    private sealed class ExtraResolver(string source) : IBattleActionResolver
    {
        public bool TryResolve(BattleActionContext context, BattleSkillCommand command, BattleRandom random, out BattleActionResolution resolution)
        {
            resolution = new BattleActionResolution([BattleChange.ExtraTurn(source)]);
            return true;
        }
    }
}
