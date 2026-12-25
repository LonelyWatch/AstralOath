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
    // 执行预演和停机。bool fresh 指示新库，三个 int 参数依次是数据库、游戏和管理端口，bool hold 控制常驻，ct 控制取消。Task 完成表示验收并退出。
    private static async Task Run(bool fresh, int dbPort, int gamePort, int adminPort, bool hold, CancellationToken ct)
    {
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
        var connections = users.ToDictionary(u => u, u => new MySqlConnectionStringBuilder
        {
            Server = "127.0.0.1", Port = (uint)dbPort, Database = "astralstage", UserID = u, Password = keys[u],
            ConnectionTimeout = 4, DefaultCommandTimeout = 75, SslMode = MySqlSslMode.Required
        }.ConnectionString);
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
        int migrations = 0, campaigns = 0, banners = 0, players = 0;
        // 将当前结果写成可交接记录。无参数，返回 void，不记录连接串、认证值和响应正文。
        void Record()
        {
            File.WriteAllBytes(receipt, JsonSerializer.SerializeToUtf8Bytes(new
            {
                Utc = DateTimeOffset.UtcNow, Passed = passed, Stopped = stopped, Instance = uuid, Database = version,
                Migrations = migrations, Players = players, Banners = banners, Campaigns = campaigns, AdminLogin = passed,
                MinimumVersion = "0.4.0", LoopbackOnly = true, DatabasePort = dbPort, GamePort = gamePort, AdminPort = adminPort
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
                    "CREATE DATABASE astralstage CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;",
                    .. users.Select(u => $"CREATE USER '{u}'@'127.0.0.1' IDENTIFIED BY '{keys[u]}';"),
                    "GRANT ALL ON astralstage.* TO 'migrator'@'127.0.0.1';",
                    "GRANT SHUTDOWN ON *.* TO 'migrator'@'127.0.0.1';",
                    .. users.Skip(1).Select(u => $"GRANT SELECT,INSERT,UPDATE,DELETE ON astralstage.* TO '{u}'@'127.0.0.1';")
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
            for (int pass = 1; pass <= 2; pass++)
            {
                step = $"执行第 {pass} 次数据库迁移";
                Console.WriteLine(step);
                await Finish(Start(Dotnet, [Game, "migrate"], new() { ["ConnectionStrings__MySql"] = connections["migrator"] }), ct);
                using var count = new MySqlCommand("SELECT COUNT(*) FROM foundation_migrations", connection);
                migrations = Convert.ToInt32(await count.ExecuteScalarAsync(ct));
                if (migrations != 90) throw new InvalidDataException();
            }
            step = "创建仅用于回环检查的短期证书";
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=127.0.0.1", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var alt = new SubjectAlternativeNameBuilder();
            alt.AddIpAddress(IPAddress.Loopback);
            request.CertificateExtensions.Add(alt.Build());
            request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection { new("1.3.6.1.5.5.7.3.1") }, false));
            var now = DateTimeOffset.UtcNow;
            using var cert = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(1));
            var pin = cert.GetCertHash(HashAlgorithmName.SHA256);
            string secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            File.WriteAllBytes(pfx, cert.Export(X509ContentType.Pfx, secret));
            step = "启动游戏和管理页";
            game = Start(Dotnet, [Game], new()
            {
                ["ConnectionStrings__MySql"] = connections["game"], ["Server__BindAddress"] = "127.0.0.1",
                ["Server__Port"] = gamePort.ToString(), ["Server__CertificatePath"] = pfx,
                ["Server__CertificatePassword"] = secret, ["Entry__MinimumAppVersion"] = "0.4.0"
            });
            admin = Start(Dotnet, [Admin], new()
            {
                ["ASTRAL_ADMIN_PORT"] = adminPort.ToString(), ["ASTRAL_ADMIN_DB"] = connections["panel"],
                ["ASTRAL_ADMIN_PRIVATE"] = State, ["ASTRAL_ADMIN_DOTNET"] = Dotnet, ["ASTRAL_ADMIN_SERVER_DLL"] = Game
            });
            using var api = new HttpClient(new HttpClientHandler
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
            foreach (var (client, child, path) in new[] { (api, game, "/health/live"), (web, admin, "/") })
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
            step = "核对游戏健康、版本和开发入口";
            using var gm = await api.GetAsync("/api/development/gm", ct);
            var entry = await api.GetFromJsonAsync<JsonElement>("/api/entry/version", ct);
            if (gm.StatusCode != HttpStatusCode.NotFound || entry.GetProperty("minimumAppVersion").GetString() != "0.4.0" ||
                await api.GetStringAsync("/health/live", ct) != "Healthy" || await api.GetStringAsync("/health/ready", ct) != "Healthy")
                throw new InvalidDataException();
            step = "核对管理页资源、匿名拒绝和登录";
            foreach (var path in new[] { "/", "/Panel.js", "/Panel.css", "/Banner.js", "/Banner.css" })
                if ((await web.GetStringAsync(path, ct)).Length < 64) throw new InvalidDataException();
            using var denied = await web.GetAsync("/api/overview", ct);
            if (denied.StatusCode != HttpStatusCode.Unauthorized) throw new InvalidDataException();
            using var login = await web.PostAsJsonAsync("/api/session", new { password }, ct);
            if (!(await login.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("authenticated").GetBoolean())
                throw new UnauthorizedAccessException();
            step = "核对管理数据与初始玩家";
            await web.GetFromJsonAsync<JsonElement>("/api/overview", ct);
            campaigns = (await web.GetFromJsonAsync<JsonElement>("/api/mail/campaigns", ct)).GetProperty("items").GetArrayLength();
            banners = (await web.GetFromJsonAsync<JsonElement>("/api/banners", ct)).GetProperty("banners").GetArrayLength();
            using var playerCount = new MySqlCommand("SELECT COUNT(*) FROM arena_player", connection);
            players = Convert.ToInt32(await playerCount.ExecuteScalarAsync(ct));
            if (fresh && (campaigns != 1 || banners != 6 || players != 0)) throw new InvalidDataException();
            step = "监控预演进程";
            passed = true;
            Record();
            Console.WriteLine($"预演通过。管理页 {origin} ，密码见 StageState\\Access.txt，仅本机可用。");
            if (hold)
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
                            using var shutdown = new MySqlCommand("SHUTDOWN", connection) { CommandTimeout = 8 };
                            await shutdown.ExecuteNonQueryAsync(CancellationToken.None);
                            if (!db.WaitForExit(30000) || db.ExitCode != 0) throw new IOException();
                        }
                        stopped = true;
                    }
                    finally
                    {
                        Stop(db);
                        File.Delete(init);
                        File.Delete(pfx);
                        Record();
                    }
                }
            }
        }
    }
}
