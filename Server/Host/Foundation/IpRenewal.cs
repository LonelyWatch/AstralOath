using System.Diagnostics;
using System.Net;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;

namespace AstralOath.Server.Foundation;

internal sealed class IpRenewal : BackgroundService
{
    internal static readonly TimeSpan Interval = TimeSpan.FromHours(6);
    internal static readonly TimeSpan Retry = TimeSpan.FromMinutes(30);
    private const string ToolHash = "73029398D87A666F6A3F1632D033A6BA720FF6A540E40E5950294ED24A9C9EB9";
    private readonly string folder, path, password;
    private readonly IPAddress ip;
    private readonly ILogger<IpRenewal> logger;

    // directory 为独立私有目录，livePath 为正式 PFX，secret 为口令，address 为公网 IP，accepted 记录运营者是否同意条款。
    // hostRoot 和 contentRoot 是须隔离的程序与下载目录，log 接收脱敏状态。构造后台任务，参数错误时在任何外部请求前失败。
    internal IpRenewal(string directory, string livePath, string secret, IPAddress address, bool accepted,
        string hostRoot, string? contentRoot, ILogger<IpRenewal> log)
    {
        if (!accepted) throw new InvalidOperationException("请先阅读并确认 Let's Encrypt 订户协议。");
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            throw new InvalidOperationException("自动签发需要 Windows x64 服务端。");
        var octets = address.GetAddressBytes();
        if (octets.Length != 4 || octets[0] is 0 or 10 or 127 or >= 224 ||
            octets[0] == 100 && octets[1] is >= 64 and <= 127 ||
            octets[0] == 169 && octets[1] == 254 || octets[0] == 172 && octets[1] is >= 16 and <= 31 ||
            octets[0] == 192 && octets[1] == 168)
            throw new InvalidOperationException("自动签发需要固定的公网 IPv4 地址。");
        if (string.IsNullOrWhiteSpace(secret) || secret.Length < 24)
            throw new InvalidOperationException("请使用独立随机的 PFX 口令，至少 24 个字符。");
        if (!Path.IsPathFullyQualified(directory) || !Path.IsPathFullyQualified(livePath) || directory.StartsWith(@"\\"))
            throw new InvalidOperationException("证书和签发目录需要本机绝对路径。");
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        path = Path.Combine(folder, "Live.pfx");
        if (!string.Equals(Path.GetFullPath(livePath), path, StringComparison.OrdinalIgnoreCase) ||
            folder == Path.GetPathRoot(folder))
            throw new InvalidOperationException("正式证书必须是独立签发目录下的 Live.pfx。");
        var prefix = folder + Path.DirectorySeparatorChar;
        foreach (var root in new[] { hostRoot, contentRoot, AppContext.BaseDirectory })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var other = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar;
            if (prefix.StartsWith(other, StringComparison.OrdinalIgnoreCase) || other.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("签发目录必须与程序和资源目录分离。");
        }
        password = secret;
        ip = address;
        logger = log;
    }

    // directory 为专用账户与证书目录，address 为公网 IP，secret 为 PFX 口令。返回 ProcessStartInfo，口令仅交给子进程，不继承游戏配置。
    internal static ProcessStartInfo Command(string directory, IPAddress address, string secret)
    {
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Acme", "lego.exe"))
        {
            WorkingDirectory = directory,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true
        };
        info.Environment.Clear();
        foreach (var key in new[] { "SystemRoot", "windir", "SystemDrive" })
            if (Environment.GetEnvironmentVariable(key) is string value) info.Environment[key] = value;
        info.Environment["TMP"] = info.Environment["TEMP"] = directory;
        info.Environment["USERPROFILE"] = info.Environment["HOME"] = directory;
        info.Environment["LEGO_PFX_PASSWORD"] = secret;
        foreach (var value in new[] { "run", "--accept-tos", "--server", "https://acme-v02.api.letsencrypt.org/directory",
            "--account-id", "AstralOath", "--domains", address.ToString(), "--profile", "shortlived",
            "--http", "--http.address", ":80", "--path", directory, "--cert.name", "GameIp",
            "--key-type", "RSA2048", "--pfx", "--pfx.format", "SHA256" })
            info.ArgumentList.Add(value);
        return info;
    }

    // 无参数。返回 void，首次创建只给服务身份和 SYSTEM 授权的目录，复用时拒绝宽松权限和目录重定向。
    [SupportedOSPlatform("windows")]
    private void PrepareDirectory()
    {
        var dir = new DirectoryInfo(folder);
        for (var d = dir; d != null; d = d.Parent)
            if (d.Exists && d.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new UnauthorizedAccessException();
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new UnauthorizedAccessException();
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        if (!dir.Exists)
        {
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            foreach (var sid in new[] { user, system })
                acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
                    InheritanceFlags.ObjectInherit | InheritanceFlags.ContainerInherit, PropagationFlags.None, AccessControlType.Allow));
            dir.Create(acl);
        }
        var security = dir.GetAccessControl();
        if (!security.AreAccessRulesProtected) throw new UnauthorizedAccessException();
        foreach (FileSystemAccessRule rule in security.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            if (rule.IdentityReference != user && rule.IdentityReference != system) throw new UnauthorizedAccessException();
        foreach (var entry in dir.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new UnauthorizedAccessException();
    }

    // token 表示命令或宿主取消。返回 Task<bool>，工具检查成功且已验证正式证书时为真，任何签发错误都不停止游戏服务。
    internal async Task<bool> RenewAsync(CancellationToken token)
    {
        try
        {
            if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
            token.ThrowIfCancellationRequested();
            PrepareDirectory();
            using var mutex = File.Open(Path.Combine(folder, "Renew.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            var command = Command(folder, ip, password);
            using var tool = File.OpenRead(command.FileName);
            if (Convert.ToHexString(SHA256.HashData(tool)) != ToolHash)
                throw new InvalidDataException("签发工具完整性异常。");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(15));
            using var process = Process.Start(command) ?? throw new IOException();
            process.StandardInput.Close();
            try
            {
                await Task.WhenAll(process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, timeout.Token),
                    process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token),
                    process.WaitForExitAsync(timeout.Token));
            }
            finally
            {
                if (!process.HasExited) process.Kill();
            }
            if (process.ExitCode != 0)
            {
                logger.LogError("IP 证书检查失败，退出码 {Code}。请检查公网 TCP 80 验证、出站 HTTPS 和 CA 状态。", process.ExitCode);
                return false;
            }
            token.ThrowIfCancellationRequested();
            var bytes = CertificateFile.Read(Path.Combine(folder, "certificates", "GameIp.pfx"));
            var changed = CertificateFile.Publish(path, bytes, password, ip);
            logger.LogInformation("IP 证书检查完成，是否发布新版本 {Changed}。", changed);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { return false; }
        catch (Exception error)
        {
            logger.LogError("IP 证书检查未完成，保留当前证书。错误类型 {Type}，请检查工具、权限、时限和证书链。", error.GetType().Name);
            return false;
        }
    }

    // stoppingToken 为宿主停止信号。返回 Task，按短证书策略由工具判定续期窗口，失败后缩短复查间隔。
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var ok = await RenewAsync(stoppingToken);
            await Task.Delay(ok ? Interval : Retry, stoppingToken);
        }
    }
}
