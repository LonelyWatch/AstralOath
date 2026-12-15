using AstralOath.Server.Arena;
using AstralOath.Server.Battle;
using AstralOath.Server.Entry;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;

namespace AstralOath.Server.Dungeons;

internal static class DungeonEndpoints
{
    internal static void MapDungeons(this WebApplication app)
    {
        var routes=app.MapGroup("/api/dungeons");
        routes.WithRequestTimeout(TimeSpan.FromSeconds(15)).WithMetadata(new RequestSizeLimitAttribute(8192));
        routes.AddEndpointFilter(async(context,next)=>
        {
            var http=context.HttpContext;http.Response.Headers.CacheControl="no-store";
            try
            {
                var sessions=http.RequestServices.GetRequiredService<ArenaStore>();
                var player=await sessions.Authenticate(http.Request.Headers.Authorization.ToString(),http.RequestAborted);
                if(player==null)return Error(401,"unauthorized");
                http.Items[typeof(ArenaPlayer)]=player;
                var path=http.Request.Path.Value!;
                if(path.EndsWith("/start",StringComparison.Ordinal) || path.EndsWith("/commands",StringComparison.Ordinal) ||
                    (HttpMethods.IsGet(http.Request.Method) && path.Contains("/battles/",StringComparison.Ordinal) && !path.EndsWith("/result",StringComparison.Ordinal)))
                {
                    var catalog=http.RequestServices.GetRequiredService<ArenaBattleCatalog>();
                    PresentationGate.RequireClient(catalog.PresentationArchiveId,http.Request.Headers[PresentationGate.Header]);
                }
                return await next(context);
            }
            catch(EntryProblem e){return Error(e.Status,e.Code);}
            catch(ArenaProblem e){return Error(e.Status,e.Code);}
            catch(MySqlException e)
            {
                app.Logger.LogWarning("Dungeon database operation failed with MySQL error {Number}.",e.Number);
                return Error(503,"database_unavailable");
            }
        });
        routes.MapGet("",async(HttpContext http,DungeonStore store,CancellationToken ct)=>Results.Ok(await store.List(Owner(http),ct)));
        routes.MapGet("/squads",async(HttpContext http,DungeonSquads squads,CancellationToken ct)=>Results.Ok(await squads.Read(Owner(http),ct)));
        routes.MapPost("/squads",async(DungeonSquadNumber input,HttpContext http,DungeonSquads squads,CancellationToken ct)=>
            Results.Ok(await squads.Add(Owner(http),input.Number,ct)));
        routes.MapPut("/squads/{number:int}",async(int number,DungeonSquadInput input,HttpContext http,DungeonSquads squads,CancellationToken ct)=>
            Results.Ok(await squads.Save(Owner(http),number,input,ct)));
        routes.MapPut("/squads/selected/{number:int}",async(int number,HttpContext http,DungeonSquads squads,CancellationToken ct)=>
            Results.Ok(await squads.Select(Owner(http),number,ct)));
        routes.MapGet("/stages/{stageId}",async(string stageId,HttpContext http,DungeonStore store,CancellationToken ct)=>
            Results.Ok(await store.Inspect(Owner(http),stageId,ct)));
        routes.MapPost("/stages/{stageId}/sweep",async(string stageId,DungeonSweep input,HttpContext http,DungeonStore store,CancellationToken ct)=>
            Results.Ok(await store.Sweep(Owner(http),stageId,input,ct)));
        routes.MapPost("/stages/{stageId}/start",async(string stageId,DungeonStart input,HttpContext http,DungeonStore store,CancellationToken ct)=>
            Results.Ok(await store.Start(Owner(http),stageId,input,ct)));
        routes.MapGet("/battles/{id}",async(string id,ulong? after,HttpContext http,DungeonStore store,CancellationToken ct)=>
            Results.Ok(await store.Read(Owner(http),id,after??0,ct)));
        routes.MapPost("/battles/{id}/commands",async(string id,BattlePreviewCommand command,HttpContext http,DungeonStore store,CancellationToken ct)=>
            Results.Ok(await store.Submit(Owner(http),id,command,ct)));
        routes.MapGet("/battles/{id}/result",async(string id,HttpContext http,DungeonStore store,CancellationToken ct)=>
            Results.Ok(await store.Result(Owner(http),id,ct)));
        routes.MapPost("/battles/{id}/abandon",async(string id,HttpContext http,DungeonStore store,CancellationToken ct)=>
        {await store.Abandon(Owner(http),id,ct);return Results.NoContent();});
    }

    private static string Owner(HttpContext http)=>((ArenaPlayer)http.Items[typeof(ArenaPlayer)]!).Id;
    private static IResult Error(int status,string code)=>Results.Json(new{code},statusCode:status);
}
