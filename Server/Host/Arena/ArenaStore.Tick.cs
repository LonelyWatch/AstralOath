using System.Data;
using AstralOath.Server.Battle;
using MySqlConnector;

namespace AstralOath.Server.Arena;

internal sealed partial class ArenaStore
{
    internal async Task<string?> AdvanceMatchPage(ArenaBattleCatalog catalog, string? afterRoom, CancellationToken token)
    {
        const int pageSize = 32;
        var ids = new List<string>();
        await using (var db = await Open(token))
        {
            using var query = Command(db, null, """
                SELECT room_id FROM arena_room_draft
                WHERE room_id > @after AND
                  (JSON_UNQUOTE(JSON_EXTRACT(state,'$.Phase')) IN ('preban','pick','ban','formation')
                   OR (JSON_UNQUOTE(JSON_EXTRACT(state,'$.Phase'))='battle'
                       AND JSON_TYPE(JSON_EXTRACT(state,'$.BattleClock'))='OBJECT'))
                ORDER BY room_id LIMIT 32;
                """, ("@after", afterRoom ?? ""));
            await using var reader = await query.ExecuteReaderAsync(token);
            while (await reader.ReadAsync(token)) ids.Add(reader.GetString(0));
        }
        foreach (string id in ids)
        {
            token.ThrowIfCancellationRequested();
            await using var db = await Open(token);
            await using var tx = await db.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            try
            {
                // A player's in-flight transaction must not stall every other match in
                // this finite page. Revisit a busy room on the next keyset cycle.
                using var claim = Command(db, tx, "SELECT id FROM arena_room WHERE id=@id FOR UPDATE SKIP LOCKED;", ("@id", id));
                if (await claim.ExecuteScalarAsync(token) is null) continue;
                // Match maintenance shares the room transaction lock, but presence cleanup
                // and its room notifications remain owned by the lease worker/room calls.
                await LockRoom(db, tx, id, token);
                var draft = await LoadDraft(db, tx, id, token);
                if (draft is null || draft.Phase == "cancelled" || draft.ContentHash != catalog.ContentHash ||
                    draft.PresentationArchiveId != catalog.PresentationArchiveId) continue;
                await RequireActiveMember(db, tx, id, draft.Host.Player.Id, token);
                await RequireActiveMember(db, tx, id, draft.Guest.Player.Id, token);
                await AdvanceExpiredDraft(db, tx, draft, catalog, token);
                BattlePreviewRoom? battle = null;
                if (draft.Phase == "battle")
                {
                    battle = await ReadCommittedBattle(db, tx, draft, catalog, token);
                    battle = await AdvanceBattleClock(db, tx, draft, battle, catalog, token);
                }
                await Commit(tx, token);
                if (battle is not null)
                    catalog.RememberBattle(draft.Id, battle.Read(0).Snapshot.LastCommandSequence, battle);
            }
            catch (ArenaProblem problem) when (problem.Code is "room_not_found" or "not_in_room") { }
        }
        return ids.Count == pageSize ? ids[^1] : null;
    }
}
