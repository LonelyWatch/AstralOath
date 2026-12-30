using System.Data;
using System.Globalization;
using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Server.BattleRecords;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Server.Inventory;
using AstralOath.Shared.Battle;
using MySqlConnector;

namespace AstralOath.Server.Arena;

internal sealed partial class ArenaStore
{
    private const int MinimumHeroesForDraft = 10;

    public async Task<ArenaRoomState> SetSeats(string id, ArenaPlayer player, ArenaRoomSeats requested,
        ArenaBattleCatalog catalog, CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var room = await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        await RequirePresentation(connection, transaction, id, catalog.PresentationArchiveId, token);
        if (room.HostId != player.Id) throw new ArenaProblem(403, "draft_host_only");
        if (room.Rule is not ("basic" or "draft")) throw new ArenaProblem(409, "draft_rule_unsupported");
        var draft = await LoadDraft(connection, transaction, id, token);
        await RequireIdleDraft(connection, transaction, draft, catalog, token);
        var members = await Members(connection, transaction, id, token);
        bool Eligible(string candidate) => candidate == "" || members.Any(m => m.Player.Id == candidate);
        if (!Eligible(requested.Left) || !Eligible(requested.Right))
            throw new ArenaProblem(409, "draft_changed");

        bool changed = Seats(members) != requested;
        if (changed)
        {
            using var remove = Command(connection, transaction, "DELETE FROM arena_room_seat WHERE room_id = @room;",
                ("@room", id));
            await remove.ExecuteNonQueryAsync(token);
            if (requested.Left != "") await SeatMember(connection, transaction, id, 1, requested.Left, token);
            if (requested.Right != "") await SeatMember(connection, transaction, id, 2, requested.Right, token);
            await ClearDraftReady(connection, transaction, id, token);
            await AuditRoom(connection, transaction, "arena.room.seats", player, id, token);
            members = await Members(connection, transaction, id, token);
        }
        var state = State(room, members, await DraftReadyPlayers(connection, transaction, id, token));
        await RenewLease(connection, transaction, player.Id, token);
        await Commit(transaction, token, id, changed ? RoomChange.Room : 0);
        return state;
    }

    public async Task<ArenaRoomState> UpdateDraftSettings(string id, ArenaPlayer player, ArenaDraftSettingsRequest request,
        ArenaBattleCatalog catalog, CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var room = await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        await RequirePresentation(connection, transaction, id, catalog.PresentationArchiveId, token);
        if (room.HostId != player.Id) throw new ArenaProblem(403, "draft_host_only");
        if (room.Rule is not ("basic" or "draft")) throw new ArenaProblem(409, "draft_rule_unsupported");
        var draft = await LoadDraft(connection, transaction, id, token);
        await RequireIdleDraft(connection, transaction, draft, catalog, token);

        var updated = room with
        {
            PrebanCount = request.PrebanCount ?? room.PrebanCount,
            FirstPick = request.FirstPick ?? room.FirstPick,
            BanProtection = request.BanProtection ?? room.BanProtection
        };
        var members = await Members(connection, transaction, id, token);
        bool firstPickChanged = updated.FirstPick != room.FirstPick;
        bool settingsChanged = updated != room;
        if (firstPickChanged && !members.Any(m => m.Seat == (updated.FirstPick == "host" ? 1 : 2)))
            throw new ArenaProblem(409, "draft_needs_two_players");
        if (settingsChanged)
        {
            using var write = Command(connection, transaction, """
                INSERT INTO arena_room_draft_settings (room_id, preban_count, first_pick, ban_protection)
                VALUES (@id, @preban, @first, @protection)
                ON DUPLICATE KEY UPDATE preban_count = @preban, first_pick = @first, ban_protection = @protection;
                """, ("@id", id), ("@preban", updated.PrebanCount), ("@first", updated.FirstPick),
                ("@protection", updated.BanProtection));
            await write.ExecuteNonQueryAsync(token);
            await AuditRoom(connection, transaction, "arena.draft.settings", player, id, token);
            await ClearDraftReady(connection, transaction, id, token);
            if (firstPickChanged)
                await WriteDraftNotice(connection, transaction, id, player.Id, "first_pick_changed",
                    updated.FirstPick == "host" ? "1" : "2", token);
            if (updated.PrebanCount != room.PrebanCount)
                await WriteDraftNotice(connection, transaction, id, player.Id, "preban_count_changed",
                    updated.PrebanCount.ToString(CultureInfo.InvariantCulture), token);
            if (updated.BanProtection != room.BanProtection)
                await WriteDraftNotice(connection, transaction, id, player.Id,
                    updated.BanProtection ? "ban_protection_enabled" : "ban_protection_disabled", "", token);
        }
        var readyPlayers = await DraftReadyPlayers(connection, transaction, id, token);
        await RenewLease(connection, transaction, player.Id, token);
        await Commit(transaction, token, id, settingsChanged ? RoomChange.Room | RoomChange.Chat : 0);
        return State(updated, members, readyPlayers);
    }

