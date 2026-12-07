using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch06PrimitivesTests;

public sealed class MaidGuardTests
{
    [Theory]
    [InlineData(0, BattleMode.Pvp, true, 2500)]
    [InlineData(1, BattleMode.Pvp, true, 2500)]
    [InlineData(7, BattleMode.Pvp, true, 2500)]
    [InlineData(0, BattleMode.Pve, true, 5000)]
    [InlineData(7, BattleMode.Pve, true, 5000)]
    [InlineData(0, BattleMode.Pvp, false, 5000)]
    [InlineData(7, BattleMode.Pvp, false, 5000)]
    public void FixedAdditionalDamageGuardDoesNotReadTheHealingEnhancement(
        int rank, BattleMode mode, bool sourceHero, int expected)
    {
        var data = Catalog();
        var match = Encounter(data, rank, mode, sourceHero);
        var result = Act(match, "c1060.s3");
        Assert.Equal(expected, ExtraDamage(result, "schniel"));
    }

    [Theory]
    [InlineData(0, 12000)]
    [InlineData(1, 12600)]
    [InlineData(7, 18000)]
    public void TurnStartHealingStillUsesItsAbsoluteMaximumHealthRate(int rank, int expected)
    {
        var match = Encounter(Catalog(), rank, BattleMode.Pvp, maidFirst: true);
        Assert.Equal("maid", match.Snapshot.CurrentActorId);
        var heals = match.OpeningEvents.Where(e => e.Kind == BattleFlowEventKind.Healing && e.SourceId == "maid").ToArray();
        Assert.Equal(new[] { "maid", "guard" }, heals.Select(e => e.TargetId));
        Assert.All(heals, e => Assert.Equal(expected, e.Amount));
        Assert.Equal(10000 + expected, match.Snapshot.GetUnit("maid").CurrentHealth);
        Assert.Equal(20000 + expected, match.Snapshot.GetUnit("guard").CurrentHealth);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void FrostbiteKeepsTheSeparateAdditionalDamageGuard(int rank)
    {
        var data = Catalog();
        BattleBatch06MechanicsTests.Opening(data, "c1001", "Frostbite", 3);
        var match = Encounter(data, rank, BattleMode.Pvp);
        Assert.NotNull(match.Snapshot.GetUnit("guard").GetStatus(BattleStatusKind.Frostbite));
        var result = Act(match, "c1060.s3");
        Assert.Equal(2500, ExtraDamage(result, "schniel"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void OneAttackKeepsItsCapturedGuardAndTheNextAttackLosesIt(int rank)
    {
        var match = Encounter(Catalog(), rank, BattleMode.Pvp, dyingMaid: true, twoAttackers: true);
        var first = Act(match, "c1060.s3");
        var guardDamage = Assert.Single(first.Events, e => e.Kind == BattleFlowEventKind.Damage &&
            e.SourceId == "schniel" && e.TargetId == "guard" && e.HitKind == BattleHitKind.None);
        var maidDeath = Assert.Single(first.Events, e => e.Kind == BattleFlowEventKind.UnitDefeated && e.TargetId == "maid");
        Assert.True(maidDeath.Sequence < guardDamage.Sequence);
        Assert.Equal(2500, guardDamage.Amount);
        Assert.False(first.Snapshot.GetUnit("maid").IsAlive);
        Assert.Equal("next", first.Snapshot.CurrentActorId);

        var second = Act(match, "c1060.s3");
        Assert.Equal(5000, ExtraDamage(second, "next"));
    }

    private static BattleCatalogData Catalog()
    {
        var data = BattleBatch02Tests.Catalog();
        Assert.Single(data.heroes, row => row.id == "c2049");
        var source = Assert.Single(data.effects, row => row.skillId == "c2049.s2" && row.operation == "additional_damage_reduction");
        Assert.Equal(5000, source.value);
        Assert.Equal("battle_pvp", source.condition);
        Assert.Equal(1200, Assert.Single(data.skills, row => row.id == "c2049.s2").casterHealthHealBp);
        var enhancement = data.enhancements.Where(row => row.skillId == "c2049.s2").ToArray();
        Assert.Equal(7, enhancement.Length);
        Assert.All(enhancement, row => Assert.Equal("passive_stat_bp", row.kind));
        Assert.Equal(600, enhancement.Sum(row => row.value));
        Assert.Equal(5000, Assert.Single(data.effects,
            row => row.skillId == "c1060.s3" && row.operation == "fixed_damage" && row.condition == "caster_not_indomitable").value);
        return data;
    }

    private static int ExtraDamage(BattleCommandResult result, string source) =>
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.Damage && e.SourceId == source &&
            e.TargetId == "guard" && e.HitKind == BattleHitKind.None).Amount;

    private static BattleMatch Encounter(BattleCatalogData data, int rank, BattleMode mode,
        bool sourceHero = true, bool maidFirst = false, bool dyingMaid = false, bool twoAttackers = false)
    {
        // Original catalog skills/effects/ranks are unchanged. Controlled combat stats keep
        // the damage-channel assertions independent of gear, incidental criticals and death caps.
        BattleUnit Unit(string id, string heroId, BattleSide side, int slot, int speed, bool hero)
        {
            var row = Assert.Single(data.heroes, row => row.id == heroId);
            var form = new BattleUnitForm(row.variant, heroId,
                data.skills.Where(s => s.heroId == heroId && !s.hidden).OrderBy(s => s.slot).Select(s => s.id));
            var position = new BattleSlot(side, slot);
            if (!hero)
                return BattleUnit.CreateMonster(id, new MonsterDefinition(heroId, row.nameKey, BattleElement.Ice, form),
                    position, 60, MonsterRank.Normal, new BattleStats(907, 100000, 700, speed, 0, 15000));
            var element = heroId == "c2049" ? BattleElement.Light : heroId == "c1060" ? BattleElement.Ice : BattleElement.Fire;
            var definition = new HeroDefinition(heroId, row.nameKey, element, row.heroClass, row.zodiac, form,
                new HeroGrowthPreset("maid-guard-fixture", 3, 60000, 3463204, 60000, speed * 1000),
                Enumerable.Range(1, 6).Select(i => new HeroAwakeningStep(i, 0, 0)));
            var unit = BattleUnit.CreateHero(id, definition, position, 60, 6, 0);
            Assert.Equal(100000, unit.Stats.MaxHealth);
            return unit;
        }
        var maid = Unit("maid", "c2049", BattleSide.Ally, 1, maidFirst ? 501 : 1, true);
        var guard = Unit("guard", "c1001", BattleSide.Ally, 2, 1, true);
        if (maidFirst) { maid.ApplyDamage(90000); guard.ApplyDamage(80000); }
        else if (dyingMaid) maid.ApplyDamage(99990);
        var units = new List<BattleUnit> { maid, guard,
            Unit("schniel", "c1060", BattleSide.Enemy, 1, maidFirst ? 1 : 501, sourceHero) };
        if (twoAttackers) units.Add(Unit("next", "c1060", BattleSide.Enemy, 2, 500, sourceHero));
        return new BattleMatch("maid-guard-catalog", BattlePreviewFactory.RulesVersion, 17, new BattleFormation(units),
            new BattleSkillResolver(data, enhancementRank: (actor, key) => actor == "maid" && key == "c2049.s2" ? rank : 0,
                randomDualChanceBp: 0), new BattleFlowRules(openingReadinessMaxBp: 0, mode: mode));
    }
}
