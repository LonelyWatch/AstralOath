using System.Data;
using System.Security.Cryptography;
using System.Runtime.CompilerServices;
using AstralOath.Server.Foundation;
using AstralOath.Server.Entry;
using AstralOath.Server.Battle;
using MySqlConnector;

namespace AstralOath.Server.Arena;

internal sealed partial class ArenaStore(string? connectionString, ArenaRoomEvents events, ArenaBattleCatalog simulationCatalog, bool allowLegacyGuests = true)
{
    private const int Capacity = 50;
    private const int PinIterations = 100_000;
    private const int LeaseSeconds = 60;
    private const int SweepPageSize = 64;

    // Lease expiration and timed battle starts can occur inside many room operations.
    // Coalesce the room invalidation and only notify subscribers after commit.
    private readonly ConditionalWeakTable<MySqlTransaction, string> changedRooms = new();

    private async Task Commit(MySqlTransaction transaction, CancellationToken token, string? room = null, RoomChange changes = 0)
    {
        await transaction.CommitAsync(token);
        if (changedRooms.TryGetValue(transaction, out var changedRoom))
        {
            room = changedRoom;
            changes |= RoomChange.Room;
            changedRooms.Remove(transaction);
        }
        if (room != null && changes != 0) events.Publish(room, changes);
    }

    public bool AllowLegacyGuests => allowLegacyGuests;
    public bool IsConfigured => !string.IsNullOrWhiteSpace(connectionString);

    public async Task<ArenaSession> CreateSession(string name, string avatar, CancellationToken token)
    {
        var player = new ArenaPlayer(Guid.NewGuid().ToString("N"), name, avatar);
        byte[] secret = RandomNumberGenerator.GetBytes(32);
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        try { await AstralOath.Server.Entry.PlayerNicknameRegistry.Initial(connection, transaction, name, player.Id, false, token); }
        catch (AstralOath.Server.Entry.EntryProblem problem) { throw new ArenaProblem(problem.Status, problem.Code); }
        using var insert = Command(connection, transaction, """
            INSERT INTO arena_player (id, token_hash, display_name, avatar_id, created_at)
            VALUES (@id, @hash, @name, @avatar, UTC_TIMESTAMP(6));
            """, ("@id", player.Id), ("@hash", SHA256.HashData(secret)), ("@name", name), ("@avatar", avatar));
        await insert.ExecuteNonQueryAsync(token);
        await PlayerPublicIdentity.Assign(connection, transaction, player.Id, token);
        await transaction.CommitAsync(token);
        return new ArenaSession(Convert.ToHexStringLower(secret), player);
    }

    // authorization 是 string 授权头。返回 byte[] 凭据摘要，非法输入返回 null，不存放原文。
    private static byte[]? SessionHash(string authorization)
    {
        const string prefix = "Bearer ";
        if (!authorization.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || authorization.Length != prefix.Length + 64)
            return null;
        try { return SHA256.HashData(Convert.FromHexString(authorization.AsSpan(prefix.Length))); }
        catch (FormatException) { return null; }
    }

    // authorization 为 string 授权头，token 是 CancellationToken。返回 Task<bool>，只识别选服事务实际替换的凭据。
    internal async Task<bool> WasReplaced(string authorization, CancellationToken token)
    {
        var hash = SessionHash(authorization);
        if (hash == null) return false;
        await using var db = await Open(token);
        using var q = Command(db, null, """
            SELECT 1 FROM entry_replaced_session WHERE token_hash=@hash AND expires_at>UTC_TIMESTAMP(6);
            """, ("@hash", hash));
        return await q.ExecuteScalarAsync(token) != null;
    }

    // authorization 为 string 授权头，token 是 CancellationToken。返回 Task<ArenaPlayer?>，拒绝已失效的游戏会话。
    public async Task<ArenaPlayer?> Authenticate(string authorization, CancellationToken token)
    {
        var hash = SessionHash(authorization);
        if (hash == null) return null;
        await using var connection = await Open(token);
        using var command = Command(connection, null, """
            SELECT p.id, p.display_name, p.avatar_id FROM arena_player p
            LEFT JOIN entry_account a ON a.player_id = p.id
            WHERE p.token_hash = @hash AND ((a.player_id IS NULL AND @allowGuests)
                OR a.arena_expires_at > UTC_TIMESTAMP(6));
            """, ("@hash", hash), ("@allowGuests", allowLegacyGuests));
        await using var reader = await command.ExecuteReaderAsync(token);
        return await reader.ReadAsync(token) ? ReadPlayer(reader, 0) : null;
    }

