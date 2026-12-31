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
        await ImportOtherVersions();
    }

    // 无参数，返回 Task。旧压缩包只提供字节，当前平台、最终清单和发布版本仍由当前客户端与服务器确定。
    private async Task ImportOtherVersions()
    {
        const string shared = "yooasset/Foundation/common.bundle", hot = "yooasset/Foundation/hot.bundle";
        const string renamed = "yooasset/Foundation/old-name.bundle", id = "ReplayIdentity.json";
        string current = new string('c', 32), prior = new string('d', 32);
        byte[] Sign(byte[] bytes) => key.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        byte[] Index(Dictionary<string,byte[]> files, int version, int protocol, int schema) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            version, protocolVersion = protocol, schemaVersion = schema,
            files = files.Select(p => new { path = p.Key, size = p.Value.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(p.Value)) })
        });
        foreach (var step in new[] { "windows", "android", "current", "newer", "protocol", "renamed", "broken", "decline", "wrongPlatform",
            "wrongArch", "wrongProduct", "badIdentity", "badSignature", "wrongRelease", "badTarget", "noOverlap", "interrupted" })
        {
            var player = new PlayerBaseline { baselineId = current, platform = step == "android" ? "Android" : "StandaloneWindows64",
                architecture = step == "android" ? "ARM64" : "x64", requiresDownloadedContent = true, minimumContentVersion = 86 };
            int oldVersion = step == "newer" ? 88 : step == "current" ? 87 : 83;
            byte[] Identity(bool archive) => JsonSerializer.SerializeToUtf8Bytes(new
            {
                baselineId = archive ? prior : current, archiveId = new string('e', 32),
                platform = archive && step == "wrongPlatform" ? "Android" : player.platform,
                architecture = archive && step == "wrongArch" ? "ARM64" : player.architecture,
                presentationPackage = archive && step == "wrongProduct" ? "OtherGame" : "Foundation",
                presentationContract = archive && step == "protocol" ? 1 : 2,
                packageVersion = "foundation-" + (archive ? (step == "wrongRelease" ? 81 : oldVersion) : 87)
            });
            var live = new Dictionary<string,byte[]> { [shared] = new byte[300000], [hot] = "updated"u8.ToArray(), [id] = Identity(false) };
            var files = new Dictionary<string,byte[]> { [id] = Identity(true),
                [step == "renamed" ? renamed : shared] = step == "noOverlap" ? "old base"u8.ToArray() : live[shared],
                [hot] = "retired"u8.ToArray(), ["retired.dll"] = "legacy"u8.ToArray() };
            var old = Index(files, oldVersion, step == "protocol" ? 2 : 1, step == "protocol" ? 1 : 3);
            using var archive = new MemoryStream();
            using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, true))
            {
                void Put(string name, byte[] bytes) { using var stream = zip.CreateEntry(name).Open(); stream.Write(bytes); }
                Put("manifest.json", old);
                Put("manifest.sig", step == "badSignature" ? new byte[256] : Sign(old));
                foreach (var p in files)
                {
                    var bytes = p.Value.ToArray();
                    if ((step == "broken" && p.Key == shared) || (step == "badIdentity" && p.Key == id)) bytes[0] ^= 1;
                    Put(p.Key, bytes);
                }
            }
            var manifest = Index(live, 87, step == "badTarget" ? 2 : 1, 3);
            var server = new ResourceServer(manifest, Sign(manifest), live);
            using var client = new HttpClient(server);
            using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(25));
            string root = Path.Combine(store, "cross-" + step, "FoundationContent", current);
            var updater = new ContentUpdater(root, client, key, 1, 3);
            var prompts = new List<long>();
            Task<ContentRelease> Install(bool withZip) => updater.InstallAsync(new Uri("https://test.invalid/manifest.json"),
                new Uri("https://test.invalid/manifest.sig"), stop.Token,
                approveDownload: (size, _) =>
                {
                    prompts.Add(size);
                    return Task.FromResult(!withZip || prompts.Count == 1 || step != "decline");
                },
                downloadProgress: p => { if (step == "interrupted" && p.Received > 0) stop.Cancel(); },
                takePackage: () => withZip && prompts.Count == 1 ? archive : null,
                baselineId: current, installingPlayer: player);
            if (step is "wrongPlatform" or "wrongArch" or "wrongProduct" or "badIdentity" or "badSignature" or "wrongRelease" or "badTarget")
            {
                await Expect<InvalidDataException>(() => Install(true));
                Require(server.Payload.Count == 0 && updater.GetActiveRelease() == null, step);
                continue;
            }
            if (step == "interrupted")
            {
                await Expect<OperationCanceledException>(() => Install(true));
                Require(updater.GetActiveRelease() == null && server.Payload.Count == 0 &&
                    !Directory.EnumerateFiles(root, "import.pending", SearchOption.AllDirectories).Any(), step);
                continue;
            }
            var result = await Install(true);
            bool all = step is "broken" or "noOverlap";
            long missing = live[id].Length + live[hot].Length + (all ? live[shared].Length : 0);
            Require(prompts.Count == 2 && prompts[1] == missing, step + " incorrect missing size");
            if (step == "decline")
            {
                Require(result == null && updater.GetActiveRelease() == null && server.Payload.Count == 0, step);
                result = await Install(false);
                Require(prompts.Count == 3 && prompts[2] == missing, "verified import must survive restart");
            }
            Require(result.Version == 87 && live.All(p => File.ReadAllBytes(Path.Combine(result.DirectoryPath, p.Key)).SequenceEqual(p.Value)), step);
            Require(!File.Exists(Path.Combine(result.DirectoryPath,"retired.dll")) && !File.Exists(Path.Combine(result.DirectoryPath,renamed)), step);
            Require(server.Payload.Count == (all ? 3 : 2) && server.Payload.Contains(shared) == all, step + " repeated download");
        }
        Console.WriteLine("Seventeen cross-version ZIP scenarios passed");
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
