using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace FaceUnlock;

/// <summary>
/// Puts the pill on the sign-in screen, in a window that takes no clicks and no keys. It reads what to show from
/// its input, one line at a time, and ends when that closes.
/// </summary>
static class PillWindow
{
    delegate IntPtr Proc(IntPtr window, uint message, IntPtr a, IntPtr b);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Class { public uint Style; public Proc Proc; public int ClassExtra, WindowExtra; public IntPtr Instance, Icon, Cursor, Back; public string? Menu; public string Name; }
    [StructLayout(LayoutKind.Sequential)] record struct Spot(int X, int Y);
    [StructLayout(LayoutKind.Sequential)] struct Message { public IntPtr Window; public uint Id; public IntPtr A, B; public uint Time; public Spot At; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }
    [StructLayout(LayoutKind.Sequential)]
    struct Bits { public int Size, Width, Height; public short Planes, Depth; public int Compression, Image, X, Y, Used, Important; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref Class c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowExW(uint ex, string name, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr extra);
    [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr window, uint message, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern bool PeekMessageW(out Message m, IntPtr window, uint min, uint max, uint remove);
    [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref Message m);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr window, int how);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")]
    static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Spot at, ref Spot size, IntPtr from, ref Spot origin, uint key, ref Blend blend, uint flags);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int what);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr how);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(int flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool SetThreadDesktop(IntPtr desktop);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetUserObjectInformationW(IntPtr o, int index, StringBuilder text, int bytes, out int needed);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Bits info, uint use, out IntPtr pixels, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();

    static readonly Proc Handler = DefWindowProcW; // kept here so it isn't collected
    static volatile string _line = "";
    static volatile bool _ended;

    /// <param name="calm">Animations are off for whoever locked the PC. Windows itself only answers for the system's own account here.</param>
    public static int Run(bool anyDesktop, bool calm)
    {
        if (calm) Motion.Reduced = true;
        SetProcessDpiAwarenessContext(-2 /* the DPI of the main screen */);
        new Thread(Read) { IsBackground = true }.Start();
        int result = 1;
        // The main thread already has a hidden window of its own, and such a thread can't move to another desktop.
        var t = new Thread(() =>
        {
            try { result = Show(anyDesktop); }
            catch (Exception e) { Store.Log("sign-in sign: " + e.Message); }
        });
        t.Start();
        t.Join();
        return result;
    }

    static void Read()
    {
        try
        {
            using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
            while (input.ReadLine() is { } line) _line = line;
        }
        catch (IOException) { }
        _ended = true;
    }

    /// <summary>The clock and the desktop itself are somewhere else, and nothing should show up there.</summary>
    static bool SignInScreen(out IntPtr desktop)
    {
        desktop = OpenInputDesktop(0, false, 0x10000000 /* GENERIC_ALL */);
        if (desktop == IntPtr.Zero) return false;
        var name = new StringBuilder(64);
        GetUserObjectInformationW(desktop, 2 /* UOI_NAME */, name, 128, out _);
        return name.ToString().Equals("Winlogon", StringComparison.OrdinalIgnoreCase);
    }

    static int Show(bool anyDesktop)
    {
        while (true)
        {
            bool there = SignInScreen(out var desktop);
            if (anyDesktop || there && SetThreadDesktop(desktop)) break;
            if (desktop != IntPtr.Zero) CloseDesktop(desktop);
            if (_ended) return 0;
            Thread.Sleep(40);
        }

        double scale = Math.Clamp(GetDpiForSystem() / 96.0, 1, 4);
        int w = (int)(Pill.Width * scale), h = (int)(Pill.Height * scale);
        var c = new Class { Proc = Handler, Name = "FaceUnlockPill" };
        RegisterClassW(ref c);
        // Layered, see-through to clicks, on top, never active, and not in any list of windows.
        var window = CreateWindowExW(0x00080000 | 0x20 | 0x8 | 0x08000000 | 0x80, c.Name, "FaceNotch", 0x80000000, 0, 0, w, h, 0, 0, 0, 0);
        if (window == IntPtr.Zero) { Store.Log("sign-in sign: no window, error " + Marshal.GetLastSystemError()); return 1; }
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var info = new Bits { Size = 40, Width = w, Height = -h, Planes = 1, Depth = 32 };
        var bitmap = CreateDIBSection(dc, ref info, 0, out var pixels, IntPtr.Zero, 0);
        if (bitmap == IntPtr.Zero) return 1;
        SelectObject(dc, bitmap);
        using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), pixels, w * 4);
        surface.Canvas.Scale((float)scale);

        var pill = new Pill();
        var clock = Stopwatch.StartNew();
        double last = 0, checkedAt = -1, endedAt = -1;
        bool visible = false, first = true;
        string line = "";
        while (true)
        {
            while (PeekMessageW(out var m, IntPtr.Zero, 0, 0, 1)) DispatchMessageW(ref m);
            double now = clock.Elapsed.TotalSeconds;
            if (now - checkedAt > 0.1)
            {
                checkedAt = now;
                bool here = SignInScreen(out var desktop) || anyDesktop;
                if (desktop != IntPtr.Zero) CloseDesktop(desktop);
                if (here != visible) { visible = here; ShowWindow(window, here ? 8 /* without becoming active */ : 0); }
                // Windows may put its own screen on top again.
                if (here) SetWindowPos(window, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
            }
            if (_line != line) pill.Say(line = _line, now);
            if (_ended && endedAt < 0) endedAt = now;
            // The check mark is drawn and the panel goes back up first, unless Windows is faster and takes the whole screen away.
            if (endedAt >= 0 && now - endedAt > (line == "yes" ? Pill.Done : 0)) pill.Leave();
            if (pill.Gone || endedAt >= 0 && now - endedAt > 3) return 0;

            pill.Step(now, now - last);
            last = now;
            if (visible && pill.Busy || first)
            {
                first = false;
                pill.Draw(surface.Canvas, now);
                surface.Canvas.Flush();
                Spot at = new((GetSystemMetrics(0) - w) / 2, 0), size = new(w, h), origin = default;
                var blend = new Blend { Alpha = 255, Format = 1 };
                UpdateLayeredWindow(window, IntPtr.Zero, ref at, ref size, dc, ref origin, 0, ref blend, 2);
                // In step with the screen where Windows allows it.
                if (DwmFlush() != 0 || clock.Elapsed.TotalSeconds - now < 0.004) Thread.Sleep(12);
            }
            else Thread.Sleep(40);
        }
    }
}
