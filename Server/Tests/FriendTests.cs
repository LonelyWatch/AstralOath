using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AstralOath.Server.Social;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Xunit;
using static SocialFixture;

public sealed class FriendTests
{
    private const string ListPath = "/api/friends";
    private const string Actions = ListPath + "/actions";
    private const string Search = ListPath + "/search";
    private static object Act(string kind, string playerId, string relationId = "", string? requestId = null) =>
        new { kind, playerId, relationId, requestId = requestId ?? Id() };

    private static JsonElement[] Rows(JsonElement page, string tab) => page.GetProperty(tab).EnumerateArray().ToArray();
    private static string Field(JsonElement row, string key) => row.GetProperty(key).GetString()!;
    private static async Task<string> Request(HttpClient from, string to) =>
        Field(await Post(from, Actions, Act("request", to)), "relationId");

    private static async Task Error(HttpClient client, string path, object input, HttpStatusCode status, string code)
    {
        using var response = await client.PostAsJsonAsync(path, input);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, Field(await response.Content.ReadFromJsonAsync<JsonElement>(), "code"));
    }

    [MySqlFact]
    public async Task IncomingChangesWakeOnlyTheRecipientWithoutChatInvalidation()
    {
        await using var f = await Create();
        var (first, _) = await f.Guest(); using var alice = first;
        var (second, b) = await f.Guest(); using var bob = second;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        const string channel = "/api/chat/channels/9081";
        using var stream = await bob.GetAsync(channel + "/events", HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        using var other = await alice.GetAsync(channel + "/events", HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        using var inbox = new StreamReader(await stream.Content.ReadAsStreamAsync(deadline.Token));
        using var sender = new StreamReader(await other.Content.ReadAsStreamAsync(deadline.Token));
        Assert.Equal("{\"kind\":\"sync\"}", await inbox.ReadLineAsync(deadline.Token));
        Assert.Equal("{\"kind\":\"sync\"}", await sender.ReadLineAsync(deadline.Token));

        var relation = await Request(alice, b);
        const string changed = "{\"kind\":\"heartbeat\",\"friendsChanged\":true}";
        Assert.Equal(changed, await inbox.ReadLineAsync(deadline.Token));
        Assert.Single(Rows(await Get(bob, ListPath), "incoming"));
        await Post(alice, Actions, Act("cancel", b, relation));
        Assert.Equal(changed, await inbox.ReadLineAsync(deadline.Token));
        Assert.Empty(Rows(await Get(bob, ListPath), "incoming"));
        await Post(alice, channel + "/messages", new { requestId = Id(), kind = "text", text = "频道" });
        Assert.Equal("{\"kind\":\"chat\"}", await sender.ReadLineAsync(deadline.Token));
        Assert.Equal("{\"kind\":\"chat\"}", await inbox.ReadLineAsync(deadline.Token));
    }

    [MySqlFact]
    public async Task OnlyTargetCanAcceptAndRetriesCannotResurrectRemovedFriends()
    {
        await using var f = await Create();
        var (first, a) = await f.Guest(); using var alice = first;
        var (second, b) = await f.Guest(); using var bob = second;
        var (third, _) = await f.Guest(); using var stranger = third;
        var id = Id();
        object request = Act("request", b, requestId: id);
        var writes = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Post(alice, Actions, request)));
        var relation = Field(writes[0], "relationId");
        Assert.True(Guid.TryParseExact(relation, "N", out _));
        Assert.All(writes, w => Assert.Equal(relation, Field(w, "relationId")));
        Assert.Equal("outgoing", Field(Assert.Single(Rows(await Get(alice, ListPath), "outgoing")), "relation"));
        Assert.Equal(a, Field(Assert.Single(Rows(await Get(bob, ListPath), "incoming")), "playerId"));
        await Error(alice, Actions, Act("accept", b, relation), HttpStatusCode.Conflict, "friend_changed");
        await Error(stranger, Actions, Act("accept", a, relation), HttpStatusCode.Conflict, "friend_changed");
        await Error(alice, Actions, Act("cancel", b, relation, id), HttpStatusCode.Conflict, "request_conflict");
        object accept = Act("accept", a, relation);
        Assert.Equal("friend", Field(await Post(bob, Actions, accept), "relation"));
        await using var resumed = f.Restart();
        using var again = resumed.CreateBattleClient();
        again.DefaultRequestHeaders.Authorization = alice.DefaultRequestHeaders.Authorization;
        var page = await Get(again, ListPath);
        Assert.Empty(Rows(page, "outgoing"));
        Assert.Equal(b, Field(Assert.Single(Rows(page, "friends")), "playerId"));
        Assert.True(Rows(page, "friends")[0].GetProperty("addedAtUnixSeconds").GetInt64() > 0);
        Assert.Equal(a, Field(Assert.Single(Rows(await Get(bob, ListPath), "friends")), "playerId"));
        var profile = await Get(again, "/api/profile/players/" + b);
        Assert.Equal(1, profile.GetProperty("friendCount").GetInt32());
        Assert.Equal(20, profile.GetProperty("friendCapacity").GetInt32());
        Assert.Equal("friend", Field(profile, "friendRelation"));
        Assert.Equal(relation, Field(profile, "friendRelationId"));
        await Post(again, Actions, Act("remove", b, relation));
        await Post(bob, Actions, accept);
        Assert.Empty(Rows(await Get(bob, ListPath), "friends"));
        Assert.Equal(0, (await Get(bob, "/api/profile/me")).GetProperty("friendCount").GetInt32());
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='friend.request' AND actor_id=@p", a));
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='friend.accept' AND actor_id=@p", b));
        Assert.Equal(1, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation='friend.remove' AND actor_id=@p", a));
    }

    [MySqlFact]
    public async Task OppositeRequestsSerializeAndOldInvitesCannotChangeTheNextOne()
    {
        await using var f = await Create();
        var (first, a) = await f.Guest(); using var alice = first;
        var (second, b) = await f.Guest(); using var bob = second;
        using var one = await alice.PostAsJsonAsync(Actions, Act("request", b));
        Assert.Equal(HttpStatusCode.OK, one.StatusCode);
        string old = Field(await one.Content.ReadFromJsonAsync<JsonElement>(), "relationId");
        await Error(bob, Actions, Act("cancel", a, old), HttpStatusCode.Conflict, "friend_changed");
        await Post(alice, Actions, Act("cancel", b, old));
        var next = await Request(alice, b);
        Assert.NotEqual(next, old);
        await Error(bob, Actions, Act("accept", a, old), HttpStatusCode.Conflict, "friend_changed");
        await Post(bob, Actions, Act("decline", a, next));
        Assert.Empty(Rows(await Get(alice, ListPath), "outgoing"));
        var both = await Task.WhenAll(alice.PostAsJsonAsync(Actions, Act("request", b)),
            bob.PostAsJsonAsync(Actions, Act("request", a)));
        Assert.Single(both, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(both, r => r.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in both) response.Dispose();
        var left = await Get(alice, ListPath);
        var right = await Get(bob, ListPath);
        Assert.Single(Rows(left, "incoming").Concat(Rows(right, "incoming")));
        Assert.Single(Rows(left, "outgoing").Concat(Rows(right, "outgoing")));
        Assert.Empty(Rows(left, "friends"));
    }

    [MySqlFact]
    public async Task ExactNicknameUidAndRecommendationsRespectRealmAndDoNotLeakPrivateFields()
    {
        await using var f = await Create();
        using var anon = f.Factory.CreateBattleClient();
        using var unauthorized = await anon.GetAsync(ListPath);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        var (first, a) = await f.Guest(); using var alice = first;
        string name = Name();
        var (second, b) = await f.Guest(name); using var bob = second;
        var (third, other) = await f.Guest(name); using var outsider = third;
        await using var db = new MySqlConnection(Environment.GetEnvironmentVariable("ASTRALOATH_MYSQL_TEST"));
        await db.OpenAsync();
        using var setup = new MySqlCommand("""
            INSERT INTO player_realm_membership VALUES ('other', @other, UTC_TIMESTAMP(6), UTC_TIMESTAMP(6), true);
            INSERT INTO player_realm_membership VALUES ('undying-memory', @b, UTC_TIMESTAMP(6)-INTERVAL 4 HOUR, UTC_TIMESTAMP(6)-INTERVAL 3 HOUR, true);
            INSERT INTO player_rank_progress VALUES (@b, 'undying-memory', (SELECT experience FROM player_rank_level_config WHERE `rank`=6));
            """, db);
        setup.Parameters.AddWithValue("@other", other);
        setup.Parameters.AddWithValue("@b", b);
        await setup.ExecuteNonQueryAsync();
        using var denied = await outsider.GetAsync(ListPath);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await Error(alice, Actions, Act("request", a), HttpStatusCode.BadRequest, "friend_self");
        await Error(alice, Actions, Act("request", other), HttpStatusCode.NotFound, "profile_not_found");
        await Error(alice, Search, new { mode = "uid", query = "123" }, HttpStatusCode.BadRequest, "invalid_player_uid");
        await Error(alice, Search, new { mode = "all", query = "%" }, HttpStatusCode.BadRequest, "invalid_friend_query");
        var query = new { mode = "nickname", query = name.ToUpperInvariant() };
        var found = Assert.Single(Rows(await Post(alice, Search, query), "players"));
        Assert.Equal(b, Field(found, "playerId"));
        Assert.Equal(6, found.GetProperty("rank").GetInt32());
        Assert.InRange(found.GetProperty("lastActiveSeconds").GetInt64(), 10800L, 10860L);
        Assert.False(found.GetProperty("online").GetBoolean());
        Assert.Equal("none", Field(found, "relation"));
        Assert.False(found.TryGetProperty("email", out _));
        Assert.False(found.TryGetProperty("token", out _));
        Assert.False(found.TryGetProperty("experience", out _));
        Assert.Empty(Rows(await Post(alice, Search, new { mode = "nickname", query = name[..5] }), "players"));
        var invite = await Request(alice, b);
        var byUid = await Post(alice, Search, new { mode = "uid", query = Field(found, "uid") });
        Assert.Equal(invite, Field(Assert.Single(Rows(byUid, "players")), "relationId"));
        var page = await Get(alice, ListPath + "?page=1");
        Assert.DoesNotContain(Rows(page, "recommendations"), p => new[] { a, b, other }.Contains(Field(p, "playerId")));
        Assert.Equal("incoming", Field(await Get(bob, "/api/profile/players/" + a), "friendRelation"));
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM inventory_capacity WHERE player_id=@p", b));
    }

    [MySqlFact]
    public async Task LiveConnectionsAreCountedUntilTheLastConnectionCloses()
    {
        await using var f = await Create();
        var (first, a) = await f.Guest(); using var alice = first;
        var (second, b) = await f.Guest(); using var bob = second;
        await Request(alice, b);
        var events = f.Factory.Services.GetRequiredService<ChannelChatEvents>();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        async Task<bool> Seen() => Assert.Single(Rows(await Get(alice, ListPath), "outgoing")).GetProperty("online").GetBoolean();
        Assert.False(await Seen());
        using (var stream = await bob.GetAsync("/api/chat/channels/256/events", HttpCompletionOption.ResponseHeadersRead, deadline.Token))
        {
            using (var duplicate = await bob.GetAsync("/api/chat/channels/254/events", HttpCompletionOption.ResponseHeadersRead, deadline.Token))
                Assert.True(await Seen());
            Assert.True((await Get(alice, "/api/profile/players/" + b)).GetProperty("online").GetBoolean());
            deadline.Cancel();
        }
        for (int i = 0; i < 30 && events.SubscriptionCount != 0; i++) await Task.Delay(20);
        Assert.False(await Seen());
    }

    [MySqlFact]
    public async Task ConcurrentAcceptsCannotExceedTheFriendLimit()
    {
        await using var f = await Create();
        var (first, a) = await f.Guest(); using var owner = first;
        var before = await Get(owner, ListPath);
        Assert.Equal(20, before.GetProperty("capacity").GetInt32());
        Assert.Equal(20, before.GetProperty("requestCapacity").GetInt32());
        for (int i = 0; i < 19; i++)
        {
            var (guest, id) = await f.Guest(); using var other = guest;
            var invite = await Request(other, a);
            await Post(owner, Actions, Act("accept", id, invite));
        }
        var (second, b) = await f.Guest(); using var bob = second;
        var (third, c) = await f.Guest(); using var carol = third;
        var one = await Request(bob, a);
        var two = await Request(carol, a);
        var ends = await Task.WhenAll(owner.PostAsJsonAsync(Actions, Act("accept", b, one)),
            owner.PostAsJsonAsync(Actions, Act("accept", c, two)));
        Assert.Single(ends, x => x.StatusCode == HttpStatusCode.OK);
        Assert.Single(ends, x => x.StatusCode == HttpStatusCode.Conflict);
        foreach (var response in ends) response.Dispose();
        var after = await Get(owner, ListPath);
        Assert.Equal(20, Rows(after, "friends").Length);
        Assert.Single(Rows(after, "incoming"));
        var (fourth, d) = await f.Guest(); using var extra = fourth;
        await Error(extra, Actions, Act("request", a), HttpStatusCode.Conflict, "friend_target_capacity");
        await Error(owner, Actions, Act("request", d), HttpStatusCode.Conflict, "friend_capacity");
    }

    [MySqlFact]
    public async Task PendingLimitsAreIndependentAndCancelFreesBothSlots()
    {
        await using var f = await Create();
        var (first, a) = await f.Guest(); using var alice = first;
        var (second, b) = await f.Guest(); using var bob = second;
        string outgoing = await Request(alice, b);
        for (int i = 0; i < 19; i++)
        {
            var (guest, id) = await f.Guest(); using var other = guest;
            await Request(alice, id);
            await Request(other, b);
        }
        var (extra, x) = await f.Guest(); using var another = extra;
        await Error(alice, Actions, Act("request", x), HttpStatusCode.Conflict, "friend_request_capacity");
        await Error(another, Actions, Act("request", b), HttpStatusCode.Conflict, "friend_inbox_full");
        Assert.Equal(20, Rows(await Get(alice, ListPath), "outgoing").Length);
        Assert.Equal(20, Rows(await Get(bob, ListPath), "incoming").Length);
        await Post(alice, Actions, Act("cancel", b, outgoing));
        await Request(alice, x);
        await Request(another, b);
        var state = await Get(another, ListPath);
        Assert.Equal(a, Field(Assert.Single(Rows(state, "incoming")), "playerId"));
        Assert.Equal(b, Field(Assert.Single(Rows(state, "outgoing")), "playerId"));
    }

    [MySqlFact]
    public async Task RefreshChangesRecommendationsAndRejectsInvalidClientData()
    {
        await using var f = await Create();
        var (first, a) = await f.Guest(); using var alice = first;
        for (int i = 0; i < 12; i++)
        {
            var (guest, _) = await f.Guest();
            guest.Dispose();
        }
        var page = Rows(await Get(alice, ListPath), "recommendations");
        Assert.Equal(10, page.Length);
        Assert.All(page, p => Assert.Equal("none", Field(p, "relation")));
        Assert.DoesNotContain(page, p => Field(p, "playerId") == a);
        var next = Rows(await Get(alice, ListPath + "?page=1"), "recommendations");
        Assert.NotEmpty(next);
        Assert.False(page.Select(x => Field(x,"playerId")).SequenceEqual(next.Select(x => Field(x,"playerId"))));
        await Error(alice, Actions, Act("request", "invalid"), HttpStatusCode.BadRequest, "invalid_friend_action");
        await Error(alice, Actions, Act("request", Field(page[0], "playerId"), Id()),
            HttpStatusCode.BadRequest, "invalid_friend_action");
        await Error(alice, Actions, Act("accept", Field(page[0], "playerId")),
            HttpStatusCode.BadRequest, "invalid_friend_action");
        using var illegal = await alice.PostAsJsonAsync(Actions, new
        {
            requestId = Id(), kind = "request", playerId = Field(page[0], "playerId"), realmId = "other"
        });
        Assert.Equal(HttpStatusCode.BadRequest, illegal.StatusCode);
        Assert.Empty(Rows(await Get(alice, ListPath), "outgoing"));
        Assert.Equal(0, await f.Count("SELECT COUNT(*) FROM game_operation_audit WHERE operation LIKE 'friend.%' AND actor_id=@p", a));
    }
}
