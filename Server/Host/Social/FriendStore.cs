using System.Data;
using System.Globalization;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using MySqlConnector;
using static AstralOath.Server.Social.SocialData;

namespace AstralOath.Server.Social;

internal sealed class FriendStore(string? connectionString, ChannelChatEvents events)
{
    internal const int Capacity = 20;
    private const int RequestCapacity = 20;
    private const int RecommendationCount = 10;
    private const string Operations = "player_friend_operation";

    // Use the index for each endpoint of the pair. Every relation is viewed from @me.
    private const string Edges = """
        WITH edges AS (
            SELECT high_id AS other, low_sent AS sent, relation_id, requested_at, accepted_at
            FROM player_friend WHERE realm_id=@r AND low_id=@me
            UNION ALL
            SELECT low_id AS other, NOT low_sent AS sent, relation_id, requested_at, accepted_at
            FROM player_friend WHERE realm_id=@r AND high_id=@me
        )

        """;
    private const string People = $"""
        FROM arena_player p
        JOIN player_public_identity u ON u.player_id=p.id
        LEFT JOIN edges e ON e.other=p.id
        LEFT JOIN player_realm_membership m ON m.player_id=p.id AND m.realm_id=@r{PlayerPresence.Join}
        LEFT JOIN player_profile s ON s.player_id=p.id AND s.realm_id=@r
        LEFT JOIN player_rank_progress pr ON pr.player_id=p.id AND pr.realm_id=@r
        WHERE p.id<>@me AND
        """ + PlayerNicknameRegistry.RealmMembershipPredicate;
    private const string SelectRows = Edges + $"""
        SELECT p.id,u.uid,p.display_name,p.avatar_id,COALESCE(s.greeting,''),COALESCE(pr.experience,0),
            CASE WHEN e.other IS NULL THEN 'none' WHEN e.accepted_at IS NOT NULL THEN 'friend'
                 WHEN e.sent THEN 'outgoing' ELSE 'incoming' END,
            COALESCE(e.relation_id,''),
            TIMESTAMPDIFF(SECOND,{PlayerPresence.LastActive},UTC_TIMESTAMP(6)),
            COALESCE(TIMESTAMPDIFF(SECOND,'1970-01-01',COALESCE(e.accepted_at,e.requested_at)),0)

        """ + People;

    internal async Task<FriendPage> Read(string player, int page, CancellationToken ct)
    {
        if (page < 0) throw new SocialProblem(400, "invalid_friend_query");
        await using var db = await Open(connectionString, ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var ranks = await PlayerRank.Read(db, tx, ct);
        var connected = await Rows(db, tx, ranks, player, """
             AND e.other IS NOT NULL ORDER BY COALESCE(e.accepted_at,e.requested_at) DESC,p.id
            """, ct);
        int offset = 0;
        if (page != 0)
        {
            using var count = Sql(db, tx, Edges + "SELECT COUNT(*) " + People + " AND e.other IS NULL",
                ("@r", Realm), ("@me", player));
            long total = Convert.ToInt64(await count.ExecuteScalarAsync(ct));
            var pages = (total + RecommendationCount - 1) / RecommendationCount;
            if (pages > 0) offset = checked((int)(page % pages * RecommendationCount));
        }
        var recommended = await Rows(db, tx, ranks, player, $"""
             AND e.other IS NULL ORDER BY {PlayerPresence.LastActive} DESC,p.id
             LIMIT @limit OFFSET @offset
            """, ct, ("@limit", RecommendationCount), ("@offset", offset));
        await tx.CommitAsync(ct);
        return new(Capacity, RequestCapacity, connected.Where(x => x.Relation == "friend").ToArray(),
            connected.Where(x => x.Relation == "incoming").ToArray(),
            connected.Where(x => x.Relation == "outgoing").ToArray(), recommended);
    }

    internal async Task<FriendRow[]> Search(string player, FriendSearch input, CancellationToken ct)
    {
        string filter;
        object value;
        switch (input.Mode)
        {
            case "nickname":
                filter = " AND p.display_name=@query ORDER BY p.id LIMIT 20";
                value = PlayerNicknameRegistry.Normalize(Text(input.Query, 24, false, "invalid_friend_query"));
                break;
            case "uid":
                var uid = input.Query?.Trim();
                if (uid?.Length != 10 || uid[0] == '0' || uid.Any(c => c is < '0' or > '9'))
                    throw new SocialProblem(400, "invalid_player_uid");
                filter = " AND u.uid=@query";
                value = long.Parse(uid, CultureInfo.InvariantCulture);
                break;
            default:
                throw new SocialProblem(400, "invalid_friend_query");
        }
        await using var db = await Open(connectionString, ct);
        var ranks = await PlayerRank.Read(db, null, ct);
        return await Rows(db, null, ranks, player, filter, ct, ("@query", value));
    }

    private async Task<FriendRow[]> Rows(MySqlConnection db, MySqlTransaction? tx, PlayerRank ranks,
        string player, string filter, CancellationToken ct, params (string,object?)[] parameters)
    {
        using var q = Sql(db, tx, SelectRows + filter, [("@r", Realm), ("@me", player), .. parameters]);
        await using var r = await q.ExecuteReaderAsync(ct);
        List<FriendRow> results = [];
        while (await r.ReadAsync(ct))
        {
            string id = r.GetString(0);
            bool online = events.IsOnline(Realm, id);
            results.Add(new(id, r.GetInt64(1).ToString(CultureInfo.InvariantCulture), r.GetString(2), r.GetString(3),
                r.GetString(4), ranks.Level(r.GetInt64(5)), r.GetString(6), r.GetString(7), online,
                online ? 0 : Math.Max(0, r.GetInt64(8)), r.GetInt64(9)));
        }
        return results.ToArray();
    }

    internal sealed record Summary(int Friends, int Incoming, int Outgoing, string Relation, string RelationId);
    internal static async Task<Summary> Describe(MySqlConnection db, MySqlTransaction? tx, string player,
        string other, CancellationToken ct)
    {
        using var q = Sql(db, tx, Edges + """
            SELECT COUNT(accepted_at),
                COUNT(IF(accepted_at IS NULL AND NOT sent,1,NULL)),
                COUNT(IF(accepted_at IS NULL AND sent,1,NULL)),
                MAX(IF(e.other=@other,IF(accepted_at IS NOT NULL,'friend',IF(sent,'outgoing','incoming')),NULL)),
                MAX(IF(e.other=@other,relation_id,NULL))
            FROM edges e JOIN arena_player p ON p.id=e.other WHERE
            """ + PlayerNicknameRegistry.RealmMembershipPredicate,
            ("@r", Realm), ("@me", player), ("@other", other));
        await using var row = await q.ExecuteReaderAsync(ct);
        await row.ReadAsync(ct);
        return new(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2),
            row.IsDBNull(3) ? "none" : row.GetString(3), row.IsDBNull(4) ? "" : row.GetString(4));
    }

