using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>The icon by the clock.</summary>
sealed unsafe class Tray(nint hwnd, uint message)
{
    /// <summary>Sent to every window when the taskbar starts again. Icons have to be put back then.</summary>
    public static readonly uint Created = RegisterWindowMessageW("TaskbarCreated");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Data
    {
        public int Size; public nint Hwnd; public uint Id, Flags, Message; public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, Mask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
        public uint InfoFlags; public Guid Guid; public nint Balloon;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern bool Shell_NotifyIconW(uint what, ref Data d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint LoadImageW(nint instance, nint name, uint kind, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int what, uint dpi);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);

    [DllImport("user32.dll")] static extern nint CreateIconFromResourceEx(byte* bits, uint size, bool icon, uint version, int w, int h, uint flags);

    nint _icon;
    bool _on, _light;

    /// <summary>Whether the taskbar is light, which is chosen apart from the look of apps.</summary>
    static bool LightTaskbar()
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("SystemUsesLightTheme") is int and not 0;
    }

    /// <summary>The logo alone, in white on a dark taskbar and in black on a light one.</summary>
    static nint Drawn(bool light, int side)
    {
        using var from = typeof(Tray).Assembly.GetManifestResourceStream(light ? "tray-black.png" : "tray-white.png");
        if (from == null) return 0;
        var bytes = new byte[from.Length];
        from.ReadExactly(bytes);
        fixed (byte* b = bytes) return CreateIconFromResourceEx(b, (uint)bytes.Length, true, 0x30000, side, side, 0);
    }

    /// <summary>After a setting of Windows has changed: the taskbar may have gone from dark to light.</summary>
    public void Follow()
    {
        if (_icon == 0 || LightTaskbar() == _light) return;
        nint old = _icon;
        _icon = 0;
        Show();
        DestroyIcon(old);
    }

    Data Make() => new() { Size = Marshal.SizeOf<Data>(), Hwnd = hwnd, Id = 1, Tip = "", Info = "", Title = "" };

    public void Show()
    {
        if (_icon == 0)
        {
            int side = GetSystemMetricsForDpi(49, GetDpiForSystem()); // the size of small icons
            _icon = Drawn(_light = LightTaskbar(), side);
            if (_icon == 0) _icon = LoadImageW(GetModuleHandleW(null), 32512, 1, side, side, 0); // the program's own icon
        }
        var d = Make();
        d.Flags = 1 | 2 | 4 | 0x80; // message, icon, tip, and show that tip
        (d.Message, d.Icon, d.Tip) = (message, _icon, "FaceNotch");
        // Right after signing in the taskbar may not be there yet. Then Created tells when it is.
        if (_on) Shell_NotifyIconW(1, ref d); else _on = Shell_NotifyIconW(0, ref d);
        d.Version = 4;
        if (_on) Shell_NotifyIconW(4, ref d);
    }

    public void Again() { _on = false; Show(); }

    public void Hide()
    {
        if (_on) { var d = Make(); Shell_NotifyIconW(2, ref d); }
        if (_icon != 0) DestroyIcon(_icon);
        (_on, _icon) = (false, 0);
    }

    // Windows' own menus are dark in dark mode only for programs that ask for it. It has no official way to ask,
    // so this is found by number, and without it the menu is simply light.
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);
    [DllImport("uxtheme.dll", EntryPoint = "#136")] static extern void FlushMenuThemes();
    public static void DarkMenus()
    {
        if (Environment.OSVersion.Version.Build < 18362) return;
        try { SetPreferredAppMode(1); FlushMenuThemes(); } catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException) { }
    }
}
