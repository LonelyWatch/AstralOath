namespace AstralOath.Admin;

internal static class BannerApi
{
    // app 为回环管理应用，connection 是本机运行账号连接。返回 void，路由共用登录、来源与防伪校验。
    internal static void Map(WebApplication app, string connection)
    {
        app.MapGet("/api/banners", (CancellationToken ct) => Run("read", null, ct));
        foreach (string action in new[] { "preview", "save" })
            app.MapPost("/api/banners/"+action, (HttpRequest req,CancellationToken ct) => Run(action,req,ct));

        // action 是固定命令，request 是受限请求体，ct 在断开时取消。返回 Task<IResult>，包括校验错误或最新排期。
        async Task<IResult> Run(string action, HttpRequest? request, CancellationToken ct)
        {
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(25));
            string input="{}";
            if (request!=null)
            {
                if (!request.HasJsonContentType()) return Results.BadRequest(new { error="请使用 JSON 提交排期。" });
                using var reader=new StreamReader(request.Body);
                input=await reader.ReadToEndAsync(timeout.Token);
            }
            return await AdminMail.Execute(connection,[action],timeout.Token,input,action);
        }
    }
}
