using System.Security.Cryptography;
using System.Text.Json;
using AstralOath.Shared.Updates;

internal static class ReplayIdentityTests
{
    // 无参数。返回 void。用独立签名夹具验证当前包身份、旧包过渡，以及归档不能冒用主包的限制。
    internal static void Run()
    {
        using var rsa = RSA.Create(2048);
        using var http = new HttpClient();
        string id = new string('a', 32);
        foreach (var (platform, architecture) in new[] { ("StandaloneWindows64", "x64"), ("Android", "ARM64") })
        {
            var baseline = new PlayerBaseline { baselineId = new string('b', 32), platform = platform, architecture = architecture };
            Verify(2, "Foundation", "Foundation", true);
            Verify(1, "ReplayArchive", "ReplayArchive", true);
            Verify(1, "Foundation", "Foundation", false);
            Verify(2, "ReplayArchive", "ReplayArchive", false);
            Verify(2, "Foundation", "ReplayArchive", false);
            Verify(3, "Foundation", "Foundation", false);
            Verify(2, "Foundation", "Foundation", false, differentMother: true);

            // contract 为 int 表现契约，package、folder 为 string 声明及实际包，valid、differentMother 为 bool 预期与母包差异。
            // 返回 void，契约或签名校验不符合预期时抛错。
            void Verify(int contract, string package, string folder, bool valid, bool differentMother = false)
            {
                DirectoryInfo root = Directory.CreateTempSubdirectory();
                try
                {
                    string release = Path.Combine(root.FullName, "releases", "83");
                    string files = Path.Combine(release, "files");
                    Directory.CreateDirectory(Path.Combine(files, "yooasset", folder));
                    var payload = new Dictionary<string, byte[]>
                    {
                        ["ReplayIdentity.json"] = JsonSerializer.SerializeToUtf8Bytes(new
                        {
                            archiveId = id, baselineId = differentMother ? new string('c', 32) : baseline.baselineId, platform, architecture,
                            presentationContract = contract, presentationPackage = package, packageVersion = "foundation-83"
                        }),
                        [$"yooasset/{folder}/{folder}.version"] = "foundation-83"u8.ToArray()
                    };
                    foreach (var item in payload) File.WriteAllBytes(Path.Combine(files, item.Key), item.Value);
                    var data = JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        version = 83, protocolVersion = 1, schemaVersion = 3,
                        files = payload.Select(p => new { path = p.Key, size = p.Value.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(p.Value)) })
                    });
                    File.WriteAllBytes(Path.Combine(release, "manifest.json"), data);
                    File.WriteAllBytes(Path.Combine(release, "manifest.sig"), rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
                    var signed = new ContentUpdater(root.FullName, http, rsa, 1, 3).GetRelease(83);
                    byte[] identity = payload["ReplayIdentity.json"];
                    if (ReplayArchiveCheck.MatchesBaseline(identity, baseline.baselineId) != !differentMother ||
                        ReplayArchiveCheck.MatchesBaseline(identity, " "))
                        throw new Exception("Replay identity baseline verification failed.");
                    ReplayArchiveInfo result;
                    try { result = ReplayArchiveCheck.ReadVerified(signed, id, baseline, default); }
                    catch (InvalidDataException) when (!valid) { return; }
                    if (!valid || result.DirectoryPath != Path.Combine(files, "yooasset", folder))
                        throw new Exception("Current presentation contract or directory mismatch.");
                    if (contract != 2) return;
                    try { ReplayArchiveCheck.ReadHistoricalVerified(signed, id, baseline, default); }
                    catch (InvalidDataException) { return; }
                    throw new Exception("Foundation cannot be mounted as historical replay assets.");
                }
                finally { root.Delete(true); }
            }
        }
    }
}
