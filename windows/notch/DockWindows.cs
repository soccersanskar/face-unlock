using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>The windows that are open and the apps they belong to, by the rules of Windows' own taskbar. Only read, never changed.</summary>
static unsafe class DockWindows
{
    /// <param name="Package">Its name for Windows, which isn't only for apps from the Store.</param>
    /// <param name="Exe">Its program, empty if that isn't known.</param>
    /// <param name="Link">The shortcut that has to be started, when it says more than the program alone.</param>
    public sealed record App(string Id, string Package, string Exe, string Link = "")
    {
        /// <summary>What Windows starts and shows the icon of.</summary>
        public string Path => Link != "" ? Link : Package != "" && (Exe == "" || Package.Contains('!')) ? Apps + Package : Exe != "" ? Exe : Apps + Package;
    }
    public sealed record Open(nint Hwnd, string Title, bool Minimised, double Aspect, string Package, string Exe, uint Process);
    public const string Apps = @"shell:AppsFolder\";

    delegate bool Each(nint hwnd, nint data);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, nint data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] static extern nint GetWindow(nint hwnd, uint which);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int InternalGetWindowText(nint hwnd, char* text, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint GetPropW(nint hwnd, string name);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint hwnd, int what, out int value, int size);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint rights, bool inherit, uint id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(nint process, uint flags, char* name, ref uint size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetApplicationUserModelId(nint process, ref uint size, char* name);
    [StructLayout(LayoutKind.Sequential)] struct Placed { public int Size, Flags, Show; public Pt Min, Max; public Rc Normal; }
    [DllImport("user32.dll")] static extern bool GetWindowPlacement(nint hwnd, ref Placed p);

    [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PropKey(Guid set, uint id) { public Guid Set = set; public uint Id = id; }
    [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Kind, A, B, C; public nint Value, More; }
    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore { [PreserveSig] int GetCount(out uint n); [PreserveSig] int GetAt(uint i, out PropKey key); [PreserveSig] int GetValue(in PropKey key, out PropVariant v); }
    [DllImport("shell32.dll")] static extern int SHGetPropertyStoreForWindow(nint hwnd, in Guid iid, [MarshalAs(UnmanagedType.Interface)] out IPropertyStore store);
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant v);

    [ComImport, Guid("7e9fb0d3-919f-4307-ab2e-9b1860310c93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItem2
    {
        [PreserveSig] int BindToHandler(nint a, nint b, nint c, nint d); [PreserveSig] int GetParent(nint a); [PreserveSig] int GetDisplayName(uint a, nint b); [PreserveSig] int GetAttributes(uint a, nint b); [PreserveSig] int Compare(nint a, uint b, nint c);
        [PreserveSig] int GetPropertyStore(int a, nint b, nint c); [PreserveSig] int GetPropertyStoreWithCreateObject(int a, nint b, nint c, nint d); [PreserveSig] int GetPropertyStoreForKeys(nint a, uint b, int c, nint d, nint e); [PreserveSig] int GetPropertyDescriptionList(nint a, nint b, nint c);
        [PreserveSig] int Update(nint a); [PreserveSig] int GetProperty(in PropKey key, out PropVariant v);
    }

    static readonly PropKey Package = new(new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), 5), Target = new(new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), 2), Arguments = new(new("436F2667-14E2-4FEB-B30A-146C53B5B674"), 100);

    static string Words(ref PropVariant v)
    {
        var words = v.Kind == 31 ? Marshal.PtrToStringUni(v.Value) ?? "" : "";
        PropVariantClear(ref v);
        return words;
    }

    // ---- windows ----

    static readonly Dictionary<uint, (string Package, string Exe)> Programs = [];

    /// <summary>All windows that belong in a taskbar, those in front first. Called from one thread at a time.</summary>
    public static List<Open> All()
    {
        var found = new List<Open>();
        var processes = new HashSet<uint>();
        var text = new char[260];
        EnumWindows((hwnd, _) =>
        {
            if (!Belongs(hwnd)) return true;
            fixed (char* p = text)
            {
                // Doesn't wait for a program that is stuck.
                int n = InternalGetWindowText(hwnd, p, text.Length);
                if (n == 0) return true;
                GetWindowThreadProcessId(hwnd, out uint process);
                processes.Add(process);
                var (package, exe) = ProgramOf(process);
                if (Own(hwnd) is { Length: > 0 } own) package = own;
                bool small = IsIconic(hwnd);
                var place = new Placed { Size = sizeof(Placed) };
                Rc r = default;
                if (small && GetWindowPlacement(hwnd, ref place) && (place.Flags & 2) == 0) r = place.Normal; else GetWindowRect(hwnd, out r);
                if (small && (place.Flags & 2) != 0) r = WorkOn(hwnd);
                double wide = r.Right - r.Left, high = r.Bottom - r.Top;
                found.Add(new(hwnd, new string(p, 0, n), small, wide > 0 && high > 0 ? Math.Round(wide / high, 2) : 1.6, package, exe, process));
            }
            return true;
        }, 0);
        foreach (var gone in Programs.Keys.Where(k => !processes.Contains(k)).ToArray()) Programs.Remove(gone);
        return found;
    }
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint hwnd, int flags);
    static Rc WorkOn(nint hwnd) { var m = new Native.Monitor { Size = sizeof(Native.Monitor) }; return GetMonitorInfoW(MonitorFromWindow(hwnd, 2), ref m) ? m.Work : default; }

    static bool Belongs(nint hwnd)
    {
        if (!IsWindowVisible(hwnd)) return false;
        int ex = GetWindowLongW(hwnd, -20);
        bool forced = (ex & 0x40000) != 0;
        if (!forced && ((ex & (0x80 | 0x8000000)) != 0 || GetWindow(hwnd, 4) != 0)) return false;
        // On another desktop, or an app that Windows keeps ready without showing it.
        if (DwmGetWindowAttribute(hwnd, 14, out int cloaked, 4) == 0 && cloaked != 0) return false;
        // An app can take its window out of the taskbar.
        if (GetPropW(hwnd, "ITaskList_Deleted") != 0) return false;
        char* name = stackalloc char[64];
        return new string(name, 0, GetClassNameW(hwnd, name, 64)) is not ("Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "Windows.UI.Core.CoreWindow");
    }

    static (string Package, string Exe) ProgramOf(uint id)
    {
        if (Programs.TryGetValue(id, out var known)) return known;
        nint process = OpenProcess(0x1000, false, id); // only its name
        if (process == 0) return Programs[id] = ("", "");
        char* name = stackalloc char[1024];
        uint size = 1024;
        var exe = QueryFullProcessImageNameW(process, 0, name, ref size) ? new string(name, 0, (int)size) : "";
        size = 1024;
        var package = "";
        try { if (GetApplicationUserModelId(process, ref size, name) == 0 && size > 1) package = new string(name, 0, (int)size - 1); }
        catch (EntryPointNotFoundException) { } // not there under Wine
        CloseHandle(process);
        return Programs[id] = (package, exe);
    }

    /// <summary>The name an app gave to one window, such as that of a web app in a browser.</summary>
    static string Own(nint hwnd)
    {
        if (SHGetPropertyStoreForWindow(hwnd, typeof(IPropertyStore).GUID, out var store) != 0 || store == null) return "";
        try { return store.GetValue(Package, out var v) == 0 ? Words(ref v) : ""; }
        finally { Marshal.ReleaseComObject(store); }
    }

    // ---- which app ----

    /// <summary>These run other people's programs, so each of their windows is an app of its own.</summary>
    static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase) { "java.exe", "javaw.exe", "python.exe", "pythonw.exe", "py.exe", "pyw.exe", "wscript.exe", "mshta.exe", "mmc.exe", "rundll32.exe", "ApplicationFrameHost.exe" };
    public static bool IsHost(string exe) => Hosts.Contains(Path.GetFileName(exe));

    public static bool Same(App app, Open w)
    {
        if (app.Package != "" && w.Package != "") return app.Package.Equals(w.Package, StringComparison.OrdinalIgnoreCase);
        return app.Exe != "" && !IsHost(app.Exe) && app.Exe.Equals(w.Exe, StringComparison.OrdinalIgnoreCase);
    }

    public static App AppOf(Open w) => w.Package != "" ? new(w.Package, w.Package, w.Exe) : w.Exe == "" || IsHost(w.Exe) ? new("window:" + w.Process, "", w.Exe) : new(w.Exe, "", w.Exe);

    /// <summary>An app from what is kept of it: its name for Windows, its program, or a shortcut. Null when it isn't there any more.</summary>
    public static App? Find(string id)
    {
        if (id.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
        {
            if (!File.Exists(id) || SHCreateItemFromParsingName(id, 0, typeof(IShellItem2).GUID, out var it) != 0 || it is not IShellItem2 item) return null;
            string Of(in PropKey key) => item.GetProperty(key, out var v) == 0 ? Words(ref v) : "";
            var (package, exe, with) = (Of(Package), Of(Target), Of(Arguments));
            Marshal.ReleaseComObject(item);
            if (!exe.Contains('\\') || !File.Exists(exe)) exe = "";
            // The program alone is enough when the shortcut says nothing else. It stays even when the shortcut is gone.
            if (exe != "" && package == "" && with == "" && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !exe.EndsWith(@"\explorer.exe", StringComparison.OrdinalIgnoreCase)) return new(exe, "", exe);
            return new(id, package, exe, id);
        }
        if (id.Contains('\\')) return File.Exists(id) ? new(id, "", id) : null;
        return ShelfIcons.NameOf(Apps + id) != "" ? new(id, id, "") : null;
    }

    /// <summary>What to keep of an app that runs, so that it can be started again. Empty if it can't be.</summary>
    public static string Keep(App app) => app.Link != "" ? app.Link : app.Package != "" && ShelfIcons.NameOf(Apps + app.Package) != "" ? app.Package : IsHost(app.Exe) ? "" : app.Exe;

    public static string NameOf(App app)
    {
        if (app.Link != "") return Path.GetFileNameWithoutExtension(app.Link);
        if (app.Package != "" && ShelfIcons.NameOf(Apps + app.Package) is { Length: > 0 } name) return name;
        if (app.Exe == "") return "";
        try { if (FileVersionInfo.GetVersionInfo(app.Exe).FileDescription?.Trim() is { Length: > 0 and < 60 } said) return said; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return Path.GetFileNameWithoutExtension(app.Exe);
    }

    // ---- icons ----

    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern nint Ask(nint hwnd, uint msg, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32.dll")] static extern nint GetClassLongPtrW(nint hwnd, int which);
    [DllImport("user32.dll")] static extern bool DrawIconEx(nint dc, int x, int y, nint icon, int w, int h, uint step, nint brush, uint flags);

    public static SKImage? IconOf(App app, nint window)
    {
        SKImage? icon = null;
        if (!app.Id.StartsWith("window:")) icon = ShelfIcons.Load(app.Path, 256);
        if (icon == null && app.Exe != "" && !IsHost(app.Exe)) icon = ShelfIcons.Load(app.Exe, 256);
        icon ??= WindowIcon(window);
        if (icon == null) return null;
        var cut = DockApps.Trimmed(icon);
        if (cut != icon) icon.Dispose();
        return cut;
    }

    static SKImage? WindowIcon(nint hwnd)
    {
        if (hwnd == 0) return null;
        nint icon = 0;
        foreach (int which in new[] { 1, 2, 0 }) if (icon == 0 && Ask(hwnd, 0x7F, which, 0, 2, 100, out icon) == 0) break;
        if (icon == 0) icon = GetClassLongPtrW(hwnd, -14);
        if (icon == 0) return null;
        const int side = 64;
        nint dc = CreateCompatibleDC(0);
        var info = new BitmapInfo { Size = 40, Width = side, Height = -side, Planes = 1, Bits = 32 };
        nint made = CreateDIBSection(dc, ref info, 0, out nint bits, 0, 0);
        nint old = SelectObject(dc, made);
        try
        {
            if (made == 0 || !DrawIconEx(dc, 0, 0, icon, side, side, 0, 0, 3)) return null;
            var all = new Span<uint>((void*)bits, side * side);
            bool alpha = false;
            foreach (uint c in all) alpha |= c >> 24 != 0;
            // Very old icons have no see-through parts of their own kind.
            if (!alpha) foreach (ref uint c in all) if (c != 0) c |= 0xFF000000;
            return SKImage.FromPixelCopy(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul), bits, side * 4);
        }
        finally { SelectObject(dc, old); DeleteObject(made); DeleteDC(dc); }
    }

    // ---- what Windows' taskbar has ----

    /// <summary>The apps that are pinned to Windows' taskbar, in its order. Only looked at, to begin with the same ones.</summary>
    public static List<string> Pinned()
    {
        try
        {
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.lnk") : [];
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband");
            return DockApps.InOrder(files, k?.GetValue("Favorites") is byte[] raw ? DockApps.Kept(raw, files.Select(f => Path.GetFileName(f))) : []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return []; }
    }

    // ---- the bin ----

    [StructLayout(LayoutKind.Sequential)] struct BinInfo { public int Size; public long Bytes, Items; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHQueryRecycleBinW(string? root, ref BinInfo info);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHEmptyRecycleBinW(nint hwnd, string? root, uint flags);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct FileWork { public nint Hwnd; public uint What; public nint From, To; public ushort Flags; public int Stopped; public nint Names; public string? Title; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref FileWork w);

    public static bool BinFull() { var i = new BinInfo { Size = sizeof(BinInfo) }; return SHQueryRecycleBinW(null, ref i) == 0 && i.Items > 0; }
    /// <summary>Windows asks first.</summary>
    public static void EmptyBin(nint hwnd) => SHEmptyRecycleBinW(hwnd, null, 0);
    /// <summary>Into the bin, from where they can be taken out again. Windows asks before it deletes something that is too large for it.</summary>
    public static bool ToBin(string[] files, nint hwnd)
    {
        nint names = Marshal.StringToHGlobalUni(string.Join('\0', files) + "\0");
        try { var w = new FileWork { Hwnd = hwnd, What = 3, From = names, Flags = 0x40 | 0x4000 }; return SHFileOperationW(ref w) == 0 && w.Stopped == 0; }
        finally { Marshal.FreeHGlobal(names); }
    }

    // ---- opening files with an app ----

    [ComImport, Guid("2e941141-7f97-4756-ba1d-9decde894a3d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IActivation
    {
        [PreserveSig] int ActivateApplication([MarshalAs(UnmanagedType.LPWStr)] string app, [MarshalAs(UnmanagedType.LPWStr)] string? with, int options, out uint process);
        [PreserveSig] int ActivateForFile([MarshalAs(UnmanagedType.LPWStr)] string app, nint items, [MarshalAs(UnmanagedType.LPWStr)] string? verb, out uint process);
    }
    [DllImport("shell32.dll")] static extern int SHCreateShellItemArrayFromShellItem([MarshalAs(UnmanagedType.Interface)] object item, in Guid iid, out nint array);

    /// <summary>Opens files with an app from the Store.</summary>
    public static bool OpenWith(string package, string[] files)
    {
        try
        {
            if (Activator.CreateInstance(Type.GetTypeFromCLSID(new("45BA127D-10A8-46EA-8AB7-56EA9078943C"))!) is not IActivation starter) return false;
            bool any = false;
            foreach (var f in files)
            {
                if (SHCreateItemFromParsingName(f, 0, typeof(IShellItem).GUID, out var item) != 0 || SHCreateShellItemArrayFromShellItem(item, new("b63ea76d-1f85-456f-a19c-48159efa858b"), out nint array) != 0) continue;
                any |= starter.ActivateForFile(package, array, null, out _) >= 0;
                Marshal.Release(array);
            }
            return any;
        }
        catch (Exception e) when (e is COMException or InvalidCastException or PlatformNotSupportedException) { return false; }
    }
}
