using System.Security.Cryptography;
using System.Text.Json;

namespace AstralOath.Admin;

// 运营端只嵌入登记表和中文文案。预览按需读取本机已有的 84×84 图片，不在网站或发布目录复制素材。
internal static class EquipmentPictures
{
    private const string Folder = "Assets/Game/Modules/Home/Res/Textures/Inventory/Equipment";
    private const string Route = "/api/mail/equipment-icons";
    private sealed record Use(string Icon, string Slot, string Name, int[] Levels, string[] Sets);
    private sealed record Picture(string Icon, string Slot, string Name, string Label, int[] Levels, string[] Sets);
    private sealed record Source(string? Path, string Hash);

    // 独立 PNG 无内嵌子图摘要，逐个固定工程已登记的 8 张图。更新时与客户端图册及回归一起核对。
    private static readonly Dictionary<string,string> ProjectHashes = new(StringComparer.Ordinal)
    {
        ["IcoEWeapoInse0063BDB"] = "66C26A3C5AD952B1067DBC763CD7ACBE0AAF056B193728383B52A6339560251C",
        ["IconEqArmorArena026"] = "28F137BAD3B0B76623417DAD68EBAF26E6835538F7F41FC2D632E20C16F8E8BF",
        ["IconEqBootArena026"] = "65C1C089401CE94B9EAD51F9EE7110AE5964B72460E465ED78BF178EEE332892",
        ["IconEqHelmetArena026"] = "608325A9FE3DDE7469D660A358751A3BE6E9A2ED6BC319FBEDC483716EBA7D09",
        ["IconEqNeckArena026"] = "F024699296FB5FF24DFEA2C0E216E5DA341750A7A67743E04BB8A23E1A48ADD6",
        ["IconEqRingArena026"] = "70E97242A7006680E31877C7263C26B3814952379B2D52C1B50D6F1C12BD406E",
        ["IconEqWeaponArena026"] = "85A921B3757770EDB07A0035F1480D18FA96EE63EAAE3860A23D7DC6CE09525D",
        ["IconEqWeaponOrb001"] = "9DE810C87C47B08021A030418F7642D8D965D7AF331ED1F9CE6033FD893D0600"
    };

