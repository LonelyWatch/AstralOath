using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Shared.Updates;

sealed partial class Fixture
{
    // 首条请求等待第二条请求进入，验证有界并行、总进度与失败时回收另一条连接。
    public async Task ParallelDownloads()
    {
        byte[] payload = Enumerable.Range(0, 6).Select(i => (byte)i).ToArray();
        var index = JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = 1, protocolVersion = 1, schemaVersion = 1,
            files = Enumerable.Range(0, 7).Select(i => new {
                path = $"same/{i}.bundle", size = payload.Length,
                sha256 = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant()
            })
        });
        var sig = key.SignData(index, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        foreach (bool fail in new[] { false, true })
        {
            var handler = new ParallelHandler(index, sig, payload, fail);
            using var client = new HttpClient(handler);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var updater = new ContentUpdater(Path.Combine(store, "parallel-" + fail), client, key, 1, 1);
            var progress = new List<long>();
            Task<ContentRelease> InstallBatch() => updater.InstallAsync(
                new Uri("https://test.invalid/manifest.json"), new Uri("https://test.invalid/manifest.sig"),
                deadline.Token, approveDownload: (bytes, _) =>
                {
                    Require(bytes == 42 && handler.Requests == 0, "wait for download consent");
                    return Task.FromResult(true);
                }, downloadProgress: p =>
                {
                    Require(p.Total == 42 && p.Received >= 0 && p.Received <= p.Total, "byte progress in bounds");
                    progress.Add(p.Received);
                });
            if (fail)
            {
                await Expect<InvalidDataException>(InstallBatch);
                Require(handler.Requests == 2 && handler.Cancelled && handler.Active == 0 &&
                    updater.GetActiveRelease() == null, "failed transfer stops peer before releasing store");
            }
            else
            {
                var release = await InstallBatch();
                Require(handler.Requests == 7 && handler.Active == 0 && progress.First() == 0 &&
                    progress.Last() == 42 && progress.SequenceEqual(progress.Order()), "serial progress and all bytes received");
                Require(Directory.GetFiles(Path.Combine(release.DirectoryPath, "same")).Length == 7,
                    "all signed files installed");
            }
        }
    }

    private sealed class ParallelHandler(byte[] index, byte[] sig, byte[] payload, bool fail) : HttpMessageHandler
    {
        private readonly TaskCompletionSource paired = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Active, Requests;
        public bool Cancelled;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            static HttpResponseMessage Reply(byte[] bytes) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            if (request.RequestUri.AbsolutePath == "/manifest.json") return Reply(index);
            if (request.RequestUri.AbsolutePath == "/manifest.sig") return Reply(sig);
            var ordinal = Interlocked.Increment(ref Requests);
            Require(Interlocked.Increment(ref Active) <= 2, "at most two concurrent transfers");
            try
            {
                if (ordinal == 2) paired.SetResult();
                await paired.Task.WaitAsync(TimeSpan.FromSeconds(2), token);
                if (fail && ordinal == 1)
                {
                    try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
                    finally { Cancelled = token.IsCancellationRequested; }
                }
                await Task.Delay(5, token);
                return Reply(fail ? new byte[payload.Length] : payload);
            }
            finally { Interlocked.Decrement(ref Active); }
        }
    }
}
