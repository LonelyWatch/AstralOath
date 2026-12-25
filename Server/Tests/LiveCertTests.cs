using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using AstralOath.Server.Foundation;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

public sealed class LiveCertTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("AstralTls").FullName;
    private readonly string password = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static readonly IPAddress Ip = IPAddress.Parse("192.0.2.123");

    // 生成测试证书。ip 是写入 SAN 的地址，hours 是距离到期的小时数，issuer 是测试根，server 表示服务器用途。返回带私钥的 X509Certificate2。
    private static X509Certificate2 Issue(IPAddress ip, int hours, X509Certificate2? issuer = null, bool server = true)
    {
        using var key = RSA.Create(2048);
        var req = new CertificateRequest(issuer == null ? "CN=OfflineRoot" : "CN=OfflineLeaf", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var alt = new SubjectAlternativeNameBuilder();
        alt.AddIpAddress(ip);
        req.CertificateExtensions.Add(alt.Build());
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(issuer == null, false, 0, true));
        if (issuer != null)
            req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
                new OidCollection { new(server ? "1.3.6.1.5.5.7.3.1" : "1.3.6.1.5.5.7.3.2") }, true));
        var now = DateTimeOffset.UtcNow;
        if (issuer == null) return req.CreateSelfSigned(now.AddHours(-4), now.AddHours(hours));
        using var leaf = req.Create(issuer, now.AddHours(-2), now.AddHours(hours), RandomNumberGenerator.GetBytes(16));
        return leaf.CopyWithPrivateKey(key);
    }

    // 无参数。返回 void，验证错误地址、错误用途、不可信根、过期、无私钥和残缺文件均不能覆盖当前证书。
    [Fact]
    public void RejectInvalidAndRecover()
    {
        using var root = Issue(Ip, 360);
        using var first = Issue(Ip, 70, root);
        using var next = Issue(Ip, 160, root);
        using var wrong = Issue(IPAddress.Loopback, 160, root);
        using var expired = Issue(Ip, -1, root);
        using var client = Issue(Ip, 160, root, false);
        using var stranger = Issue(Ip, 360);
        using var untrusted = Issue(Ip, 160, stranger);
        var path = Path.Combine(folder, "Live.pfx");
        var baseline = first.Export(X509ContentType.Pfx, password);
        File.WriteAllBytes(path, baseline);
        Assert.ThrowsAny<CryptographicException>(() => new LiveCertificate(path, password, Ip, NullLogger<LiveCertificate>.Instance));
        using var live = new LiveCertificate(path, password, Ip, NullLogger<LiveCertificate>.Instance, root);
        foreach (var bad in new[] { wrong, client, expired, untrusted })
            Assert.ThrowsAny<CryptographicException>(() => CertificateFile.Publish(path, bad.Export(X509ContentType.Pfx, password), password, Ip, root));
        using var noKey = X509CertificateLoader.LoadCertificate(next.RawData);
        Assert.ThrowsAny<CryptographicException>(() => CertificateFile.Publish(path, noKey.Export(X509ContentType.Pfx, password), password, Ip, root));
        Assert.Equal(baseline, File.ReadAllBytes(path));
        Assert.False(live.Reload());
        File.WriteAllBytes(path, [1, 2, 3]);
        Assert.False(live.Reload());
        File.Delete(path);
        Assert.False(live.Reload());
        Assert.Equal(first.Thumbprint, live.Thumbprint);
        var valid = next.Export(X509ContentType.Pfx, password);
        Assert.True(CertificateFile.Publish(path, valid, password, Ip, root));
        Assert.True(live.Reload());
        Assert.Equal(next.Thumbprint, live.Thumbprint);
        Assert.False(CertificateFile.Publish(path, valid, password, Ip, root));
        Assert.False(CertificateFile.Publish(path, baseline, password, Ip, root));
        Assert.Equal(valid, File.ReadAllBytes(path));
        Assert.False(live.Reload());
    }

    // 无参数。返回 void，验证工具参数、子进程口令传递、独立验证端口与重试间隔，不向实际 CA 发请求。
    [Fact]
    public void SeparateRenewalFromGame()
    {
        var info = IpRenewal.Command(folder, Ip, password);
        Assert.DoesNotContain(password, string.Join(" ", info.ArgumentList));
        Assert.Equal(password, info.Environment["LEGO_PFX_PASSWORD"]);
        Assert.Equal("run", info.ArgumentList[0]);
        Assert.Contains("--accept-tos", info.ArgumentList);
        Assert.Contains("shortlived", info.ArgumentList);
        Assert.Contains(Ip.ToString(), info.ArgumentList);
        Assert.Contains(":80", info.ArgumentList);
        Assert.DoesNotContain("--renew-force", info.ArgumentList);
        Assert.DoesNotContain("7728", string.Join(" ", info.ArgumentList));
        Assert.DoesNotContain("ConnectionStrings__MySql", info.Environment.Keys);
        Assert.DoesNotContain("PATH", info.Environment.Keys);
        Assert.Contains("https://acme-v02.api.letsencrypt.org/directory", info.ArgumentList);
        Assert.True(IpRenewal.Retry < IpRenewal.Interval);
        Assert.True(IpRenewal.Interval <= TimeSpan.FromHours(12));
    }

    // 无参数。返回 void，确保未确认条款、错误地址、目录重叠和非独立证书路径不会触发任何签发。
    [Fact]
    public void IssuerRequiresExplicitOptInAndIsolatedFiles()
    {
        var dir = Path.Combine(folder, "Private");
        var live = Path.Combine(dir, "Live.pfx");
        var host = Path.Combine(folder, "Game");
        var logger = NullLogger<IpRenewal>.Instance;
        Assert.Throws<InvalidOperationException>(() => new IpRenewal(dir, live, password, Ip, false, host, null, logger));
        Assert.Throws<InvalidOperationException>(() => new IpRenewal(dir, live, password, IPAddress.Loopback, true, host, null, logger));
        Assert.Throws<InvalidOperationException>(() => new IpRenewal(dir, live, password, Ip, true, host, folder, logger));
        Assert.Throws<InvalidOperationException>(() => new IpRenewal(dir, live, password, Ip, true, dir, null, logger));
        Assert.Throws<InvalidOperationException>(() => new IpRenewal(dir, Path.Combine(dir, "GameIp.pfx"), password, Ip, true, host, null, logger));
        Assert.False(Directory.Exists(dir));
    }

    // path 是测试正式文件，password 是临时口令，root 只让测试宿主信任本用例的临时签发者。构造真实监听器的测试工厂。
    private sealed class GameHost(string path, string password, X509Certificate2 root) : WebApplicationFactory<Program>
    {
        // builder 是正式游戏宿主构建器。返回 IHost，以真实 HTTPS 监听入口运行，仅替换证书的受信根。
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureHostConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["environment"] = "Production", ["Server:BindAddress"] = "127.0.0.1", ["Server:Port"] = "0",
                ["Server:CertificateIp"] = Ip.ToString(), ["Server:CertificatePath"] = path,
                ["Server:CertificatePassword"] = password, ["ConnectionStrings:MySql"] = null
            }));
            builder.ConfigureServices(services => services.AddSingleton(_ =>
                new LiveCertificate(path, password, Ip, NullLogger<LiveCertificate>.Instance, root)));
            return base.CreateHost(builder);
        }
    }

    // 无参数。返回 Task，用正式入口确认新握手读到轮换的证书，并验证错误候选不会令健康检查掉线。
    [Fact]
    public async Task ProductionListenerKeepsServingWhenIssuerFails()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var root = Issue(Ip, 360);
        using var first = Issue(Ip, 56, root);
        using var next = Issue(Ip, 155, root);
        var path = Path.Combine(folder, "Live.pfx");
        File.WriteAllBytes(path, first.Export(X509ContentType.Pfx, password));
        await using var app = new GameHost(path, password, root);
        app.UseKestrel();
        var live = app.Services.GetRequiredService<LiveCertificate>();
        Assert.Contains(live, app.Services.GetServices<IHostedService>());
        var url = new Uri(app.ClientOptions.BaseAddress, "/health/live");
        // expected 为预期叶证书。返回 Task，独立连接验证指纹和生产路由的响应。
        async Task Probe(X509Certificate2 expected)
        {
            using var http = new HttpClient(new SocketsHttpHandler
            {
                UseProxy = false,
                SslOptions = new()
                {
                    AllowTlsResume = false,
                    RemoteCertificateValidationCallback = (_, cert, _, _) => expected.Equals(cert)
                }
            });
            using var result = await http.GetAsync(url, deadline.Token);
            Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        }
        await Probe(first);
        if (OperatingSystem.IsWindows())
        {
            var dir = Path.Combine(folder, "Issuer");
            // 用现有普通文件阻止创建工作目录，保证不会启动外部命令。
            File.WriteAllText(dir, "occupied");
            using var issuer = new IpRenewal(dir, Path.Combine(dir, "Live.pfx"), password, Ip, true,
                Path.Combine(folder, "Game"), null, NullLogger<IpRenewal>.Instance);
            Assert.False(await issuer.RenewAsync(deadline.Token));
        }
        File.WriteAllBytes(path, [1, 2, 3]);
        Assert.False(live.Reload());
        await Probe(first);
        Assert.True(CertificateFile.Publish(path, next.Export(X509ContentType.Pfx, password), password, Ip, root));
        live.Reload();
        await Probe(next);
    }

    // 无参数，返回 void，仅删除本测试创建的文件及空的专用目录。
    public void Dispose()
    {
        foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
        Directory.Delete(folder);
    }
}
