using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MySqlConnector;
using Xunit;

[Collection("Dungeon squads")]
public sealed class DungeonSquadTests
{
    private const string Api = "/api/dungeons/squads";
    private const string Realm = "undying-memory";

    [MySqlFact]
    public async Task SquadListsExposeTheAuthoritativeConfiguredMaximum()
    {
        await using var social=await SocialFixture.Create();var (client,_)=await social.Guest();using var account=client;
        var read=await SocialFixture.Get(client,Api);
        Assert.True(read.TryGetProperty("maximumSquads",out var maximum),"The Add button needs the server's configurable capacity.");
        Assert.Equal(SourceRules().GetProperty("maxSquadCount").GetInt32(),maximum.GetInt32());
    }

    [MySqlFact]
    public async Task NewPlayerGetsConfiguredIndependentEmptySquads()
    {
        await using var social = await SocialFixture.Create();
        var (client, owner) = await social.Guest(); using var account = client;
        var read = await SocialFixture.Get(client, Api);
        Assert.Equal(1, read.GetProperty("selectedSquad").GetInt32());
        var squads = read.GetProperty("squads").EnumerateArray().ToArray();
        var source = SourceRules();
        Assert.Equal(source.GetProperty("squadCount").GetInt32(), squads.Length);
        for (int i = 0; i < squads.Length; i++)
        {
            Assert.Equal(i + 1, squads[i].GetProperty("number").GetInt32());
            Assert.Equal(source.GetProperty("namePattern").GetString()!.Replace("{number}", (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)), squads[i].GetProperty("name").GetString());
            Assert.Equal(new[] { "", "", "", "" }, Slots(squads[i]));
        }
        Assert.Equal(0, await social.Count("SELECT COUNT(*) FROM arena_tower_squad WHERE player_id=@p", owner));
    }

    [MySqlFact]
    public async Task GapsEmptyTeamsAndSelectionPersistAcrossHostRestartWithoutArenaState()
    {
        await using var f = await Fixture.Create(); var (client, owner, heroes) = await f.Player(); using var account = client;
        var slots = new[] { "", heroes[0], "", heroes[1] };
        var saved = await Save(client, 3, slots);
        Assert.Equal(slots, Slots(Squad(saved, 3)));
        var selected = await Select(client, 3);
        Assert.Equal(3, selected.GetProperty("selectedSquad").GetInt32());
        using var restarted = f.Social.Restart(); using var next = restarted.CreateBattleClient();
        next.DefaultRequestHeaders.Authorization = client.DefaultRequestHeaders.Authorization;
        var read = await SocialFixture.Get(next, Api);
        Assert.Equal(3, read.GetProperty("selectedSquad").GetInt32());
        Assert.Equal(slots, Slots(Squad(read, 3)));
        Assert.Equal(new[] { "", "", "", "" }, Slots(Squad(await Save(next, 3, []), 3)));
        Assert.Equal(new[] { "", heroes[0], "", "" }, Slots(Squad(await Save(next, 3, [null, heroes[0], ""]), 3)));
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM arena_tower_squad WHERE player_id=@player", ("@player", owner)));
    }

