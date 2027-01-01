using System.Net.Http;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>The clock on the desktop: a window of its own on each screen, behind all others, that clicks go through.</summary>
sealed unsafe partial class Shell
{
    const string DeskClass = ClassName + "Desk";
    const int Through = 0x20, KeepPlace = 0x1 | 0x2 | 0x10; // no other size, no other place, not active

    /// <summary>A drawn clock. Screens of the same size show the same one.</summary>
    sealed class DeskPicture(SKImage image)
    {
        public readonly SKImage Image = image;
        int _shown;
        public DeskPicture Take() { _shown++; return this; }
        public void Drop() { if (--_shown == 0) Image.Dispose(); }
    }

    sealed class DeskWindow(nint hwnd, nint monitor)
    {
        public readonly nint Hwnd = hwnd, Monitor = monitor;
        /// <summary>What it shows, and what it showed until just now.</summary>
        public DeskPicture? New, Old;
        public (DeskLook Look, double Scale)? Is;
        public double Mix = 1, Seen, X = double.NaN, Y, ToX, ToY;
        public bool Goes, Painted;
        public Rc Room;

        public void Dispose()
        {
            New?.Drop();
            Old?.Drop();
            DestroyWindow(Hwnd);
        }
    }

    [DllImport("user32.dll")] static extern nint GetWindow(nint hwnd, uint which);
    delegate void FrontChanged(nint hook, uint what, nint hwnd, int part, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint from, uint to, nint module, FrontChanged heard, uint process, uint thread, uint flags);

    readonly List<DeskWindow> _desks = [];
    WndProc? _deskProc;
    FrontChanged? _front;
    /// <summary>All clocks are painted on this one, one after the other. It's only there while one of them changes.</summary>
    (nint Dc, nint Bitmap, SKSurface? Surface, int Wide, int High) _easel;
    (DeskPicture New, DeskPicture? Old, double Mix, bool Moving)? _onEasel;
    List<nint> _screens = [];
    double _screensAt;
    object? _arranged;
    bool _deskMoves, _desktopUp, _deskFresh;
    double _deskAt, _deskLast, _movingTill = -1;
    DeskWindow? _dragged;
    Pt _dragFrom;
    bool MovingDesk => _movingTill >= 0;

