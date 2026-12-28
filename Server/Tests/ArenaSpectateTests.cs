using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using MySqlConnector;
using Xunit;

// Every test host's match worker scans the same schema. In these tests only the
// explicitly requested maintenance host may race the manual pass.
[CollectionDefinition("Arena spectator maintenance", DisableParallelization = true)]
public sealed class ArenaSpectatorMaintenanceCollection { }

[Collection("Arena spectator maintenance")]
public sealed class ArenaSpectateTests
{
    [MySqlFact]
    public async Task OwnerCanSwapVacateAndReplaceBothSeatsThenWatchWithoutPlaying()
    {
        await using var s = await Scenario.Create(2);
        var seats = s.Room + "/seats";
        var ready = s.Room + "/draft/ready";
        object Pair(string left, string right) => new { left, right };
        var swap = Pair(s.GuestId, s.HostId);
        using (var forbidden = await s.Guest.PostAsJsonAsync(seats, swap))
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        using (var invalid = await s.Host.PostAsJsonAsync(seats, Pair(s.GuestId, s.GuestId)))
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using (var outside = await s.Host.PostAsJsonAsync(seats, Pair(SocialFixture.Id(), s.GuestId)))
            Assert.Equal(HttpStatusCode.Conflict, outside.StatusCode);

        await SocialFixture.Post(s.Guest, ready, new { ready = true });
        var moved = await SocialFixture.Post(s.Host, seats, swap);
        Assert.Empty(moved.GetProperty("readyPlayerIds").EnumerateArray());
        Assert.Equal(s.HostId, moved.GetProperty("room").GetProperty("host").GetProperty("id").GetString());
        Assert.Equal(s.GuestId, moved.GetProperty("seats").GetProperty("left").GetString());
        Assert.Equal(s.HostId, moved.GetProperty("seats").GetProperty("right").GetString());
        await SocialFixture.Post(s.Host, seats, Pair("", ""));
        using (var empty = await s.Host.PostAsJsonAsync(s.Room + "/draft/start", new { requestId = SocialFixture.Id() }))
            Assert.Equal(HttpStatusCode.Conflict, empty.StatusCode);
        var assigned = Pair(s.ObserverId, s.GuestId);
        await SocialFixture.Post(s.Host, seats, assigned);
        var recovered = await s.Observer.GetFromJsonAsync<JsonElement>("/api/arena/rooms/current");
        Assert.Equal(s.ObserverId, recovered.GetProperty("seats").GetProperty("left").GetString());
        using (var denied = await s.Host.PostAsJsonAsync(ready, new { ready = true }))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        var start = new { requestId = SocialFixture.Id(), requireReady = true };
        await SocialFixture.Post(s.Guest, ready, new { ready = true });
        using (var early = await s.Host.PostAsJsonAsync(s.Room + "/draft/start", start))
            Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        await SocialFixture.Post(s.Observer, ready, new { ready = true });
        var repeated = await SocialFixture.Post(s.Host, seats, assigned);
        Assert.Equal(2, repeated.GetProperty("readyPlayerIds").GetArrayLength());
        var draft = await SocialFixture.Post(s.Host, s.Room + "/draft/start", start);
        Assert.Equal("spectator", draft.GetProperty("mySide").GetString());
        Assert.Equal(s.ObserverId, draft.GetProperty("host").GetProperty("player").GetProperty("id").GetString());
        Assert.Equal(s.GuestId, draft.GetProperty("guest").GetProperty("player").GetProperty("id").GetString());
        using (var busy = await s.Host.PostAsJsonAsync(seats, swap))
            Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
        using (var denied = await s.Host.GetAsync(s.Room + "/draft"))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var actor = await s.Observer.GetFromJsonAsync<JsonElement>(s.Room + "/draft");
        Assert.Equal("host", actor.GetProperty("mySide").GetString());
        var picks = actor.GetProperty("eligibleHeroIds").EnumerateArray().Take(2).Select(x => x.GetString()!).ToArray();
        await s.Action(s.Observer, actor, "preban", picks);
        var retry = await SocialFixture.Post(s.Host, s.Room + "/draft/start", start);
        Assert.Equal(draft.GetProperty("id").GetString(), retry.GetProperty("id").GetString());
        Assert.Empty(retry.GetProperty("host").GetProperty("prebans").EnumerateArray());
        var watching = await s.Host.GetFromJsonAsync<JsonElement>(s.Room + "/spectate");
        Assert.Equal("spectator", watching.GetProperty("viewerRole").GetString());
    }

