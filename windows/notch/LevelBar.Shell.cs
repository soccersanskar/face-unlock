using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// The bar at the screen's edge: a window of its own that clicks go through. It moves by a timer of its own, which only
/// runs while there is something to see.
/// </summary>
sealed unsafe partial class Shell
{
    const string LevelClass = ClassName + "Level";
    readonly LevelBar _bar = new();
    WndProc? _levelProc;
    nint _levelWindow, _levelDc, _levelBitmap, _brightNote;
    SKSurface? _levelSurface;
    (int W, int H) _levelSize;
    double _levelSaw;
    int _brightWas = -1;

    [DllImport("user32.dll")] static extern nint SetTimer(nint hwnd, nint id, uint ms, nint proc);
    [DllImport("user32.dll")] static extern bool KillTimer(nint hwnd, nint id);
    [DllImport("user32.dll")] static extern nint RegisterPowerSettingNotification(nint hwnd, in Guid what, uint flags);
    [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(nint handle);

    bool LevelWindow()
    {
        if (_levelWindow != 0) return true;
        _levelProc = LevelSaid;
        var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _levelProc, Instance = GetModuleHandleW(null), Name = LevelClass };
        RegisterClassExW(ref c);
        // Layered, clicks go through, on top, not in the taskbar or Alt+Tab, never active.
        _levelWindow = CreateWindowExW(0x80000 | Through | 0x8 | 0x80 | 0x8000000, LevelClass, "FaceNotch level", 0x80000000, 0, 0, 1, 1, 0, 0, GetModuleHandleW(null), 0);
        return _levelWindow != 0;
    }

    /// <summary>Windows only tells about the brightness while the bar is chosen.</summary>
    void FollowLevelBar()
    {
        if (settings.LevelBar != 0 && _brightNote == 0 && LevelWindow())
        {
            _brightWas = -1; // the first it says is how bright it is now
            _brightNote = RegisterPowerSettingNotification(_levelWindow, new Guid("8ffee2c6-2d01-46be-adb9-398addc5b4ff"), 0);
        }
        else if (settings.LevelBar == 0 && _brightNote != 0)
        {
            UnregisterPowerSettingNotification(_brightNote);
            _brightNote = 0;
            _bar.Hide();
        }
    }

    bool LevelAway => _locked || _away || _view.Hidden;

    void ShowLevel(bool brightness, double level, bool muted = false)
    {
        if (LevelAway || !LevelWindow()) return;
        if (_bar.Gone) _levelSaw = Now;
        _bar.Show(brightness, level, muted);
        SetTimer(_levelWindow, 1, 15, 0);
        PaintLevel();
    }

    nint LevelSaid(nint hwnd, uint msg, nint w, nint l)
    {
        if (msg == 0x113) // the timer
        {
            double now = Now;
            _bar.Step(Math.Clamp(now - _levelSaw, 0, 0.05));
            _levelSaw = now;
            if (LevelAway) _bar.Hide();
            if (_bar.Gone) EndLevel(); else PaintLevel();
            return 0;
        }
        if (msg == 0x218 && w == 0x8013 && l != 0) // a power setting changed
        {
            int percent = *(int*)(l + 20);
            if (_brightWas >= 0 && percent != _brightWas && !_view.Open) ShowLevel(true, percent / 100.0);
            _brightWas = percent;
            return 1;
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    void EndLevel()
    {
        KillTimer(_levelWindow, 1);
        ShowWindow(_levelWindow, 0);
        _levelSurface?.Dispose();
        if (_levelDc != 0) { DeleteDC(_levelDc); DeleteObject(_levelBitmap); }
        (_levelSurface, _levelDc, _levelBitmap, _levelSize) = (null, 0, 0, default);
    }

    void PaintLevel()
    {
        float s = (float)_scale;
        // Room for it to slide in.
        int w = (int)Math.Ceiling((LevelBar.Wide + 2 * LevelBar.Edge) * s), h = (int)Math.Ceiling(LevelBar.Tall * s);
        if (_levelSize != (w, h))
        {
            _levelSurface?.Dispose();
            if (_levelDc != 0) { DeleteDC(_levelDc); DeleteObject(_levelBitmap); }
            _levelDc = CreateCompatibleDC(0);
            var info = new BitmapInfo { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
            _levelBitmap = CreateDIBSection(_levelDc, ref info, 0, out nint bits, 0, 0);
            if (_levelBitmap == 0) { DeleteDC(_levelDc); (_levelDc, _levelSurface, _levelSize) = (0, null, default); return; }
            SelectObject(_levelDc, _levelBitmap);
            (_levelSurface, _levelSize) = (SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), bits, w * 4), (w, h));
        }
        if (_levelSurface == null) return;
        bool left = settings.LevelBar == 1;
        var g = _levelSurface.Canvas;
        g.Clear(SKColors.Transparent);
        g.Save();
        g.Scale(s);
        g.Translate(LevelBar.Edge, 0);
        _view.DrawLevelBar(g, _bar, left);
        g.Restore();
        g.Flush();
        var at = new Pt { X = left ? _screen.Left : _screen.Right - w, Y = (_screen.Top + _screen.Bottom - h) / 2 };
        var size = new Sz { W = w, H = h };
        var from = new Pt();
        var blend = new Blend { Alpha = 255, Format = 1 };
        UpdateLayeredWindow(_levelWindow, 0, ref at, ref size, _levelDc, ref from, 0, ref blend, 2);
        // On top again, without taking over.
        SetWindowPos(_levelWindow, -1, 0, 0, 0, 0, KeepPlace | 0x40);
    }
}