    public async Task<ArenaRoomState> SetDraftReady(string id, ArenaPlayer player, bool ready, ArenaBattleCatalog catalog,
        CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var room = await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        await RequirePresentation(connection, transaction, id, catalog.PresentationArchiveId, token);
        if (room.Rule is not ("basic" or "draft")) throw new ArenaProblem(409, "draft_rule_unsupported");
        var draft = await LoadDraft(connection, transaction, id, token);
        await RequireIdleDraft(connection, transaction, draft, catalog, token);
        var members = await Members(connection, transaction, id, token);
        if (members.Count(m => m.Seat != 0) != 2) throw new ArenaProblem(409, "draft_needs_two_players");
        if (!members.Any(m => m.Seat != 0 && m.Player.Id == player.Id)) throw new ArenaProblem(403, "draft_players_only");
        using var change = Command(connection, transaction, ready
            ? """
              INSERT INTO arena_room_draft_ready (player_id)
              SELECT @player WHERE NOT EXISTS (SELECT 1 FROM arena_room_draft_ready WHERE player_id = @player);
              """
            : "DELETE FROM arena_room_draft_ready WHERE player_id = @player;", ("@player", player.Id));
        bool changed = await change.ExecuteNonQueryAsync(token) > 0;
        if (changed)
            await AuditRoom(connection, transaction, ready ? "arena.draft.ready" : "arena.draft.unready", player, id, token);
        var state = State(room, members, await DraftReadyPlayers(connection, transaction, id, token));
        await RenewLease(connection, transaction, player.Id, token);
        await Commit(transaction, token, id, changed ? RoomChange.Room : 0);
        return state;
    }

    private static async Task<List<string>> DraftReadyPlayers(MySqlConnection connection, MySqlTransaction transaction,
        string roomId, CancellationToken token)
    {
        using var read = Command(connection, transaction, """
            SELECT r.player_id FROM arena_room_draft_ready r
            JOIN arena_room_member m ON m.player_id = r.player_id
            WHERE m.room_id = @room ORDER BY m.joined_at, m.player_id;
            """, ("@room", roomId));
        var players = new List<string>();
        await using var rows = await read.ExecuteReaderAsync(token);
        while (await rows.ReadAsync(token)) players.Add(rows.GetString(0));
        return players;
    }

    private static async Task ClearDraftReady(MySqlConnection connection, MySqlTransaction transaction,
        string roomId, CancellationToken token)
    {
        using var clear = Command(connection, transaction, """
            DELETE r FROM arena_room_draft_ready r
            JOIN arena_room_member m ON m.player_id = r.player_id WHERE m.room_id = @room;
            """, ("@room", roomId));
        await clear.ExecuteNonQueryAsync(token);
    }

