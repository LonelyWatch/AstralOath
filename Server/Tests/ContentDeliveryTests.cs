using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

public sealed class ContentDeliveryTests : IDisposable
{
    private const string Archive = "archives/75e2bef431894a69a1a6df0361aa9648";
    private const string Bundle = "yooasset/Foundation/000a7caa0d508ddde49f485e15e2697e.bundle";
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("AstralContent-");

    // 启动隔离的游戏服。directory 为测试发布根目录，null 表示关闭分发。返回 WebApplicationFactory，禁止使用真实数据库。
    private static WebApplicationFactory<Program> Host(string? directory) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Development");
            web.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Content:Root"] = directory, ["ConnectionStrings:MySql"] = null
            }));
        });

    // 创建临时发布样本。channel（string）为发布子目录，entry（string）为清单路径，size（int）为载荷字节数。返回 string，表示实际发布目录。
    private string Release(string channel, string entry = Bundle, int size = 6)
    {
        string folder = Path.Combine(root.FullName, channel);
        Directory.CreateDirectory(Path.Combine(folder, "yooasset", "Foundation"));
        File.WriteAllText(Path.Combine(folder, Bundle), "abcdef".PadRight(size, 'x'));
        File.WriteAllText(Path.Combine(root.FullName, "private.key"), "abcdef");
        File.WriteAllText(Path.Combine(folder, "appsettings.json"), "abcdef");
        File.WriteAllText(Path.Combine(folder, "yooasset", "Foundation", "private.key"), "abcdef");
        File.WriteAllText(Path.Combine(folder, "yooasset", "other.bundle"), "abcdef");
        File.WriteAllText(Path.Combine(folder, "manifest.json"), JsonSerializer.Serialize(new
        {
            version = 80, protocolVersion = 1, schemaVersion = 3,
            files = new[] { new { path = entry, size, sha256 = new string('a', 64) } }
        }));
        File.WriteAllText(Path.Combine(folder, "manifest.sig"), "fixture");
        return folder;
    }

    // 验证同一服务提供游戏和各平台资源。无参数，返回 Task，完成时已验证 GET、HEAD、范围读取和只读访问。
    [Fact]
    public async Task ServesAllChannelsWithHeadAndRangesOnGameHost()
    {
        string[] channels = ["Windows", "AndroidEtc2", "AndroidAstc", Archive];
        foreach (string channel in channels) Release(channel);
        using var host = Host(root.FullName);
        using var client = host.CreateClient();
        using var health = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        foreach (string channel in channels)
        {
            string prefix = "/" + channel + "/";
            Assert.Contains(Bundle, await client.GetStringAsync(prefix + "manifest.json"));
            Assert.Equal("fixture", await client.GetStringAsync(prefix + "manifest.sig"));
            using var request = new HttpRequestMessage(HttpMethod.Head, prefix + Bundle);
            using var head = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, head.StatusCode);
            Assert.Equal(6L, head.Content.Headers.ContentLength);
            Assert.Empty(await head.Content.ReadAsByteArrayAsync());
            using var partial = new HttpRequestMessage(HttpMethod.Get, prefix + Bundle);
            partial.Headers.Range = new RangeHeaderValue(2, 4);
            using var result = await client.SendAsync(partial);
            Assert.Equal(HttpStatusCode.PartialContent, result.StatusCode);
            Assert.Equal("cde", await result.Content.ReadAsStringAsync());
            using var write = await client.PostAsync(prefix + Bundle, null);
            Assert.Equal(HttpStatusCode.MethodNotAllowed, write.StatusCode);
        }
    }

    // 无参数，返回 Task，验证大文件下载未读完时另一客户端仍能检查版本、读取双端清单并续传同一文件。
    [Fact]
    public async Task OpenTransferAllowsAnotherClientToCheckAndResume()
    {
        const int size = 2 * 1024 * 1024;
        const string path = "/Windows/" + Bundle;
        Release("Windows", size: size);
        Release("AndroidEtc2");
        using var host = Host(root.FullName);
        using var first = host.CreateClient();
        using var second = host.CreateClient();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var token = deadline.Token;
        using var download = await first.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, token);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        using var version = JsonDocument.Parse(await second.GetStringAsync("/api/entry/version", token));
        Assert.Equal(JsonValueKind.String, version.RootElement.GetProperty("minimumAppVersion").ValueKind);
        foreach (string prefix in new[] { "/Windows/", "/AndroidEtc2/" })
        {
            Assert.Contains(Bundle, await second.GetStringAsync(prefix + "manifest.json", token));
            Assert.Equal("fixture", await second.GetStringAsync(prefix + "manifest.sig", token));
        }
        using var resume = new HttpRequestMessage(HttpMethod.Get, path);
        resume.Headers.Range = new RangeHeaderValue(3, 8);
        using var partial = await second.SendAsync(resume, token);
        Assert.Equal(HttpStatusCode.PartialContent, partial.StatusCode);
        Assert.Equal("defxxx", await partial.Content.ReadAsStringAsync(token));
        Assert.Equal(size, (await download.Content.ReadAsByteArrayAsync(token)).Length);
    }

    // 验证双端共享归档 ID 时仍各自读到本端载荷。无参数，返回 Task，覆盖只保留历史资源的平台和旧根路由。
    [Fact]
    public async Task SharedArchiveIdUsesIndependentPlatformFilesAndAllowsHistoryOnly()
    {
        Release("Windows");
        var variants = new Dictionary<string, string>
        {
            ["Windows/"] = "winold", ["AndroidEtc2/"] = "andetc", ["AndroidAstc/"] = "andast", [""] = "legacy"
        };
        foreach (var (prefix, content) in variants)
            File.WriteAllText(Path.Combine(Release(prefix + Archive), Bundle), content);
        using var host = Host(root.FullName);
        using var client = host.CreateClient();
        foreach (var (prefix, content) in variants)
        {
            string path = "/" + prefix + Archive + "/";
            Assert.Equal(content, await client.GetStringAsync(path + Bundle));
            Assert.Equal("fixture", await client.GetStringAsync(path + "manifest.sig"));
        }
        Assert.Equal("abcdef", await client.GetStringAsync("/Windows/" + Bundle));
        using var absent = await client.GetAsync("/AndroidAstc/manifest.json");
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
    }

    // 检查历史表现归档及断点续传。无参数，返回 Task，完成时确认回放元数据、从断点到尾部的范围及越界状态。
    [Fact]
    public async Task ReplayMetadataAndOpenEndedResumeMatchTheClient()
    {
        string folder = Release(Archive);
        string[] paths = ["ReplayIdentity.json", "yooasset/ReplayArchive/ReplayArchive.version",
            "yooasset/ReplayArchive/ReplayArchive_foundation-80.bytes", "yooasset/ReplayArchive/ReplayArchive_foundation-80.hash"];
        Directory.CreateDirectory(Path.Combine(folder, "yooasset", "ReplayArchive"));
        foreach (string name in paths) File.WriteAllText(Path.Combine(folder, name), "abcdef");
        File.WriteAllText(Path.Combine(folder, "manifest.json"), JsonSerializer.Serialize(new
        {
            version = 80, protocolVersion = 1, schemaVersion = 3,
            files = paths.Select(path => new { path, size = 6, sha256 = new string('a', 64) })
        }));
        using var host = Host(root.FullName);
        using var client = host.CreateClient();
        foreach (string name in paths) Assert.Equal("abcdef", await client.GetStringAsync("/" + Archive + "/" + name));
        using var resume = new HttpRequestMessage(HttpMethod.Get, "/" + Archive + "/" + paths[2]);
        resume.Headers.Range = new RangeHeaderValue(3, null);
        using var response = await client.SendAsync(resume);
        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal("bytes 3-5/6", response.Content.Headers.ContentRange?.ToString());
        Assert.Equal("def", await response.Content.ReadAsStringAsync());
        using var invalid = new HttpRequestMessage(HttpMethod.Get, "/" + Archive + "/" + paths[2]);
        invalid.Headers.Range = new RangeHeaderValue(7, null);
        using var rejected = await client.SendAsync(invalid);
        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, rejected.StatusCode);
    }

    // 检查启动后替换载荷的情况。无参数，返回 Task，验证长度改变和支持符号链接的平台上同长度链接都不可读取。
    [Fact]
    public async Task ChangedFilesAreRecheckedBeforeDownload()
    {
        string path = Path.Combine(Release("Windows"), Bundle);
        using var host = Host(root.FullName);
        using var client = host.CreateClient();
        Assert.Equal("abcdef", await client.GetStringAsync("/Windows/" + Bundle));
        File.WriteAllText(path, "changed");
        using var changed = await client.GetAsync("/Windows/" + Bundle);
        Assert.Equal(HttpStatusCode.NotFound, changed.StatusCode);
        File.Delete(path);
        try { File.CreateSymbolicLink(path, Path.Combine(root.FullName, "private.key")); }
        catch (UnauthorizedAccessException) when (OperatingSystem.IsWindows()) { return; }
        using var linked = await client.GetAsync("/Windows/" + Bundle);
        Assert.Equal(HttpStatusCode.NotFound, linked.StatusCode);
    }

    // 检查发布目录边界。无参数，返回 void，确保相对路径与程序安装目录无法挂载。
    [Fact]
    public void RequiresASeparateAbsolutePublicationRoot()
    {
        foreach (string invalid in new[] { "relative", AppContext.BaseDirectory })
        {
            using var host = Host(invalid);
            Assert.Throws<InvalidDataException>(() => host.CreateClient());
        }
    }

    // 验证发布目录不是任意文件服务器。无参数，返回 Task，完成时已检查未声明内容、错误大小写与无效归档均不可读。
    [Fact]
    public async Task OnlyServesExactPublishedNames()
    {
        string folder = Release("Windows");
        File.WriteAllText(Path.Combine(folder, "private.key"), "test");
        File.WriteAllText(Path.Combine(folder, "yooasset", "Foundation", "extra.bundle"), "test");
        Release("archives/not-an-id");
        using var host = Host(root.FullName);
        using var client = host.CreateClient();
        foreach (string path in new[] { "/Windows/", "/Windows/private.key", "/Windows/yooasset/Foundation/extra.bundle",
            "/windows/manifest.json", "/Windows/manifest.json/", "/archives/not-an-id/manifest.json",
            "/Windows/yooasset/%2e%2e%2fprivate.key", "/Windows/manifest.sig:stream" })
        {
            using var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
    }

    // 检查未配置时不挂载资源路由。无参数，返回 Task，完成时确认资源关闭且原服务仍可用。
    [Fact]
    public async Task NoRootLeavesDeliveryOff()
    {
        using var host = Host(null);
        using var client = host.CreateClient();
        using var response = await client.GetAsync("/Windows/manifest.json");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var health = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    // 验证清单无法暴露目录外文件或配置。entry 为不允许的清单条目。返回 void，启动时应明确拒绝。
    [Theory]
    [InlineData("../private.key")]
    [InlineData("appsettings.json")]
    [InlineData("yooasset/Foundation/private.key")]
    [InlineData("yooasset/Foundation/../other.bundle")]
    public void UnsafeManifestFailsAtStartup(string entry)
    {
        Release("Windows", entry);
        using var host = Host(root.FullName);
        Assert.Throws<InvalidDataException>(() => host.CreateClient());
    }

    // 清理当前测试独占的临时目录。无参数，返回 void。
    public void Dispose() => root.Delete(recursive: true);
}
