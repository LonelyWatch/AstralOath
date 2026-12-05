using System.Globalization;
using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.BattleRecords;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class FrenzySqlTests
{
    [MySqlFact]
    public async Task FrozenFrenzyAndBothSidesDecisionDelaysSurviveReplayServiceRestart()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        CancellationToken ct = deadline.Token;
        await using var fixture = await SocialFixture.Create();
        var (client, owner) = await fixture.Guest(); using var own = client;
        var (other, enemy) = await fixture.Guest(); using var guest = other;
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!);
        await db.OpenAsync(ct);
        using var catalog = new ArenaBattleCatalog();
        var (data, _) = ArenaBattleCatalog.ReadEmbeddedCatalog();
        string source = "frenzy-" + Guid.NewGuid().ToString("N");
        var match = new BattleMatch(source, BattlePreviewFactory.RulesVersion, 42,
            new BattleFormation(new[] { Unit("ally", BattleSide.Ally, 120), Unit("enemy", BattleSide.Enemy, 100) }),
            new NoDamage(), new BattleFlowRules(maxTurns: 30, frenzy: catalog.FrozenFrenzy.Rules));
        var room = new BattlePreviewRoom(match, "", "", DateTimeOffset.MaxValue, catalog.ContentHash, new BattleAiPolicy(data));
        JsonElement metadata = BattleRecordStore.Metadata(42, catalog.ContentHash, BattlePreviewFactory.RulesVersion,
            new RecordSeat("狂热甲", "c1001"), new RecordSeat("狂热乙", "c1005"),
            new { fixture = "deterministic-no-damage", host = new[] { "c1001" }, guest = new[] { "c1001" } },
            frenzy: catalog.FrozenFrenzy.Snapshot);
        await using (var tx = await db.BeginTransactionAsync(ct))
        {
            await BattleRecordStore.Begin(db, tx, source, EntryEndpoints.RealmId, "arena", owner, enemy, metadata, room.Read(0), ct);
            await tx.CommitAsync(ct);
        }
        for (int turn = 1; turn <= 30; turn++)
        {
            BattleSnapshot before = room.Read(0).Snapshot;
            var actor = before.GetUnit(before.CurrentActorId);
            var command = new BattlePreviewCommand(before.RulesVersion, before.LastCommandSequence + 1,
                "turn-" + turn, actor.InstanceId, "c1001.s1", before.Units.First(unit => unit.Slot.Side != actor.Slot.Side).InstanceId,
                false, catalog.ContentHash);
            BattlePreviewCommandReply reply = room.Submit(actor.Slot.Side, command)!;
            Assert.Equal(BattleCommandStatus.Accepted, reply.Status);
            await using var tx = await db.BeginTransactionAsync(ct);
            await BattleRecordStore.Append(db, tx, source, actor.Slot.Side, command, 1234 + turn, 2234 + turn, turn == 5,
                new BattlePreviewUpdate(catalog.ContentHash, reply.Snapshot, false, reply.Events), ct);
            await tx.CommitAsync(ct);
        }
        Assert.Equal(BattleOutcome.Draw, room.Read(0).Snapshot.Outcome);
        Assert.Equal(3, room.Read(0).Snapshot.Frenzy!.Stage.Stage);
        using var query = new MySqlCommand("SELECT id FROM battle_record WHERE source_id=@source", db);
        query.Parameters.AddWithValue("@source", source);
        string id = Convert.ToUInt64(await query.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        JsonElement detail = await SocialFixture.Get(own, "/api/battle-records/" + id);
        Assert.Equal(catalog.FrozenFrenzy.Rules.Id, detail.GetProperty("configuration").GetProperty("frenzy").GetProperty("id").GetString());
        Assert.Equal(7, detail.GetProperty("configuration").GetProperty("frenzy").GetProperty("stages").GetArrayLength());
        JsonElement tape = await SocialFixture.Get(own, "/api/battle-records/" + id + "/replay?after=-1&limit=50");
        JsonElement[] steps = tape.GetProperty("steps").EnumerateArray().ToArray();
        Assert.Equal(31, steps.Length);
        Assert.Equal(0, steps[0].GetProperty("update").GetProperty("snapshot").GetProperty("frenzy").GetProperty("completedTurns").GetInt32());
        for (int i = 1; i < steps.Length; i++)
        {
            Assert.Equal(1234 + i, steps[i].GetProperty("decisionMilliseconds").GetInt64());
            Assert.Equal(2234 + i, steps[i].GetProperty("totalWaitMilliseconds").GetInt64());
            Assert.Equal(i == 5, steps[i].GetProperty("serverTimeout").GetBoolean());
            Assert.Equal(i, steps[i].GetProperty("update").GetProperty("snapshot").GetProperty("frenzy").GetProperty("completedTurns").GetInt32());
        }
        Assert.Contains(steps.Skip(1), step => step.GetProperty("side").GetInt32() == 0);
        Assert.Contains(steps.Skip(1), step => step.GetProperty("side").GetInt32() == 1);
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(room.Read(0).Snapshot, BattleRecordStore.Json), detail.GetProperty("result")));
        await using var restarted = fixture.Restart();
        using var returned = restarted.CreateBattleClient();
        returned.DefaultRequestHeaders.Authorization = own.DefaultRequestHeaders.Authorization;
        Assert.True(JsonElement.DeepEquals(detail, await SocialFixture.Get(returned, "/api/battle-records/" + id)));
        Assert.True(JsonElement.DeepEquals(tape, await SocialFixture.Get(returned, "/api/battle-records/" + id + "/replay?after=-1&limit=50")));
    }

    private static BattleUnit Unit(string id, BattleSide side, int speed) => BattleUnit.CreateMonster(id,
        new MonsterDefinition("c1001", "test.monster", BattleElement.Fire, new BattleUnitForm("base", "c1001", new[] { "c1001.s1" })),
        new BattleSlot(side, 1), 1, MonsterRank.Normal, new BattleStats(1, 1000, 300, speed));

    private sealed class NoDamage : IBattleActionResolver
    {
        public bool TryResolve(BattleActionContext context, BattleSkillCommand command, BattleRandom random,
            out BattleActionResolution resolution)
        {
            resolution = new BattleActionResolution(Array.Empty<BattleChange>());
            return true;
        }
    }
}
