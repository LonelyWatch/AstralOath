using System;
using System.Threading;
using System.Threading.Tasks;
using Unity.Collections;
using UnityEngine;

namespace AstralOath.Client.Common
{
    // 只在 Unity 主线程统计本帧工作量，不保留文档、数组或业务场景的引用。
    public static class TextAssetSnapshot
    {
        public const int LargeDocumentBytes = 1024 * 1024;
        const int SliceBytes = 4 * 1024 * 1024;
        const int FrameBytes = 8 * 1024 * 1024;
        const int StartsPerFrame = 2;
        static int budgetFrame = -1, bytesLeft, startsLeft;

        // 无参数。返回 void，关闭域重载时也重置上轮运行的主线程预算。
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetBudget()
        {
            budgetFrame = -1;
            bytesLeft = startsLeft = 0;
        }

        // 从主线程调用。document (TextAsset) 是调用方持有的原始文档，token (CancellationToken) 须在释放资源前取消。
        // onDemand (Func<bool>) 可由主线程指示前台已在等待结果，此时停止主动让帧。
        // 返回 Task<byte[]>，结果是可在后台独立读取和修改的完整字节副本。
        public static async Task<byte[]> CopyAsync(TextAsset document, CancellationToken token, Func<bool> onDemand = null)
        {
            token.ThrowIfCancellationRequested();
            if (!document) throw new ArgumentNullException(nameof(document));
            int length = document.GetData<byte>().Length;
            if (length < LargeDocumentBytes) return document.bytes;

            // 新选择可在分配大数组之前撤销本次预热。
            if (onDemand?.Invoke() != true) await Task.Yield();
            byte[] result = null;
            for (int offset = 0; offset < length;)
            {
                token.ThrowIfCancellationRequested();
                bool urgent = onDemand?.Invoke() == true;
                // 非播放状态下编辑器帧号可能不推进，仍分片但不等待帧号变化。
                bool limited = !urgent && Application.isPlaying;
                if (limited)
                {
                    int frame = Time.frameCount;
                    if (frame != budgetFrame)
                    {
                        budgetFrame = frame;
                        bytesLeft = FrameBytes;
                        startsLeft = StartsPerFrame;
                    }
                    if (bytesLeft == 0 || (result == null && startsLeft == 0))
                    {
                        await Task.Yield();
                        continue;
                    }
                }
                if (result == null)
                {
                    if (limited) --startsLeft;
                    result = await Task.Run(() => new byte[length], token);
                    continue;
                }

                int count = urgent ? length - offset : Math.Min(length - offset, SliceBytes);
                if (limited)
                {
                    count = Math.Min(count, bytesLeft);
                    bytesLeft -= count;
                }
                // 每片重新借用原生视图，不让 Unity 指针跨过异步边界。
                NativeArray<byte>.Copy(document.GetData<byte>(), offset, result, offset, count);
                offset += count;
                if (offset < length) await Task.Yield();
            }
            return result;
        }
    }
}
