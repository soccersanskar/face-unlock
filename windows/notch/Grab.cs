using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// Freezes and dims the screens, and lets the user drag a box around something. The picture of the screens only lives in
/// memory, and only for as long as this is open.
/// </summary>
sealed unsafe class Grab
{
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int which);
    [DllImport("user32.dll")] static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool UpdateWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool InvalidateRect(nint hwnd, in Rc area, bool erase);
    [DllImport("user32.dll")] static extern nint BeginPaint(nint hwnd, out Paint p);
    [DllImport("user32.dll")] static extern bool EndPaint(nint hwnd, in Paint p);
    [DllImport("user32.dll")] static extern int FillRect(nint dc, in Rc area, nint brush);
    [DllImport("user32.dll")] static extern nint SetTimer(nint hwnd, nint id, uint ms, nint zero);
    [DllImport("gdi32.dll")] static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, uint how);
    [DllImport("gdi32.dll")] static extern int ExcludeClipRect(nint dc, int l, int t, int r, int b);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")] static extern nint GetStockObject(int which);
    [StructLayout(LayoutKind.Sequential)] struct Paint { public nint Dc; public int Erase; public Rc Area; public int A, B; public fixed byte More[32]; }

    const string ClassName = "FaceUnlockNotchGrab";
    const uint Copy = 0xCC0020, WithLayers = 0x40000000;
    const double FadeIn = 0.13, FadeOut = 0.1;

    static WndProc? _made; // kept, or it would be cleaned up while Windows still calls it
    static Grab? _open;

    // For picking a color: nothing is dimmed, and a magnifying glass follows the pointer.
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    readonly Action<SKColor>? _picked;
    SKColor? _taken;
    readonly int _way;
    SKRectI _glass;

    readonly Action<SKBitmap?> _done;
    readonly int _x, _y, _w, _h;
    readonly double _scale;
    readonly bool _calm;
    nint _hwnd, _bright, _dim, _brightMap, _dimMap, _brightBits, _dimBits;
    nint _before;
    Rc _box;
    Pt _from;
    bool _dragging, _active, _leaving;
    long _since;
    byte _alpha;

    /// <summary>True while the screens are frozen.</summary>
    public static bool Open => _open != null;

    /// <param name="done">Gets the picture inside the box, or null if the user thought better of it. It is the receiver's to dispose.</param>
    /// <returns>False if the screens can't be looked at now.</returns>
    public static bool Start(bool calm, Action<SKBitmap?> done)
    {
        if (_open != null) { _open.Leave(null); return true; }
        var g = new Grab(calm, done);
        if (g.Show()) return true;
        g.Free();
        return false;
    }

    /// <summary>Picks the color of one point instead. Nothing is said if the user thought better of it.</summary>
    public static bool Pick(bool calm, int way, Action<SKColor> picked)
    {
        var g = new Grab(calm, _ => { }, picked, way);
        if (g.Show()) return true;
        g.Free();
        return false;
    }

    public static void Cancel() => _open?.Leave(null);

    Grab(bool calm, Action<SKBitmap?> done, Action<SKColor>? picked = null, int way = 0)
    {
        (_calm, _done, _picked, _way) = (calm, done, picked, way);
        (_x, _y, _w, _h) = (GetSystemMetrics(76), GetSystemMetrics(77), GetSystemMetrics(78), GetSystemMetrics(79));
        GetCursorPos(out var p);
        _scale = GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
    }

    bool Show()
    {
        if (_w <= 0 || _h <= 0) return false;
        (_bright, _brightMap, _brightBits) = Canvas();
        (_dim, _dimMap, _dimBits) = Canvas();
        if (_brightBits == 0 || _dimBits == 0) return false;
        nint screen = GetDC(0);
        bool seen = BitBlt(_bright, 0, 0, _w, _h, screen, _x, _y, Copy | WithLayers);
        ReleaseDC(0, screen);
        if (!seen) return false;
        BitBlt(_dim, 0, 0, _w, _h, _bright, 0, 0, Copy);
        GdiFlush(); // both are read and written directly from here on
        Dim();
        if (_picked != null && GetCursorPos(out var p)) Glass(new() { X = p.X - _x, Y = p.Y - _y }, false);

        var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _made ??= Handle, Instance = GetModuleHandleW(null), Cursor = LoadCursorW(0, 32515), Name = ClassName };
        RegisterClassExW(ref c); // fails the second time, because it's still there
        _open = this;
        _before = GetForegroundWindow();
        _hwnd = CreateWindowExW(0x80000 | 0x8 | 0x80, ClassName, _picked != null ? "Pick a color" : "Copy text from the screen", 0x80000000, _x, _y, _w, _h, 0, 0, c.Instance, 0);
        if (_hwnd == 0) { _open = null; return false; }
        _since = Environment.TickCount64;
        // The whole of it fades, and because it shows the same picture that looks like the screens getting darker.
        SetLayeredWindowAttributes(_hwnd, 0, _calm ? (byte)255 : (byte)0, 2);
        ShowWindow(_hwnd, 5);
        UpdateWindow(_hwnd);
        SetForegroundWindow(_hwnd);
        SetFocus(_hwnd);
        SetTimer(_hwnd, 1, 15, 0);
        return true;
    }

    (nint Dc, nint Map, nint Bits) Canvas()
    {
        nint dc = CreateCompatibleDC(0);
        var info = new BitmapInfo { Size = 40, Width = _w, Height = -_h, Planes = 1, Bits = 32 };
        nint map = CreateDIBSection(dc, ref info, 0, out nint bits, 0, 0);
        if (map != 0) SelectObject(dc, map);
        return (dc, map, map == 0 ? 0 : bits);
    }

    SKImageInfo Info => new(_w, _h, SKColorType.Bgra8888, SKAlphaType.Opaque);

    /// <summary>The same picture, darker, with a line that says what to do.</summary>
    void Dim()
    {
        using var s = SKSurface.Create(Info, _dimBits, _w * 4);
        if (_picked == null) s.Canvas.DrawColor(new SKColor(0, 0, 0, 118), SKBlendMode.SrcOver);
        Say(s.Canvas);
        s.Canvas.Flush();
    }

    Pt? _said; // the hint stays on the screen it began on
    void Say(SKCanvas g)
    {
        if (_said == null) { GetCursorPos(out var now); _said = now; }
        var p = _said.Value;
        var screen = MonitorRect(MonitorFromPoint(p, 2));
        g.Save();
        g.Translate((screen.Left + screen.Right) / 2f - _x, screen.Top - _y);
        g.Scale((float)_scale);
        const string way = "Esc to cancel";
        var words = _picked != null ? "Click a color to copy it" : "Drag over the words you want to copy";
        float w1 = Text.Width(words, 14, SKFontStyleWeight.SemiBold), w = w1 + Text.Width(way, 14, SKFontStyleWeight.Normal) + 58;
        var at = SKRect.Create(-w / 2, 64, w, 40);
        using (var back = new SKPaint { Color = new(12, 12, 13, 240), IsAntialias = true }) g.DrawRoundRect(at, 20, 20, back);
        using (var edge = new SKPaint { Color = SKColors.White.WithAlpha(36), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1 }) g.DrawRoundRect(at, 20, 20, edge);
        Text.Draw(g, words, at.Left + 20, 89, 14, SKColors.White, 1, SKFontStyleWeight.SemiBold);
        Text.Draw(g, way, at.Left + 38 + w1, 89, 14, SKColors.White, 0.55);
        g.Restore();
    }

    SKColor? Color(int x, int y) => x < 0 || y < 0 || x >= _w || y >= _h ? null : new SKColor(((uint*)_brightBits)[(long)y * _w + x] | 0xFF000000);

    /// <summary>Moves the magnifying glass. It's drawn into the picture that is shown, so nothing flickers.</summary>
    void Glass(Pt at, bool show = true)
    {
        var screen = MonitorRect(MonitorFromPoint(new() { X = at.X + _x, Y = at.Y + _y }, 2));
        float scale = (float)_scale;
        var place = Loupe.Place(at.X, at.Y, new SKRect(screen.Left - _x, screen.Top - _y, screen.Right - _x, screen.Bottom - _y), scale);
        var (was, now) = (_glass, Loupe.Around(place, scale));
        if (_glass.Width > 0) { BitBlt(_dim, was.Left, was.Top, was.Width, was.Height, _bright, was.Left, was.Top, Copy); GdiFlush(); }
        using (var s = SKSurface.Create(Info, _dimBits, _w * 4))
        {
            if (_glass.Width > 0) { s.Canvas.Save(); s.Canvas.ClipRect(was); Say(s.Canvas); s.Canvas.Restore(); }
            Loupe.Draw(s.Canvas, place, scale, at.X, at.Y, Color, _way);
            s.Canvas.Flush();
        }
        _glass = now;
        if (!show) return;
        // Both at once, or the old one would linger for a moment.
        foreach (var r in new[] { was, now }) InvalidateRect(_hwnd, new Rc { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom }, false);
        UpdateWindow(_hwnd);
    }

    /// <summary>The mouse, and the keys that move it point by point. True if it was one of those.</summary>
    bool Picking(uint msg, nint w, Pt at)
    {
        if (_picked == null || _leaving) return false;
        switch (msg)
        {
            case 0x200: Glass(at); return true;
            case 0x201: Take(at); return true;
            case 0x100 when w is 0x0D or 0x20 or >= 0x25 and <= 0x28:
                if (!GetCursorPos(out var p)) return true;
                if (w is 0x0D or 0x20) { Take(new() { X = p.X - _x, Y = p.Y - _y }); return true; }
                int far = (GetKeyState(0x10) & 0x8000) != 0 ? 10 : 1;
                SetCursorPos(p.X + (w == 0x25 ? -far : w == 0x27 ? far : 0), p.Y + (w == 0x26 ? -far : w == 0x28 ? far : 0));
                return true;
        }
        return false;
    }

    void Take(Pt at)
    {
        if (Color(at.X, at.Y) is not { } color) return;
        _taken ??= color; // told once the screen is clear again
        Leave(null);
    }

    int Line => Math.Max(1, (int)Math.Round(1.5 * _scale));

    static nint Handle(nint hwnd, uint msg, nint w, nint l)
    {
        if (_open is not { } g || g._hwnd != 0 && g._hwnd != hwnd) return DefWindowProcW(hwnd, msg, w, l);
        var at = new Pt { X = (short)l, Y = (short)(l >> 16) };
        if (g.Picking(msg, w, at)) return 0;
        switch (msg)
        {
            case 0x0F: g.Draw(hwnd); return 0;
            case 0x14: return 1;
            case 0x113: g.Tick(); return 0;
            case 0x201: if (!g._leaving) { (g._dragging, g._from) = (true, at); SetCapture(hwnd); g.Change(default); } return 0;
            case 0x200: if (g._dragging) g.Change(g.Box(at)); return 0;
            case 0x202:
                if (!g._dragging) return 0;
                g._dragging = false;
                ReleaseCapture();
                g.Change(g.Box(at));
                // A click, or a hand that trembled, isn't a box yet.
                if (g._box.Right - g._box.Left < 8 || g._box.Bottom - g._box.Top < 8) g.Change(default); else g.Leave(g.Cut());
                return 0;
            case 0x205: case 0x10: g.Leave(null); return 0;
            case 0x02: if (_open == g) { _open = null; g.Free(); } return 0;
            case 0x100: if (w == 0x1B) g.Leave(null); return 0;
            case 0x06: if ((w & 0xFFFF) != 0) g._active = true; else if (g._active) g.Leave(null); return 0; // another window came in front
            case 0x215: if (g._dragging) { g._dragging = false; g.Change(default); } return 0;
            case 0x7E: g.Leave(null); return 0; // the screens changed
            case 0x2E0: return 0; // it covers screens of different scales, so none of them is right
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    Rc Box(Pt to) => new()
    {
        Left = Math.Clamp(Math.Min(_from.X, to.X), 0, _w), Top = Math.Clamp(Math.Min(_from.Y, to.Y), 0, _h),
        Right = Math.Clamp(Math.Max(_from.X, to.X), 0, _w), Bottom = Math.Clamp(Math.Max(_from.Y, to.Y), 0, _h)
    };

    void Change(Rc box)
    {
        foreach (var r in new[] { _box, box })
            if (r.Right > r.Left && r.Bottom > r.Top) InvalidateRect(_hwnd, new Rc { Left = r.Left - Line, Top = r.Top - Line, Right = r.Right + Line, Bottom = r.Bottom + Line }, false);
        _box = box;
    }

    void Draw(nint hwnd)
    {
        nint dc = BeginPaint(hwnd, out var p);
        var (a, b, t) = (p.Area, _box, Line);
        void Part(nint from, Rc r) => BitBlt(dc, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, from, r.Left, r.Top, Copy);
        if (b.Right > b.Left && b.Bottom > b.Top)
        {
            // Every point is painted once, so nothing flickers.
            Part(_bright, b);
            nint white = GetStockObject(0);
            foreach (var r in new Rc[]
            {
                new() { Left = b.Left - t, Top = b.Top - t, Right = b.Right + t, Bottom = b.Top }, new() { Left = b.Left - t, Top = b.Bottom, Right = b.Right + t, Bottom = b.Bottom + t },
                new() { Left = b.Left - t, Top = b.Top, Right = b.Left, Bottom = b.Bottom }, new() { Left = b.Right, Top = b.Top, Right = b.Right + t, Bottom = b.Bottom }
            }) FillRect(dc, r, white);
            ExcludeClipRect(dc, b.Left - t, b.Top - t, b.Right + t, b.Bottom + t);
        }
        Part(_dim, a);
        EndPaint(hwnd, p);
    }

    /// <summary>Moves the fading along. Its own timer does that too while a menu is open.</summary>
    public static void Step() => _open?.Tick();

    void Tick()
    {
        double t = (Environment.TickCount64 - _since) / 1000.0, seen = _leaving ? 1 - t / FadeOut : t / FadeIn;
        if (_leaving && (seen <= 0 || _calm)) { End(); return; }
        byte alpha = (byte)(255 * Math.Clamp(seen, 0, 1));
        if (!_calm && alpha != _alpha) SetLayeredWindowAttributes(_hwnd, 0, _alpha = alpha, 2);
        // Also when Windows didn't give it the keyboard.
        if (!_leaving && (GetAsyncKeyState(0x1B) & 0x8000) != 0) Leave(null);
    }

    SKBitmap Cut()
    {
        var cut = new SKBitmap(new SKImageInfo(_box.Right - _box.Left, _box.Bottom - _box.Top, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using var all = SKImage.FromPixels(Info, _brightBits, _w * 4);
        all.ReadPixels(cut.Info, cut.GetPixels(), cut.RowBytes, _box.Left, _box.Top);
        return cut;
    }

    void Leave(SKBitmap? picture)
    {
        if (_leaving) { picture?.Dispose(); return; }
        _leaving = true;
        _since = Environment.TickCount64;
        if (_dragging) { _dragging = false; ReleaseCapture(); }
        _done(picture);
    }

    void End()
    {
        _open = null;
        // The keyboard goes back to where it was, ready to paste.
        if (_before != 0 && GetForegroundWindow() == _hwnd) SetForegroundWindow(_before);
        DestroyWindow(_hwnd);
        Free();
        if (_taken is { } c) _picked!(c);
    }

    void Free()
    {
        foreach (var dc in new[] { _bright, _dim }) if (dc != 0) DeleteDC(dc);
        foreach (var map in new[] { _brightMap, _dimMap }) if (map != 0) DeleteObject(map);
    }
}
