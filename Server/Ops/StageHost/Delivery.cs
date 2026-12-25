using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using AstralOath.Shared.Updates;

namespace AstralOath.Ops;

internal static partial class Program
{
    // trust（string）为程序包发行公钥路径，ct（CancellationToken）控制退出。返回 Task，等到末尾回执到达才开始完整检查。
    private static async Task WaitForDelivery(string trust, CancellationToken ct)
    {
        step = "等待注册邮箱和双端资源交付";
        Directory.CreateDirectory(ContentPathGuard.Check(State, Path.Combine(State, "Content")));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromHours(24));
        Console.WriteLine($"请在 {State} 放入 Smtp.json 和 Content 下的 Windows、AndroidEtc2，最后放入 Delivery.json。");
        Console.WriteLine("请保留此窗口，等待最多 24 小时，按 Esc 取消。");
        while (!DeliveryReady("Smtp.json") || !DeliveryReady("Delivery.json"))
        {
            if (!Console.IsInputRedirected && Console.KeyAvailable && Console.ReadKey(true).Key == ConsoleKey.Escape)
                throw new OperationCanceledException();
            await Task.Delay(TimeSpan.FromSeconds(2), timeout.Token);
        }
        await CheckDelivery(State, trust, timeout.Token);
    }

    // name（string）为约定的文件名。返回 bool，文件已到达且复制进程已经关闭写入句柄时为真。
    private static bool DeliveryReady(string name)
    {
        string path = ContentPathGuard.Check(State, Path.Combine(State, name));
        try
        {
            using var file = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return file.Length > 0;
        }
        catch (IOException) { return false; }
    }

    // root（string）是受控目录，relative（string）为相对文件名，limit（int）为字节上限。返回 byte[]，仅用于小文件。
    private static byte[] ReadDeliveryFile(string root, string relative, int limit = 1048576)
    {
        string path = ContentPathGuard.Check(root, Path.Combine(root, relative));
        using var input = File.OpenRead(path);
        if (input.Length <= 0 || input.Length > limit) throw new InvalidDataException();
        byte[] data = new byte[(int)input.Length];
        input.ReadExactly(data);
        return data;
    }

    // dir（string）是交付目录，trust（string）为独立公钥，ct（CancellationToken）传递取消。返回 Task，不使用回执中的文件路径或摘要作为信任依据。
    private static async Task CheckDelivery(string dir, string trust, CancellationToken ct)
    {
        step = "读取发行公钥和资源交付回执";
        using var key = JsonDocument.Parse(File.ReadAllBytes(trust));
        using var rsa = RSA.Create();
        rsa.ImportParameters(new RSAParameters
        {
            Modulus = key.RootElement.GetProperty("modulus").GetBytesFromBase64(),
            Exponent = key.RootElement.GetProperty("exponent").GetBytesFromBase64()
        });
        if (rsa.KeySize < 2048) throw new InvalidDataException();
        using var delivery = JsonDocument.Parse(ReadDeliveryFile(dir, "Delivery.json", 4 * 1048576));
        var receipt = delivery.RootElement;
        int version = receipt.GetProperty("contentVersion").GetInt32();
        string archive = receipt.GetProperty("archiveId").GetString() ?? "";
        const string hexId = @"\A[a-f0-9]{32}\z";
        if (receipt.GetProperty("formatVersion").GetInt32() != 1 || version < 1 || !Regex.IsMatch(archive, hexId))
            throw new InvalidDataException();

        int count = 0;
        var baselines = new HashSet<string>();
        foreach (var (name, native) in new[] { ("Windows", "StandaloneWindows64"), ("AndroidEtc2", "Android") })
        {
            ct.ThrowIfCancellationRequested();
            step = $"验证 {name} 发行清单与签名";
            Console.WriteLine(step);
            string folder = ContentPathGuard.Check(dir, Path.Combine(dir, "Content", name));
            var raw = ReadDeliveryFile(folder, "manifest.json");
            var signature = ReadDeliveryFile(folder, "manifest.sig", rsa.KeySize / 8);
            if (!rsa.VerifyData(raw, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1))
                throw new InvalidDataException();
            using var manifest = JsonDocument.Parse(raw);
            var info = manifest.RootElement;
            var files = info.GetProperty("files");
            if (info.GetProperty("version").GetInt32() != version || info.GetProperty("schemaVersion").GetInt32() != 3 ||
                info.GetProperty("protocolVersion").GetInt32() != 1 || files.GetArrayLength() is < 1 or > 4096)
                throw new InvalidDataException();
            count += 2;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in files.EnumerateArray())
            {
                ct.ThrowIfCancellationRequested();
                string path = entry.GetProperty("path").GetString() ?? "";
                long size = entry.GetProperty("size").GetInt64();
                if (!Regex.IsMatch(path, @"\A(?:ReplayIdentity\.json|yooasset/(?:Foundation|ReplayArchive)/[A-Za-z0-9_][A-Za-z0-9_-]{0,119}\.(?:bundle|version|bytes|hash))\z") ||
                    !names.Add(path) || size is < 0 or > 8589934592L) throw new InvalidDataException();
                step = $"核对 {name}/{path} 长度与哈希";
                string source = ContentPathGuard.Check(dir, Path.Combine(folder, path));
                await using var stream = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 131072,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                if (stream.Length != size || Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct)) != entry.GetProperty("sha256").GetString())
                    throw new InvalidDataException();
                count++;
            }
            step = $"核对 {name} 归档、平台与母包";
            if (!names.Contains("ReplayIdentity.json")) throw new InvalidDataException();
            using var identity = JsonDocument.Parse(ReadDeliveryFile(folder, "ReplayIdentity.json"));
            var id = identity.RootElement;
            var baseline = id.GetProperty("baselineId").GetString() ?? "";
            if (id.GetProperty("platform").GetString() != native || id.GetProperty("archiveId").GetString() != archive ||
                id.GetProperty("packageVersion").GetString() != $"foundation-{version}" ||
                !Regex.IsMatch(baseline, hexId) || !baselines.Add(baseline)) throw new InvalidDataException();
        }
        step = "核对交付文件总数";
        if (receipt.GetProperty("fileCount").GetInt32() != count) throw new InvalidDataException();
        Console.WriteLine($"双端资源校验完成，共 {count} 个文件，版本 {version}。");
    }
}
