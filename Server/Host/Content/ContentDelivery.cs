using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Shared.Updates;

namespace AstralOath.Server.Content;

internal static class ContentDelivery
{
    private static readonly string[] Platforms = ["Windows", "AndroidEtc2", "AndroidAstc"];
    private static readonly Regex ArchiveId = new(@"\A[0-9a-f]{32}\z", RegexOptions.CultureInvariant);
    private static readonly Regex Payload = new(
        @"\A(?:ReplayIdentity\.json|yooasset/(?:Foundation|ReplayArchive)/[A-Za-z0-9_-]{1,120}\.(?:bundle|version|bytes|hash))\z",
        RegexOptions.CultureInvariant);
    internal sealed record PublishedFile(string Path, long Size, byte[]? Metadata = null);

    // 在游戏服务注册可选的只读下载路由。app 提供配置和现有监听器。返回 void，缺少发布配置时不注册任何路由。
    public static void MapContentDelivery(this WebApplication app)
    {
        string? configured = app.Configuration["Content:Root"];
        bool online = !string.IsNullOrWhiteSpace(app.Configuration["Content:OnlineRoot"]);
        if (string.IsNullOrWhiteSpace(configured))
        {
            if (online) throw new InvalidDataException("Online publication requires Content:Root.");
            return;
        }
        if (!Path.IsPathFullyQualified(configured))
            throw new InvalidDataException("Content:Root must be an absolute publication directory.");
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(configured));
        string volume = Path.GetPathRoot(root)!;
        if (root == volume || !Directory.Exists(root))
            throw new InvalidDataException("Content:Root must be a dedicated publication directory.");
        ContentPathGuard.Check(volume, root);
        string prefix = root + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (string host in new[] { app.Environment.ContentRootPath, AppContext.BaseDirectory })
        {
            string server = Path.TrimEndingDirectorySeparator(Path.GetFullPath(host)) + Path.DirectorySeparatorChar;
            if (prefix.StartsWith(server, comparison) || server.StartsWith(prefix, comparison))
                throw new InvalidDataException("Content:Root must be separate from the server installation.");
        }

        Func<HttpContext, PublishedFile?> lookup;
        if (online)
        {
            var delivery = app.Services.GetRequiredService<OnlineContent>();
            delivery.Initialize(root);
            lookup = delivery.Lookup;
        }
        else
        {
            var published = StaticIndex(root);
            lookup = context => published.GetValueOrDefault(context.Request.Path.Value ?? "");
        }

        // URL 只用于精确查表。请求中的路径、大小写和归档编号都不参与物理路径拼接。
        foreach (string platform in Platforms.Append("archives"))
            app.MapMethods("/" + platform + "/{**file}", [HttpMethods.Get, HttpMethods.Head],
                (HttpContext context) => Download(context, volume, lookup(context)));
    }

    private static Dictionary<string, PublishedFile> StaticIndex(string root)
    {
        var published = new Dictionary<string, PublishedFile>(StringComparer.Ordinal);
        foreach (string platform in Platforms.Append(""))
        {
            string folder = ContentPathGuard.Check(root, Path.Combine(root, platform));
            if (!Directory.Exists(folder)) continue;
            // 允许停止发新包的平台只保留历史归档。部分部署的当前版本仍然必须拒绝。
            if (platform.Length != 0 && (File.Exists(Path.Combine(folder, "manifest.json")) ||
                File.Exists(Path.Combine(folder, "manifest.sig")) || Directory.Exists(Path.Combine(folder, "yooasset")) ||
                File.Exists(Path.Combine(folder, "ReplayIdentity.json"))))
                IndexRelease(root, platform, published);

            string archives = ContentPathGuard.Check(root, Path.Combine(folder, "archives"));
            if (!Directory.Exists(archives)) continue;
            string prefixPath = platform.Length == 0 ? "archives/" : platform + "/archives/";
            foreach (string directory in Directory.EnumerateDirectories(archives))
            {
                string id = Path.GetFileName(directory);
                if (ArchiveId.IsMatch(id)) IndexRelease(root, prefixPath + id, published);
            }
        }

        return published;
    }

    // 按静态清单建立单个发行版的索引。root 为发布根，channel 为平台或归档目录，published 接收 URL 和文件信息。
    // 返回 void，遇到目录跳转、缺失文件、大小不符或清单越界时拒绝启动。
    internal static void IndexRelease(string root, string channel, Dictionary<string, PublishedFile> published,
        JsonElement? verified = null, CancellationToken token = default)
    {
        string folder = ContentPathGuard.Check(root, Path.Combine(root, channel));
        string manifest = Include("manifest.json", null, 1024 * 1024);
        Include("manifest.sig", null, 8192);
        using var input = verified.HasValue ? null : File.OpenRead(manifest);
        using var document = input == null ? null : JsonDocument.Parse(input);
        var files = (verified ?? document!.RootElement).GetProperty("files");
        if (files.ValueKind != JsonValueKind.Array || files.GetArrayLength() is < 1 or > 4096)
            throw new InvalidDataException("Invalid release file count.");
        foreach (var file in files.EnumerateArray())
        {
            token.ThrowIfCancellationRequested();
            string? name = file.GetProperty("path").GetString();
            if (name == null || !Payload.IsMatch(name))
                throw new InvalidDataException("Unexpected release payload path.");
            Include(name, file.GetProperty("size").GetInt64(), 8L * 1024 * 1024 * 1024);
        }

        // 加入已验证的文件。name 为清单相对名，size 为声明大小，limit 为大小上限。返回 string 类型的绝对路径。
        string Include(string name, long? size, long limit)
        {
            string path = ContentPathGuard.Check(folder, Path.Combine(folder, name));
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > limit || (size.HasValue ? info.Length != size.Value : info.Length == 0) ||
                !published.TryAdd("/" + channel + "/" + name, new PublishedFile(path, info.Length)))
                throw new InvalidDataException("Missing, inconsistent or duplicate release file.");
            return path;
        }
    }

    // 通过已发布索引响应请求。context 为当前请求，volume 为路径检查起点，file 属于请求开始时选定的快照。
    // 返回 IResult，文件交给框架处理 HEAD 和 Range，未发布或发生路径替换的文件返回 404。
    private static IResult Download(HttpContext context, string volume, PublishedFile? file)
    {
        if (file == null) return Results.NotFound();
        try
        {
            string path = ContentPathGuard.Check(volume, file.Path);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length != file.Size) return Results.NotFound();
            context.Response.Headers.CacheControl = "no-cache";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            string mime = path.EndsWith(".json", StringComparison.Ordinal) ? "application/json" : "application/octet-stream";
            return file.Metadata != null
                ? Results.File(file.Metadata, mime, enableRangeProcessing: true)
                : Results.File(path, mime, enableRangeProcessing: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Results.NotFound();
        }
    }
}
