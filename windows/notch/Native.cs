using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

/// <summary>The parts of Windows that the notch talks to directly.</summary>
static unsafe class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct Pt { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct Sz { public int W, H; }
    [StructLayout(LayoutKind.Sequential)] public struct Rc { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Msg { public nint Hwnd; public uint Id; public nint W, L; public uint Time; public Pt At; public uint Private; }
    [StructLayout(LayoutKind.Sequential)] public struct Blend { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)] public struct Monitor { public int Size; public Rc All, Work; public int Flags; }
    [StructLayout(LayoutKind.Sequential)] public struct Track { public int Size; public uint Flags; public nint Hwnd; public uint Hover; }
    [StructLayout(LayoutKind.Sequential)] public struct BitmapInfo { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important; public int Colour; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WindowClass { public int Size; public uint Style; public WndProc Proc; public int A, B; public nint Instance, Icon, Cursor, Brush; public string? Menu; public string Name; public nint SmallIcon; }
    [StructLayout(LayoutKind.Sequential)] public struct PowerStatus { public byte Ac, Flag, Percent, Saver; public int Left, Full; }
    [StructLayout(LayoutKind.Sequential)] public struct MemoryStatus { public int Size, Load; public ulong A, B, C, D, E, F, G; }
    // The size of Windows' INPUT, with the keyboard part of its union.
    [StructLayout(LayoutKind.Explicit, Size = 40)] public struct Input { [FieldOffset(0)] public int Type; [FieldOffset(8)] public ushort Key; [FieldOffset(10)] public ushort Scan; [FieldOffset(12)] public uint Flags; }
    public delegate nint WndProc(nint hwnd, uint msg, nint w, nint l);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern ushort RegisterClassExW(ref WindowClass c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] public static extern nint CreateWindowExW(int ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint p);
    [DllImport("user32.dll")] public static extern nint DefWindowProcW(nint hwnd, uint msg, nint w, nint l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint FindWindowW(string cls, string? name);
    [DllImport("user32.dll")] public static extern bool PeekMessageW(out Msg m, nint hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] public static extern nint DispatchMessageW(ref Msg m);
    [DllImport("user32.dll")] public static extern bool TranslateMessage(ref Msg m);
    [DllImport("user32.dll")] public static extern short GetKeyState(int key);
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern uint GetShortPathNameW(string path, char* result, uint size);
    [DllImport("user32.dll")] public static extern uint MsgWaitForMultipleObjectsEx(uint n, nint handles, uint ms, uint wake, uint flags);
    [DllImport("user32.dll")] public static extern bool PostMessageW(nint hwnd, uint msg, nint w, nint l);
    [DllImport("user32.dll")] public static extern bool ShowWindow(nint hwnd, int how);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(nint hwnd, nint screen, ref Pt at, ref Sz size, nint source, ref Pt from, int key, ref Blend blend, int flags);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool TrackMouseEvent(ref Track t);
    [DllImport("user32.dll")] public static extern nint SetCapture(nint hwnd);
    [DllImport("user32.dll")] public static extern bool ReleaseCapture();
    [DllImport("user32.dll")] public static extern nint LoadCursorW(nint instance, nint id);
    [DllImport("user32.dll")] public static extern nint SetCursor(nint cursor);
    [DllImport("user32.dll")] public static extern nint MonitorFromPoint(Pt p, int flags);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfoW(nint monitor, ref Monitor info);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(nint monitor, int kind, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint hwnd, out Rc r);
    [DllImport("user32.dll")] public static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] public static extern int SetWindowLongW(nint hwnd, int index, int value);
    [DllImport("user32.dll")] public static extern nint SetFocus(nint hwnd);
    [DllImport("user32.dll")] public static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(nint hwnd, char* name, int length);
    [DllImport("user32.dll")] public static extern nint CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool AppendMenuW(nint menu, uint flags, nint id, string? text);
    [DllImport("user32.dll")] public static extern int TrackPopupMenu(nint menu, uint flags, int x, int y, int zero, nint hwnd, nint rect);
    [DllImport("user32.dll")] public static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, Input[] inputs, int size);
    [DllImport("user32.dll")] public static extern bool LockWorkStation();
    [DllImport("user32.dll")] public static extern bool MessageBeep(uint kind);
    [DllImport("user32.dll")] public static extern bool SystemParametersInfoW(uint what, uint n, out int value, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern nint SendMessageTimeoutW(nint hwnd, uint msg, nint w, string l, uint flags, uint ms, out nint result);
    [DllImport("wtsapi32.dll")] public static extern bool WTSRegisterSessionNotification(nint hwnd, int flags);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] public static extern nint GetModuleHandleW(string? name);
    [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out PowerStatus s);
    [DllImport("kernel32.dll")] public static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll")] public static extern bool GlobalMemoryStatusEx(ref MemoryStatus s);
    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] public static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(nint o);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] public static extern nint CreateDIBSection(nint dc, ref BitmapInfo info, uint use, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] public static extern int GetDIBits(nint dc, nint bitmap, uint start, uint lines, byte[]? bits, ref BitmapInfo info, uint use);

    // Clipboard
    [DllImport("user32.dll")] public static extern bool AddClipboardFormatListener(nint hwnd);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool OpenClipboard(nint hwnd);
    [DllImport("user32.dll")] public static extern bool CloseClipboard();
    [DllImport("user32.dll")] public static extern bool EmptyClipboard();
    [DllImport("user32.dll")] public static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("user32.dll")] public static extern nint GetClipboardData(uint format);
    [DllImport("user32.dll")] public static extern nint SetClipboardData(uint format, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern uint RegisterClipboardFormatW(string name);
    [DllImport("kernel32.dll")] public static extern nint GlobalAlloc(uint flags, nuint size);
    [DllImport("kernel32.dll")] public static extern nint GlobalFree(nint h);
    [DllImport("kernel32.dll")] public static extern nint GlobalLock(nint h);
    [DllImport("kernel32.dll")] public static extern bool GlobalUnlock(nint h);
    [DllImport("kernel32.dll")] public static extern nuint GlobalSize(nint h);

    // Files
    [DllImport("ole32.dll")] public static extern int OleInitialize(nint zero);
    [DllImport("ole32.dll")] public static extern int RegisterDragDrop(nint hwnd, IDropTarget target);
    [DllImport("ole32.dll")] public static extern void ReleaseStgMedium(ref System.Runtime.InteropServices.ComTypes.STGMEDIUM m);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern uint DragQueryFileW(nint drop, uint n, char* name, uint size);
    [DllImport("shell32.dll")] public static extern int SHDoDragDrop(nint hwnd, System.Runtime.InteropServices.ComTypes.IDataObject data, IDropSource source, int effects, out int effect);
    [DllImport("ole32.dll")] public static extern int DoDragDrop(System.Runtime.InteropServices.ComTypes.IDataObject data, IDropSource source, int effects, out int effect);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] public static extern int SHCreateItemFromParsingName(string path, nint ctx, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object item);

    [ComImport, Guid("00000122-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDropTarget
    {
        [PreserveSig] int DragEnter(System.Runtime.InteropServices.ComTypes.IDataObject data, int keys, Pt at, ref int effect);
        [PreserveSig] int DragOver(int keys, Pt at, ref int effect);
        [PreserveSig] int DragLeave();
        [PreserveSig] int Drop(System.Runtime.InteropServices.ComTypes.IDataObject data, int keys, Pt at, ref int effect);
    }

    [ComImport, Guid("00000121-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IDropSource
    {
        [PreserveSig] int QueryContinueDrag([MarshalAs(UnmanagedType.Bool)] bool escape, int keys);
        [PreserveSig] int GiveFeedback(int effect);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint ctx, in Guid handler, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object result);
        [PreserveSig] int GetParent(out nint parent);
        [PreserveSig] int GetDisplayName(uint form, out nint name);
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItemImageFactory { [PreserveSig] int GetImage(Sz size, int flags, out nint bitmap); }

    public static Rc MonitorRect(nint monitor)
    {
        var info = new Monitor { Size = sizeof(Monitor) };
        return GetMonitorInfoW(monitor, ref info) ? info.All : default;
    }

    [DllImport("shell32.dll")] static extern int SHGetKnownFolderPath(in Guid which, uint flags, nint user, out nint path);
    /// <summary>Where Windows keeps downloads, which people can move.</summary>
    public static string? DownloadsFolder()
    {
        int failed = SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, 0, out nint p);
        var path = failed == 0 ? Marshal.PtrToStringUni(p) : null;
        Marshal.FreeCoTaskMem(p);
        return path;
    }

    /// <summary>The old short form of a path, which has no spaces. The path itself if there is none.</summary>
    public static string ShortPath(string path)
    {
        var name = stackalloc char[600];
        uint n = GetShortPathNameW(path, name, 600);
        return n is 0 or >= 600 ? path : new string(name, 0, (int)n);
    }

    public static string ClassOf(nint hwnd)
    {
        var name = stackalloc char[128];
        return new string(name, 0, GetClassNameW(hwnd, name, 128));
    }
}
