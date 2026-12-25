using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Connections.Features;
using Microsoft.AspNetCore.Server.Kestrel.Https;

namespace AstralOath.Server.Foundation;

internal sealed class LiveCertificate : BackgroundService
{
    private readonly string path;
    private readonly string? password;
    private readonly IPAddress? expectedIp;
    private readonly X509Certificate2? testRoot;
    private readonly ILogger<LiveCertificate> logger;
    private readonly object writer = new(), gate = new();
    private CertificateFile current;
    private bool disposed;
    private DateTime retryLog, expiryLog;
    internal string Thumbprint { get { lock (gate) return current.Leaf.Thumbprint; } }

    // path 是正式 PFX，password 是口令，expectedIp 是预期 SAN，logger 记录换证状态，testRoot 仅供离线测试。构造首个可用于握手的版本。
    internal LiveCertificate(string path, string? password, IPAddress? expectedIp, ILogger<LiveCertificate> logger,
        X509Certificate2? testRoot = null)
    {
        this.path = path;
        this.password = password;
        this.expectedIp = expectedIp;
        this.logger = logger;
        this.testRoot = testRoot;
        current = new CertificateFile(CertificateFile.Read(path), password, expectedIp, testRoot);
    }

    // options 是固定 Kestrel 监听器的 HTTPS 设置。返回 void，每个连接只在握手时获取一次已验证的完整证书链。
    internal void Configure(HttpsConnectionAdapterOptions options)
    {
        options.ServerCertificateSelector = (_, _) => current.Leaf;
        options.OnAuthenticate = (connection, ssl) =>
        {
            var complete = connection.Features.Get<IConnectionCompleteFeature>()
                ?? throw new InvalidOperationException("缺少连接生命周期通知。");
            CertificateFile version;
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                version = current;
                version.Retain();
            }
            complete.OnCompleted(static state =>
            {
                ((CertificateFile)state).Dispose();
                return Task.CompletedTask;
            }, version);
            // Kestrel 先装配默认选择器。改用已构建的上下文，避免每次握手再去解析证书链。
            ssl.ServerCertificateSelectionCallback = null;
            ssl.ServerCertificate = null;
            ssl.ServerCertificateContext = version.Context;
        };
    }

    // 无参数。返回 bool，只有新版本已生效时为真。磁盘读取和证书验证均不持有握手锁。
    internal bool Reload()
    {
        lock (writer)
        {
            if (disposed) return false;
            var now = DateTime.UtcNow;
            try
            {
                var bytes = CertificateFile.Read(path);
                if (current.Digest == Convert.ToHexString(SHA256.HashData(bytes))) return false;
                var next = new CertificateFile(bytes, password, expectedIp, testRoot);
                var previous = current;
                if (next.Expires < previous.Expires || (expectedIp != null && next.Expires == previous.Expires))
                {
                    next.Dispose();
                    throw new CryptographicException("拒绝回退证书有效期。");
                }
                lock (gate) current = next;
                previous.Dispose();
                retryLog = expiryLog = default;
                logger.LogInformation("HTTPS 证书已热加载，有效期至 {Expiry:u}。", next.Expires);
                return true;
            }
            catch (Exception error)
            {
                if (now >= retryLog)
                {
                    retryLog = now.AddMinutes(30);
                    logger.LogWarning("无法热加载 HTTPS 证书，保留上一版并稍后重试。错误类型 {Type}", error.GetType().Name);
                }
                return false;
            }
            finally
            {
                if (current.Expires <= now.AddHours(24) && now >= expiryLog)
                {
                    expiryLog = now.AddHours(1);
                    logger.LogError("HTTPS 证书将在 24 小时内过期或已过期，请检查续期。有效期至 {Expiry:u}", current.Expires);
                }
            }
        }
    }

    // stoppingToken 表示宿主停止。返回 Task，定期读取短文件快照，支持同名替换和漏掉文件事件后的恢复。
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(5));
        while (await timer.WaitForNextTickAsync(stoppingToken)) Reload();
    }

    // 无参数。返回 void，停止轮询并释放宿主引用，连接引用由各自的完成通知释放。
    public override void Dispose()
    {
        lock (writer)
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true;
            }
            base.Dispose();
            current.Dispose();
        }
    }
}
