#:package AssetsTools.NET@3.0.6
#:property PublishAot=false
// 仅在 .NET 10 打包机运行。由 AssetsTools.NET 按包内类型树读取 Texture2D，不依赖 Unity 进程或另装类型库。
using AssetsTools.NET.Extra;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

try
{
    var previous = Index(args[0]);
    var current = Index(args[1]);
    var old = Textures(args[0], previous, current);
    var next = Textures(args[1], current, previous);
    var changes = next.Where(x => old.TryGetValue(x.Key, out var prior) && prior.Format != x.Value.Format).ToArray();
    if (changes.Length == 0)
    {
        Console.WriteLine($"Android 纹理检查通过，本次变更包中共 {next.Count} 张纹理。");
        return 0;
    }

    var bundles = changes.DistinctBy(x => x.Key.Bundle).ToArray();
    Console.Error.WriteLine($"{changes.Length} 张纹理格式变化，涉及 {bundles.Length} 个资源包，{bundles.Sum(x => x.Value.Size)} 字节。请核对 Android 子目标与贴图导入设置。");
    foreach (var (key, tex) in bundles.Take(10))
        Console.Error.WriteLine($"{key.Bundle} / {tex.Name}  TextureFormat {old[key].Format} → {tex.Format}");
    return 2;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static Dictionary<string, Entry> Index(string root)
{
    using var file = File.OpenRead(Path.Combine(root, "manifest.json"));
    var manifest = JsonSerializer.Deserialize<Manifest>(file);
    if (manifest?.schemaVersion != 3) throw new InvalidDataException("不支持的资源清单版本。");
    var rows = manifest.files.Where(x => x.path.EndsWith(".bundle", StringComparison.Ordinal))
        .ToDictionary(x => x.path, StringComparer.Ordinal);
    if (rows.Count == 0 || rows.Keys.Any(path => !Regex.IsMatch(path, @"\Ayooasset/Foundation/[a-f0-9]{32}\.bundle\z")))
        throw new InvalidDataException("资源包清单为空或路径有误。");
    return rows;
}

// 已验签的相同文件无需再读。仅比较同名 bundle 中同一对象的格式，新增、删除或像素变化不影响发布。
static Dictionary<(string Bundle, long Id), Texture> Textures(string root, Dictionary<string, Entry> entries, Dictionary<string, Entry> other)
{
    var result = new Dictionary<(string, long), Texture>();
    foreach (var (relative, entry) in entries)
    {
        if (other.TryGetValue(relative, out var same) && entry == same) continue;
        var manager = new AssetsManager();
        try
        {
            using var stream = File.OpenRead(Path.Combine(root, relative));
            if (stream.Length != entry.size || !Convert.ToHexString(SHA256.HashData(stream)).Equals(entry.sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("资源包与签名清单不符。");
            stream.Position = 0;
            var bundle = manager.LoadBundleFile(stream, true);
            var assets = manager.LoadAssetsFileFromBundle(bundle, 0, false);
            var asset = assets.file.GetAssetsOfType(AssetClassID.AssetBundle).Single();
            var name = manager.GetBaseField(assets, asset)["m_Name"].AsString;
            foreach (var info in assets.file.GetAssetsOfType(AssetClassID.Texture2D))
            {
                var texture = manager.GetBaseField(assets, info);
                result.Add((name, info.PathId), new Texture(texture["m_Name"].AsString, texture["m_TextureFormat"].AsInt, entry.size));
            }
        }
        catch (Exception error)
        {
            throw new InvalidDataException($"{relative} {error.Message}", error);
        }
        finally { manager.UnloadAll(); }
    }
    return result;
}

record Manifest(int schemaVersion, Entry[] files);
record Entry(string path, long size, string sha256);
record Texture(string Name, int Format, long Size);