    private static async Task WriteDraftNotice(MySqlConnection connection, MySqlTransaction transaction,
        string roomId, string hostId, string code, string body, CancellationToken token)
    {
        using var insert = Command(connection, transaction, """
            INSERT INTO arena_room_message (room_id, player_id, body, created_at)
            VALUES (@room, @player, @body, UTC_TIMESTAMP(6));
            """, ("@room", roomId), ("@player", hostId), ("@body", body));
        await insert.ExecuteNonQueryAsync(token);
        using var notice = Command(connection, transaction, """
            INSERT INTO arena_room_message_notice (message_id, notice_code)
            VALUES (@message, @code);
            """, ("@message", insert.LastInsertedId), ("@code", code));
        await notice.ExecuteNonQueryAsync(token);
    }

    public async Task<ArenaDraftView> StartDraft(string id, ArenaPlayer player, ArenaDraftStartRequest request,
        ArenaBattleCatalog catalog, CancellationToken token)
    {
        string key = ArenaDraft.NormalizeRequestId(request.RequestId);
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var room = await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        await RequirePresentation(connection, transaction, id, catalog.PresentationArchiveId, token);
        if (room.HostId != player.Id) throw new ArenaProblem(403, "draft_host_only");
        var current = await LoadDraft(connection, transaction, id, token);
        if (current?.StartRequestId == key && (current.StartedBy ?? current.Host.Player.Id) == player.Id)
        {
            await Commit(transaction, token);
            return current.StartView(player, catalog);
        }
        if (room.Rule is not ("basic" or "draft")) throw new ArenaProblem(409, "draft_rule_unsupported");
        await RequireIdleDraft(connection, transaction, current, catalog, token);
        var members = await Members(connection, transaction, id, token);
        var left = members.FirstOrDefault(m => m.Seat == 1)?.Player;
        var right = members.FirstOrDefault(m => m.Seat == 2)?.Player;
        if (left is null || right is null) throw new ArenaProblem(409, "draft_needs_two_players");
        // Legacy owner-left rooms accepted starts without the ready handshake.
        // A spectator owner cannot waive either fighter's consent.
        if (request.RequireReady || left.Id != room.HostId)
        {
            var ready = await DraftReadyPlayers(connection, transaction, id, token);
            if (members.Any(m => m.Seat != 0 && m.Player.Id != room.HostId && !ready.Contains(m.Player.Id)))
                throw new ArenaProblem(409, "draft_guest_not_ready");
        }
        if (catalog.EligibleHeroIds.Length < MinimumHeroesForDraft + 2 * room.PrebanCount)
            throw new ArenaProblem(409, "draft_catalog_insufficient");
        var host = new ArenaDraftSeat { Player = left };
        var guest = new ArenaDraftSeat { Player = right };
        int prebanCount = room.PrebanCount;
        if (room.Rule == "basic")
        {
            var inventory = new InventoryStore(connectionString, catalog.Artifacts, catalog);
            try
            {
                foreach (var seat in new[] { host, guest }.OrderBy(s => s.Player.Id, StringComparer.Ordinal))
                {
                    string owner = seat.Player.Id;
                    await InventoryStore.LockInventoryOwner(connection, transaction, owner, token);
                    await SimulationHeroCount(connection, transaction, owner, catalog, true, token);
                    var entries = new List<(string Id, bool Locked)>();
                    using (var query = Command(connection, transaction, """
                        SELECT h.instance_id, h.template_id, COALESCE(f.protected_hero,FALSE)
                        FROM inventory_hero h
                        LEFT JOIN inventory_hero_flags f ON f.instance_id=h.instance_id
                        WHERE h.player_id=@owner AND h.realm_id=@realm ORDER BY h.acquisition_order;
                        """, ("@owner", owner), ("@realm", EntryEndpoints.RealmId)))
                    await using (var reader = await query.ExecuteReaderAsync(token))
                        while (await reader.ReadAsync(token))
                            if (catalog.IsSelectable(reader.GetString(1)))
                                entries.Add((reader.GetString(0), reader.GetBoolean(2)));
                    // ReadBattleLoadouts 按输入实例顺序返回。先配对保护状态，再按模板选最高战力。
                    var heroes = await inventory.ReadBattleLoadouts(connection, transaction, owner, entries.Select(e => e.Id).ToArray(), token);
                    seat.FreezeRoster(catalog, heroes.Select((hero, index) => (hero, entries[index].Locked)));
                    // Even if all bans and all ten snake picks overlap this smaller roster, the last pick must remain legal.
                    prebanCount = Math.Min(prebanCount, (seat.Roster!.Count - MinimumHeroesForDraft) / 2);
                }
            }
            catch (EntryProblem e) { throw new ArenaProblem(e.Status, e.Code); }
        }
        var draft = new ArenaDraft
        {
            Id = Guid.NewGuid().ToString("N"), RoomId = id, StartRequestId = key, StartedBy = player.Id,
            PresentationArchiveId = catalog.PresentationArchiveId,
            PrebanCount = prebanCount, FirstPick = room.FirstPick, BanProtection = room.BanProtection,
            ContentHash = catalog.ContentHash, BattleRulesVersion = BattlePreviewFactory.RulesVersion,
            Seed = ArenaBattleCatalog.NewSeed(),
            Phase = prebanCount == 0 ? "pick" : "preban",
            Host = host, Guest = guest
        };
        draft.ResetDeadline(DateTimeOffset.UtcNow);
        {
            using var remove = Command(connection, transaction, "DELETE FROM arena_room_draft WHERE room_id = @room;", ("@room", id));
            await remove.ExecuteNonQueryAsync(token);
        }
        using var insert = Command(connection, transaction, """
            INSERT INTO arena_room_draft (room_id, draft_id, state)
            VALUES (@room, @draft, @state);
            """, ("@room", id), ("@draft", draft.Id), ("@state", JsonSerializer.Serialize(draft)));
        await insert.ExecuteNonQueryAsync(token);
        await ClearDraftReady(connection, transaction, id, token);
        await RenewLease(connection, transaction, player.Id, token);
        await AuditRoom(connection, transaction, "arena.draft.start", player, id, token);
        await Commit(transaction, token, id, RoomChange.Room);
        return draft.StartView(player, catalog);
    }

