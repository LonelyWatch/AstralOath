using System.Buffers.Binary;
using System.Numerics;

internal sealed class DeltaEncoder
{
    // 复制时 offset 指向旧文件，插入时指向新文件。插入使用负长度，与线上的命令格式一致。
    internal readonly record struct Command(int Length, int Offset);
    internal sealed record Plan(string Source, int OldLength, List<Command> Commands, int Size);
    private readonly record struct Match(int Position, int Source, int Length);
    private const int MinMatch = 12;
    private const int Stride = 16;
    private const int MaxCommands = 131072;
    private int[] lookup = [];
    private string indexedPath;

    // 对不可预测的压缩字节做乘法散列。block 为 ReadOnlySpan<byte> 锚点前缀，shift 为 int 右移量，
    // 返回 int 表槽号。哈希只用于筛选，匹配结果仍须逐字节确认。
    private static int Slot(ReadOnlySpan<byte> block, int shift) =>
        (int)(unchecked(BinaryPrimitives.ReadUInt64LittleEndian(block) * 11400714819323198485UL) >> shift);

    // 为一对原始包制订复制和插入计划。path 为 string 原包路径，source、target 为 ReadOnlySpan<byte>
    // 原包和目标包，limit 为 int 允许的最大补丁长度。返回 Plan 匹配计划，超过预算则返回 null。
    internal Plan MakePlan(string path, ReadOnlySpan<byte> source, ReadOnlySpan<byte> target, int limit)
    {
        if (limit < 24 || source.Length < MinMatch) return null;
        var matches = new List<Match>();
        PriorityQueue<Match, int> longest = null;
        int start = source.CommonPrefixLength(target);
        if (start >= MinMatch) matches.Add(new Match(0, 0, start));
        else start = 0;
        if (start == target.Length) return new Plan(path, source.Length, [new Command(start, 0)], 24);

        // 原包每隔 16 字节一个锚点。新包逐字节找锚点再双向延伸，资源在包内重排也可复用。
        // 逆序写入令重复块优先命中靠前的偏移，以免在长零区连续发出大量短命令。
        int slots = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Clamp(source.Length / (Stride / 2), 256, 8388608));
        int shift = 64 - BitOperations.Log2((uint)slots);
        if (indexedPath != path)
        {
            if (lookup.Length < slots) lookup = new int[slots];
            else Array.Clear(lookup, 0, slots);
            for (int i = (source.Length - MinMatch) & -Stride; i >= 0; i -= Stride)
                lookup[Slot(source[i..], shift)] = i + 1;
            indexedPath = path;
        }

        int pos = start;
        while (pos <= target.Length - MinMatch)
        {
            int old = lookup[Slot(target[pos..], shift)] - 1;
            if (old < 0 || !target.Slice(pos, MinMatch).SequenceEqual(source.Slice(old, MinMatch)))
            {
                pos++;
                continue;
            }
            int end = pos + target[pos..].CommonPrefixLength(source[old..]);
            while (pos > start && old > 0 && source[old - 1] == target[pos - 1])
            {
                pos--;
                old--;
            }
            // 每个复制段最多附一段前置字面量，末尾还需预留一段。不能提前耗尽预算而漏掉后面的大段。
            var match = new Match(pos, old, end - pos);
            if (matches.Count < (MaxCommands - 1) / 2) matches.Add(match);
            else
            {
                longest ??= new PriorityQueue<Match, int>(matches.Select(m => (m, m.Length)));
                if (match.Length > longest.Peek().Length) longest.DequeueEnqueue(match, match.Length);
            }
            pos = start = end;
        }
        if (longest != null)
        {
            matches.Clear();
            foreach (var item in longest.UnorderedItems) matches.Add(item.Element);
            matches.Sort((x, y) => x.Position.CompareTo(y.Position));
        }

        int size = 16;
        var commands = new List<Command>(2 * matches.Count + 1);
        start = 0;
        foreach (var match in matches)
        {
            if (match.Position > start)
            {
                commands.Add(new Command(start - match.Position, start));
                size += 4 + match.Position - start;
            }
            commands.Add(new Command(match.Length, match.Source));
            size += 8;
            if (size > limit) return null;
            start = match.Position + match.Length;
        }
        if (start < target.Length)
        {
            commands.Add(new Command(start - target.Length, start));
            size += 4 + target.Length - start;
        }
        return size <= limit ? new Plan(path, source.Length, commands, size) : null;
    }

    // 将选中的计划写成 ABD1。stream 为 Stream 输出，plan 为 Plan 指令表，
    // target 为 ReadOnlySpan<byte> 新文件原始内容。无返回值，保留流给共享解码器复验。
    internal static void Write(Stream stream, Plan plan, ReadOnlySpan<byte> target)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.ASCII, true);
        writer.Write("ABD1"u8);
        writer.Write(plan.OldLength);
        writer.Write(target.Length);
        writer.Write(plan.Commands.Count);
        foreach (var command in plan.Commands)
        {
            writer.Write(command.Length);
            if (command.Length > 0) writer.Write(command.Offset);
            else writer.Write(target.Slice(command.Offset, -command.Length));
        }
    }
}
