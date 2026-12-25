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
    private static readonly string State = Path.Combine(Root, "StageState");
    private static readonly string Dotnet = Path.Combine(Root, "Runtime", "dotnet.exe");
    private static readonly string Game = Path.Combine(Root, "Game", "AstralOath.Server.dll");
    private static readonly string Admin = Path.Combine(Root, "Admin", "AstralOath.Admin.dll");
    private static string step = "读取参数";

    // 运行独立回环预演。string[] args 为空时常驻，--check 仅验包，--verify 可追加库、游戏、管理端口。返回 Task<int>，0 表示通过。
    private static async Task<int> Main(string[] args)
    {
        using var cancel = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cancel.Cancel(); };
        try
        {
            int[] ports = args switch
            {
                [] or ["--check"] or ["--verify"] => [13384, 7728, 7729],
                ["--verify", var db, var game, var admin] => [int.Parse(db), int.Parse(game), int.Parse(admin)],
                _ => throw new ArgumentException()
            };
            if (ports.Distinct().Count() != 3 || ports.Any(p => p is < 1024 or > 65535)) throw new ArgumentException();
            step = "校验离线包并检查是否已启动";
            using var manifest = File.Open(Path.Combine(Root, "Files.sha256"), FileMode.Open, FileAccess.Read, FileShare.None);
            CheckFiles(manifest);
            Console.WriteLine("离线包校验通过。");
            if (args is ["--check"]) return 0;
            foreach (int port in ports)
            {
                step = $"检查本机端口 {port}";
                using var listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
                listener.Start();
            }
            step = "核对私有目录与账号权限";
            var fresh = PrepareState();
            await Run(fresh, ports[0], ports[1], ports[2], args.Length == 0, cancel.Token);
            return 0;
        }
        catch (Exception ex)
        {
            string code = ex is MySqlException sql ? $" MySQL {sql.Number}" : ex.GetType().Name;
            Console.Error.WriteLine($"预演未通过。阶段「{step}」 {code}。请检查目录、端口及运行环境。");
            if (args.Length == 0 && !Console.IsInputRedirected)
            {
                Console.WriteLine("按回车键退出。");
                Console.ReadLine();
            }
            return 1;
        }
    }

    // 从磁盘反向核对清单并拒绝重解析点。Stream manifest 是持有独占锁的摘要文件。返回 void，发现污染或缺件时抛错。
    private static void CheckFiles(Stream manifest)
    {
        using var reader = new StreamReader(manifest, leaveOpen: true);
        var remaining = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length < 67 || line[64..66] != "  ") throw new InvalidDataException();
            remaining.Add(line[66..], line[..64]);
        }
        if (remaining.Count != 462) throw new InvalidDataException();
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
                    if (key != "StageState") dirs.Push(child);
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

    // 首次创建仅当前账户和 SYSTEM 可读写的目录，复用前核对权限和实例标记。无参数，返回 bool 表示首次初始化。
    private static bool PrepareState()
    {
        var dir = new DirectoryInfo(State);
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new UnauthorizedAccessException();
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        bool fresh = !dir.Exists;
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
        if (fresh && dir.EnumerateFileSystemInfos().Any()) throw new IOException();
        if (!fresh)
        {
            foreach (var entry in dir.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException();
            if (!File.Exists(Path.Combine(State, "Instance.txt")) || !File.Exists(Path.Combine(State, "Data", "auto.cnf")))
                throw new InvalidDataException();
        }
        return fresh;
    }

    // 参数 exe 为程序绝对路径，args 为非敏感参数，env 为进程级私有设置。返回 Process，由调用者负责等待和清理。
    private static Process Start(string exe, string[] args, Dictionary<string, string>? env = null)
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
        var child = Process.Start(info) ?? throw new IOException();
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

    // 等待初始化或迁移。Process child 为已启动的任务，CancellationToken ct 用于取消。Task 完成表示进程按时成功返回。
    private static async Task Finish(Process child, CancellationToken ct)
    {
        try
        {
            await child.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMinutes(3), ct);
            if (child.ExitCode != 0) throw new InvalidOperationException();
        }
        finally { Stop(child); }
    }
}
