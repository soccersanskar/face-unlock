using System.ComponentModel;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// The settings as a window like any other: in the taskbar, movable, with the keyboard. It's painted like the notch, and only
/// when something in it changed. What is pressed in it goes the same way as what is pressed in the notch.
/// </summary>
sealed unsafe partial class Shell
{
    const string WinClass = ClassName + "Settings", ShadeClass = ClassName + "SettingsShade";
    const double OpensIn = 0.2, ClosesIn = 0.14;
    const int ShadeRoom = 46;

    NotchView? _win;
    nint _winHwnd, _shadeHwnd, _winIcon, _beam;
    WndProc? _winProc;
    bool _winClasses, _winFailed;
    /// <summary>Its picture, and that of its shadow. They are only as long there as the window.</summary>
    readonly Sheet _winSheet = new(), _shadeSheet = new();
    int _winX, _winY;
    double _winScale = 1, _winLast, _winIn;
    bool _winGoes, _winDirty, _winShown, _winInside, _windowMoves, _winSwallow;
    SKImage? _winStill;
    int _winLooked;
    Hot _winDown;
    (Pt From, int X, int Y)? _winDrag;
    nint _winMonitor;
    Page _pageWas = Page.Home;
    List<NotchView.Stop> _winRoute = [];
    string? _wallWanted, _backOf;
    string _winSaw = "";
    int _winKind = -1;

    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool WhatHangs(uint what, uint size, char* text, uint flags);
    [DllImport("user32.dll")] static extern nint LoadIconW(nint instance, nint id);

    /// <summary>A picture that Windows puts on screen together with where it is and how solid it is.</summary>
    sealed class Sheet : IDisposable
    {
        nint _dc, _bitmap;
        int _wide, _high;
        public SKSurface? Surface { get; private set; }

        public SKCanvas Room(int w, int h)
        {
            if (Surface == null || w != _wide || h != _high)
            {
                Dispose();
                _dc = CreateCompatibleDC(0);
                var info = new BitmapInfo { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
                _bitmap = CreateDIBSection(_dc, ref info, 0, out nint bits, 0, 0);
                if (_bitmap == 0) throw new Win32Exception("Could not make the picture for the settings.");
                SelectObject(_dc, _bitmap);
                (_wide, _high) = (w, h);
                Surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), bits, w * 4);
            }
            var g = Surface!.Canvas;
            g.ResetMatrix();
            return g;
        }

        public void Show(nint hwnd, int x, int y, double alpha)
        {
            Surface!.Canvas.Flush();
            Pt at = new() { X = x, Y = y }, from = new();
            var size = new Sz { W = _wide, H = _high };
            var blend = new Blend { Alpha = (byte)Math.Round(255 * Math.Clamp(alpha, 0, 1)), Format = 1 };
            UpdateLayeredWindow(hwnd, 0, ref at, ref size, _dc, ref from, 0, ref blend, 2);
        }

