using System.Reflection;
using System.Text.Json;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class FrenzyMatchTests
{
    [Fact]
    public void DisabledMatchesKeepTheirExistingTurnAndEventContract()
    {
        BattleMatch match = Match(new Resolver(_ => Array.Empty<BattleChange>()), null);
        Assert.Null(Frenzy(match.Snapshot));
        BattleCommandResult result = Act(match, 1);
        Assert.Null(Frenzy(result.Snapshot));
        Assert.Equal(2, result.Snapshot.TurnNumber);
        Assert.DoesNotContain(result.Events, IsFrenzy);
    }

    [Fact]
    public void CountdownStartsAtZeroCompletedTurnsAndChangesAfterCompletedActions()
    {
        BattleMatch match = Match(new Resolver(_ => Array.Empty<BattleChange>()), Profile(2, 4));
        AssertState(match.Snapshot, 0, 0, 2);
        Assert.Equal(1, match.Snapshot.TurnNumber);
        BattleCommandResult first = Act(match, 1);
        AssertState(first.Snapshot, 1, 0, 1);
        Assert.DoesNotContain(first.Events, IsFrenzy);
        BattleCommandResult second = Act(match, 2);
        AssertState(second.Snapshot, 2, 1, 2);
        BattleFlowEvent changed = Assert.Single(second.Events, IsFrenzy);
        Assert.Equal(1, changed.Amount);
        Assert.True(Assert.Single(second.Events, e => e.Kind == BattleFlowEventKind.TurnEnded).Sequence < changed.Sequence);
        Assert.True(changed.Sequence < Assert.Single(second.Events, e => e.Kind == BattleFlowEventKind.TurnStarted).Sequence);
        Act(match, 3);
        BattleCommandResult fourth = Act(match, 4);
        AssertState(fourth.Snapshot, 4, 2, null);
        Assert.Equal(2, Assert.Single(fourth.Events, IsFrenzy).Amount);
        Assert.DoesNotContain(Act(match, 5).Events, IsFrenzy);
        AssertState(match.Snapshot, 5, 2, null);
    }

    [Fact]
    public void DuplicateAndRejectedCommandsDoNotAdvanceTheFrenzyClock()
    {
        BattleMatch match = Match(new Resolver(_ => Array.Empty<BattleChange>()), Profile(2));
        BattleSkillCommand command = Command(match, 1);
        BattleCommandResult accepted = match.Submit(command);
        BattleCommandResult duplicate = match.Submit(command);
        Assert.Equal(BattleCommandStatus.Duplicate, duplicate.Status);
        Assert.Same(accepted.Snapshot, duplicate.Snapshot);
        AssertState(match.Snapshot, 1, 0, 1);
        Assert.Equal(BattleCommandStatus.SequenceMismatch, match.Submit(Command(match, 7)).Status);
        AssertState(match.Snapshot, 1, 0, 1);
    }

    [Fact]
    public void ExtraTurnsCountOnceWhenTheirActorOpportunityFinishes()
    {
        var resolver = new Resolver(command => command.Sequence == 1
            ? new[] { BattleChange.ExtraTurn(command.ActorId) }
            : Array.Empty<BattleChange>());
        BattleMatch match = Match(resolver, Profile(2));
        string actor = match.Snapshot.CurrentActorId;
        AssertState(Act(match, 1).Snapshot, 1, 0, 1);
        Assert.Equal(actor, match.Snapshot.CurrentActorId);
        AssertState(Act(match, 2).Snapshot, 2, 1, null);
    }

    [Fact]
    public void SkippedTurnsCountWithoutAnAdditionalSubmittedCommand()
    {
        var resolver = new Resolver(command => command.Sequence == 1
            ? new[] { BattleChange.ApplyStatus(command.ActorId, command.TargetId, BattleStatusKind.Stun, 1) }
            : Array.Empty<BattleChange>());
        BattleMatch match = Match(resolver, Profile(2));
        BattleCommandResult result = Act(match, 1);
        Assert.Contains(result.Events, e => e.Kind == BattleFlowEventKind.TurnSkipped);
        AssertState(result.Snapshot, 2, 1, null);
    }

    [Fact]
    public void AnActorDyingAtTurnStartCountsItsOpportunityAndDoesNotEndTheOtherTeamsClock()
    {
        var resolver = new Resolver(command => command.Sequence == 1
            ? new[] { BattleChange.ApplyStatus(command.ActorId, command.TargetId, BattleStatusKind.Poison, 1, 10000) }
            : Array.Empty<BattleChange>());
        BattleMatch match = Match(resolver, Profile(2), secondEnemy: true);
        BattleCommandResult result = Act(match, 1);
        Assert.False(result.Snapshot.GetUnit("enemy").IsAlive);
        Assert.Equal(BattleOutcome.InProgress, result.Snapshot.Outcome);
        AssertState(result.Snapshot, 2, 1, null);
    }

    [Fact]
    public void FollowUpAttacksAreNotIndependentCompletedTurns()
    {
        var resolver = new Resolver(command => new[]
        {
            BattleChange.Damage(command.ActorId, command.TargetId, 1),
            BattleChange.Damage(command.ActorId, command.TargetId, 1),
            BattleChange.Damage(command.ActorId, command.TargetId, 1)
        });
        BattleMatch match = Match(resolver, Profile(2));
        BattleCommandResult result = Act(match, 1);
        Assert.Equal(3, result.Events.Count(e => e.Kind == BattleFlowEventKind.Damage));
        AssertState(result.Snapshot, 1, 0, 1);
    }

    [Fact]
    public void AGlobalStageIsNeitherABuffNorADebuffAndIgnoresImmunity()
    {
        var resolver = new Resolver(command => new[]
        {
            BattleChange.ApplyStatus(command.ActorId, command.ActorId, BattleStatusKind.Immunity, 4),
            BattleChange.ApplyStatus(command.ActorId, command.TargetId, BattleStatusKind.Unbuffable, 4)
        });
        BattleMatch match = Match(resolver, Profile(1));
        BattleCommandResult result = Act(match, 1);
        AssertState(result.Snapshot, 1, 1, null);
        Assert.All(result.Snapshot.Units, unit => Assert.DoesNotContain(unit.Statuses,
            status => status.Kind.ToString().Contains("Frenzy", StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(result.Events, IsFrenzy);
    }

    [Fact]
    public void IdenticalFrozenProfilesAndCommandsProduceIdenticalEventsAndIndependentSnapshots()
    {
        BattleMatch first = Match(new Resolver(_ => Array.Empty<BattleChange>()), Profile(2, 4));
        BattleMatch second = Match(new Resolver(_ => Array.Empty<BattleChange>()), Profile(2, 4));
        BattleSnapshot opening = first.Snapshot;
        for (ulong i = 1; i <= 6; i++)
        {
            BattleCommandResult a = Act(first, i), b = Act(second, i);
            Assert.Equal(JsonSerializer.Serialize(a.Events), JsonSerializer.Serialize(b.Events));
            Assert.Equal(JsonSerializer.Serialize(a.Snapshot), JsonSerializer.Serialize(b.Snapshot));
        }
        AssertState(opening, 0, 0, 2);
        AssertState(first.Snapshot, 6, 2, null);
        Assert.Equal(first.Snapshot.LastEventSequence, second.Snapshot.LastEventSequence);
    }

    private static BattleFrenzyRules Profile(params int[] thresholds) => new("project.test.frenzy",
        thresholds.Select((turn, i) => new BattleFrenzyStage(i + 1, turn, 0, 0, 0, 0, 0)));

    private static BattleMatch Match(IBattleActionResolver resolver, BattleFrenzyRules? profile, bool secondEnemy = false)
    {
        var units = new List<BattleUnit> { Unit("ally", BattleSide.Ally, 1, 120), Unit("enemy", BattleSide.Enemy, 1, 100) };
        if (secondEnemy) units.Add(Unit("enemy2", BattleSide.Enemy, 2, 50));
        return new BattleMatch("frenzy.match", 21, 42, new BattleFormation(units), resolver, Rules(profile));
    }

    private static BattleFlowRules Rules(BattleFrenzyRules? profile)
    {
        ConstructorInfo? constructor = typeof(BattleFlowRules).GetConstructors().SingleOrDefault(info =>
            info.GetParameters().Any(parameter => parameter.Name == "frenzy" && parameter.ParameterType == typeof(BattleFrenzyRules)));
        Assert.True(constructor != null, "BattleFlowRules is missing the optional frozen Frenzy profile input.");
        ParameterInfo[] parameters = constructor!.GetParameters();
        object?[] arguments = parameters.Select(parameter => parameter.DefaultValue).ToArray();
        int index = Array.FindIndex(parameters, parameter => parameter.Name == "frenzy" && parameter.ParameterType == typeof(BattleFrenzyRules));
        arguments[index] = profile;
        return (BattleFlowRules)constructor.Invoke(arguments);
    }

    private static BattleUnit Unit(string id, BattleSide side, int position, int speed) =>
        BattleUnit.CreateMonster(id, new MonsterDefinition("test-monster", "test.monster", BattleElement.Fire,
            new BattleUnitForm("base", "monster", new[] { "wait" })), new BattleSlot(side, position), 1,
            MonsterRank.Normal, new BattleStats(20, 100, 10, speed));

    private static BattleSkillCommand Command(BattleMatch match, ulong sequence)
    {
        string actor = match.Snapshot.CurrentActorId;
        BattleSide side = match.Snapshot.GetUnit(actor).Slot.Side;
        string target = match.Snapshot.Units.First(unit => unit.IsAlive && unit.Slot.Side != side).InstanceId;
        return new BattleSkillCommand("frenzy.match", 21, sequence, "frenzy-" + sequence, actor, "wait", target);
    }

    private static BattleCommandResult Act(BattleMatch match, ulong sequence) => match.Submit(Command(match, sequence));
    private static bool IsFrenzy(BattleFlowEvent item) => item.Kind.ToString() == "FrenzyChanged";

    private static object? Frenzy(BattleSnapshot snapshot)
    {
        PropertyInfo? property = typeof(BattleSnapshot).GetProperty("Frenzy");
        Assert.True(property != null, "BattleSnapshot is missing authoritative Frenzy state.");
        return property!.GetValue(snapshot);
    }

    private static void AssertState(BattleSnapshot snapshot, int completed, int stage, int? remaining)
    {
        object? state = Frenzy(snapshot);
        Assert.NotNull(state);
        Assert.Equal("project.test.frenzy", Property(state!, "ProfileId"));
        Assert.Equal(completed, Property(state!, "CompletedTurns"));
        Assert.Equal(stage, Property(Property(state!, "Stage")!, "Stage"));
        Assert.Equal(remaining, (int?)Property(state!, "TurnsUntilNextStage"));
    }

    private static object? Property(object source, string name)
    {
        PropertyInfo? property = source.GetType().GetProperty(name);
        Assert.NotNull(property);
        return property!.GetValue(source);
    }

    private sealed class Resolver : IBattleActionResolver
    {
        private readonly Func<BattleSkillCommand, BattleChange[]> resolve;
        public Resolver(Func<BattleSkillCommand, BattleChange[]> resolve) => this.resolve = resolve;
        public bool TryResolve(BattleActionContext context, BattleSkillCommand command, BattleRandom random,
            out BattleActionResolution resolution)
        {
            resolution = new BattleActionResolution(resolve(command));
            return true;
        }
    }
}
