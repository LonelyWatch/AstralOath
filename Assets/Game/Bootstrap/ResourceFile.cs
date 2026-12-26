using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace AstralOath.Client.Bootstrap
{
    internal static class ResourceFile
    {
        // token 随启动界面取消。返回 Task<Stream>，完成后交给安装器释放，取消选择返回 null。
        internal static Task<Stream> PickAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            return Task.FromResult(ChooseWindowsFile());
#else
            return AndroidResourceFile.HasPending() ? AndroidResourceFile.TakePendingAsync(token) : AndroidResourceFile.PickAsync(token);
#endif
        }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [StructLayout(LayoutKind.Sequential)]
        private struct FileDialog
        {
            public int size;
            public IntPtr owner, instance, filter, customFilter;
            public int maxCustomFilter, filterIndex;
            public IntPtr file;
            public int maxFile;
            public IntPtr fileTitle;
            public int maxFileTitle;
            public IntPtr initialDirectory, title;
            public uint flags;
            public ushort fileOffset, extension;
            public IntPtr defaultExtension, customData, hook, template, reserved;
            public int reservedCount, flagsEx;
        }

        [DllImport("user32.dll")] private static extern IntPtr GetActiveWindow();
        [DllImport("comdlg32.dll", ExactSpelling = true)] private static extern int GetOpenFileNameW(ref FileDialog dialog);
        [DllImport("comdlg32.dll")] private static extern uint CommDlgExtendedError();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint GetDriveTypeW(string root);

        // path 为选择器返回的本地绝对路径，调用者负责关闭只读流。IL2CPP 不支持托管卷类型查询。
        internal static Stream OpenWindowsZip(string path)
        {
            if (string.IsNullOrEmpty(path) || path.Length < 4 ||
                !((path[0] >= 'A' && path[0] <= 'Z') || (path[0] >= 'a' && path[0] <= 'z')) ||
                path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0 ||
                !path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("A local ZIP is required.");

            // 仅允许移动盘、固定盘、光盘和内存盘。无法识别的盘符和映射的网络盘均拒绝。
            uint type = GetDriveTypeW(path.Substring(0, 3));
            if (type != 2 && type != 3 && type != 5 && type != 6)
                throw new InvalidDataException("A local volume is required.");
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072);
        }

        // 无参数。返回一个只读的本机 ZIP 文件流；原生模态框由当前窗口持有，不允许打开网络路径和设备。
        private static Stream ChooseWindowsFile()
        {
            const int capacity = 32768;
            var dialog = new FileDialog
            {
                size = Marshal.SizeOf(typeof(FileDialog)), owner = GetActiveWindow(),
                maxFile = capacity, filterIndex = 1, flags = 0x00080000 | 0x1000 | 0x0800 | 0x0008 | 0x0004
            };
            try
            {
                dialog.file = Marshal.AllocHGlobal(capacity * 2);
                Marshal.WriteInt16(dialog.file, 0);
                dialog.filter = Marshal.StringToHGlobalUni("ZIP (*.zip)\0*.zip\0\0");
                if (GetOpenFileNameW(ref dialog) == 0)
                {
                    if (CommDlgExtendedError() != 0) throw new IOException("Cannot open ZIP dialog.");
                    return null;
                }
                return OpenWindowsZip(Marshal.PtrToStringUni(dialog.file));
            }
            finally
            {
                if (dialog.file != IntPtr.Zero) Marshal.FreeHGlobal(dialog.file);
                if (dialog.filter != IntPtr.Zero) Marshal.FreeHGlobal(dialog.filter);
            }
        }
#endif
    }
}
