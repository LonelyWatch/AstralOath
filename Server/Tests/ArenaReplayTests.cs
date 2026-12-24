using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;

public sealed class ArenaReplayTests
{
    [MySqlFact]
    public async Task ActualDuelRecordsBothSeatsWaitingAndExactlyOneFramePerAcceptedInput()
    {
        await using var fixture=await SocialFixture.Create();
        var(h,hostId)=await fixture.Guest();using var host=h;
        var(g,guestId)=await fixture.Guest();using var guest=g;
        await ArenaAdmissionTests.Qualify(fixture, hostId);
        await ArenaAdmissionTests.Qualify(fixture, guestId);
        var created=await SocialFixture.Post(host,"/api/arena/rooms",new{name="回放测试",rule="basic",prebanCount=2,firstPick="guest"});
        string roomId=created.GetProperty("room").GetProperty("id").GetString()!;
        try
        {
        string room="/api/arena/rooms/"+roomId;
        await SocialFixture.Post(guest,room+"/join",new{});
        var draft=await SocialFixture.Post(host,room+"/draft/start",new{requestId=SocialFixture.Id()});
        var heroes=draft.GetProperty("eligibleHeroIds").EnumerateArray().Take(14).Select(x=>x.GetString()!).ToArray();
        draft=await Action(host,"preban",heroes[10..12]);
        draft=await Action(guest,"preban",heroes[12..14]);
        Assert.Equal("guest",draft.GetProperty("activeSide").GetString());
        for(int i=0;i<10;i++)draft=await Action(draft.GetProperty("activeSide").GetString()=="host"?host:guest,"pick",[heroes[i]]);
        string[] Picks(string side)=>draft.GetProperty(side).GetProperty("picks").EnumerateArray().Select(x=>x.GetString()!).ToArray();
        var allies=Picks("host");var enemies=Picks("guest");
        draft=await Action(host,"ban",[enemies[0]]);draft=await Action(guest,"ban",[allies[0]]);
        draft=await Action(host,"formation",allies[1..]);draft=await Action(guest,"formation",enemies[1..]);
        string battleId=draft.GetProperty("battleId").GetString()!;
        var store=fixture.Factory.Services.GetRequiredService<ArenaStore>();
        var catalog=fixture.Factory.Services.GetRequiredService<ArenaBattleCatalog>();
        var player=await store.Authenticate(host.DefaultRequestHeaders.Authorization!.ToString(),default);
        Assert.NotNull(player);
        var ai=new BattleAiPolicy(ArenaBattleCatalog.ReadEmbeddedCatalog().Item1);
        int manual=0;
        for(;manual<210;manual++)
        {
            var state=(await store.ReadBattle(roomId,player!,0,catalog,default)).Snapshot;
            if(state.Outcome!=BattleOutcome.InProgress)break;
            var ready=new{battleId,commandSequence=state.LastCommandSequence,eventSequence=state.LastEventSequence,actorId=state.CurrentActorId};
            await SocialFixture.Post(host,room+"/battle/ready",ready);
            await SocialFixture.Post(guest,room+"/battle/ready",ready);
            if(manual<2)await Task.Delay(40);
            var choice=ai.ChooseAction(state)!;var client=state.GetUnit(state.CurrentActorId).Slot.Side==BattleSide.Ally?host:guest;
            var input=new BattlePreviewCommand(state.RulesVersion,state.LastCommandSequence+1,SocialFixture.Id(),state.CurrentActorId,choice.SkillId,choice.TargetId,choice.UseSoulBurn,catalog.ContentHash){BattleId=battleId};
            var reply=await SocialFixture.Post(client,room+"/battle/commands",input);
            Assert.Equal((int)BattleCommandStatus.Accepted,reply.GetProperty("status").GetInt32());
            var duplicate=await SocialFixture.Post(client,room+"/battle/commands",input);
            Assert.Equal((int)BattleCommandStatus.Duplicate,duplicate.GetProperty("status").GetInt32());
        }
        Assert.InRange(manual,1,200);
        var final=(await store.ReadBattle(roomId,player!,0,catalog,default)).Snapshot;
        Assert.NotEqual(BattleOutcome.InProgress,final.Outcome);
        var list=await SocialFixture.Get(host,"/api/battle-records?scope=mine");
        var record=list.GetProperty("records").EnumerateArray().Single(x=>x.GetProperty("mode").GetString()=="arena");
        string id=record.GetProperty("id").GetString()!;
        Assert.Equal((int)final.Outcome,record.GetProperty("outcome").GetInt32());
        // A guest reading the public result still sees the original host on side zero.
        var detail=await SocialFixture.Get(guest,"/api/battle-records/"+id);
        var formation=detail.GetProperty("configuration").GetProperty("formation");
        string[] Ids(string key)=>formation.GetProperty(key).EnumerateArray().Select(x=>x.GetString()!).ToArray();
        Assert.Equal(allies[1..],Ids("host"));
        Assert.Equal(enemies[1..],Ids("guest"));
        Assert.Equal(allies,Ids("hostPicks"));
        Assert.Equal(enemies,Ids("guestPicks"));
        Assert.Equal(allies[0],formation.GetProperty("hostBannedHeroId").GetString());
        Assert.Equal(enemies[0],formation.GetProperty("guestBannedHeroId").GetString());
        Assert.Equal(heroes[10..12],Ids("hostPrebans"));
        Assert.Equal(heroes[12..14],Ids("guestPrebans"));
        Assert.Equal("guest",formation.GetProperty("firstPick").GetString());
        Assert.DoesNotContain("preban",record.GetRawText(),StringComparison.OrdinalIgnoreCase);
        var frames=new List<JsonElement>();int cursor=-1;
        do
        {
            var page=await SocialFixture.Get(guest,$"/api/battle-records/{id}/replay?after={cursor}&limit=50");
            frames.AddRange(page.GetProperty("steps").EnumerateArray());
            cursor=page.GetProperty("nextCursor").ValueKind==JsonValueKind.Null?-1:page.GetProperty("nextCursor").GetInt32();
        }while(cursor!=-1);
        Assert.Equal(manual+1,frames.Count);
        Assert.True(frames[1].GetProperty("decisionMilliseconds").GetInt64()>=20);
        Assert.True(frames[2].GetProperty("decisionMilliseconds").GetInt64()>=20);
        Assert.Contains(frames.Skip(1),x=>x.GetProperty("side").GetInt32()==0);
        Assert.Contains(frames.Skip(1),x=>x.GetProperty("side").GetInt32()==1);
        Assert.Equal(final.LastEventSequence,frames[^1].GetProperty("update").GetProperty("snapshot").GetProperty("lastEventSequence").GetUInt64());

        async Task<JsonElement> Action(HttpClient client,string kind,string[] ids)=>await SocialFixture.Post(client,room+"/draft/actions",new{
            requestId=SocialFixture.Id(),draftId=draft.GetProperty("id").GetString(),version=draft.GetProperty("version").GetInt32(),kind,heroIds=ids});
        }
        finally
        {
            await using var db=new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
            await db.OpenAsync();using var q=new MySqlCommand("DELETE FROM arena_room WHERE id=@id",db);
            q.Parameters.AddWithValue("@id",roomId);await q.ExecuteNonQueryAsync();
        }
    }
}
