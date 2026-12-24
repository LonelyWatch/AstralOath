using System.Text.Json;

namespace AstralOath.Admin;

internal static class MailCampaignApi
{
    // 参数 WebApplication app 是安装了 AdminSession 的回环管理服务，string connection 是其数据库连接串。
    // 返回 void。浏览器只能选择固定操作和填写活动，不接受自定义指令、区服、操作者或文件路径。
    internal static void Map(WebApplication app, string connection)
    {
        var slots = new SemaphoreSlim(2);
        var group = app.MapGroup("/api/mail/campaigns");
        group.MapGet("", (HttpRequest request) => Run(request, "list"));
        group.MapGet("/{id}", (HttpRequest request, string id) => Run(request, "detail", id));
        group.MapPost("/preview", (HttpRequest request) => Run(request, "preview"));
        group.MapPost("/save", (HttpRequest request) => Run(request, "save"));
        group.MapPost("/toggle", (HttpRequest request) => Run(request, "toggle"));

        // 参数 HttpRequest request 为已认证请求，string action 为固定操作，string? id 为详情编号。
        // 返回 Task<IResult>，把活动正文经标准输入交给服务端复用邮件规则校验，超时或关闭时终止子进程。
        async Task<IResult> Run(HttpRequest request, string action, string? id = null)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(request.HttpContext.RequestAborted,
                app.Lifetime.ApplicationStopping);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            if (!slots.Wait(0)) return Results.Json(new { error = "邮件活动查询繁忙，请稍后重试。" }, statusCode: 429);
            try
            {
                string payload;
                if (action == "list") payload = "{}";
                else if (action == "detail")
                {
                    if (id != "dailyQuest" && (!Guid.TryParseExact(id, "N", out var key) || key == Guid.Empty))
                        return Results.Json(new { error = "邮件活动编号无效。" }, statusCode: 400);
                    payload = JsonSerializer.Serialize(new { id });
                }
                else
                {
                    var value = await request.ReadFromJsonAsync<JsonElement>(AdminMail.Strict, timeout.Token);
                    if (value.ValueKind != JsonValueKind.Object) throw new JsonException();
                    payload = value.GetRawText();
                }
                return await AdminMail.Execute(connection, ["campaign", action], timeout.Token, payload);
            }
            catch (JsonException) { return Results.Json(new { error = "邮件活动数据格式错误。" }, statusCode: 400); }
            catch (OperationCanceledException) when (!request.HttpContext.RequestAborted.IsCancellationRequested)
            {
                return Results.Json(new { error = "邮件活动操作超时，请刷新后核对状态。" }, statusCode: 504);
            }
            finally { slots.Release(); }
        }
    }
}