    static Rc WorkArea(nint monitor)
    {
        var info = new Native.Monitor { Size = sizeof(Native.Monitor) };
        return GetMonitorInfoW(monitor, ref info) ? info.Work : default;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct NamedMonitor { public int Size; public Rc All, Work; public int Flags; public fixed char Name[32]; }
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool NameOf(nint monitor, NamedMonitor* info);

    /// <summary>Which screens there are, the main one first.</summary>
    void ReadScreens()
    {
        var all = new List<(nint Monitor, bool Main, string Name)>();
        foreach (var m in Monitors())
        {
            var info = new NamedMonitor { Size = sizeof(NamedMonitor) };
            if (NameOf(m, &info)) all.Add((m, (info.Flags & 1) != 0, new string(info.Name)));
        }
        if (all.Count == 0) all.Add((MonitorFromPoint(new Pt(), 1), true, ""));
        // A row of buttons has room for eight.
        all = [.. all.OrderByDescending(m => m.Main).Take(8)];
        _screens = [.. all.Select(m => m.Monitor)];
        string[] names = [.. all.Select(m => m.Name)];
        if (names.SequenceEqual(Settings.ScreensHere)) return;
        Settings.ScreensHere = names;
        _dirty = true;
    }

    /// <summary>Brings the clocks to what they should be. Cheap when there is nothing to do.</summary>
    void Clocks(double now)
    {
        if (!settings.Desk && _desks.Count == 0) { _deskMoves = false; return; }
        double dt = Math.Clamp(now - _deskLast, 0.001, 0.05);
        _deskLast = now;
        if (MovingDesk && (now > _movingTill && _dragged == null || !settings.Desk || _quit)) StopMoving(settings.Desk);
        if ((now >= _deskAt || _deskFresh) && !_locked) { _deskAt = now + 0.25; Arrange(now); }
        _deskMoves = false;
        for (int i = _desks.Count - 1; i >= 0; i--)
        {
            var d = _desks[i];
            if (_quit) d.Goes = true;
            double seen = Toward(d.Seen, d.Goes ? 0 : 1, dt * (_quit ? 5 : 2.6)), mix = Toward(d.Mix, 1, dt * 2.8), x = Near(d.X, d.ToX, dt), y = Near(d.Y, d.ToY, dt);
            bool moves = seen != d.Seen || mix != d.Mix || x != d.X || y != d.Y || !d.Painted;
            (d.Seen, d.Mix, d.X, d.Y) = (seen, mix, x, y);
            if (d.Goes && seen <= 0) { _desks.RemoveAt(i); d.Dispose(); continue; }
            if (!moves) continue;
            _deskMoves = true;
            if (mix >= 1) { d.Old?.Drop(); d.Old = null; }
            PaintDesk(d);
        }
        double Toward(double a, double b, double step) => _view.Calm ? b : a < b ? Math.Min(b, a + step) : Math.Max(b, a - step);
        double Near(double a, double b, double dt) => _view.Calm || _dragged != null || Math.Abs(a - b) < 0.4 ? b : b + (a - b) * Math.Exp(-11 * dt);
    }

    /// <summary>Which screens have one, what it shows and where.</summary>
    void Arrange(double now)
    {
        // Windows tells when a screen comes or goes. Now and then it's looked up all the same.
        bool looks = _deskFresh || now >= _screensAt;
        if (looks) { _screensAt = now + 10; ReadScreens(); }
        var time = DateTime.Now;
        var look = _view.DeskLook with { Clock = new(time.Year, time.Month, time.Day, time.Hour, time.Minute, 0) };
        object wanted = (look, settings.Desk, settings.DeskOn, settings.DeskSize, settings.DeskPlace, settings.DeskX, settings.DeskY);
        if (!looks && _dragged == null && wanted.Equals(_arranged)) { KeepBehind(); return; }
        _arranged = wanted;
        int on = settings.DeskOn;
        List<nint> screens = !settings.Desk ? [] : on >= _screens.Count ? _screens : [_screens[on]];
        foreach (var d in _desks) if (d.Goes == screens.Contains(d.Monitor) && !(d.Goes && _desks.Any(o => o != d && !o.Goes && o.Monitor == d.Monitor))) d.Goes = !d.Goes;
        foreach (var m in screens) if (_desks.All(d => d.Monitor != m)) AddDesk(m);
        // The one font for everything. Whatever was drawn last may have left another.
        Text.Family = settings.Font;
        var natural = DeskClock.Room(look);
        foreach (var d in _desks)
        {
            if (d.Goes) continue;
            var work = d.Room = WorkArea(d.Monitor);
            var all = MonitorRect(d.Monitor);
            int w = work.Right - work.Left, h = work.Bottom - work.Top;
            if (w < 50 || h < 50) continue;
            double unit = Math.Min(all.Right - all.Left, all.Bottom - all.Top) / 1080.0, scale = Math.Min(unit * settings.DeskSize / 100, Math.Min(w * 0.96 / natural.Width, h * 0.96 / natural.Height));
            if (d.Is != (look, scale))
            {
                // Another size is taken at once, as it follows a slider. Everything else blends over.
                d.Old?.Drop();
                d.Old = d.Is is { } was && was.Scale == scale ? d.New : null;
                if (d.Old == null) d.New?.Drop();
                d.New = (_desks.Find(o => o != d && o.New != null && o.Is == (look, scale))?.New ?? new(Draw(look, natural, scale))).Take();
                d.Mix = d.Old == null ? 1 : 0;
                d.Is = (look, scale);
                d.Painted = false;
            }
            if (_dragged == d) continue;
            double dw = natural.Width * scale, dh = natural.Height * scale, edge = 0.045 * h;
            (double X, double Y) part = settings.DeskPlace switch { 1 => (0.5, 0.24), 2 => (0.5, 0.84), 3 => (0, 0), 4 => (0, 0.5), 5 => (0, 1), 6 => (1, 0), 7 => (1, 0.5), 8 => (1, 1), _ => (0.5, 0.5) };
            if (settings.DeskPlace == 9) (d.ToX, d.ToY) = (settings.DeskX * w, settings.DeskY * h);
            else (d.ToX, d.ToY) = (edge + dw / 2 + part.X * (w - 2 * edge - dw), edge + dh / 2 + part.Y * (h - 2 * edge - dh));
            (d.ToX, d.ToY) = (work.Left + Within(d.ToX, dw, w), work.Top + Within(d.ToY, dh, h));
            if (double.IsNaN(d.X)) (d.X, d.Y) = (d.ToX, d.ToY);
        }
        KeepBehind();
    }
    static double Within(double middle, double size, double room) => size >= room ? room / 2 : Math.Clamp(middle, size / 2, room - size / 2);

    static SKImage Draw(DeskLook look, SKSize natural, double scale)
    {
        using var s = SKSurface.Create(new SKImageInfo(Math.Max(1, (int)Math.Ceiling(natural.Width * scale)), Math.Max(1, (int)Math.Ceiling(natural.Height * scale)), SKColorType.Bgra8888, SKAlphaType.Premul));
        s.Canvas.Clear(SKColors.Transparent);
        s.Canvas.Scale((float)scale);
        DeskClock.Draw(s.Canvas, look);
        return s.Snapshot();
    }

    void AddDesk(nint monitor)
    {
        if (_deskProc == null)
        {
            _deskProc = DeskSaid;
            var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _deskProc, Instance = GetModuleHandleW(null), Cursor = _hand, Name = DeskClass };
            RegisterClassExW(ref c);
            HearFront();
        }
        // Not click-through: its letters take the right-click and the pointer.
        nint made = CreateWindowExW(0x80000 | 0x80 | 0x8000000, DeskClass, "FaceNotch clock", 0x80000000, 0, 0, 1, 1, 0, 0, GetModuleHandleW(null), 0);
        if (made == 0) return;
        SetWindowPos(made, 1, 0, 0, 0, 0, KeepPlace);
        _desks.Add(new(made, monitor));
        _reorder = true;
    }

    /// <summary>Hears whenever another window comes to the front.</summary>
    void HearFront()
    {
        if (_front != null) return;
        _front = (_, _, hwnd, _, _, _, _) => KeepBehind(hwnd);
        SetWinEventHook(3, 3, 0, _front, 0, 0, 0);
    }
    bool _reorder;

