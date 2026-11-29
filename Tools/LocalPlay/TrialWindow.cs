using System;
using System.Runtime.InteropServices;
public static class TrialWindow {
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int left, top, right, bottom; }
    [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out Rect r);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr hwnd, out Rect r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,int x,int y,int w,int h,uint flags);
    public static bool Resize(IntPtr hwnd,int width,int height) {
        IntPtr previous=SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            Rect window,client;
            if (hwnd==IntPtr.Zero || !GetWindowRect(hwnd,out window) || !GetClientRect(hwnd,out client) || client.right < 1) return false;
            if(client.right==width && client.bottom==height) return true;
            SetWindowPos(hwnd,IntPtr.Zero,0,0,width+window.right-window.left-client.right,height+window.bottom-window.top-client.bottom,0x14);
            return false;
        } finally { if(previous!=IntPtr.Zero)SetThreadDpiAwarenessContext(previous); }
    }
}