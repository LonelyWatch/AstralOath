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
    public async Task LiveRuleCountAndNamePatternApplyToExistingPlayersAndShrinkKeepsHiddenSquads()
    {
        await using var f = await Fixture.Create(); var (client, _, heroes) = await f.Player(); using var account = client;
        await f.Rule(7, "副本队伍{number}");
        var expanded = await SocialFixture.Get(client, Api);
        Assert.Equal(7, expanded.GetProperty("squads").GetArrayLength());
        Assert.Equal("副本队伍7", Squad(expanded, 7).GetProperty("name").GetString());
        await Save(client, 7, [heroes[0]]); await Select(client, 7);
        await f.Rule(2, "新的队伍{number}");
        var shrunk = await SocialFixture.Get(client, Api);
        Assert.Equal(2, shrunk.GetProperty("squads").GetArrayLength());
        Assert.Equal(1, shrunk.GetProperty("selectedSquad").GetInt32());
        await Reject(client, Api + "/selected/7", new { }, HttpStatusCode.BadRequest);
        await f.Rule(7, "再次命名{number}");
        var restored = await SocialFixture.Get(client, Api);
        Assert.Equal(1, restored.GetProperty("selectedSquad").GetInt32());
        Assert.Equal(new[] { heroes[0], "", "", "" }, Slots(Squad(restored, 7)));
        Assert.Equal("再次命名7", Squad(restored, 7).GetProperty("name").GetString());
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
        private string savedPattern = "";
        internal static async Task<Fixture> Create()
        {
            var social = await SocialFixture.Create(); var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST")); await db.OpenAsync();
            var fixture = new Fixture { Social = social, Db = db };
            using var query = new MySqlCommand("SELECT squad_count,name_pattern FROM dungeon_squad_rule WHERE realm_id=@realm", db);
            query.Parameters.AddWithValue("@realm", Realm);
            await using var row = await query.ExecuteReaderAsync();
            Assert.True(await row.ReadAsync()); fixture.savedCount = row.GetInt32(0); fixture.savedPattern = row.GetString(1);
            return fixture;
        }
        internal async Task<(HttpClient, string, string[])> Player()
        { var (client, owner) = await Social.Guest(); var heroes = InventoryTests.AssertStarters(await InventoryTests.Read(client, default)); return (client, owner, heroes); }
        internal Task Rule(int count, string pattern) => Execute("UPDATE dungeon_squad_rule SET squad_count=@count,name_pattern=@pattern WHERE realm_id=@realm", ("@count", count), ("@pattern", pattern));
        internal async Task<int> Execute(string sql, params (string Key, object Value)[] args)
        { using var query = Query(sql, args); return await query.ExecuteNonQueryAsync(); }
        internal async Task<long> Count(string sql, params (string Key, object Value)[] args)
        { using var query = Query(sql, args); return Convert.ToInt64(await query.ExecuteScalarAsync()); }
        internal Task<long> Audits(string owner, string operation) => Count("SELECT COUNT(*) FROM game_operation_audit WHERE actor_id=@player AND operation=@operation", ("@player", owner), ("@operation", operation));
        private MySqlCommand Query(string sql, (string Key, object Value)[] args)
        { var query = new MySqlCommand(sql, Db); query.Parameters.AddWithValue("@realm", Realm); foreach (var (key, value) in args) query.Parameters.AddWithValue(key, value); return query; }
        public async ValueTask DisposeAsync()
        { try { await Rule(savedCount, savedPattern); } finally { await Db.DisposeAsync(); await Social.DisposeAsync(); } }
    }
}
