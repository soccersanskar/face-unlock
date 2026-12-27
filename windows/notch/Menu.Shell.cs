using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// The window of our right-click menus. The four calls have the names and numbers of Windows' own, so that whoever fills a
/// menu does it as before; what shows is our plate. <see cref="TrackPopupMenu"/> returns once something is chosen or the
/// menu is gone, as Windows' does.
/// </summary>
sealed partial class Shell
{
    const string MenuClass = ClassName + "Menu";
    const int MenuRoom = 20; // for the shadow

    readonly Dictionary<nint, List<(uint Flags, nint Id, string Words)>> _menus = [];
    nint _menuNext;
    /// <summary>Small pictures for lines of the menu that is being filled, by their number.</summary>
    readonly Dictionary<int, SKImage> _menuPictures = [];

    nint CreatePopupMenu() { _menus[++_menuNext] = []; return _menuNext; }
    bool AppendMenuW(nint menu, uint flags, nint id, string? text) { _menus.GetValueOrDefault(menu)?.Add((flags, id, text ?? "")); return true; }

    bool DestroyMenu(nint menu)
    {
        if (!_menus.Remove(menu, out var lines)) return false;
        foreach (var l in lines.Where(l => (l.Flags & 0x10) != 0)) DestroyMenu(l.Id);
        return true;
    }

    List<NotchView.MenuLine> MenuLines(nint menu)
    {
        var all = new List<NotchView.MenuLine>();
        foreach (var (flags, id, words) in _menus.GetValueOrDefault(menu) ?? [])
        {
            if ((flags & 0x800) != 0) { if (all.Count > 0 && !all[^1].Rule) all.Add(new(0, "")); continue; }
            bool inside = (flags & 0x10) != 0;
            all.Add(new(inside ? 0 : (int)id, words.Replace("&&", "&"), (flags & 8) != 0, (flags & 3) != 0, inside ? MenuLines(id) : null, inside ? null : _menuPictures.GetValueOrDefault((int)id)));
        }
        if (all.Count > 0 && all[^1].Rule) all.RemoveAt(all.Count - 1);
        return all;
    }

    sealed class Plate
    {
        public required NotchView.MenuPlate View;
        public int X, Y; // on the screen, in its pixels
        public int From = -1; // the line of the one before that it belongs to
        public double Since;
    }

    readonly List<Plate> _plates = [];
    readonly Sheet _menuSheet = new();
    nint _menuHwnd;
    WndProc? _menuProc;
    bool _menuClass, _menuDirty, _menuDone;
    int _menuChosen, _menuWaits = -1;
    double _menuScale = 1, _menuSwitch;
    Rc _menuWork;

    int Px(float points) => (int)Math.Round(points * _menuScale);

    int TrackPopupMenu(nint menu, uint flags, int x, int y, int zero, nint owner, nint rect)
    {
        var lines = MenuLines(menu);
        if (lines.Count == 0 || _locked || _menuHwnd != 0) return 0;
        nint instance = GetModuleHandleW(null);
        if (!_menuClass)
        {
            _menuProc = MenuSaid;
            var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _menuProc, Instance = instance, Cursor = _arrow, Name = MenuClass };
            if (RegisterClassExW(ref c) == 0) return 0;
            _menuClass = true;
        }
        nint monitor = MonitorFromPoint(new Pt { X = x, Y = y }, 2);
        _menuScale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        _menuWork = WorkArea(monitor);
        var view = new NotchView.MenuPlate(lines);
        view.Fit((float)((_menuWork.Bottom - _menuWork.Top - 16) / _menuScale));
        int w = Px(view.Wide), h = Px(view.High);
        int left = x + w + 8 > _menuWork.Right ? x - w : x;
        int top = (flags & 0x20) != 0 || y + h + 8 > _menuWork.Bottom ? y - h : y;
        _plates.Clear();
        _plates.Add(new() { View = view, X = Math.Max(_menuWork.Left + 4, left), Y = Math.Clamp(top, _menuWork.Top + 4, Math.Max(_menuWork.Top + 4, _menuWork.Bottom - h - 4)), Since = Now });
        (_menuChosen, _menuDone, _menuDirty, _menuWaits) = (0, false, true, -1);
        _menuHwnd = CreateWindowExW(0x80000 | 0x80 | 0x8, MenuClass, "FaceNotch Menu", 0x80000000, _plates[0].X, _plates[0].Y, 1, 1, 0, 0, instance, 0);
        if (_menuHwnd == 0) return 0;
        PaintMenu(Now);
        ShowWindow(_menuHwnd, 5);
        SetForegroundWindow(_menuHwnd);
        SetFocus(_menuHwnd);
        SetCapture(_menuHwnd);

