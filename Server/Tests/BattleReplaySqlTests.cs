using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using AstralOath.Server.BattleRecords;
using AstralOath.Server.Entry;
using AstralOath.Shared.Battle;
using MySqlConnector;
using Xunit;

public sealed class BattleReplaySqlTests
{
    [MySqlFact]
    public async Task CompletedTapeSurvivesRestartIsPagedPrivateAndTransactional()
    {
        await using var fixture=await SocialFixture.Create();
        var (client,owner)=await fixture.Guest();using var own=client;
        var (other,otherId)=await fixture.Guest();using var all=other;
        var (observer,_)=await fixture.Guest();using var spectator=observer;
        var connection=Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")!;
        await using var db=new MySqlConnection(connection);await db.OpenAsync();
        string source="record-"+Guid.NewGuid().ToString("N");
        var (catalog,hash)=ArenaBattleCatalog.ReadEmbeddedCatalog();
        var room=new BattlePreviewRoom(BattlePreviewFactory.Create(source,8,catalog,duel:true),"","",DateTimeOffset.MaxValue,hash,new BattleAiPolicy(catalog));
        var opening=room.Read(0);
        var meta=BattleRecordStore.Metadata(8,hash,BattlePreviewFactory.RulesVersion,new("公开甲","c1001"),new("公开乙","c1005"),new{frozen="equipment"},new string('a',32));
        await using(var tx=await db.BeginTransactionAsync())
        {
            await BattleRecordStore.Begin(db,tx,source,EntryEndpoints.RealmId,"arena",owner,otherId,meta,opening,default);
            await tx.RollbackAsync();
        }
        Assert.Equal(0,await Count("SELECT COUNT(*) FROM battle_record WHERE source_id=@source"));
        await using(var tx=await db.BeginTransactionAsync())
        {
            await BattleRecordStore.Begin(db,tx,source,EntryEndpoints.RealmId,"arena",owner,otherId,meta,opening,default);
            await BattleRecordStore.Begin(db,tx,source,EntryEndpoints.RealmId,"arena",owner,otherId,meta,opening,default);
            await tx.CommitAsync();
        }
        Assert.Equal(1,await Count("SELECT COUNT(*) FROM battle_record WHERE source_id=@source"));
        string pendingId=(await Count("SELECT id FROM battle_record WHERE source_id=@source")).ToString();
        var hidden=await SocialFixture.Get(own,"/api/battle-records?scope=mine");
        Assert.DoesNotContain(hidden.GetProperty("records").EnumerateArray(),r=>r.GetProperty("id").GetString()==pendingId);
        var ai=new BattleAiPolicy(catalog);BattlePreviewCommand? last=null;
        for(int turn=0;room.Read(0).Snapshot.Outcome==BattleOutcome.InProgress && turn<250;turn++)
        {
            var state=room.Read(0).Snapshot;var choice=ai.ChooseAction(state)!;
            var side=state.GetUnit(state.CurrentActorId).Slot.Side;
            last=new(state.RulesVersion,state.LastCommandSequence+1,"replay-"+turn,state.CurrentActorId,choice.SkillId,choice.TargetId,choice.UseSoulBurn,hash);
            var reply=room.Submit(side,last)!;Assert.Equal(BattleCommandStatus.Accepted,reply.Status);
            await using var tx=await db.BeginTransactionAsync();
            await BattleRecordStore.Append(db,tx,source,side,last,1234+turn,2345+turn,false,new(hash,reply.Snapshot,false,reply.Events),default);
            await tx.CommitAsync();
        }
        Assert.NotEqual(BattleOutcome.InProgress,room.Read(0).Snapshot.Outcome);
        Assert.Equal(1,await Count("SELECT COUNT(*) FROM battle_record WHERE source_id=@source AND completed_at IS NOT NULL"));
        var page=await SocialFixture.Get(own,"/api/battle-records?scope=mine&limit=1");
        var record=page.GetProperty("records")[0];string id=record.GetProperty("id").GetString()!;
        Assert.Equal(ulong.Parse(id).ToString("D8"),record.GetProperty("number").GetString());
        Assert.DoesNotContain(owner,page.GetRawText());Assert.DoesNotContain(otherId,page.GetRawText());
        var observersOwn=await SocialFixture.Get(spectator,"/api/battle-records?scope=mine");
        Assert.Empty(observersOwn.GetProperty("records").EnumerateArray());
        var observersAll=await SocialFixture.Get(spectator,"/api/battle-records?scope=all&limit=50");
        Assert.Contains(observersAll.GetProperty("records").EnumerateArray(),r=>r.GetProperty("id").GetString()==id);
        var detail=await SocialFixture.Get(spectator,"/api/battle-records/"+id);
        Assert.Equal("公开甲",detail.GetProperty("record").GetProperty("ally").GetProperty("name").GetString());
        Assert.Equal("equipment",detail.GetProperty("configuration").GetProperty("formation").GetProperty("frozen").GetString());
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(room.Read(0).Snapshot,BattleRecordStore.Json),detail.GetProperty("result")));
        int cursor=-1;var frames=new List<JsonElement>();
        do
        {
            var batch=await SocialFixture.Get(all,$"/api/battle-records/{id}/replay?after={cursor}&limit=1");
            Assert.Single(batch.GetProperty("steps").EnumerateArray());frames.Add(batch.GetProperty("steps")[0]);
            cursor=batch.GetProperty("nextCursor").ValueKind==JsonValueKind.Null?-1:batch.GetProperty("nextCursor").GetInt32();
        }while(cursor!=-1);
        Assert.True(frames.Count>1);Assert.Equal(Enumerable.Range(0,frames.Count),frames.Select(f=>f.GetProperty("index").GetInt32()));
        Assert.Equal(1234,frames[1].GetProperty("decisionMilliseconds").GetInt32());
        var events=frames.SelectMany(f=>f.GetProperty("update").GetProperty("events").EnumerateArray()).ToArray();
        Assert.Equal(Enumerable.Range(1,events.Length).Select(i=>(ulong)i),events.Select(e=>e.GetProperty("sequence").GetUInt64()));
        Assert.Equal(room.Read(0).Snapshot.LastEventSequence,(ulong)events.Length);
        await using(var restarted=fixture.Restart())
        using(var again=restarted.CreateClient())
        {
            again.DefaultRequestHeaders.Authorization=own.DefaultRequestHeaders.Authorization;
            Assert.Equal(detail.GetRawText(),(await SocialFixture.Get(again,"/api/battle-records/"+id)).GetRawText());
        }
        foreach(var path in new[]{"?scope=nope","?limit=0","?limit=51","?before=-1"})
        {using var invalid=await own.GetAsync("/api/battle-records"+path);Assert.Equal(HttpStatusCode.BadRequest,invalid.StatusCode);}
        using(var q=new MySqlCommand("UPDATE battle_record SET realm_id='different-realm' WHERE source_id=@source",db))
        {q.Parameters.AddWithValue("@source",source);await q.ExecuteNonQueryAsync();}
        using(var missing=await all.GetAsync("/api/battle-records/"+id))Assert.Equal(HttpStatusCode.NotFound,missing.StatusCode);
        using(var missing=await all.GetAsync("/api/battle-records/"+id+"/replay"))Assert.Equal(HttpStatusCode.NotFound,missing.StatusCode);

        async Task<long> Count(string sql){using var q=new MySqlCommand(sql,db);q.Parameters.AddWithValue("@source",source);return Convert.ToInt64(await q.ExecuteScalarAsync());}
    }

    [Fact]
    public void DamagedEventsCannotBeSavedAsACompleteReplay()
    {
        using var catalog=new ArenaBattleCatalog();var roster=catalog.EligibleHeroIds.Take(4).ToArray();
        var room=catalog.Start("tape-validation",1,roster,roster);
        var update=room.Read(0);BattleRecordStore.ValidateEvents(update,0);
        Assert.Throws<InvalidDataException>(()=>BattleRecordStore.ValidateEvents(update with{SnapshotReset=true},0));
        Assert.Throws<InvalidDataException>(()=>BattleRecordStore.ValidateEvents(update with{Events=update.Events.Skip(1).ToArray()},0));
        Assert.Throws<InvalidDataException>(()=>BattleRecordStore.ValidateEvents(update with{Events=update.Events.Concat(update.Events.TakeLast(1)).ToArray()},0));
        Assert.Throws<InvalidDataException>(()=>BattleRecordStore.ValidateEvents(update,1));
    }
}
