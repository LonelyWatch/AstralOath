using System.Globalization;
using AstralOath.Server.Arena;
using AstralOath.Server.Entry;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using MySqlConnector;
using static AstralOath.Server.Social.SocialData;

namespace AstralOath.Server.Social;

internal static class SocialEndpoints
{
    internal static IServiceCollection AddSocial(this IServiceCollection services)
    {
        services.AddSingleton<ChannelChatEvents>();
        services.AddSingleton(p => new PlayerPresence(p.GetRequiredService<IConfiguration>().GetConnectionString("MySql"),
            p.GetRequiredService<ILogger<PlayerPresence>>()));
        services.AddSingleton(p => new PlayerProfileStore(p.GetRequiredService<IConfiguration>().GetConnectionString("MySql"), p.GetRequiredService<ChannelChatEvents>()));
        services.AddSingleton(p => new FriendStore(p.GetRequiredService<IConfiguration>().GetConnectionString("MySql"), p.GetRequiredService<ChannelChatEvents>()));
        services.AddSingleton(p=>new ChannelChatStore(p.GetRequiredService<IConfiguration>().GetConnectionString("MySql"),p.GetRequiredService<ChannelChatEvents>()));return services;
    }
    internal static void MapSocial(this WebApplication app)
    {
        var api=app.MapGroup("/api");
        api.WithRequestTimeout(TimeSpan.FromSeconds(10));
        api.WithMetadata(new RequestSizeLimitAttribute(4096));
        api.AddEndpointFilter(async(context,next)=>
        {
            var http=context.HttpContext;http.Response.Headers.CacheControl="no-store";
            try
            {
                var auth=http.RequestServices.GetRequiredService<ArenaStore>();var player=await auth.Authenticate(http.Request.Headers.Authorization.ToString(),http.RequestAborted);
                if(player is null)
                {
                    bool replaced = await auth.WasReplaced(http.Request.Headers.Authorization.ToString(), http.RequestAborted);
                    return Problem(401, replaced ? "session_replaced" : "unauthorized");
                }
                await using(var db=await Open(http.RequestServices.GetRequiredService<IConfiguration>().GetConnectionString("MySql"),http.RequestAborted))
                    if(!await PlayerNicknameRegistry.InRealm(db,player.Id,http.RequestAborted))return Problem(403,"invalid_realm");
                http.Items[typeof(ArenaPlayer)]=player;return await next(context);
            }
            catch(SocialProblem p){return Problem(p.Status,p.Code);}
            catch(EntryProblem p){return Problem(p.Status,p.Code);}
            catch(ArenaProblem p){return Problem(p.Status,p.Code);}
            catch(MySqlException e){app.Logger.LogWarning("Social database operation failed with MySQL error {ErrorNumber}.",e.Number);return Problem(503,"database_unavailable");}
        });
        api.MapGet("/friends", async (int? page, HttpContext h, FriendStore s, CancellationToken ct) =>
            Results.Ok(await s.Read(Player(h), page ?? 0, ct)));
        api.MapPost("/friends/search", async (FriendSearch input, HttpContext h, FriendStore s, CancellationToken ct) =>
            Results.Ok(new { players = await s.Search(Player(h), input, ct) }));
        api.MapPost("/friends/actions", async (FriendAction input, HttpContext h, FriendStore s, CancellationToken ct) =>
            Results.Ok(await s.Change(Player(h), input, ct)));
        api.MapGet("/profile/me",async(HttpContext h,PlayerProfileStore s,CancellationToken ct)=>Results.Ok(await s.Read(Player(h),Player(h),ct)));
        api.MapGet("/profile/players/{playerId}",async(string playerId,HttpContext h,PlayerProfileStore s,CancellationToken ct)=>Results.Ok(await s.Read(Player(h),playerId,ct)));
        api.MapGet("/profile/uids/{uid}",async(string uid,HttpContext h,PlayerProfileStore s,CancellationToken ct)=>Results.Ok(await s.ReadUid(Player(h),uid,ct)));
        api.MapPost("/profile/nickname/check",async(NicknameCheck input,HttpContext h,PlayerProfileStore s,CancellationToken ct)=>Results.Ok(await s.Check(Player(h),input,ct)));
        api.MapPost("/profile/me/actions",async(ProfileAction input,HttpContext h,PlayerProfileStore s,CancellationToken ct)=>Results.Ok(await s.Change(Player(h),input,ct)));
        api.MapGet("/chat/preferences",async(HttpContext h,ChannelChatStore s,CancellationToken ct)=>Results.Ok(await s.Preferences(Player(h),ct)));
        api.MapPost("/chat/preferences/actions",async(ChatPreferenceAction input,HttpContext h,ChannelChatStore s,CancellationToken ct)=>Results.Ok(await s.ChangePreferences(Player(h),input,ct)));
        api.MapGet("/chat/channels/{channel:int}/messages",async(int channel,string? after,int? waitMs,ChannelChatStore s,CancellationToken ct)=>
        {
            if(after is not null&&(!long.TryParse(after,NumberStyles.None,CultureInfo.InvariantCulture,out _)||after.Length>19))throw new SocialProblem(400,"invalid_message_cursor");
            return Results.Ok(await s.Messages(channel,after is null?0:long.Parse(after,CultureInfo.InvariantCulture),waitMs??0,ct));
        });
        api.MapPost("/chat/channels/{channel:int}/messages",async(int channel,ChatSend input,HttpContext h,ChannelChatStore s,CancellationToken ct)=>Results.Ok(await s.Send(Player(h),channel,input,ct)));
        api.MapGet("/chat/channels/{channel:int}/events",Stream).DisableRequestTimeout();
    }
    private static string Player(HttpContext h)=>((ArenaPlayer)h.Items[typeof(ArenaPlayer)]!).Id;
    private static IResult Problem(int status,string code)=>Results.Json(new{code},statusCode:status);
    // channel 为 int 频道号。http 包含已验证账号，auth、events、presence 负责复核、唤醒与活动记录。
    // lifetime 和 ct 管理服务与请求的生命周期。返回 Task<IResult>，断线释放订阅，异地登录在关闭前说明原因。
    private static async Task<IResult> Stream(int channel,HttpContext http,ArenaStore auth,ChannelChatEvents events,
        PlayerPresence presence,IHostApplicationLifetime lifetime,CancellationToken ct)
    {
        Channel(channel);string player=Player(http);
        using var stopped=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.ApplicationStopping);ct=stopped.Token;
        using var subscription=events.Subscribe(Realm,channel,player);
        http.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();http.Response.ContentType="application/x-ndjson";http.Response.Headers["X-Accel-Buffering"]="no";
        try
        {
            // 订阅与最初鉴权之间也可能发生选服。先复查一次，以后收到换端通知或心跳到期才访问数据库。
            if (!await Current()) return Results.Empty;
            await Send("sync");
            await presence.Record(player, connected: true);
            long due=Environment.TickCount64+15000, checkpoint=Environment.TickCount64+60000;
            while(!ct.IsCancellationRequested)
            {
                int remaining=(int)Math.Max(0,due-Environment.TickCount64);
                if(remaining==0)
                {
                    if (!await Current()) break;
                    await using(var db=await Open(http.RequestServices.GetRequiredService<IConfiguration>().GetConnectionString("MySql"),ct))
                        if(!await PlayerNicknameRegistry.InRealm(db,player,ct))break;
                    await Send("heartbeat");
                    if (Environment.TickCount64 >= checkpoint)
                    {
                        await presence.Record(player, connected: true);
                        checkpoint=Environment.TickCount64+60000;
                    }
                    due=Environment.TickCount64+15000;continue;
                }
                using var tick=CancellationTokenSource.CreateLinkedTokenSource(ct);tick.CancelAfter(remaining);
                try{await subscription.Wait(tick.Token);}catch(OperationCanceledException)when(!ct.IsCancellationRequested){continue;}
                if (subscription.TakeSessionChange() && !await Current()) break;
                if (subscription.TakeFriendChange()) await Send("heartbeat", friendsChanged: true);
                if (subscription.TakeChatChange()) await Send("chat");
            }
        }
        catch(OperationCanceledException)when(ct.IsCancellationRequested){}
        catch(IOException){}
        catch(MySqlException e){http.RequestServices.GetRequiredService<ILogger<ChannelChatStore>>().LogWarning("Chat stream database operation failed with MySQL error {ErrorNumber}.",e.Number);}
        finally
        {
            if (subscription.Disconnect()) await presence.Record(player, connected: false);
        }
        return Results.Empty;

        async Task<bool> Current()
        {
            string authorization = http.Request.Headers.Authorization.ToString();
            if ((await auth.Authenticate(authorization,ct))?.Id == player) return true;
            if (await auth.WasReplaced(authorization,ct)) await Send("session_replaced");
            return false;
        }

        async Task Send(string kind, bool friendsChanged = false)
        {
            // 兼容旧客户端，普通心跳和聊天通知的格式保持不变。
            var extra = friendsChanged ? ",\"friendsChanged\":true" : "";
            await http.Response.WriteAsync("{\"kind\":\"" + kind + "\"" + extra + "}\n", ct);
            await http.Response.Body.FlushAsync(ct);
        }
    }
}
