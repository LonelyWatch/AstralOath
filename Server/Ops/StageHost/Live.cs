using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Server.Foundation;

namespace AstralOath.Ops;

internal static partial class Program
{
    private sealed record CertificateAccount(string Address, string Password, DateTimeOffset AcceptedUtc);
    private sealed record RegistrationSmtp(string From, string Password);

    // address 是包内指定的公网 IP，fresh 表示尚无数据库，ct 传递取消。返回 Task<Dictionary<string,string>>，只供游戏子进程使用的正式环境变量。
    private static async Task<Dictionary<string, string>> PrepareLive(IPAddress address, bool fresh, CancellationToken ct)
    {
        var accountFile = Path.Combine(State, "Certificate.json");
        var acme = Path.Combine(State, "Acme");
        string ip = address.ToString();
        step = "核对首次签发授权和公网 IP";
        CertificateAccount account;
        if (File.Exists(accountFile))
        {
            account = JsonSerializer.Deserialize<CertificateAccount>(File.ReadAllBytes(accountFile)) ?? throw new InvalidDataException();
            if (account.Address != ip || account.AcceptedUtc == default || account.Password.Length != 64)
                throw new InvalidDataException();
        }
        else
        {
            if (!fresh || Directory.Exists(acme) || Console.IsInputRedirected) throw new InvalidOperationException();
            Console.WriteLine($"首次启动将向 Let's Encrypt 申请 {ip} 的公开证书，并自动续期。");
            Console.WriteLine("请先阅读订户协议 https://letsencrypt.org/repository/");
            Console.Write("如有权代表运营方同意协议并启动正式服，请输入 Y 后回车。其他输入退出。");
            if (!string.Equals(Console.ReadLine()?.Trim(), "Y", StringComparison.OrdinalIgnoreCase))
                throw new OperationCanceledException("未确认订户协议。");
            account = new(ip, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), DateTimeOffset.UtcNow);
            using var output = File.Open(accountFile, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            JsonSerializer.Serialize(output, account);
            output.Flush(true);
        }

        var pfx = Path.Combine(acme, "Live.pfx");
        var env = new Dictionary<string, string>
        {
            ["Server__CertificateIp"] = ip, ["Server__AcmeDirectory"] = acme,
            ["Server__CertificatePath"] = pfx, ["Server__CertificatePassword"] = account.Password,
            ["Server__AcceptAcmeTerms"] = "true"
        };
        step = "检查正式证书";
        var valid = false;
        if (File.Exists(pfx))
        {
            try
            {
                using var previous = new CertificateFile(CertificateFile.Read(pfx), account.Password, address);
                valid = true;
                Console.WriteLine($"复用已验证的证书，有效期至 {previous.Expires:u}。游戏服将在后台检查续期。");
            }
            catch (CryptographicException) { Console.WriteLine("当前证书无法使用，尝试重新签发。"); }
        }
        if (!valid)
        {
            step = "检查 80 端口是否被其他程序占用";
            using (var challenge = new TcpListener(IPAddress.Any, 80) { ExclusiveAddressUse = true }) challenge.Start();
            step = "申请 IP 证书，请检查公网 80 转发、出站 HTTPS、系统时间和信任链";
            Console.WriteLine("正在申请 IP 证书，最长等待 17 分钟。请保留窗口。失败后可重新双击 Start.cmd。");
            await Finish(Start(Dotnet, [Game, "renew-ip"], env), ct, 17);
            using var issued = new CertificateFile(CertificateFile.Read(pfx), account.Password, address);
            Console.WriteLine($"证书已验证，有效期至 {issued.Expires:u}。");
        }
        var deliveryKey = Path.Combine(Root, "DeliveryKey.json");
        if (File.Exists(deliveryKey))
        {
            await WaitForDelivery(deliveryKey, ct);
        }
        step = "检查目标机私有目录内的注册邮箱与双端资源";
        var smtpFile = Path.Combine(State, "Smtp.json");
        if (File.Exists(smtpFile))
        {
            var smtp = JsonSerializer.Deserialize<RegistrationSmtp>(File.ReadAllBytes(smtpFile)) ?? throw new InvalidDataException();
            if (!System.Net.Mail.MailAddress.TryCreate(smtp.From, out var from) || from.Address != smtp.From ||
                string.IsNullOrWhiteSpace(smtp.Password)) throw new InvalidDataException();
            env["Entry__Smtp__Host"] = "smtp.qq.com";
            env["Entry__Smtp__Port"] = "587";
            env["Entry__Smtp__UseStartTls"] = "true";
            env["Entry__Smtp__Username"] = env["Entry__Smtp__From"] = smtp.From;
            env["Entry__Smtp__Password"] = smtp.Password;
        }
        else if (File.Exists(deliveryKey)) throw new FileNotFoundException();
        else Console.WriteLine($"未配置 {smtpFile}，新邮箱注册验证码暂不可用。");
        string content = Directory.CreateDirectory(Path.Combine(State, "Content")).FullName;
        if (Directory.EnumerateFileSystemEntries(content).Any())
        {
            string? id = null;
            foreach (var platform in new[] { "Windows", "AndroidEtc2" })
            {
                using var data = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(content, platform, "ReplayIdentity.json")));
                string? value = data.RootElement.GetProperty("archiveId").GetString();
                if (value?.Length != 32 || !value.All(char.IsAsciiHexDigitLower) || (id != null && id != value))
                    throw new InvalidDataException();
                id = value;
            }
            env["Content__Root"] = content;
            if (File.Exists(deliveryKey))
            {
                env["Content__OnlineRoot"] = State;
                env["Content__DeliveryKey"] = deliveryKey;
            }
            env["BattleReplay__PresentationArchiveId"] = id!;
        }
        else if (File.Exists(deliveryKey)) throw new InvalidDataException();
        else Console.WriteLine($"未放入双端资源 {content}，下载和依赖资源归档的战斗暂不可用。");
        return env;
    }

    // ip 为证书公网 IP，port 为游戏 HTTPS 端口。返回 HttpClient，TCP 走本机避免公网回流，TLS 按公网 IP 正常验证证书。
    private static HttpClient LocalProbe(string ip, int port)
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ConnectCallback = async (_, ct) =>
            {
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await socket.ConnectAsync(IPAddress.Loopback, port, ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            }
        };
        return new HttpClient(handler) { BaseAddress = new Uri($"https://{ip}:{port}"), Timeout = TimeSpan.FromSeconds(25) };
    }
}
