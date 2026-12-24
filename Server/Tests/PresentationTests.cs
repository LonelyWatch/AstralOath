using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Battle;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class PresentationTests
{
    private static readonly string A=new('a',32),B=new('b',32);
    [Fact]
    public void OnlyTheActualKnownSignedIdentityIsAdmitted()
    {
        PresentationGate.RequireClient(A,A);
        foreach(string? supplied in new[]{null,"",B,A.ToUpperInvariant(),"../outside"})
        {var e=Assert.Throws<AstralOath.Server.Arena.ArenaProblem>(()=>PresentationGate.RequireClient(A,supplied));Assert.Equal("battle_presentation_changed",e.Code);}
        var unavailable=Assert.Throws<AstralOath.Server.Arena.ArenaProblem>(()=>PresentationGate.RequireClient("",A));Assert.Equal(503,unavailable.Status);
    }
    [MySqlFact]
    public async Task OldAndMissingHeadersCannotCreateOrJoinANewRoom()
    {
        await using var f=await SocialFixture.Create();var (host,id)=await f.Guest();using(host)
        await using(var app=f.Factory.WithWebHostBuilder(b=>b.ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(new Dictionary<string,string?>{{"BattleReplay:PresentationArchiveId",A}}))))
        using(var c=app.CreateClient())
        {
            await ArenaAdmissionTests.Qualify(f,id);
            c.DefaultRequestHeaders.Authorization=host.DefaultRequestHeaders.Authorization;
            await Rejected(c,"/api/arena/rooms",new{name="version",rule="basic",allowChat=true},"battle_presentation_changed");
            c.DefaultRequestHeaders.Add("X-Astral-Presentation",B);
            await Rejected(c,"/api/arena/rooms",new{name="version",rule="basic",allowChat=true},"battle_presentation_changed");
            c.DefaultRequestHeaders.Remove("X-Astral-Presentation");c.DefaultRequestHeaders.Add("X-Astral-Presentation",A);
            var room=await SocialFixture.Post(c,"/api/arena/rooms",new{name="version",rule="basic",allowChat=true});
            string roomId=room.GetProperty("room").GetProperty("id").GetString()!;
            Assert.NotEmpty(roomId);
            using var leave=await c.PostAsJsonAsync("/api/arena/rooms/"+roomId+"/leave",new{});Assert.Equal(HttpStatusCode.NoContent,leave.StatusCode);
        }
    }
    [MySqlFact]
    public async Task ADeploymentChangeRequiresReopeningTheFrozenRoomInsteadOfRelabelingIt()
    {
        await using var f=await SocialFixture.Create();var (host,hostId)=await f.Guest();var (guest,guestId)=await f.Guest();using(host)using(guest)
        await using(var oldApp=f.Factory.WithWebHostBuilder(b=>b.ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(new Dictionary<string,string?>{{"BattleReplay:PresentationArchiveId",A}}))))
        await using(var newApp=f.Factory.WithWebHostBuilder(b=>b.ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(new Dictionary<string,string?>{{"BattleReplay:PresentationArchiveId",B}}))))
        using(var a=oldApp.CreateClient())using(var b=newApp.CreateClient())
        {
            await ArenaAdmissionTests.Qualify(f,hostId);
            await ArenaAdmissionTests.Qualify(f,guestId);
            a.DefaultRequestHeaders.Authorization=host.DefaultRequestHeaders.Authorization;a.DefaultRequestHeaders.Add("X-Astral-Presentation",A);
            var made=await SocialFixture.Post(a,"/api/arena/rooms",new{name="frozen",rule="basic",allowChat=true});string room=made.GetProperty("room").GetProperty("id").GetString()!;
            b.DefaultRequestHeaders.Authorization=guest.DefaultRequestHeaders.Authorization;b.DefaultRequestHeaders.Add("X-Astral-Presentation",B);
            await Rejected(b,"/api/arena/rooms/"+room+"/join",new{},"battle_presentation_changed");
            b.DefaultRequestHeaders.Authorization=host.DefaultRequestHeaders.Authorization;
            await Rejected(b,"/api/arena/rooms/"+room+"/draft/start",new{requestId=SocialFixture.Id()},"battle_presentation_changed");
            // Leaving remains possible; an obsolete client must not be trapped in a stale room.
            using var left=await b.PostAsJsonAsync("/api/arena/rooms/"+room+"/leave",new{});Assert.Equal(HttpStatusCode.NoContent,left.StatusCode);
        }
    }
    private static async Task Rejected(HttpClient c,string path,object body,string code)
    {using var r=await c.PostAsJsonAsync(path,body);Assert.Equal(HttpStatusCode.Conflict,r.StatusCode);Assert.Equal(code,(await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());}

    [MySqlFact]
    public async Task TowerAdmissionPrecedesCostsAndCannotRelabelAnExistingAttempt()
    {
        await using var f=await SocialFixture.Create();var (guest,owner)=await f.Guest();using var a=guest;
        var ids=InventoryTests.AssertStarters(await InventoryTests.Read(a,default));
        var body=new{requestId=SocialFixture.Id(),heroInstanceIds=ids};
        const string route="/api/arena/tower/stages/1/challenge";
        var before=await SocialFixture.Get(a,"/api/arena/tower");
        a.DefaultRequestHeaders.Remove("X-Astral-Presentation");
        await Rejected(a,route,body,"battle_presentation_changed");
        Assert.Equal(before.GetProperty("flags").GetInt32(),(await SocialFixture.Get(a,"/api/arena/tower")).GetProperty("flags").GetInt32());
        a.DefaultRequestHeaders.Add("X-Astral-Presentation",A);
        var opened=await SocialFixture.Post(a,route,body);string id=opened.GetProperty("roomId").GetString()!;
        await using var app=f.Factory.WithWebHostBuilder(b=>b.ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(new Dictionary<string,string?>{{"BattleReplay:PresentationArchiveId",B}})));
        using var b=app.CreateClient();b.DefaultRequestHeaders.Authorization=a.DefaultRequestHeaders.Authorization;b.DefaultRequestHeaders.Add("X-Astral-Presentation",B);
        await Rejected(b,route,body,"battle_presentation_changed");
        using(var read=await b.GetAsync("/api/arena/tower/battles/"+id))
        {Assert.Equal(HttpStatusCode.Conflict,read.StatusCode);Assert.Equal("battle_presentation_changed",(await read.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());}
        Assert.Equal(before.GetProperty("flags").GetInt32()-1,(await SocialFixture.Get(b,"/api/arena/tower")).GetProperty("flags").GetInt32());
        // The existing frozen metadata stays unchanged; history does not require the new identity.
        await using var db=new MySqlConnector.MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));await db.OpenAsync();
        using var query=new MySqlConnector.MySqlCommand("SELECT id,JSON_UNQUOTE(JSON_EXTRACT(metadata,'$.presentation.archiveId')),completed_at IS NOT NULL FROM battle_record WHERE source_id=@id",db);query.Parameters.AddWithValue("@id",id);
        string record;bool completed;
        await using(var row=await query.ExecuteReaderAsync()){Assert.True(await row.ReadAsync());record=row.GetUInt64(0).ToString();Assert.Equal(A,row.GetString(1));completed=row.GetBoolean(2);}
        b.DefaultRequestHeaders.Remove("X-Astral-Presentation");
        Assert.Equal(HttpStatusCode.OK,(await b.GetAsync("/api/battle-records?scope=mine")).StatusCode);
        if(completed)Assert.Equal(HttpStatusCode.OK,(await b.GetAsync("/api/battle-records/"+record)).StatusCode);
    }
}
