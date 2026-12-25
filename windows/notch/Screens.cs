using System.ComponentModel;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>A see-through window that a notch is painted in.</summary>
sealed class Pane(nint hwnd) : IDisposable
{
    readonly nint _dc = CreateCompatibleDC(0);
    nint _bitmap;
    SKSurface? _surface;
    int _wide, _high;
    bool _shown;

    /// <param name="middle">Where its middle is on the desktop, which can be between two dots while it flows.</param>
    /// <param name="top">The upper edge of its screen.</param>
    public void Paint(NotchView view, double middle, int top, double scale)
    {
        if (!view.Visible) { if (_shown) { ShowWindow(hwnd, 0); _shown = false; } return; }
        var (w, h) = view.Extent;
        int half = (int)Math.Ceiling(w * scale / 2) + (view.Flowing ? 1 : 0), pw = half * 2, ph = Math.Max(1, (int)Math.Ceiling(h * scale));
        Room(pw, ph);
        // On its way it can be between two dots of the screen, and otherwise never, so that it's sharp.
        double whole = Math.Floor(middle);
        var g = _surface!.Canvas;
        g.ResetMatrix();
        g.Save();
        g.ClipRect(SKRect.Create(pw, ph));
        g.Clear(SKColors.Transparent);
        g.Translate(half + (view.Flowing ? (float)(middle - whole) : 0), 0);
        g.Scale((float)scale);
        view.Draw(g);
        g.Restore();
        g.Flush();

        var at = new Pt { X = (int)whole - half, Y = top };
        var size = new Sz { W = pw, H = ph };
        var from = new Pt();
        var blend = new Blend { Alpha = 255, Format = 1 };
        UpdateLayeredWindow(hwnd, 0, ref at, ref size, _dc, ref from, 0, ref blend, 2);
        if (!_shown) { SetWindowPos(hwnd, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40); _shown = true; }
    }

    /// <summary>Makes sure the picture is big enough. It only ever grows.</summary>
    void Room(int w, int h)
    {
        if (w <= _wide && h <= _high) return;
        _wide = Math.Max(w, _wide) + 64;
        _high = Math.Max(h, _high) + 32;
        _surface?.Dispose();
        var info = new BitmapInfo { Size = 40, Width = _wide, Height = -_high, Planes = 1, Bits = 32 };
        nint made = CreateDIBSection(_dc, ref info, 0, out nint bits, 0, 0);
        if (made == 0) throw new Win32Exception("Could not make the picture for the notch.");
        SelectObject(_dc, made);
        if (_bitmap != 0) DeleteObject(_bitmap);
        _bitmap = made;
        _surface = SKSurface.Create(new SKImageInfo(_wide, _high, SKColorType.Bgra8888, SKAlphaType.Premul), bits, _wide * 4);
    }

    public void Dispose()
    {
        _surface?.Dispose();
        DeleteDC(_dc);
        if (_bitmap != 0) DeleteObject(_bitmap);
    }
}

/// <summary>Which screens it is on.</summary>
sealed unsafe partial class Shell
{
    const int OnMain = 0, OnPointers = 1, OnSecond = 2, OnAll = 3;

    /// <summary>The closed notch on another screen, while it's on all of them.</summary>
    sealed class Twin(nint hwnd, nint monitor)
    {
        public readonly nint Hwnd = hwnd;
        public readonly Pane Pane = new(hwnd);
        public readonly NotchView View = new();
        public nint Monitor = monitor;
        public Rc Screen;
        public double Scale = 1;
    }
    readonly List<Twin> _twins = [];
    bool _twinClass;
    bool TwinsMove => _twins.Any(t => t.View.Moving);
    bool TwinsDance => _twins.Any(t => t.View.Dancing);