    /// <summary>
    /// 参数 db、tx 为当前连接及可选事务，player 是玩家 ID，catalog 为选禁目录，enter 表示是否实际进入模拟战，token 是取消令牌。
    /// 返回 Task&lt;int&gt;，内容是已拥有且当前可选的不同模板数。仅进入时对不足 40 级或 10 名英雄的账号拒绝访问。
    /// </summary>
    internal static async Task<int> SimulationHeroCount(MySqlConnection db, MySqlTransaction? tx, string player,
        ArenaBattleCatalog catalog, bool enter, CancellationToken token)
    {
        using var query = Command(db, tx, """
            SELECT DISTINCT h.template_id, COALESCE(p.experience>=l.experience,FALSE)
            FROM inventory_hero h
            LEFT JOIN player_rank_progress p ON p.player_id=h.player_id AND p.realm_id=h.realm_id
            LEFT JOIN player_rank_level_config l ON l.`rank`=40
            WHERE h.player_id=@player AND h.realm_id=@realm
            """, ("@player", player), ("@realm", EntryEndpoints.RealmId));
        await using var row = await query.ExecuteReaderAsync(token);
        int count = 0;
        while (await row.ReadAsync(token))
        {
            if (enter && !row.GetBoolean(1)) break;
            if (catalog.IsSelectable(row.GetString(0))) count++;
        }
        if (enter && count < 10) throw new ArenaProblem(403, "simulation_locked");
        return count;
    }

    /// <summary>
    /// 参数 player 为访问者，visibility、sort、direction、query 为可见性、排序字段、方向与关键词，token 为取消令牌。
    /// 返回 Task&lt;IReadOnlyList&lt;ArenaRoom&gt;&gt;，提供具备资格的玩家可浏览的模拟战房间。
    /// </summary>
    public async Task<IReadOnlyList<ArenaRoom>> Directory(ArenaPlayer player, string visibility, string sort, string direction, string query,
        CancellationToken token)
    {
        await using var connection = await Open(token);
        await SimulationHeroCount(connection, null, player.Id, simulationCatalog, true, token);
        await SweepExpiredRooms(connection, token);
        using var command = Command(connection, null, """
            SELECT r.id, r.name, r.password_hash IS NOT NULL, r.allow_chat, r.rule, r.created_at,
                   p.id, p.display_name, p.avatar_id,
                   (SELECT COUNT(*) FROM arena_room_member m
                    LEFT JOIN arena_room_member_lease l ON l.player_id = m.player_id
                    WHERE m.room_id = r.id AND COALESCE(l.expires_at, TIMESTAMPADD(SECOND, @lease, m.joined_at)) > UTC_TIMESTAMP(6)) AS member_count,
                   COALESCE(s.preban_count, 2), COALESCE(s.first_pick, 'host'), COALESCE(s.ban_protection, 1)
            FROM arena_room r
            LEFT JOIN arena_room_draft_settings s ON s.room_id = r.id
            JOIN arena_player p ON p.id = r.host_id
            WHERE (@visibility = 'all' OR (r.password_hash IS NULL) = (@visibility = 'public'))
              AND (@query = '' OR LOCATE(@query, r.name) > 0)
            HAVING member_count > 0
            ORDER BY CASE WHEN @sort = 'players' AND @direction = 'asc' THEN member_count END ASC,
                     CASE WHEN @sort = 'players' AND @direction = 'desc' THEN member_count END DESC,
                     CASE WHEN @sort = 'recent' AND @direction = 'asc' THEN r.created_at END ASC,
                     r.created_at DESC, r.id ASC
            LIMIT 100;
            """, ("@visibility", visibility), ("@query", query), ("@sort", sort), ("@direction", direction), ("@lease", LeaseSeconds));
        await using var reader = await command.ExecuteReaderAsync(token);
        var rooms = new List<ArenaRoom>();
        while (await reader.ReadAsync(token))
            rooms.Add(new ArenaRoom(reader.GetString(0), reader.GetString(1), ReadPlayer(reader, 6),
                reader.GetBoolean(2), reader.GetBoolean(3), reader.GetString(4), reader.GetInt32(9), Capacity, Utc(reader, 5),
                reader.GetInt32(10), reader.GetString(11), reader.GetBoolean(12)));
        return rooms;
    }

