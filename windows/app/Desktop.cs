using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace FaceUnlock;

/// <summary>The windows on the desktop and which app each belongs to.</summary>
static class Desktop
{
    public delegate bool Visit(nint window, nint extra);
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] public static extern bool EnumWindows(Visit visit, nint extra);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(nint parent, Visit visit, nint extra);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] public static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] public static extern bool ShowWindowAsync(nint window, int how);
    [DllImport("user32.dll")] static extern nint GetWindow(nint window, uint which);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern nint GetWindowLong(nint window, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint window, StringBuilder text, int most);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out Rect r);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint window, int which, out Rect r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint window, int which, out int value, int size);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(nint process, int flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);

    /// <summary>Windows' own parts and FaceNotch itself. Covering one of these would lock the desktop.</summary>
    static readonly HashSet<string> Never = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer.exe", "faceunlock.exe", "faceunlocknotch.exe", "facenotchbar.exe", "facenotchstart.exe", "logonui.exe", "lockapp.exe",
        "consent.exe", "shellexperiencehost.exe", "startmenuexperiencehost.exe", "searchhost.exe", "textinputhost.exe", "applicationframehost.exe"
    };

    public static bool MayLock(string exe) => !Never.Contains(exe);

    static string Path_(uint id)
    {
        var p = OpenProcess(0x1000 /* query, limited */, false, id);
        if (p == 0) return "";
        try
        {
            var name = new StringBuilder(1024);
            int size = name.Capacity;
            return QueryFullProcessImageNameW(p, 0, name, ref size) ? name.ToString() : "";
        }
        finally { CloseHandle(p); }
    }

    /// <summary>The program a window belongs to. Store apps sit in a frame of Windows' own, so look inside that.</summary>
    static (uint Id, string Path) Owner(nint window)
    {
        GetWindowThreadProcessId(window, out var id);
        var path = Path_(id);
        if (Path.GetFileName(path.Replace('\\', Path.DirectorySeparatorChar)).Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase))
        {
            uint frame = id;
            EnumChildWindows(window, (child, _) =>
            {
                GetWindowThreadProcessId(child, out var inner);
                if (inner == frame) return true;
                (id, path) = (inner, Path_(inner));
                return false;
            }, 0);
        }
        return (id, path);
    }

    public static string? Exe(nint window)
    {
        if (window == 0) return null;
        var path = Owner(window).Path;
        return path == "" ? null : Path.GetFileName(path).ToLowerInvariant();
    }

    /// <summary>A window a person would count as one: visible or minimized, with a title, not a tool or a hidden one.</summary>
    static bool Counts(nint w)
    {
        if (!IsWindowVisible(w)) return false;
        if ((GetWindowLong(w, -20 /* extended style */) & 0x80 /* tool window */) != 0) return false;
        if (GetWindow(w, 4 /* owner */) != 0) return false;
        if (DwmGetWindowAttribute(w, 14 /* cloaked */, out int cloaked, 4) == 0 && cloaked != 0) return false;
        var title = new StringBuilder(2);
        return GetWindowTextW(w, title, title.Capacity) > 0;
    }

    public static List<nint> Windows(string exe)
    {
        var all = new List<nint>();
        EnumWindows((w, _) =>
        {
            if (Counts(w) && string.Equals(Exe(w), exe, StringComparison.OrdinalIgnoreCase)) all.Add(w);
            return true;
        }, 0);
        return all;
    }

    /// <summary>Where the window is seen, in real pixels, without the invisible edge around it.</summary>
    public static Rect Area(nint window) =>
        DwmGetWindowAttribute(window, 9 /* extended frame */, out Rect r, 16) == 0 ? r : GetWindowRect(window, out r) ? r : default;

    /// <summary>The name a program gives itself, such as "Discord".</summary>
    public static string NameOf(string path)
    {
        try
        {
            var said = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            if (!string.IsNullOrEmpty(said) && said.Length <= 40) return said;
        }
        catch (Exception e) when (e is IOException or ArgumentException or Win32Exception) { }
        var name = Path.GetFileNameWithoutExtension(path);
        return name == "" ? path : char.ToUpperInvariant(name[0]) + name[1..];
    }

    public static IReadOnlyList<LockedApp> RunningApps()
    {
        var found = new Dictionary<string, LockedApp>(StringComparer.OrdinalIgnoreCase);
        EnumWindows((w, _) =>
        {
            if (!Counts(w)) return true;
            var path = Owner(w).Path;
            var exe = Path.GetFileName(path).ToLowerInvariant();
            if (exe != "" && MayLock(exe)) found.TryAdd(exe, new(exe, NameOf(path)));
            return true;
        }, 0);
        return [.. found.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
