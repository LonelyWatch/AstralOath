using System.Collections;
using System.Reflection;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class FrenzyRuleTests
{
    // The table is an explicit caller input, not a claim that this is the current season.
    private static readonly int[][] ReferenceRows =
    {
        new[] { 1, 9, 0, 0, 0, 0, 0 },
        new[] { 2, 18, 0, 0, 0, 0, 0 },
        new[] { 3, 26, 1000, 1000, 500, 1000, 1000 },
        new[] { 4, 34, 3000, 3000, 1000, 2000, 2000 },
        new[] { 5, 40, 5000, 5000, 1500, 3000, 4000 },
        new[] { 6, 46, 7500, 7500, 2000, 5000, 6000 },
        new[] { 7, 52, 10000, 10000, 3000, 7000, 9000 }
    };

    public static IEnumerable<object[]> Boundaries()
    {
        foreach (int[] row in ReferenceRows)
        {
            yield return new object[] { row[1] - 1, row[0] - 1 };
            yield return new object[] { row[1], row[0] };
            yield return new object[] { row[1] + 1, row[0] };
        }
    }

    [Theory]
    [MemberData(nameof(Boundaries))]
    public void ExplicitStageTableChangesOnlyAtItsCompletedTurnThreshold(int completedTurns, int expectedStage)
    {
        object rules = Rules("reference.seven-stage", ReferenceRows);
        object stage = Invoke(rules, "GetStage", completedTurns)!;
        Assert.Equal(expectedStage, Value<int>(stage, "Stage"));
    }

    [Fact]
    public void InitialStageHasNoModifiersAndMaximumStageSaturates()
    {
        object rules = Rules("reference.seven-stage", ReferenceRows);
        AssertRow(Invoke(rules, "GetStage", 0)!, new[] { 0, 0, 0, 0, 0, 0, 0 });
        AssertRow(Invoke(rules, "GetNextStage", 0)!, ReferenceRows[0]);
        AssertRow(Invoke(rules, "GetStage", 10000)!, ReferenceRows[^1]);
        Assert.Null(Invoke(rules, "GetNextStage", 52));
        Assert.Null(Invoke(rules, "GetNextStage", 10000));
    }

    [Fact]
    public void EveryConfiguredModifierUsesBasisPointsWithoutSeasonalAdditions()
    {
        object rules = Rules("reference.seven-stage", ReferenceRows);
        Assert.Equal("reference.seven-stage", Value<string>(rules, "Id"));
        foreach (int[] row in ReferenceRows)
            AssertRow(Invoke(rules, "GetStage", row[1])!, row);
    }

    [Fact]
    public void DifferentProfilesAreExplicitIndependentAndCopiedAtConstruction()
    {
        Type stageType = RequiredType("BattleFrenzyStage");
        Array input = Array.CreateInstance(stageType, 1);
        input.SetValue(Stage(new[] { 1, 3, 400, 700, 100, 200, 300 }), 0);
        object rules = New(RequiredType("BattleFrenzyRules"), "custom.profile", input);
        input.SetValue(Stage(new[] { 1, 8, 900, 800, 700, 600, 500 }), 0);
        AssertRow(Invoke(rules, "GetStage", 3)!, new[] { 1, 3, 400, 700, 100, 200, 300 });
        Assert.Equal(0, Value<int>(Invoke(Rules("other.profile", ReferenceRows), "GetStage", 3)!, "Stage"));
        var stages = Value<object>(rules, "Stages");
        if (stages is IList list) Assert.True(list.IsReadOnly);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void InvalidStageDefinitionsAreRejected(int invalidCase)
    {
        int[] row = { 1, 9, 0, 0, 0, 0, 0 };
        switch (invalidCase)
        {
            case 0: row[0] = 0; break;
            case 1: row[1] = 0; break;
            case 2: row[2] = -1; break;
            case 3: row[4] = 10001; break;
            case 4: row[5] = -1; break;
            case 5: row[6] = 10001; break;
        }
        Assert.IsAssignableFrom<ArgumentException>(Unwrap(() => Stage(row)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void InvalidProfileDefinitionsAreRejected(int invalidCase)
    {
        string id = invalidCase == 0 ? " " : "invalid.profile";
        int[][] rows = invalidCase switch
        {
            1 => Array.Empty<int[]>(),
            2 => new[] { new[] { 2, 9, 0, 0, 0, 0, 0 } },
            3 => new[] { ReferenceRows[0], ReferenceRows[0] },
            4 => new[] { ReferenceRows[0], new[] { 2, 8, 0, 0, 0, 0, 0 } },
            _ => ReferenceRows
        };
        Assert.IsAssignableFrom<ArgumentException>(Unwrap(() => Rules(id, rows)));
    }

    [Fact]
    public void NegativeCompletedTurnCountsAreRejected()
    {
        object rules = Rules("reference.seven-stage", ReferenceRows);
        Assert.IsAssignableFrom<ArgumentException>(Unwrap(() => Invoke(rules, "GetStage", -1)));
        Assert.IsAssignableFrom<ArgumentException>(Unwrap(() => Invoke(rules, "GetNextStage", -1)));
    }

    private static void AssertRow(object actual, int[] row)
    {
        string[] names = { "Stage", "CompletedTurnThreshold", "AttackBonusBp", "EffectivenessBonusBp",
            "MaximumHealthReductionBp", "HealingReductionBp", "BarrierReductionBp" };
        for (int i = 0; i < names.Length; i++) Assert.Equal(row[i], Value<int>(actual, names[i]));
    }

    // Reflection is confined to this initial missing-feature contract so old production still compiles for RED.
    private static Type RequiredType(string name)
    {
        Type? type = typeof(BattleMatch).Assembly.GetType("AstralOath.Shared.Battle." + name);
        Assert.True(type != null, "Missing pure battle frenzy configuration type: " + name);
        return type!;
    }

    private static object Stage(int[] row) => New(RequiredType("BattleFrenzyStage"), row.Cast<object>().ToArray());

    private static object Rules(string id, int[][] rows)
    {
        Array input = Array.CreateInstance(RequiredType("BattleFrenzyStage"), rows.Length);
        for (int i = 0; i < rows.Length; i++) input.SetValue(Stage(rows[i]), i);
        return New(RequiredType("BattleFrenzyRules"), id, input);
    }

    private static object New(Type type, params object[] arguments) => Activator.CreateInstance(type, arguments)!;
    private static object? Invoke(object instance, string name, int completedTurns)
    {
        MethodInfo? method = instance.GetType().GetMethod(name, new[] { typeof(int) });
        Assert.NotNull(method);
        return method!.Invoke(instance, new object[] { completedTurns });
    }

    private static T Value<T>(object instance, string name)
    {
        PropertyInfo? property = instance.GetType().GetProperty(name);
        Assert.NotNull(property);
        return Assert.IsAssignableFrom<T>(property!.GetValue(instance));
    }

    private static Exception Unwrap(Action action)
    {
        Exception? error = Record.Exception(action);
        Assert.NotNull(error);
        return error is TargetInvocationException wrapped ? wrapped.InnerException! : error!;
    }
}
