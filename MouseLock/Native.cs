using System.ComponentModel;
using System.Runtime.InteropServices;

namespace MouseLock;

internal static class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct Point { public int X, Y; public Point(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect : IEquatable<Rect>
    {
        public int Left, Top, Right, Bottom;
        public Rect(int l, int t, int r, int b) { Left = l; Top = t; Right = r; Bottom = b; }
        public readonly bool Equals(Rect other) => Left == other.Left && Top == other.Top && Right == other.Right && Bottom == other.Bottom;
        public override readonly string ToString() => $"({Left},{Top})–({Right},{Bottom})";
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct MonitorInfo
    {
        public int Size;
        public Rect Bounds, Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    internal sealed record Monitor(string Device, Rect Bounds);
    [StructLayout(LayoutKind.Sequential)]
    internal struct KeyboardData { public uint Key, Scan, Flags, Time; public nuint Extra; }
    internal delegate nint HookProc(int code, nint message, nint data);
    internal delegate bool MonitorEnum(nint monitor, nint dc, nint rect, nint data);

    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ClipCursor(ref Rect rect);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ClipCursor(nint rect);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetClipCursor(out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] internal static extern nint MonitorFromPoint(Point point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorEnum callback, nint data);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(nint window, int id);
    [DllImport("user32.dll", SetLastError = true)] internal static extern nint SetWindowsHookEx(int id, HookProc proc, nint module, uint thread);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] internal static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] internal static extern nint GetModuleHandle(string? module);
    [DllImport("wtsapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool WTSRegisterSessionNotification(nint window, uint flags);
    [DllImport("wtsapi32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool WTSUnRegisterSessionNotification(nint window);
    [DllImport("user32.dll")] internal static extern int GetSystemMetrics(int index);
    internal static Win32Exception Error(string operation) => new(Marshal.GetLastWin32Error(), operation);
    internal static Monitor FromHandle(nint handle)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Device = "" };
        if (!GetMonitorInfo(handle, ref info)) throw Error("读取显示器失败");
        return new(info.Device, info.Bounds);
    }
    internal static Monitor AtCursor()
    {
        if (!GetCursorPos(out var point)) throw Error("读取鼠标位置失败");
        return FromHandle(MonitorFromPoint(point, 2));
    }
    internal static List<Monitor> Monitors()
    {
        var result = new List<Monitor>();
        Exception? error = null;
        MonitorEnum callback = (monitor, _, _, _) =>
        {
            try { result.Add(FromHandle(monitor)); return true; }
            catch (Exception ex) { error = ex; return false; }
        };
        bool ok = EnumDisplayMonitors(0, 0, callback, 0);
        if (error is not null) throw error;
        if (!ok) throw Error("枚举显示器失败");
        if (result.Count == 0) throw new InvalidOperationException("没有可用显示器。");
        return result;
    }
}
