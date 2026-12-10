#if UNITY_STANDALONE_WIN || UNITY_EDITOR || ASTRAL_WINDOW_TEST
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AstralOath.Client.Bootstrap
{
    /// <summary>Owns one process-local window procedure; never calls Unity from a native callback.</summary>
    public sealed class WindowsAspect : IDisposable
    {
        const int ProcIndex = -4, StyleIndex = -16;
        const uint Caption = 0x00c00000, NoSize = 0x0001;
        const uint SizeMessage = 0x0005, DestroyMessage = 0x0082;
        const uint PositionMessage = 0x0046, SizingMessage = 0x0214;
        const uint EnterSizing = 0x0231, ExitSizing = 0x0232;
        static readonly Dictionary<IntPtr, WindowsAspect> Owners = new Dictionary<IntPtr, WindowsAspect>();
        static readonly WindowProc Callback = Route;
        static readonly EnumProc Enumerate = FindWindow;
        static readonly IntPtr CallbackPointer = Marshal.GetFunctionPointerForDelegate(Callback);
        readonly IntPtr previous;
        IntPtr window;
        WindowAspect.Rect dragBegin;
        bool dragging, disposed;
        volatile bool windowed = true;
        int resizing;

        public bool IsWindowed { get => windowed; set => windowed = value; }
        public Exception LastError { get; private set; }

        public WindowsAspect(IntPtr window)
        {
            if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out uint process) == 0 || process != GetCurrentProcessId())
                throw new ArgumentException("The window must belong to this process.", nameof(window));
            lock (Owners)
            {
                if (Owners.ContainsKey(window)) throw new InvalidOperationException("This window already has an aspect owner.");
                this.window = window;
                previous = GetLong(window, ProcIndex);
                if (previous == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                Owners.Add(window, this);
                if (SetLong(window, ProcIndex, CallbackPointer) == IntPtr.Zero)
                {
                    Owners.Remove(window);
                    this.window = IntPtr.Zero;
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
            }
        }

        public static IntPtr FindPlayerWindow()
        {
            var search = new Search { Process = GetCurrentProcessId() };
            var handle = GCHandle.Alloc(search);
            try { EnumWindows(Enumerate, GCHandle.ToIntPtr(handle)); return search.Window; }
            finally { handle.Free(); }
        }

#if ENABLE_IL2CPP
        [AOT.MonoPInvokeCallback(typeof(EnumProc))]
#endif
        static bool FindWindow(IntPtr handle, IntPtr context)
        {
            var search = (Search)GCHandle.FromIntPtr(context).Target;
            GetWindowThreadProcessId(handle, out uint process);
            if (process != search.Process || !IsWindowVisible(handle) || GetWindow(handle, 4) != IntPtr.Zero) return true;
            var name = new StringBuilder(128);
            if (GetClassName(handle, name, name.Capacity) == 0 || name.ToString() != "UnityWndClass") return true;
            search.Window = handle;
            return false;
        }

        bool Constrained => !disposed && windowed && window != IntPtr.Zero &&
            (unchecked((uint)GetLong(window, StyleIndex).ToInt64()) & Caption) == Caption;

        static bool Matches(int width, int height) => width > 0 && height > 0 &&
            Math.Abs((long)width * WindowAspect.RatioHeight - (long)height * WindowAspect.RatioWidth) <= WindowAspect.RatioWidth / 2;

        bool Read(out NativeRect outer, out NativeRect client, out int frameWidth, out int frameHeight)
        {
            outer = client = default;
            frameWidth = frameHeight = 0;
            if (window == IntPtr.Zero || !GetWindowRect(window, out outer) || !GetClientRect(window, out client)) return false;
            frameWidth = Math.Max(0, outer.Width - client.Width);
            frameHeight = Math.Max(0, outer.Height - client.Height);
            return client.Width > 0 && client.Height > 0;
        }

        public void SetClientSize(int width, int height)
        {
            if (!Constrained || !Read(out _, out _, out int frameWidth, out int frameHeight)) return;
            var monitor = Monitor();
            var size = WindowAspect.Fit(Math.Min(width, monitor.Work.Width - frameWidth),
                Math.Min(height, monitor.Work.Height - frameHeight));
            if (size.Width <= 0 || size.Height <= 0) return;
            int outerWidth = size.Width + frameWidth, outerHeight = size.Height + frameHeight;
            Apply(monitor.Work.Left + (monitor.Work.Width - outerWidth) / 2,
                monitor.Work.Top + (monitor.Work.Height - outerHeight) / 2, outerWidth, outerHeight);
        }

        public void Normalize()
        {
            if (!Constrained || IsIconic(window) || Volatile.Read(ref resizing) != 0 ||
                !Read(out var outer, out var client, out int frameWidth, out int frameHeight)) return;
            var monitor = Monitor();
            int availableWidth = monitor.Work.Width - frameWidth, availableHeight = monitor.Work.Height - frameHeight;
            if (Matches(client.Width, client.Height) && client.Width <= availableWidth && client.Height <= availableHeight) return;
            var size = WindowAspect.Fit(Math.Min(client.Width, availableWidth), Math.Min(client.Height, availableHeight));
            if (size.Width <= 0 || size.Height <= 0) return;
            int width = size.Width + frameWidth, height = size.Height + frameHeight;
            Apply(Math.Max(monitor.Work.Left, Math.Min(outer.Left, monitor.Work.Right - width)),
                Math.Max(monitor.Work.Top, Math.Min(outer.Top, monitor.Work.Bottom - height)), width, height);
        }

        void Apply(int x, int y, int width, int height)
        {
            if (Interlocked.CompareExchange(ref resizing, 1, 0) != 0) return;
            try
            {
                if (!SetWindowPos(window, IntPtr.Zero, x, y, width, height, 0x0004 | 0x0010))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally { Volatile.Write(ref resizing, 0); }
        }

        MonitorInfo Monitor()
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref info)) throw new Win32Exception(Marshal.GetLastWin32Error());
            return info;
        }

