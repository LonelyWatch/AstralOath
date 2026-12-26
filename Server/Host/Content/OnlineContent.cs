using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Shared.Updates;
using static AstralOath.Server.Content.ContentDelivery;

namespace AstralOath.Server.Content;

// 只读监听本机发布指针。后台线程先构造完整候选，再一次发布两个平台的只读索引。
internal sealed class OnlineContent(IConfiguration config, ILogger<OnlineContent> log) : BackgroundService
{
    private const string Cookie = "AstralContent";
    private sealed record History(OnlineRelease Release, DateTimeOffset Until);
    private sealed record Snapshot(OnlineRelease Current, OnlineRelease? Previous, Dictionary<string, History> Retained);
    private volatile Snapshot snapshot = null!;
    private readonly object metadataGate = new();
    private long lastMetadata;
    private string? state;
    private RSAParameters publicKey;
    private bool pendingReceipt;

    internal void Initialize(string root)
    {
        string configured = config["Content:OnlineRoot"]!;
        if (!Path.IsPathFullyQualified(configured)) throw new InvalidDataException("Content:OnlineRoot must be absolute.");
        state = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (state == Path.GetPathRoot(state) || !string.Equals(root, Path.Combine(state, "Content"), comparison))
            throw new InvalidDataException("Online publication requires a dedicated state directory with a Content child.");

        try
        {
            publicKey = OnlineRelease.PublicKey(config["Content:DeliveryKey"]);
            var initial = OnlineRelease.Load(state, 0, publicKey, null, CancellationToken.None);
            string? rules = config["BattleReplay:PresentationArchiveId"];
            if (!string.IsNullOrWhiteSpace(rules) && initial.Contract.Archive != rules)
                throw new InvalidDataException("Game and release rules differ.");
            int applied = Pointer("Applied.txt");
            var confirmed = applied <= initial.Version ? initial :
                OnlineRelease.Load(state, applied, publicKey, initial.Contract, CancellationToken.None);
            snapshot = new(confirmed, null, new(StringComparer.Ordinal));
            try
            {
                int selected = Pointer("Active.txt");
                if (selected > confirmed.Version)
                    Activate(OnlineRelease.Load(state, selected, publicKey, initial.Contract, CancellationToken.None));
            }
            catch (Exception error) when (applied > 0 && ReleaseError(error))
            {
                log.LogWarning("忽略无效资源指针，恢复已验证的版本 {Version}。", confirmed.Version);
            }
            Acknowledge();
        }
        catch (Exception error) when (ReleaseError(error))
        {
            throw new InvalidDataException("Invalid online content release.", error);
        }
    }

