using System;
using System.IO;
using System.Threading;

namespace AstralOath.Shared.Updates
{
    // ABD1 只描述原始文件字节。上游负责签名校验，并在比对目标摘要后才允许激活。
    // 此文件同时用于 Windows PowerShell 5.1 的 Add-Type，保持 C# 5 且不依赖项目程序集。
    public static class BundleDelta
    {
        private const int MaxSourceLength = 320 * 1024 * 1024;
        private const int MaxLength = 128 * 1024 * 1024;
        private const int MaxCommands = 131072;

        // 流式还原单个文件。source 为可定位的 Stream 旧包，delta 为只读 Stream 补丁，
        // output 为从当前位置写入的 Stream 临时输出，targetLength 为 long 清单目标长度，
        // token 为 CancellationToken 取消信号。无返回值，不关闭调用方的流，失败时须丢弃临时输出。
        public static void Apply(Stream source, Stream delta, Stream output, long targetLength, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (source == null || !source.CanSeek || !source.CanRead || delta == null || !delta.CanRead ||
                output == null || !output.CanWrite || source == output || source == delta || output == delta)
                throw new ArgumentException("Invalid bundle delta streams.");
            long sourceLength = source.Length;
            if (targetLength < 1 || targetLength > MaxLength || sourceLength < 1 || sourceLength > MaxSourceLength)
                throw new InvalidDataException("Bundle size out of range.");

            byte[] buffer = new byte[64 * 1024];
            ReadExact(delta, buffer, 16, token);
            int commands = IntAt(buffer, 12);
            if (IntAt(buffer, 0) != 0x31444241 || IntAt(buffer, 4) != sourceLength ||
                IntAt(buffer, 8) != targetLength || commands < 1 || commands > MaxCommands || commands > targetLength)
                throw new InvalidDataException("Invalid ABD1 header.");

            int remaining = (int)targetLength;
            // 头部和每项长度字段固定，偏移和插入数据另计。非定位的 ZIP 输入也不能绕过补丁总长限制。
            int patchBudget = MaxLength - 16 - 4 * commands;
            for (int index = 0; index < commands; index++)
            {
                ReadExact(delta, buffer, 4, token);
                int length = IntAt(buffer, 0);
                // 每条命令至少产生一字节。先校验有符号范围，再取负，避免 Int32.MinValue 溢出。
                int budget = remaining - (commands - index - 1);
                if (length == 0 || length > budget || length < -budget)
                    throw new InvalidDataException("Invalid ABD1 command length.");
                patchBudget -= length > 0 ? 4 : -length;
                if (patchBudget < 0) throw new InvalidDataException("ABD1 exceeds the patch size limit.");
                Stream input = delta;
                if (length > 0)
                {
                    ReadExact(delta, buffer, 4, token);
                    int offset = IntAt(buffer, 0);
                    if (offset < 0 || offset > sourceLength - length || source.Seek(offset, SeekOrigin.Begin) != offset)
                        throw new InvalidDataException("Invalid ABD1 source offset.");
                    input = source;
                }
                else length = -length;
                remaining -= length;
                while (length > 0)
                {
                    int count = Math.Min(length, buffer.Length);
                    ReadExact(input, buffer, count, token);
                    output.Write(buffer, 0, count);
                    length -= count;
                }
            }
            token.ThrowIfCancellationRequested();
            if (remaining != 0 || delta.ReadByte() != -1)
                throw new InvalidDataException("Invalid ABD1 end.");
        }

        // 解码小端有符号字段。bytes 为 byte[] 已读缓冲区，offset 为 int 字段起点，返回 int 字段值。
        private static int IntAt(byte[] bytes, int offset)
        {
            return bytes[offset] | bytes[offset + 1] << 8 | bytes[offset + 2] << 16 | bytes[offset + 3] << 24;
        }

        // 读满指定片段。stream 为 Stream 输入，buffer 为 byte[] 缓冲区，count 为 int 所需字节，
        // token 为 CancellationToken 取消信号。无返回值，输入提前结束时抛出格式错误。
        private static void ReadExact(Stream stream, byte[] buffer, int count, CancellationToken token)
        {
            int position = 0;
            while (position < count)
            {
                token.ThrowIfCancellationRequested();
                int read = stream.Read(buffer, position, count - position);
                if (read <= 0) throw new InvalidDataException("Truncated ABD1 data.");
                position += read;
            }
        }
    }
}
