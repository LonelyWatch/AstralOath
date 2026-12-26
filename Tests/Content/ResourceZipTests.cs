using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Shared.Updates;

sealed partial class Fixture
{
    // 无参数。返回 Task，用隔离的签名与网络记录验证 ZIP 导入、拒绝及补齐流程，不访问正式服。
    public async Task ImportPackages()
    {
        var mother = new string('b', 32);
        byte[] Identity(string id) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            archiveId = new string('a', 32), baselineId = id, platform = "Windows", architecture = "x64",
            presentationContract = 2, presentationPackage = "Foundation", packageVersion = "foundation-83"
        });
        byte[] Index(Dictionary<string,byte[]> items, long version) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            version, protocolVersion = 1, schemaVersion = 3,
            files = items.Select(p => new { path = p.Key, size = p.Value.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(p.Value)) })
        });
        byte[] Sign(byte[] data) => key.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var live = new Dictionary<string,byte[]> { ["ReplayIdentity.json"] = Identity(mother), ["yooasset/Foundation/base.bundle"] = new byte[3000], ["patch.bundle"] = "new"u8.ToArray() };
        foreach (var scenario in new[] { "full", "earlier", "wrong", "tamper", "signature", "missing", "traversal", "duplicate", "decline", "cancel" })
        {
            var archive = new MemoryStream();
            var items = new Dictionary<string, byte[]>(live);
            if (scenario == "earlier") items["patch.bundle"] = "old"u8.ToArray();
            if (scenario == "wrong") items["ReplayIdentity.json"] = Identity(new string('c', 32));
            var info = Index(items, scenario == "earlier" ? 82 : 83);
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, true))
            {
                void Add(string name, byte[] data)
                {
                    using var output = zip.CreateEntry(name, CompressionLevel.NoCompression).Open();
                    output.Write(data);
                }
                Add("manifest.json", info);
                Add("manifest.sig", scenario == "signature" ? new byte[256] : Sign(info));
                if (scenario == "tamper") items["patch.bundle"] = "bad"u8.ToArray();
                if (scenario == "missing" || scenario == "decline") items.Remove("patch.bundle");
                if (scenario == "traversal") Add("../test", new byte[10]);
                if (scenario == "duplicate") Add("patch.bundle", items["patch.bundle"]);
                foreach (var p in items) Add(p.Key, p.Value);
            }
            archive.Position = 0;
            var manifest = Index(live, 83);
            var server = new ResourceServer(manifest, Sign(manifest), live);
            using var httpClient = new HttpClient(server);
            var updater = new ContentUpdater(Path.Combine(store, "zip-" + scenario), httpClient, key, 1, 3);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            var prompts = new List<long>();
            Task<ContentRelease> Install() => updater.InstallAsync(new Uri("https://test.invalid/manifest.json"),
                new Uri("https://test.invalid/manifest.sig"), stop.Token, approveDownload: (size, _) =>
                {
                    prompts.Add(size);
                    return Task.FromResult(scenario != "decline" || prompts.Count == 1);
                }, downloadProgress: p => { if (scenario == "cancel" && p.Received > 0) stop.Cancel(); },
                takePackage: () => prompts.Count == 1 ? archive : null, baselineId: mother);
            if (scenario is "wrong" or "signature" or "traversal" or "duplicate")
                await Expect<InvalidDataException>(Install);
            else if (scenario == "cancel") await Expect<OperationCanceledException>(Install);
            else
            {
                var result = await Install();
                if (scenario == "decline") Require(result == null && updater.GetActiveRelease() == null, "declined patch");
                else Require(File.ReadAllBytes(Path.Combine(result.DirectoryPath, "patch.bundle")).SequenceEqual(live["patch.bundle"]), "live bytes only");
            }
            bool refill = scenario is "earlier" or "missing" or "tamper";
            Require(!archive.CanRead && server.Payload.Count == (refill ? 1 : 0), "ZIP ownership or extra HTTP: " + scenario);
            if (refill) Require(server.Payload.Single() == "patch.bundle" && prompts.Count == 2 && prompts[1] == 3, "repair consent");
        }
        Console.WriteLine("Ten local ZIP scenarios passed");
    }

    private sealed class ResourceServer(byte[] manifest, byte[] signature, Dictionary<string,byte[]> live) : HttpMessageHandler
    {
        internal readonly List<string> Payload = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string name = request.RequestUri.AbsolutePath.TrimStart('/');
            if (live.ContainsKey(name)) lock (Payload) Payload.Add(name);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(name switch { "manifest.json" => manifest, "manifest.sig" => signature, _ => live[name] })
            });
        }
    }
}