    /// <summary>
    /// It stays behind every window. When Windows brings the desktop itself to the front, as with the Windows key and D,
    /// it goes just in front of that, or it would be gone.
    /// </summary>
    void KeepBehind(nint front = 0)
    {
        if (_desks.Count == 0 && _widgets.Count == 0 || MovingDesk) return;
        if (front == 0) front = GetForegroundWindow();
        if (front == _hwnd) return; // a menu of ours, for example
        bool up = front != 0 && ClassOf(front) is "Progman" or "WorkerW";
        if (!up)
        {
            if (_desktopUp || _reorder) foreach (nint w in OnDesktop) SetWindowPos(w, 1, 0, 0, 0, 0, KeepPlace);
            _desktopUp = _reorder = false;
            return;
        }
        _desktopUp = true;
        _reorder = false;
        // From the desktop up there should be ours, the lowest first.
        nint[] ours = [.. OnDesktop];
        nint above = GetWindow(front, 3);
        int right = ours.Length;
        for (; above != 0 && ours.Contains(above); above = GetWindow(above, 3)) if (right > 0 && ours[right - 1] == above) right--; else right = -1;
        if (right == 0) return;
        foreach (nint w in ours) { SetWindowPos(w, above, 0, 0, 0, 0, KeepPlace); above = w; }
    }