    [MySqlFact]
    public async Task OnlyOwnerMayEditRoomAndNoPasswordIsReturned()
    {
        await using var s = await Scenario.Create(0);
        var settings = s.Room + "/settings";
        var edit = new { name = "修改房间名称", rule = "basic", password = "0268", allowChat = false };
        using (var denied = await s.Guest.PostAsJsonAsync(settings, edit))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await SocialFixture.Post(s.Guest, s.Room + "/draft/ready", new { ready = true });
        var updated = await SocialFixture.Post(s.Host, settings, edit);
        Assert.Equal(edit.name, updated.GetProperty("room").GetProperty("name").GetString());
        Assert.True(updated.GetProperty("room").GetProperty("requiresPassword").GetBoolean());
        Assert.False(updated.GetProperty("room").TryGetProperty("password", out _));
        using (var denied = await s.Guest.PostAsJsonAsync(s.Room + "/messages", new { text = "disabled" }))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var changed = await SocialFixture.Post(s.Host, settings, new
            { name = edit.name, rule = "round", password = "", keepPassword = true, allowChat = true });
        Assert.Empty(changed.GetProperty("readyPlayerIds").EnumerateArray());
        using (var denied = await s.Outsider.PostAsJsonAsync(s.Room + "/join", new { password = "" }))
            Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await SocialFixture.Post(s.Outsider, s.Room + "/join", new { password = edit.password });
        using (var left = await s.Outsider.PostAsJsonAsync(s.Room + "/leave", new { })) left.EnsureSuccessStatusCode();
        await SocialFixture.Post(s.Host, settings, new { name = edit.name, rule = "basic", password = "", allowChat = true });
        await s.Start();
        using var busy = await s.Host.PostAsJsonAsync(settings, edit);
        Assert.Equal(HttpStatusCode.Conflict, busy.StatusCode);
    }

    [MySqlFact]
    public async Task DepartingFighterClearsReadinessAndLeavesTheirSeatVacant()
    {
        await using var s = await Scenario.Create(0);
        await SocialFixture.Post(s.Host, s.Room + "/seats", new { left = s.ObserverId, right = s.GuestId });
        await SocialFixture.Post(s.Observer, s.Room + "/draft/ready", new { ready = true });
        using (var left = await s.Guest.PostAsJsonAsync(s.Room + "/leave", new { })) left.EnsureSuccessStatusCode();
        var current = await s.Host.GetFromJsonAsync<JsonElement>(s.Room);
        Assert.Empty(current.GetProperty("readyPlayerIds").EnumerateArray());
        Assert.Equal(s.ObserverId, current.GetProperty("seats").GetProperty("left").GetString());
        Assert.Equal("", current.GetProperty("seats").GetProperty("right").GetString());
    }

