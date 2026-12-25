using System.Text;
using AstralOath.Server.Battle;
using AstralOath.Server.Foundation;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using MySqlConnector;

namespace AstralOath.Server.Arena;

internal static class ArenaEndpoints
{
    private const string SessionLimit = "arena-sessions";
    private const string JoinLimit = "arena-joins";
    private const string TelemetryLimit = "arena-telemetry";
    private static readonly HashSet<string> Rules = new(StringComparer.Ordinal)
        { "basic", "draft", "wild", "round", "no_duplicate_class" };

    /// <summary>services 为宿主服务集合。返回注册竞技场及限流后的 IServiceCollection，仅允许本机开发服显式开启旧游客模式。</summary>
    public static IServiceCollection AddArena(this IServiceCollection services)
    {
        services.AddSingleton(provider =>
        {
            var settings = provider.GetRequiredService<IConfiguration>();
            return new ArenaStore(settings.GetConnectionString("MySql"), provider.GetRequiredService<ArenaRoomEvents>(),
                provider.GetRequiredService<ArenaBattleCatalog>(), provider.GetRequiredService<DevelopmentAccess>().Enabled &&
                settings.GetValue("Entry:AllowLegacyArenaGuests", false));
        });
        services.AddHostedService<ArenaRoomLeaseWorker>();
        services.AddHostedService<ArenaMatchTick>();
        services.AddSingleton<ArenaRoomEvents>();
        services.AddSingleton<ArenaBattleCatalog>();
        services.AddRateLimiter(options =>
        {
            options.AddPolicy(SessionLimit, context => FixedWindow(context, 30));
            options.AddPolicy(JoinLimit, context => FixedWindow(context, 50));
            options.AddPolicy(TelemetryLimit, context => FixedWindow(context, 120));
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, token) =>
                await context.HttpContext.Response.WriteAsJsonAsync(new { code = "rate_limited" }, token);
        });
        return services;
    }

    private static RateLimitPartition<string> FixedWindow(HttpContext context, int permits) =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "local",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) });

    public static void MapArena(this WebApplication app)
    {
        var arena = app.MapGroup("/api/arena");
        arena.WithRequestTimeout(TimeSpan.FromSeconds(10));
        arena.AddEndpointFilter(async (context, next) =>
        {
            context.HttpContext.Response.Headers.CacheControl = "no-store";
            try { return await next(context); }
            catch (ArenaProblem problem) { return Results.Json(new { code = problem.Code }, statusCode: problem.Status); }
            catch (MySqlException error)
            {
                // Provider details and input never appear in the public error or log.
                app.Logger.LogWarning("Arena database operation failed with MySQL error {ErrorNumber}.", error.Number);
                return Results.Json(new { code = "database_unavailable" }, statusCode: 503);
            }
        });
        arena.MapPost("/sessions", async (ArenaPlayerRequest request, ArenaStore store, CancellationToken cancellation) =>
        {
            if (!store.AllowLegacyGuests) throw new ArenaProblem(403, "account_required");
            string name = Normalize(request.DisplayName, 24, "invalid_player");
            string avatar = request.AvatarId ?? "c1001";
            if (avatar.Length != 5 || avatar[0] != 'c' || avatar.AsSpan(1).ContainsAnyExceptInRange('0', '9'))
                throw new ArenaProblem(400, "invalid_player");
            return Results.Ok(await store.CreateSession(name, avatar, cancellation));
        }).RequireRateLimiting(SessionLimit);

        var authenticated = arena.MapGroup("");
        authenticated.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var store = http.RequestServices.GetRequiredService<ArenaStore>();
            var player = await store.Authenticate(http.Request.Headers.Authorization.ToString(), http.RequestAborted);
            if (player is null) throw new ArenaProblem(401, "unauthorized");
            http.Items[typeof(ArenaPlayer)] = player;
            return await next(context);
        });
        authenticated.MapPost("/telemetry", async (ArenaTelemetryRequest request, HttpContext http, ArenaStore store,
            CancellationToken cancellation) =>
        {
            if (!Guid.TryParseExact(request.EventId, "N", out var eventId) || eventId == Guid.Empty)
                throw new ArenaProblem(400, "invalid_telemetry");
            string operation = request.Name switch
            {
                "directory_refresh" => "arena.directory.refresh",
                "directory_filter" => "arena.directory.filter",
                "directory_search" => "arena.directory.search",
                "create_dialog_open" => "arena.create_dialog.open",
                _ => throw new ArenaProblem(400, "invalid_telemetry")
            };
            await store.RecordTelemetry(Player(http), eventId.ToString("N"), operation, cancellation);
            return Results.NoContent();
        }).WithMetadata(new RequestSizeLimitAttribute(512)).RequireRateLimiting(TelemetryLimit);
        authenticated.MapGet("/rooms", async (HttpContext http, string? visibility, string? sort, string? direction, string? query,
            ArenaStore store, CancellationToken cancellation) =>
        {
            visibility ??= "all";
            sort ??= "recent";
            direction ??= "desc";
            if (visibility is not ("all" or "public" or "private") || sort is not ("recent" or "players") ||
                direction is not ("asc" or "desc"))
                throw new ArenaProblem(400, "invalid_directory");
            query = string.IsNullOrWhiteSpace(query) ? "" : Normalize(query, 28, "invalid_directory");
            return Results.Ok(new { rooms = await store.Directory(Player(http), visibility, sort, direction, query, cancellation) });
        });
        authenticated.MapPost("/rooms", async (ArenaCreateRoomRequest request, HttpContext http, ArenaStore store,
            ArenaBattleCatalog catalog, CancellationToken cancellation) =>
        {
            string name = Normalize(request.Name, 28, "invalid_room");
            string? password = string.IsNullOrEmpty(request.Password) ? null : request.Password;
            if (password is not null && !IsPin(password) || request.Rule is null || !Rules.Contains(request.Rule))
                throw new ArenaProblem(400, "invalid_room");
            int prebanCount = request.PrebanCount ?? 2;
            string firstPick = request.FirstPick ?? "host";
            if (prebanCount is < 0 or > 3 || firstPick is not ("host" or "guest"))
                throw new ArenaProblem(400, "invalid_room");
            return Results.Ok(await store.CreateRoom(Player(http), name, password, request.AllowChat, request.Rule,
                prebanCount, firstPick, request.BanProtection ?? true, cancellation,
                PresentationGate.RequireClient(catalog.PresentationArchiveId, http.Request.Headers[PresentationGate.Header])));
        });
        authenticated.MapGet("/rooms/current", async (HttpContext http, ArenaStore store, CancellationToken cancellation) =>
        {
            var current = await store.CurrentRoom(Player(http), cancellation);
            return current is null ? Results.NoContent() : Results.Ok(current);
        });
        authenticated.MapGet("/rooms/{id}", async (string id, HttpContext http, ArenaStore store, CancellationToken cancellation) =>
            Results.Ok(await store.ReadRoom(RoomId(id), Player(http), cancellation)));
        authenticated.MapPost("/rooms/{id}/settings", async (string id, ArenaEditRoomRequest request, HttpContext http,
            ArenaStore store, ArenaBattleCatalog catalog, CancellationToken cancellation) =>
        {
            var name = Normalize(request.Name, 28, "invalid_room");
            var password = string.IsNullOrEmpty(request.Password) ? null : request.Password;
            if (password != null && (request.KeepPassword || !IsPin(password)) ||
                request.Rule is null || !Rules.Contains(request.Rule) || !request.AllowChat.HasValue)
                throw new ArenaProblem(400, "invalid_room");
            return Results.Ok(await store.EditRoom(RoomId(id), Player(http), name, password, request.KeepPassword,
                request.AllowChat.Value, request.Rule, catalog, cancellation,
                PresentationGate.RequireClient(catalog.PresentationArchiveId, http.Request.Headers[PresentationGate.Header])));
        }).WithMetadata(new RequestSizeLimitAttribute(1024));
        authenticated.MapPost("/rooms/{id}/join", async (string id, ArenaJoinRequest? request, HttpContext http, ArenaStore store,
            ArenaBattleCatalog catalog, CancellationToken cancellation) =>
        {
            var password = request?.Password;
            if (!string.IsNullOrEmpty(password) && !IsPin(password)) throw new ArenaProblem(403, "incorrect_password");
            return Results.Ok(await store.JoinRoom(RoomId(id), Player(http), password, cancellation,
                PresentationGate.RequireClient(catalog.PresentationArchiveId, http.Request.Headers[PresentationGate.Header])));
        }).RequireRateLimiting(JoinLimit);
        authenticated.MapPost("/rooms/{id}/leave", async (string id, HttpContext http, ArenaStore store, CancellationToken cancellation) =>
        {
            await store.LeaveRoom(RoomId(id), Player(http), cancellation);
            return Results.NoContent();
        });
        authenticated.MapArenaDraft();
        authenticated.MapArenaSpectate();
        authenticated.MapGet("/rooms/{id}/events", ArenaRoomEventStream.Handle).DisableRequestTimeout();
        authenticated.MapGet("/rooms/{id}/messages", async (string id, long? after, int? waitMs, HttpContext http,
            ArenaStore store, ArenaRoomEvents events, CancellationToken cancellation) =>
        {
            if (after < 0 || waitMs is < 0 or > 8000) throw new ArenaProblem(400, "invalid_message");
            string roomId = RoomId(id);
            var player = Player(http);
            long cursor = after ?? 0;
            int wait = waitMs.GetValueOrDefault();
            // Subscribe before reading so a commit between the query and wait cannot be missed.
            using var subscription = wait > 0 ? events.Subscribe(roomId, RoomChange.Chat) : null;
            var messages = await store.ReadMessages(roomId, player, cursor, cancellation);
            if (messages.Count == 0 && subscription is not null)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                timeout.CancelAfter(wait);
                try { await subscription.ReadAsync(timeout.Token); }
                catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { }
                messages = await store.ReadMessages(roomId, player, cursor, cancellation);
            }
            return Results.Ok(new { messages });
        });
        authenticated.MapPost("/rooms/{id}/messages", async (string id, ArenaChatRequest request, HttpContext http,
            ArenaStore store, CancellationToken cancellation) =>
        {
            string roomId = RoomId(id);
            var (text, stickerId) = ParseChat(request);
            var message = await store.SendMessage(roomId, Player(http), text, stickerId, cancellation);
            return Results.Ok(message);
        }).WithMetadata(new RequestSizeLimitAttribute(4096));
    }

    private static (string Text, string? StickerId) ParseChat(ArenaChatRequest request) => request.Kind switch
    {
        null or "text" when string.IsNullOrEmpty(request.StickerId) =>
            (Normalize(request.Text, 240, "invalid_message"), null),
        "sticker" when string.IsNullOrEmpty(request.Text) && request.StickerId is { Length: > 0 and <= 48 } key &&
            ArenaChatStickers.Contains(key) => ("", key),
        _ => throw new ArenaProblem(400, "invalid_message")
    };

    internal static ArenaPlayer Player(HttpContext http) => (ArenaPlayer)http.Items[typeof(ArenaPlayer)]!;
    internal static string RoomId(string id) => Guid.TryParseExact(id, "N", out var parsed)
        ? parsed.ToString("N") : throw new ArenaProblem(404, "room_not_found");
    private static bool IsPin(string value) => value.Length == 4 && !value.AsSpan().ContainsAnyExceptInRange('0', '9');

    private static string Normalize(string? value, int maximum, string code)
    {
        if (value is null || value.Length > maximum * 2) throw new ArenaProblem(400, code);
        var trimmed = value.Trim();
        int length = 0;
        foreach (var rune in trimmed.EnumerateRunes())
        {
            if (Rune.IsControl(rune) || ++length > maximum) throw new ArenaProblem(400, code);
        }
        return length == 0 ? throw new ArenaProblem(400, code) : trimmed;
    }
}