#if ENABLE_IL2CPP
        [AOT.MonoPInvokeCallback(typeof(WindowProc))]
#endif
        static IntPtr Route(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam)
        {
            WindowsAspect owner;
            lock (Owners) Owners.TryGetValue(handle, out owner);
            return owner == null ? DefWindowProc(handle, message, wParam, lParam) : owner.Dispatch(handle, message, wParam, lParam);
        }

        IntPtr Dispatch(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam)
        {
            bool forwarded = false;
            IntPtr result = IntPtr.Zero;
            try
            {
                if (message == EnterSizing && Read(out var start, out _, out _, out _))
                {
                    dragBegin = start.AsRect;
                    dragging = true;
                }
                if (message == SizingMessage && Constrained && lParam != IntPtr.Zero &&
                    Read(out var current, out _, out int frameWidth, out int frameHeight))
                {
                    var proposed = Marshal.PtrToStructure<NativeRect>(lParam);
                    var constrained = WindowAspect.Resize(proposed.AsRect, dragging ? dragBegin : current.AsRect,
                        wParam.ToInt32(), frameWidth, frameHeight);
                    Marshal.StructureToPtr(new NativeRect(constrained), lParam, false);
                    return new IntPtr(1);
                }
                forwarded = true;
                result = CallWindowProc(previous, handle, message, wParam, lParam);
                if (message == PositionMessage && Constrained && lParam != IntPtr.Zero &&
                    Read(out _, out _, out frameWidth, out frameHeight))
                {
                    var position = Marshal.PtrToStructure<WindowPosition>(lParam);
                    if ((position.Flags & NoSize) == 0 && position.Width > frameWidth && position.Height > frameHeight &&
                        !Matches(position.Width - frameWidth, position.Height - frameHeight))
                    {
                        var size = WindowAspect.Fit(position.Width - frameWidth, position.Height - frameHeight);
                        position.Width = size.Width + frameWidth;
                        position.Height = size.Height + frameHeight;
                        Marshal.StructureToPtr(position, lParam, false);
                    }
                }
                if (message == ExitSizing) dragging = false;
                if (message == SizeMessage && wParam != new IntPtr(1)) Normalize();
                return result;
            }
            catch (Exception error)
            {
                // Never let a managed exception cross the window-procedure ABI.
                LastError = error;
                return forwarded ? result : CallWindowProc(previous, handle, message, wParam, lParam);
            }
            finally
            {
                if (message == DestroyMessage)
                {
                    disposed = true;
                    lock (Owners) Owners.Remove(handle);
                    window = IntPtr.Zero;
                }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (window == IntPtr.Zero) return;
            if (GetLong(window, ProcIndex) == CallbackPointer)
            {
                if (SetLong(window, ProcIndex, previous) == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                lock (Owners) Owners.Remove(window);
                window = IntPtr.Zero;
            }
            // A later hook may still call us: remain a static-rooted pass-through
            // until WM_NCDESTROY instead of overwriting somebody else's procedure.
        }

        sealed class Search { internal uint Process; internal IntPtr Window; }
        [StructLayout(LayoutKind.Sequential)]
        struct NativeRect
        {
            public int Left, Top, Right, Bottom;
            public int Width => Right - Left;
            public int Height => Bottom - Top;
            public WindowAspect.Rect AsRect => new WindowAspect.Rect(Left, Top, Right, Bottom);
            public NativeRect(WindowAspect.Rect rect) { Left = rect.Left; Top = rect.Top; Right = rect.Right; Bottom = rect.Bottom; }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo { public int Size; public NativeRect Bounds, Work; public uint Flags; }
        [StructLayout(LayoutKind.Sequential)]
        struct WindowPosition { public IntPtr Window, InsertAfter; public int X, Y, Width, Height; public uint Flags; }
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate IntPtr WindowProc(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate bool EnumProc(IntPtr handle, IntPtr context);
        static IntPtr GetLong(IntPtr handle, int index) => IntPtr.Size == 8 ? GetWindowLongPtr(handle, index) : new IntPtr(GetWindowLong(handle, index));
        static IntPtr SetLong(IntPtr handle, int index, IntPtr value) => IntPtr.Size == 8 ? SetWindowLongPtr(handle, index, value) : new IntPtr(SetWindowLong(handle, index, value.ToInt32()));
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)] static extern IntPtr GetWindowLongPtr(IntPtr handle, int index);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)] static extern int GetWindowLong(IntPtr handle, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] static extern IntPtr SetWindowLongPtr(IntPtr handle, int index, IntPtr value);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)] static extern int SetWindowLong(IntPtr handle, int index, int value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CallWindowProc(IntPtr previous, IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback, IntPtr context);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr handle, uint command);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr handle, StringBuilder name, int maximum);
        [DllImport("user32.dll", SetLastError = true)] static extern bool GetWindowRect(IntPtr handle, out NativeRect rect);
        [DllImport("user32.dll", SetLastError = true)] static extern bool GetClientRect(IntPtr handle, out NativeRect rect);
        [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(IntPtr handle, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }
}
#endif