    public async Task<ArenaDraftView?> ReadDraft(string id, ArenaPlayer player, ArenaBattleCatalog catalog, CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        await RequirePresentation(connection, transaction, id, catalog.PresentationArchiveId, token);
        var draft = await LoadDraft(connection, transaction, id, token);
        if (draft is not null)
        {
            _ = draft.SideOf(player);
            await AdvanceExpiredDraft(connection, transaction, draft, catalog, token);
        }
        await RenewLease(connection, transaction, player.Id, token);
        await Commit(transaction, token);
        return draft?.View(player, catalog);
    }

    public async Task<ArenaDraftView> UpdateDraftPreview(string id, ArenaPlayer player, ArenaDraftPreviewRequest request,
        ArenaBattleCatalog catalog, CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        await RequirePresentation(connection, transaction, id, catalog.PresentationArchiveId, token);
        var draft = await LoadDraft(connection, transaction, id, token) ?? throw new ArenaProblem(404, "draft_not_found");
        _ = draft.SideOf(player);
        await AdvanceExpiredDraft(connection, transaction, draft, catalog, token);
        bool changed;
        try { changed = draft.SetPreview(player, request, catalog); }
        catch (ArenaProblem)
        {
            // Preserve any authoritative advancement caused by an expired deadline.
            await Commit(transaction, token);
            throw;
        }
        if (changed) await SaveDraft(connection, transaction, draft, token);
        await RenewLease(connection, transaction, player.Id, token);
        await Commit(transaction, token);
        return draft.View(player, catalog);
    }

