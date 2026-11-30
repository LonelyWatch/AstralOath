using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class BattleEarlyAwakeningTests
{
    private static readonly BattleCatalogData Catalog = Load();
    private static readonly BattleSkillResolver Resolver = new(Catalog, randomDualChanceBp: 0);

    [Theory]
    [InlineData("c1003", BattleStatusKind.AttackUp)]
    [InlineData("c1004", BattleStatusKind.SpeedUp)]
    [InlineData("c1005", BattleStatusKind.AttackUp)]
    public void ThirdAwakeningChangesBuffRecipientsOrDuration(string hero, BattleStatusKind status)
    {
        for (int rank = 2; rank <= 3; rank++)
        {
            var match = Start(hero, rank);
            var result = Use(match, hero + ".s3", hero == "c1003" ? "friend" : "enemy");
            var granted = result.Events.Where(e => e.Kind == BattleFlowEventKind.StatusApplied && e.StatusKind == status).ToArray();
            Assert.Contains(granted, e => e.TargetId == "hero");
            Assert.Equal(rank == 3 || hero == "c1003", granted.Any(e => e.TargetId == "friend"));
            if (hero == "c1003")
            {
                Assert.Equal(rank == 3 ? 2 : 1, result.Snapshot.GetUnit("friend").GetStatus(status).RemainingTurns);
                Assert.Equal(rank == 3, result.Events.Any(e => e.StatusKind == BattleStatusKind.DefenseUp));
                Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.ReadinessChanged && e.TargetId == "friend");
            }
        }
    }

    [Fact]
    public void AngelicaOnlyAddsTheLowestHealthAllyAfterAwakening()
    {
        for (int rank = 2; rank <= 3; rank++)
        {
            var result = Use(Start("c1062", rank, healthPercent: 25), "c1062.s2", "friend");
            Assert.Equal(rank == 3 ? new[] { "friend", "hero" } : new[] { "friend" },
                result.Events.Where(e => e.Kind == BattleFlowEventKind.Healing).Select(e => e.TargetId));
        }
    }

    [Theory]
    [InlineData("c1001", 1, BattleFlowEventKind.StatusRemoved)]
    [InlineData("c1006", 3, BattleFlowEventKind.CooldownChanged)]
    public void RasDispelsAndKiseDelaysOnlyAfterAwakening(string hero, int skill, BattleFlowEventKind kind)
    {
        int Count(int rank) => Enumerable.Range(1, 32).Count(seed =>
        {
            // The enemy casts Rose's team buff before Ras attacks to make a dispellable target.
            var match = Start(hero, rank, (ulong)seed, enemyGoesFirst: hero == "c1001");
            if (hero == "c1001") Use(match, "c1003.s3", "enemy");
            var result = Use(match, hero + ".s" + skill, "enemy");
            return result.Events.Any(e => e.Kind == kind && e.SourceId == "hero" && e.TargetId == "enemy");
        });
        Assert.Equal(0, Count(2));
        Assert.True(Count(3) > 0);
    }

    [Fact]
    public void CeciliaUsesTheHigherDebuffChanceAtHalfHealthOrAfterAwakening()
    {
        bool[] Hits(int rank, int hp) => Enumerable.Range(1, 80).Select(seed =>
            Use(Start("c1002", rank, (ulong)seed, hp), "c1002.s2", "enemy").Events.Any(e =>
                e.Kind == BattleFlowEventKind.StatusApplied && e.StatusKind == BattleStatusKind.AttackDown)).ToArray();
        var normal = Hits(2, 100);
        var wounded = Hits(2, 50);
        Assert.Equal(wounded, Hits(3, 100));
        Assert.True(wounded.Count(x => x) > normal.Count(x => x));
    }

    [Fact]
    public void VildredStillFollowsBeforeAwakeningButOnlyGetsAttackUpAfterward()
    {
        for (int rank = 2; rank <= 3; rank++)
        {
            var match = Start("c1007", rank, friendGoesFirst: true);
            var result = Use(match, "c1001.s1", "enemy");
            Assert.Contains(result.Events, e => e.Origin == BattleActionOrigin.Passive && e.SkillId == "c1007.s2");
            Assert.Equal(rank == 3, result.Events.Any(e => e.Kind == BattleFlowEventKind.StatusApplied &&
                e.TargetId == "hero" && e.StatusKind == BattleStatusKind.AttackUp));
        }
    }

    [Fact]
    public void ArminCanCounterAtBothRanksWithAnIncreasedChanceAfterAwakening()
    {
        int Count(int rank) => Enumerable.Range(1, 160).Count(seed =>
            Use(Start("c1008", rank, (ulong)seed, enemyGoesFirst: true), "c1003.s1", "hero").Events.Any(e =>
                e.Origin == BattleActionOrigin.Counter && e.SourceId == "hero"));
        int before = Count(2);
        Assert.True(before > 0);
        Assert.True(Count(3) > before);
    }

    [Fact]
    public void CharlotteOnlyGuaranteesUltimateCriticalHitsAfterAwakening()
    {
        BattleHitKind[] Hits(int rank) => Enumerable.Range(1, 16).Select(seed =>
        {
            var match = Start("c1009", rank, (ulong)seed);
            Use(match, "c1009.s1", "enemy");
            Use(match, "c1009.s1", "enemy");
            return Assert.Single(Use(match, "c1009.s3", "enemy").Events,
                e => e.Kind == BattleFlowEventKind.Damage && e.SourceId == "hero").HitKind;
        }).ToArray();
        Assert.Contains(Hits(2), hit => hit != BattleHitKind.Critical);
        Assert.All(Hits(3), hit => Assert.Equal(BattleHitKind.Critical, hit));
    }

    private static BattleMatch Start(string heroId, int awakening, ulong seed = 17, int healthPercent = 100,
        bool enemyGoesFirst = false, bool friendGoesFirst = false)
    {
        var hero = Hero(heroId, "hero", BattleSide.Ally, 1, 1000, awakening);
        hero.ApplyDamage(hero.Stats.MaxHealth - hero.Stats.MaxHealth * healthPercent / 100);
        var friend = Hero("c1001", "friend", BattleSide.Ally, 2, friendGoesFirst ? 1500 : 1, 0);
        friend.ApplyDamage(friend.Stats.MaxHealth / 2);
        var enemy = Hero("c1003", "enemy", BattleSide.Enemy, 1, enemyGoesFirst ? 1100 : 1, 0);
        if (friendGoesFirst) enemy.ApplyDamage(enemy.Stats.MaxHealth / 2);
        return new BattleMatch("awakening", BattlePreviewFactory.RulesVersion, seed,
            new BattleFormation(new[] { hero, friend, enemy }), Resolver);
    }

    private static BattleUnit Hero(string code, string id, BattleSide side, int slot, int speed, int awakening)
    {
        var skills = Catalog.skills.Where(s => s.heroId == code).OrderBy(s => s.slot).Select(s => s.id);
        var form = new BattleUnitForm("normal", code, skills);
        var preset = new HeroGrowthPreset("fixture", 3, 60000, 2000000, 60000, speed * 1000);
        var definition = new HeroDefinition(code, code, BattleElement.Fire, "knight", "libra", form, preset,
            Enumerable.Range(1, 3).Select(rank => new HeroAwakeningStep(rank, 0, 0)),
            Catalog.heroes.Single(h => h.id == code).GetResourceDefinition());
        return BattleUnit.CreateHero(id, definition, new BattleSlot(side, slot), 60, 6, awakening);
    }

    private static BattleCommandResult Use(BattleMatch match, string skill, string target)
    {
        var snapshot = match.Snapshot;
        ulong sequence = snapshot.LastCommandSequence + 1;
        var command = new BattleSkillCommand(snapshot.BattleId, snapshot.RulesVersion, sequence, "cast" + sequence,
            snapshot.CurrentActorId, skill, target);
        var result = match.Submit(command);
        Assert.Equal(BattleCommandStatus.Accepted, result.Status);
        return result;
    }

    private static BattleCatalogData Load()
    {
        using var stream = typeof(Program).Assembly.GetManifestResourceStream("AstralOath.BattleCatalog")!;
        return JsonSerializer.Deserialize<BattleCatalogData>(stream, new JsonSerializerOptions { IncludeFields = true })!;
    }
}
