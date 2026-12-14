using AstralOath.Shared.Battle;
using Xunit;
using static BattleBatch04PrimitivesTests;
using static BattleBatch06MechanicsTests;

public sealed class BattleB10LacerationTests
{
    [Fact]
    public void AttackDamageIncreasesAndActualHealthLossBecomesPermanentInjury()
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("Laceration", out _));
        var normal = Hit(false);
        var affected = Hit(true);
        int amount = Assert.Single(affected.Events, row => row.Kind == BattleFlowEventKind.Damage).Amount;
        int original = Assert.Single(normal.Events, row => row.Kind == BattleFlowEventKind.Damage).Amount;
        // The engine rounds once after all damage multipliers, rather than rounding the control hit twice.
        Assert.InRange(amount, original * 11500L / 10000, original * 11500L / 10000 + 1);
        Assert.Equal(amount, Assert.Single(affected.Events, row => row.Kind == BattleFlowEventKind.InjuryApplied).Amount);
        Assert.Equal(amount, affected.Snapshot.GetUnit("enemy").InjuryAmount);
        Assert.Equal(normal.Snapshot.GetUnit("enemy").MaximumHealth - amount, affected.Snapshot.GetUnit("enemy").MaximumHealth);
    }

    [Theory]
    [InlineData("Barrier")]
    [InlineData("Invincible")]
    public void AbsorbedDamageDoesNotCauseInjury(string protection)
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("Laceration", out _));
        var result = Hit(true, protection: protection);
        Assert.DoesNotContain(result.Events, row => row.Kind == BattleFlowEventKind.InjuryApplied);
        Assert.Equal(0, result.Snapshot.GetUnit("enemy").InjuryAmount);
    }

    [Fact]
    public void MonstersCannotReceiveTheHeroOnlyStatusOrItsDamageAmplification()
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("Laceration", out var kind));
        var result = Hit(true, hero: false);
        var normal = Hit(false, hero: false);
        Assert.Null(result.Snapshot.GetUnit("enemy").GetStatus(kind));
        Assert.Equal(Assert.Single(normal.Events, row => row.Kind == BattleFlowEventKind.Damage).Amount,
            Assert.Single(result.Events, row => row.Kind == BattleFlowEventKind.Damage).Amount);
        Assert.DoesNotContain(result.Events, row => row.Kind == BattleFlowEventKind.InjuryApplied);
    }

    [Fact]
    public void CleanseRemovesTheDebuffButCannotRestoreTheLostMaximumHealth()
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("Laceration", out var kind));
        var result = Hit(true, cleanseAndHeal: true);
        var target = result.Snapshot.GetUnit("enemy");
        Assert.Null(target.GetStatus(kind));
        Assert.True(target.InjuryAmount > 0);
        Assert.Equal(target.MaximumHealth, target.CurrentHealth);
    }

    [Fact]
    public void InjuryNeverExceedsHalfThePermanentMaximumHealth()
    {
        Assert.True(Enum.TryParse<BattleStatusKind>("Laceration", out _));
        var result = Hit(true, lethal: true);
        var target = result.Snapshot.GetUnit("enemy");
        Assert.Equal(target.Stats.MaxHealth / 2, target.InjuryAmount);
    }

    private static BattleCommandResult Hit(bool affected, bool hero = true, string? protection = null,
        bool cleanseAndHeal = false, bool lethal = false)
    {
        var skill = S("hero.s1", 1, "one_enemy", true);
        skill.attackRateBp = lethal ? 1000000 : 2000;
        skill.casterHealthHealBp = 10000;
        var effects = new List<BattleCatalogData.EffectRow> { E(skill.id, 1, "impact", "damage") };
        if (cleanseAndHeal)
        {
            effects.Add(E(skill.id, 2, "after_hit", "cleanse_all"));
            effects.Add(E(skill.id, 3, "after_attack", "heal"));
        }
        var data = D([skill], effects.ToArray());
        if (affected) Opening(data, "enemy", "Laceration", 3, 1500);
        var match = Match(data, enemyHero: hero);
        if (protection != null) BattleB08RulesTests.Seed(match, "enemy", Enum.Parse<BattleStatusKind>(protection), 3, protection == "Barrier" ? 100000 : 0);
        return Use(match, skill.id, "enemy");
    }
}
