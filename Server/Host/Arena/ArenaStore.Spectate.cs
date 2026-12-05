using System.Data;
using System.Text.Json;
using AstralOath.Server.Battle;
using AstralOath.Shared.Battle;
using MySqlConnector;

namespace AstralOath.Server.Arena;

internal sealed record SpectatorPlayer(string Id, string DisplayName, string AvatarId,
    string? PvpRankId = null, string? GuildName = null);
internal sealed record ArenaSpectatorView(int ProtocolVersion, string ViewerRole, bool CanCommand, bool CanReady,
    string RoomId, string? DraftId, string Phase, int Version, string PresentationArchiveId, string ContentHash, string RealmId,
    SpectatorPlayer? Host, SpectatorPlayer? Guest, ArenaDraftView? Draft, BattlePreviewUpdate? Battle, string? WinnerSide);

internal sealed partial class ArenaStore
{
    public async Task<ArenaSpectatorView> ReadSpectator(string id, ArenaPlayer viewer, string? expectedDraft,
        ulong after, ArenaBattleCatalog catalog, CancellationToken token)
    {
        await using var db = await Open(token);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
        // A spectator read must not sweep expired seats, advance a draft or ready a battle.
        await LockRoom(db, tx, id, token, shared: true);
        await RequireActiveMember(db, tx, id, viewer.Id, token);
        await RequirePresentation(db, tx, id, catalog.PresentationArchiveId, token);
        var draft = await LoadDraft(db, tx, id, token);
        if (expectedDraft is not null && expectedDraft != draft?.Id)
            throw new ArenaProblem(409, "spectator_match_changed");
        ArenaDraftView? publicDraft = null;
        BattlePreviewUpdate? battle = null;
        if (draft is not null)
        {
            if (viewer.Id == draft.Host.Player.Id || viewer.Id == draft.Guest.Player.Id)
                throw new ArenaProblem(403, "spectator_seated");
            if (draft.ContentHash != catalog.ContentHash || draft.BattleRulesVersion != BattlePreviewFactory.RulesVersion)
                throw new ArenaProblem(409, "battle_content_mismatch");
            // Reuse the two existing opponent projections; neither seat's private data is exposed.
            var host = draft.View(draft.Guest.Player, catalog).Host;
            var guest = draft.View(draft.Host.Player, catalog).Guest;
            publicDraft = draft.View(draft.Host.Player, catalog) with { MySide = "spectator", Host = host, Guest = guest };
            if (draft.Phase == "battle")
            {
                var room = await ReadCommittedBattle(db, tx, draft, catalog, token);
                battle = room.Read(after) with { CatalogHash = catalog.CatalogHash, Clock = draft.BattleClock?.View(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()) };
            }
        }
        // Only this observer's presence is renewed; seat leases and all match state stay untouched.
        await RenewLease(db, tx, viewer.Id, token);
        await tx.CommitAsync(token);
        string? winner = battle?.Snapshot.Outcome switch
        {
            BattleOutcome.AllyVictory => "host", BattleOutcome.EnemyVictory => "guest",
            BattleOutcome.Draw => "draw", _ => null
        };
        static SpectatorPlayer? Player(ArenaPlayer? player) => player is null ? null :
            new(player.Id, player.DisplayName, player.AvatarId);
        return new(1, "spectator", false, false, id, draft?.Id, draft?.Phase ?? "waiting", draft?.Version ?? 0,
            catalog.PresentationArchiveId, catalog.ContentHash, AstralOath.Server.Entry.EntryEndpoints.RealmId,
            Player(draft?.Host.Player), Player(draft?.Guest.Player),
            publicDraft, battle, winner);
    }

    private static async Task<BattlePreviewRoom> ReadCommittedBattle(MySqlConnection db, MySqlTransaction tx,
        ArenaDraft draft, ArenaBattleCatalog catalog, CancellationToken token)
    {
        using var latest = Command(db, tx, "SELECT COALESCE(MAX(sequence),0) FROM arena_battle_command WHERE draft_id=@draft;",
            ("@draft", draft.Id));
        ulong revision = Convert.ToUInt64(await latest.ExecuteScalarAsync(token));
        var cached = catalog.FindBattle(draft.Id, revision);
        if (cached is not null) return cached;
        // LoadBattle also repairs missing record metadata. A read-only observer must never do that write.
        var room = catalog.Start(draft.Id, draft.Seed, draft.Host.Formation, draft.Guest.Formation);
        using var query = Command(db, tx, "SELECT side,payload FROM arena_battle_command WHERE draft_id=@draft ORDER BY sequence;",
            ("@draft", draft.Id));
        await using var reader = await query.ExecuteReaderAsync(token);
        while (await reader.ReadAsync(token))
        {
            using var payload = JsonDocument.Parse(reader.GetString(1));
            var command = payload.RootElement.Deserialize<BattlePreviewCommand>()
                ?? throw new InvalidOperationException("Stored battle command is missing.");
            bool timeout = payload.RootElement.TryGetProperty("serverTimeout", out var origin) && origin.ValueKind == JsonValueKind.True;
            var reply = timeout ? room.SubmitTimeout((BattleSide)reader.GetByte(0), command) : room.Submit((BattleSide)reader.GetByte(0), command);
            if (reply?.Status != BattleCommandStatus.Accepted)
                throw new InvalidOperationException("Stored Arena command cannot be replayed.");
        }
        catalog.RememberBattle(draft.Id, revision, room);
        return room;
    }
}