    public async Task<ArenaRoomState> CreateRoom(ArenaPlayer player, string name, string? password, bool allowChat,
        string rule, int prebanCount, string firstPick, bool banProtection, CancellationToken token, string presentationArchiveId = "")
    {
        var id = Guid.NewGuid().ToString("N");
        var salt = password is null ? null : RandomNumberGenerator.GetBytes(16);
        var hash = password is null ? null : HashPin(password, salt!);
        await using var connection = await Open(token);
        await SweepPriorRoom(connection, player.Id, exceptRoomId: null, token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockPlayer(connection, transaction, player.Id, token);
        await SimulationHeroCount(connection, transaction, player.Id, simulationCatalog, true, token);
        if (await FindMembership(connection, transaction, player.Id, token) is not null)
            throw new ArenaProblem(409, "already_in_room");
        using var insert = Command(connection, transaction, """
            INSERT INTO arena_room (id, host_id, name, password_salt, password_hash, allow_chat, rule, created_at)
            VALUES (@id, @host, @name, @salt, @hash, @chat, @rule, UTC_TIMESTAMP(6));
            """, ("@id", id), ("@host", player.Id), ("@name", name), ("@salt", salt), ("@hash", hash),
            ("@chat", allowChat), ("@rule", rule));
        await insert.ExecuteNonQueryAsync(token);
        using var settings = Command(connection, transaction, """
            INSERT INTO arena_room_draft_settings (room_id, preban_count, first_pick, ban_protection)
            VALUES (@id, @preban, @first, @protection);
            """, ("@id", id), ("@preban", prebanCount), ("@first", firstPick), ("@protection", banProtection));
        await settings.ExecuteNonQueryAsync(token);
        PresentationGate.RequireClient(presentationArchiveId, presentationArchiveId);
        using var presentation = Command(connection, transaction,
            "INSERT INTO arena_room_draft (room_id,draft_id,state) VALUES (@room,@draft,@state)",
            ("@room",id),("@draft",id),("@state",System.Text.Json.JsonSerializer.Serialize(new { PresentationArchiveId = presentationArchiveId })));
        await presentation.ExecuteNonQueryAsync(token);
        await InsertMembership(connection, transaction, id, player.Id, token);
        var room = await LockRoom(connection, transaction, id, token);
        await SeatMember(connection, transaction, id, 1, player.Id, token);
        var state = State(room, [new RoomMember(player, 1)]);
        await AuditRoom(connection, transaction, "arena.room.create", player, id, token);
        await Commit(transaction, token);
        return state;
    }

    public async Task<ArenaRoomState> EditRoom(string id, ArenaPlayer player, string name, string? password,
        bool keepPassword, bool allowChat, string rule, ArenaBattleCatalog catalog, CancellationToken token, string presentationArchiveId)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var room = await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        await RequirePresentation(connection, transaction, id, presentationArchiveId, token);
        if (room.HostId != player.Id) throw new ArenaProblem(403, "draft_host_only");
        await RequireIdleDraft(connection, transaction, await LoadDraft(connection, transaction, id, token), catalog, token);
        if (keepPassword && room.PasswordHash is null) throw new ArenaProblem(409, "draft_changed");
        var salt = keepPassword ? room.PasswordSalt : password is null ? null : RandomNumberGenerator.GetBytes(16);
        var hash = keepPassword ? room.PasswordHash : password is null ? null : HashPin(password, salt!);
        var updated = room with { Name = name, Rule = rule, PasswordSalt = salt, PasswordHash = hash, AllowChat = allowChat };
        if (updated != room)
        {
            using var edit = Command(connection, transaction, """
                UPDATE arena_room SET name = @name, rule = @rule, password_salt = @salt, password_hash = @hash,
                    allow_chat = @chat WHERE id = @room;
                """, ("@room", id), ("@name", name), ("@rule", rule), ("@salt", salt), ("@hash", hash), ("@chat", allowChat));
            await edit.ExecuteNonQueryAsync(token);
            if (rule != room.Rule) await ClearDraftReady(connection, transaction, id, token);
            await AuditRoom(connection, transaction, "arena.room.edit", player, id, token);
        }
        var state = State(updated, await Members(connection, transaction, id, token),
            await DraftReadyPlayers(connection, transaction, id, token));
        await RenewLease(connection, transaction, player.Id, token);
        await Commit(transaction, token, id, updated != room ? RoomChange.Room : 0);
        return state;
    }

