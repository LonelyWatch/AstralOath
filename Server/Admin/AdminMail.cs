using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MySqlConnector;

namespace AstralOath.Admin;

// The launcher and the game CLI share the same operating-system operator and server build.
// Only the CLI may freeze, confirm, audit or retry a delivery. The browser supplies no paths.
internal static class AdminMail
{
    private const string Realm = "undying-memory";
    private const int MaxRecipients = 50;
    internal sealed record Preview(string RealmId, string[] PlayerIds, Draft Draft);
    internal sealed record Draft(string Title, string Body, int ExpiresInDays, string LetterType,
        string SenderId, Attachment[] Attachments);
    internal sealed record Attachment(string Kind, string Key, int Quantity,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CustomEquipment? Equipment = null);
    internal sealed record CustomEquipment(string Slot, string SetId, int ItemLevel, int EnhanceLevel,
        string Grade, string MainKind, EquipmentLine[] Substats,
        string Name = "", string Description = "", string Icon = "");
    internal sealed record EquipmentLine(string Kind, int Value, int EnhancementCount);
    private sealed record Confirmation(string PreviewId);
    private sealed record Retry(string BatchId);
    internal sealed record Resource(string Kind, string Key, string Name, int MaxQuantity);
    internal sealed record DirectoryData(string RealmId, JsonElement LetterTypes, JsonElement Senders,
        Resource[] Resources, JsonElement Templates, JsonElement? EquipmentRules = null);
    private enum Operation { Catalog, Preview, Confirm, Status, Retry }

