using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MySqlConnector;

namespace AstralOath.Ops;

internal static partial class Program
{
    // manifest 是持有只读锁的本包清单。返回 string 摘要，阻止从待发布目录操作另一个版本的已开服实例。
    private static string ManifestDigest(Stream manifest)
    {
        manifest.Position = 0;
        return Convert.ToHexStringLower(SHA256.HashData(manifest));
    }

    // args 为完整启动器参数。返回 bool，限预览或携带准确预览摘要的确认命令。
    private static bool IsGoldCommand(string[] args) =>
        args is ["--gold-makeup", "preview"] ||
        (args is ["--gold-makeup", "apply", { Length: 64 } hash] &&
            hash.All(ch => char.IsAsciiDigit(ch) || ch is >= 'a' and <= 'f'));

    // digest 为已核验的程序清单摘要，ct 控制取消。返回已运行正式实例的游戏连接串。不创建或启动任何服务。
    private static async Task<string> GoldConnection(string digest, CancellationToken ct)
    {
        PrepareState(live: true, existingOnly: true);
        try
        {
            // 只有正常运行的启动器保持独占锁。能打开时是遗留文件，不得仅凭旧回执操作。
            using var unlocked = File.Open(Path.Combine(State, "Run.lock"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            throw new InvalidOperationException();
        }
        catch (IOException ex) when ((ex.HResult & 0xffff) == 32) { /* 已被独占 */ }

        using var receipt = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(State, "Receipt.json")));
        var info = receipt.RootElement;
        var uuid = File.ReadAllText(Path.Combine(State, "Instance.txt"));
        const int port = 13384;
        if (!info.GetProperty("Passed").GetBoolean() || info.GetProperty("Stopped").GetBoolean() ||
            info.GetProperty("LoopbackOnly").GetBoolean() || info.GetProperty("ProgramDigest").GetString() != digest ||
            info.GetProperty("DatabasePort").GetInt32() != port || info.GetProperty("Instance").GetString() != uuid ||
            !Guid.TryParse(uuid, out _)) throw new InvalidDataException();
        using var keys = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(State, "Secrets.json")));
        var password = keys.RootElement.GetProperty("game").GetString() ?? throw new InvalidDataException();
        var connection = InstanceConnection("astraloath", "game", password, port);
        await using var db = new MySqlConnection(connection);
        await db.OpenAsync(ct);
        await using var cmd = new MySqlCommand("SELECT @@server_uuid,@@datadir,@@port", db);
        await using var result = await cmd.ExecuteReaderAsync(ct);
        if (!await result.ReadAsync(ct) || result.GetString(0) != uuid || result.GetInt32(2) != port ||
            !Path.TrimEndingDirectorySeparator(Path.GetFullPath(result.GetString(1)))
                .Equals(Path.Combine(State, "Data"), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
        return connection;
    }

    // 全服汇总或补偿命令允许处理 30 分钟，启动器额外给回执和清理保留一分钟，不调整其他命令的时限。
    private const int GoldCommandMinutes = 31;

    // args 为已验证的补偿参数，connection 为本机游戏连接。返回随包运行时的 ProcessStartInfo，不执行命令。
    private static ProcessStartInfo GoldStartInfo(string[] args, string connection)
    {
        var info = BuildStartInfo(Dotnet, [Game, "mail", "gold-makeup", .. args[1..]],
            new() { ["ConnectionStrings__MySql"] = connection });
        info.StandardOutputEncoding = info.StandardErrorEncoding = Encoding.UTF8;
        return info;
    }

    // args 为启动器参数。返回 Task<int>，0 是成功，2 是预览已变化，其他为未能确认结果。只将合法汇总送回脚本。
    private static async Task<int> GoldMakeup(string[] args)
    {
        if (!IsGoldCommand(args)) return 1;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(GoldCommandMinutes));
            using var manifest = File.Open(Path.Combine(Root, "Files.sha256"), FileMode.Open, FileAccess.Read, FileShare.Read);
            CheckFiles(manifest, live: true);
            State = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AstralOathLive");
            var connection = await GoldConnection(ManifestDigest(manifest), timeout.Token);
            var info = GoldStartInfo(args, connection);
            var child = Process.Start(info) ?? throw new IOException();
            try
            {
                var output = child.StandardOutput.ReadToEndAsync(timeout.Token);
                var error = child.StandardError.ReadToEndAsync(timeout.Token);
                await child.WaitForExitAsync(timeout.Token);
                var body = await output;
                var diagnostic = await error;
                if (child.ExitCode != 0)
                {
                    using var failed = JsonDocument.Parse(diagnostic);
                    return failed.RootElement.GetProperty("error").GetString() == "gold_makeup_changed" ? 2 : 1;
                }
                Console.WriteLine(GoldSummary(body, args));
                return 0;
            }
            finally { Stop(child); }
        }
        catch (Exception) { return 1; } // 不回显原始日志、异常、连接信息或邮件内容。
    }

    // body 是 Host 的 JSON 结果，args 是已验证的命令参数。仅序列化本操作的公开汇总，超大金额始终以十进制原文传递。
    private static string GoldSummary(string body, string[] args)
    {
        using var document = JsonDocument.Parse(body);
        var data = document.RootElement;
        var hash = data.GetProperty("previewHash").GetString();
        if (data.GetProperty("realmId").GetString() != "undying-memory" ||
            data.GetProperty("mode").GetString() != args[1] || hash is null ||
            !IsGoldCommand(["--gold-makeup", "apply", hash]) ||
            (args.Length == 3 && args[2] != hash)) throw new InvalidDataException();
        // key 为金额字段名。返回非负十进制整数字符串，其他内容一律拒绝。
        string Amount(string key)
        {
            var value = data.GetProperty(key).GetString();
            return !string.IsNullOrEmpty(value) && value.All(char.IsAsciiDigit) ? value : throw new InvalidDataException();
        }
        return JsonSerializer.Serialize(new
        {
            realmId = "undying-memory", mode = args[1], previewHash = hash,
            firstDoubleRevision = data.GetProperty("firstDoubleRevision").GetInt64(),
            players = data.GetProperty("players").GetInt64(), battles = data.GetProperty("battles").GetInt64(),
            sweeps = data.GetProperty("sweeps").GetInt64(), sweepRuns = data.GetProperty("sweepRuns").GetInt64(),
            issuedPlayers = data.GetProperty("issuedPlayers").GetInt64(), totalGold = Amount("totalGold"),
            remainingGold = Amount("remainingGold"), issuedGold = Amount("issuedGold")
        });
    }
}
