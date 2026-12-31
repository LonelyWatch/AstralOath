using AstralOath.Shared.Updates;
using Xunit;

public sealed class BundleDeltaTests
{
    // 验证增量中的任意源偏移和字面量按序还原，并容许非定位短读。无参数，无返回值。
    [Fact]
    public void RestoresFromShortReadsAndPreservesStreams()
    {
        using var source = new ShortStream([1, 2, 3, 4, 5], true);
        source.Position = source.Length;
        using var patch = new ShortStream(Mixed(), false);
        using var output = new MemoryStream();
        BundleDelta.Apply(source, patch, output, 7, CancellationToken.None);
        Assert.Equal(new byte[] { 4, 5, 9, 8, 7, 2, 3 }, output.ToArray());
        Assert.True(source.CanRead && patch.CanRead && output.CanWrite);
    }

    // 生成复制两字节、插入三字节、再次复制两字节的增量。无参数，返回 byte[] 依协议编码的字节。
    private static byte[] Mixed()
    {
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        writer.Write("ABD1"u8);
        writer.Write(5);
        writer.Write(7);
        writer.Write(3);
        writer.Write(2);
        writer.Write(3);
        writer.Write(-3);
        writer.Write(new byte[] { 9, 8, 7 });
        writer.Write(2);
        writer.Write(1);
        return data.ToArray();
    }

    // 使用五字节旧包执行增量。patch 为 byte[] 输入，expected 为 long 清单目标长度。无返回值。
    private static void Decode(byte[] patch, long expected = 7)
    {
        using var source = new MemoryStream([1, 2, 3, 4, 5]);
        using var input = new MemoryStream(patch);
        BundleDelta.Apply(source, input, Stream.Null, expected, CancellationToken.None);
    }

