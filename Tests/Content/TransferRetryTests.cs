using System.Net;
using System.Net.Http.Headers;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Shared.Updates;

internal static class TransferRetryTests
{
    // slowContent 为 bool，决定是否增加慢速分片测试。返回 Task，完成表示断线、续传、取消及永久失败均按约定处理，不访问网络。
    internal static async Task RunAsync(bool slowContent = false)
    {
        using var key = RSA.Create(2048);
        byte[] body = "abcdefghij"u8.ToArray();
        byte[] index = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 7, protocolVersion = 1, schemaVersion = 3,
            files = new[] { new { path = "file.bundle", size = body.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(body)) } }
        });
        byte[] signature = key.SignData(index, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        // 运行一份独立安装。server 为 Handler 类型的模拟响应，token 为 CancellationToken 取消信号，
        // progress 为 Action<ContentDownloadProgress> 的进度观察器。返回 Task，完成时已核对安装结果并清理临时目录。
        async Task Install(Handler server, CancellationToken token = default, Action<ContentDownloadProgress> progress = null)
        {
            DirectoryInfo temp = Directory.CreateTempSubdirectory();
            try
            {
                using var http = new HttpClient(server);
                var updater = new ContentUpdater(temp.FullName, http, key, 1, 3, () => long.MaxValue);
                var release = await updater.InstallAsync(new Uri("https://test.invalid/manifest.json"),
                    new Uri("https://test.invalid/manifest.sig"), token, downloadProgress: progress);
                Check(File.ReadAllBytes(Path.Combine(release.DirectoryPath, "file.bundle")).SequenceEqual(body), "payload differs");
            }
            finally { temp.Delete(true); }
        }

        if (slowContent)
        {
            var slow = new Handler(index, signature, body, (path, attempt, _) =>
                path == "/manifest.json" && attempt == 1
                    ? new HttpResponseMessage { Content = new StreamContent(new SlowStream(index)) }
                    : null);
            await Install(slow);
            Check(slow.Manifest == 1, "32 seconds of steady progress must not restart the manifest");
        }

        var offsets = new List<long>();
        var received = new List<long>();
        var flaky = new Handler(index, signature, body, (path, attempt, offset) =>
        {
            if (path == "/manifest.json" && attempt == 1) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            if (path == "/manifest.sig" && attempt == 1) throw new TaskCanceledException("transport timeout");
            if (path != "/file.bundle") return null;
            offsets.Add(offset);
            int end = attempt switch { 1 => 3, 2 => 7, _ => body.Length };
            var content = attempt < 3
                ? (HttpContent)new StreamContent(new BrokenStream(body[(int)offset..end]))
                : new ByteArrayContent(body[(int)offset..]);
            content.Headers.ContentLength = body.Length - offset;
            if (offset != 0) content.Headers.ContentRange = new ContentRangeHeaderValue(offset, body.Length - 1, body.Length);
            return new HttpResponseMessage(offset == 0 ? HttpStatusCode.OK : HttpStatusCode.PartialContent) { Content = content };
        });
        await Install(flaky, progress: value => received.Add(value.Received));
        Check(flaky.Manifest == 2 && flaky.Signature == 2 && offsets.SequenceEqual(new long[] { 0, 3, 7 }), "fresh Range on retry");
        Check(received.SequenceEqual(received.Order()) && received.Contains(3) && received.Contains(7) &&
            received.Last() == body.Length, "cumulative progress");

        var fallback = new Handler(index, signature, body, (path, n, offset) =>
        {
            if (path == "/manifest.json" && n == 1)
                return new HttpResponseMessage { Content = new StreamContent(new BrokenStream(index[..8])) };
            if (path != "/file.bundle") return null;
            if (n == 1)
            {
                var first = new StreamContent(new BrokenStream(body[..4]));
                first.Headers.ContentLength = body.Length;
                return new HttpResponseMessage { Content = first };
            }
            Check(offset == 4, "resume after partial body");
            if (n == 2) throw new HttpRequestException("reset before headers");
            return null; // 服务端忽略 Range，整份重新返回 200。
        });
        received.Clear();
        await Install(fallback, progress: value => received.Add(value.Received));
        Check(fallback.Manifest == 2 && fallback.Payload == 3 && received.Last() == body.Length &&
            received.All(value => value >= 0 && value <= body.Length), "200 fallback does not double count");
        var denied = new Handler(index, signature, body, (path, _, _) => path == "/manifest.json"
            ? new HttpResponseMessage(HttpStatusCode.Forbidden) : null);
        await Expect<HttpRequestException>(() => Install(denied));
        Check(denied.Manifest == 1 && denied.Payload == 0, "permanent metadata status must not retry");

        var outages = new Handler(index, signature, body, (path, n, _) => path == "/file.bundle"
            ? new HttpResponseMessage((HttpStatusCode)(n == 1 ? 408 : n == 2 ? 502 : 504)) : null);
        await Expect<InvalidDataException>(() => Install(outages));
        Check(outages.Payload == 3, "bounded payload attempts");
        var unavailable = new Handler(index, signature, body, (path, _, _) => path == "/manifest.json"
            ? new HttpResponseMessage(HttpStatusCode.GatewayTimeout) : null);
        await Expect<HttpRequestException>(() => Install(unavailable));
        Check(unavailable.Manifest == 3 && unavailable.Payload == 0, "bounded metadata attempts");

        using var cancel = new CancellationTokenSource();
        var stop = new Handler(index, signature, body, (path, _, _) =>
        {
            if (path != "/file.bundle") return null;
            cancel.Cancel();
            throw new TaskCanceledException();
        });
        await Expect<OperationCanceledException>(() => Install(stop, cancel.Token));
        Check(stop.Payload == 1, "cancellation must stop retry");
        var auth = new Handler(index, signature, body, (path, _, _) => path == "/manifest.sig"
            ? throw new HttpRequestException("TLS", new AuthenticationException()) : null);
        await Expect<HttpRequestException>(() => Install(auth));
        Check(auth.Signature == 1, "certificate errors must fail closed");
        foreach (var error in new[] { "missing", "bad-range", "oversized", "hash" })
        {
            var invalid = new Handler(index, signature, body, (path, _, _) =>
            {
                if (path != "/file.bundle") return null;
                return error switch
                {
                    "missing" => new HttpResponseMessage(HttpStatusCode.NotFound),
                    "bad-range" => new HttpResponseMessage(HttpStatusCode.PartialContent),
                    "oversized" => new HttpResponseMessage { Content = new ByteArrayContent(new byte[body.Length + 1]) },
                    _ => new HttpResponseMessage { Content = new ByteArrayContent(new byte[body.Length]) }
                };
            });
            await Expect<InvalidDataException>(() => Install(invalid));
            Check(invalid.Payload == 1, error + " must not retry");
        }
        var local = new Handler(index, signature, body, (_, _, _) => null);
        await Expect<IOException>(() => Install(local, progress: value =>
        {
            if (value.Received > 0) throw new IOException("local write failed");
        }));
        Check(local.Payload == 1, "local IO must not retry");
    }

    // Handler 参数 index、signature、body 均为 byte[]，分别表示清单、签名和载荷。
    // respond 为按路径、次数、偏移生成自定义响应的 Func，返回 null 使用正常内容。构造函数无返回值。
    private sealed class Handler(byte[] index, byte[] signature, byte[] body,
        Func<string, int, long, HttpResponseMessage> respond) : HttpMessageHandler
    {
        internal int Manifest, Signature, Payload;

        // request 为 HttpRequestMessage 请求，token 为 CancellationToken 取消信号。返回 Task<HttpResponseMessage>，仅从内存响应。
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Check(request.Method == HttpMethod.Get, "only GET is allowed");
            string path = request.RequestUri.AbsolutePath;
            var (attempt, bytes) = path switch
            {
                "/manifest.json" => (Interlocked.Increment(ref Manifest), index),
                "/manifest.sig" => (Interlocked.Increment(ref Signature), signature),
                "/file.bundle" => (Interlocked.Increment(ref Payload), body),
                _ => throw new InvalidOperationException(path)
            };
            return Task.FromResult(respond(path, attempt, request.Headers.Range?.Ranges.Single().From ?? 0) ??
                new HttpResponseMessage { Content = new ByteArrayContent(bytes) });
        }
    }

    // bytes 为 byte[] 清单，分两次读取，每次延迟 16 秒。构造函数无返回值。
    private sealed class SlowStream(byte[] bytes) : MemoryStream(bytes)
    {
        // buffer 为 byte[] 目标，offset、count 为 int 偏移及长度，token 为 CancellationToken 取消信号。
        // 返回 Task<int>，完成时返回当前分片长度，文件结束后立即返回 0。
        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token)
        {
            if (Position == Length) return 0;
            await Task.Delay(TimeSpan.FromSeconds(16), token);
            return await base.ReadAsync(buffer, offset, Math.Min(count, (int)((Length + 1) / 2)), token);
        }
    }

    // 构造模拟断流，参数 prefix 为 byte[]，表示断开前收到的字节。构造函数无返回值。
    private sealed class BrokenStream(byte[] prefix) : MemoryStream(prefix)
    {
        // buffer 为 byte[] 目标，offset、count 为 int 偏移及长度，token 为 CancellationToken 取消信号。
        // 返回 Task<int>，读完前缀即模拟网络中断。
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
            Position < Length ? base.ReadAsync(buffer, offset, count, token) : throw new IOException("connection interrupted");
    }

    // operation 为 Func<Task> 异步操作。返回 Task，完成表示观察到指定异常 T。
    private static async Task Expect<T>(Func<Task> operation) where T : Exception
    {
        try { await operation(); }
        catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }

    // condition 为 bool 断言，scenario 为 string 场景名。返回 void，不满足约定时抛错。
    private static void Check(bool condition, string scenario)
    {
        if (!condition) throw new Exception(scenario);
    }
}
