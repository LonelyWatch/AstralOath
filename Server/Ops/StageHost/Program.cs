using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using MySqlConnector;

namespace AstralOath.Ops;

[SupportedOSPlatform("windows")]
internal static partial class Program
{
    private static readonly string Root = AppContext.BaseDirectory;
    private static string State = Path.Combine(Root, "StageState");
    private static readonly string Dotnet = Path.Combine(Root, "Runtime", "dotnet.exe");
    private static readonly string Game = Path.Combine(Root, "Game", "AstralOath.Server.dll");
    private static readonly string Admin = Path.Combine(Root, "Admin", "AstralOath.Admin.dll");
    private static string step = "读取参数";

    // args（string[]）指定正式启动、只读程序或资源检查、离线预演。返回 Task<int>，完成时 0 表示成功。
    private static async Task<int> Main(string[] args)
    {
        if (args is ["--gold-makeup", ..]) return await GoldMakeup(args);
        bool live = args is ["--live"] or ["--check-live"] or ["--check-delivery", _, _];
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            if (!live) cancel.Cancel();
            else Console.WriteLine("正式服防误停。请按窗口提示正常退出。");
        };
        try
        {
            int[] ports = args switch
            {
                ["--live"] or ["--check-live"] or ["--check-delivery", _, _] => [13384, 7728, 7729],
                [] or ["--check"] or ["--verify"] => [13384, 7728, 7729],
                ["--verify", var db, var game, var admin] => [int.Parse(db), int.Parse(game), int.Parse(admin)],
                _ => throw new ArgumentException()
            };
            if (ports.Distinct().Count() != 3 || ports.Any(p => p is < 1024 or > 65535)) throw new ArgumentException();
            step = "检查文件和启动锁，已运行时请回到原窗口";
            // 正式进程由 Run.lock 互斥。允许在线验签进程同时只读核对同一程序清单。
            using var manifest = File.Open(Path.Combine(Root, "Files.sha256"), FileMode.Open, FileAccess.Read, live ? FileShare.Read : FileShare.None);
            CheckFiles(manifest, live);
            // 只读演练允许指定测试目录与临时公钥，不接入正式数据库及证书。
            if (args is ["--check-delivery", var sample, var trust])
            {
                await CheckDelivery(sample, trust, cancel.Token);
                return 0;
            }
            IPAddress? address = null;
            if (live)
            {
                State = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AstralOathLive");
                var value = File.ReadAllText(Path.Combine(Root, "PublicIp.txt")).Trim();
                address = IPAddress.Parse(value);
                if (address.AddressFamily != AddressFamily.InterNetwork || address.ToString() != value ||
                    IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any)) throw new InvalidDataException();
            }
            Console.WriteLine(live ? $"星轮誓约正式包校验通过。目标 IP {address}" : "离线包校验通过。");
            if (args is ["--check"] or ["--check-live"]) return 0;
            foreach (int port in ports)
            {
                step = $"检查端口 {port}，请确认是否已有服务或预演在运行";
                using var listener = new TcpListener(live && port == ports[1] ? IPAddress.Any : IPAddress.Loopback, port) { ExclusiveAddressUse = true };
                listener.Start();
            }
            step = "核对私有目录与账号权限";
            PrepareState(live);
            using var instanceLock = live ? File.Open(Path.Combine(State, "Run.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None) : null;
            var fresh = !Directory.Exists(Path.Combine(State, "Data"));
            var settings = address == null ? null : await PrepareLive(address, fresh, cancel.Token);
            await Run(fresh, ports[0], ports[1], ports[2], live || args.Length == 0, cancel.Token, settings,
                live ? ManifestDigest(manifest) : null);
            return 0;
        }
        catch (Exception ex)
        {
            string code = ex is MySqlException sql ? $" MySQL {sql.Number}" : ex.GetType().Name;
            Console.Error.WriteLine($"{(live ? "正式服未能启动或已停止" : "预演未通过")}。阶段「{step}」 {code}。");
            if (args.Length == 0 && !Console.IsInputRedirected)
            {
                Console.WriteLine("按回车键退出。");
                Console.ReadLine();
            }
            return 1;
        }
    }

    // files 为包内已登记的相对路径和摘要，live 表示正式服。返回 void。新版正式入口必须与补偿工具一起发布。
    private static void CheckStageLayout(IReadOnlyDictionary<string, string> files, bool live)
    {
        bool withDelivery = files.ContainsKey("DeliveryKey.json");
        if ((!live && withDelivery) || files.Count != (withDelivery ? 469 : live ? 468 : 462)) throw new InvalidDataException();
        foreach (var name in new[] { "Start.cmd", "PublicIp.txt", "Game/Acme/lego.exe", "Game/Acme/LICENSE", "GoldMakeup.ps1", "GoldMakeup.cmd" })
            if (files.ContainsKey(name) != live) throw new InvalidDataException();
    }

