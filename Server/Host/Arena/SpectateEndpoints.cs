using AstralOath.Server.Battle;

namespace AstralOath.Server.Arena;

internal static class SpectateEndpoints
{
    public static RouteGroupBuilder MapArenaSpectate(this RouteGroupBuilder routes)
    {
        routes.MapGet("/rooms/{id}/spectate", async (string id, string? draftId, ulong? after,
            HttpContext http, ArenaStore store, ArenaBattleCatalog catalog, CancellationToken token) =>
        {
            PresentationGate.RequireClient(catalog.PresentationArchiveId, http.Request.Headers[PresentationGate.Header]);
            return Results.Ok(await store.ReadSpectator(ArenaEndpoints.RoomId(id), ArenaEndpoints.Player(http),
                draftId, after ?? 0, catalog, token));
        });
        return routes;
    }
}