    public async Task<ArenaRoomState> JoinRoom(string id, ArenaPlayer player, string? password, CancellationToken token, string presentationArchiveId = "")
    {
        await using var connection = await Open(token);
        await SweepPriorRoom(connection, player.Id, id, token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var room = await LockActiveRoom(connection, transaction, id, token);
        await RequirePresentation(connection, transaction, id, presentationArchiveId, token);
        await LockPlayer(connection, transaction, player.Id, token);
        await SimulationHeroCount(connection, transaction, player.Id, simulationCatalog, true, token);
        var membership = await FindMembership(connection, transaction, player.Id, token);
        var members = await Members(connection, transaction, id, token);
        if (membership != id)
        {
            if (membership is not null) throw new ArenaProblem(409, "already_in_room");
            if (room.PasswordHash is not null &&
                (string.IsNullOrEmpty(password) || !CryptographicOperations.FixedTimeEquals(
                    room.PasswordHash, HashPin(password, room.PasswordSalt!))))
                throw new ArenaProblem(403, "incorrect_password");
            if (members.Count >= Capacity) throw new ArenaProblem(409, "room_full");
            await InsertMembership(connection, transaction, id, player.Id, token);
            int seat = members.All(m => m.Seat != 1) ? 1 : members.All(m => m.Seat != 2) ? 2 : 0;
            if (seat != 0) await SeatMember(connection, transaction, id, seat, player.Id, token);
            members.Add(new RoomMember(player, seat));
            await AuditRoom(connection, transaction, "arena.room.join", player, id, token);
        }
        else await RenewLease(connection, transaction, player.Id, token);
        var state = State(room, members, await DraftReadyPlayers(connection, transaction, id, token));
        await Commit(transaction, token, id, membership != id ? RoomChange.Room : 0);
        return state;
    }

    public async Task<ArenaRoomState?> CurrentRoom(ArenaPlayer player, CancellationToken token)
    {
        string? id;
        await using (var connection = await Open(token))
        {
            await SimulationHeroCount(connection, null, player.Id, simulationCatalog, true, token);
            id = await FindMembership(connection, null, player.Id, token);
        }
        if (id is null) return null;
        try { return await ReadRoom(id, player, token); }
        catch (ArenaProblem problem) when (problem.Code is "room_not_found" or "not_in_room") { return null; }
    }

    public async Task<ArenaRoomState> ReadRoom(string id, ArenaPlayer player, CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var room = await LockActiveRoom(connection, transaction, id, token);
        var members = await Members(connection, transaction, id, token);
        if (!members.Any(member => member.Player.Id == player.Id))
        {
            await Commit(transaction, token);
            throw new ArenaProblem(403, "not_in_room");
        }
        await RenewLease(connection, transaction, player.Id, token);
        var state = State(room, members, await DraftReadyPlayers(connection, transaction, id, token));
        await Commit(transaction, token);
        return state;
    }

    public async Task LeaveRoom(string id, ArenaPlayer player, CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        RoomRecord room;
        try { room = await LockActiveRoom(connection, transaction, id, token); }
        catch (ArenaProblem problem) when (problem.Code == "room_not_found") { return; }
        await LockPlayer(connection, transaction, player.Id, token);
        if (await FindMembership(connection, transaction, player.Id, token) != id)
        {
            await Commit(transaction, token);
            return;
        }
        await RemoveMember(connection, transaction, id, player.Id, token);
        if (room.HostId == player.Id)
        {
            var members = await Members(connection, transaction, id, token);
            await TransferOrRemoveRoom(connection, transaction, id, members.FirstOrDefault()?.Player.Id, token);
        }
        await AuditRoom(connection, transaction, "arena.room.leave", player, id, token);
        await Commit(transaction, token, id, RoomChange.Room);
    }

    internal async Task KeepRoomStreamAlive(string id, ArenaPlayer player, CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockRoom(connection, transaction, id, token, shared: true);
        await RequireActiveMember(connection, transaction, id, player.Id, token);
        await RenewLease(connection, transaction, player.Id, token);
        await transaction.CommitAsync(token);
    }

    public async Task<IReadOnlyList<ArenaMessage>> ReadMessages(string id, ArenaPlayer player, long after,
        CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockRoom(connection, transaction, id, token, shared: true);
        await RequireActiveMember(connection, transaction, id, player.Id, token);
        // A new reader gets the most recent history; an existing reader pages
        // forward in ascending cursor order even if it missed several polls.
        const string select = """
            SELECT m.id, p.id, p.display_name, p.avatar_id, m.body, m.created_at,
                   s.sticker_id, n.notice_code
            FROM arena_room_message m JOIN arena_player p ON p.id = m.player_id
            LEFT JOIN arena_room_message_sticker s ON s.message_id = m.id
            LEFT JOIN arena_room_message_notice n ON n.message_id = m.id
            WHERE m.room_id = @room
            """;
        string query = select + (after == 0 ? " ORDER BY m.id DESC LIMIT 50;"
            : " AND m.id > @after ORDER BY m.id ASC LIMIT 100;");
        using var command = Command(connection, transaction, query, ("@room", id), ("@after", after));
        var messages = new List<ArenaMessage>();
        await using (var reader = await command.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token))
                messages.Add(new ArenaMessage(reader.GetInt64(0), ReadPlayer(reader, 1), reader.GetString(4), Utc(reader, 5),
                    reader.IsDBNull(6) ? null : reader.GetString(6), reader.IsDBNull(7) ? null : reader.GetString(7)));
        await Commit(transaction, token);
        if (after == 0) messages.Reverse();
        return messages;
    }

