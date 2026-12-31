using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Shared.Updates;

sealed partial class Fixture
{
    // 无参数。返回 Task，验证签名控制下的补丁流量、离线组合、跨母包重启和失败保护。
    public async Task BundleTransfers()
    {
        const string dir = "yooasset/Foundation/", id = "ReplayIdentity.json";
        string a = new string('a', 32), b = new string('b', 32), c = new string('c', 32);
        string basis = dir + a + ".bundle", target = dir + b + ".bundle";
        string delta = dir + "Delta_" + a + "_" + b + ".bytes";
        var index = new Uri("https://test.invalid/manifest.json");
        var sig = new Uri(index, "manifest.sig");
        using var ct = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        byte[] data = Enumerable.Range(0, 24000).Select(i => (byte)i).ToArray();
        byte[] final = data.Concat(new byte[] {12, 27}).ToArray();
        var diff = new MemoryStream();
        using (var writer = new BinaryWriter(diff, System.Text.Encoding.UTF8, true))
        {
            foreach (int n in new[] {0x31444241, data.Length, final.Length, 2, data.Length, 0, -2}) writer.Write(n);
            writer.Write(new byte[] {12, 27});
        }
        // version 为测试资源版本，返回可用于同平台升级的签名身份文本。
        byte[] Identity(int version) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            archiveId = c, baselineId = version == 87 ? a : b, platform = "Android", architecture = "ARM64",
            presentationPackage = "Foundation", presentationContract = 2, packageVersion = $"foundation-{version}"
        });
        // v 为版本，files 为签名文件集，返回原始清单字节。
        byte[] Index(int v, Dictionary<string,byte[]> files) => JsonSerializer.SerializeToUtf8Bytes(new
        {
            version = v, protocolVersion = 1, schemaVersion = 3,
            files = files.Select(x => new {path=x.Key, size=x.Value.Length, sha256=Convert.ToHexStringLower(SHA256.HashData(x.Value))})
        });
        byte[] Sign(byte[] input) => key.SignData(input, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var previous = new Dictionary<string,byte[]> { [basis] = data, [id] = Identity(87) };
        var old = Index(87, previous);
        foreach (string kind in new[] { "fresh", "online", "complete", "oldZip", "twoZips", "oldZipRestart",
            "increment", "corruptSource", "corruptPatch", "wrongOutput", "corruptZip", "deny", "missingTarget", "twoSources", "staged" })
        {
            var current = new Dictionary<string,byte[]> { [target] = final, [id] = Identity(88), [delta] = diff.ToArray() };
            if (kind == "wrongOutput") current[delta][^1]++;
            if (kind == "missingTarget") current.Remove(target);
            if (kind == "twoSources") current[delta.Replace(a, c)] = diff.ToArray();
            byte[] manifest = Index(88, current);
            var player = new PlayerBaseline { baselineId=b, platform="Android", architecture="ARM64",
                minimumContentVersion=88, requiresDownloadedContent=true };
            string parent = Path.Combine(store, "patch-" + kind, "FoundationContent");
            var root = Path.Combine(parent,b);
            if (kind == "fresh")
            {
                // 上一次进程在还原中退出。本次旧源不可用，改走完整下载也不能将半成品带入安装目录。
                var interrupted = Path.Combine(root,"staging",Convert.ToHexStringLower(SHA256.HashData(manifest)));
                Directory.CreateDirectory(interrupted);
                File.WriteAllBytes(Path.Combine(interrupted,"decode-" + b + ".bundle"), new byte[1234]);
            }
            var server = new ResourceServer(manifest, Sign(manifest), current);
            using var client = new HttpClient(server);
            var queue = new Queue<MemoryStream>();
            // list 是 ZIP 实际携带的条目，header 是未经改写的签名清单，加入下一次选包队列。
            void Zip(Dictionary<string,byte[]> list, byte[] header)
            {
                var stream = new MemoryStream();
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    foreach (var item in new Dictionary<string,byte[]>(list) {["manifest.json"]=header, ["manifest.sig"]=Sign(header)})
                    {
                        using var output = zip.CreateEntry(item.Key).Open();
                        output.Write(item.Value);
                    }
                }
                stream.Position = 0;
                queue.Enqueue(stream);
            }
            if (kind is "online" or "staged" or "corruptSource" or "increment" or "corruptPatch" or "wrongOutput" or "deny" or "corruptZip")
            {
                using var seed = new HttpClient(new ResourceServer(old, Sign(old), previous));
                var cached = await new ContentUpdater(Path.Combine(parent,a), seed,key,1,3).InstallAsync(index,sig,ct.Token);
                if (kind == "corruptSource") File.WriteAllBytes(Path.Combine(cached.DirectoryPath,basis), new byte[data.Length]);
                if (kind == "corruptPatch") current[delta][^1]++;
            }
            if (kind == "complete") Zip(new() {[id]=current[id],[target]=final},manifest);
            if (kind is "oldZip" or "twoZips" or "oldZipRestart") Zip(previous,old);
            if (kind is "increment" or "twoZips" or "corruptZip")
                Zip(new() {[id]=current[id],[delta]=kind=="corruptZip" ? new byte[diff.Length] : current[delta]},manifest);
            var prompts = new List<long>();
            bool decline = kind is "deny" or "oldZipRestart";
            bool checking = false;
            int oldReads = 0;
            if (kind == "staged")
            {
                string staged = Path.Combine(root,"staging",Convert.ToHexStringLower(SHA256.HashData(manifest)),"files",target);
                Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
                File.WriteAllBytes(staged,final);
            }
            var updater = new ContentUpdater(root,client,key,1,3,null,
                p => checking |= p.Stage == ContentProgressStage.Checking,
                (path, _, _) =>
                {
                    if (Path.GetFileName(path)==a+".bundle")
                    {
                        oldReads++;
                        Require(checking,kind+" read large base before check progress");
                    }
                    return null;
                });
            Task<ContentRelease> Go() => updater.InstallAsync(index,sig,ct.Token, approveDownload:(size,_) =>
            {
                prompts.Add(size);
                return Task.FromResult(!decline || queue.Count > 0);
            },takePackage:() => queue.TryDequeue(out var package) ? package : null,baselineId:b,installingPlayer:player);
            if (kind is "missingTarget" or "twoSources" or "corruptPatch" or "wrongOutput")
            {
                try { await Go(); throw new Exception("invalid patch accepted: " + kind); }
                catch (InvalidDataException) { Require(updater.GetActiveRelease() == null,kind); }
                continue;
            }
            var result = await Go();
            if (decline)
            {
                Require(result == null && server.Payload.Count == 0 && updater.GetActiveRelease() == null, kind);
                if (kind == "deny") continue;
                decline = false;
                updater = new ContentUpdater(root,client,key,1,3);
                result = await Go();
            }
            bool full = kind is "fresh" or "complete" or "corruptSource";
            bool offline = kind is "twoZips" or "complete" or "increment";
            long expected = (full ? final.Length : diff.Length) + current[id].Length;
            if (kind=="staged")
            {
                Require(oldReads == 0, "reread obsolete source after target completed");
                expected = current[id].Length;
            }
            if (kind=="corruptZip") expected=diff.Length;
            Require(prompts.Last() == expected, kind + " wrong byte quote " + prompts.Last() + "/" + expected);
            Require(server.Payload.Sum(x => current[x].Length) == (offline ? 0 : expected), kind + " unexpected transfer");
            Require(result.Version == 88 && updater.GetActiveRelease().Version == 88 &&
                File.ReadAllBytes(Path.Combine(result.DirectoryPath,target)).SequenceEqual(final),kind);
            Require(Directory.EnumerateFiles(Path.Combine(root,"releases","88"),"*",SearchOption.AllDirectories).Count() == 4,
                kind + " temporary bytes retained");
        }
        Console.WriteLine("Fifteen signed bundle transfer scenarios passed");
    }
}