    public async Task<ArenaDraftView> DraftAction(string id, ArenaPlayer player, ArenaDraftActionRequest request,
        ArenaBattleCatalog catalog, CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        await RequirePresentation(connection, transaction, id, catalog.PresentationArchiveId, token);
        var draft = await LoadDraft(connection, transaction, id, token) ?? throw new ArenaProblem(404, "draft_not_found");
        _ = draft.SideOf(player);
        await AdvanceExpiredDraft(connection, transaction, draft, catalog, token);
        var previousPhase = draft.Phase;
        bool changed;
        try { changed = draft.Apply(player, request, catalog, DateTimeOffset.UtcNow); }
        catch (ArenaProblem)
        {
            // Preexisting timeout transitions are authoritative even when late input fails.
            await Commit(transaction, token);
            throw;
        }
        if (changed)
        {
            if (previousPhase != "battle" && draft.Phase == "battle")
            {
                var opening=draft.StartBattle(catalog);
                SynchronizeClock(draft, opening.Read(0).Snapshot,
                    catalog, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                await EnsureBattleRecord(connection,transaction,draft,catalog,opening,token);
                changedRooms.AddOrUpdate(transaction, draft.RoomId);
            }
            await SaveDraft(connection, transaction, draft, token);
            await AuditRoom(connection, transaction, "arena.draft." + request.Kind, player, id, token);
            if (previousPhase != "battle" && draft.Phase == "battle")
                await AuditRoom(connection, transaction, "arena.battle.start", player, id, token);
        }
        await RenewLease(connection, transaction, player.Id, token);
        await Commit(transaction, token);
        return draft.View(player, catalog);
    }

    public async Task<BattlePreviewUpdate> ReadBattle(string id, ArenaPlayer player, ulong after, ArenaBattleCatalog catalog,
        CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var draft = await RequireBattle(connection, transaction, id, player, catalog, token);
        using var latest = Command(connection, transaction, """
            SELECT COALESCE(MAX(sequence), 0) FROM arena_battle_command WHERE draft_id = @draft;
            """, ("@draft", draft.Id));
        ulong revision = Convert.ToUInt64(await latest.ExecuteScalarAsync(token));
        var room = catalog.FindBattle(draft.Id, revision);
        if (room is null)
        {
            room = await LoadBattle(connection, transaction, draft, catalog, token);
            catalog.RememberBattle(draft.Id, revision, room);
        }
        room = await AdvanceBattleClock(connection, transaction, draft, room, catalog, token);
        var update = room.Read(after) with { CatalogHash = catalog.CatalogHash, Clock = draft.BattleClock?.View(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) };
        await RenewLease(connection, transaction, player.Id, token);
        await Commit(transaction, token);
        return update;
    }

    public async Task<BattlePreviewCommandReply> BattleCommand(string id, ArenaPlayer player, BattlePreviewCommand request,
        ArenaBattleCatalog catalog, CancellationToken token)
    {
        await using var connection = await Open(token);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        var draft = await RequireBattle(connection, transaction, id, player, catalog, token);
        if (request.BattleId != draft.Id) throw new ArenaProblem(409, "battle_changed");
        var room = await LoadBattle(connection, transaction, draft, catalog, token);
        BattleSide side = draft.SideOf(player) == "host" ? BattleSide.Ally : BattleSide.Enemy;
        if (room.Read(0).Snapshot.GetUnit(request.ActorId)?.Slot.Side != side)
            throw new ArenaProblem(403, "battle_wrong_seat");
        // A valid late command cannot race ahead of the default action at its deadline.
        room = await AdvanceBattleClock(connection, transaction, draft, room, catalog, token);
        // Readiness starts the decision clock. The acting player may submit a validated
        // choice while the other client is still presenting the preceding action.
        long recordedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var reply = room.Submit(side, request) ?? throw new ArenaProblem(403, "battle_wrong_seat");
        if (reply.Status == BattleCommandStatus.Accepted)
        {
            await BattleRecordStore.Append(connection, transaction, draft.Id, side, request,
                draft.BattleClock?.DecisionElapsed(side == BattleSide.Ally, recordedAt) ?? 0,
                draft.BattleClock?.TotalElapsed(recordedAt) ?? 0, false,
                new BattlePreviewUpdate(catalog.ContentHash, reply.Snapshot, false, reply.Events), token);
            await StoreBattleCommand(connection, transaction, draft.Id, side, request, token);
            SynchronizeClock(draft, reply.Snapshot, catalog, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await SaveDraft(connection, transaction, draft, token);
            if (reply.Snapshot.Outcome != BattleOutcome.InProgress)
                await AuditRoom(connection, transaction, "arena.battle.finish", player, id, token);
        }
        else if (reply.Status != BattleCommandStatus.Duplicate)
            reply = reply with { Events = room.Read(0).Events };
        reply = reply with { Clock = draft.BattleClock?.View(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) };
        await RenewLease(connection, transaction, player.Id, token);
        await Commit(transaction, token);
        if (reply.Status == BattleCommandStatus.Accepted)
            catalog.RememberBattle(draft.Id, request.Sequence, room);
        return reply;
    }

    private async Task<ArenaDraft> RequireBattle(MySqlConnection connection, MySqlTransaction transaction, string id,
        ArenaPlayer player, ArenaBattleCatalog catalog, CancellationToken token)
    {
        await LockActiveRoom(connection, transaction, id, token);
        await RequireMember(connection, transaction, id, player.Id, token);
        await RequirePresentation(connection, transaction, id, catalog.PresentationArchiveId, token);
        var draft = await LoadDraft(connection, transaction, id, token) ?? throw new ArenaProblem(404, "draft_not_found");
        _ = draft.SideOf(player);
        return draft.Phase == "battle" ? draft : throw new ArenaProblem(409, "battle_not_started");
    }

    private static async Task<BattlePreviewRoom> LoadBattle(MySqlConnection connection, MySqlTransaction transaction, ArenaDraft draft,
        ArenaBattleCatalog catalog, CancellationToken token)
    {
        if (draft.ContentHash != catalog.ContentHash || !BattlePreviewFactory.SupportsRules(draft.BattleRulesVersion))
            throw new ArenaProblem(409, "battle_content_mismatch");
        var room = draft.StartBattle(catalog);
        await EnsureBattleRecord(connection, transaction, draft, catalog, room, token);
        using var command = Command(connection, transaction, """
            SELECT side, payload FROM arena_battle_command WHERE draft_id = @draft ORDER BY sequence;
            """, ("@draft", draft.Id));
        await using var reader = await command.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            using var payload = JsonDocument.Parse(reader.GetString(1));
            bool serverTimeout = payload.RootElement.TryGetProperty("serverTimeout", out var origin) && origin.ValueKind == JsonValueKind.True;
            var saved = payload.RootElement.Deserialize<BattlePreviewCommand>()
                ?? throw new InvalidOperationException("Stored battle command is missing.");
            var result = serverTimeout ? room.SubmitTimeout((BattleSide)reader.GetByte(0), saved) : room.Submit((BattleSide)reader.GetByte(0), saved);
            if (result?.Status != BattleCommandStatus.Accepted)
                throw new InvalidOperationException("An accepted Arena battle command could not be replayed.");
        }
        return room;
    }

    private static async Task EnsureBattleRecord(MySqlConnection db, MySqlTransaction tx, ArenaDraft draft,
        ArenaBattleCatalog catalog, BattlePreviewRoom room, CancellationToken ct)
    {
        if(await BattleRecordStore.Exists(db,tx,draft.Id,ct))return;
        using var old = Command(db,tx,"SELECT COUNT(*) FROM arena_battle_command WHERE draft_id=@draft",("@draft",draft.Id));
        if(Convert.ToInt64(await old.ExecuteScalarAsync(ct))!=0)return;
        var metadata=BattleRecordStore.Metadata(draft.Seed,catalog.ContentHash,draft.BattleRulesVersion,
            new RecordSeat(draft.Host.Player.DisplayName,draft.Host.Player.AvatarId),
            new RecordSeat(draft.Guest.Player.DisplayName,draft.Guest.Player.AvatarId),
            new
            {
                host = draft.Host.Formation, guest = draft.Guest.Formation,
                hostBuilds = draft.Host.SelectedBuilds(), guestBuilds = draft.Guest.SelectedBuilds(),
                firstPick = draft.FirstPick,
                hostPrebans = draft.Host.Prebans, guestPrebans = draft.Guest.Prebans,
                hostPicks = draft.Host.Picks, guestPicks = draft.Guest.Picks,
                // The opposing seat chose the hero banned from this lineup.
                hostBannedHeroId = draft.Guest.Ban, guestBannedHeroId = draft.Host.Ban
            },draft.PresentationArchiveId,catalog.FrozenFrenzy.Snapshot);
        await BattleRecordStore.Begin(db,tx,draft.Id,EntryEndpoints.RealmId,"arena",draft.Host.Player.Id,
            draft.Guest.Player.Id,metadata,room.Read(0),ct);
    }

    private static async Task RequireIdleDraft(MySqlConnection connection, MySqlTransaction transaction, ArenaDraft? draft,
        ArenaBattleCatalog catalog, CancellationToken token)
    {
        if (draft is null || draft.Phase == "cancelled") return;
        if (draft.Phase != "battle" ||
            (await LoadBattle(connection, transaction, draft, catalog, token)).Read(0).Snapshot.Outcome == BattleOutcome.InProgress)
            throw new ArenaProblem(409, "draft_already_started");
    }

    private static async Task<ArenaDraft?> LoadDraft(MySqlConnection connection, MySqlTransaction transaction, string id,
        CancellationToken token)
    {
        using var lookup = Command(connection, transaction, "SELECT state FROM arena_room_draft WHERE room_id = @room;", ("@room", id));
        if (await lookup.ExecuteScalarAsync(token) is not string stored) return null;
        using var json = JsonDocument.Parse(stored);
        return json.RootElement.TryGetProperty("Id", out _) ? JsonSerializer.Deserialize<ArenaDraft>(stored) : null;
    }

    private static async Task RequirePresentation(MySqlConnection db, MySqlTransaction tx, string room,
        string known, CancellationToken ct)
    {
        using var read = Command(db, tx, "SELECT JSON_UNQUOTE(JSON_EXTRACT(state,'$.PresentationArchiveId')) FROM arena_room_draft WHERE room_id=@room", ("@room",room));
        var saved = await read.ExecuteScalarAsync(ct) as string;
        PresentationGate.RequireClient(known, saved);
    }

    private static async Task SaveDraft(MySqlConnection connection, MySqlTransaction transaction, ArenaDraft draft, CancellationToken token)
    {
        using var update = Command(connection, transaction, "UPDATE arena_room_draft SET state = @state WHERE room_id = @room;",
            ("@room", draft.RoomId), ("@state", JsonSerializer.Serialize(draft)));
        await update.ExecuteNonQueryAsync(token);
    }

    private async Task AdvanceExpiredDraft(MySqlConnection connection, MySqlTransaction transaction, ArenaDraft draft,
        ArenaBattleCatalog catalog, CancellationToken token)
    {
        if (draft.AdvanceExpired(catalog, DateTimeOffset.UtcNow) == 0) return;
        if (draft.Phase == "battle")
        {
            var opening=draft.StartBattle(catalog);
            SynchronizeClock(draft, opening.Read(0).Snapshot,
                catalog, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            await EnsureBattleRecord(connection,transaction,draft,catalog,opening,token);
            changedRooms.AddOrUpdate(transaction, draft.RoomId);
        }
        await SaveDraft(connection, transaction, draft, token);
        await OperationAudit.Record(connection, transaction, draft.Phase == "battle" ? "arena.battle.start_timeout" : "arena.draft.timeout",
            "server", "arena", "arena_room", draft.RoomId, null, token);
    }

    private static async Task CancelDraftIfSeated(MySqlConnection connection, MySqlTransaction transaction, string id,
        string playerId, CancellationToken token)
    {
        var draft = await LoadDraft(connection, transaction, id, token);
        if (draft == null || playerId != draft.Host.Player.Id && playerId != draft.Guest.Player.Id || !draft.Cancel())
            return;
        await SaveDraft(connection, transaction, draft, token);
        await OperationAudit.Record(connection, transaction, "arena.draft.cancel", "arena_player", playerId,
            "arena_room", id, null, token);
    }
}