    [MySqlFact]
    public async Task JoinedObserverReadsMaskedDraftWithoutAcquiringEitherSeat()
    {
        await using var s=await Scenario.Create(2);var initial=await s.Start();string[] heroes=initial.GetProperty("eligibleHeroIds").EnumerateArray().Take(2).Select(x=>x.GetString()!).ToArray();var changed=await s.Action(s.Host,initial,"preban",heroes);
        var view=await s.Watch();Assert.Equal("spectator",view.GetProperty("viewerRole").GetString());Assert.False(view.GetProperty("canCommand").GetBoolean());Assert.False(view.GetProperty("canReady").GetBoolean());
        var draft=view.GetProperty("draft");Assert.Equal("spectator",draft.GetProperty("mySide").GetString());Assert.True(draft.GetProperty("host").GetProperty("submitted").GetBoolean());Assert.Empty(draft.GetProperty("host").GetProperty("prebans").EnumerateArray());Assert.Empty(draft.GetProperty("guest").GetProperty("prebans").EnumerateArray());Assert.Equal(JsonValueKind.Null,draft.GetProperty("host").GetProperty("ban").ValueKind);
        Assert.Equal(s.HostId,view.GetProperty("host").GetProperty("id").GetString());Assert.Equal(JsonValueKind.Null,view.GetProperty("host").GetProperty("pvpRankId").ValueKind);Assert.Equal(JsonValueKind.Null,view.GetProperty("host").GetProperty("guildName").ValueKind);
        Assert.Equal(AstralOath.Server.Entry.EntryEndpoints.RealmId,view.GetProperty("realmId").GetString());
        using(var seated=await s.Host.GetAsync(s.Room+"/spectate"))
        {
            Assert.Equal(HttpStatusCode.Forbidden,seated.StatusCode);
            Assert.Equal("spectator_seated",(await seated.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
        using(var outside=await s.Outsider.GetAsync(s.Room+"/spectate"))Assert.Equal(HttpStatusCode.Forbidden,outside.StatusCode);
        using(var privateDraft=await s.Observer.GetAsync(s.Room+"/draft"))Assert.Equal(HttpStatusCode.Forbidden,privateDraft.StatusCode);
        foreach(string route in new[]{"/draft/actions","/draft/preview"})
        {
            object body=route.EndsWith("preview")?new{draftId=changed.GetProperty("id").GetString(),version=changed.GetProperty("version").GetInt32(),sequence=1,heroId=heroes[0]}:route.EndsWith("ready")?new{ready=true}:new{requestId=SocialFixture.Id(),draftId=changed.GetProperty("id").GetString(),version=changed.GetProperty("version").GetInt32(),kind="preban",heroIds=heroes};
            using var forbidden=await s.Observer.PostAsJsonAsync(s.Room+route,body);Assert.Equal(HttpStatusCode.Forbidden,forbidden.StatusCode);
        }
        using(var denied=await s.Observer.PostAsJsonAsync(s.Room+"/draft/ready",new{ready=true}))
        {
            Assert.Equal(HttpStatusCode.Conflict,denied.StatusCode);
            Assert.Equal("draft_already_started",(await denied.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }
        string original=await s.State();await s.Watch();Assert.Equal(original,await s.State());
        await s.Observer.PostAsJsonAsync(s.Room+"/leave",new{});Assert.Equal(original,await s.State());
    }

    [MySqlFact]
    public async Task SpectatorGetCannotAdvanceExpiredDraftButAuthorityMaintenanceCan()
    {
        await using var s=await Scenario.Create(2);using var maintenance=s.MaintenanceHost();var initial=await s.Start();
        await using(var guard=await s.HoldRoom(shared:true))
        {
            await s.Update("state=JSON_SET(state,'$.DeadlineAt',@value)",DateTimeOffset.UtcNow.AddSeconds(-1).ToString("O"));string expired=await s.State();
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(2));
            for(int i=0;i<3;i++){var view=await s.Watch(deadline.Token);Assert.Equal(initial.GetProperty("version").GetInt32(),view.GetProperty("draft").GetProperty("version").GetInt32());Assert.Equal(expired,await s.State());}
        }
        await s.Tick();var progressed=await s.Watch();Assert.True(progressed.GetProperty("draft").GetProperty("version").GetInt32()>initial.GetProperty("version").GetInt32());Assert.Equal("pick",progressed.GetProperty("phase").GetString());
    }

    [MySqlFact]
    public async Task BattleObserverNeverReadiesOrCommandsAndOnlyJobAdvancesTimeout()
    {
        await using var s=await Scenario.Create(0);var state=await s.Start();var heroes=state.GetProperty("eligibleHeroIds").EnumerateArray().Take(10).Select(x=>x.GetString()!).ToArray();
        for(int i=0;i<10;i++)state=await s.Action(state.GetProperty("activeSide").GetString()=="host"?s.Host:s.Guest,state,"pick",heroes[i]);
        string[] Picks(string side)=>state.GetProperty(side).GetProperty("picks").EnumerateArray().Select(x=>x.GetString()!).ToArray();var host=Picks("host");var guest=Picks("guest");state=await s.Action(s.Host,state,"ban",guest[0]);state=await s.Action(s.Guest,state,"ban",host[0]);state=await s.Action(s.Host,state,"formation",host[1..]);state=await s.Action(s.Guest,state,"formation",guest[1..]);
        var first=await s.Watch();Assert.Equal("battle",first.GetProperty("phase").GetString());
        Assert.Equal(ArenaBattleCatalog.ReadEmbeddedCatalog().Hash,first.GetProperty("battle").GetProperty("catalogHash").GetString());
        var snapshot=first.GetProperty("battle").GetProperty("snapshot");string battleId=state.GetProperty("battleId").GetString()!;
        var command=new BattlePreviewCommand((uint)snapshot.GetProperty("rulesVersion").GetInt32(),1,SocialFixture.Id(),snapshot.GetProperty("currentActorId").GetString()!,"unowned.skill","unowned.target",false,state.GetProperty("contentHash").GetString()!){BattleId=battleId};
        using(var denied=await s.Observer.PostAsJsonAsync(s.Room+"/battle/commands",command))Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        using(var denied=await s.Observer.PostAsJsonAsync(s.Room+"/battle/ready",new{battleId,commandSequence=0,eventSequence=snapshot.GetProperty("lastEventSequence").GetUInt64(),actorId=snapshot.GetProperty("currentActorId").GetString()}))Assert.Equal(HttpStatusCode.Forbidden,denied.StatusCode);
        long count;
        using var maintenance=s.MaintenanceHost();
        await using(var guard=await s.HoldRoom(shared:true))
        {
            await s.ExpireBattleClock();string expired=await s.State();count=await s.Commands();
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(2));
            for(int i=0;i<3;i++){await s.Watch(deadline.Token);Assert.Equal(expired,await s.State());Assert.Equal(count,await s.Commands());}
        }
        await s.Tick();Assert.Equal(count+1,await s.Commands());var advanced=await s.Watch();Assert.Equal(snapshot.GetProperty("lastCommandSequence").GetUInt64()+1,advanced.GetProperty("battle").GetProperty("snapshot").GetProperty("lastCommandSequence").GetUInt64());
        using(var changed=await s.Observer.GetAsync(s.Room+"/spectate?draftId="+SocialFixture.Id()))Assert.Equal(HttpStatusCode.Conflict,changed.StatusCode);
    }

    [MySqlFact]
    public Task FormationCommitNotifiesWaitingObserversAndSupportsLateJoin() => ObserveBattleStart(false);

    [MySqlFact]
    public Task FormationTimeoutNotifiesWaitingObserversAndSupportsLateJoin() => ObserveBattleStart(true);

    private static async Task ObserveBattleStart(bool timeout)
    {
        await using var s = await Scenario.Create(0);
        var state = await s.Start();
        var heroes = state.GetProperty("eligibleHeroIds").EnumerateArray().Take(10).Select(x => x.GetString()!).ToArray();
        foreach (string hero in heroes)
            state = await s.Action(state.GetProperty("activeSide").GetString() == "host" ? s.Host : s.Guest, state, "pick", hero);
        string[] Picks(string side) => state.GetProperty(side).GetProperty("picks").EnumerateArray().Select(x => x.GetString()!).ToArray();
        var host = Picks("host");
        var guest = Picks("guest");
        state = await s.Action(s.Host, state, "ban", guest[0]);
        state = await s.Action(s.Guest, state, "ban", host[0]);
        state = await s.Action(s.Host, state, "formation", host[1..]);
        Assert.Equal("formation", (await s.Watch()).GetProperty("phase").GetString());

        using var changes = s.Factory.Services.GetRequiredService<ArenaRoomEvents>().Subscribe(s.Room.Split('/')[^1], RoomChange.Room);
        if (timeout)
        {
            await s.Update("state=JSON_SET(state,'$.DeadlineAt',@value)", DateTimeOffset.UtcNow.AddSeconds(-1).ToString("O"));
            await s.Tick();
        }
        else await s.Action(s.Guest, state, "formation", guest[1..]);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        Assert.Equal(RoomChange.Room, await changes.ReadAsync(deadline.Token));
        var opening = await s.Watch();
        Assert.Equal("battle", opening.GetProperty("phase").GetString());

        // A fourth account joins after an actual authoritative turn. Joining and observing
        // must leave the clock, ready flags, cursor and both player seats untouched.
        await s.ExpireBattleClock();
        await s.Tick();
        var live = await s.Watch();
        string saved = await s.State();
        long commands = await s.Commands();
        Assert.Equal(1L, commands);
        await SocialFixture.Post(s.Outsider, s.Room + "/join", new {});
        try
        {
            using var response = await s.Outsider.GetAsync(s.Room + "/spectate?after=0");
            response.EnsureSuccessStatusCode();
            var late = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("spectator", late.GetProperty("viewerRole").GetString());
            Assert.False(late.GetProperty("canCommand").GetBoolean());
            Assert.False(late.GetProperty("canReady").GetBoolean());
            Assert.Equal(state.GetProperty("id").GetString(), late.GetProperty("draftId").GetString());
            var battle = late.GetProperty("battle");
            var snapshot = battle.GetProperty("snapshot");
            Assert.Equal(live.GetProperty("battle").GetProperty("snapshot").GetRawText(), snapshot.GetRawText());
            Assert.Equal(8, snapshot.GetProperty("units").GetArrayLength());
            Assert.Equal(snapshot.GetProperty("currentActorId").GetString(), battle.GetProperty("clock").GetProperty("actorId").GetString());
            Assert.Equal(snapshot.GetProperty("lastEventSequence").GetUInt64(), battle.GetProperty("clock").GetProperty("eventSequence").GetUInt64());
            Assert.Equal(saved, await s.State());
            Assert.Equal(commands, await s.Commands());
        }
        finally { using var left = await s.Outsider.PostAsJsonAsync(s.Room + "/leave", new {}); }
    }

    [MySqlFact]
    public async Task AuthorityMaintenanceDoesNotWaitBehindOneBusyRoom()
    {
        await using var busy=await Scenario.Create(2);await busy.Start();
        await using var other=await Scenario.Create(2);var initial=await other.Start();
        using var maintenance=other.MaintenanceHost();
        await using var guard=await busy.HoldRoom(shared:false);
        await guard.ExpireDraft(busy.Room.Split('/')[^1]);
        await other.Update("state=JSON_SET(state,'$.DeadlineAt',@value)",DateTimeOffset.UtcNow.AddSeconds(-1).ToString("O"));
        string frozen=await guard.State(busy.Room.Split('/')[^1]);
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(2));
        await other.Tick(deadline.Token);
        Assert.Equal(frozen,await guard.State(busy.Room.Split('/')[^1]));
        Assert.True((await other.Watch()).GetProperty("draft").GetProperty("version").GetInt32()>initial.GetProperty("version").GetInt32());
    }

    [MySqlFact]
    public async Task MatchMaintenanceDoesNotOwnExpiredSeatPresence()
    {
        await using var s=await Scenario.Create(2);await s.Start();
        await s.Update("state=JSON_SET(state,'$.DeadlineAt',@value)",DateTimeOffset.UtcNow.AddSeconds(-1).ToString("O"));
        await using var db=new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));await db.OpenAsync();
        using(var expire=new MySqlCommand("UPDATE arena_room_member_lease SET expires_at=TIMESTAMPADD(SECOND,-1,UTC_TIMESTAMP(6)) WHERE player_id=@guest",db))
        {expire.Parameters.AddWithValue("@guest",s.GuestId);Assert.Equal(1,await expire.ExecuteNonQueryAsync());}
        string before=await s.State();long commands=await s.Commands();
        await s.Tick();
        using var members=new MySqlCommand("SELECT COUNT(*) FROM arena_room_member WHERE room_id=@room",db);members.Parameters.AddWithValue("@room",s.Room.Split('/')[^1]);
        Assert.Equal(3,Convert.ToInt32(await members.ExecuteScalarAsync()));
        Assert.Equal(before,await s.State());Assert.Equal(commands,await s.Commands());
    }

