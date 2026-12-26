using System.Security.Cryptography;
using System.Text.Json;
using MySqlConnector;

namespace AstralOath.Admin;

internal static class AccountApi
{
    private sealed record Request(string PlayerId, string Action);
    private sealed record Confirmation(string PlayerId, string Action, string Token, string ConfirmUid);
    private sealed record Preview(string PlayerId, string Action, string Name, string Uid, string Token, DateTimeOffset ExpiresAt);

    // app 为 WebApplication 回环管理站，connection 为 string 本机连接，clock 为 TimeProvider? 测试时钟。
    // 返回 void，注册预览及确认路由。每个管理会话最多一份待确认预览，进程退出全部失效。
    internal static void Map(WebApplication app, string connection, TimeProvider? clock = null)
    {
        var pending = new Dictionary<string, Preview>(StringComparer.Ordinal);
        var time = clock ?? TimeProvider.System;
        app.MapPost("/api/accounts/preview", (HttpRequest request) => Handle(request.HttpContext, false));
        app.MapPost("/api/accounts/execute", (HttpRequest request) => Handle(request.HttpContext, true));

        // context 为 HttpContext 已校验的后台请求，execute 为 bool 是否消费预览。
        // 返回 Task<IResult>，包含安全预览、执行回执或脱敏业务错误。
        async Task<IResult> Handle(HttpContext context, bool execute)
        {
            if (context.Items["csrf"] is not string session) return Results.Unauthorized();
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
            timeout.CancelAfter(TimeSpan.FromSeconds(execute ? 25 : 10));
            var ct = timeout.Token;
            try
            {
                if (execute)
                {
                    var input = await context.Request.ReadFromJsonAsync<Confirmation>(AdminMail.Strict, ct);
                    Preview? target;
                    lock (pending)
                    {
                        if (input == null || !pending.TryGetValue(session, out target) || target.Token != input.Token)
                            return Results.Conflict(new {error = "请在当前会话重新预览。"});
                        pending.Remove(session);
                    }
                    if (target.ExpiresAt <= time.GetUtcNow() || target.Action != input.Action ||
                        target.PlayerId != input.PlayerId || target.Uid != input.ConfirmUid)
                        return Results.Conflict(new {error = "预览已过期或确认内容不匹配，请重新预览。"});
                    string json = JsonSerializer.Serialize(new {target.PlayerId, target.Uid, target.Name, target.Action});
                    return await AdminMail.Execute(connection, [], ct, json, account: true);
                }

                var request = await context.Request.ReadFromJsonAsync<Request>(AdminMail.Strict, ct);
                if (request == null || request.Action is not ("reset" or "delete") ||
                    !Guid.TryParseExact(request.PlayerId, "N", out var id) || id.ToString("N") != request.PlayerId)
                    return Results.BadRequest(new {error = "请选择单个有效账号和操作。"});
                await using var db = new MySqlConnection(connection);
                await db.OpenAsync(ct);
                using var query = new MySqlCommand("""
                    SELECT p.display_name,CAST(u.uid AS CHAR),
                        EXISTS(SELECT 1 FROM arena_room WHERE host_id=p.id)
                        OR EXISTS(SELECT 1 FROM arena_room_member WHERE player_id=p.id)
                    FROM arena_player p JOIN entry_account a ON a.player_id=p.id
                    JOIN player_public_identity u ON u.player_id=p.id WHERE p.id=@id
                    """, db);
                query.Parameters.AddWithValue("@id", request.PlayerId);
                await using var row = await query.ExecuteReaderAsync(ct);
                if (!await row.ReadAsync(ct)) return Results.NotFound(new {error = "未找到已注册且有 UID 的账号。"});
                if (row.GetBoolean(2)) return Results.Conflict(new {error = "该玩家仍在模拟战房间，请退出房间后再操作。"});
                var now = time.GetUtcNow();
                var preview = new Preview(request.PlayerId, request.Action, row.GetString(0), row.GetString(1),
                    Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), now.AddMinutes(2));
                lock (pending)
                {
                    foreach (var expired in pending.Where(p => p.Value.ExpiresAt <= now).Select(p => p.Key).ToArray())
                        pending.Remove(expired);
                    pending[session] = preview;
                }
                var summary = (request.Action == "reset"
                    ? "保留登录账号、邮箱、密码、注册时间、公开 UID 和昵称。内部玩家编号将更换，下次登录从初始阵容开始。"
                    : "永久删除登录账号和玩家档案，释放用户名和邮箱。重新注册会获得新账号。")
                    + "此操作将注销现有会话，清空全部进度、英雄、装备、神器、货币、邮件和好友关系。保留审计、投递批次及双方模拟战历史。无法撤销。";
                return Results.Ok(new {preview.PlayerId, preview.Action, preview.Name, preview.Uid,
                    preview.Token, preview.ExpiresAt, summary});
            }
            catch (JsonException) { return Results.BadRequest(new {error = "请检查账号操作参数。"}); }
            catch (OperationCanceledException) when (!context.RequestAborted.IsCancellationRequested)
            {
                return Results.Json(new {error = "请求超时，请先刷新玩家列表核实状态。"}, statusCode: 504);
            }
        }
    }
}
