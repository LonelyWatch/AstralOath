using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AstralOath.Shared.Updates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class OnlineContentTests : IDisposable
{
    private const string Archive = "ad1c952dbda14c01b906a3b85c762a3c";
    private const string VersionPath = "yooasset/Foundation/Foundation.version";
    private readonly DirectoryInfo state = Directory.CreateTempSubdirectory("ContentSwitch");
    private readonly RSA key = RSA.Create(2048);
    private string FileAt(string name) => Path.Combine(state.FullName, name);

    public OnlineContentTests()
    {
        var rsa = key.ExportParameters(false);
        File.WriteAllBytes(FileAt("DeliveryKey.json"), JsonSerializer.SerializeToUtf8Bytes(
            new { modulus = rsa.Modulus, exponent = rsa.Exponent }));
        Release(84, initial: true);
    }

    private WebApplicationFactory<Program> Host() =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Development");
            web.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Content:Root"] = FileAt("Content"), ["Content:OnlineRoot"] = state.FullName,
                ["Content:DeliveryKey"] = FileAt("DeliveryKey.json"), ["BattleReplay:PresentationArchiveId"] = Archive,
                ["ConnectionStrings:MySql"] = null
            }));
        });

    // 使用一次性测试密钥签发两个平台，允许只破坏第二个平台，验证不能先切换第一端。
    private void Release(int version, bool initial = false, string fault = "")
    {
        string dir = initial ? state.FullName : FileAt($"Releases/R{version}");
        var platforms = new List<object>();
        var files = new List<object>();
        long totalBytes = 0;
        foreach (var name in new[] { "Windows", "AndroidEtc2" })
        {
            bool android = name == "AndroidEtc2";
            string folder = Path.Combine(dir, "Content", name);
            Directory.CreateDirectory(Path.Combine(folder, "yooasset", "Foundation"));
            string baselineId = new string(android ? fault == "baseline" ? 'c' : 'b' : 'a', 32);
            var identity = new
            {
                archiveId = android && fault == "archive" ? new string('d', 32) : Archive, baselineId,
                platform = android ? "Android" : "StandaloneWindows64", packageVersion = $"foundation-{version}",
                architecture = android ? "ARM64" : "x64", presentationContract = 2, presentationPackage = "Foundation"
            };
            long size = 0;
            var rows = new List<object>();
            void Write(string path, byte[] bytes, bool payload = true)
            {
                string sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
                if (payload) rows.Add(new { path, size = bytes.Length, sha256 });
                files.Add(new { path = $"{name}/{path}", size = bytes.Length, sha256 });
                size += bytes.Length;
                File.WriteAllBytes(Path.Combine(folder, path), bytes);
            }
            Write("ReplayIdentity.json", JsonSerializer.SerializeToUtf8Bytes(identity));
            Write(VersionPath, Encoding.ASCII.GetBytes($"foundation-{version}"));
            Write($"yooasset/Foundation/{version}.bundle", Enumerable.Repeat((byte)version, 256 * 1024).ToArray());
            var raw = JsonSerializer.SerializeToUtf8Bytes(new { version, protocolVersion = 1, schemaVersion = 3, files = rows });
            var signature = key.SignData(raw, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            if (android && fault == "signature") signature[0] ^= 1;
            Write("manifest.json", raw, false);
            Write("manifest.sig", signature, false);
            if (android && fault == "identity") File.WriteAllBytes(Path.Combine(folder, "ReplayIdentity.json"),
                JsonSerializer.SerializeToUtf8Bytes(new { identity.archiveId, identity.baselineId, identity.platform,
                    identity.packageVersion, identity.architecture, presentationContract = 3, identity.presentationPackage }));
            if (android && fault == "partial") File.Delete(Path.Combine(folder, VersionPath));
            totalBytes += size;
            platforms.Add(new { name, baselineId, fileCount = 5, totalBytes = size });
        }
        File.WriteAllBytes(Path.Combine(dir, "Delivery.json"), JsonSerializer.SerializeToUtf8Bytes(new
        {
            formatVersion = 1, appVersion = "0.4.1", contentVersion = version, archiveId = Archive,
            fileCount = files.Count, totalBytes, platforms, files
        }));
    }

    private void Select(string value)
    {
        File.WriteAllText(FileAt("Pending.txt"), value, Encoding.ASCII);
        File.Move(FileAt("Pending.txt"), FileAt("Active.txt"), true);
    }

    private async Task Applied(string expected)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(7));
        while (!File.Exists(FileAt("Applied.txt")) || File.ReadAllText(FileAt("Applied.txt")) != expected)
            await Task.Delay(40, timeout.Token);
    }

    [Fact]
    public async Task SwitchesBothPlatformsWithoutInterruptingOldDownloads()
    {
        using var host = Host();
        using var old = host.CreateClient();
        await Applied("84");
        Assert.Contains("\"version\":84", await old.GetStringAsync("/Windows/manifest.json"));
        using var open = await old.GetAsync("/Windows/yooasset/Foundation/84.bundle", HttpCompletionOption.ResponseHeadersRead);
        Release(85);
        Select("85");
        await Applied("85");
        using var current = host.CreateClient();
        foreach (var name in new[] { "Windows", "AndroidEtc2" })
        {
            var manifest = await current.GetByteArrayAsync($"/{name}/manifest.json");
            Assert.True(key.VerifyData(manifest, await current.GetByteArrayAsync($"/{name}/manifest.sig"),
                HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
            Assert.Equal("foundation-85", await current.GetStringAsync($"/{name}/{VersionPath}"));
        }
        Assert.Equal(Enumerable.Repeat((byte)84, 256 * 1024), await open.Content.ReadAsByteArrayAsync());
        using var request = new HttpRequestMessage(HttpMethod.Get, "/Windows/" + VersionPath);
        request.Headers.Range = new RangeHeaderValue(11, null);
        using var range = await old.SendAsync(request);
        Assert.Equal(HttpStatusCode.PartialContent, range.StatusCode);
        Assert.Equal("84", await range.Content.ReadAsStringAsync());
        Assert.Contains("foundation-84", await old.GetStringAsync("/Windows/ReplayIdentity.json"));
        Assert.Contains("\"version\":85", await old.GetStringAsync("/Windows/manifest.json"));
        Assert.Equal("foundation-85", await old.GetStringAsync("/Windows/" + VersionPath));
        using var anonymous = host.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        Assert.Equal(256 * 1024, (await anonymous.GetByteArrayAsync("/Windows/yooasset/Foundation/84.bundle")).Length);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync("/Windows/../Delivery.json")).StatusCode);
        Select("0");
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.Equal("85", File.ReadAllText(FileAt("Applied.txt")));
        Assert.Contains("\"version\":85", await current.GetStringAsync("/AndroidEtc2/manifest.json"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("86")]
    [InlineData("../86")]
    public async Task RestoresLastVerifiedReleaseAfterRestart(string pointer)
    {
        Release(85);
        File.WriteAllText(FileAt("Applied.txt"), "85");
        Select(pointer);
        using var host = Host();
        using var client = host.CreateClient();
        Assert.Contains("\"version\":85", await client.GetStringAsync("/Windows/manifest.json"));
        Assert.Equal("85", File.ReadAllText(FileAt("Applied.txt")));
    }

    [Fact]
    public async Task InstalledUpdaterKeepsOriginalSignedFilesThroughTwoSwitches()
    {
        using var host = Host();
        using var client = host.CreateClient();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var updater = new ContentUpdater(FileAt("Device"), client, key, 1, 3);
        var manifest = new Uri(client.BaseAddress!, "/AndroidEtc2/manifest.json");
        var signature = new Uri(manifest, "manifest.sig");
        var initial = await updater.InstallAsync(manifest, signature, timeout.Token, approveDownload: async (_, _) =>
        {
            // 已按真实更新器并发取回并验签 R84。模拟玩家在确认框停留期间连续发布两次。
            foreach (var version in new[] { "85", "86" })
            {
                Release(int.Parse(version));
                Select(version);
                await Applied(version);
            }
            return true;
        });
        Assert.Equal(84, initial.Version);
        Assert.Equal("foundation-84", File.ReadAllText(Path.Combine(initial.DirectoryPath, VersionPath)));
        var latest = await updater.InstallAsync(manifest, signature, timeout.Token);
        Assert.Equal(86, latest.Version);
        Assert.Equal("foundation-86", File.ReadAllText(Path.Combine(latest.DirectoryPath, VersionPath)));
    }

    [Fact]
    public async Task InvalidCandidateKeepsServingBothOldPlatformsUntilValidSwitch()
    {
        using var host = Host();
        using var client = host.CreateClient();
        await Applied("84");
        Release(85, fault: "signature");
        Select("85");
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.Equal("84", File.ReadAllText(FileAt("Applied.txt")));
        foreach (string name in new[] { "Windows", "AndroidEtc2" })
            Assert.Contains("\"version\":84", await client.GetStringAsync($"/{name}/manifest.json"));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        Release(86);
        Select("86");
        await Applied("86");
    }

    [Theory]
    [InlineData("signature")]
    [InlineData("archive")]
    [InlineData("baseline")]
    [InlineData("partial")]
    [InlineData("identity")]
    [InlineData("version")]
    [InlineData("pointer")]
    public void RejectsInvalidSelectedReleaseOnBoot(string fault)
    {
        Release(85, fault: fault);
        if (fault == "version") Directory.Move(FileAt("Releases/R85"), FileAt("Releases/R86"));
        Select(fault == "version" ? "86" : fault == "pointer" ? "../85" : "85");
        using var host = Host();
        Assert.Throws<InvalidDataException>(() => host.CreateClient());
    }

    public void Dispose()
    {
        key.Dispose();
        state.Delete(true);
    }
}