    // 旧客户端使用同一 HttpClient 并发请求清单和签名，后续 GET 与 Range 都使用无版本号的相对地址。
    // 仅清单刷新该平台的会话标志，避免客户端重查时固定在老版本。请求内容不会参与物理路径拼接。
    internal PublishedFile? Lookup(HttpContext context)
    {
        string path = context.Request.Path.Value ?? "";
        if (path is "/Windows/manifest.json" or "/AndroidEtc2/manifest.json" or "/Windows/manifest.sig" or "/AndroidEtc2/manifest.sig")
        {
            OnlineRelease release;
            lock (metadataGate)
            {
                lastMetadata = Stopwatch.GetTimestamp();
                release = snapshot.Current;
            }
            if (HttpMethods.IsGet(context.Request.Method) && path.EndsWith(".json", StringComparison.Ordinal))
                context.Response.Cookies.Append(Cookie, release.Version.ToString(CultureInfo.InvariantCulture), new CookieOptions
                {
                    Path = path[..(path.LastIndexOf('/') + 1)], HttpOnly = true, Secure = context.Request.IsHttps
                });
            return release.Files[path];
        }

        var available = snapshot;
        string? version = context.Request.Cookies[Cookie];
        if (version != null)
        {
            if (available.Retained.TryGetValue(version, out var old))
                return old.Release.Files.GetValueOrDefault(path);
            return available.Current.Files.GetValueOrDefault(path);
        }
        return available.Current.Files.GetValueOrDefault(path) ?? available.Previous?.Files.GetValueOrDefault(path);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (state == null) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        int failed = 0;
        long lastFailure = 0;
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            int selected = 0;
            try
            {
                if (pendingReceipt) Acknowledge();
                selected = Pointer("Active.txt");
                if (selected <= snapshot.Current.Version) continue;
                if (selected == failed && Stopwatch.GetElapsedTime(lastFailure) < TimeSpan.FromSeconds(30)) continue;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                deadline.CancelAfter(TimeSpan.FromMinutes(2));
                var next = OnlineRelease.Load(state, selected, publicKey, snapshot.Current.Contract, deadline.Token);
                // 尽量错开同次检查中的两个独立 GET，遇到持续访问最多等两秒，不阻塞任何下载。
                long start = Stopwatch.GetTimestamp();
                while (true)
                {
                    stoppingToken.ThrowIfCancellationRequested();
                    if (Pointer("Active.txt") != selected) break;
                    lock (metadataGate)
                    {
                        if (Stopwatch.GetElapsedTime(lastMetadata) >= TimeSpan.FromMilliseconds(250) ||
                            Stopwatch.GetElapsedTime(start) >= TimeSpan.FromSeconds(2))
                        {
                            Activate(next);
                            break;
                        }
                    }
                    await Task.Delay(100, stoppingToken);
                }
                if (pendingReceipt) Acknowledge();
                failed = 0;
            }
            catch (Exception error) when (ReleaseError(error) || error is OperationCanceledException && !stoppingToken.IsCancellationRequested)
            {
                if (failed != selected || lastFailure == 0 || Stopwatch.GetElapsedTime(lastFailure) >= TimeSpan.FromSeconds(30))
                {
                    log.LogWarning("资源发布未确认，继续提供版本 {Version}。原因 {Reason}", snapshot.Current.Version, error.GetType().Name);
                    lastFailure = Stopwatch.GetTimestamp();
                }
                failed = selected;
            }
        }
    }

    private void Activate(OnlineRelease next)
    {
        var prior = snapshot;
        var now = DateTimeOffset.UtcNow;
        var retained = prior.Retained.Where(p => p.Value.Until > now).ToDictionary(StringComparer.Ordinal);
        retained.Add(prior.Current.Version.ToString(CultureInfo.InvariantCulture), new(prior.Current, now.AddHours(24)));
        snapshot = new(next, prior.Current, retained);
        pendingReceipt = true;
    }

    private int Pointer(string name)
    {
        string path = Path.Combine(state!, name);
        byte[] bytes;
        try { bytes = OnlineRelease.Read(path, 12); }
        catch (FileNotFoundException) { return 0; }
        string text = Encoding.ASCII.GetString(bytes).TrimEnd('\r', '\n');
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int version) ||
            version.ToString(CultureInfo.InvariantCulture) != text)
            throw new InvalidDataException("Invalid release pointer.");
        return version;
    }

    private void Acknowledge()
    {
        string path = ContentPathGuard.Check(Path.GetPathRoot(state!)!, Path.Combine(state!, "Applied.txt"));
        string temp = Path.Combine(state!, Path.GetRandomFileName());
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
                stream.Write(Encoding.ASCII.GetBytes(snapshot.Current.Version.ToString(CultureInfo.InvariantCulture)));
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
        pendingReceipt = false;
        log.LogInformation("双端资源已切换至版本 {Version}。", snapshot.Current.Version);
    }

    private static bool ReleaseError(Exception error) => error is IOException or InvalidDataException or
        UnauthorizedAccessException or CryptographicException or JsonException or ArgumentException or
        InvalidOperationException or KeyNotFoundException or FormatException or OverflowException;
}
