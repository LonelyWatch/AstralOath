using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace AstralOath.Server.ArenaTower;

internal static class TowerEndpoints
{
    internal static void MapArenaTower(this WebApplication app)
    {
        var group = app.MapGroup("/api/arena/tower");
        group.WithRequestTimeout(TimeSpan.FromSeconds(15)).WithMetadata(new RequestSizeLimitAttribute(4096));
        group.AddEndpointFilter(async (ctx, next) =>
        {
            var http = ctx.HttpContext;
            http.Response.Headers.CacheControl = "no-store";
            try
            {
                var auth = http.RequestServices.GetRequiredService<ArenaStore>();
                var player = await auth.Authenticate(http.Request.Headers.Authorization.ToString(), http.RequestAborted);
                if (player == null) return Error(401, "unauthorized");
                http.Items[typeof(ArenaPlayer)] = player;
                if (http.Request.Path.Value!.Contains("/battles/", StringComparison.Ordinal) ||
                    http.Request.Path.Value.EndsWith("/challenge", StringComparison.Ordinal))
                {
                    var catalog = http.RequestServices.GetRequiredService<ArenaBattleCatalog>();
                    PresentationGate.RequireClient(catalog.PresentationArchiveId, http.Request.Headers[PresentationGate.Header]);
                }
                return await next(ctx);
            }
            catch (EntryProblem p) { return Error(p.Status, p.Code); }
            catch (ArenaProblem p) { return Error(p.Status, p.Code); }
            catch (MySqlException e)
            {
                app.Logger.LogWarning("Tower database operation failed with MySQL error {Number}.", e.Number);
                return Error(503, "database_unavailable");
            }
        });
        group.MapGet("/squads", async (HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.Squads(Owner(http), ct)));
        group.MapPost("/squads", async (SquadNumber input, HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.AddSquad(Owner(http), input.Number, ct)));
        group.MapPut("/squads/selected/{number:int}", async (int number, HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.UpdateSquad(Owner(http), number, null, ct)));
        group.MapPut("/squads/{number:int}", async (int number, TowerSquad input, HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.UpdateSquad(Owner(http), number, input, ct)));
        group.MapGet("", async (HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.List(Owner(http), ct)));
        group.MapPost("/ranks/{rankId}/{division:int}/claim", async (string rankId, int division, HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.ClaimRank(Owner(http), rankId, division, ct)));
        group.MapGet("/stages/{stage:int}/clear-team", async (int stage, HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.ClearTeam(Owner(http), stage, ct)));
        group.MapPost("/stages/{stage:int}/challenge", async (int stage, TowerChallenge input, HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.Challenge(Owner(http), stage, input, ct)));
        group.MapGet("/battles/{id}", async (string id, ulong? after, HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.Read(Owner(http), id, after ?? 0, ct)));
        group.MapGet("/battles/{id}/rank-up", async (string id, HttpContext http, TowerStore store, CancellationToken ct) =>
            await store.RankUp(Owner(http), id, ct) is { } receipt ? Results.Ok(receipt) : Error(404, "rank_up_not_found"));
        group.MapGet("/battles/{id}/reward", async (string id, HttpContext http, TowerStore store, CancellationToken ct) =>
            await store.Reward(Owner(http), id, ct) is { } receipt ? Results.Ok(receipt) : Error(404, "tower_reward_not_found"));
        group.MapPost("/battles/{id}/commands", async (string id, BattlePreviewCommand command, HttpContext http, TowerStore store, CancellationToken ct) =>
            Results.Ok(await store.Submit(Owner(http), id, command, ct)));
        group.MapPost("/battles/{id}/surrender", async (string id, HttpContext http, TowerStore store, CancellationToken ct) =>
        {
            await store.Surrender(Owner(http), id, ct);
            return Results.Ok(new { surrendered = true });
        });
    }

    private static string Owner(HttpContext http) => ((ArenaPlayer)http.Items[typeof(ArenaPlayer)]!).Id;
    private static IResult Error(int status, string code) => Results.Json(new { code }, statusCode: status);
}