    [MySqlFact]
    public async Task MatchMaintenanceDoesNotSweepExpiredObserverPresence()
    {
        await using var s=await Scenario.Create(2);var initial=await s.Start();
        await s.Update("state=JSON_SET(state,'$.DeadlineAt',@value)",DateTimeOffset.UtcNow.AddSeconds(-1).ToString("O"));
        await using var db=new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));await db.OpenAsync();
        using(var expire=new MySqlCommand("UPDATE arena_room_member_lease SET expires_at=TIMESTAMPADD(SECOND,-1,UTC_TIMESTAMP(6)) WHERE player_id=@observer",db))
        {expire.Parameters.AddWithValue("@observer",s.ObserverId);Assert.Equal(1,await expire.ExecuteNonQueryAsync());}
        await s.Tick();
        using var members=new MySqlCommand("SELECT COUNT(*) FROM arena_room_member WHERE room_id=@room",db);members.Parameters.AddWithValue("@room",s.Room.Split('/')[^1]);
        Assert.Equal(3,Convert.ToInt32(await members.ExecuteScalarAsync()));
        using var state = JsonDocument.Parse(await s.State());
        Assert.Equal("pick", state.RootElement.GetProperty("Phase").GetString());
        Assert.Equal(initial.GetProperty("version").GetInt32() + 2, state.RootElement.GetProperty("Version").GetInt32());
    }

    [MySqlFact]
    public async Task ExactlyOneAuthorityMatchWorkerIsOwnedByTheServerHost()
    {
        await using var fixture=await SocialFixture.Create();using var client=fixture.Factory.CreateBattleClient();Assert.Single(fixture.Factory.Services.GetServices<IHostedService>(),x=>x.GetType().Name=="ArenaMatchTick");
    }

    sealed class Scenario:IAsyncDisposable
    {
        readonly SocialFixture data;internal readonly WebApplicationFactory<Program> Factory;internal HttpClient Host=null!,Guest=null!,Observer=null!,Outsider=null!;internal string HostId="",GuestId="",ObserverId="",Room="";readonly int prebans;
        Scenario(SocialFixture data, int prebans)
        {
            this.data = data;
            this.prebans = prebans;
            Factory = data.Factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            {
                foreach (var worker in services.Where(d => d.ServiceType == typeof(IHostedService) &&
                    d.ImplementationType?.Name is "ArenaMatchTick" or "ArenaRoomLeaseWorker").ToArray())
                    services.Remove(worker);
            }));
        }
        internal static async Task<Scenario>Create(int prebans){var s=new Scenario(await SocialFixture.Create(),prebans);(s.Host,s.HostId)=await s.Login();(s.Guest,s.GuestId)=await s.Login();(s.Observer,s.ObserverId)=await s.Login();(s.Outsider,_)=await s.Login();var room=await SocialFixture.Post(s.Host,"/api/arena/rooms",new{name="观众只读测试",rule="draft",allowChat=true,prebanCount=prebans,firstPick="host",banProtection=false});s.Room="/api/arena/rooms/"+room.GetProperty("room").GetProperty("id").GetString();await SocialFixture.Post(s.Guest,s.Room+"/join",new{});await SocialFixture.Post(s.Observer,s.Room+"/join",new{});return s;}
        async Task<(HttpClient, string)> Login()
        {
            var client = Factory.CreateBattleClient();
            // Qualifying through data.Factory would also start the background workers
            // on the original factory, letting them lock a room before the manual tick.
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await ArenaAdmissionTests.Authorize(Factory, client, "观众合同" + SocialFixture.Id()[..8], deadline.Token);
            var player = await Factory.Services.GetRequiredService<ArenaStore>()
                .Authenticate(client.DefaultRequestHeaders.Authorization!.ToString(), deadline.Token);
            Assert.NotNull(player);
            data.Track(player.Id);
            return (client, player.Id);
        }
        internal Task<JsonElement>Start()=>SocialFixture.Post(Host,Room+"/draft/start",new{requestId=SocialFixture.Id()});
        internal Task<JsonElement>Action(HttpClient actor,JsonElement state,string kind,params string[] heroes)=>SocialFixture.Post(actor,Room+"/draft/actions",new{requestId=SocialFixture.Id(),draftId=state.GetProperty("id").GetString(),version=state.GetProperty("version").GetInt32(),kind,heroIds=heroes});
        internal async Task<JsonElement>Watch(CancellationToken token=default){using var reply=await Observer.GetAsync(Room+"/spectate",token);Assert.Equal(HttpStatusCode.OK,reply.StatusCode);Assert.True(reply.Headers.CacheControl?.NoStore);return await reply.Content.ReadFromJsonAsync<JsonElement>(token);}
        internal HttpClient MaintenanceHost()=>data.Factory.CreateBattleClient();
        internal Task<RoomGuard>HoldRoom(bool shared)=>RoomGuard.Open(Room.Split('/')[^1],shared);
        internal async Task<string>State(){await using var db=new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));await db.OpenAsync();using var q=new MySqlCommand("SELECT state FROM arena_room_draft WHERE room_id=@room",db);q.Parameters.AddWithValue("@room",Room.Split('/')[^1]);return(string)(await q.ExecuteScalarAsync())!;}
        internal async Task<long>Commands(){await using var db=new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));await db.OpenAsync();using var q=new MySqlCommand("SELECT COUNT(*) FROM arena_battle_command c JOIN arena_room_draft d ON d.draft_id=c.draft_id WHERE d.room_id=@room",db);q.Parameters.AddWithValue("@room",Room.Split('/')[^1]);return Convert.ToInt64(await q.ExecuteScalarAsync());}
        internal async Task Update(string assignment,object value){await using var db=new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));await db.OpenAsync();using var q=new MySqlCommand("UPDATE arena_room_draft SET "+assignment+" WHERE room_id=@room",db);q.Parameters.AddWithValue("@room",Room.Split('/')[^1]);q.Parameters.AddWithValue("@value",value);Assert.Equal(1,await q.ExecuteNonQueryAsync());}
        internal async Task ExpireBattleClock()
        {
            var state=System.Text.Json.Nodes.JsonNode.Parse(await State())!;
            var clock=state["BattleClock"]!;
            long deadline=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()-1000;
            long presentation=deadline-clock["DecisionSeconds"]!.GetValue<int>()*1000L;
            clock["DeadlineUnixMilliseconds"]=deadline;
            clock["PresentationDeadlineUnixMilliseconds"]=presentation;
            clock["CreatedAtUnixMilliseconds"]=presentation-clock["PresentationWaitSeconds"]!.GetValue<int>()*1000L;
            await Update("state=@value",state.ToJsonString());
        }
        internal async Task Tick(CancellationToken token = default)
        {
            var store = Factory.Services.GetRequiredService<ArenaStore>();
            var catalog = Factory.Services.GetRequiredService<ArenaBattleCatalog>();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            deadline.CancelAfter(TimeSpan.FromSeconds(8));
            string? cursor = null;
            do
            {
                cursor = await store.AdvanceMatchPage(catalog, cursor, deadline.Token);
            } while (cursor is not null);
        }
        public async ValueTask DisposeAsync()
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            foreach (var client in new[] { Observer, Guest, Host })
                using (await client.PostAsJsonAsync(Room + "/leave", new { }, cleanup.Token)) { }
            Host.Dispose();Guest.Dispose();Observer.Dispose();Outsider.Dispose();
            await Factory.DisposeAsync();await data.DisposeAsync();
        }
    }

    sealed class RoomGuard(MySqlConnection db,MySqlTransaction tx):IAsyncDisposable
    {
        internal static async Task<RoomGuard>Open(string room,bool shared)
        {
            var db=new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));await db.OpenAsync();
            var tx=await db.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
            using var held=new MySqlCommand("SELECT id FROM arena_room WHERE id=@room "+(shared?"FOR SHARE":"FOR UPDATE"),db,tx);
            held.Parameters.AddWithValue("@room",room);Assert.NotNull(await held.ExecuteScalarAsync());return new(db,tx);
        }
        internal async Task ExpireDraft(string room)
        {
            using var write=new MySqlCommand("UPDATE arena_room_draft SET state=JSON_SET(state,'$.DeadlineAt',@value) WHERE room_id=@room",db,tx);
            write.Parameters.AddWithValue("@room",room);write.Parameters.AddWithValue("@value",DateTimeOffset.UtcNow.AddSeconds(-1).ToString("O"));Assert.Equal(1,await write.ExecuteNonQueryAsync());
        }
        internal async Task<string>State(string room){using var read=new MySqlCommand("SELECT state FROM arena_room_draft WHERE room_id=@room",db,tx);read.Parameters.AddWithValue("@room",room);return(string)(await read.ExecuteScalarAsync())!;}
        public async ValueTask DisposeAsync(){await tx.DisposeAsync();await db.DisposeAsync();}
    }
}
