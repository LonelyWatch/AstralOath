using AstralOath.Server.Arena;
using AstralOath.Server.Entry;
using MySqlConnector;

namespace AstralOath.Server.BattleRecords;

internal static class BattleRecordApi
{
    internal static void MapBattleRecords(this WebApplication app)
    {
        var routes=app.MapGroup("/api/battle-records");
        routes.WithRequestTimeout(TimeSpan.FromSeconds(15));
        routes.AddEndpointFilter(async(ctx,next)=>
        {
            var http=ctx.HttpContext;http.Response.Headers.CacheControl="no-store";
            try
            {
                var auth=http.RequestServices.GetRequiredService<ArenaStore>();
                var player=await auth.Authenticate(http.Request.Headers.Authorization.ToString(),http.RequestAborted);
                if(player is null)return Results.Json(new{code="unauthorized"},statusCode:401);
                http.Items[typeof(ArenaPlayer)]=player;
                return await next(ctx);
            }
            catch(EntryProblem p){return Results.Json(new{code=p.Code},statusCode:p.Status);}
            catch(ArenaProblem p){return Results.Json(new{code=p.Code},statusCode:p.Status);}
            catch(MySqlException e)
            {
                app.Logger.LogWarning("Battle record database operation failed with MySQL error {Number}.",e.Number);
                return Results.Json(new{code="database_unavailable"},statusCode:503);
            }
        });
        routes.MapGet("",async(HttpContext http,BattleRecordStore store,string? scope,string? before,int? limit,CancellationToken ct)=>
            Results.Ok(await store.List(Owner(http),scope??"mine",before,limit,ct)));
        routes.MapGet("/{id}",async(HttpContext http,BattleRecordStore store,ulong id,CancellationToken ct)=>
            Results.Ok(await store.Detail(Owner(http),id,ct)));
        routes.MapGet("/{id}/replay",async(HttpContext http,BattleRecordStore store,ulong id,int? after,int? limit,CancellationToken ct)=>
            Results.Ok(await store.Replay(Owner(http),id,after??-1,limit,ct)));
    }
    private static string Owner(HttpContext http)=>((ArenaPlayer)http.Items[typeof(ArenaPlayer)]!).Id;
}