internal sealed class ArenaProblem(int status, string code) : Exception(code)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

internal sealed record ArenaPlayerRequest(string? DisplayName, string? AvatarId);
internal sealed record ArenaCreateRoomRequest(string? Name, string? Password, bool AllowChat, string? Rule,
    int? PrebanCount, string? FirstPick, bool? BanProtection);
internal sealed record ArenaJoinRequest(string? Password);
internal sealed record ArenaEditRoomRequest(string? Name, string? Password, bool KeepPassword, bool? AllowChat, string? Rule);
internal sealed record ArenaChatRequest(string? Text, string? Kind, string? StickerId);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ArenaTelemetryRequest(string? EventId, string? Name);
internal sealed record ArenaPlayer(string Id, string DisplayName, string AvatarId);
internal sealed record ArenaSession(string Token, ArenaPlayer Player);
internal sealed record ArenaRoom(string Id, string Name, ArenaPlayer Host, bool RequiresPassword, bool AllowChat,
    string Rule, int MemberCount, int Capacity, DateTime CreatedAt, int PrebanCount, string FirstPick, bool BanProtection);
internal sealed record ArenaRoomSeats(string Left, string Right);
internal sealed record ArenaRoomState(ArenaRoom Room, IReadOnlyList<ArenaPlayer> Members, IReadOnlyList<string> ReadyPlayerIds,
    ArenaRoomSeats Seats)
{
    public bool SupportsDraftReady => true;
}
internal sealed record ArenaMessage(long Id, ArenaPlayer Player, string Text, DateTime CreatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StickerId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? SystemCode = null)
{
    public string Kind => SystemCode is not null ? "system" : StickerId is null ? "text" : "sticker";
}