    public async Task<ArenaMessage> SendMessage(string id, ArenaPlayer player, string text, string? stickerId,
        CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var room = await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        if (!room.AllowChat) throw new ArenaProblem(403, "chat_disabled");
        var now = DateTime.UtcNow;
        using var recent = Command(connection, transaction, """
            SELECT 1 FROM arena_room_message m
            WHERE m.room_id = @room AND m.player_id = @player AND m.created_at > @threshold
              AND NOT EXISTS (SELECT 1 FROM arena_room_message_notice n WHERE n.message_id = m.id)
            LIMIT 1;
            """, ("@room", id), ("@player", player.Id), ("@threshold", now.AddMilliseconds(-500)));
        if (await recent.ExecuteScalarAsync(token) is not null) throw new ArenaProblem(429, "rate_limited");
        using var insert = Command(connection, transaction, """
            INSERT INTO arena_room_message (room_id, player_id, body, created_at) VALUES (@room, @player, @body, @now);
            """, ("@room", id), ("@player", player.Id), ("@body", text), ("@now", now));
        await insert.ExecuteNonQueryAsync(token);
        long messageId = insert.LastInsertedId;
        if (stickerId is not null)
        {
            using var sticker = Command(connection, transaction, """
                INSERT INTO arena_room_message_sticker (message_id, sticker_id) VALUES (@message, @sticker);
                """, ("@message", messageId), ("@sticker", stickerId));
            await sticker.ExecuteNonQueryAsync(token);
        }
        await RenewLease(connection, transaction, player.Id, token);
        await AuditRoom(connection, transaction, "arena.chat.send", player, id, token);
        await Commit(transaction, token, id, RoomChange.Chat);
        return new ArenaMessage(messageId, player, text, now, stickerId);
    }

    public async Task RecordTelemetry(ArenaPlayer player, string eventId, string operation, CancellationToken token)
    {
        await using var connection = await Open(token);
        await OperationAudit.Record(connection, null, operation, "arena_player", player.Id, null, null, eventId, token);
    }

    private static Task AuditRoom(MySqlConnection connection, MySqlTransaction transaction, string operation,
        ArenaPlayer player, string roomId, CancellationToken token) =>
        OperationAudit.Record(connection, transaction, operation, "arena_player", player.Id, "arena_room", roomId, null, token);

    public async Task SweepExpiredRooms(CancellationToken token)
    {
        await using var connection = await Open(token);
        await SweepExpiredRooms(connection, token);
    }