    internal async Task<FriendReceipt> Change(string player, FriendAction input, CancellationToken ct)
    {
        string request = Id(input.RequestId);
        if (!Guid.TryParseExact(input.PlayerId, "N", out var id) || id == Guid.Empty)
            throw new SocialProblem(400, "invalid_friend_action");
        string target = id.ToString("N");
        if (target == player) throw new SocialProblem(400, "friend_self");
        string expected = input.Kind switch
        {
            "request" => "none",
            "accept" or "decline" => "incoming",
            "cancel" => "outgoing",
            "remove" => "friend",
            _ => throw new SocialProblem(400, "invalid_friend_action")
        };
        string relation = input.RelationId ?? "";
        if (expected == "none" ? relation.Length != 0 : !Guid.TryParseExact(relation, "N", out _))
            throw new SocialProblem(400, "invalid_friend_action");
        relation = relation.ToLowerInvariant();
        byte[] fingerprint = Fingerprint(new { input.Kind, target, relation });
        await using var db = await Open(connectionString, ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Lock both participants in the same order for crossed requests and concurrent
        // accepts. Limit checks and changes to the pair must share these locks.
        bool lowSent = string.CompareOrdinal(player, target) < 0;
        string low = lowSent ? player : target;
        string high = lowSent ? target : player;
        foreach (var owner in new[] { low, high })
        {
            using var q = Sql(db, tx, "SELECT p.id FROM arena_player p WHERE p.id=@p AND " +
                PlayerNicknameRegistry.RealmMembershipPredicate + " FOR UPDATE", ("@p", owner), ("@r", Realm));
            if (await q.ExecuteScalarAsync(ct) is null) throw new SocialProblem(404, "profile_not_found");
        }
        if (await Receipt<FriendReceipt>(db, tx, Operations, player, request, fingerprint, ct) is { } saved)
        {
            await tx.CommitAsync(ct);
            return saved;
        }
        var mine = await Describe(db, tx, player, target, ct);
        if (mine.Relation != expected || mine.RelationId != relation) throw new SocialProblem(409, "friend_changed");
        if (input.Kind is "request" or "accept")
        {
            var theirs = await Describe(db, tx, target, player, ct);
            if (mine.Friends >= Capacity) throw new SocialProblem(409, "friend_capacity");
            if (theirs.Friends >= Capacity) throw new SocialProblem(409, "friend_target_capacity");
            if (input.Kind == "request")
            {
                if (mine.Outgoing >= RequestCapacity) throw new SocialProblem(409, "friend_request_capacity");
                if (theirs.Incoming >= RequestCapacity) throw new SocialProblem(409, "friend_inbox_full");
            }
        }

        string next = input.Kind switch { "request" => "outgoing", "accept" => "friend", _ => "none" };
        if (input.Kind == "request") relation = Guid.NewGuid().ToString("N");
        const string where = " WHERE realm_id=@r AND low_id=@low AND high_id=@high AND relation_id=@relation";
        string write = input.Kind switch
        {
            "request" => """
                INSERT INTO player_friend(realm_id,low_id,high_id,low_sent,relation_id,requested_at)
                VALUES(@r,@low,@high,@sent,@relation,UTC_TIMESTAMP(6))
                """,
            "accept" => "UPDATE player_friend SET accepted_at=UTC_TIMESTAMP(6)" + where,
            _ => "DELETE FROM player_friend" + where
        };
        using var update = Sql(db, tx, write, ("@r", Realm), ("@low", low), ("@high", high), ("@sent", lowSent),
            ("@relation", relation));
        if (await update.ExecuteNonQueryAsync(ct) != 1) throw new SocialProblem(409, "friend_changed");
        await OperationAudit.Record(db, tx, "friend." + input.Kind, "arena_player", player, "arena_player", target, null, ct);
        var result = new FriendReceipt(target, next, next == "none" ? "" : relation);
        await SaveReceipt(db, tx, Operations, player, request, fingerprint, result, ct);
        await tx.CommitAsync(ct);
        if (input.Kind is "request" or "cancel") events.RefreshFriends(Realm, target);
        return result;
    }
}