    internal static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 10
    };

    /// <summary>WebApplication app 为本机管理服务，string connectionString 为服务端连接。返回 void，注册邮件接口并限定并发任务数。</summary>
    internal static void Map(WebApplication app, string connectionString)
    {
        var slots = new SemaphoreSlim(2);
        DirectoryData? current = null;
        var group = app.MapGroup("/api/mail");
        group.MapGet("/catalog", (HttpRequest request) => Run(request, Operation.Catalog));
        group.MapPost("/preview", (HttpRequest request) => Run(request, Operation.Preview));
        group.MapPost("/confirm", (HttpRequest request) => Run(request, Operation.Confirm));
        group.MapGet("/status/{batchId}", (HttpRequest request, string batchId) => Run(request, Operation.Status, batchId));
        group.MapPost("/retry", (HttpRequest request) => Run(request, Operation.Retry));

        /// <summary>HttpRequest request 为管理请求，Operation operation 为固定操作，string? id 是批次编号。返回 Task&lt;IResult&gt;，只传递已校验的参数和目录。</summary>
        async Task<IResult> Run(HttpRequest request, Operation operation, string? id = null)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(request.HttpContext.RequestAborted,
                app.Lifetime.ApplicationStopping);
            deadline.CancelAfter(TimeSpan.FromSeconds(90));
            var ct = deadline.Token;
            if (!slots.Wait(0)) return Error("邮件任务运行中，请稍后重试。", 429);
            try
            {
                if (operation is Operation.Preview or Operation.Catalog)
                {
                    var input = operation == Operation.Preview ? await request.ReadFromJsonAsync<Preview>(Strict, ct) : null;
                    if (operation == Operation.Preview && !ValidEnvelope(input))
                        return Error("请检查区服、收件人、邮件内容及附件。每次最多指定 50 个玩家编号。");
                    var directory = Volatile.Read(ref current);
                    if (operation == Operation.Catalog || directory == null)
                    {
                        var result = await Execute(connectionString, ["catalog"], ct);
                        if (result is not IValueHttpResult { Value: JsonElement json }) return result;
                        directory = json.Deserialize<DirectoryData>(Strict);
                        if (directory?.RealmId != Realm || directory.Resources is not { Length: > 0 })
                            return Error("邮件目录不可用，请刷新后重试。", 503);
                        Volatile.Write(ref current, directory);
                        if (operation == Operation.Catalog) return result;
                    }
                    if (!ValidAttachments(input!.Draft, directory))
                        return Error("请检查区服、收件人、邮件内容及附件。每次最多指定 50 个玩家编号。");
                    return await PreviewMail(connectionString, input!, ct);
                }

                if (operation == Operation.Confirm)
                    id = (await request.ReadFromJsonAsync<Confirmation>(Strict, ct))?.PreviewId;
                else if (operation == Operation.Retry)
                    id = (await request.ReadFromJsonAsync<Retry>(Strict, ct))?.BatchId;
                if (!ValidId(id)) return Error("预览编号或批次编号格式有误。");
                id = id!.ToLowerInvariant();
                if (operation != Operation.Status && !await IsTargeted(connectionString, operation, id, ct))
                    return Error("仅可处理本区服指定收件人、最多 50 人的运营邮件。", 404);

                string[] args = operation switch
                {
                    Operation.Confirm => ["confirm", "--preview-id", id],
                    Operation.Status => ["status", "--batch-id", id],
                    _ => ["retry", "--batch-id", id]
                };
                return await Execute(connectionString, args, ct);
            }
            catch (JsonException) { return Error("请检查邮件字段、格式和数量。"); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return Error("操作超时。请查询批次或使用原预览编号重试，请勿重新创建邮件。", 504);
            }
            // 请求体超限等 HTTP 错误由 AdminSession 保留状态码并返回统一提示。
            catch (Exception error) when (error is not BadHttpRequestException)
            {
                // File names, connection details, drafts and raw CLI logs stay out of responses.
                return Error("邮件服务暂不可用。若已确认，请使用原预览编号或批次查询投递结果。", 503);
            }
            finally { slots.Release(); }
        }
    }

    private static bool ValidId(string? id) =>
        id?.Length == 32 && Guid.TryParseExact(id, "N", out var guid) && guid != Guid.Empty;

    /// <summary>Preview? input 为反序列化后的请求。返回 bool，格式不合法时在启动本机命令前拒绝。</summary>
    internal static bool ValidEnvelope(Preview? input)
    {
        if (input?.RealmId != Realm || input.PlayerIds is not { Length: >= 1 and <= MaxRecipients } ||
            !input.PlayerIds.All(ValidId) || input.Draft is not { } draft) return false;
        if (string.IsNullOrWhiteSpace(draft.Title) || draft.Title.Length > 120 || draft.Title.Any(char.IsControl) ||
            draft.Body is not { Length: <= 8000 } || draft.ExpiresInDays is < 1 or > 90 ||
            draft.Attachments is not { Length: <= 20 }) return false;
        return true;
    }

    /// <summary>Draft draft 为草稿，DirectoryData catalog 为当前目录。返回 bool，核对发件人、邮件种类、物品标识和数量上限。</summary>
    internal static bool ValidAttachments(Draft draft, DirectoryData catalog)
    {
        return catalog.Senders.EnumerateArray().Any(x => x.GetProperty("id").GetString() == draft.SenderId) &&
            catalog.LetterTypes.EnumerateArray().Any(x => x.GetProperty("id").GetString() == draft.LetterType) &&
            draft.Attachments.All(a => a is { Quantity: > 0 } && ValidEquipment(a) &&
                catalog.Resources.Any(r => r.Kind == a.Kind && r.Key == a.Key && a.Quantity <= r.MaxQuantity));
    }

    // 只允许定制装备携带词条。数值范围、强化轨迹和图片归属由目标游戏服再次校验。
    private static bool ValidEquipment(Attachment item)
    {
        if (item.Kind != "equipment" || item.Key != "custom") return item.Equipment == null;
        return item.Equipment is { ItemLevel: > 0, EnhanceLevel: >= 0 and <= 15,
                   Slot.Length: > 0, SetId.Length: > 0, MainKind.Length: > 0, Grade.Length: > 0,
                   Substats.Length: <= 4, Name.Length: <= 40, Description.Length: <= 240, Icon.Length: <= 64 } gear &&
               gear.Substats.All(line => line is { Kind.Length: > 0, Value: > 0, EnhancementCount: >= 0 and <= 5 });
    }

    // The CLI also supports whole-realm batches. Check its immutable snapshot before any
    // write by ID, so past CLI-wide previews cannot be submitted through this narrower UI.
    private static async Task<bool> IsTargeted(string connection, Operation operation, string id, CancellationToken ct)
    {
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync(ct);
        var match = operation == Operation.Confirm ? "p.preview_id = @id" :
            "p.preview_id = (SELECT preview_id FROM mail_batch WHERE batch_id = @id)";
        await using var command = new MySqlCommand($"""
            SELECT 1 FROM mail_preview p WHERE {match} AND p.realm_id = @realm
              AND p.scope = 'ids' AND p.recipient_count BETWEEN 1 AND @limit
            """, db);
        command.Parameters.AddWithValue("@id", id);
        command.Parameters.AddWithValue("@realm", Realm);
        command.Parameters.AddWithValue("@limit", MaxRecipients);
        return await command.ExecuteScalarAsync(ct) != null;
    }

    private static async Task<IResult> PreviewMail(string connection, Preview input, CancellationToken ct)
    {
        var root = RequiredPath("ASTRAL_ADMIN_PRIVATE");
        string path = Path.Combine(root, "Draft" + Guid.NewGuid().ToString("N") + ".json");
        bool created = false;
        try
        {
            await using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true))
            {
                created = true;
                await JsonSerializer.SerializeAsync(file, input.Draft, Strict, ct);
            }
            return await Execute(connection, ["preview", "--realm", Realm, "--to",
                string.Join(',', input.PlayerIds), "--template", path], ct);
        }
        finally
        {
            if (created) File.Delete(path);
        }
    }

    private static string RequiredPath(string key)
    {
        string? path = Environment.GetEnvironmentVariable(key);
        return path != null && Path.IsPathFullyQualified(path) ? path : throw new InvalidOperationException(key);
    }

    // 在本机操作员身份下执行服务端指令。string connection 为数据库连接串，string[] args 为固定指令及已验证参数，
    // CancellationToken ct 控制取消，string? input 是标准输入 JSON，string? bannerAction 非空时选用卡池命令。
    // bool account 表示仅运行固定的账号管理命令，网页不能指定进程参数。
    // 返回 Task<IResult>，仅公开成功结果及已知业务校验错误，不返回进程诊断。
    internal static async Task<IResult> Execute(string connection, string[] args, CancellationToken ct,
        string? input = null, string? bannerAction = null, bool account = false)
    {
        var dll = RequiredPath("ASTRAL_ADMIN_SERVER_DLL");
        var start = new ProcessStartInfo(RequiredPath("ASTRAL_ADMIN_DOTNET"))
        {
            WorkingDirectory = Path.GetDirectoryName(dll)!,
            RedirectStandardInput = input != null,
            StandardInputEncoding = input == null ? null : new UTF8Encoding(false),
            RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false,
            CreateNoWindow = true, StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        start.ArgumentList.Add(dll);
        start.ArgumentList.Add(account ? "account-admin" : bannerAction == null ? "mail" : "banners");
        foreach (string value in args) start.ArgumentList.Add(value);
        foreach (string key in start.Environment.Keys.Where(k =>
            k.StartsWith("ASTRAL_ADMIN_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        start.Environment["ConnectionStrings__MySql"] = connection;
        ct.ThrowIfCancellationRequested();
        using var child = Process.Start(start) ?? throw new InvalidOperationException();
        try
        {
            Task<string> output = child.StandardOutput.ReadToEndAsync(ct);
            Task<string> errors = child.StandardError.ReadToEndAsync(ct);
            if (input != null)
            {
                await child.StandardInput.WriteAsync(input.AsMemory(), ct);
                child.StandardInput.Close();
            }
            await child.WaitForExitAsync(ct);
            var result = await output;
            var error = await errors;
            if (child.ExitCode == 0)
                return Results.Json(JsonSerializer.Deserialize<JsonElement>(result));
            if (child.ExitCode != 2)
                return Error(account ? "账号操作未确认，请先刷新玩家列表核实状态。" :
                    bannerAction != null ? "卡池服务暂不可用，请刷新后重试。" :
                    args[0] == "campaign" ? "邮件活动服务暂不可用，请刷新后核对状态。" :
                    "投递服务暂不可用，请先查询原批次的处理结果。", 503);
            var code = JsonSerializer.Deserialize<JsonElement>(error).GetProperty("error").GetString();
            if (account) return code switch
            {
                "account_in_room" => Error("该玩家仍在模拟战房间，请退出房间后再操作。", 409),
                "account_changed" => Error("账号已变更或已处理，请刷新玩家列表。", 409),
                _ => Error("请检查玩家身份和账号操作。")
            };
            if (bannerAction != null) return Error(code ?? "卡池配置校验未通过。");
            return code switch
            {
                "mail_campaign_conflict" => Error("活动版本已更新，请刷新后再编辑。", 409),
                "mail_campaign_locked" => Error("活动已有投递记录或已执行，不能修改触发方式或起点。", 409),
                "mail_campaign_missing" => Error("未找到此邮件活动。", 404),
                "invalid_mail_campaign" => Error("请检查活动名称、触发方式、时间范围和邮件内容。"),
                "mail_unknown_recipient" => Error("收件人不存在或尚未在本区服注册。"),
                "mail_preview_expired" => Error("预览已过期，请重新预览。", 409),
                "mail_preview_not_found" => Error("预览不存在或属于其他操作者。", 404),
                "mail_batch_not_found" => Error("批次不存在或无权重试。", 404),
                "invalid_mail_spec" => Error("邮件或附件不符合本服的发放规则，请检查可用物品和总数量。"),
                _ => Error("邮件服务拒绝了请求，请检查收件人和邮件内容。")
            };
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await child.WaitForExitAsync(stop.Token);
            }
        }
    }

    private static IResult Error(string error, int status = 400) => Results.Json(new { error }, statusCode: status);
}