    [MySqlFact]
    public async Task InvalidSlotsForeignOwnersAndDuplicateTemplatesCannotReplaceAValidSquad()
    {
        await using var f = await Fixture.Create(); var (client, owner, heroes) = await f.Player(); using var account = client;
        var (other, _, foreign) = await f.Player(); using var outsider = other;
        var valid = new[] { "", heroes[0], "", heroes[1] };
        await Save(client, 2, valid);
        string clone = SocialFixture.Id();
        await f.Execute("INSERT INTO inventory_hero(instance_id,player_id,realm_id,template_id,level,stars) SELECT @id,player_id,realm_id,template_id,level,stars FROM inventory_hero WHERE instance_id=@hero", ("@id", clone), ("@hero", heroes[0]));
        foreach (var input in new string?[][] { [heroes[0], heroes[0].ToUpperInvariant()], [heroes[0], clone], ["not-a-guid"], [heroes[0], "", "", "", ""] })
            await Reject(client, Api + "/2", new { heroInstanceIds = input }, HttpStatusCode.BadRequest);
        await Reject(client, Api + "/2", new { heroInstanceIds = foreign }, HttpStatusCode.NotFound);
        Assert.Equal(valid, Slots(Squad(await SocialFixture.Get(client, Api), 2)));
        Assert.All((await SocialFixture.Get(outsider, Api)).GetProperty("squads").EnumerateArray(), s => Assert.All(Slots(s), id => Assert.Empty(id)));
        int count = (await SocialFixture.Get(client, Api)).GetProperty("squads").GetArrayLength();
        foreach (int invalid in new[] { 0, -1, count + 1 })
        {
            await Reject(client, Api + "/" + invalid, new { heroInstanceIds = Array.Empty<string>() }, HttpStatusCode.BadRequest);
            await Reject(client, Api + "/selected/" + invalid, new { }, HttpStatusCode.BadRequest);
        }
        using var anonymous = f.Social.Factory.CreateBattleClient();
        using var anonymousRead = await anonymous.GetAsync(Api);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymousRead.StatusCode);
    }

    [MySqlFact]
    public async Task ExplicitForeignRealmIdentityCannotReadOrWriteSquads()
    {
        await using var f = await Fixture.Create(); var (client, owner) = await f.Social.Guest(); using var account = client;
        await f.Execute("INSERT INTO player_realm_membership(realm_id,player_id,first_entered_at,last_entered_at,registered) VALUES('foreign-test',@player,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),FALSE)", ("@player", owner));
        foreach (var path in new[] { Api, Api + "/1", Api + "/selected/1" })
        {
            using var response = path == Api ? await client.GetAsync(path) : await client.PutAsJsonAsync(path, new { heroInstanceIds = Array.Empty<string>() });
            Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden);
        }
    }

    [MySqlFact]
    public async Task InitialRulesOnlySeedNewPlayersAndMaximumNeverHidesPersistedSquads()
    {
        await using var f = await Fixture.Create(); var (client, _, heroes) = await f.Player(); using var account = client;
        int initial=(await SocialFixture.Get(client,Api)).GetProperty("squads").GetArrayLength();
        await f.Rule(7, "副本队伍{number}");
        var expanded = await SocialFixture.Get(client, Api);
        Assert.Equal(initial, expanded.GetProperty("squads").GetArrayLength());
        var (newAccount,_)=await f.Social.Guest();using var newcomer=newAccount;
        Assert.Equal(7,(await SocialFixture.Get(newcomer,Api)).GetProperty("squads").GetArrayLength());
        int added=initial+1;await SocialFixture.Post(client,Api,new{number=added});
        await Save(client, added, [heroes[0]]); await Select(client, added);
        using(var rename=await client.PutAsJsonAsync(Api+"/"+added,new{number=added,name="Custom",heroInstanceIds=new[]{heroes[0],"","",""}}))
            Assert.Equal(HttpStatusCode.OK,rename.StatusCode);
        await f.Rule(2, "新的队伍{number}",initial);
        var shrunk = await SocialFixture.Get(client, Api);
        Assert.Equal(added, shrunk.GetProperty("squads").GetArrayLength());
        Assert.Equal(added, shrunk.GetProperty("selectedSquad").GetInt32());
        Assert.Equal("Custom",Squad(shrunk,added).GetProperty("name").GetString());
        using(var capped=await client.PostAsJsonAsync(Api,new{number=added+1}))Assert.Equal(HttpStatusCode.Conflict,capped.StatusCode);
        await f.Rule(7, "再次命名{number}",20);
        var restored = await SocialFixture.Get(client, Api);
        Assert.Equal(added, restored.GetProperty("selectedSquad").GetInt32());
        Assert.Equal(new[] { heroes[0], "", "", "" }, Slots(Squad(restored, added)));
        Assert.Equal("Custom", Squad(restored, added).GetProperty("name").GetString());
        Assert.Equal("再次命名1",Squad(restored,1).GetProperty("name").GetString());
        await f.Execute("UPDATE dungeon_squad_rule SET name_pattern='missing-placeholder' WHERE realm_id=@realm");
        using var broken = await client.GetAsync(Api);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, broken.StatusCode);
    }

    [MySqlFact]
    public async Task RetriesDoNotDuplicateAuditAndAuditFailureRollsBackBothSaveAndSelection()
    {
        await using var f = await Fixture.Create(); var (client, owner, heroes) = await f.Player(); using var account = client;
        await Save(client, 1, [heroes[0]]); await Save(client, 1, [heroes[0].ToUpperInvariant()]);
        Assert.Equal(1, await f.Audits(owner, "dungeon.squad.save"));
        await Select(client, 2); await Select(client, 2);
        Assert.Equal(1, await f.Audits(owner, "dungeon.squad.select"));
        string trigger = "SquadFail" + SocialFixture.Id()[..10];
        await f.Execute($"CREATE TRIGGER `{trigger}` BEFORE INSERT ON game_operation_audit FOR EACH ROW BEGIN IF NEW.actor_id='{owner}' AND NEW.operation LIKE 'dungeon.squad.%' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Controlled squad audit failure'; END IF; END");
        try
        {
            await Reject(client, Api + "/1", new { heroInstanceIds = new[] { heroes[1] } }, HttpStatusCode.ServiceUnavailable);
            await Reject(client, Api + "/selected/3", new { }, HttpStatusCode.ServiceUnavailable);
        }
        finally { await f.Execute($"DROP TRIGGER `{trigger}`"); }
        var after = await SocialFixture.Get(client, Api);
        Assert.Equal(new[] { heroes[0], "", "", "" }, Slots(Squad(after, 1)));
        Assert.Equal(2, after.GetProperty("selectedSquad").GetInt32());
        Assert.Equal(1, await f.Audits(owner, "dungeon.squad.save"));
        Assert.Equal(1, await f.Audits(owner, "dungeon.squad.select"));
    }

    [MySqlFact]
    public async Task RenamedPveSquadsUseArenaNameLimitsAndPersistWithoutResettingSlots()
    {
        await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
        var slots=new[]{"",heroes[0],"",heroes[1]};await Save(client,2,slots);
        foreach(var (name,invalid) in new[]{(new string('A',16),new string('A',17)),(new string('队',14),new string('队',15)),("队"+new string('A',13),"队"+new string('A',14))})
        {
            using var write=await client.PutAsJsonAsync(Api+"/2",new{number=2,name,heroInstanceIds=slots});
            Assert.Equal(HttpStatusCode.OK,write.StatusCode);
            var saved=await write.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(name,Squad(saved,2).GetProperty("name").GetString());
            await Reject(client,Api+"/2",new{number=2,name=invalid,heroInstanceIds=slots},HttpStatusCode.BadRequest);
            Assert.Equal(name,Squad(await SocialFixture.Get(client,Api),2).GetProperty("name").GetString());
        }
        foreach(string invalid in new[]{" ","<b>name</b>","bad\nname"})
            await Reject(client,Api+"/2",new{number=2,name=invalid,heroInstanceIds=slots},HttpStatusCode.BadRequest);
        var before=await SocialFixture.Get(client,Api);string last=Squad(before,2).GetProperty("name").GetString()!;
        await Save(client,2,slots); // Omitted name preserves the separately persisted custom name.
        using var restarted=f.Social.Restart();using var reopened=restarted.CreateBattleClient();
        reopened.DefaultRequestHeaders.Authorization=client.DefaultRequestHeaders.Authorization;
        var read=await SocialFixture.Get(reopened,Api);
        Assert.Equal(last,Squad(read,2).GetProperty("name").GetString());Assert.Equal(slots,Slots(Squad(read,2)));
        Assert.Equal(0,await f.Count("SELECT COUNT(*) FROM arena_tower_squad WHERE player_id=@player",("@player",owner)));
    }

    [MySqlFact]
    public async Task AddingTheSameNextNumberTwiceCreatesAndSelectsOnePersistentIndependentSquad()
    {
        await using var f=await Fixture.Create();var (client,owner,_)=await f.Player();using var account=client;
        int initial=(await SocialFixture.Get(client,Api)).GetProperty("squads").GetArrayLength(),nextNumber=initial+1;
        var concurrent=await Task.WhenAll(SocialFixture.Post(client,Api,new{number=nextNumber}),SocialFixture.Post(client,Api,new{number=nextNumber}));
        var added=concurrent[0];Assert.Equal(nextNumber,concurrent[1].GetProperty("squads").GetArrayLength());
        Assert.Equal(nextNumber,added.GetProperty("selectedSquad").GetInt32());
        Assert.Equal(nextNumber,added.GetProperty("squads").GetArrayLength());
        var retry=await SocialFixture.Post(client,Api,new{number=nextNumber});
        Assert.Equal(nextNumber,retry.GetProperty("squads").GetArrayLength());
        Assert.Equal(1,await f.Audits(owner,"dungeon.squad.add"));
        using(var gap=await client.PostAsJsonAsync(Api,new{number=nextNumber+2}))Assert.Equal(HttpStatusCode.Conflict,gap.StatusCode);
        using var restarted=f.Social.Restart();using var reopened=restarted.CreateBattleClient();
        reopened.DefaultRequestHeaders.Authorization=client.DefaultRequestHeaders.Authorization;
        var saved=await SocialFixture.Get(reopened,Api);
        Assert.Equal(nextNumber,saved.GetProperty("selectedSquad").GetInt32());Assert.Equal(nextNumber,saved.GetProperty("squads").GetArrayLength());
        var (other,_)=await f.Social.Guest();using var outsider=other;
        Assert.Equal(initial,(await SocialFixture.Get(outsider,Api)).GetProperty("squads").GetArrayLength());
    }

    [MySqlFact]
    public async Task FailedAuditRollsBackRenamingAddingAndSelectionTogether()
    {
        await using var f=await Fixture.Create();var (client,owner,heroes)=await f.Player();using var account=client;
        var before=await SocialFixture.Get(client,Api);int initial=before.GetProperty("squads").GetArrayLength();
        string original=Squad(before,1).GetProperty("name").GetString()!,trigger="SquadEditFail"+SocialFixture.Id()[..10];
        await f.Execute($"CREATE TRIGGER `{trigger}` BEFORE INSERT ON game_operation_audit FOR EACH ROW BEGIN IF NEW.actor_id='{owner}' AND NEW.operation LIKE 'dungeon.squad.%' THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT='Controlled squad edit audit failure'; END IF; END");
        try
        {
            await Reject(client,Api+"/1",new{number=1,name="Changed",heroInstanceIds=new[]{heroes[0],"","",""}},HttpStatusCode.ServiceUnavailable);
            using var add=await client.PostAsJsonAsync(Api,new{number=initial+1});Assert.Equal(HttpStatusCode.ServiceUnavailable,add.StatusCode);
        }
        finally{await f.Execute($"DROP TRIGGER `{trigger}`");}
        var after=await SocialFixture.Get(client,Api);
        Assert.Equal(original,Squad(after,1).GetProperty("name").GetString());Assert.All(Slots(Squad(after,1)),Assert.Empty);
        Assert.Equal(initial,after.GetProperty("squads").GetArrayLength());Assert.Equal(1,after.GetProperty("selectedSquad").GetInt32());
        Assert.Equal(0,await f.Audits(owner,"dungeon.squad.add"));Assert.Equal(0,await f.Audits(owner,"dungeon.squad.save"));
    }

    private static JsonElement Squad(JsonElement list, int number) => list.GetProperty("squads").EnumerateArray().Single(s => s.GetProperty("number").GetInt32() == number);
    private static JsonElement SourceRules()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Config", "Dungeons"))) root = root.Parent;
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root?.FullName ?? throw new InvalidOperationException("Repository source missing."), "Config", "Dungeons", "Squads.json")));
        return document.RootElement.Clone();
    }
    private static string[] Slots(JsonElement squad) => squad.GetProperty("heroInstanceIds").EnumerateArray().Select(s => s.GetString()!).ToArray();
    private static async Task<JsonElement> Save(HttpClient client, int number, string?[] slots)
    { using var response = await client.PutAsJsonAsync(Api + "/" + number, new { heroInstanceIds = slots }); Assert.Equal(HttpStatusCode.OK, response.StatusCode); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
    private static async Task<JsonElement> Select(HttpClient client, int number)
    { using var response = await client.PutAsJsonAsync(Api + "/selected/" + number, new { }); Assert.Equal(HttpStatusCode.OK, response.StatusCode); return await response.Content.ReadFromJsonAsync<JsonElement>(); }
    private static async Task Reject(HttpClient client, string path, object body, HttpStatusCode status)
    { using var response = await client.PutAsJsonAsync(path, body); Assert.Equal(status, response.StatusCode); }

    private sealed class Fixture : IAsyncDisposable
    {
        internal required SocialFixture Social;
        internal required MySqlConnection Db;
        private int savedCount;
        private int savedMaximum;
        private string savedPattern = "";
        internal static async Task<Fixture> Create()
        {
            var social = await SocialFixture.Create(); var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")); await db.OpenAsync();
            var fixture = new Fixture { Social = social, Db = db };
            using var query = new MySqlCommand("SELECT squad_count,max_count,name_pattern FROM dungeon_squad_rule WHERE realm_id=@realm", db);
            query.Parameters.AddWithValue("@realm", Realm);
            await using var row = await query.ExecuteReaderAsync();
            Assert.True(await row.ReadAsync()); fixture.savedCount = row.GetInt32(0); fixture.savedMaximum=row.GetInt32(1); fixture.savedPattern = row.GetString(2);
            return fixture;
        }
        internal async Task<(HttpClient, string, string[])> Player()
        { var (client, owner) = await Social.Guest(); var heroes = InventoryTests.AssertStarters(await InventoryTests.Read(client, default)); return (client, owner, heroes); }
        internal Task Rule(int count, string pattern,int? maximum=null) => Execute("UPDATE dungeon_squad_rule SET squad_count=@count,max_count=COALESCE(@maximum,max_count),name_pattern=@pattern WHERE realm_id=@realm", ("@count", count),("@maximum",maximum.HasValue?maximum.Value:DBNull.Value), ("@pattern", pattern));
        internal async Task<int> Execute(string sql, params (string Key, object Value)[] args)
        { using var query = Query(sql, args); return await query.ExecuteNonQueryAsync(); }
        internal async Task<long> Count(string sql, params (string Key, object Value)[] args)
        { using var query = Query(sql, args); return Convert.ToInt64(await query.ExecuteScalarAsync()); }
        internal Task<long> Audits(string owner, string operation) => Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@player AND operation=@operation", ("@player", owner), ("@operation", operation));
        private MySqlCommand Query(string sql, (string Key, object Value)[] args)
        { var query = new MySqlCommand(sql, Db); query.Parameters.AddWithValue("@realm", Realm); foreach (var (key, value) in args) query.Parameters.AddWithValue(key, value); return query; }
        public async ValueTask DisposeAsync()
        { try { await Rule(savedCount, savedPattern,savedMaximum); } finally { await Db.DisposeAsync(); await Social.DisposeAsync(); } }
    }
}
