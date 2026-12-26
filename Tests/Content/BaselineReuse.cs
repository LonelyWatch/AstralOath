using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Shared.Updates;

sealed partial class Fixture
{
    // 无参数。返回 Task，模拟覆盖安装后导入差异包，验证同平台完整缓存、篡改、错误母包及错误签名。
    public async Task UpgradeWithLocalContent()
    {
        const string asset = "yooasset/Foundation/base.bundle", patch = "yooasset/Foundation/hot.bundle";
        const string marker = "ReplayIdentity.json";
        string oldId = new string('a',32), currentId = new string('b',32);
        var index = new Uri("https://test.invalid/manifest.json");
        var signatureUri = new Uri(index,"manifest.sig");
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        foreach (string step in new[] { "import","online","corrupt","identity","signature","android","other","cancel","oldServer" })
        {
            bool mobile = step == "android";
            var parent = Path.Combine(store,step,"FoundationContent");
            var old = Path.Combine(parent,oldId);
            var current = Path.Combine(parent,currentId);
            var player = new PlayerBaseline { baselineId = currentId, platform = mobile ? "Android" : "StandaloneWindows64",
                architecture = mobile ? "ARM64" : "x64", requiresDownloadedContent = true, minimumContentVersion = 86 };
            // version 是模拟服务的资源版本。返回文件表，跨母包只保留 base.bundle 不变。
            Dictionary<string,byte[]> Data(int version) => new()
            {
                [asset] = "cacheable"u8.ToArray(), [patch] = new[] {(byte)version},
                [marker] = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    archiveId = new string('e',32), baselineId = version == 85 ? oldId : currentId,
                    platform = version == 85 && step == "other" ? "Android" : player.platform,
                    architecture = version == 85 && step == "other" ? "ARM64" : player.architecture,
                    presentationPackage = "Foundation", presentationContract = 2, packageVersion = $"foundation-{version}"
                })
            };
            byte[] Manifest(int version, Dictionary<string,byte[]> data) => JsonSerializer.SerializeToUtf8Bytes(new
            {
                version,protocolVersion=1,schemaVersion=3,files=data.Select(p=>new
                    {path=p.Key,size=p.Value.Length,sha256=Convert.ToHexStringLower(SHA256.HashData(p.Value))})
            });
            byte[] Sign(byte[] bytes) => key.SignData(bytes,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            var before=Data(85);
            var oldManifest=Manifest(85,before);
            using var seed = new HttpClient(new ResourceServer(oldManifest,Sign(oldManifest),before));
            var release=await new ContentUpdater(old,seed,key,1,3).InstallAsync(index,signatureUri,stop.Token);
            var pointer=File.ReadAllBytes(Path.Combine(old,"active-release"));
            if(step=="corrupt") File.WriteAllBytes(Path.Combine(release.DirectoryPath,asset),"corrupted"u8.ToArray());
            if(step=="identity") File.WriteAllBytes(Path.Combine(release.DirectoryPath,marker),new byte[before[marker].Length]);
            if(step=="signature") File.WriteAllBytes(Path.Combine(old,"releases","85","manifest.sig"),new byte[256]);
            int next=step=="oldServer"?85:86;
            var target=Data(next);
            var manifest=Manifest(next,target);
            var server=new ResourceServer(manifest,Sign(manifest),target);
            using var client=new HttpClient(server);
            var updater=new ContentUpdater(current,client,key,1,3);
            using var zipStream=new MemoryStream();
            using(var zip=new ZipArchive(zipStream,ZipArchiveMode.Create,true))
            {
                void Put(string name,byte[] bytes) { using var dest=zip.CreateEntry(name).Open(); dest.Write(bytes); }
                Put("manifest.json",manifest); Put("manifest.sig",Sign(manifest));
                Put(marker,target[marker]); Put(patch,target[patch]);
            }
            zipStream.Position=0;
            var prompts=new List<long>();
            var result=await updater.InstallAsync(index,signatureUri,stop.Token,
                approveDownload:(size,_)=>{prompts.Add(size);return Task.FromResult(step!="cancel");},
                takePackage:()=>prompts.Count==1 && step!="online" ? zipStream : null, baselineId:currentId, installingPlayer:player);
            Require(pointer.SequenceEqual(File.ReadAllBytes(Path.Combine(old,"active-release"))),step+" modified prior active version");
            if(step=="oldServer")
            {
                Require(result==null && prompts.Count==0 && server.Payload.Count==0,"older server must never download or activate");
                continue;
            }
            bool reusable=step is "import" or "android" or "online" or "cancel";
            long allowed=target[patch].Length+target[marker].Length;
            Require(prompts[0]==allowed+(reusable?0:target[asset].Length),step+" wrong upgrade bytes: "+prompts[0]);
            if(step=="cancel")
            {
                Require(result==null && updater.GetActiveRelease()==null && server.Payload.Count==0,"cancelled migration");
                continue;
            }
            Require(result.Version==86 && target.All(p=>File.ReadAllBytes(Path.Combine(result.DirectoryPath,p.Key)).SequenceEqual(p.Value)),step+" invalid release");
            if(step=="online") Require(server.Payload.Count==2 && !server.Payload.Contains(asset),"online diff");
            else Require(reusable ? server.Payload.Count==0 : server.Payload.Single()==asset,step+" wrong network requests");
            Require(!File.Exists(Path.Combine(current,"releases","85","manifest.json")),"copied old manifest");
        }
        Console.WriteLine("Signed cross-baseline cache and delta upgrade scenarios passed");
    }
}
