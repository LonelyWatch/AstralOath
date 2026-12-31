using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using AstralOath.Shared.Updates;

internal static class Program
{
    private const int MaxSourceSize = 320 * 1024 * 1024;
    private const int MaxFileSize = 128 * 1024 * 1024;
    private sealed record Pair(string source, string target);

    // 读取经过格式检查的包，按需扩容并复用缓冲区。path 为 string 包路径，maximum 为 int 大小上限，buffer 为 ref byte[] 缓冲区，
    // 返回 ReadOnlySpan<byte> 实际有效的字节，不保留文件句柄。
    private static ReadOnlySpan<byte> Read(string path, int maximum, ref byte[] buffer)
    {
        using var file = File.OpenRead(path);
        if (file.Length < 1 || file.Length > maximum) throw new InvalidDataException("Bundle size out of range: " + path);
        int size = (int)file.Length;
        if (buffer.Length < size) buffer = GC.AllocateUninitializedArray<byte>(Math.Min(maximum,
            (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)size)));
        file.ReadExactly(buffer.AsSpan(0, size));
        return buffer.AsSpan(0, size);
    }

    // 校验文件路径与命名，返回 string 绝对路径。path 为 string 输入路径。
    private static string BundlePath(string path)
    {
        if (string.IsNullOrEmpty(path) || !Path.IsPathFullyQualified(path) ||
            !Regex.IsMatch(Path.GetFileName(path), @"\A[0-9a-f]{32}\.bundle\z"))
            throw new InvalidDataException("Expected an absolute path ending in 32 lowercase hex digits and .bundle.");
        return Path.GetFullPath(path);
    }

    // 生成候选补丁并用客户端相同的解码器核验，成功后移入输出文件名。path 为 string 新补丁路径，
    // plan 为 DeltaEncoder.Plan 选中的指令表，target 为 byte[] 目标缓冲区，length 为 int 有效长度。无返回值。
    private static void Save(string path, DeltaEncoder.Plan plan, byte[] target, int length)
    {
        string temporary = path + ".part";
        bool owned = false;
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                owned = true;
                DeltaEncoder.Write(file, plan, target.AsSpan(0, length));
                if (file.Length != plan.Size) throw new InvalidDataException("Encoded size mismatch.");
                file.Position = 0;
                using var source = File.OpenRead(plan.Source);
                using var check = new VerifyStream(target, length);
                BundleDelta.Apply(source, file, check, length, CancellationToken.None);
                if (check.Verified != length) throw new InvalidDataException("Decoded size mismatch.");
            }
            File.Move(temporary, path);
        }
        catch
        {
            if (owned) File.Delete(temporary);
            throw;
        }
    }

    // 处理输入列表。args 为 string[]，依次为配对 JSON 路径及独立空输出目录。
    // 返回 int 退出码，0 为全部候选处理完成，非 0 时调用方必须丢弃本轮输出。
    public static int Main(string[] args)
    {
        try
        {
            var elapsed = Stopwatch.StartNew();
            if (args.Length != 2) throw new ArgumentException("Usage: BundleDelta <pairs.json> <outputDir>");
            using var input = File.OpenRead(args[0]);
            if (input.Length > 32 * 1024 * 1024) throw new InvalidDataException("Pair list too large.");
            var pairs = JsonSerializer.Deserialize<Pair[]>(input, new JsonSerializerOptions
            {
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
                AllowDuplicateProperties = false
            }) ?? throw new InvalidDataException("Expected an array of source/target pairs.");
            var groups = pairs.Select(p => new Pair(BundlePath(p?.source), BundlePath(p?.target)))
                .Distinct().GroupBy(p => Path.GetFileName(p.target), StringComparer.Ordinal)
                .OrderBy(g => g.First().source, StringComparer.Ordinal).ThenBy(g => g.Key, StringComparer.Ordinal).ToArray();
            var folder = Directory.CreateDirectory(args[1]);
            if (folder.EnumerateFileSystemInfos().Any()) throw new InvalidDataException("Expected an empty output directory.");

            byte[] original = [], target = [];
            long considered = 0, retained = 0, written = 0;
            int count = 0, sourceLength = 0;
            string previous = null;
            var encoder = new DeltaEncoder();
            foreach (var group in groups)
            {
                var targetPath = group.Select(p => p.target).Distinct(StringComparer.Ordinal).Single();
                var bytes = Read(targetPath, MaxFileSize, ref target);
                considered += bytes.Length;
                int limit = bytes.Length - Math.Max(1024, bytes.Length / 20 + 1);
                DeltaEncoder.Plan best = null;
                foreach (var pair in group.OrderBy(p => p.source, StringComparer.Ordinal))
                {
                    // 拆分大旧包时，连续的多个新包共用一份源缓冲和索引。落盘后仍逐个重读旧包复验。
                    if (previous != pair.source)
                    {
                        sourceLength = Read(pair.source, MaxSourceSize, ref original).Length;
                        previous = pair.source;
                    }
                    var plan = encoder.MakePlan(pair.source, original.AsSpan(0, sourceLength), bytes, limit);
                    if (plan == null) continue;
                    best = plan;
                    limit = plan.Size - 1;
                }
                if (best == null) continue;
                string file = "Delta_" + Path.GetFileNameWithoutExtension(best.Source) + "_" +
                    Path.GetFileNameWithoutExtension(group.Key) + ".bytes";
                Save(Path.Combine(folder.FullName, file), best, target, bytes.Length);
                retained += bytes.Length;
                written += best.Size;
                count++;
            }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                pairs = pairs.Length, targets = groups.Length, kept = count, verified = count, targetBytes = considered,
                patchedTargetBytes = retained, deltaBytes = written, savedBytes = retained - written,
                elapsedMs = elapsed.ElapsedMilliseconds
            }));
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("BundleDelta: " + error.Message);
            return 1;
        }
    }

    // 解码器只调用 Write，按片段直接比对目标数组，避免再分配一个还原整包。
    private sealed class VerifyStream : MemoryStream
    {
        private readonly ReadOnlyMemory<byte> expected;
        internal int Verified { get; private set; }

        // 记录期望内容，target 为 byte[] 缓冲区，length 为 int 有效长度。构造函数无返回值。
        internal VerifyStream(byte[] target, int length) => expected = target.AsMemory(0, length);

        // 复核还原片段。buffer 为 byte[] 已解码内容，offset、count 为 int 片段开头和长度。无返回值。
        public override void Write(byte[] buffer, int offset, int count)
        {
            if (count > expected.Length - Verified ||
                !buffer.AsSpan(offset, count).SequenceEqual(expected.Span.Slice(Verified, count)))
                throw new InvalidDataException("Decoded content differs from the target bundle.");
            Verified += count;
        }
    }
}
