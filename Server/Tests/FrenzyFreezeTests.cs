using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using AstralOath.Server.Battle;
using AstralOath.Server.BattleRecords;
using AstralOath.Shared.Battle;
using Xunit;

public sealed class FrenzyFreezeTests
{
    private static readonly string[] Heroes = { "c1001", "c1005", "c1062", "c1002" };

    [Fact]
    public void MockArenaStartsWithAnExplicitFrozenProfileWhileOrdinaryDuelsRemainDisabled()
    {
        using var catalog = new ArenaBattleCatalog();
        BattleSnapshot snapshot = catalog.Start("freeze", 42, Heroes, Heroes).Read(0).Snapshot;
        Assert.NotNull(snapshot.Frenzy);
        Assert.Equal("pack15.r4262.ss14.project-v1", snapshot.Frenzy.ProfileId);
        Assert.Equal(9, snapshot.Frenzy.TurnsUntilNextStage);
        var (data, _) = ArenaBattleCatalog.ReadEmbeddedCatalog();
        Assert.Null(BattlePreviewFactory.Create("ordinary", 42, data, Heroes, Heroes, duel: true).Snapshot.Frenzy);
    }

    [Fact]
    public void ParsedProfileHashAndRulesAreFrozenAndAnyEffectiveValueChangeChangesTheHash()
    {
        string text = Definition();
        object first = Parse(text);
        var document = JsonNode.Parse(text)!;
        document["stages"]![2]!["attackBonusBp"] = 1001;
        object changed = Parse(document.ToJsonString());
        Assert.NotEqual(Get<string>(first, "Hash"), Get<string>(changed, "Hash"));
        Assert.Equal(1000, Get<BattleFrenzyRules>(first, "Rules").GetStage(26).AttackBonusBp);
        Assert.Equal(1001, Get<BattleFrenzyRules>(changed, "Rules").GetStage(26).AttackBonusBp);
        Assert.Equal(text.Trim().Replace("\r\n", "\n"), Get<JsonElement>(first, "Snapshot").GetRawText());
    }

    [Theory]
    [InlineData("unknownPolicy")]
    [InlineData("badStage")]
    [InlineData("wrongSchema")]
    public void MalformedProfilesFailClosed(string corruption)
    {
        JsonNode document = JsonNode.Parse(Definition())!;
        if (corruption == "unknownPolicy") document["countPolicyId"] = "clock.seconds";
        if (corruption == "badStage") document["stages"]![1]!["completedTurnThreshold"] = 9;
        if (corruption == "wrongSchema") document["schemaVersion"] = 99;
        Exception? error = Record.Exception(() => Parse(document.ToJsonString()));
        if (error is TargetInvocationException wrapped) error = wrapped.InnerException;
        Assert.IsType<InvalidDataException>(error);
    }

    [Fact]
    public void ReplayMetadataContainsAnIndependentExactProfileSnapshot()
    {
        object profile = Parse(Definition());
        JsonElement definition = Get<JsonElement>(profile, "Snapshot");
        MethodInfo? metadata = typeof(BattleRecordStore).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .SingleOrDefault(method => method.Name == "Metadata" && method.GetParameters().Length == 8);
        Assert.True(metadata != null, "Replay metadata is missing its explicit frozen Frenzy profile.");
        var stored = (JsonElement)metadata!.Invoke(null, new object?[]
            { 42UL, "content", 21U, new RecordSeat("ally", "c1001"), new RecordSeat("enemy", "c1005"),
                new { host = Heroes, guest = Heroes }, "", definition })!;
        Assert.Equal(definition.GetRawText(), stored.GetProperty("configuration").GetProperty("frenzy").GetRawText());
        Assert.Equal(26, stored.GetProperty("configuration").GetProperty("frenzy").GetProperty("stages")[2]
            .GetProperty("completedTurnThreshold").GetInt32());
    }