        double gone = 0;
        bool held = true, escaped = true; // what was down when it opened doesn't count
        static bool Down(int key) => (GetAsyncKeyState(key) & 0x8000) != 0;
        bool quit = false;
        while (true)
        {
            while (PeekMessageW(out var m, 0, 0, 0, 1))
            {
                if (m.Id == 0x12) { quit = _menuDone = true; continue; }
                TranslateMessage(ref m);
                DispatchMessageW(ref m);
            }
            double now = Now;
            if (_locked || _quit) break; // closed from outside, as a setup does
            // A click elsewhere or Escape closes it even if Windows doesn't send it here, as when it couldn't be brought to the front.
            bool down = Down(1) || Down(2) || Down(4);
            if (down && !held && MenuUnder().On == null) _menuDone = true;
            held = down;
            if (Down(0x1B) && !escaped && GetForegroundWindow() != _menuHwnd) _menuDone = true;
            escaped = Down(0x1B);
            if (_menuDone && gone == 0) { gone = now; ReleaseCapture(); }
            if (gone > 0 && (quit || _view.Calm || now - gone >= 0.09)) break;
            if (_menuWaits >= 0 && now >= _menuSwitch) Unfold(_menuWaits);
            bool moving = gone > 0 || _plates.Any(p => now - p.Since < 0.16);
            if (moving || _menuDirty) PaintMenu(now, gone > 0 ? 1 - (now - gone) / 0.09 : 1);
            Wait(moving || _menuWaits >= 0 ? 8 : 30);
        }
        if (gone == 0) ReleaseCapture();
        var window = _menuHwnd;
        _menuHwnd = 0;
        DestroyWindow(window);
        _menuSheet.Dispose();
        _plates.Clear();
        if (quit) PostMessageW(0, 0x12, 0, 0);
        return _menuChosen;
    }

    /// <summary>Opens the list inside the line the pointer is on, or closes the one that was open.</summary>
    void Unfold(int line)
    {
        _menuWaits = -1;
        if (_plates.Count > 1 && _plates[1].From == line) return;
        if (_plates.Count > 1) _plates.RemoveRange(1, _plates.Count - 1);
        _menuDirty = true;
        var first = _plates[0];
        if (line < 0 || first.View.Lines[line].Inside is not { Count: > 0 } inside) return;
        var view = new NotchView.MenuPlate(inside);
        view.Fit((float)((_menuWork.Bottom - _menuWork.Top - 16) / _menuScale));
        int w = Px(view.Wide), h = Px(view.High), x = first.X + Px(first.View.Wide) - Px(4);
        if (x + w > _menuWork.Right) x = first.X - w + Px(4);
        int y = first.Y + Px(first.View.Top(line) - NotchView.MenuPlate.Edge);
        _plates.Add(new() { View = view, X = x, Y = Math.Clamp(y, _menuWork.Top + 4, Math.Max(_menuWork.Top + 4, _menuWork.Bottom - h - 4)), From = line, Since = Now });
    }

    void PaintMenu(double now, double whole = 1)
    {
        _menuDirty = false;
        int room = Px(MenuRoom);
        int left = _plates.Min(p => p.X) - room, top = _plates.Min(p => p.Y) - room;
        int right = _plates.Max(p => p.X + Px(p.View.Wide)) + room, bottom = _plates.Max(p => p.Y + Px(p.View.High)) + room;
        var g = _menuSheet.Room(right - left, bottom - top);
        g.Clear(SKColors.Transparent);
        // Text has to stay easy to read, so both kinds of glass are graphite here.
        int surface = settings.Surface is 2 or 3 ? 1 : settings.Surface;
        var (one, two) = _view.SurfaceColours;
        foreach (var p in _plates)
        {
            double t = _view.Calm ? 1 : 1 - Math.Pow(1 - Math.Clamp((now - p.Since) / 0.14, 0, 1), 3);
            g.Save();
            g.Translate(p.X - left, p.Y - top + (float)((1 - t) * 6 * _menuScale));
            g.Scale((float)_menuScale);
            var box = SKRect.Create(p.View.Wide, p.View.High);
            using var shape = new SKPath();
            shape.AddRoundRect(box, NotchView.MenuPlate.Round, NotchView.MenuPlate.Round);
            using var fading = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * t)) };
            g.SaveLayer(fading);
            using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 8))
            using (var shade = new SKPaint { Color = SKColors.Black.WithAlpha(110), IsAntialias = true, MaskFilter = blur })
                g.DrawRoundRect(SKRect.Create(0, 4, p.View.Wide, p.View.High - 2), NotchView.MenuPlate.Round, NotchView.MenuPlate.Round, shade);
            Surfaces.Fill(g, shape, new(surface, settings, box, NotchView.MenuPlate.Round, NotchView.MenuPlate.Round, false, 1, null, one, two, false));
            using (var rim = new SKPaint { Color = SKColors.White.WithAlpha(34), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1 })
                g.DrawRoundRect(SKRect.Inflate(box, -0.5f, -0.5f), NotchView.MenuPlate.Round, NotchView.MenuPlate.Round, rim);
            double before = Text.Shade;
            Text.Shade = Surfaces.TextShade(Surfaces.Real(surface, null));
            p.View.Draw(g);
            Text.Shade = before;
            g.Restore();
            g.Restore();
        }
        _menuSheet.Show(_menuHwnd, left, top, whole);
    }

    /// <summary>The plate under the pointer, the one on top first, and the line on it.</summary>
    (Plate? On, int Line) MenuUnder()
    {
        GetCursorPos(out var at);
        for (int i = _plates.Count - 1; i >= 0; i--)
        {
            var p = _plates[i];
            float x = (float)((at.X - p.X) / _menuScale), y = (float)((at.Y - p.Y) / _menuScale);
            if (x >= 0 && y >= 0 && x < p.View.Wide && y < p.View.High) return (p, p.View.At(x, y));
        }
        return (null, -1);
    }

    void MenuPoint()
    {
        var (on, line) = MenuUnder();
        var first = _plates[0];
        if (on != null)
        {
            if (on.View.Over != line) { on.View.Over = line; _menuDirty = true; }
            if (on == first)
            {
                // A moment's grace, so that the way to the list beside may cross other lines.
                int open = _plates.Count > 1 ? _plates[1].From : -1;
                if (line == open || line < 0) _menuWaits = -1;
                else if (_menuWaits != line) (_menuWaits, _menuSwitch) = (line, Now + (open < 0 ? 0.12 : 0.3));
            }
            else
            {
                _menuWaits = -1;
                if (first.View.Over != on.From) { first.View.Over = on.From; _menuDirty = true; }
            }
        }
        else if (_plates[^1].View.Over >= 0 && _plates.Count == 1) { first.View.Over = -1; _menuWaits = -1; _menuDirty = true; }
    }

    void MenuChoose(Plate on, int line)
    {
        if (line < 0) return;
        var chosen = on.View.Lines[line];
        if (chosen.Inside != null) { Unfold(line); return; }
        (_menuChosen, _menuDone) = (chosen.Id, true);
    }

    nint MenuSaid(nint hwnd, uint msg, nint w, nint l)
    {
        if (hwnd != _menuHwnd || _plates.Count == 0 || _menuDone) return DefWindowProcW(hwnd, msg, w, l);
        var last = _plates[^1];
        switch (msg)
        {
            case 0x14: return 1;
            case 0x20: SetCursor(_arrow); return 1;
            case 0x200: MenuPoint(); return 0;
            case 0x201 or 0x204 or 0x207: if (MenuUnder().On == null) _menuDone = true; return 0;
            case 0x202 or 0x205: { var (on, line) = MenuUnder(); if (on != null) MenuChoose(on, line); return 0; }
            case 0x20A: { var on = MenuUnder().On ?? last; on.View.Wheel((short)(w >> 16) / -120f * NotchView.MenuPlate.RowH); if (on == _plates[0] && _plates.Count > 1) _plates.RemoveRange(1, _plates.Count - 1); _menuDirty = true; return 0; }
            case 0x100:
                _menuDirty = true;
                switch ((int)w)
                {
                    case 0x1B: if (_plates.Count > 1) _plates.RemoveAt(_plates.Count - 1); else _menuDone = true; break;
                    case 0x26: last.View.Step(-1); break;
                    case 0x28: last.View.Step(1); break;
                    case 0x25: if (_plates.Count > 1) _plates.RemoveAt(_plates.Count - 1); break;
                    case 0x27 or 0x0D or 0x20:
                        int at = last.View.Over;
                        if (at < 0) break;
                        if (last.View.Lines[at].Inside != null) { Unfold(at); if (_plates.Count > 1) _plates[^1].View.Step(1); }
                        else if (w != 0x27) MenuChoose(last, at);
                        break;
                }
                return 0;
            case 0x06 when (w & 0xFFFF) == 0: _menuDone = true; break;
            case 0x215 when l != hwnd: _menuDone = true; break;
            case 0x10: _menuDone = true; return 0;
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }
}