    // 从磁盘反向核对清单并拒绝重解析点。Stream manifest 是只读摘要文件，bool live 指示正式包。返回 void，发现污染或缺件时抛错。
    private static void CheckFiles(Stream manifest, bool live)
    {
        using var reader = new StreamReader(manifest, leaveOpen: true);
        var remaining = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length < 67 || line[64..66] != "  ") throw new InvalidDataException();
            remaining.Add(line[66..], line[..64]);
        }
        CheckStageLayout(remaining, live);
        var dirs = new Stack<DirectoryInfo>();
        dirs.Push(new DirectoryInfo(Root));
        while (dirs.TryPop(out var dir))
        {
            if (dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            foreach (var entry in dir.EnumerateFileSystemInfos())
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
                var key = Path.GetRelativePath(Root, entry.FullName).Replace('\\', '/');
                if (entry is DirectoryInfo child)
                {
                    if (live || key != "StageState") dirs.Push(child);
                    continue;
                }
                if (key == "Files.sha256") continue;
                if (!remaining.Remove(key, out var expected)) throw new InvalidDataException();
                using var input = File.OpenRead(entry.FullName);
                if (Convert.ToHexStringLower(SHA256.HashData(input)) != expected) throw new InvalidDataException();
            }
        }
        if (remaining.Count != 0) throw new InvalidDataException();
    }

    // live 表示正式服，existingOnly 限制为在线工具读取既有实例的必要文件，绝不初始化。返回 void，核对目录和权限。
    private static void PrepareState(bool live, bool existingOnly = false)
    {
        var dir = new DirectoryInfo(State);
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new UnauthorizedAccessException();
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
        bool fresh = !dir.Exists;
        if (existingOnly && fresh) throw new DirectoryNotFoundException();
        if (fresh)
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
        if (existingOnly)
        {
            // 在线进程工作时不扫描完整资源目录及 MySQL 临时文件，也不跟随链接。
            foreach (var name in new[] { "Data", "Instance.txt", "Run.lock", "Receipt.json", "Secrets.json" })
                if (File.GetAttributes(Path.Combine(State, name)).HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            return;
        }
        if (fresh && dir.EnumerateFileSystemInfos().Any()) throw new IOException();
        if (!fresh)
        {
            foreach (var entry in dir.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            if (live && !Directory.Exists(Path.Combine(State, "Data")))
            {
                if (new[] { "Instance.txt", "Secrets.json", "Access.txt", "Receipt.json" }.Any(name => File.Exists(Path.Combine(State, name))))
                    throw new InvalidDataException("已有实例缺少数据目录。");
                return;
            }
            if (!File.Exists(Path.Combine(State, "Instance.txt")) || !File.Exists(Path.Combine(State, "Data", "auto.cnf")))
                throw new InvalidDataException();
        }
    }

    // exe 为程序绝对路径，args 为非敏感参数，env 为进程级私有设置。返回仅保留所需变量的 ProcessStartInfo。
    private static ProcessStartInfo BuildStartInfo(string exe, string[] args, Dictionary<string, string>? env)
    {
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = exe == Dotnet ? Path.GetDirectoryName(args[0])! : State,
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        info.Environment.Clear();
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        info.Environment["SystemRoot"] = info.Environment["windir"] = windows;
        info.Environment["PATH"] = Environment.SystemDirectory + ";" + windows;
        foreach (var name in new[] { "APPDATA", "LOCALAPPDATA", "TEMP", "TMP", "USERPROFILE" }) info.Environment[name] = State;
        info.Environment["DOTNET_ROOT"] = Path.GetDirectoryName(Dotnet);
        info.Environment["DOTNET_ENVIRONMENT"] = info.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        if (env != null) foreach (var pair in env) info.Environment[pair.Key] = pair.Value;
        foreach (string arg in args) info.ArgumentList.Add(arg);
        return info;
    }

    // 参数 exe 为程序绝对路径，args 为非敏感参数，env 为进程级私有设置。返回 Process，由调用者负责等待和清理。
    private static Process Start(string exe, string[] args, Dictionary<string, string>? env = null)
    {
        var child = Process.Start(BuildStartInfo(exe, args, env)) ?? throw new IOException();
        if (env?.ContainsKey("Server__AcmeDirectory") == true)
            child.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null || (!e.Data.Contains("Foundation.IpRenewal") && !e.Data.Contains("Foundation.LiveCertificate"))) return;
                try
                {
                    using var message = JsonDocument.Parse(e.Data);
                    if (message.RootElement.TryGetProperty("Message", out var text)) Console.WriteLine(text.GetString());
                }
                catch (JsonException) { /* 忽略非结构化输出，避免暴露子进程环境。 */ }
            };
        child.BeginOutputReadLine();
        child.BeginErrorReadLine();
        return child;
    }

    // 仅清理本次创建的子进程。Process? child 为空时无需处理，返回 void，超时则报错。
    private static void Stop(Process? child)
    {
        if (child == null) return;
        using (child)
        {
            if (!child.HasExited) child.Kill(true);
            if (!child.WaitForExit(12000)) throw new TimeoutException();
        }
    }

    // 等待初始化、迁移或签发。child 为已启动的进程，ct 用于取消，minutes 为最长等待分钟数。Task 完成表示进程按时成功返回。
    private static async Task Finish(Process child, CancellationToken ct, int minutes = 3)
    {
        try
        {
            await child.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMinutes(minutes), ct);
            if (child.ExitCode != 0) throw new InvalidOperationException();
        }
        finally { Stop(child); }
    }
}
