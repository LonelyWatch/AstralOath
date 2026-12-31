using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using MySqlConnector;

namespace AstralOath.Ops;

internal static partial class Program
{
    // 入口按应用版本先于资源清单检查强更。与双端公开版本同步，避免旧客户端尝试加载不兼容的启动代码。
    private const string MinimumPlayer = "0.4.3";

    // 与本次发布的游戏程序集核对迁移和内置卡池，避免迁移编号跳号或活动排期变化导致误判。
    private static (HashSet<string> Migrations, HashSet<string> Banners) ReadPackageDefaults()
    {
        const string prefix = "AstralOath.Server.Foundation.Migrations.";
        var assembly = System.Reflection.Assembly.LoadFrom(Game);
        var migrations = assembly.GetManifestResourceNames()
            .Where(x => x.StartsWith(prefix, StringComparison.Ordinal) && x.EndsWith(".sql", StringComparison.Ordinal))
            .Select(x => x[prefix.Length..]).ToHashSet(StringComparer.Ordinal);
        using var stream = assembly.GetManifestResourceStream("AstralOath.SummonBanners") ?? throw new InvalidDataException();
        using var catalog = JsonDocument.Parse(stream);
        var banners = catalog.RootElement.GetProperty("banners").EnumerateArray()
            .Select(x => x.GetProperty("id").GetString() ?? throw new InvalidDataException()).ToHashSet(StringComparer.Ordinal);
        if (migrations.Count == 0 || banners.Count == 0) throw new InvalidDataException();
        return (migrations, banners);
    }