        public void Dispose()
        {
            Surface?.Dispose();
            Surface = null;
            if (_dc != 0) DeleteDC(_dc);
            if (_bitmap != 0) DeleteObject(_bitmap);
            (_dc, _bitmap, _wide, _high) = (0, 0, 0, 0);
        }
    }

    int WinWide => (int)Math.Ceiling(NotchView.WindowWide * _winScale);
    int WinHigh => (int)Math.Ceiling(_win!.WindowTall * _winScale);

    // ---- opening ----

    /// <summary>Opens the settings, or brings them to the front. Where to: a setting, a group of the notch's old page, or a page of the window.</summary>
    bool ShowSettings(int row = -1, string group = "", string page = "")
    {
        if (_winFailed || _locked) return false;
        if (_win == null && !MakeWindow()) { _winFailed = true; return false; }
        if (page != "") _win!.GoWindow(page); else if (row >= 0) _win!.ShowInWindow(row); else if (group != "") _win!.ShowInWindow(group);
        _winGoes = false;
        _winDirty = true;
        if (IsIconic(_winHwnd)) ShowWindow(_winHwnd, 9);
        SetForegroundWindow(_winHwnd);
        SetFocus(_winHwnd);
        return true;
    }

    bool MakeWindow()
    {
        nint instance = GetModuleHandleW(null);
        if (!_winClasses)
        {
            _winProc = WindowSaid;
            _winIcon = LoadIconW(instance, 32512);
            _beam = LoadCursorW(0, 32513);
            foreach (var name in new[] { WinClass, ShadeClass })
            {
                var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _winProc, Instance = instance, Cursor = _arrow, Icon = _winIcon, SmallIcon = _winIcon, Name = name };
                if (RegisterClassExW(ref c) == 0) return false;
            }
            _winClasses = true;
        }
        _win = NotchView.ForSettings(settings);
        _win.Follow(_view);
        _win.Clock = DateTime.Now;
        _win.DockChanged = () => { settings.Save(); _dirty = _winDirty = true; };
        // Where it was, or in the middle of the screen the notch is on.
        nint monitor = _monitor;
        Pt? middle = null;
        if (settings.WindowAt is [var x, var y])
        {
            var p = new Pt { X = x, Y = y };
            if (MonitorFromPoint(p, 0) is not 0 and var there) (monitor, middle) = (there, p);
        }
        Fit(monitor);
        var work = WorkArea(monitor);
        var at = middle ?? new Pt { X = (work.Left + work.Right) / 2, Y = (work.Top + work.Bottom) / 2 };
        (_winX, _winY) = (at.X - WinWide / 2, at.Y - WinHigh / 2);
        Inside(work);
        // Layered, in the taskbar and in Alt+Tab, with a menu there that can close and minimise it.
        _winHwnd = CreateWindowExW(0x80000 | 0x40000, WinClass, "FaceNotch Settings", 0x80000000 | 0x80000 | 0x20000, _winX, _winY, WinWide, WinHigh, 0, 0, instance, 0);
        if (_winHwnd == 0) { _win = null; return false; }
        // Clicks go through its shadow.
        _shadeHwnd = CreateWindowExW(0x80000 | 0x20 | 0x80 | 0x8000000, ShadeClass, "", 0x80000000, 0, 0, 1, 1, 0, 0, instance, 0);
        (_winIn, _winLast, _winShown, _winStill, _winSaw, _backOf) = (0, Now, false, null, "", null);
        ReadDesktop();
        return true;
    }

    /// <summary>As large as on any other screen, unless this one is too small for that.</summary>
    void Fit(nint monitor)
    {
        var work = WorkArea(monitor);
        double w = work.Right - work.Left, h = work.Bottom - work.Top;
        double scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        if (w > 0 && h > 0) scale = Math.Min(scale, Math.Min((w - 16) / NotchView.WindowWide, (h - 16) / NotchView.WindowLeast));
        _winScale = Math.Max(0.5, scale);
        _win!.WindowTall = (float)Math.Clamp(Math.Floor((h - 24) / _winScale), NotchView.WindowLeast, NotchView.WindowHigh);
        _winMonitor = monitor;
    }

    /// <summary>Never so far off the screen that it couldn't be taken hold of.</summary>
    void Inside(Rc work, int least = 0)
    {
        int keep = least > 0 ? WinWide - least : 0;
        _winX = Math.Clamp(_winX, work.Left - keep, Math.Max(work.Left - keep, work.Right - WinWide + keep));
        _winY = Math.Clamp(_winY, work.Top, Math.Max(work.Top, least > 0 ? work.Bottom - least / 2 : work.Bottom - WinHigh));
    }

    void CloseSettings()
    {
        if (_win == null || _winGoes) return;
        _win.LeaveField();
        TownDone();
        (_winGoes, _winDirty) = (true, true);
        _winDrag = null;
        if (IsIconic(_winHwnd)) EndWindow();
    }

    void EndWindow()
    {
        if (_win == null) return;
        var (window, shade) = (_winHwnd, _shadeHwnd);
        _win.FreeWindow();
        (_win, _winHwnd, _shadeHwnd, _windowMoves, _winGoes, _winDown, _winInside) = (null, 0, 0, false, false, default, false);
        _winStill?.Dispose();
        _winStill = null;
        _winSheet.Dispose();
        _shadeSheet.Dispose();
        DestroyWindow(window);
        if (shade != 0) DestroyWindow(shade);
        settings.Save();
    }

    // ---- every time around ----

    /// <summary>Whatever opens the settings page of the notch gets the window instead. The page is only still there for a PC that can't make one.</summary>
    void Instead()
    {
        if (!_view.Open || _view.Page != Page.Settings) { if (_view.Page is not (Page.Settings or Page.Welcome)) _pageWas = _view.Page; return; }
        if (_winFailed || _locked) return;
        int row = _view.RowAsked != "" ? Settings.Find(_view.RowAsked) : _view.JustMarked;
        var (route, at, marked) = (_view.Tour.ToList(), _view.TourAt, _view.JustMarked);
        if (!ShowSettings(row, row < 0 && _view.Group > 0 ? Settings.Groups[_view.Group] : "")) return;
        _did = "";
        Close();
        _view.RowAsked = "";
        _view.GoGroup(0);
        _view.Go(_pageWas);
        if (marked >= 0) _win!.Mark(marked);
        if (route.Count > 0) { _winRoute = route; _win!.WindowStop(route[at], at, route.Count); }
    }

    /// <summary>How long the loop may sleep until the small moving pictures in the window want their next frame, in ms.</summary>
    int _winWait = int.MaxValue;

    void Windows(double now)
    {
        _winWait = int.MaxValue;
        Instead();
        MakerTick();
        if (_wallWanted is { } wall && _view.Hanging < 0) { _wallWanted = null; HangLook(wall); }
        if (_win is not { } w) { _windowMoves = false; return; }
        if (_locked || IsIconic(_winHwnd)) { (_windowMoves, _winDirty, _winLast) = (false, true, now); return; }
        w.Follow(_view);
        w.Clock = DateTime.Now;
        NeedsPictures(w);
        if (Edition.Face && w.WindowPage == "Face unlock" && now - _faceRead > 0.7) (w.FaceNow, _faceRead) = (ReadFace(), now);
        int looks = w.WindowLooks();
        if (looks != _winLooked) (_winLooked, _winDirty) = (looks, true);
        double to = _winGoes ? 0 : 1;
        bool grows = _winIn != to;
        if (!_winDirty && !grows && !w.WindowMoving) { _windowMoves = false; w.Pass(now - _winLast); _winLast = now; Playing(); return; }
        double dt = _windowMoves ? Math.Clamp(now - _winLast, 0.001, 0.05) : 1 / 60.0;
        if (!_windowMoves) w.Pass(Math.Max(0, now - _winLast - dt));
        _winLast = now;
        _winDirty = false;
        if (grows) _winIn = _winGoes ? Math.Max(0, _winIn - dt / ClosesIn) : Math.Min(1, _winIn + dt / OpensIn);
        if (_winGoes && _winIn <= 0) { EndWindow(); return; }
        PaintWindow(w, dt);
        // The first picture stays the last one for as long as it moves, so what came in between shows now.
        if (grows && _winIn == 1) { _winStill?.Dispose(); _winStill = null; _winDirty = true; }
        _windowMoves = w.WindowMoving || _winIn != to || _winDirty;
        Playing();

        // Without this the loop would sleep half a second, and they would hardly move while the pointer rests.
        void Playing() { if (w.PlayIn < 1) _winWait = (int)(w.PlayIn * 1000) + 1; }
    }

    void PaintWindow(NotchView w, double dt)
    {
        int wide = WinWide, high = WinHigh;
        var g = _winSheet.Room(wide, high);
        if (_winIn < 1)
        {
            if (_winStill == null)
            {
                for (int i = 0; i < 20 && !_winGoes; i++) { w.StepWindow(1 / 30.0); if (i == 0) DrawOn(g, w); } // it opens as it will be, and not with everything on its way
                if (_winGoes) w.StepWindow(dt);
                DrawOn(g, w);
                _winStill = _winSheet.Surface!.Snapshot();
            }
            double t = 1 - Math.Pow(1 - _winIn, 3);
            float s = _view.Calm ? 1 : (float)(0.96 + 0.04 * t);
            g.ResetMatrix();
            g.Clear(SKColors.Black.WithAlpha(0));
            g.Scale(s, s, wide / 2f, high / 2f);
            g.DrawImage(_winStill, 0, 0, new SKSamplingOptions(SKFilterMode.Linear));
            _winSheet.Show(_winHwnd, _winX, _winY, t);
            Shade(t);
        }
        else
        {
            w.StepWindow(dt);
            DrawOn(g, w);
            _winSheet.Show(_winHwnd, _winX, _winY, 1);
            if (_shadeSheet.Surface != null || !_winShown) { Shade(1); _shadeSheet.Dispose(); } // Windows keeps what was shown last
        }
        if (_winShown) return;
        _winShown = true;
        ShowWindow(_winHwnd, 5);
        ShadeBelow(true);
        SetForegroundWindow(_winHwnd);
        SetFocus(_winHwnd);
    }

    void DrawOn(SKCanvas g, NotchView w)
    {
        g.ResetMatrix();
        g.Clear(SKColors.Black.WithAlpha(0));
        g.Scale((float)_winScale);
        w.DrawWindow(g);
    }

    /// <summary>The shadow is a window of its own, so that the clicks beside the settings reach what is there.</summary>
    void Shade(double alpha)
    {
        if (_shadeHwnd == 0) return;
        int room = (int)(ShadeRoom * _winScale), wide = WinWide + 2 * room, high = WinHigh + 2 * room;
        if (_shadeSheet.Surface == null)
        {
            var g = _shadeSheet.Room(wide, high);
            g.Clear(SKColors.Black.WithAlpha(0));
            // Blurred at a quarter of the size, which looks the same and is quick.
            using var small = SKSurface.Create(new SKImageInfo(wide / 4 + 1, high / 4 + 1, SKColorType.Bgra8888, SKAlphaType.Premul));
            var c = small.Canvas;
            c.Scale(0.25f);
            float s = (float)_winScale;
            using (var ink = new SKPaint { Color = SKColors.Black.WithAlpha(120), IsAntialias = true })
            using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 13 * s)) { ink.MaskFilter = blur; c.DrawRoundRect(SKRect.Create(room + 4 * s, room + 12 * s, WinWide - 8 * s, WinHigh - 8 * s), 26 * s, 26 * s, ink); }
            using var made = small.Snapshot();
            g.DrawImage(made, SKRect.Create((wide / 4 + 1) * 4, (high / 4 + 1) * 4), new SKSamplingOptions(SKFilterMode.Linear));
        }
        _shadeSheet.Show(_shadeHwnd, _winX - room, _winY - room, alpha);
    }

    void ShadeBelow(bool shown)
    {
        if (_shadeHwnd == 0) return;
        int room = (int)(ShadeRoom * _winScale);
        SetWindowPos(_shadeHwnd, _winHwnd, _winX - room, _winY - room, 0, 0, 0x1 | 0x10 | (shown ? 0x40u : 0x80u));
    }

    double _faceRead;

    /// <summary>What anyone on this PC may see about face unlock. The faces and the password stay where only administrators can read.</summary>
    static FaceState? ReadFace()
    {
        try
        {
            using var m = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
            using var here = System.Security.Principal.WindowsIdentity.GetCurrent();
            using var k = m.OpenSubKey(@"SOFTWARE\FaceNotch\Status\" + here.User?.Value);
            if (k == null) return null;
            using var on = m.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\Credential Providers\{7B0C6A52-3F0E-4C0B-9C55-6E2B5D0F8A41}");
            using var clock = m.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows\Personalization");
            int Number(string name) => k.GetValue(name) is int v ? v : 0;
            return new(Number("Ready") == 1, on != null, clock?.GetValue("NoLockScreen") is 1, Number("Faces"), Number("Kept"), Number("New"), Number("Keep") == 1);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return null; }
    }

    /// <summary>Starts the face unlock app for one thing. It runs as administrator, so Windows asks first.</summary>
    void OpenFace(int what)
    {
        if (NotchView.FaceArgs(what) is not { } args) return;
        if (args.StartsWith("--step")) args += FormattableString.Invariant($" --at {_winX + WinWide / 2},{_winY + WinHigh / 2}");
        _faceRead = 0;
        Start(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "FaceUnlock.exe")), args);
    }

    /// <summary>The small pictures a page needs, and what hangs on the desktop.</summary>
    void NeedsPictures(NotchView w)
    {
        if (_winSaw != w.WindowPage)
        {
            _winSaw = w.WindowPage;
            _winKind = -1;
            // The first of each kind now, and the rest of a kind once it's the one looked at.
            if (_winSaw == "Wallpaper") Task.Run(() => ReadSmall([.. Enumerable.Range(0, Wallpapers.Kinds.Length).SelectMany(k => Wallpapers.Of(k).Take(1))], 288, 180));
            else if (_winSaw == "Look") ReadLookWalls();
        }
        if (_winSaw == "Wallpaper" && w.WallKind != _winKind) ReadKind(_winKind = w.WallKind);
        if (_backOf == settings.Wall || _view.Hanging >= 0) return;
        _backOf = settings.Wall;
        var path = new char[600];
        fixed (char* p = path) if (!WhatHangs(0x73, (uint)path.Length, p, 0)) return;
        var file = new string(path, 0, Math.Max(0, Array.IndexOf(path, '\0')));
        int wide = (int)(704 * _winScale), high = (int)(262 * _winScale);
        Task.Run(() =>
        {
            SKImage? made = null;
            try { if (file != "" && File.Exists(file)) made = Wallpapers.Read(file, wide, high); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            Later(() => { if (_win != null) (_win.Backdrop, _winDirty) = (made, true); });
        });
    }

    void ReadLookWalls()
    {
        int[] which = [.. ReadyLooks.All.Concat(settings.Looks).Select(l => Wallpapers.Find(l.Wall)).Where(i => i >= 0).Distinct()];
        Task.Run(() => ReadSmall(which, 400, 250));
    }

    // ---- what Windows tells it ----

    (double X, double Y) InWindow(nint l) => ((short)l / _winScale, (short)(l >> 16) / _winScale);

    nint WindowSaid(nint hwnd, uint msg, nint w, nint l)
    {
        if (hwnd != _winHwnd || _win is not { } win) return DefWindowProcW(hwnd, msg, w, l);
        try
        {
            switch (msg)
            {
                case 0x14: return 1;
                case 0x20 when (l & 0xFFFF) == 1:
                    GetCursorPos(out var p);
                    var over = win.WindowHit((p.X - _winX) / _winScale, (p.Y - _winY) / _winScale);
                    SetCursor(over.What == Do.None ? _arrow : over.What is Do.Town or Do.MailField || over.What == Do.Window && over.Which is NotchView.WinSeek or NotchView.WinName or NotchView.WinCount or NotchView.WinWidgetSeek or NotchView.WinStock or NotchView.WinDockSeek or NotchView.WinPersonSeek && over.What == Do.Window ? _beam : _hand);
                    return 1;
                case 0x200: WindowMoved(win, l); return 0;
                case 0x2A3: _winInside = false; if (_winDown.What == Do.None) win.Pointer = null; _winDirty = true; return 0;
                case 0x201: case 0x203: WindowPressed(win, l); return 0;
                case 0x202: WindowReleased(win, l); return 0;
                case 0x215: LibraryLost(win); if (_winDown.What == Do.Slide) Slid(_winDown.Which); _winDown = win.Pressed = default; if (_winDrag != null) { _winDrag = null; Settled(); } _winDirty = true; return 0;
                case 0x20A: win.WindowWheel((short)(w >> 16) / 120.0); _winDirty = true; return 0;
                case 0x100:
                    _winSwallow = win.WindowTyping == null && w == 0x20;
                    var hot = win.WindowKey((int)w, (GetKeyState(0x10) & 0x8000) != 0, (GetKeyState(0x11) & 0x8000) != 0 && (GetKeyState(0x12) & 0x8000) == 0, () => Copies.Text(_winHwnd));
                    TownDone();
                    WindowAct(win, hot);
                    _winDirty = true;
                    return 0;
                case 0x102: if (_winSwallow && w == ' ') { _winSwallow = false; return 0; } win.WindowLetter((char)w); _winDirty = true; return 0;
                case 0x06: if ((w & 0xFFFF) == 0) { win.LeaveField(); TownDone(); win.Pointer = null; } _winDirty = true; break;
                case 0x47:
                    // Its shadow stays right below it, whatever it was moved behind.
                    if (_winShown && !IsIconic(hwnd)) ShadeBelow(true);
                    break;
                case 0x05: if (w == 1) { if (_shadeHwnd != 0) ShowWindow(_shadeHwnd, 0); } else ShadeBelow(true); _winDirty = true; return 0;
                case 0x7E: case 0x2E0: Refit(); return 0;
                case 0x10: CloseSettings(); return 0;
            }
        }
        catch (Exception e) when (e is Win32Exception or COMException or IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    void WindowMoved(NotchView win, nint l)
    {
        if (!_winInside)
        {
            _winInside = true;
            var t = new Native.Track { Size = Marshal.SizeOf<Native.Track>(), Flags = 2, Hwnd = _winHwnd };
            TrackMouseEvent(ref t);
        }
        if (_winDrag is { } drag)
        {
            GetCursorPos(out var p);
            nint monitor = MonitorFromPoint(p, 2);
            if (monitor != _winMonitor)
            {
                // On a screen with other dots it's drawn anew for it, and stays under the pointer.
                double part = (double)(p.X - _winX) / WinWide, was = _winScale;
                double down = (p.Y - _winY) / was;
                Fit(monitor);
                (_winX, _winY) = (p.X - (int)(part * WinWide), p.Y - (int)(down * _winScale));
                _winDrag = (p, _winX, _winY);
                _shadeSheet.Dispose();
                _winDirty = true;
                if (was != _winScale) { PaintWindow(win, 0.001); Shade(1); _shadeSheet.Dispose(); return; }
                drag = _winDrag.Value;
            }
            (_winX, _winY) = (drag.X + p.X - drag.From.X, drag.Y + p.Y - drag.From.Y);
            SetWindowPos(_winHwnd, 0, _winX, _winY, 0, 0, 0x1 | 0x4 | 0x10);
            return;
        }
        var (x, y) = InWindow(l);
        win.Pointer = (x, y);
        _winDirty = true;
        if (_winDown.What == Do.Slide) WindowSlid(win, x);
        else if (win.LibraryHeld) LibraryDragged(win, x, y);
        // A widget that is dragged out of its card goes onto the desktop.
        else if (_winDown.What == Do.WidgetPick && _winDown.Which < NotchView.WidgetKinds.Length && Math.Abs(x - _winDownAt.X) + Math.Abs(y - _winDownAt.Y) > 6)
        {
            int kind = _winDown.Which;
            (_winDown, win.Pressed) = (default, default);
            GetCursorPos(out var at);
            TakeOut(kind, at);
        }
    }

    (double X, double Y) _winDownAt;

    void WindowSlid(NotchView win, double x)
    {
        int size = settings.Size;
        win.WindowSlide(_winDown.Which, x);
        if (settings.Size != size) Place(true);
        if (Settings.Rows[_winDown.Which].Group == "Desktop") _deskFresh = true;
        _dirty = _winDirty = true;
    }

    void WindowPressed(NotchView win, nint l)
    {
        if (_winGoes) return;
        var (x, y) = InWindow(l);
        win.Pointer = (x, y);
        _winDown = win.WindowDown(x, y);
        _winDownAt = (x, y);
        TownDone();
        _winDirty = true;
        if (_winDown.What == Do.None)
        {
            if (!win.WindowGrip(x, y)) return;
            GetCursorPos(out var p);
            _winDrag = (p, _winX, _winY);
        }
        SetCapture(_winHwnd);
        if (_winDown.What == Do.Slide) WindowSlid(win, x);
    }

    void WindowReleased(NotchView win, nint l)
    {
        var down = _winDown;
        bool dragged = _winDrag != null, carried = LibraryDropped(win, l);
        (_winDown, win.Pressed, _winDrag) = (default, default, null);
        ReleaseCapture();
       
        _winDirty = true;
        if (dragged) { Settled(); return; }
        if (carried) return;
        if (down.What == Do.None) return;
        if (down.What == Do.Slide) { Slid(down.Which); return; }
        var (x, y) = InWindow(l);
        if (win.WindowHit(x, y) == down) WindowAct(win, down);
    }

    /// <summary>It was let go of somewhere, which is where it opens next time.</summary>
    void Settled()
    {
        var (x, y) = (_winX, _winY);
        Inside(WorkArea(_winMonitor), (int)(160 * _winScale));
        if ((x, y) != (_winX, _winY)) { SetWindowPos(_winHwnd, 0, _winX, _winY, 0, 0, 0x1 | 0x4 | 0x10); }
        settings.WindowAt = [_winX + WinWide / 2, _winY + WinHigh / 2];
        settings.Save();
    }

    /// <summary>The screens have changed.</summary>
    void Refit()
    {
        if (_win == null || _winDrag != null) return;
        var middle = new Pt { X = _winX + WinWide / 2, Y = _winY + WinHigh / 2 };
        nint monitor = MonitorFromPoint(middle, 2);
        Fit(monitor);
        (_winX, _winY) = (middle.X - WinWide / 2, middle.Y - WinHigh / 2);
        Inside(WorkArea(monitor));
        _shadeSheet.Dispose();
        if (_winShown && _winIn >= 1 && !IsIconic(_winHwnd)) { PaintWindow(_win, 0.001); Shade(1); _shadeSheet.Dispose(); }
        _winDirty = true;
    }

    // ---- what is pressed ----

    void WindowAct(NotchView win, Hot hot)
    {
        if (hot.What == Do.None) return;
        // The button in the town's field takes what is typed there.
        if (hot.What == Do.Locate && win.Town.Focused) { bool typed = win.Town.Text.Trim() != ""; win.LeaveField(); if (typed) { TownDone(); return; } win.TownTyped = null; }
        if (hot.What == Do.Mail) { var typed = win.MailName.Text.Trim(); win.LeaveField(); MailPress(hot.Which, typed); return; }
        if (win.WindowTake(hot)) return;
        int n = hot.Which;
        switch (hot.What)
        {
            case Do.Window: ActWindow(n); break;
            case Do.Slide: Slid(n); if (Settings.Rows[n].Group == "Desktop") _deskFresh = true; break;
            case Do.Pipette: WindowPick(n); break;
            case Do.StockDrop: _win!.DropStock(n); StocksChanged(); break;
            case Do.StockPick:
                if (settings.Stocks.IndexOf(NotchView.PopularStocks[n]) is >= 0 and var had) _win!.DropStock(had); else _win!.AddStock(NotchView.PopularStocks[n]);
                StocksChanged();
                break;
            case Do.StockKey:
                if (n == 1) { settings.StockKey = ""; StocksChanged(); } else Await(Do.StockKey);
                break;
            case Do.Tour when n < 100: StepInWindow(n); break;
            case Do.LookPick or Do.LookSave or Do.LookBack: ActLooks(hot, win.LookName.Text); win.LookName.Text = hot.What == Do.LookSave ? "" : win.LookName.Text; break;
            default: Act(hot, 0); if (hot.What == Do.Setting && Settings.Rows[n / 10].Group == "Desktop") _deskFresh = true; break;
        }
        _dirty = _winDirty = true;
    }

    /// <summary>The buttons only the window has. "More" is in the notch, and leads here.</summary>
    const string IdeaForm = "https://docs.google.com/forms/d/e/1FAIpQLSeKVoia6uUM2bEgO2hOqOLSoLnMDiznwZ-Z5Dh0yzxiy1QVrg/viewform";
    /// <summary>All that goes along with a suggestion: nothing about the person or the PC.</summary>
    static string VersionAndSystem => $"FaceNotch {Updates.Mine} beta, Windows {Environment.OSVersion.Version.Build}";

    void ActWindow(int n)
    {
        switch (n)
        {
            case NotchView.WinStockAdd:
                if (_win!.AddStock(_win.StockName.Text)) StocksChanged();
                break;
            case NotchView.WinCountSet:
                var typed = _win!.CountDay.Text;
                if (_win!.TakeCountDay() == null) break;
                // Without a countdown on the desktop, one comes.
                if (settings.Widgets.All(w => w.Kind != "countdown"))
                {
                    AddFree("countdown");
                    int added = settings.Widgets.FindLastIndex(w => w.Kind == "countdown");
                    if (added >= 0 && NotchView.TryCountdown(typed, DateTime.Now, out var more)) settings.Widgets[added] = settings.Widgets[added] with { More = more };
                }
                Changed();
                break;
            case NotchView.WinClose or NotchView.WinDone: CloseSettings(); break;
            case NotchView.WinUndo: SetAll(_win!.TakeBack()); break;
            case NotchView.WinReset: SetAll(_win!.PageReset()); break;
            case NotchView.WinDown: ShowWindow(_winHwnd, 6); break;
            case NotchView.WinLook: LookForUpdates(true); break;
            case NotchView.WinIdea: Start(IdeaForm + "?usp=pp_url&entry.1911354060=" + Uri.EscapeDataString(VersionAndSystem)); break;
            case NotchView.WinIssue: Start("https://github.com/soccersanskar/face-unlock/issues/new?body=" + Uri.EscapeDataString("\n\n---\n" + VersionAndSystem)); break;
            case NotchView.WinUninstall: UninstallAsked(); break;
            case NotchView.WinResetDesk: ResetDesktopAsked(); break;
            case NotchView.WinPointerPick: PointerPick(); break;
            case NotchView.WinPointerDrop: PointerDrop(); break;
            case >= NotchView.WinTip and < NotchView.WinTipEnd: PointerTipAt(n - NotchView.WinTip); break;
            case NotchView.WinWalls: Start("https://www.desktophut.com/"); break;
            case NotchView.WinRemoveAll:
                if (settings.WidgetsLocked) { Did("Widgets are locked", Row("Lock widgets")); break; }
                foreach (var id in settings.Widgets.Select(w => w.Id).ToArray()) _view.TakeWidget(id);
                Changed();
                break;
            case NotchView.WinApp: Start(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "FaceUnlock.exe"))); break;
            case >= NotchView.WinFace and < NotchView.WinFace + 20: OpenFace(n - NotchView.WinFace); break;
            case NotchView.WinArrange: Tuck(false); Open(Page.Quick, 8); (_view.ControlsPart, _view.Arranging) = (0, true); break;
            case NotchView.WinMore: ShowSettings(page: "Looks"); Close(); break;
            case NotchView.WinPersonAdd: if (_win!.TakePerson()) settings.Save(); break;
            case >= NotchView.WinPerson and < NotchView.WinPerson + NotchView.MostPeople when n - NotchView.WinPerson < settings.People.Count:
                settings.People = [.. settings.People.Where((_, i) => i != n - NotchView.WinPerson)];
                settings.Save();
                break;
            case >= NotchView.WinDrop and < NotchView.WinPages when n - NotchView.WinDrop < settings.Looks.Count:
                var gone = settings.Looks[n - NotchView.WinDrop];
                settings.Looks.RemoveAt(n - NotchView.WinDrop);
                settings.Save();
                Did(gone.Name + " is gone");
                break;
        }
    }

    /// <summary>Sets many at once, each with all that belongs to setting it.</summary>
    void SetAll(List<(int Row, int Value)> changes)
    {
        foreach (var (row, value) in changes) Change(row, value);
        _deskFresh = true;
    }

    void TownDone()
    {
        if (_win?.TownTyped is not { } typed) return;
        _win.TownTyped = null;
        if (typed == settings.Town && !(typed != "" && settings.Here)) return;
        _view.Town.Text = typed;
        TakeTown(typed);
    }

    /// <summary>What the notch would say goes into the window while that is in front.</summary>
    bool WindowTold(string words, int row = -1, bool bad = false)
    {
        if (_win == null || _winGoes || _view.Open || GetForegroundWindow() != _winHwnd) return false;
        if (row >= 0 && !bad) _win.Mark(row); else _win.WindowSay(words, bad);
        return _winDirty = true;
    }

    void WindowPick(int whose)
    {
        if (_locked || Grab.Open) return;
        if (!Grab.Pick(_view.Calm, settings.ColorAs, picked =>
        {
            int color = picked.Red << 16 | picked.Green << 8 | picked.Blue, row = whose - 10;
            if (whose == 0) (settings.Own, settings.Accent, row) = (color, Look.Own, Settings.Find("Your own color"));
            else if (whose == 1) (settings.DeskOwn, settings.DeskColour, _deskFresh, row) = (color, Look.Own, true, Settings.Find("Any other color"));
            else Settings.Rows[row].Set(settings, color);
            settings.Save();
            if (_winHwnd != 0) SetForegroundWindow(_winHwnd);
            _win?.Mark(row);
            _dirty = _winDirty = true;
        })) Trouble("Can't look at the screen right now");
    }

    /// <summary>The walkthrough's stops about settings are told in the window. For any other it goes back to the notch.</summary>
    void StepInWindow(int to)
    {
        if (to >= 0 && to < _winRoute.Count && _winRoute[to].Page == Page.Settings) { _win!.WindowStop(_winRoute[to], to, _winRoute.Count); return; }
        _win!.WindowStop(null);
        if (to < 0) return;
        if (to >= _winRoute.Count) { _win.WindowSay("All set"); return; }
        _view.Walk(_winRoute);
        _view.TourTo(to);
        Open(hold: 1);
    }

    // ---- looks ----

    /// <summary>Puts on a look, goes back to the one before, or keeps what there is now. From the notch and from the window.</summary>
    void ActLooks(Hot hot, string name = "")
    {
        if (hot.What == Do.LookSave)
        {
            if (settings.Looks.Count >= ReadyLooks.Most) { Trouble($"{ReadyLooks.Most} is the most. Let go of one first"); return; }
            name = ReadyLooks.NameFor(settings, name);
            settings.Looks.Add(ReadyLooks.Of(settings, name));
            settings.Save();
            ReadLookWalls();
            Did("Saved as " + name);
            return;
        }
        if ((hot.What == Do.LookBack ? settings.LookBefore : _view.LookAt(hot.Which)) is not { } look) return;
        ReadyLooks.PutOn(settings, look);
        _wallWanted = look.Wall;
        settings.Save();
        Place(true);
        _deskFresh = _dirty = true;
        _pollAt = 0;
        Did(hot.What == Do.LookBack ? "Back to how it was" : look.Name + " is on");
    }

    void HangLook(string wall)
    {
        if (wall == settings.Wall) return;
        if (wall == "") PutBack();
        else if (wall == "made") HangMade((settings.Maker.Hung ?? settings.Maker.Design).Copy());
        else if (wall != "own") Hang(Wallpapers.Find(wall));
        else if (settings.WallOwn is { Length: > 0 } own) { _view.Hanging = int.MaxValue; Hang(() => File.Exists(own) ? own : throw new FileNotFoundException(), "own"); }
    }
}
