using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleReadinessResistanceTests
{
    [Theory]
    [InlineData(-5000, 8000, 0, 0, -1000)]
    [InlineData(-5004, 8000, 0, 0, -1000)]
    [InlineData(-5000, 8000, 2000, 0, 0)]
    [InlineData(-5000, 8000, 3500, 0, 0)]
    [InlineData(2000, 8000, 2000, 0, 2000)]
    [InlineData(-5000, 3000, 500, 6000, -2000)]
    [InlineData(-5000, 7000, 1000, 6000, -1000)]
    [InlineData(-1, 1, 0, 0, 0)]
    [InlineData(0, 8000, 0, 0, 0)]
    [InlineData(int.MinValue, 9999, 0, 0, -214748)]
    public void ReadinessUsesHighestEffectiveResistanceAndTruncatesTowardZero(
        int delta, int rate, int bonus, int second, int expected)
    {
        var (before, result) = Apply(delta, rate, bonus, second);
        var moves = result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == Ward).ToArray();
        Assert.Equal(expected == 0 ? 1 : 2, moves.Length);
        Assert.Equal(before + Fill, moves[0].Amount);
        if (expected != 0) Assert.Equal(expected, moves[1].Amount - moves[0].Amount);
    }

    [Theory]
    [InlineData(0, -5000)]
    [InlineData(8000, -1000)]
    public void SilenceImmunityRejectsSilenceButDoesNotBlockAReadinessReduction(int share, int expected)
    {
        var (_, result) = Apply(-5000, share, 0, 0, silence: true);
        Assert.DoesNotContain(result.Snapshot.GetUnit(Ward).Statuses, s => s.Kind == BattleStatusKind.Silence);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.EffectRejected &&
            e.TargetId == Ward && e.StatusKind == BattleStatusKind.Silence);
        var gauges = result.Events.Where(e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == Ward).ToArray();
        Assert.Equal(2, gauges.Length);
        Assert.Equal(expected, gauges[1].Amount - gauges[0].Amount);
    }

    [Fact]
    public void RestrictStillPreventsPositiveReadiness()
    {
        var (_, result) = Apply(2000, 8000, 0, 0, restrict: true);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.StatusApplied && e.TargetId == Ward &&
            e.StatusKind == BattleStatusKind.Restrict);
        Assert.Single(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == Ward);
    }

    private const string Ward = "ward";
    private const string Cast = "fixture.gauge.cast";
    private const string Resistance = "fixture.gauge.resistance";
    private const int Fill = 500000;

    private static (int, BattleCommandResult) Apply(int delta, int rate, int bonus, int second,
        bool silence = false, bool restrict = false)
    {
        var skills = new List<BattleCatalogData.SkillRow>();
        var effects = new List<BattleCatalogData.EffectRow>();
        void Skill(string id, string target) => skills.Add(new() { id = id, slot = target == "passive" ? 2 : 1,
            target = target, attackRateBp = 10000, powerBp = 10000, soulBurnKind = "none" });
        void Effect(string id, string operation, int value, string status = "none")
        {
            int order = 1 + effects.Count(row => row.skillId == id);
            effects.Add(new() { id = id + "." + order, skillId = id, order = order,
                phase = id == Cast ? "impact" : "passive", recipient = id == Cast ? "targets" : "self",
                condition = "none", operation = operation, value = value,
                status = status, turns = 3, chanceBp = 10000 });
        }

        Skill(Cast, "one_enemy");
        Effect(Cast, "ignore_resistance", 10000);
        Effect(Cast, "readiness_fixed", Fill);
        if (silence || restrict) Effect(Cast, "apply_status", 1, silence ? "Silence" : "Restrict");
        Effect(Cast, silence ? "reduce_readiness" : "readiness_fixed", silence ? -delta : delta);
        Skill(Resistance, "passive");
        Effect(Resistance, "readiness_reduction_resistance", rate);
        Skill("second", "passive");
        Effect("second", "readiness_reduction_resistance", second);
        Skill("silence-immunity", "passive");
        Effect("silence-immunity", "status_immunity", 0, "Silence");

        var data = new BattleCatalogData { schemaVersion = 2, skills = skills.ToArray(), effects = effects.ToArray(),
            enhancements = bonus == 0 ? [] : [new() { skillId = Resistance, step = 1, kind = "passive_stat_bp", value = bonus }] };
        BattleUnit Unit(string id, BattleSide side, int speed, params string[] equipped) =>
            BattleUnit.CreateMonster(id, new MonsterDefinition(id, id, BattleElement.Dark, new BattleUnitForm("normal", id, equipped)),
                new BattleSlot(side, 1), 60, MonsterRank.Normal, new BattleStats(100, 100000, 0, speed, 0));
        var units = new[] { Unit("actor", BattleSide.Ally, 900, Cast),
            Unit(Ward, BattleSide.Enemy, 1, Cast, Resistance, "second", "silence-immunity") };
        var resolver = new BattleSkillResolver(data, enhancementRank: (id, skill) =>
            bonus > 0 && id == Ward && skill == Resistance ? 1 : 0, randomDualChanceBp: 0);
        var match = new BattleMatch("fixture", BattlePreviewFactory.RulesVersion, 17, new BattleFormation(units), resolver,
            new BattleFlowRules(openingReadinessMaxBp: 0));
        var s = match.Snapshot;
        var result = match.Submit(new BattleSkillCommand(s.BattleId, s.RulesVersion, s.LastCommandSequence + 1,
            "1", "actor", Cast, Ward));
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        return (s.GetUnit(Ward).ReadinessBp, result);
    }
}
