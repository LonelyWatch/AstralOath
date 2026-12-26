using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine;
#endif

namespace AstralOath.Client.Bootstrap
{
    internal static class AndroidResourceFile
    {
        private const string Bridge = "com.unity3d.player.AstralResourcePicker";

        // 无参数，返回 bool，在 Unity 主线程检查是否存在用户通过系统“打开方式”提交的文件，不读取其内容。
        internal static bool HasPending()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var picker = new AndroidJavaClass(Bridge);
            return picker.CallStatic<bool>("hasPending");
#else
            return false;
#endif
        }

        // 无参数，返回 void，拒绝当前外部打开的请求，不读取文档或持久化其授权。
        internal static void DiscardPending()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using var picker = new AndroidJavaClass(Bridge);
            picker.CallStatic("discardPending");
#endif
        }

        // token（CancellationToken）控制启动页生命周期。返回 Task<Stream>，完成时移交只读流，用户取消则返回 null。
        internal static Task<Stream> PickAsync(CancellationToken token) => OpenAsync(false, token);

        // token（CancellationToken）控制导入取消。返回 Task<Stream>，仅在确认后取走外部打开的文件，无待处理项返回 null。
        internal static Task<Stream> TakePendingAsync(CancellationToken token) => OpenAsync(true, token);

        // pending（bool）指定是否消费外部打开请求，token（CancellationToken）为调用方取消信号。
        // 返回 Task<Stream>，所有 JNI 调用在 Unity 主线程完成，交付的流允许后台线程独立定位和读取。
        private static async Task<Stream> OpenAsync(bool pending, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
#if UNITY_ANDROID && !UNITY_EDITOR
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
            budget.CancelAfter(TimeSpan.FromMinutes(15));
            Stream stream = null;
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                using var picker = new AndroidJavaClass(Bridge);
                using var request = picker.CallStatic<AndroidJavaObject>(pending ? "takePending" : "pick", activity);
                if (request == null && pending) return null;
                if (request == null) throw new IOException();
                try
                {
                    while (true)
                    {
                        budget.Token.ThrowIfCancellationRequested();
                        int fd = request.Call<int>("take");
                        if (fd == -2) return null;
                        if (fd >= 0)
                        {
                            stream = new Document(fd);
                            stream = new BufferedStream(stream, 128 * 1024);
                            budget.Token.ThrowIfCancellationRequested();
                            return stream;
                        }
                        if (fd != -1) throw new IOException();
                        await Task.Delay(100, budget.Token);
                    }
                }
                finally { request.Call("release"); }
            }
            catch (Exception error)
            {
                stream?.Dispose();
                token.ThrowIfCancellationRequested();
                throw new IOException("Android document unavailable.", error);
            }
#else
            if (pending) return null;
            return await Task.FromException<Stream>(new PlatformNotSupportedException());
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        // IL2CPP 的 FileStream 句柄不等同于 Android 的 fd。直接通过 bionic 的 64 位接口定位，不跨线程使用 JNI。
        private sealed class Document : Stream
        {
            private readonly object gate = new object();
            private readonly long length;
            private long position;
            private int descriptor = -1;

            // fd（int）为独占的 Android 描述符，offset（long）为字节偏移，origin（int）指定基准。返回 long，表示新位置或失败时的负数。
            [DllImport("libc", EntryPoint = "lseek64")]
            private static extern long SeekNative(int fd, long offset, int origin);

            // fd（int）为描述符，data（byte*）为目标内存，count（UIntPtr）为最大字节数，offset（long）为文件字节偏移。
            // 返回 IntPtr，表示平台有符号读取字节数，出错时为 -1。
            [DllImport("libc", EntryPoint = "pread64", SetLastError = true)]
            private static extern unsafe IntPtr ReadNative(int fd, byte* data, UIntPtr count, long offset);

            // fd（int）为本对象持有的描述符。返回 int，关闭成功为零。
            [DllImport("libc", EntryPoint = "close")]
            private static extern int CloseNative(int fd);

            // fd（int）为 Java 移交的只读文件。构造函数无返回值，校验 ZIP64 文件长度，失败时回收描述符。
            internal Document(int fd)
            {
                descriptor = fd;
                try
                {
                    length = SeekNative(fd, 0, (int)SeekOrigin.End);
                    if (length <= 0 || length > (32L << 30)) throw new IOException();
                }
                catch { Dispose(); throw; }
            }

            // 无参数，无返回值，兜底释放调用方遗漏关闭的描述符。
            ~Document() => Dispose(false);

            public override bool CanRead => descriptor >= 0;
            public override bool CanSeek => descriptor >= 0;
            public override bool CanWrite => false;
            public override long Length => length;
            public override long Position { get => position; set => Seek(value, SeekOrigin.Begin); }

            // buffer（byte[]）接收数据，offset（int）为数组起点，count（int）为最大字节数。返回 int，表示实际读取字节数。
            public override unsafe int Read(byte[] buffer, int offset, int count)
            {
                if (buffer == null) throw new ArgumentNullException(nameof(buffer));
                if (offset < 0 || count < 0 || offset > buffer.Length - count) throw new ArgumentOutOfRangeException();
                lock (gate)
                {
                    if (descriptor < 0) throw new ObjectDisposedException(nameof(Document));
                    if (position >= length || count == 0) return 0;
                    count = (int)Math.Min(length - position, count);
                    fixed (byte* data = &buffer[offset])
                    {
                        long read;
                        do { read = ReadNative(descriptor, data, (UIntPtr)(uint)count, position).ToInt64(); }
                        while (read < 0 && Marshal.GetLastWin32Error() == 4); // EINTR
                        if (read <= 0 || read > count) throw new IOException();
                        position += read;
                        return (int)read;
                    }
                }
            }

            // offset（long）为字节偏移，origin（SeekOrigin）指定基准。返回 long，表示 ZIP64 文件内的新绝对位置。
            public override long Seek(long offset, SeekOrigin origin)
            {
                lock (gate)
                {
                    if (descriptor < 0) throw new ObjectDisposedException(nameof(Document));
                    long start = origin switch
                    {
                        SeekOrigin.Begin => 0, SeekOrigin.Current => position, SeekOrigin.End => length,
                        _ => throw new ArgumentOutOfRangeException(nameof(origin))
                    };
                    if (offset < -start || offset > long.MaxValue - start) throw new IOException();
                    return position = start + offset;
                }
            }

            // disposing（bool）区分正常关闭与终结回收。返回 void，确保描述符只释放一次。
            protected override void Dispose(bool disposing)
            {
                lock (gate)
                {
                    if (descriptor >= 0) CloseNative(descriptor);
                    descriptor = -1;
                }
                base.Dispose(disposing);
            }

            // 无参数，返回 void，只读流无缓冲写入。
            public override void Flush() { }
            // value（long）为请求的文件长度，返回 void，只读流拒绝修改。
            public override void SetLength(long value) => throw new NotSupportedException();
            // buffer（byte[]）为输入，offset（int）为起点，count（int）为长度。返回 void，只读流拒绝写入。
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
#endif
    }
}
