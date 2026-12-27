using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// Shows a new wallpaper spreading over the old one, on each screen, in a window between the wallpaper and the icons that clicks
/// go through. Everything happens on the thread that hangs the wallpaper. Whatever goes wrong, there is simply no show, and the
/// wallpaper changes as it always did.
/// </summary>
sealed class WallReveal
{
    const string Name = "FaceUnlockNotchReveal";

    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool ScreenToClient(nint hwnd, ref Pt p);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int which);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    // For a window inside another, no new place is given: it stays where it was made.
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(nint hwnd, nint screen, nint at, ref Sz size, nint source, ref Pt from, int key, ref Blend blend, int flags);

    static WndProc? _proc;
    static readonly object Once = new();

    /// <summary>What screens of the same size, with the circle from the same place, show.</summary>
    sealed class Sheet
    {
        public int W, H;
        public SKPoint From;
        public nint Dc, Bitmap;
        public SKImage? Next;
        public SKSurface? Surface;
        public Reveal? Reveal;
    }

    readonly List<Sheet> _sheets = [];
    readonly List<(nint Hwnd, Sheet Shows)> _windows = [];
    readonly Func<bool> _stop;

    WallReveal(Func<bool> stop) => _stop = stop;

    /// <summary>
    /// Plays it, and leaves the new picture lying over the desktop. Then the wallpaper is set, and <see cref="Leave"/> takes it away.
    /// Null when it isn't the time for a show, or it couldn't be played.
    /// </summary>
    /// <param name="stop">Asked before every frame: the screen got locked, for example.</param>
    public static WallReveal? Play(string file, Func<bool> stop)
    {
        var show = new WallReveal(stop);
        try
        {
            if (!show.Unwanted() && show.Make(file) && show.Grow()) return show;
        }
        catch (Exception e) { Debug.WriteLine(e); }
        show.Clear();
        return null;
    }

    bool Unwanted() => _stop()
        || GetSystemPowerStatus(out var power) && power.Saver == 1
        || GetSystemMetrics(0x1000) != 0; // on another PC's screen

    bool Make(string file)
    {
        // A photo that says it lies on its side would come in sideways.
        using (var codec = SKCodec.Create(file)) if (codec == null || codec.EncodedOrigin != SKEncodedOrigin.TopLeft) return false;
        if (!MovingWalls.Under(out nint parent, out nint icons, out bool raised)) return false;
        lock (Once)
        {
            if (_proc == null)
            {
                WndProc proc = Said;
                var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = proc, Instance = GetModuleHandleW(null), Name = Name };
                if (RegisterClassExW(ref c) == 0) return false;
                _proc = proc;
            }
        }
        GetCursorPos(out var pointer);
        // The pictures first: once a window of ours is inside the desktop, nothing should take long.
        var screens = new List<(Rc Room, Sheet Sheet)>();
        foreach (var monitor in Shell.Monitors())
        {
            var room = MonitorRect(monitor);
            int w = room.Right - room.Left, h = room.Bottom - room.Top;
            if (w < 64 || h < 64) return false;
            // From the pointer on its screen, and from the middle on the others.
            bool here = pointer.X >= room.Left && pointer.X < room.Right && pointer.Y >= room.Top && pointer.Y < room.Bottom;
            var from = here ? new SKPoint(pointer.X - room.Left, pointer.Y - room.Top) : new SKPoint(w / 2f, h / 2f);
            var sheet = _sheets.Find(s => s.W == w && s.H == h && s.From == from);
            if (sheet == null)
            {
                sheet = new() { W = w, H = h, From = from, Reveal = new(w, h, from) };
                _sheets.Add(sheet);
                sheet.Next = _sheets.Find(s => s != sheet && s.W == w && s.H == h)?.Next ?? Wallpapers.Read(file, w, h);
                if (sheet.Next == null) return false;
                sheet.Dc = CreateCompatibleDC(0);
                var info = new BitmapInfo { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
                sheet.Bitmap = CreateDIBSection(sheet.Dc, ref info, 0, out nint bits, 0, 0);
                if (sheet.Bitmap == 0) return false;
                SelectObject(sheet.Dc, sheet.Bitmap);
                sheet.Surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), bits, w * 4);
                if (sheet.Surface == null) return false;
                sheet.Surface.Canvas.Clear(SKColors.Transparent);
            }
            screens.Add((room, sheet));
        }
        foreach (var (room, sheet) in screens)
        {
            int w = sheet.W, h = sheet.H;
            var at = new Pt { X = room.Left, Y = room.Top };
            ScreenToClient(parent, ref at);
            // A child, disabled, layered, and clicks go through it.
            nint hwnd = CreateWindowExW(0x80000 | 0x20 | 0x8000000 | 0x4, Name, "", 0x40000000 | 0x04000000 | 0x08000000, at.X, at.Y, w, h, parent, 0, GetModuleHandleW(null), 0);
            if (hwnd == 0) return false;
            _windows.Add((hwnd, sheet));
            // Just below the icons. Where they are not in the same window, on top of what moves there.
            SetWindowPos(hwnd, raised ? icons : 0, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        }
        return _windows.Count > 0;
    }

    bool Grow()
    {
        if (!Show(255)) return false;
        foreach (var (hwnd, _) in _windows) ShowWindow(hwnd, 8);
        var clock = Stopwatch.StartNew();
        double t;
        do
        {
            if (_stop()) return false;
            t = Math.Min(1, clock.Elapsed.TotalSeconds / Reveal.Seconds);
            foreach (var s in _sheets) { s.Reveal!.Paint(s.Surface!.Canvas, s.Next!, t); s.Surface.Flush(); }
            GdiFlush();
            if (!Show(255)) return false;
            Frame();
        }
        while (t < 1);
        // The pictures are on the sheets now.
        foreach (var next in _sheets.Select(s => s.Next).Distinct()) next?.Dispose();
        foreach (var s in _sheets) s.Next = null;
        return true;
    }

    bool Show(byte alpha)
    {
        foreach (var (hwnd, sheet) in _windows)
        {
            var size = new Sz { W = sheet.W, H = sheet.H };
            var from = new Pt();
            var blend = new Blend { Alpha = alpha, Format = 1 };
            if (!UpdateLayeredWindow(hwnd, 0, 0, ref size, sheet.Dc, ref from, 0, ref blend, 2)) return false;
        }
        return true;
    }

    /// <summary>One frame of the screen. A window inside the desktop has to keep hearing what is said to it all along.</summary>
    static void Frame()
    {
        var since = Stopwatch.StartNew();
        while (PeekMessageW(out var m, 0, 0, 0, 1)) { TranslateMessage(ref m); DispatchMessageW(ref m); }
        DwmFlush();
        if (since.Elapsed.TotalMilliseconds < 3) Thread.Sleep(12);
    }

    static void Stay(double seconds, Func<bool> stop)
    {
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < seconds && !stop()) Frame();
    }

    /// <summary>
    /// Stays until Windows has its own wallpaper up, which it fades in by itself underneath, then goes softly and gives
    /// everything back. Should Windows lay it out a little differently, this is a blend and no jump.
    /// </summary>
    public void Leave()
    {
        try
        {
            Stay(1.4, _stop);
            var clock = Stopwatch.StartNew();
            while (clock.Elapsed.TotalSeconds < 0.25 && !_stop() && _windows.All(w => IsWindow(w.Hwnd)) && Show((byte)(255 * (1 - clock.Elapsed.TotalSeconds / 0.25)))) Frame();
        }
        catch (Exception e) { Debug.WriteLine(e); }
        finally { Clear(); }
    }

    void Clear()
    {
        foreach (var (hwnd, _) in _windows) if (IsWindow(hwnd)) DestroyWindow(hwnd);
        _windows.Clear();
        foreach (var next in _sheets.Select(s => s.Next).Distinct()) next?.Dispose();
        foreach (var s in _sheets)
        {
            s.Surface?.Dispose();
            if (s.Dc != 0) DeleteDC(s.Dc);
            if (s.Bitmap != 0) DeleteObject(s.Bitmap);
        }
        _sheets.Clear();
    }

    static nint Said(nint hwnd, uint msg, nint w, nint l) => msg switch
    {
        0x84 => -1, // clicks go to the desktop
        0x21 => 3,
        0x14 => 1,
        _ => DefWindowProcW(hwnd, msg, w, l)
    };
}