    // app（WebApplication）已安装管理会话校验。返回 void，目录和图片均走受保护的 /api 路由。
    internal static void Map(WebApplication app)
    {
        using var cards = Embedded("AstralOath.MailGearArt");
        var art = cards.RootElement;
        if (art.GetProperty("schema").GetInt32() != 1 || art.GetProperty("source").GetString() != "SevenEpicRaw/item")
            throw new InvalidDataException("Unexpected equipment picture catalog.");
        var catalog = Labels(art);
        string? repository = ProjectDirectory();
        string? project = repository == null ? null : Path.Combine(repository,Folder);
        string? raw = SourceDirectory(repository);
        var files = new Dictionary<string,Source>(StringComparer.Ordinal);
        foreach (var item in catalog)
        {
            string key = item.Icon;
            if (key.Length is 0 or > 64 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'))
                throw new InvalidDataException("Unexpected equipment picture key.");
            bool embedded = art.GetProperty("sources").TryGetProperty(key,out var digest);
            string? directory = embedded ? raw : project;
            string? hash = embedded ? digest.GetString() : ProjectHashes.GetValueOrDefault(key);
            if (string.IsNullOrWhiteSpace(hash)) continue;
            files.Add(key,new(directory == null ? null : Path.Combine(directory,key + ".png"),hash));
        }
        app.MapGet(Route,() => Results.Json(catalog));
        app.MapGet(Route + "/{icon}",async (string icon,CancellationToken ct) =>
        {
            if (!files.TryGetValue(icon,out var file) || file.Path == null) return Results.NotFound();
            var bytes = await ReadVerified(file.Path,file.Hash,ct);
            return bytes == null ? Results.NotFound() : Results.Bytes(bytes,"image/png");
        });
    }

    // name（string）为编译时资源名。返回 JsonDocument，由调用者释放。
    private static JsonDocument Embedded(string name)
    {
        using var stream = typeof(EquipmentPictures).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException(name);
        return JsonDocument.Parse(stream);
    }

    // 无参数。返回 string?，从本机构建路径向上查找拥有客户端图册的主工程，没有工程时仅提供目录。
    internal static string? ProjectDirectory()
    {
        for (var local = new DirectoryInfo(AppContext.BaseDirectory); local != null; local = local.Parent)
            if (File.Exists(Path.Combine(local.FullName,Folder,"GearCards.gearart")))
                return local.FullName;
        return null;
    }

    // repository（string?）为本机工程目录。返回 string?，沿用 Unity 导入器的来源配置，缺失时仅保留文字。
    private static string? SourceDirectory(string? repository)
    {
        using var origins = Embedded("AstralOath.SourceOrigins");
        var config = origins.RootElement;
        string? root = Environment.GetEnvironmentVariable(config.GetProperty("environment").GetString()!);
        if (string.IsNullOrWhiteSpace(root) && repository != null)
        {
            var hint = Path.Combine(repository,".artifacts","GearCards","SourceRoot.txt");
            try
            {
                if (new FileInfo(hint) is {Exists:true, Length:<4096}) root = File.ReadAllText(hint).Trim();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
        }
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\") ||
            root.StartsWith("//",StringComparison.Ordinal) || root.Contains('\0')) return null;
        string relative = config.GetProperty("origins").EnumerateArray()
            .Single(row => row.GetProperty("id").GetString() == "SevenEpicRaw").GetProperty("relativeDirectory").GetString()!;
        var parts = relative.Split('/');
        foreach (string segment in parts)
        {
            string folder = Uri.UnescapeDataString(segment);
            if (folder is "" or "." or ".." || folder.IndexOfAny(['/', '\\', ':', '\0']) >= 0 ||
                Uri.EscapeDataString(folder) != segment) throw new InvalidDataException("Invalid equipment source folder.");
            root = Path.Combine(root,folder);
        }
        return Path.Combine(root,"item");
    }

    // art（JsonElement）为客户端装备图册。返回 Picture[]，同图复用时保留原始等级与套装组合。
    private static Picture[] Labels(JsonElement art)
    {
        using var language = Embedded("AstralOath.GearLabels");
        var labels = language.RootElement.GetProperty("rows").EnumerateArray()
            .Where(row => row.GetProperty("key").GetString()!.StartsWith("home.gear.",StringComparison.Ordinal))
            .ToDictionary(row => row.GetProperty("key").GetString()!["home.gear.".Length..],row => row.GetProperty("text").GetString()!);
        var uses = new List<Use>();
        foreach (var group in art.GetProperty("groups").EnumerateArray())
        {
            var levels = group.GetProperty("levels").Deserialize<int[]>()!;
            var sets = group.TryGetProperty("sets",out var ids) ? ids.Deserialize<string[]>()! : [];
            foreach (var slot in group.GetProperty("slots").EnumerateObject())
            {
                var id = group.GetProperty("texts").GetProperty(slot.Name).GetString();
                uses.Add(new(slot.Value.GetString()!,slot.Name,labels[$"item.{id}.name"],levels,sets));
            }
        }
        foreach (var row in art.GetProperty("templates").EnumerateArray().Concat(art.GetProperty("overrides").EnumerateArray()))
        {
            if (!row.TryGetProperty("icon",out var icon)) continue;
            string slot = row.GetProperty("slot").GetString()!;
            string name = row.TryGetProperty("textId",out var textId) ? labels[$"item.{textId.GetString()}.name"]
                : row.TryGetProperty("templateId",out var template) && template.GetString()!.StartsWith("training_",StringComparison.Ordinal)
                    ? string.Format(labels["title"],labels[slot]) : labels[slot];
            uses.Add(new(icon.GetString()!,slot,name,[row.GetProperty("level").GetInt32()],[row.GetProperty("setId").GetString()!]));
        }
        return uses.GroupBy(item => (item.Icon,item.Slot)).Select(group =>
        {
            var name = group.MaxBy(item => item.Levels.Max())!.Name;
            var matches = group.OrderByDescending(item => item.Levels.Max()).Select(item =>
                (item.Name == name ? "" : item.Name + " ") + string.Join("、",item.Levels) + "级 " +
                (item.Sets.Length == 0 ? "通用" : string.Join("、",item.Sets.Select(set => labels[set+"Set"]))));
            string label = $"{name} · {labels[group.Key.Slot]} · {string.Join(" / ",matches)}";
            return new Picture(group.Key.Icon,group.Key.Slot,name,label,
                group.SelectMany(item => item.Levels).Distinct().Order().ToArray(),
                group.Any(item => item.Sets.Length == 0) ? [] : group.SelectMany(item => item.Sets).Distinct().ToArray());
        }).OrderBy(row => row.Slot,StringComparer.Ordinal).ThenBy(row => row.Levels[^1]).ThenBy(row => row.Icon,StringComparer.Ordinal).ToArray();
    }

    // path 与 hash（string）是白名单固定路径和登记的 SHA256，ct（CancellationToken）为请求取消令牌。
    // 返回 Task<byte[]?>，仅返回本次已校验的字节，文件缺失、变动或内容不符均视为无预览。
    internal static async Task<byte[]?> ReadVerified(string path,string hash,CancellationToken ct)
    {
        try
        {
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, true);
            long length = stream.Length;
            if (length is < 24 or > 131072) return null;
            var bytes = new byte[(int)length];
            await stream.ReadExactlyAsync(bytes,ct);
            return hash.Equals(Convert.ToHexString(SHA256.HashData(bytes)),StringComparison.OrdinalIgnoreCase) ? bytes : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}
