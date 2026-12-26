using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Shared.Updates;
using static AstralOath.Server.Content.ContentDelivery;

namespace AstralOath.Server.Content;

// 仅在启动和指针切换时构造。发布工具负责完整载荷哈希校验，服务器独立确认受信清单、规则和母包身份。
internal sealed record OnlineRelease(int Version, OnlineRelease.Compatibility Contract, IReadOnlyDictionary<string, PublishedFile> Files)
{
    internal sealed record Compatibility(string App, string Archive, string Windows, string Android);
    private static readonly Regex Id = new(@"\A[0-9a-f]{32}\z", RegexOptions.CultureInvariant);

    internal static byte[] Read(string path, int maxBytes)
    {
        ContentPathGuard.Check(Path.GetPathRoot(path)!, path);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (stream.Length < 1 || stream.Length > maxBytes) throw new InvalidDataException("Invalid release metadata length.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    internal static RSAParameters PublicKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) || !Path.IsPathFullyQualified(key))
            throw new InvalidDataException("Content:DeliveryKey must be an absolute public key path.");
        using var document = JsonDocument.Parse(Read(Path.GetFullPath(key), 16384));
        return new RSAParameters
        {
            Modulus = document.RootElement.GetProperty("modulus").GetBytesFromBase64(),
            Exponent = document.RootElement.GetProperty("exponent").GetBytesFromBase64()
        };
    }

    internal static OnlineRelease Load(string state, int selected, RSAParameters key, Compatibility? expected, CancellationToken token)
    {
        string dir = selected == 0 ? state : Path.Combine(state, "Releases", $"R{selected}");
        string root = Path.Combine(dir, "Content");
        using var document = JsonDocument.Parse(Read(Path.Combine(dir, "Delivery.json"), 4 * 1024 * 1024));
        var receipt = document.RootElement;
        int version = receipt.GetProperty("contentVersion").GetInt32();
        string archive = receipt.GetProperty("archiveId").GetString() ?? "";
        string app = receipt.GetProperty("appVersion").GetString() ?? "";
        var platforms = receipt.GetProperty("platforms");
        if (receipt.GetProperty("formatVersion").GetInt32() != 1 || version < 1 || selected != 0 && version != selected ||
            !Id.IsMatch(archive) || string.IsNullOrWhiteSpace(app) || platforms.GetArrayLength() != 2)
            throw new InvalidDataException("Invalid dual-platform receipt.");

        var files = new Dictionary<string, PublishedFile>(StringComparer.Ordinal);
        using var rsa = RSA.Create();
        rsa.ImportParameters(key);
        if (rsa.KeySize < 2048) throw new InvalidDataException("Invalid delivery key size.");
        var contract = new Compatibility(app, archive, LoadPlatform("Windows", "StandaloneWindows64", "x64"),
            LoadPlatform("AndroidEtc2", "Android", "ARM64"));
        if (contract.Windows == contract.Android || expected != null && contract != expected ||
            files.Count != receipt.GetProperty("fileCount").GetInt32() ||
            files.Values.Sum(f => f.Size) != receipt.GetProperty("totalBytes").GetInt64())
            throw new InvalidDataException("Incompatible or incomplete dual-platform release.");
        return new OnlineRelease(version, contract, files);

        string LoadPlatform(string name, string native, string architecture)
        {
            token.ThrowIfCancellationRequested();
            string folder = Path.Combine(root, name);
            string prefix = "/" + name + "/";
            byte[] raw = Read(Path.Combine(folder, "manifest.json"), 1024 * 1024);
            byte[] signature = Read(Path.Combine(folder, "manifest.sig"), 8192);
            if (!rsa.VerifyData(raw, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new InvalidDataException("Invalid release signature.");
            using var manifest = JsonDocument.Parse(raw);
            var info = manifest.RootElement;
            if (info.GetProperty("version").GetInt32() != version || info.GetProperty("schemaVersion").GetInt32() != 3 ||
                info.GetProperty("protocolVersion").GetInt32() != 1)
                throw new InvalidDataException("Wrong manifest version.");
            IndexRelease(root, name, files, info, token);
            var identity = info.GetProperty("files").EnumerateArray()
                .Single(file => file.GetProperty("path").GetString() == "ReplayIdentity.json");
            byte[] bytes = Read(Path.Combine(folder, "ReplayIdentity.json"), 1024 * 1024);
            if (Convert.ToHexStringLower(SHA256.HashData(bytes)) != identity.GetProperty("sha256").GetString())
                throw new InvalidDataException("Invalid replay identity hash.");
            using var replay = JsonDocument.Parse(bytes);
            var id = replay.RootElement;
            string baseline = id.GetProperty("baselineId").GetString() ?? "";
            var platform = platforms.EnumerateArray().Single(row => row.GetProperty("name").GetString() == name);
            if (!Id.IsMatch(baseline) || id.GetProperty("platform").GetString() != native ||
                id.GetProperty("architecture").GetString() != architecture || id.GetProperty("archiveId").GetString() != archive ||
                id.GetProperty("presentationPackage").GetString() != "Foundation" || id.GetProperty("presentationContract").GetInt32() != 2 ||
                id.GetProperty("packageVersion").GetString() != $"foundation-{version}" ||
                platform.GetProperty("baselineId").GetString() != baseline ||
                platform.GetProperty("fileCount").GetInt32() != info.GetProperty("files").GetArrayLength() + 2 ||
                platform.GetProperty("totalBytes").GetInt64() != files.Where(p => p.Key.StartsWith(prefix, StringComparison.Ordinal)).Sum(p => p.Value.Size))
                throw new InvalidDataException("Unexpected platform or release identity.");
            // 保留已验证的原始字节，避免切换期间元数据被二次读取为不同内容。
            Pin("manifest.json", raw);
            Pin("manifest.sig", signature);
            Pin("ReplayIdentity.json", bytes);
            return baseline;

            void Pin(string path, byte[] metadata)
            {
                var file = files[prefix + path];
                if (metadata.Length != file.Size) throw new InvalidDataException("Release metadata changed during validation.");
                files[prefix + path] = file with { Metadata = metadata };
            }
        }
    }
}