    // 检查文件头、旧新长度、命令数、偏移和长度的边界。position 为 int 字节位置，value 为 int 伪造值。无返回值。
    [Theory]
    [InlineData(0, 0)]
    [InlineData(4, 4)]
    [InlineData(4, 6)]
    [InlineData(8, 6)]
    [InlineData(8, 8)]
    [InlineData(12, 0)]
    [InlineData(12, -1)]
    [InlineData(12, 2)]
    [InlineData(12, 4)]
    [InlineData(12, 131073)]
    [InlineData(16, 0)]
    [InlineData(16, 3)]
    [InlineData(16, int.MaxValue)]
    [InlineData(20, -1)]
    [InlineData(20, int.MaxValue)]
    [InlineData(24, int.MinValue)]
    [InlineData(24, -6)]
    [InlineData(31, 1)]
    [InlineData(31, 3)]
    public void RejectsInvalidFields(int position, int value)
    {
        var bytes = Mixed();
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(position), value);
        Assert.Throws<InvalidDataException>(() => Decode(bytes));
    }

    // 检查各截断点、尾随数据、非法目标和超限旧包。无参数，无返回值。
    [Fact]
    public void RejectsTruncationTrailingBytesAndOversize()
    {
        var bytes = Mixed();
        for (int n = 0; n < bytes.Length; ++n)
            Assert.Throws<InvalidDataException>(() => Decode(bytes[..n]));
        Assert.Throws<InvalidDataException>(() => Decode([.. bytes, 0]));
        foreach (long size in new long[] { -1, 0, 134217729, long.MaxValue })
            Assert.Throws<InvalidDataException>(() => Decode(bytes, size));
        using var source = new ShortStream([1], true, 335544321);
        using var input = new MemoryStream(bytes);
        Assert.Throws<InvalidDataException>(() =>
            BundleDelta.Apply(source, input, Stream.Null, 7, CancellationToken.None));
    }

    // 检查大字面量分块输出途中能取消，未写完整目标。无参数，无返回值。
    [Fact]
    public void CancelsDuringLiteral()
    {
        using var source = new MemoryStream([1]);
        using var data = new MemoryStream();
        using var writer = new BinaryWriter(data);
        const int size = 256 * 1024;
        writer.Write("ABD1"u8);
        writer.Write(1);
        writer.Write(size);
        writer.Write(1);
        writer.Write(-size);
        writer.Write(new byte[size]);
        data.Position = 0;
        using var cts = new CancellationTokenSource();
        using var output = new CancellingStream(cts);
        Assert.Throws<OperationCanceledException>(() =>
            BundleDelta.Apply(source, data, output, size, cts.Token));
        Assert.InRange(output.Length, 1, size - 1);
    }

    // 检查命令上限与目标字节数相互独立。无参数，无返回值。
    [Fact]
    public void ChecksCommandBudgetBeforeWriting()
    {
        using var source = new MemoryStream([1]);
        using var input = new MemoryStream();
        using var writer = new BinaryWriter(input);
        const int limit = 131072;
        writer.Write("ABD1"u8);
        writer.Write(1);
        writer.Write(limit);
        writer.Write(limit);
        for (int n = 0; n <= limit; n++)
        {
            writer.Write(1);
            writer.Write(0);
        }
        var bytes = input.ToArray();
        using var valid = new MemoryStream(bytes, 0, bytes.Length - 8);
        BundleDelta.Apply(source, valid, Stream.Null, limit, CancellationToken.None);
        input.Position = 8;
        writer.Write(limit + 1);
        writer.Write(limit + 1);
        input.Position = 0;
        using var output = new MemoryStream();
        Assert.Throws<InvalidDataException>(() =>
            BundleDelta.Apply(source, input, output, limit + 1, CancellationToken.None));
        Assert.Equal(0, output.Length);
    }

    // 旧语音包最大 320 MiB，允许复制边界最后的一字节。extra 为 int 超出上限的长度，0 表示恰好合法。无返回值。
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void LimitsLargeVoiceSource(int extra)
    {
        int size = 320 * 1024 * 1024 + extra;
        using var source = new ShortStream([0], true, size);
        using var patch = new MemoryStream();
        using var writer = new BinaryWriter(patch);
        writer.Write("ABD1"u8);
        writer.Write(size);
        writer.Write(1);
        writer.Write(1);
        writer.Write(1);
        writer.Write(size - 1);
        patch.Position = 0;
        using var output = new MemoryStream();
        if (extra == 0)
        {
            BundleDelta.Apply(source, patch, output, 1, CancellationToken.None);
            Assert.Equal(new byte[] { 255 }, output.ToArray());
        }
        else Assert.Throws<InvalidDataException>(() => BundleDelta.Apply(source, patch, output, 1, CancellationToken.None));
    }

    // 超出增量上限的字面量必须在读取其数据前被拒绝。无参数，无返回值。
    [Fact]
    public void RejectsOversizeLiteralBeforePayload()
    {
        using var source = new MemoryStream([0]);
        using var patch = new MemoryStream();
        using var writer = new BinaryWriter(patch);
        int size = 128 * 1024 * 1024;
        writer.Write("ABD1"u8);
        writer.Write(1);
        writer.Write(size);
        writer.Write(1);
        writer.Write(-size);
        writer.Write(254);
        patch.Position = 0;
        Assert.Throws<InvalidDataException>(() => BundleDelta.Apply(source, patch, Stream.Null, size, CancellationToken.None));
        Assert.True(patch.Position <= 20);
    }

    private sealed class ShortStream : MemoryStream
    {
        private readonly bool seek;
        private readonly long size;

        // 构造短读流，data 为 byte[] 内容，canSeek 为 bool 定位标记，length 为 long 伪造长度或 0。构造函数无返回值。
        internal ShortStream(byte[] data, bool canSeek, long length = 0) : base(data)
        {
            seek = canSeek;
            size = length == 0 ? data.Length : length;
        }

        public override bool CanSeek => seek;
        public override long Length => seek ? size : throw new NotSupportedException();
        // 每次最多读一字节。buffer 为 byte[] 目标，offset 和 count 为 int 起点与上限，返回 int 实读量。
        public override int Read(byte[] buffer, int offset, int count)
        {
            if (base.Length < size && Position == size - 1 && count > 0)
            {
                buffer[offset] = 255;
                Position++;
                return 1;
            }
            return base.Read(buffer, offset, Math.Min(count, 1));
        }
    }

    private sealed class CancellingStream : MemoryStream
    {
        private readonly CancellationTokenSource cancellation;

        // 构造第一次写入即取消的流。source 为 CancellationTokenSource 取消源。构造函数无返回值。
        internal CancellingStream(CancellationTokenSource source) => cancellation = source;

        // 写入并取消。buffer 为 byte[] 载荷，offset 和 count 为 int 起点与长度。无返回值。
        public override void Write(byte[] buffer, int offset, int count)
        {
            base.Write(buffer, offset, count);
            cancellation.Cancel();
        }
    }
}