    double _strayAt;
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint hwnd, int what, out int value, int size);

    /// <summary>
    /// Windows doesn't tell of every change of what is in front, and one that is missed left a widget lying over an app. So it
    /// is looked at now and then: no app's window may be below any of ours, unless the desktop itself is in front.
    /// </summary>
    void KeepOnDesktop(double now)
    {
        if (now < _strayAt) return;
        _strayAt = now + 0.7;
        if (_desks.Count == 0 && _widgets.Count == 0 || MovingDesk || _carried != null) return;
        nint front = GetForegroundWindow();
        if (front != 0 && ClassOf(front) is "Progman" or "WorkerW") { KeepBehind(front); return; }
        var ours = OnDesktop.ToHashSet();
        foreach (nint one in ours)
            for (nint n = GetWindow(one, 2); n != 0; n = GetWindow(n, 2))
            {
                // Tools and windows that are never active, as overlays are, may lie anywhere.
                if (ours.Contains(n) || !IsWindowVisible(n) || IsIconic(n) || (GetWindowLongW(n, -20) & 0x08000080) != 0 || ClassOf(n) is "Progman" or "WorkerW") continue;
                if (DwmGetWindowAttribute(n, 14, out int cloaked, 4) >= 0 && cloaked != 0) continue;
                (_desktopUp, _reorder) = (false, true);
                KeepBehind(front);
                return;
            }
    }

    void PaintDesk(DeskWindow d)
    {
        if (d.New is not { } shown) return;
        var now = shown.Image;
        var old = d.Old?.Image;
        int w = Math.Max(now.Width, old?.Width ?? 0), h = Math.Max(now.Height, old?.Height ?? 0);
        // Two screens of the same size change in the same way, so it's painted once for both.
        if (_onEasel != (shown, d.Old, d.Mix, MovingDesk))
        {
            if (!Easel(w, h)) return;
            var g = _easel.Surface!.Canvas;
            g.Clear(SKColors.Transparent);
            if (MovingDesk)
            {
                // Something to hold on to.
                var all = new SKRect(1.5f, 1.5f, w - 1.5f, h - 1.5f);
                using var back = new SKPaint { Color = SKColors.Black.WithAlpha(90), IsAntialias = true };
                using var line = new SKPaint { Color = SKColors.White.WithAlpha(200), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
                g.DrawRoundRect(all, 22, 22, back);
                g.DrawRoundRect(all, 22, 22, line);
            }
            double mix = d.Mix * d.Mix * (3 - 2 * d.Mix);
            void Put(SKImage picture, double much)
            {
                using var p = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * much)), BlendMode = SKBlendMode.Plus };
                g.DrawImage(picture, (w - picture.Width) / 2, (h - picture.Height) / 2, SKSamplingOptions.Default, p);
            }
            if (MovingDesk) { using var p = new SKPaint(); g.DrawImage(now, (w - now.Width) / 2, (h - now.Height) / 2, SKSamplingOptions.Default, p); }
            else { if (old != null) Put(old, 1 - mix); Put(now, old == null ? 1 : mix); }
            g.Flush();
            _onEasel = (shown, d.Old, d.Mix, MovingDesk);
        }
        var at = new Pt { X = (int)Math.Round(d.X - w / 2.0), Y = (int)Math.Round(d.Y - h / 2.0) };
        var size = new Sz { W = w, H = h };
        var from = new Pt();
        var blend = new Blend { Alpha = (byte)Math.Round(255 * d.Seen * d.Seen * (3 - 2 * d.Seen)), Format = 1 };
        UpdateLayeredWindow(d.Hwnd, 0, ref at, ref size, _easel.Dc, ref from, 0, ref blend, 2);
        if (!d.Painted) { SetWindowPos(d.Hwnd, 0, 0, 0, 0, 0, KeepPlace | 0x4 | 0x40); d.Painted = true; }
    }

    /// <summary>Makes the one all clocks are painted on, or a larger one.</summary>
    bool Easel(int w, int h)
    {
        if (_easel.Surface != null && w <= _easel.Wide && h <= _easel.High) return true;
        (w, h) = (Math.Max(w, _easel.Wide), Math.Max(h, _easel.High));
        ClearEasel();
        nint dc = CreateCompatibleDC(0);
        var info = new BitmapInfo { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        nint made = CreateDIBSection(dc, ref info, 0, out nint bits, 0, 0);
        if (made == 0) { DeleteDC(dc); return false; }
        SelectObject(dc, made);
        _easel = (dc, made, SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), bits, w * 4), w, h);
        return true;
    }

    void ClearEasel()
    {
        _onEasel = null;
        if (_easel.Surface == null) return;
        _easel.Surface.Dispose();
        DeleteDC(_easel.Dc);
        DeleteObject(_easel.Bitmap);
        _easel = default;
    }

    // ---- putting it somewhere else ----

    void MoveDesk()
    {
        if (_desks.Count == 0) return;
        Close();
        _movingTill = Now + 20;
        foreach (var d in _desks)
        {
            SetWindowPos(d.Hwnd, -1, 0, 0, 0, 0, KeepPlace);
            d.Painted = false;
        }
        _view.Say("Drag the clock where you want it", false, 4);
        _dirty = true;
    }

    void StopMoving(bool saved)
    {
        _movingTill = -1;
        _dragged = null;
        ReleaseCapture();
        foreach (var d in _desks)
        {
            SetWindowPos(d.Hwnd, -2, 0, 0, 0, 0, KeepPlace);
            SetWindowPos(d.Hwnd, 1, 0, 0, 0, 0, KeepPlace);
            d.Painted = false;
        }
        _desktopUp = false;
        _deskFresh = true;
        if (saved) settings.Save();
    }

    nint DeskSaid(nint hwnd, uint msg, nint w, nint l)
    {
        if (msg == 0x21) return 3;
        if (msg == 0x10) return 0;
        if (MovingDesk && _desks.Find(d => d.Hwnd == hwnd) is { } desk)
        {
            GetCursorPos(out var p);
            switch (msg)
            {
                case 0x201:
                    (_dragged, _dragFrom) = (desk, new Pt { X = p.X - (int)desk.X, Y = p.Y - (int)desk.Y });
                    SetCapture(hwnd);
                    return 0;
                case 0x200 when _dragged == desk && desk.New?.Image is { } picture:
                    int wide = desk.Room.Right - desk.Room.Left, high = desk.Room.Bottom - desk.Room.Top;
                    desk.ToX = desk.Room.Left + Within(p.X - _dragFrom.X - desk.Room.Left, picture.Width, wide);
                    desk.ToY = desk.Room.Top + Within(p.Y - _dragFrom.Y - desk.Room.Top, picture.Height, high);
                    // Close to the middle it goes to the middle.
                    if (Math.Abs(desk.ToX - desk.Room.Left - wide / 2.0) < wide * 0.008) desk.ToX = desk.Room.Left + wide / 2.0;
                    (settings.DeskX, settings.DeskY, settings.DeskPlace) = ((desk.ToX - desk.Room.Left) / wide, (desk.ToY - desk.Room.Top) / high, 9);
                    _deskMoves = true;
                    return 0;
                case 0x202 when _dragged == desk:
                    StopMoving(true);
                    Did("The clock stays there");
                    return 0;
                case 0x215 when _dragged == desk && l != hwnd: _dragged = null; return 0;
            }
        }
        if (!MovingDesk && _desks.Find(d => d.Hwnd == hwnd) is { } clock)
        {
            GetCursorPos(out var p);
            switch (msg)
            {
                case 0x20: SetCursor(_arrow); return 1;
                case 0x200: ArmDelete(); return 0;
                case 0x202: ToDesktop(); return 0;
                case 0x205: ClockMenu(); return 0;
            }
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    /// <summary>The size of what a clock window shows, as it was last painted.</summary>
    static (int W, int H) Painted(DeskWindow d) => d.New?.Image is not { } now ? (0, 0) : (Math.Max(now.Width, d.Old?.Image.Width ?? 0), Math.Max(now.Height, d.Old?.Image.Height ?? 0));

    /// <summary>Whether the pointer is where a clock is, with no window of another program over it.</summary>
    bool PointerOn(DeskWindow d)
    {
        if (d.Goes || MovingDesk || _locked || !GetCursorPos(out var p)) return false;
        var (w, h) = Painted(d);
        if (Math.Abs(p.X - d.X) > w / 2.0 || Math.Abs(p.Y - d.Y) > h / 2.0) return false;
        nint under = WindowFromPoint(p);
        return under == d.Hwnd || ClassOf(under) is "Progman" or "WorkerW" or "SysListView32" or "SHELLDLL_DefView";
    }

    /// <summary>The clock leaves the desktop, on every screen, and stays away.</summary>
    void DropDesk()
    {
        if (settings.WidgetsLocked) { Did("Widgets are locked", Row("Lock widgets")); return; }
        _view.TakeDesk();
        Changed();
        _deskAt = 0;
        _deskFresh = true;
        if (!_view.Open) Show(new("", "Clock removed", "It was on your desktop", "undo:", null, "undo", Button: "Undo"), NotchView.UndoFor);
    }

    void ClockMenu()
    {
        nint menu = CreatePopupMenu();
        AppendMenuW(menu, 0, 2, "Clock settings...");
        AppendMenuW(menu, 0, 3, "Move it");
        AppendMenuW(menu, 0x800, 0, null);
        AppendMenuW(menu, settings.WidgetsLocked ? 1u : 0, 1, "Remove\tDel");
        GetCursorPos(out var p);
        SetForegroundWindow(_hwnd); // or the menu wouldn't close when clicking elsewhere
        _menu = true;
        int chosen = TrackPopupMenu(menu, 0x100 | 0x2, p.X, p.Y, 0, _hwnd, 0);
        _menu = false;
        PostMessageW(_hwnd, 0, 0, 0);
        DestroyMenu(menu);
        if (chosen == 1) DropDesk();
        else if (chosen == 2) ShowDesktop("Desktop clock");
        else if (chosen == 3) MoveDesk();
    }

    // ---- the page about it ----

    /// <summary>Everything about the desktop is in Settings.</summary>
    void ShowDesktop(string page = "Widgets") => ShowSettings(page: page);

    /// <summary>What the page needs, once it's looked at.</summary>
    void ReadDesktop()
    {
        ReadScreens();
        if (_wallsDrawn) return;
        _wallsDrawn = true;
        ReadOwn();
        Task.Run(() =>
        {
            // The covers first, and what hangs now. The rest once its kind is opened.
            var all = Wallpapers.All;
            int[] first = [.. Enumerable.Range(0, Wallpapers.Kinds.Length).SelectMany(k => Wallpapers.Of(k).Take(1))];
            ReadSmall([.. first, .. Enumerable.Range(0, all.Length).Where(i => all[i].Id == settings.Wall)], 288, 180);
        });
    }

    void ReadKind(int kind) { if (kind >= 0) Task.Run(() => ReadSmall(Wallpapers.Of(kind), 288, 180)); }

    /// <summary>The pictures of the open kind, as large as they come along. The view lets go of them once they're small again.</summary>
    void ReadLarge()
    {
        int kind = _view.WallKind;
        if (_view.WallLook < 0 || _view.WallsLarge.ContainsKey(_view.WallLook)) return;
        int first = _view.WallLook;
        Task.Run(() =>
        {
            foreach (int i in Wallpapers.Of(kind).OrderBy(i => Math.Abs(i - first)))
                if (Wallpapers.Preview(i, 480, 300) is { } large) Later(() => { if (_view.WallLook >= 0 && _view.WallKind == kind) _view.WallsLarge[i] = large; else large.Dispose(); });
        });
    }

    void ReadSmall(int[] which, int w, int h)
    {
        foreach (int i in which)
        {
            if (i < _view.Walls.Length && _view.Walls[i] != null || Wallpapers.Preview(i, w, h) is not { } small) continue;
            Later(() =>
            {
                var all = _view.Walls.Length == 0 ? new SKImage?[Wallpapers.All.Length] : _view.Walls.ToArray();
                if (all[i] == null) (all[i], _view.Walls) = (small, all);
            });
        }
    }
    bool _wallsDrawn;

    void ReadOwn()
    {
        var (file, worn) = (settings.WallOwn, settings.Wall);
        if (worn is not ("" or "own")) Task.Run(() =>
        {
            // From an older version, which had other pictures. Its file is still there.
            if (Wallpapers.Find(worn) >= 0) return;
            try { if (Directory.EnumerateFiles(WallFolder, worn + " *.jpg").FirstOrDefault() is { } old && Wallpapers.Read(old, 320, 200) is { } small) Later(() => _view.OldLook = small); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        });
        if (file == "") return;
        Task.Run(() =>
        {
            SKImage? small = null;
            try { small = Wallpapers.Read(file, 320, 200); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (small != null) Later(() => _view.OwnWall = small);
        });
    }

    void ChooseDesk(int style)
    {
        bool was = settings.Desk;
        (settings.DeskStyle, settings.Desk) = (style, true);
        settings.Save();
        _deskFresh = true;
        Did(was ? "Clock changed" : "Clock is on the desktop", Row("Clock on the desktop"));
    }

    // ---- wallpaper ----

    static string WallFolder => Path.Combine(Settings.Folder, "Wallpaper");

    static readonly Lazy<HttpClient> WallWeb = new(() => { var c = new HttpClient { Timeout = TimeSpan.FromSeconds(60) }; c.DefaultRequestHeaders.UserAgent.ParseAdd(Updates.Named); return c; });

    void Hang(int which, bool? moving = null)
    {
        if (_view.Hanging >= 0 || (uint)which >= (uint)Wallpapers.All.Length) return;
        (_view.Hanging, _view.Loaded) = (which, 0);
        var (wall, screens) = (Wallpapers.All[which], Monitors().Select(MonitorRect).ToArray());
        int w = Math.Clamp(screens.Select(r => r.Right - r.Left).DefaultIfEmpty(1920).Max(), 1280, 3840), h = Math.Clamp(screens.Select(r => r.Bottom - r.Top).DefaultIfEmpty(1080).Max(), 720, 2400);
        // A video plays over its picture, so both are left as they are.
        var made = wall.Video == null ? settings.WallAdjusted : "";
        Hang(() =>
        {
            if (wall.Video is { } video)
            {
                Wallpapers.FetchVideo(WallWeb.Value, wall, WallFolder, x => Later(() => { _view.Loaded = x * 0.85; _dirty = true; })).GetAwaiter().GetResult();
                KeepFewVideos(video.File);
            }
            var file = Path.Combine(WallFolder, $"{wall.Id} {w}x{h}{(made == "" ? "" : " " + made)}.jpg");
            if (File.Exists(file)) return file;
            // The last bit of the ring is for making it fit the screen.
            var full = Wallpapers.Fetch(WallWeb.Value, wall, WallFolder, x => Later(() => { _view.Loaded = x * 0.9; _dirty = true; })).GetAwaiter().GetResult();
            using var read = Wallpapers.Read(full, w, h) ?? throw new IOException("The picture can't be read");
            using var picture = Wallpapers.Adjusted(read, settings.WallDim, settings.WallBlur, settings.WallVivid);
            using var data = picture.Encode(SKEncodedImageFormat.Jpeg, 95);
            File.WriteAllBytes(file + ".new", data.ToArray());
            File.Move(file + ".new", file, true);
            return file;
        }, wall.Id, () =>
        {
            settings.WallFilm = "";
            if (wall.Video != null) settings.WallMoves = true;
            else if (moving is { } m) settings.WallMoves = m;
            // What this picture was made with: a slider moved while it loaded still counts.
            settings.WallMade = wall.Video == null ? made : settings.WallAdjusted;
        });
    }

    /// <summary>Videos are large, so only the three used last stay on the disk. Another one is fetched again when it's picked.</summary>
    static void KeepFewVideos(string used)
    {
        try
        {
            File.SetLastWriteTimeUtc(Path.Combine(WallFolder, used), DateTime.UtcNow);
            var ours = Wallpapers.All.Where(x => x.Video != null).Select(x => Path.Combine(WallFolder, x.Video!.File)).Where(File.Exists);
            foreach (var old in ours.OrderByDescending(File.GetLastWriteTimeUtc).Skip(3).ToArray()) File.Delete(old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // one that is playing right now stays
    }

    /// <summary>Makes or finds the picture away from the window's thread, and puts it on. It remembers what was there, unless that was ours too.</summary>
    void Hang(Func<string?> find, string name, Action? hung = null, string? original = null)
    {
        var (before, ours) = (settings.WallBefore, settings.Wall);
        bool calm = _view.Calm;
        var t = new Thread(() =>
        {
            string? kept = null;
            string chosen = "";
            bool done = false, nothing = false, away = false;
            WallReveal? reveal = null;
            try
            {
                if (find() is { } file)
                {
                    chosen = file;
                    kept = Wall.Now(WallFolder, before == "" || ours == "");
                    // The new one spreads over the desktop first.
                    if (!calm) reveal = WallReveal.Play(file, () => _locked || _quit);
                    done = Wall.Put(file);
                }
                else nothing = true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or System.Security.SecurityException or HttpRequestException or OperationCanceledException) { away = chosen == "" && name != "own"; }
            Later(() =>
            {
                _view.Hanging = -1;
                if (nothing) return;
                if (away) { Trouble("Couldn't load it. Check your internet."); return; }
                if (!done) { Trouble("Windows didn't take the wallpaper"); return; }
                if (kept != null) settings.WallBefore = kept;
                settings.Wall = name;
                if (name == "own") { (settings.WallOwn, settings.WallFilm) = (original ?? chosen, ""); if (original == null) settings.WallMade = ""; ReadOwn(); }
                hung?.Invoke();
                settings.Save();
                Did("Wallpaper changed");
            });
            reveal?.Leave();
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    /// <summary>Keeps the desktop as it was asked for: everything matching the wallpaper, and the wallpaper dimmed, blurred or colored as chosen.</summary>
    void FollowDesktop()
    {
        if (settings.FollowMatch())
        {
            settings.Save();
            Place(true);
            _dirty = _winDirty = true;
        }
        var made = settings.WallAdjusted;
        if (settings.WallMade == made || _view.Hanging >= 0 || _down.What == Do.Slide || _winDown.What == Do.Slide) return;
        // Also when it doesn't work, so that it isn't tried over and over.
        settings.WallMade = made;
        if (Wallpapers.Find(settings.Wall) is >= 0 and var ours) { if (Wallpapers.All[ours].Video == null) Hang(ours); }
        else if (settings.Wall == "own" && settings.WallFilm == "" && settings.WallOwn is { Length: > 0 } own)
        {
            _view.Hanging = int.MaxValue;
            var (dim, blur, vivid) = (settings.WallDim, settings.WallBlur, settings.WallVivid);
            Hang(() =>
            {
                if (!File.Exists(own)) return null;
                if (made == "") return own;
                using var read = Wallpapers.ReadWhole(own, 3840) ?? throw new IOException("The picture can't be read");
                using var picture = Wallpapers.Adjusted(read, dim, blur, vivid);
                Directory.CreateDirectory(WallFolder);
                // Another name each time, or Windows wouldn't notice that it's another picture.
                var file = Path.Combine(WallFolder, $"Own {DateTime.UtcNow.Ticks / 10_000_000 % 100_000_000} {made}.jpg");
                using (var data = picture.Encode(SKEncodedImageFormat.Jpeg, 95)) File.WriteAllBytes(file, data.ToArray());
                foreach (var old in Directory.EnumerateFiles(WallFolder, "Own *.jpg")) if (old != file) try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                return file;
            }, "own", null, own);
        }
    }

    void AskPicture()
    {
        if (_view.Hanging >= 0) return;
        _view.Hanging = int.MaxValue;
        Close();
        Hang(() => Wall.Ask(), "own");
    }

    void PutBack()
    {
        if (settings.WallBefore == "" || _view.Hanging >= 0) return;
        var before = settings.WallBefore;
        _view.Hanging = int.MaxValue;
        var t = new Thread(() =>
        {
            bool done = false;
            try { done = Wall.Back(before); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or System.Security.SecurityException) { }
            Later(() =>
            {
                _view.Hanging = -1;
                if (!done) { Trouble("The old picture isn't there any more"); return; }
                (settings.WallBefore, settings.Wall, settings.WallFilm) = ("", "", "");
                settings.Save();
                Did("Your old wallpaper is back");
            });
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    // ---- a file for the phone ----

    PhoneLink? _phone;

    void SendToPhone(int which)
    {
        if (which < _view.Files.Count) SendToPhone(_view.Files[which].Path);
    }

    /// <summary>Where the zip for the phone lies, until it isn't needed any more.</summary>
    string? _zipped;

    /// <summary>One file goes as it is. More of them, or a folder, are zipped for the way.</summary>
    void SendAll()
    {
        var all = settings.Files.Where(f => File.Exists(f) || Directory.Exists(f)).ToArray();
        if (all.Length == 0) return;
        if (all.Length == 1 && File.Exists(all[0])) { SendToPhone(all[0]); return; }
        _view.Say("Getting them ready");
        Task.Run(() =>
        {
            try
            {
                // Beside the files it would stay behind, so it goes where Windows cleans up by itself.
                var folder = Directory.CreateTempSubdirectory("FaceNotch-").FullName;
                var made = Path.Combine(folder, all.Length == 1 ? Path.GetFileName(all[0].TrimEnd('\\')) + ".zip" : "Files.zip");
                Converter.Zip(all, made);
                Later(() => { SendToPhone(made); _zipped = folder; });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Later(() => _view.Say("Can't read one of the files", true)); }
        });
    }

    void SendToPhone(string path)
    {
        if (Directory.Exists(path)) { _view.Say("Only files, not folders", true); return; }
        EndPhone();
        Task.Run(() =>
        {
            PhoneLink? link = null;
            link = PhoneLink.Share(path, what => Later(() => PhoneTold(link, what)));
            Later(() =>
            {
                if (link == null) { Trouble(File.Exists(path) ? "This PC isn't on Wi-Fi or a network" : "That file isn't there any more"); return; }
                _phone = link;
                (_view.PhoneSaid, _view.PhoneFile, _view.PhoneUntil, _view.PhoneCode) = ("", link.Name, link.Until, Qr.Make(link.Address));
                _holdUntil = Now + 20;
            });
        });
    }

    void PhoneTold(PhoneLink? link, string what)
    {
        if (link == null || link != _phone || _view.PhoneSaid == "sent") return;
        _view.PhoneSaid = what;
        if (what == "sent" && !_view.Open) _view.Say("It's on your phone");
    }

    void EndPhone()
    {
        _phone?.Dispose();
        _phone = null;
        _view.PhoneCode = null;
        if (_zipped is { } folder) { _zipped = null; Task.Run(() => { try { Directory.Delete(folder, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }); }
        _dirty = true;
    }
}

/// <summary>Windows' own wallpaper: what it is, another one, and the way back.</summary>
static unsafe partial class Wall
{
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string picture);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, out nint picture);
        [PreserveSig] int GetMonitorDevicePathAt(uint n, out nint monitor);
        [PreserveSig] int GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out Rc r);
        [PreserveSig] int SetBackgroundColor(uint colour);
        [PreserveSig] int GetBackgroundColor(out uint colour);
        [PreserveSig] int SetPosition(int how);
        [PreserveSig] int GetPosition(out int how);
    }

    const int Fill = 4;

    /// <summary>Newer Windows can have another picture on each screen, and only this knows about that.</summary>
    static IDesktopWallpaper? Ask4()
    {
        try { return Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")) is { } t ? Activator.CreateInstance(t) as IDesktopWallpaper : null; }
        catch (Exception e) when (e is COMException or InvalidCastException or NotSupportedException or System.Reflection.TargetInvocationException) { return null; }
    }

    static string Take(nint text)
    {
        var s = Marshal.PtrToStringUni(text) ?? "";
        Marshal.FreeCoTaskMem(text);
        return s;
    }

    /// <summary>
    /// What is there now, to be put back later: how it's laid out, and then each screen with its picture and a copy of
    /// that, as Windows tidies some of them away. Null if it's one of ours, unless there is nothing better to remember.
    /// </summary>
    public static string? Now(string ours, bool always)
    {
        var lines = new List<string>();
        if (Ask4() is { } w && w.GetMonitorDevicePathCount(out uint count) == 0)
        {
            w.GetPosition(out int how);
            lines.Add("new\t" + how);
            for (uint i = 0; i < count; i++)
                if (w.GetMonitorDevicePathAt(i, out nint m) == 0 && Take(m) is { Length: > 0 } monitor && w.GetWallpaper(monitor, out nint p) == 0) lines.Add(monitor + "\t" + Take(p));
        }
        if (lines.Count < 2)
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            lines = [$"old\t{key?.GetValue("WallpaperStyle") as string ?? "10"},{key?.GetValue("TileWallpaper") as string ?? "0"}", "\t" + (key?.GetValue("WallPaper") as string ?? "")];
        }
        var pictures = lines.Skip(1).Select(l => l.Split('\t')[1]).ToArray();
        // A copy of their old one that we put back is theirs, though it lies with our pictures.
        bool Ours(string p) => p.StartsWith(ours, StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(p).StartsWith("Before ", StringComparison.OrdinalIgnoreCase);
        if (!always && pictures.All(Ours)) return null;
        if (pictures.All(Ours) && pictures.Any(p => p != "")) return null;
        Directory.CreateDirectory(ours);
        for (int i = 1; i < lines.Count; i++)
        {
            var p = lines[i].Split('\t')[1];
            string copy = "";
            if (File.Exists(p) && !p.StartsWith(ours, StringComparison.OrdinalIgnoreCase))
            {
                copy = Path.Combine(ours, $"Before {i}" + (Path.GetExtension(p) is { Length: > 0 } kind ? kind : ".jpg"));
                File.Copy(p, copy, true);
            }
            lines[i] += "\t" + copy;
        }
        return string.Join('\n', lines);
    }

    public static bool Put(string file)
    {
        if (Ask4() is { } w && w.SetWallpaper(null, file) == 0) { w.SetPosition(Fill); return true; }
        return Old(file, "10", "0");
    }

    public static bool Back(string before)
    {
        var lines = before.Split('\n').Select(l => l.Split('\t')).ToArray();
        static string Still(string[] l) => l[1] == "" || File.Exists(l[1]) ? l[1] : l.Length > 2 && File.Exists(l[2]) ? l[2] : "";
        if (lines.Length < 2) return false;
        if (lines[0][0] == "new" && Ask4() is { } w)
        {
            bool any = false;
            foreach (var l in lines.Skip(1))
            {
                if (Still(l) is not { Length: > 0 } picture) continue;
                // With one picture on all of them, a screen that came later should have it too.
                any |= w.SetWallpaper(lines.Skip(1).All(o => o[1] == l[1]) ? null : l[0], picture) == 0;
            }
            if (any) { w.SetPosition(int.TryParse(lines[0][1], out int how) ? how : Fill); return true; }
        }
        var file = Still(lines[1]);
        if (file == "" && lines[1][1] != "") return false;
        var style = lines[0][0] == "old" ? lines[0][1].Split(',') : ["10", "0"];
        return Old(file, style[0], style[1]);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfoW(uint what, uint n, string value, uint flags);
    static bool Old(string file, string style, string tile)
    {
        using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Control Panel\Desktop"))
        {
            key.SetValue("WallpaperStyle", style);
            key.SetValue("TileWallpaper", tile);
        }
        return SystemParametersInfoW(20, 0, file, 3);
    }

    // ---- a picture of their own ----

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct OpenFile
    {
        public int Size; public nint Owner, Instance; public string Filter; public nint CustomFilter; public int MaxCustom, FilterIndex; public nint File; public int MaxFile;
        public nint FileTitle; public int MaxFileTitle; public string? Folder; public string Title; public int Flags; public short FileOffset, Extension; public string? DefaultExtension;
        public nint Data, Hook; public string? Template; public nint Reserved; public int Reserved2, FlagsEx;
    }
    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode)] static extern bool GetOpenFileNameW(ref OpenFile o);

    /// <summary>The screens on which a wallpaper hangs whose path begins like this, and what exactly that is.</summary>
    public static List<(Rc At, string Picture)> Where(string begins)
    {
        var found = new List<(Rc, string)>();
        if (Ask4() is { } w && w.GetMonitorDevicePathCount(out uint count) == 0)
        {
            for (uint i = 0; i < count; i++)
                if (w.GetMonitorDevicePathAt(i, out nint m) == 0 && Take(m) is { Length: > 0 } monitor && w.GetMonitorRECT(monitor, out var at) == 0 && at.Right > at.Left
                    && w.GetWallpaper(monitor, out nint p) == 0 && Take(p) is var picture && picture.StartsWith(begins, StringComparison.OrdinalIgnoreCase) && File.Exists(picture)) found.Add((at, picture));
            return found;
        }
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        if (key?.GetValue("WallPaper") is string only && only.StartsWith(begins, StringComparison.OrdinalIgnoreCase) && File.Exists(only)) found.AddRange(Shell.Monitors().Select(m => (MonitorRect(m), only)));
        return found;
    }

    /// <summary>Windows' own window to choose a file. Null if nothing was chosen.</summary>
    public static string? Ask(string title = "Choose a wallpaper") => Ask(title, "Pictures\0*.jpg;*.jpeg;*.png;*.bmp\0\0", Environment.SpecialFolder.MyPictures);
    public static string? AskPointer() => Ask("Choose a pointer", "Pointers\0*.png;*.cur;*.ani\0\0", Environment.SpecialFolder.MyPictures);
    public static string? AskFilm() => Ask("Choose a video", "Videos\0*.mp4;*.mov;*.m4v\0\0", Environment.SpecialFolder.MyVideos);

    static string? Ask(string title, string kinds, Environment.SpecialFolder begin)
    {
        const int most = 2048;
        var name = stackalloc char[most];
        name[0] = '\0';
        var o = new OpenFile
        {
            Size = Marshal.SizeOf<OpenFile>(), Filter = kinds, File = (nint)name, MaxFile = most, Title = title,
            Folder = Environment.GetFolderPath(begin), Flags = 0x80000 | 0x1000 | 0x800 | 0x8 | 0x4
        };
        return GetOpenFileNameW(ref o) ? new string(name) : null;
    }
}