    private async Task SweepExpiredRooms(MySqlConnection connection, CancellationToken token)
    {
        // Read candidate IDs without row locks. Each candidate is rechecked under its room lock.
        using var command = Command(connection, null, """
            SELECT m.room_id
            FROM arena_room_member_lease l JOIN arena_room_member m ON m.player_id = l.player_id
            WHERE l.expires_at <= UTC_TIMESTAMP(6)
            UNION DISTINCT
            SELECT m.room_id
            FROM arena_room_member m LEFT JOIN arena_room_member_lease l ON l.player_id = m.player_id
            WHERE l.player_id IS NULL AND m.joined_at <= TIMESTAMPADD(SECOND, -@lease, UTC_TIMESTAMP(6))
            ORDER BY room_id LIMIT @limit;
            """, ("@limit", SweepPageSize), ("@lease", LeaseSeconds));
        var expired = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token)) expired.Add(reader.GetString(0));
        foreach (string id in expired) await SweepRoom(connection, id, token);
    }

    private async Task SweepPriorRoom(MySqlConnection connection, string playerId, string? exceptRoomId,
        CancellationToken token)
    {
        using var command = Command(connection, null, """
            SELECT m.room_id FROM arena_room_member m
            LEFT JOIN arena_room_member_lease l ON l.player_id = m.player_id
            WHERE m.player_id = @player
              AND COALESCE(l.expires_at, TIMESTAMPADD(SECOND, @lease, m.joined_at)) <= UTC_TIMESTAMP(6);
            """, ("@player", playerId), ("@lease", LeaseSeconds));
        if (await command.ExecuteScalarAsync(token) is string id && id != exceptRoomId)
            await SweepRoom(connection, id, token);
    }

    private async Task SweepRoom(MySqlConnection connection, string id, CancellationToken token)
    {
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        RoomRecord room;
        try { room = await LockRoom(connection, transaction, id, token); }
        catch (ArenaProblem problem) when (problem.Code == "room_not_found") { return; }
        await RemoveExpiredMembers(connection, transaction, room, token);
        await Commit(transaction, token);
    }

    private async Task<RoomRecord> LockActiveRoom(MySqlConnection connection, MySqlTransaction transaction,
        string id, CancellationToken token)
    {
        var room = await LockRoom(connection, transaction, id, token);
        var active = await RemoveExpiredMembers(connection, transaction, room, token);
        if (active is not null) return active;
        await Commit(transaction, token);
        throw new ArenaProblem(404, "room_not_found");
    }

    private async Task<RoomRecord?> RemoveExpiredMembers(MySqlConnection connection, MySqlTransaction transaction,
        RoomRecord room, CancellationToken token)
    {
        using var lookup = Command(connection, transaction, """
            SELECT m.player_id FROM arena_room_member m
            LEFT JOIN arena_room_member_lease l ON l.player_id = m.player_id
            WHERE m.room_id = @room
              AND COALESCE(l.expires_at, TIMESTAMPADD(SECOND, @lease, m.joined_at)) <= UTC_TIMESTAMP(6)
            ORDER BY m.joined_at, m.player_id;
            """, ("@room", room.Id), ("@lease", LeaseSeconds));
        var expired = new List<string>();
        await using (var reader = await lookup.ExecuteReaderAsync(token))
            while (await reader.ReadAsync(token)) expired.Add(reader.GetString(0));
        if (expired.Count == 0) return room;
        changedRooms.AddOrUpdate(transaction, room.Id);
        foreach (string playerId in expired)
        {
            await RemoveMember(connection, transaction, room.Id, playerId, token);
            await OperationAudit.Record(connection, transaction, "arena.room.expire", "arena_player", playerId,
                "arena_room", room.Id, null, token);
        }
        if (!expired.Contains(room.HostId)) return room;
        using var findHost = Command(connection, transaction, """
            SELECT player_id FROM arena_room_member WHERE room_id = @room ORDER BY joined_at, player_id LIMIT 1;
            """, ("@room", room.Id));
        string? nextHost = (string?)await findHost.ExecuteScalarAsync(token);
        await TransferOrRemoveRoom(connection, transaction, room.Id, nextHost, token);
        return nextHost is null ? null : room with { HostId = nextHost };
    }

    private static async Task TransferOrRemoveRoom(MySqlConnection connection, MySqlTransaction transaction, string id,
        string? nextHost, CancellationToken token)
    {
        using var command = nextHost is null
            ? Command(connection, transaction, "DELETE FROM arena_room WHERE id = @id;", ("@id", id))
            : Command(connection, transaction, "UPDATE arena_room SET host_id = @host WHERE id = @id;",
                ("@host", nextHost), ("@id", id));
        await command.ExecuteNonQueryAsync(token);
    }

    private static async Task RenewLease(MySqlConnection connection, MySqlTransaction transaction, string playerId,
        CancellationToken token)
    {
        using var renew = Command(connection, transaction, """
            INSERT INTO arena_room_member_lease (player_id, expires_at)
            VALUES (@player, TIMESTAMPADD(SECOND, @lease, UTC_TIMESTAMP(6)))
            ON DUPLICATE KEY UPDATE expires_at = IF(expires_at <= TIMESTAMPADD(SECOND, @threshold, UTC_TIMESTAMP(6)),
                TIMESTAMPADD(SECOND, @lease, UTC_TIMESTAMP(6)), expires_at);
            """, ("@player", playerId), ("@lease", LeaseSeconds), ("@threshold", LeaseSeconds - 10));
        await renew.ExecuteNonQueryAsync(token);
    }

    private async Task<MySqlConnection> Open(CancellationToken token)
    {
        if (!IsConfigured) throw new ArenaProblem(503, "database_unavailable");
        var connection = new MySqlConnection(connectionString);
        try { await connection.OpenAsync(token); return connection; }
        catch { await connection.DisposeAsync(); throw; }
    }

    private static async Task LockPlayer(MySqlConnection connection, MySqlTransaction transaction, string playerId,
        CancellationToken token)
    {
        using var command = Command(connection, transaction,
            "SELECT id FROM arena_player WHERE id = @player FOR UPDATE;", ("@player", playerId));
        if (await command.ExecuteScalarAsync(token) is null) throw new ArenaProblem(401, "unauthorized");
    }

    private static async Task<RoomRecord> LockRoom(MySqlConnection connection, MySqlTransaction transaction,
        string id, CancellationToken token, bool shared = false)
    {
        const string query = """
            SELECT r.id, r.host_id, r.name, r.password_salt, r.password_hash, r.allow_chat, r.rule, r.created_at,
                   COALESCE(s.preban_count, 2), COALESCE(s.first_pick, 'host'), COALESCE(s.ban_protection, 1)
            FROM arena_room r LEFT JOIN arena_room_draft_settings s ON s.room_id = r.id WHERE r.id = @id
            """;
        using var command = Command(connection, transaction, query + (shared ? " FOR SHARE;" : " FOR UPDATE;"), ("@id", id));
        await using var reader = await command.ExecuteReaderAsync(token);
        if (!await reader.ReadAsync(token)) throw new ArenaProblem(404, "room_not_found");
        return new RoomRecord(reader.GetString(0), reader.GetString(1), reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetFieldValue<byte[]>(3),
            reader.IsDBNull(4) ? null : reader.GetFieldValue<byte[]>(4),
            reader.GetBoolean(5), reader.GetString(6), Utc(reader, 7), reader.GetInt32(8), reader.GetString(9), reader.GetBoolean(10));
    }

    private sealed record RoomMember(ArenaPlayer Player, int Seat);

    private static async Task RemoveMember(MySqlConnection connection, MySqlTransaction transaction,
        string id, string playerId, CancellationToken token)
    {
        using var unseat = Command(connection, transaction,
            "DELETE FROM arena_room_seat WHERE room_id = @room AND player_id = @player;",
            ("@room", id), ("@player", playerId));
        if (await unseat.ExecuteNonQueryAsync(token) > 0)
            await ClearDraftReady(connection, transaction, id, token);
        using var remove = Command(connection, transaction,
            "DELETE FROM arena_room_member WHERE player_id = @player AND room_id = @room;",
            ("@player", playerId), ("@room", id));
        await remove.ExecuteNonQueryAsync(token);
        await CancelDraftIfSeated(connection, transaction, id, playerId, token);
    }

    private static async Task SeatMember(MySqlConnection connection, MySqlTransaction transaction, string room,
        int seat, string player, CancellationToken token)
    {
        using var add = Command(connection, transaction,
            "INSERT INTO arena_room_seat (room_id, seat, player_id) VALUES (@room, @seat, @player);",
            ("@room", room), ("@seat", seat), ("@player", player));
        await add.ExecuteNonQueryAsync(token);
    }

    private static async Task<List<RoomMember>> Members(MySqlConnection connection, MySqlTransaction transaction,
        string id, CancellationToken token)
    {
        using var command = Command(connection, transaction, """
            SELECT p.id, p.display_name, p.avatar_id, COALESCE(s.seat, 0)
            FROM arena_room_member m JOIN arena_player p ON p.id = m.player_id
            LEFT JOIN arena_room_seat s ON s.player_id = m.player_id AND s.room_id = m.room_id
            WHERE m.room_id = @room ORDER BY m.joined_at, m.player_id;
            """, ("@room", id));
        await using var reader = await command.ExecuteReaderAsync(token);
        var players = new List<RoomMember>();
        while (await reader.ReadAsync(token)) players.Add(new RoomMember(ReadPlayer(reader, 0), reader.GetInt32(3)));
        return players;
    }

    private static async Task<string?> FindMembership(MySqlConnection connection, MySqlTransaction? transaction,
        string playerId, CancellationToken token)
    {
        using var command = Command(connection, transaction,
            "SELECT room_id FROM arena_room_member WHERE player_id = @player;", ("@player", playerId));
        return (string?)await command.ExecuteScalarAsync(token);
    }

    private static async Task RequireActiveMember(MySqlConnection connection, MySqlTransaction transaction,
        string id, string playerId, CancellationToken token)
    {
        using var command = Command(connection, transaction, """
            SELECT 1 FROM arena_room_member m
            LEFT JOIN arena_room_member_lease l ON l.player_id = m.player_id
            WHERE m.player_id = @player AND m.room_id = @room
              AND COALESCE(l.expires_at, TIMESTAMPADD(SECOND, @lease, m.joined_at)) > UTC_TIMESTAMP(6);
            """, ("@player", playerId), ("@room", id), ("@lease", LeaseSeconds));
        if (await command.ExecuteScalarAsync(token) is null) throw new ArenaProblem(403, "not_in_room");
    }

    private async Task RequireMember(MySqlConnection connection, MySqlTransaction transaction,
        string id, string playerId, CancellationToken token)
    {
        if (await FindMembership(connection, transaction, playerId, token) == id) return;
        await Commit(transaction, token);
        throw new ArenaProblem(403, "not_in_room");
    }

    private static async Task InsertMembership(MySqlConnection connection, MySqlTransaction transaction,
        string id, string playerId, CancellationToken token)
    {
        using var command = Command(connection, transaction, """
            INSERT INTO arena_room_member (player_id, room_id, joined_at) VALUES (@player, @room, UTC_TIMESTAMP(6));
            """, ("@player", playerId), ("@room", id));
        await command.ExecuteNonQueryAsync(token);
        await RenewLease(connection, transaction, playerId, token);
    }

    private static ArenaRoomSeats Seats(IReadOnlyList<RoomMember> members) => new(
        members.FirstOrDefault(m => m.Seat == 1)?.Player.Id ?? "",
        members.FirstOrDefault(m => m.Seat == 2)?.Player.Id ?? "");

    private static ArenaRoomState State(RoomRecord room, IReadOnlyList<RoomMember> members,
        IReadOnlyList<string>? readyPlayers = null) =>
        new(new ArenaRoom(room.Id, room.Name, members.Single(m => m.Player.Id == room.HostId).Player,
            room.PasswordHash is not null, room.AllowChat, room.Rule, members.Count, Capacity, room.CreatedAt,
            room.PrebanCount, room.FirstPick, room.BanProtection), members.Select(m => m.Player).ToArray(), readyPlayers ?? [], Seats(members));

    private static byte[] HashPin(string pin, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(pin, salt, PinIterations, HashAlgorithmName.SHA256, 32);

    private static ArenaPlayer ReadPlayer(MySqlDataReader reader, int index) =>
        new(reader.GetString(index), reader.GetString(index + 1), reader.GetString(index + 2));

    private static DateTime Utc(MySqlDataReader reader, int index) =>
        DateTime.SpecifyKind(reader.GetDateTime(index), DateTimeKind.Utc);

    private static MySqlCommand Command(MySqlConnection connection, MySqlTransaction? transaction,
        string sql, params (string Name, object? Value)[] parameters)
    {
        var command = new MySqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    private sealed record RoomRecord(string Id, string HostId, string Name, byte[]? PasswordSalt,
        byte[]? PasswordHash, bool AllowChat, string Rule, DateTime CreatedAt, int PrebanCount, string FirstPick, bool BanProtection);
}