    [Fact]
    public void ANewCatalogRebuildsTheSameMockBattleAndCommandTape()
    {
        using var first = new ArenaBattleCatalog();
        using var restarted = new ArenaBattleCatalog();
        BattlePreviewRoom a = first.Start("rebuild", 42, Heroes, Heroes), b = restarted.Start("rebuild", 42, Heroes, Heroes);
        Assert.NotNull(a.Read(0).Snapshot.Frenzy);
        for (int i = 0; i < 12 && a.Read(0).Snapshot.Outcome == BattleOutcome.InProgress; i++)
        {
            BattleSnapshot snapshot = a.Read(0).Snapshot;
            BattleAiChoice choice = first.ChooseTimeoutAction(snapshot)!;
            var actor = snapshot.GetUnit(snapshot.CurrentActorId);
            var command = new BattlePreviewCommand(snapshot.RulesVersion, snapshot.LastCommandSequence + 1,
                "persisted-" + i, actor.InstanceId, choice.SkillId, choice.TargetId, choice.UseSoulBurn, first.ContentHash);
            var responseA = a.Submit(actor.Slot.Side, command);
            var responseB = b.Submit(actor.Slot.Side, command);
            Assert.Equal(JsonSerializer.Serialize(responseA), JsonSerializer.Serialize(responseB));
        }
        Assert.Equal(first.ContentHash, restarted.ContentHash);
        Assert.Equal(JsonSerializer.Serialize(a.Read(0)), JsonSerializer.Serialize(b.Read(0)));
    }

    [Fact]
    public void TheEmbeddedProfileKeepsItsIdentityAfterReplayJsonSerialization()
    {
        using var catalog = new ArenaBattleCatalog();
        JsonElement metadata = BattleRecordStore.Metadata(42, catalog.ContentHash, BattlePreviewFactory.RulesVersion,
            new RecordSeat("ally", "c1001"), new RecordSeat("enemy", "c1005"), new { host = Heroes, guest = Heroes },
            frenzy: catalog.FrozenFrenzy.Snapshot);
        object restored = Parse(metadata.GetProperty("configuration").GetProperty("frenzy").GetRawText());
        Assert.Equal(catalog.FrozenFrenzy.Hash, Get<string>(restored, "Hash"));
        Assert.Equal(catalog.FrozenFrenzy.Rules.Id, Get<BattleFrenzyRules>(restored, "Rules").Id);
    }

    private static object Parse(string json)
    {
        Type? type = typeof(Program).Assembly.GetType("AstralOath.Server.Battle.FrenzyCatalog");
        Assert.True(type != null, "Missing frozen Frenzy catalog reader.");
        MethodInfo? method = type!.GetMethod("Parse", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        return method!.Invoke(null, new object[] { json })!;
    }

    private static T Get<T>(object value, string name)
    {
        PropertyInfo? property = value.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(property);
        return Assert.IsType<T>(property!.GetValue(value));
    }

    private static string Definition() => JsonSerializer.Serialize(new
    {
        schemaVersion = 1, id = "test.frozen.profile", countPolicyId = "completed-actor-opportunity-v1",
        mathPolicyId = "final-panel-frenzy-v1",
        source = new { packageRevision = "pack-15-r4262", groupId = "rta_penalty_ss14", tableSha256 = new string('a', 64),
            rowIds = new[] { 33, 34, 35, 36, 37, 38, 39 } },
        stages = new[]
        {
            new { stage=1,completedTurnThreshold=9,attackBonusBp=0,effectivenessBonusBp=0,maximumHealthReductionBp=0,healingReductionBp=0,barrierReductionBp=0 },
            new { stage=2,completedTurnThreshold=18,attackBonusBp=0,effectivenessBonusBp=0,maximumHealthReductionBp=0,healingReductionBp=0,barrierReductionBp=0 },
            new { stage=3,completedTurnThreshold=26,attackBonusBp=1000,effectivenessBonusBp=1000,maximumHealthReductionBp=500,healingReductionBp=1000,barrierReductionBp=1000 },
            new { stage=4,completedTurnThreshold=34,attackBonusBp=3000,effectivenessBonusBp=3000,maximumHealthReductionBp=1000,healingReductionBp=2000,barrierReductionBp=2000 },
            new { stage=5,completedTurnThreshold=40,attackBonusBp=5000,effectivenessBonusBp=5000,maximumHealthReductionBp=1500,healingReductionBp=3000,barrierReductionBp=4000 },
            new { stage=6,completedTurnThreshold=46,attackBonusBp=7500,effectivenessBonusBp=7500,maximumHealthReductionBp=2000,healingReductionBp=5000,barrierReductionBp=6000 },
            new { stage=7,completedTurnThreshold=52,attackBonusBp=10000,effectivenessBonusBp=10000,maximumHealthReductionBp=3000,healingReductionBp=7000,barrierReductionBp=9000 }
        }
    });
}