    delegate bool EachMonitor(nint monitor, nint dc, nint rect, nint data);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint dc, nint clip, EachMonitor each, nint data);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);
    static List<nint> Monitors()
    {
        var all = new List<nint>();
        EnumDisplayMonitors(0, 0, (m, _, _, _) => { all.Add(m); return true; }, 0);
        return all;
    }

    double ScaleOn(nint monitor, Rc r)
    {
        double scale = (GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1) * settings.Scale;
        // It has to fit a small screen too.
        return r.Right > r.Left ? Math.Min(scale, (r.Right - r.Left) / 540.0) : scale;
    }

    /// <summary>The screen it belongs on. One that isn't there any more is replaced by the main one.</summary>
    nint Wanted()
    {
        var p = new Pt();
        nint main = MonitorFromPoint(p, 1);
        if (settings.Screen == OnPointers) { GetCursorPos(out p); return MonitorFromPoint(p, 1); }
        if (settings.Screen == OnMain) return main;
        var all = Monitors();
        if (settings.Screen == OnAll) return all.Contains(_monitor) ? _monitor : main;
        nint second = all.FirstOrDefault(m => m != main);
        return second != 0 ? second : main;
    }

    /// <summary>Adds the twins that are missing, and lets those that aren't wanted any more go up and away.</summary>
    void Pair()
    {
        if (settings.Screen != OnAll && _twins.Count == 0) return;
        var all = settings.Screen == OnAll ? Monitors() : [];
        foreach (var t in _twins)
        {
            bool stays = all.Contains(t.Monitor) && t.Monitor != _monitor;
            if (t.View.Rising == stays) { t.View.Rising = !stays; _dirty = true; }
            if (!stays) continue;
            var r = MonitorRect(t.Monitor);
            double scale = ScaleOn(t.Monitor, r);
            if (!r.Equals(t.Screen) || scale != t.Scale) (t.Screen, t.Scale, _dirty) = (r, scale, true);
        }
        foreach (var m in all)
        {
            if (m == _monitor || _twins.Any(t => t.Monitor == m)) continue;
            const string name = ClassName + "Twin"; // another name, so that nobody who looks for the notch finds this one
            if (!_twinClass)
            {
                var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _proc, Instance = GetModuleHandleW(null), Cursor = _arrow, Name = name };
                if (!(_twinClass = RegisterClassExW(ref c) != 0)) return;
            }
            nint made = CreateWindowExW(0x80000 | 0x8 | 0x80 | 0x8000000, name, "FaceNotch", 0x80000000, 0, 0, 1, 1, 0, 0, GetModuleHandleW(null), 0);
            if (made == 0) return;
            var twin = new Twin(made, m) { Screen = MonitorRect(m) };
            twin.Scale = ScaleOn(m, twin.Screen);
            if (_view.Tape != Taping.No) SetWindowDisplayAffinity(made, 0x11);
            _twins.Add(twin);
            _dirty = true;
        }
    }

    void TellTwins() { foreach (var t in _twins) t.View.Mirror(_view); }

    void DrawTwins(double dt)
    {
        for (int i = _twins.Count - 1; i >= 0; i--)
        {
            var t = _twins[i];
            t.View.Mirror(_view);
            if (_quit) t.View.Rising = true;
            double left = Side(-1, t.Screen, t.Scale), right = Side(1, t.Screen, t.Scale);
            t.View.Travel = (right - left) / t.Scale;
            t.View.Move(dt);
            t.Pane.Paint(t.View, left + (right - left) * t.View.At, t.Screen.Top, t.Scale);
            if (!t.View.Rising || t.View.Visible) continue;
            _twins.RemoveAt(i);
            t.Pane.Dispose();
            DestroyWindow(t.Hwnd);
        }
    }

    /// <summary>The notch that can be opened goes to the twin's screen, and the twin to where that was.</summary>
    void Switch(Twin t)
    {
        if (!_view.Shut || _locked || _menu || t.View.Rising || _view.Rising) return;
        (_monitor, t.Monitor) = (t.Monitor, _monitor);
        (_screen, t.Screen) = (t.Screen, _screen);
        (_scale, _scaleTo, t.Scale) = (t.Scale, t.Scale, _scaleTo);
        _view.Trade(t.View);
        _inside = false;
        _overSince = -1;
        _view.Pointer = null;
        // Right away, so that the pointer is on the other window from here on.
        Frame(0.001);
    }

    /// <summary>Also without a message, because none comes while a file is dragged.</summary>
    void OverTwins()
    {
        if (_twins.Count == 0 || !_view.Shut) return;
        GetCursorPos(out var p);
        foreach (var t in _twins)
        {
            double x = (p.X - (Side(-1, t.Screen, t.Scale) + (Side(1, t.Screen, t.Scale) - Side(-1, t.Screen, t.Scale)) * t.View.At)) / t.Scale, y = (p.Y - t.Screen.Top) / t.Scale;
            if (y < 0 || y > t.View.Goal.Height + t.View.Lift || Math.Abs(x) > t.View.Goal.Width / 2) continue;
            Switch(t);
            return;
        }
    }

    nint TwinSaid(nint hwnd, uint msg, nint w, nint l)
    {
        if (msg == 0x21) return 3; // clicking never activates it
        if (msg == 0x10) { _quit = true; return 0; }
        if (_twins.Find(t => t.Hwnd == hwnd) is { } twin)
        {
            if (msg == 0x20) { SetCursor(_arrow); return 1; }
            if (msg == 0x200) { Switch(twin); return 0; }
            // What is still open on the other screen, such as the setup, makes way.
            if (msg == 0x201) { if (_view.Open) Close(); return 0; }
            if (msg == 0x205) { Switch(twin); if (_twins.All(t => t.Hwnd != hwnd || t.Monitor != twin.Monitor) || _view.Shut) Menu(false); return 0; }
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }
}