    // schema、user、password 为实例库名和私有连接参数，dbPort 是本机端口。返回仅供子进程环境变量使用的连接串。
    private static string InstanceConnection(string schema, string user, string password, int dbPort) =>
        new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = (uint)dbPort, Database = schema, UserID = user, Password = password,
            ConnectionTimeout = 4, DefaultCommandTimeout = 75, SslMode = MySqlSslMode.Required
        }.ConnectionString;

    // 启动服务并在退出时停机。fresh 指示新库，三个 int 参数依次为数据库、游戏和管理端口，hold 控制常驻，ct 控制取消。
    // settings 是正式服的进程级配置，liveDigest 是启动时核对的程序清单摘要，预演均传 null。返回 Task，完成表示服务已退出。
    private static async Task Run(bool fresh, int dbPort, int gamePort, int adminPort, bool hold, CancellationToken ct,
        Dictionary<string, string>? settings, string? liveDigest)
    {
        bool live = settings != null;
        string schema = live ? "astraloath" : "astralstage";
        string data = Path.Combine(State, "Data"), init = Path.Combine(State, "Bootstrap.sql");
        string instance = Path.Combine(State, "Instance.txt"), access = Path.Combine(State, "Access.txt");
        string secrets = Path.Combine(State, "Secrets.json"), pfx = Path.Combine(State, "Local.pfx");
        string receipt = Path.Combine(State, "Receipt.json");
        var mysql = Path.Combine(Root, "MySql");
        string daemon = Path.Combine(mysql, "bin", "mysqld.exe");
        string[] flags = ["--no-defaults", $"--basedir={mysql}", $"--datadir={data}", $"--tmpdir={State}",
            $"--port={dbPort}", "--bind-address=127.0.0.1", "--mysqlx=OFF", "--skip-name-resolve",
            "--secure-file-priv=NULL", "--skip-log-bin", "--local-infile=OFF", "--innodb-buffer-pool-size=96M", "--console"];
        string[] users = ["migrator", "game", "panel"];
        var keys = fresh ? users.Append("root").ToDictionary(u => u, _ => Convert.ToHexString(RandomNumberGenerator.GetBytes(32)))
            : JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllBytes(secrets)) ?? throw new InvalidDataException();
        var connections = users.ToDictionary(u => u, u => InstanceConnection(schema, u, keys[u], dbPort));
        if (fresh)
        {
            step = "初始化独立 MySQL 数据目录";
            Console.WriteLine(step);
            File.WriteAllBytes(secrets, JsonSerializer.SerializeToUtf8Bytes(keys));
            File.WriteAllText(access, Convert.ToHexString(RandomNumberGenerator.GetBytes(24)));
            await Finish(Start(daemon, [.. flags, "--initialize-insecure"]), ct);
        }
        string password = File.ReadAllText(access).Trim();
        if (password.Length < 24) throw new InvalidDataException();
        using var connection = new MySqlConnection(connections["migrator"] + ";Pooling=false");
        Process? db = null, game = null, admin = null;
        bool owned = false, passed = false, stopped = false;
        string version = "", uuid = "";
        int migrations = 0, campaigns = 0, campaignsAdded = 0, banners = 0, players = 0, accounts = 0;
        bool? unknownLoginRejected = null;
        // 将当前结果写成可交接记录。无参数，返回 void，不记录连接串、认证值和响应正文。
        void Record()
        {
            File.WriteAllBytes(receipt, JsonSerializer.SerializeToUtf8Bytes(new
            {
                Utc = DateTimeOffset.UtcNow, Passed = passed, Stopped = stopped, Instance = uuid, Database = version,
                Migrations = migrations, Players = players, Accounts = accounts, UnknownLoginRejected = unknownLoginRejected,
                Banners = banners, Campaigns = campaigns, CampaignsAdded = campaignsAdded, AdminLogin = passed,
                ProgramDigest = liveDigest, MinimumVersion = MinimumPlayer, LoopbackOnly = !live, DatabasePort = dbPort, GamePort = gamePort, AdminPort = adminPort
            }, new JsonSerializerOptions { WriteIndented = true }));
        }
        try
        {
            Record();
            step = "启动并识别独立 MySQL 8.4";
            if (fresh)
            {
                File.WriteAllLines(init, [
                    $"ALTER USER 'root'@'localhost' IDENTIFIED BY '{keys["root"]}';",
                    $"CREATE DATABASE {schema} CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;",
                    .. users.Select(u => $"CREATE USER '{u}'@'127.0.0.1' IDENTIFIED BY '{keys[u]}';"),
                    $"GRANT ALL ON {schema}.* TO 'migrator'@'127.0.0.1';",
                    "GRANT SHUTDOWN ON *.* TO 'migrator'@'127.0.0.1';",
                    .. users.Skip(1).Select(u => $"GRANT SELECT,INSERT,UPDATE,DELETE ON {schema}.* TO '{u}'@'127.0.0.1';")
                ]);
                flags = [.. flags, $"--init-file={init}"];
            }
            db = Start(daemon, flags);
            using (var startup = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                startup.CancelAfter(TimeSpan.FromSeconds(90));
                while (true)
                {
                    if (db.HasExited) throw new IOException();
                    try { await connection.OpenAsync(startup.Token); break; }
                    catch (MySqlException) { await Task.Delay(350, startup.Token); }
                }
            }
            using (var cmd = new MySqlCommand("SELECT VERSION(),@@server_uuid,@@datadir,@@port", connection))
            await using (var result = await cmd.ExecuteReaderAsync(ct))
            {
                if (!await result.ReadAsync(ct)) throw new InvalidDataException();
                version = result.GetString(0);
                uuid = result.GetString(1);
                if (db.HasExited || !version.StartsWith("8.4.", StringComparison.Ordinal) || !Guid.TryParse(uuid, out _)
                    || !Path.TrimEndingDirectorySeparator(Path.GetFullPath(result.GetString(2))).Equals(data, StringComparison.OrdinalIgnoreCase)
                    || result.GetInt32(3) != dbPort || (!fresh && File.ReadAllText(instance) != uuid)) throw new InvalidDataException();
                owned = true;
                if (fresh) File.WriteAllText(instance, uuid);
                File.Delete(init);
            }
            step = "核对首次开服邮件配置和数据库实例";
            bool installCampaigns = PrepareCampaigns(live, hold, fresh, uuid);
            step = "读取本次发布的迁移和卡池清单";
            var expected = ReadPackageDefaults();
            for (int pass = 1; pass <= (live ? 1 : 2); pass++)
            {
                step = $"执行第 {pass} 次数据库迁移";
                Console.WriteLine(step);
                await Finish(Start(Dotnet, [Game, "migrate"], new() { ["ConnectionStrings__MySql"] = connections["migrator"] }), ct);
                using var versions = new MySqlCommand("SELECT version FROM foundation_migrations", connection);
                await using var rows = await versions.ExecuteReaderAsync(ct);
                var applied = new HashSet<string>(StringComparer.Ordinal);
                while (await rows.ReadAsync(ct)) applied.Add(rows.GetString(0));
                migrations = applied.Count;
                if (!expected.Migrations.IsSubsetOf(applied) || ((!live || fresh) && migrations != expected.Migrations.Count))
                    throw new InvalidDataException();
            }
            // 正式服对外监听前核对新库，避免把启动期间的正常注册计作随包玩家。
            step = "核对首次启动的玩家数据";
            using var playerCount = new MySqlCommand("SELECT COUNT(*) FROM arena_player", connection);
            players = Convert.ToInt32(await playerCount.ExecuteScalarAsync(ct));
            using var accountCount = new MySqlCommand("SELECT COUNT(*) FROM entry_account", connection);
            accounts = Convert.ToInt32(await accountCount.ExecuteScalarAsync(ct));
            if ((fresh || installCampaigns) && (players != 0 || accounts != 0)) throw new InvalidDataException();
            byte[] pin = [];
            if (settings == null)
            {
                step = "创建仅用于回环检查的短期证书";
                using var rsa = RSA.Create(2048);
                var request = new CertificateRequest("CN=127.0.0.1", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                var alt = new SubjectAlternativeNameBuilder();
                alt.AddIpAddress(IPAddress.Loopback);
                request.CertificateExtensions.Add(alt.Build());
                request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
                var now = DateTimeOffset.UtcNow;
                using var cert = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(1));
                pin = cert.GetCertHash(HashAlgorithmName.SHA256);
                string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                File.WriteAllBytes(pfx, cert.Export(X509ContentType.Pfx, secret));
                settings = new() { ["Server__CertificatePath"] = pfx, ["Server__CertificatePassword"] = secret };
            }
            step = "启动游戏和管理页";
            settings["ConnectionStrings__MySql"] = connections["game"];
            settings["Server__BindAddress"] = live ? "0.0.0.0" : "127.0.0.1";
            settings["Server__Port"] = gamePort.ToString();
            settings["Entry__MinimumAppVersion"] = MinimumPlayer;
            var panel = new Dictionary<string, string>
            {
                ["ASTRAL_ADMIN_PORT"] = adminPort.ToString(), ["ASTRAL_ADMIN_DB"] = connections["panel"],
                ["ASTRAL_ADMIN_PRIVATE"] = State, ["ASTRAL_ADMIN_DOTNET"] = Dotnet, ["ASTRAL_ADMIN_SERVER_DLL"] = Game
            };
            admin = Start(Dotnet, [Admin], panel);
            using var api = live ? LocalProbe(settings["Server__CertificateIp"], gamePort) : new HttpClient(new HttpClientHandler
            {
                UseProxy = false, AllowAutoRedirect = false,
                ServerCertificateCustomValidationCallback = (req, peer, _, errors) =>
                    req.RequestUri?.IsLoopback == true && peer != null &&
                    (errors & ~SslPolicyErrors.RemoteCertificateChainErrors) == 0 &&
                    CryptographicOperations.FixedTimeEquals(peer.GetCertHash(HashAlgorithmName.SHA256), pin)
            }) { BaseAddress = new Uri($"https://127.0.0.1:{gamePort}"), Timeout = TimeSpan.FromSeconds(25) };
            var origin = $"http://127.0.0.1:{adminPort}";
            using var web = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
                { BaseAddress = new Uri(origin), Timeout = TimeSpan.FromSeconds(35) };
            web.DefaultRequestHeaders.Add("Origin", origin);
            async Task WaitForService(HttpClient client, Process child, string path)
            {
                step = $"等待服务 {path}";
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
                deadline.CancelAfter(TimeSpan.FromSeconds(60));
                while (true)
                {
                    if (child.HasExited) throw new IOException();
                    try { await client.GetStringAsync(path, deadline.Token); break; }
                    catch (HttpRequestException) { await Task.Delay(300, deadline.Token); }
                }
            }
            await WaitForService(web, admin, "/");
            step = "核对管理页资源、匿名拒绝和登录";
            foreach (var path in new[] { "/", "/Panel.js", "/Panel.css", "/Banner.js", "/Banner.css", "/Gear.js" })
                if ((await web.GetStringAsync(path, ct)).Length < 64) throw new InvalidDataException();
            using var denied = await web.GetAsync("/api/overview", ct);
            if (denied.StatusCode != HttpStatusCode.Unauthorized) throw new InvalidDataException();
            using var login = await web.PostAsJsonAsync("/api/session", new { password }, ct);
            var session = await login.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct);
            if (!session.GetProperty("authenticated").GetBoolean())
                throw new UnauthorizedAccessException();
            step = "核对管理页、内置邮件活动和卡池";
            await web.GetFromJsonAsync<JsonElement>("/api/overview", ct);
            var mail = (await web.GetFromJsonAsync<JsonElement>("/api/mail/campaigns", ct)).GetProperty("items");
            var schedule = (await web.GetFromJsonAsync<JsonElement>("/api/banners", ct)).GetProperty("banners");
            campaigns = mail.GetArrayLength();
            banners = schedule.GetArrayLength();
            if (fresh)
            {
                // 081 每日任务与 095 新人欢迎礼包。已有库可由运营另行编辑和启停。
                var enabled = mail.EnumerateArray().Where(x => x.GetProperty("enabled").GetBoolean())
                    .Select(x => x.GetProperty("id").GetString()).ToHashSet(StringComparer.Ordinal);
                if (campaigns != DefaultCampaignIds.Length || !enabled.SetEquals(DefaultCampaignIds) || banners != expected.Banners.Count ||
                    !expected.Banners.SetEquals(schedule.EnumerateArray().Select(x => x.GetProperty("id").GetString()!)))
                    throw new InvalidDataException();
            }
            if (installCampaigns)
            {
                campaignsAdded = await InstallCampaigns(web, mail, session.GetProperty("csrf").GetString()!, ct);
                campaigns += campaignsAdded;
            }
            // 确认全部活动无误后才启动游戏端口，导入期间不会有新账号进入。
            step = "启动游戏服务";
            game = Start(Dotnet, [Game], settings);
            await WaitForService(api, game, "/health/live");
            step = "核对游戏健康、版本和开发入口";
            using var gm = await api.GetAsync("/api/development/gm", ct);
            var entry = await api.GetFromJsonAsync<JsonElement>("/api/entry/version", ct);
            if (gm.StatusCode != HttpStatusCode.NotFound || entry.GetProperty("minimumAppVersion").GetString() != MinimumPlayer ||
                await api.GetStringAsync("/health/live", ct) != "Healthy" || await api.GetStringAsync("/health/ready", ct) != "Healthy")
                throw new InvalidDataException();
            if (!live && accounts == 0)
            {
                step = "核对空库未注册账号拒绝登录";
                using var probe = await api.PostAsJsonAsync("/api/entry/login",
                    new { account = "probe_" + Guid.NewGuid().ToString("N")[..12], password = Guid.NewGuid().ToString("N") }, ct);
                unknownLoginRejected = probe.StatusCode == HttpStatusCode.Unauthorized &&
                    (await probe.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString() == "invalid_credentials";
                if (unknownLoginRejected != true) throw new InvalidDataException();
            }
            step = live ? "监控游戏服与独立数据库" : "监控预演进程";
            passed = true;
            Record();
            if (live)
            {
                Console.WriteLine($"正式服务本机检查通过。游戏 {api.BaseAddress}，管理页 {origin} 仅本机可用。");
                Console.WriteLine($"后台密码文件 {access}。请勿分享该目录。");
                Console.WriteLine("请保留本窗口。可断开远程桌面，请勿注销。确认无人对局后输入 STOP 并回车停服。");
                try { Process.Start(new ProcessStartInfo(origin) { UseShellExecute = true })?.Dispose(); }
                catch (Exception) { Console.WriteLine($"请在本机浏览器打开 {origin}。"); }
                // 后台进程异常只重启后台，避免打断正在进行的战斗。
                var retryAt = DateTime.MinValue;
                string command = "";
                while (!db.HasExited && !game.HasExited)
                {
                    if (admin.HasExited && DateTime.UtcNow >= retryAt)
                    {
                        retryAt = DateTime.UtcNow.AddSeconds(30);
                        Console.WriteLine("管理页异常退出，尝试单独恢复。游戏继续运行。");
                        try
                        {
                            var replacement = Start(Dotnet, [Admin], panel);
                            admin.Dispose();
                            admin = replacement;
                        }
                        catch (Exception) { Console.WriteLine("后台启动失败，30 秒后重试。"); }
                    }
                    if (!Console.IsInputRedirected && Console.KeyAvailable)
                    {
                        var input = Console.ReadKey(true);
                        if (input.Key == ConsoleKey.Enter)
                        {
                            Console.WriteLine();
                            if (command == "STOP") break;
                            command = "";
                        }
                        else if (input.Key == ConsoleKey.Backspace && command.Length > 0)
                        {
                            command = command[..^1];
                            Console.Write("\b \b");
                        }
                        else if (!char.IsControl(input.KeyChar) && command.Length < 12)
                        {
                            command += input.KeyChar;
                            Console.Write(input.KeyChar);
                        }
                        continue;
                    }
                    await Task.Delay(350);
                }
                if (db.HasExited || game.HasExited) throw new IOException();
            }
            else if (hold)
            {
                Console.WriteLine("按回车键结束预演，请勿直接关闭窗口。");
                while (!ct.IsCancellationRequested && !game.HasExited && !admin.HasExited && !db.HasExited)
                {
                    if (Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Enter) break;
                    await Task.Delay(400);
                }
                if (game.HasExited || admin.HasExited || db.HasExited) throw new IOException();
            }
        }
        catch { passed = false; throw; }
        finally
        {
            try { Stop(admin); }
            finally
            {
                try { Stop(game); }
                finally
                {
                    try
                    {
                        if (owned && db is { HasExited: false })
                        {
                            // 正式服可能已运行数天，旧迁移连接会因空闲超时被断开，停机时重新连接本实例。
                            using var stopConnection = new MySqlConnection(connections["migrator"] + ";Pooling=false");
                            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                            await stopConnection.OpenAsync(deadline.Token);
                            using var check = new MySqlCommand("SELECT @@server_uuid", stopConnection);
                            if ((string?)await check.ExecuteScalarAsync(deadline.Token) != uuid || db.HasExited) throw new IOException();
                            using var shutdown = new MySqlCommand("SHUTDOWN", stopConnection) { CommandTimeout = 8 };
                            await shutdown.ExecuteNonQueryAsync(deadline.Token);
                            if (!db.WaitForExit(30000) || db.ExitCode != 0) throw new IOException();
                        }
                        stopped = true;
                    }
                    finally
                    {
                        Stop(db);
                        File.Delete(init);
                        if (!live) File.Delete(pfx);
                        Record();
                    }
                }
            }
        }
    }
}
