using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace AstralOath.Admin;

internal static class AdminSession
{
    private const string Cookie = "AstralLocalAdmin";
    private sealed record Login(string Password);
    private sealed record Session(string Csrf, DateTimeOffset Expires);

    internal static void Install(WebApplication app, int port, string secret)
    {
        if (secret.Length < 24) throw new InvalidOperationException("Missing local management credential.");
        var secretBytes = Encoding.UTF8.GetBytes(secret);
        var sessions = new Dictionary<string,Session>(StringComparer.Ordinal);
        var failures = new Queue<DateTimeOffset>();
        var gate = new object();
        static string Token() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        static IResult Error(int status, string message) => Results.Json(new {error = message},statusCode: status);

        app.Use(async (context,next) =>
        {
            var request = context.Request;
            var response = context.Response;
            response.Headers.CacheControl = "no-store";
            response.Headers.ContentSecurityPolicy = "default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; " +
                "connect-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'none'; form-action 'self'";
            response.Headers.XContentTypeOptions = "nosniff";
            response.Headers["Referrer-Policy"] = "no-referrer";
            if (request.Host.Host is not ("localhost" or "127.0.0.1") || request.Host.Port != port ||
                context.Connection.RemoteIpAddress is { } ip && !IPAddress.IsLoopback(ip))
            {
                response.StatusCode = 400;
                return;
            }
            bool write = !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method);
            if (write && (!string.Equals(request.Headers.Origin.ToString(),"http://" + request.Host,StringComparison.Ordinal) ||
                HttpMethods.IsPost(request.Method) && !request.HasJsonContentType()))
            {
                await Error(403,"请从本机管理页面提交操作。").ExecuteAsync(context);
                return;
            }
            string? id = request.Cookies[Cookie];
            Session? session = null;
            if (id?.Length == 64)
            {
                lock (gate) sessions.TryGetValue(id,out session);
                if (session?.Expires <= DateTimeOffset.UtcNow) session = null;
            }
            bool loginRoute = request.Path == "/api/session" && request.Method is "GET" or "POST";
            if (!loginRoute && request.Path.StartsWithSegments("/api"))
            {
                if (session == null)
                {
                    await Error(401,"请重新登录管理后台。").ExecuteAsync(context);
                    return;
                }
                if (write && !string.Equals(session.Csrf,request.Headers["X-Admin-CSRF"].ToString(),StringComparison.Ordinal))
                {
                    await Error(403,"操作校验已失效，请刷新页面。").ExecuteAsync(context);
                    return;
                }
            }
            if (session != null) context.Items["csrf"] = session.Csrf;
            try { await next(context); }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested) { }
            catch (BadHttpRequestException error) when (!response.HasStarted)
            {
                await Error(error.StatusCode,"请求格式错误或数据量过大。").ExecuteAsync(context);
            }
            catch (Exception error) when (!response.HasStarted)
            {
                app.Logger.LogError("Admin request failed ({Kind})",error.GetType().Name);
                await Error(500,"操作未完成，请检查本机游戏服务和数据库。").ExecuteAsync(context);
            }
        });

        app.MapGet("/api/session", (HttpContext context) => Results.Json(new {
            authenticated = context.Items.ContainsKey("csrf"), csrf = context.Items["csrf"]
        }));
        app.MapPost("/api/session",(Login login,HttpContext context) =>
        {
            var now = DateTimeOffset.UtcNow;
            string id = Token(), csrf = Token();
            lock (gate)
            {
                while (failures.TryPeek(out var t) && t <= now.AddMinutes(-1)) failures.Dequeue();
                if (failures.Count >= 8) return Error(429,"尝试次数过多，请一分钟后再试。");
                if (login.Password == null || !CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(login.Password),secretBytes))
                {
                    failures.Enqueue(now);
                    return Error(401,"管理密码错误。");
                }
                if (context.Request.Cookies[Cookie] is { } old) sessions.Remove(old);
                foreach (string key in sessions.Where(pair => pair.Value.Expires <= now).Select(pair => pair.Key).ToArray())
                    sessions.Remove(key);
                if (sessions.Count >= 16) sessions.Remove(sessions.MinBy(entry => entry.Value.Expires).Key);
                sessions[id] = new Session(csrf,now.AddHours(8));
            }
            context.Response.Cookies.Append(Cookie,id,new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Strict,
                Path = "/api", MaxAge = TimeSpan.FromHours(8) });
            return Results.Json(new { authenticated = true, csrf });
        });
        app.MapDelete("/api/session",(HttpContext context) =>
        {
            lock (gate) sessions.Remove(context.Request.Cookies[Cookie]!);
            context.Response.Cookies.Delete(Cookie,new CookieOptions { Path = "/api" });
            return Results.Json(new { authenticated = false });
        });
    }
}
