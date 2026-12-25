using AstralOath.Server.Arena;
using AstralOath.Server.Entry;
using AstralOath.Server.Foundation;
using AstralOath.Shared.Battle;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace AstralOath.Server.Summon;

internal static class SummonEndpoints
{
    /// <summary>services 为宿主服务集合。返回 void，注册召唤目录和业务服务，按本机开发权限启用测试书签及 GM 操作。</summary>
    internal static void AddSummon(this IServiceCollection services)
    {
        services.AddSingleton(provider => SummonCatalog.Load(provider.GetRequiredService<ArtifactCatalog>()));
        services.AddSingleton(provider => new SummonStore(
            provider.GetRequiredService<IConfiguration>().GetConnectionString("MySql"),
            provider.GetRequiredService<SummonCatalog>(),
            provider.GetRequiredService<DevelopmentAccess>().Enabled, TimeProvider.System,
            provider.GetRequiredService<AstralOath.Server.Social.ChannelChatEvents>()));
    }

    // 参数 app 为宿主 WebApplication，统一注册需要登录的召唤、选人、兑换与查询接口。返回 void。
    internal static void MapSummon(this WebApplication app)
    {
        var group = app.MapGroup("/api/summon");
        group.WithRequestTimeout(TimeSpan.FromSeconds(10));
        group.WithMetadata(new RequestSizeLimitAttribute(16 * 1024));
        group.MapGet("", (HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.Read(player, ct), ct));
        group.MapPut("/wishlist", (SummonWishlist request, HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.SaveWishlist(player, request, ct), ct));
        group.MapPut("/group", (GroupSelection request, HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.SaveGroup(player, request, ct), ct));
        group.MapPost("/group/exchange", (GroupExchange request, HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.ExchangeGroup(player, request, ct), ct));
        group.MapPut("/selection", (SummonSelection request, HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.SaveSelection(player, request, ct), ct));
        group.MapPost("/draw", (SummonRequest request, HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.Draw(player, request, ct), ct));
        group.MapPost("/stone", (StoneClaim request, HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.ClaimStone(player, request.Ordinal, ct), ct));
        group.MapPut("/settings", (SummonSettings request, HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.SaveSettings(player, request.AutoMask, ct), ct));
        group.MapGet("/draw/latest", (HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.Recover(player, null, ct), ct));
        group.MapGet("/draw/{requestId}", (string requestId, HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.Recover(player, requestId, ct), ct));
        group.MapGet("/storage", (HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.ReadStorage(player, ct), ct));
        group.MapPost("/storage/claim", (SummonStorageClaim request, HttpContext http, ArenaStore auth, SummonStore store, CancellationToken ct) =>
            Run(http, auth, player => store.ClaimStorage(player, request, ct), ct));

        async Task<IResult> Run<T>(HttpContext http, ArenaStore auth, Func<string, Task<T>> operation, CancellationToken ct)
        {
            http.Response.Headers.CacheControl = "no-store";
            try
            {
                var player = await auth.Authenticate(http.Request.Headers.Authorization.ToString(), ct);
                return player == null ? Problem(401, "unauthorized") : Results.Ok(await operation(player.Id));
            }
            catch (EntryProblem problem) { return Problem(problem.Status, problem.Code); }
            catch (ArenaProblem problem) { return Problem(problem.Status, problem.Code); }
            catch (MySqlException error)
            {
                app.Logger.LogWarning("Summon database operation failed with MySQL error {ErrorNumber}.", error.Number);
                return Problem(503, "database_unavailable");
            }
        }

        static IResult Problem(int status, string code) => Results.Json(new { code }, statusCode: status);
    }
}
