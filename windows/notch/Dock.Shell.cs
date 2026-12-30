using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>The dock on Windows: its windows, what is open, and what a click does. How it looks and moves is in DockView.</summary>
sealed unsafe partial class Shell
{
    const string DockClass = ClassName + "Dock";

    /// <summary>The dock on one screen. It has up to two helpers: one that Windows shows the real windows in, and a thin edge that waits for the pointer while it's hidden.</summary>
    sealed class DockPane(nint hwnd, nint monitor)
    {
        public readonly nint Hwnd = hwnd, Monitor = monitor;
        public readonly NotchView.DockView View = new() { Gone = true };
        public nint Behind, Rim;
        public Rc Screen, Room;
        public double Scale = 1, RimSince = -1, MadeAt;
        public bool Goes, Full, Ready, Inside;
        public object? Asked, RimAt;
        public DropTarget? Drop;
        public readonly Dictionary<nint, nint> Shown = [];

        readonly nint _dc = CreateCompatibleDC(0);
        nint _bitmap;
        SKSurface? _surface;
        int _wide, _high;
        bool _there;
        public int X, Y;

        public (double X, double Y) In(Pt p) => ((p.X - Room.Left) / Scale, (p.Y - Room.Top) / Scale);

        public void Paint()
        {
            var area = View.Area;
            if (area.IsEmpty) { if (_there) ShowWindow(Hwnd, 0); _there = false; return; }
            X = Room.Left + (int)Math.Floor(area.Left * Scale);
            Y = Room.Top + (int)Math.Floor(area.Top * Scale);
            int w = Math.Min(Room.Right, Room.Left + (int)Math.Ceiling(area.Right * Scale)) - X, h = Math.Min(Room.Bottom, Room.Top + (int)Math.Ceiling(area.Bottom * Scale)) - Y;
            if (w <= 0 || h <= 0 || !Large(w, h) || _surface == null) return;
            var g = _surface.Canvas;
            g.ResetMatrix();
            g.Save();
            g.ClipRect(SKRect.Create(w, h));
            g.Clear(SKColors.Transparent);
            g.Translate(Room.Left - X, Room.Top - Y);
            g.Scale((float)Scale);
            View.Draw(g);
            g.Restore();
            g.Flush();
            var at = new Pt { X = X, Y = Y };
            var size = new Sz { W = w, H = h };
            var from = new Pt();
            var blend = new Blend { Alpha = 255, Format = 1 };
            UpdateLayeredWindow(Hwnd, 0, ref at, ref size, _dc, ref from, 0, ref blend, 2);
            if (!_there) { SetWindowPos(Hwnd, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x40); _there = true; }
        }

        bool Large(int w, int h)
        {
            if (w <= _wide && h <= _high) return true;
            (_wide, _high) = (Math.Max(w, _wide), Math.Max(h, _high));
            _surface?.Dispose();
            _surface = null;
            var info = new BitmapInfo { Size = 40, Width = _wide, Height = -_high, Planes = 1, Bits = 32 };
            nint made = CreateDIBSection(_dc, ref info, 0, out nint bits, 0, 0);
            if (made == 0) { _wide = _high = 0; return false; }
            SelectObject(_dc, made);
            if (_bitmap != 0) DeleteObject(_bitmap);
            _bitmap = made;
            _surface = SKSurface.Create(new SKImageInfo(_wide, _high, SKColorType.Bgra8888, SKAlphaType.Premul), bits, _wide * 4);
            return true;
        }

        public void Dispose()
        {
            foreach (nint t in Shown.Values) DwmUnregisterThumbnail(t);
            _surface?.Dispose();
            DeleteDC(_dc);
            if (_bitmap != 0) DeleteObject(_bitmap);
            RevokeDragDrop(Hwnd);
            foreach (nint w in new[] { Hwnd, Behind, Rim }) if (w != 0) DestroyWindow(w);
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Thumbnail { public uint What; public Rc To, From; public byte Alpha; public int Visible, Inner; }
    [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(nint on, nint of, out nint made);
    [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(nint t);
    [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(nint t, out Sz size);
    [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(nint t, ref Thumbnail how);
    [DllImport("ole32.dll")] static extern int RevokeDragDrop(nint hwnd);
    [DllImport("user32.dll")] static extern bool RegisterShellHookWindow(nint hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll", EntryPoint = "IsIconic")] static extern bool Minimised(nint hwnd);
    [DllImport("user32.dll", EntryPoint = "ShowWindowAsync")] static extern bool ShowOther(nint hwnd, int how);
    [DllImport("user32.dll")] static extern nint GetLastActivePopup(nint hwnd);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint hwnd, uint which);
    [DllImport("user32.dll", EntryPoint = "GetWindowThreadProcessId")] static extern uint ThreadOf(nint hwnd, out uint process);

    readonly List<DockPane> _docks = [];
    readonly Pace _dockPace = new();
    WndProc? _dockProc;
    FrontChanged? _barShows, _cloaked;
    Taskbar? _taskbar;
    uint _shellHook;
    bool _dockMoves, _dockFresh, _dockKeys, _peeking, _barAway, _barKnown, _dockEnds;
    double _dockLast, _dockAt, _dockUntil = double.MaxValue, _roomsAgain = -1;
    bool DockOn => settings.Dock && !_quit && !_dockEnds && !_dockBroken;
    /// <summary>The edge the dock is at. One design has its own.</summary>
    int DockSide => DockShape.Of(settings.DockStyle).SideOf(settings.DockSide);

    /// <summary>Not drawn again by the notch, which has nothing to do with it.</summary>
    void Quietly(Action a) { _work.Enqueue(() => { bool was = _dirty; a(); _quietly = !was; }); PostMessageW(_hwnd, WorkMessage, 0, 0); }

    Taskbar Bar => _taskbar ??= new(Quietly)
    {
        Changed = away =>
        {
            if (!away && DockOn && !_barKnown) { _view.Say("Windows' taskbar stays, the dock is beside it", true); _dirty = true; }
            (_barAway, _barKnown, _dockFresh) = (away, true, true);
        },
        Placed = (hwnd, at) =>
        {
            if (_docks.Find(d => d.Hwnd == hwnd) is not { } d) return;
            d.Room = DockSide switch { 1 => d.Screen with { Left = at.Left }, 2 => d.Screen with { Right = at.Right }, _ => d.Screen with { Bottom = at.Bottom } };
            d.Ready = _dockFresh = true;
        },
        PeekOver = () => { _peeking = false; _dockFresh = true; }
    };

    // ---- in the loop ----

    int _dockFails;
    double _dockFailedAt;
    bool _dockBroken;

    /// <summary>The dock must never take the notch with it. After an error it's made anew, and after three the taskbar stays.</summary>
    void SafeDocks(double now)
    {
        if (_dockBroken && !settings.Dock) (_dockBroken, _dockFails) = (false, 0); // switched off and on tries again
        try { Docks(now); }
        catch (Exception e)
        {
            Crash.Note(e);
            if (now - _dockFailedAt > 60) _dockFails = 0;
            (_dockFails, _dockFailedAt) = (_dockFails + 1, now);
            _dockMoves = false;
            _dockUntil = 1;
            foreach (var d in _docks.ToArray()) { _docks.Remove(d); try { Bar.NoRoom(d.Hwnd); d.Dispose(); } catch (Exception more) { Crash.Note(more); } }
            (_dockFresh, _dockWas) = (true, false);
            if (!DockOn) _taskbar?.Hide(false); // it failed while going, and nothing looks after it from here on
            if (_dockFails < 3) return;
            _dockBroken = true;
            _peeking = false;
            _taskbar?.Hide(false);
            Trouble("Dock problem, the taskbar is back");
        }
    }

    void Docks(double now)
    {
        if (!DockOn && _docks.Count == 0) { _dockMoves = false; _dockUntil = double.MaxValue; return; }
        if (_locked) { _dockMoves = false; return; }
        double passed = now - _dockLast, dt = _dockMoves ? _dockPace.Step(passed) : 1 / 60.0;
        if (!_dockMoves) _dockPace.Restart();
        _dockLast = now;
        if (_dockFresh || now >= _dockAt) { (_dockFresh, _dockAt) = (false, now + 0.5); ArrangeDocks(now); }
        LookAtWindows(now);
        (_dockMoves, _dockUntil) = (false, double.MaxValue);
        for (int i = _docks.Count - 1; i >= 0; i--)
        {
            var d = _docks[i];
            var v = d.View;
            (v.Track, v.Power, v.Volume, v.Clock, v.Calm) = (settings.Music ? _view.Track : null, _view.Power, _view.Volume, DateTime.Now, _view.Calm);
            if (d.RimSince >= 0)
            {
                // Passing over the edge does nothing.
                double rest = d.Full ? 0.45 : 0.12; // longer over a full screen app, where the edge is its own
                if (now - d.RimSince > rest) { d.RimSince = -1; v.Wake(); } else _dockUntil = Math.Min(_dockUntil, rest + 0.005 - (now - d.RimSince));
            }
            v.Step(dt, passed);
            if (v.Moving) { _dockMoves = true; d.Paint(); }
            if (v.Moving || d.Shown.Count > 0) ShowWindowsOf(d);
            _dockUntil = Math.Min(_dockUntil, v.Until);
            if (d.Goes && !v.Visible) { _docks.RemoveAt(i); Bar.NoRoom(d.Hwnd); d.Dispose(); }
        }
        SampleDock(now);
    }

    /// <summary>Which screens have one, how large it is, and where.</summary>
    void ArrangeDocks(double now)
    {
        if (DockOn && !_dockWas) { (_dockWas, _barAsked, _barKnown) = (true, false, false); ReadScreens(); ReadNet(); }
        else if (!DockOn && _dockWas) { _dockWas = _peeking = false; Bar.Hide(false); _seen = null; _flashing.Clear(); }
        if (now >= _dockScreensAt) { _dockScreensAt = now + 10; ReadScreens(); }
        int on = settings.DockOn;
        List<nint> screens = !DockOn ? [] : on >= _screens.Count ? _screens : [_screens[on]];
        foreach (var d in _docks) d.Goes = !screens.Contains(d.Monitor);
        foreach (var m in screens) if (_docks.All(d => d.Monitor != m)) AddDock(m, now);
        // Windows' own only goes once there is something in its place.
        if (DockOn && !_barAsked && _seen != null && _docks.Count > 0) { _barAsked = true; Bar.Hide(true); }
        nint front = GetForegroundWindow();
        foreach (var d in _docks)
        {
            var v = d.View;
            if (!d.Goes)
            {
                var r = MonitorRect(d.Monitor);
                double scale = (GetDpiForMonitor(d.Monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1) * Math.Clamp(settings.DockSize, 60, 160) / 100;
                int thick = (int)Math.Ceiling(DockShape.Of(settings.DockStyle).Keeps * scale);
                bool floats = settings.DockHides || settings.DockYields; // windows may use its place
                object asked = (r, scale, DockSide, floats, _barAway, settings.DockStyle);
                if (!asked.Equals(d.Asked))
                {
                    (d.Asked, d.Screen, d.Scale) = (asked, r, scale);
                    // Even a dock that hides keeps two dots. A maximised window that covers the whole screen is taken for a
                    // full screen one, by Windows and by the app itself, and some then drop their own close button.
                    Bar.Room(d.Hwnd, r, DockSide, floats ? 2 : thick);
                    if (floats) d.Ready = true;
                    if (d.Room.Right == 0 || floats) d.Room = r;
                    v.Again();
                }
                // Something else may have an edge of its own, such as the taskbar when it couldn't be hidden.
                if (floats && WorkArea(d.Monitor) is { Right: > 0 } work) d.Room = DockSide switch
                { // our own two dots don't count
                    1 => r with { Left = work.Left - r.Left > 4 ? work.Left : r.Left },
                    2 => r with { Right = r.Right - work.Right > 4 ? work.Right : r.Right },
                    _ => r with { Bottom = r.Bottom - work.Bottom > 4 ? work.Bottom : r.Bottom },
                };
                v.Settings = Same(v) ? v.Settings : settings;
                v.Screen = new((float)((d.Room.Right - d.Room.Left) / d.Scale), (float)((d.Room.Bottom - d.Room.Top) / d.Scale));
                d.Full = Covered(front, d.Screen).Full;
                // Over a full screen app it waits out of sight and comes when the edge is pointed at. Not over a game.
                v.Yields = d.Full && !Playing() || settings.DockYields && !settings.DockHides && LiesOver(d);
                (v.HasOwn, v.Net, v.Online, v.BinFull) = (_barAway, _net.Kind, _net.Online, _binFull);
            }
            v.Gone = d.Goes || d.Full && Playing() || _peeking || _seen == null || !(d.Ready && _barKnown || now - d.MadeAt > 4);
            Rim(d);
        }
        if (_roomsAgain > 0 && now > _roomsAgain) { _roomsAgain = -1; foreach (var d in _docks) d.Asked = null; }
        bool Same(NotchView.DockView v)
        {
            var looks = (settings.Saves, DockSide, settings.DockStyle, settings.DockHides, settings.Surface);
            if (_docksLook.Equals((v, looks))) return true;
            _docksLook = (v, looks);
            return false;
        }
    }
    (NotchView.DockView?, (int, int, int, bool, int)) _docksLook;
    bool _dockWas, _barAsked;
    double _dockScreensAt;

    nint DockWindowOf(int style, string name) => CreateWindowExW(0x8 | 0x80 | 0x8000000 | style, DockClass, name, 0x80000000, 0, 0, 1, 1, 0, 0, GetModuleHandleW(null), 0);

    void AddDock(nint monitor, double now)
    {
        if (_dockProc == null)
        {
            _dockProc = DockSaid;
            var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _dockProc, Instance = GetModuleHandleW(null), Cursor = _arrow, Name = DockClass };
            RegisterClassExW(ref c);
            _shellHook = RegisterWindowMessageW("SHELLHOOK");
            RegisterShellHookWindow(_hwnd); // tells about every window that opens, closes, comes to the front or asks for attention
            _cloaked = (_, _, hwnd, part, _, _, _) => { if (part == 0 && hwnd != 0) _windowsAt = Math.Min(_windowsAt, Now + 0.15); };
            SetWinEventHook(0x8017, 0x8018, 0, _cloaked, 0, 0, 2); // another virtual desktop
        }
        WatchBar();
        nint made = DockWindowOf(0x80000, "FaceNotch dock");
        if (made == 0) return;
        var d = new DockPane(made, monitor) { MadeAt = now };
        if (_view.Tape != Taping.No) SetWindowDisplayAffinity(made, 0x11);
        d.Drop = new DropTarget(() => true, files => { d.View.Dropping = files != null; if (files == null) d.View.Leave(); }, p => { var (x, y) = d.In(p); d.View.Point(x, y); }, (files, p) => DroppedOn(d, files, p));
        RegisterDragDrop(made, d.Drop);
        d.View.Apps = _dockApps;
        _docks.Add(d);
        _windowsAt = 0;
    }

    uint _barThread;
    nint _barHook;
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    /// <summary>Windows shows its taskbar again at times. It's told here, so that it's gone before anyone sees it.</summary>
    void WatchBar()
    {
        nint bar = FindWindowW("Shell_TrayWnd", null);
        uint thread = bar == 0 ? 0 : ThreadOf(bar, out _);
        if (thread == 0 || thread == _barThread) return;
        _barThread = thread;
        // Windows must not call into the one before once it's gone.
        if (_barHook != 0) UnhookWinEvent(_barHook);
        ThreadOf(bar, out uint process);
        _barShows = (_, _, hwnd, part, _, _, _) => { if (part == 0 && !_peeking && ClassOf(hwnd) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") _taskbar?.Look(); };
        _barHook = SetWinEventHook(0x8002, 0x8002, 0, _barShows, process, thread, 0);
    }

    /// <summary>Whether a window of an app covers the place of the dock, also one behind the window in front.</summary>
    bool LiesOver(DockPane d)
    {
        if (_seen == null) return false;
        var at = d.View.Resting(false);
        float thick = DockShape.Of(settings.DockStyle) is var s ? s.Edge + s.Tall(s.Large) : 0;
        var (w, h) = (d.View.Screen.Width, d.View.Screen.Height);
        at = DockSide switch { 1 => at with { Left = 0, Right = thick }, 2 => at with { Left = w - thick, Right = w }, _ => at with { Top = h - thick, Bottom = h } };
        const int little = 8; // the unseen border of a window, and a window that only touches it
        int left = d.Room.Left + (int)(at.Left * d.Scale) + little, top = d.Room.Top + (int)(at.Top * d.Scale) + little, right = d.Room.Left + (int)(at.Right * d.Scale) - little, bottom = d.Room.Top + (int)(at.Bottom * d.Scale) - little;
        foreach (var app in _seen)
            foreach (var o in app.Windows)
                if (!o.Minimised && IsWindow(o.Hwnd) && !IsIconic(o.Hwnd) && GetWindowRect(o.Hwnd, out var r) && r.Left < right && r.Right > left && r.Top < bottom && r.Bottom > top) return true;
        return false;
    }

    /// <summary>A game or a slide show that has the screen to itself. Windows keeps its own taskbar away then too.</summary>
    static bool Playing() => Notifying(out int state) == 0 && state is 3 or 4;
    [DllImport("shell32.dll", EntryPoint = "SHQueryUserNotificationState")] static extern int Notifying(out int state);

    /// <summary>The thin edge that the pointer has to touch while the dock is hidden.</summary>
    void Rim(DockPane d)
    {
        bool wanted = (settings.DockHides || d.View.Yields) && !d.View.Gone;
        object? at = wanted ? (d.Room, DockSide) : null;
        if (Equals(at, d.RimAt)) return;
        d.RimAt = at;
        if (!wanted) { if (d.Rim != 0) ShowWindow(d.Rim, 0); d.RimSince = -1; return; }
        if (d.Rim == 0)
        {
            if ((d.Rim = DockWindowOf(0x80000, "FaceNotch dock edge")) == 0) return;
            SetLayeredWindowAttributes(d.Rim, 0, 1, 2); // it can't be seen, but it can be touched
        }
        var r = d.Room;
        const int thin = 2;
        var (x, y, w, h) = DockSide switch { 1 => (r.Left, r.Top, thin, r.Bottom - r.Top), 2 => (r.Right - thin, r.Top, thin, r.Bottom - r.Top), _ => (r.Left, r.Bottom - thin, r.Right - r.Left, thin) };
        SetWindowPos(d.Rim, -1, x, y, w, h, 0x10 | 0x40);
    }

    // ---- what is open ----

    sealed record Seen(DockWindows.App App, bool Pinned, List<DockWindows.Open> Windows);
    static readonly HashSet<string> OursIn = [DockApp.Start, DockApp.Search, DockApp.Bin];
    List<Seen>? _seen;
    IReadOnlyList<DockApp> _dockApps = [];
    readonly ConcurrentDictionary<string, (string Name, SKImage? Icon)> _faces = new(); // filled while windows are looked at, and read here
    readonly Dictionary<string, DockWindows.App?> _kept = [];
    readonly List<string> _firstSeen = [];
    readonly HashSet<nint> _flashing = [], _noPicture = [];
    List<string> _pinnedThere = [];
    double _windowsAt, _pinsAt, _binAt;
    bool _lookingAt, _binFull;
    nint _frontApp;

    void LookAtWindows(double now)
    {
        if (!DockOn || now < _windowsAt || _lookingAt) return;
        // Windows tells when something changes. Now and then it's looked up all the same.
        (_lookingAt, _windowsAt) = (true, now + 5);
        bool pins = now >= _pinsAt, bin = now >= _binAt;
        if (pins) _pinsAt = now + 30;
        if (bin) _binAt = now + 20;
        var kept = settings.DockApps?.ToList();
        Task.Run(() =>
        {
            List<Seen>? seen = null;
            bool full = false;
            try
            {
                if (pins) { if (kept == null) _pinnedThere = DockWindows.Pinned(); foreach (var gone in _kept.Where(k => k.Value == null).Select(k => k.Key).ToArray()) _kept.Remove(gone); }
                seen = Sorted(kept ?? [DockApp.Start, DockApp.Search, .. _pinnedThere, DockApp.Bin], DockWindows.All());
                if (bin) full = DockWindows.BinFull();
            }
            // Whatever goes wrong with someone else's window, the next look has to come.
            catch (Exception) { }
            Quietly(() =>
            {
                _lookingAt = false;
                if (bin && full != _binFull) (_binFull, _dockFresh) = (full, true);
                if (seen == null || !settings.Dock) return;
                if (_seen == null) _dockFresh = true;
                _seen = seen;
                TellDocks();
            });
        });
    }

    /// <summary>The apps that stay, in their order, and then the others in the order they were opened. The bin stays at the end.</summary>
    List<Seen> Sorted(List<string> ids, List<DockWindows.Open> open)
    {
        var all = new List<Seen>();
        foreach (var id in ids)
        {
            DockWindows.App? app;
            if (OursIn.Contains(id)) app = new(id, "", "");
            else if (!_kept.TryGetValue(id, out app)) _kept[id] = app = DockWindows.Find(id);
            if (app != null && all.All(s => s.App.Id != app.Id)) all.Add(new(app, true, []));
        }
        var others = new List<Seen>();
        foreach (var w in open)
        {
            var of = all.Find(s => DockWindows.Same(s.App, w)) ?? others.Find(s => s.App == DockWindows.AppOf(w) || DockWindows.Same(s.App, w));
            if (of == null) others.Add(of = new(DockWindows.AppOf(w), false, []));
            of.Windows.Add(w);
        }
        foreach (var o in others.Where(o => !_firstSeen.Contains(o.App.Id)).OrderBy(o => o.Windows.Min(w => Began(w.Process))).ToList()) _firstSeen.Add(o.App.Id);
        _firstSeen.RemoveAll(id => others.All(o => o.App.Id != id));
        int end = all.Count > 0 && all[^1].App.Id == DockApp.Bin ? all.Count - 1 : all.Count;
        all.InsertRange(end, others.OrderBy(o => _firstSeen.IndexOf(o.App.Id)));
        foreach (var s in all)
        {
            // Always in the same order, as the one in front changes all the time.
            s.Windows.Sort((a, b) => a.Hwnd.CompareTo(b.Hwnd));
            if (_faces.ContainsKey(s.App.Id) || OursIn.Contains(s.App.Id)) continue;
            var name = DockWindows.NameOf(s.App);
            _faces[s.App.Id] = (name != "" ? name : s.Windows.FirstOrDefault()?.Title ?? "App", DockWindows.IconOf(s.App, s.Windows.FirstOrDefault()?.Hwnd ?? 0));
        }
        return all;
    }

    static DateTime Began(uint process)
    {
        try { using var p = Process.GetProcessById((int)process); return p.StartTime; }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception) { return DateTime.MaxValue; }
    }

    void TellDocks()
    {
        if (_seen == null) return;
        nint front = GetAncestor(GetForegroundWindow(), 3);
        // Our own windows, such as the dock's menu, don't count as being in front.
        if (front != 0) { ThreadOf(front, out uint whose); if (whose != Environment.ProcessId) _frontApp = front; }
        _flashing.RemoveWhere(w => w == _frontApp || _seen.All(s => s.Windows.All(o => o.Hwnd != w)));
        var apps = _seen.Select(s =>
        {
            var (name, icon) = s.App.Id switch { DockApp.Start => ("Start", null), DockApp.Search => ("Search", null), DockApp.Bin => ("Recycle Bin", null), _ => _faces.GetValueOrDefault(s.App.Id) };
            return new DockApp(s.App.Id, name ?? "", icon, s.Pinned, [.. s.Windows.Select(w => new DockWindow(w.Hwnd, w.Title, w.Minimised, !_noPicture.Contains(w.Hwnd), w.Aspect))], s.Windows.Any(w => w.Hwnd == _frontApp), s.Windows.Any(w => _flashing.Contains(w.Hwnd)));
        }).ToList();
        if (apps.Count == _dockApps.Count && apps.Zip(_dockApps).All(p => p.First with { Windows = p.Second.Windows } == p.Second && p.First.Windows.SequenceEqual(p.Second.Windows))) return;
        _dockApps = apps;
        _view.DockSeen = apps;
        foreach (var d in _docks) d.View.Apps = apps;
    }

    /// <summary>Said by Windows: a window has come, gone, come to the front, or wants attention.</summary>
    void WindowSaid(int what, nint hwnd)
    {
        if (!DockOn) return;
        switch (what)
        {
            case 4 or 0x8004: _flashing.Remove(hwnd); TellDocks(); _dockFresh = true; Soon(0.1); break;
            case 0x8006: if (hwnd != _frontApp && _flashing.Add(hwnd)) TellDocks(); break;
            case 6: Soon(0.4); break; // its title
            case 2: _noPicture.Remove(hwnd); Soon(0.06); break;
            case 1 or 13: Soon(0.06); break;
        }
        void Soon(double s) => _windowsAt = Math.Min(_windowsAt, Now + s);
    }

    // ---- the connection ----

    (string Kind, bool Online) _net = ("wifi", true);
    bool _netHeard;
    void ReadNet()
    {
        if (!_netHeard) { _netHeard = true; NetworkChange.NetworkAddressChanged += (_, _) => { if (settings.Dock) ReadNet(); }; }
        Task.Run(() =>
        {
            (string, bool) net = ("wifi", false);
            try
            {
                var up = NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) && n.GetIPProperties().GatewayAddresses.Count > 0).ToList();
                if (up.Count > 0) net = (up.Any(n => n.NetworkInterfaceType == NetworkInterfaceType.Ethernet) ? "ethernet" : "wifi", true);
            }
            catch (NetworkInformationException) { net = ("wifi", true); }
            Quietly(() => { if (_net != net) (_net, _dockFresh) = (net, true); });
        });
    }

    // ---- the real windows in their cards ----

    void ShowWindowsOf(DockPane d)
    {
        var all = d.View.Previews().Where(p => p.Alpha > 0.02).ToList();
        foreach (nint gone in d.Shown.Keys.Where(k => all.All(p => p.Window != k)).ToArray()) { DwmUnregisterThumbnail(d.Shown[gone]); d.Shown.Remove(gone); }
        if (all.Count == 0) { if (d.Behind != 0) ShowWindow(d.Behind, 0); return; }
        if (d.Behind == 0 && (d.Behind = DockWindowOf(0x200000, "FaceNotch previews")) == 0) return;
        int Dots(float v, int from) => from + (int)Math.Round(v * d.Scale);
        var at = all.Select(p => (p.Window, p.Alpha, Left: Dots(p.At.Left, d.Room.Left), Top: Dots(p.At.Top, d.Room.Top), Right: Dots(p.At.Right, d.Room.Left), Bottom: Dots(p.At.Bottom, d.Room.Top))).ToList();
        int left = at.Min(a => a.Left), top = at.Min(a => a.Top), right = at.Max(a => a.Right), bottom = at.Max(a => a.Bottom);
        foreach (var (window, alpha, l, t, r, b) in at)
        {
            if (!d.Shown.TryGetValue(window, out nint thumb))
            {
                // One that was minimised all along has no picture. Its app's icon is there instead.
                bool none = DwmRegisterThumbnail(d.Behind, window, out thumb) != 0;
                if (!none && (DwmQueryThumbnailSourceSize(thumb, out var size) != 0 || size.W < 60 || size.H < 60)) { DwmUnregisterThumbnail(thumb); none = true; }
                if (none) { _noPicture.Add(window); Quietly(TellDocks); continue; }
                d.Shown[window] = thumb;
            }
            var how = new Thumbnail { What = 1 | 4 | 8, To = new Rc { Left = l - left, Top = t - top, Right = r - left, Bottom = b - top }, Alpha = (byte)(255 * Math.Clamp(alpha, 0, 1)), Visible = 1 };
            DwmUpdateThumbnailProperties(thumb, ref how);
        }
        SetWindowPos(d.Behind, d.Hwnd, left, top, right - left, bottom - top, 0x10 | 0x40);
    }

    // ---- what is done with it ----

    DockApp? AppIn(string id) => _dockApps.FirstOrDefault(a => a.Id == id);
    DockWindows.App? Known(string id) => _seen?.Find(s => s.App.Id == id)?.App;

    void Act(DockPane d, DockHit hit)
    {
        switch (hit.What)
        {
            case DockDo.App: Clicked(d, hit.Id); break;
            case DockDo.Window: d.View.Shut(); ToFront(hit.Window); break;
            case DockDo.CloseWindow: CloseOther(hit.Window); break;
            case DockDo.Order or DockDo.Remove: Moved(d, hit); break;
#if WINDOWS
            case DockDo.Play: _music.Toggle(); break;
#endif
            case DockDo.MusicPage: d.View.ShutSong(); Tuck(false); Open(settings.MusicPage ? Page.Music : Page.Home, 4); break;
#if WINDOWS
            case DockDo.Previous: _music.Previous(); break;
            case DockDo.Next: _music.Next(); break;
#endif
            case DockDo.System: if (settings.Quick) { Tuck(false); Open(Page.Quick, 4); } else Taskbar.Press(0x5B, 'A'); break;
            // Windows 11 has its notifications apart from the quick settings.
            case DockDo.Time or DockDo.Bell: Taskbar.Press(0x5B, Environment.OSVersion.Version.Build >= 22000 ? 'N' : 'A'); break;
            case DockDo.Own: TrayPanel(d); break;
        }
    }

    /// <summary>Something was moved or taken out: the items keep their places, and an app that was moved the apps theirs.</summary>
    void Moved(DockPane d, DockHit hit)
    {
        bool removed = hit.What == DockDo.Remove;
        settings.DockItems = d.View.Items(hit.Id, removed);
        if (DockExtras.Is(hit.Id)) settings.Save();
        else KeepApps(d.View.Order(hit.Id, removed));
    }

    /// <summary>Windows' own taskbar, with the icons by the clock, until it isn't used any more.</summary>
    void ShowOwn() { if (!_barAway) return; (_peeking, _dockFresh) = (true, true); Bar.Peek(); }

    void Clicked(DockPane d, string id)
    {
        if (DockExtras.Is(id))
        {
            if (id == DockExtras.Id("clock")) Taskbar.Press(0x5B, Environment.OSVersion.Version.Build >= 22000 ? 'N' : 'A');
            else Launch(id == DockExtras.Id("net") ? "ms-settings:network" : id == DockExtras.Id("disk") ? "shell:MyComputerFolder" : "taskmgr.exe");
            return;
        }
        if (id is DockApp.Start or DockApp.Search) { ToggleSearch(d); return; }
        if (id == DockApp.Bin) { Launch("shell:RecycleBinFolder"); return; }
        if (AppIn(id) is not { } app) return;
        if (app.Windows.Count == 0) { NewWindow(d, id); return; }
        if (app.Windows.Count > 1) { d.View.ShowWindows(id); return; }
        d.View.Shut();
        nint w = app.Windows[0].Id;
        if (w == _frontApp && !Minimised(w)) ShowOther(w, 6); else ToFront(w);
    }

    void ToFront(nint w)
    {
        if (Minimised(w)) ShowOther(w, 9);
        nint top = GetLastActivePopup(w); // an open question of that window
        SetForegroundWindow(top != 0 ? top : w);
    }

    static void CloseOther(nint w) => PostMessageW(w, 0x112, 0xF060, 0); // as its own cross does, so it can still ask to save

    void NewWindow(DockPane d, string id)
    {
        if (Known(id) is not { } app || app.Path == DockWindows.Apps) return;
        d.View.Shut();
        d.View.Started(id);
        Launch(app.Path);
    }

    /// <summary>On a thread of its own, as Windows can take its time over it.</summary>
    static void Aside(Action a) { var t = new Thread(() => a()) { IsBackground = true }; t.SetApartmentState(ApartmentState.STA); t.Start(); }
    static void Launch(string what) => Aside(() => Start(what));

    void KeepApps(List<string> ids)
    {
        settings.DockApps = [.. ids.Select(id => OursIn.Contains(id) || _seen?.Find(s => s.App.Id == id) is not { Pinned: false } s ? id : DockWindows.Keep(s.App)).Where(id => id != "").Distinct()];
        settings.Save();
        _windowsAt = 0;
    }

    void DroppedOn(DockPane d, string[] files, Pt p)
    {
        var (x, y) = d.In(p);
        var hit = d.View.HitTest(x, y);
        d.View.Leave();
        if (hit.What != DockDo.App) return;
        if (hit.Id == DockApp.Bin) { Aside(() => { DockWindows.ToBin(files, 0); Quietly(() => _binAt = _windowsAt = 0); }); return; }
        if (Known(hit.Id) is not { } app || OursIn.Contains(hit.Id)) return;
        var exe = app.Exe != "" ? app.Exe : _seen?.Find(s => s.App.Id == hit.Id)?.Windows.FirstOrDefault()?.Exe ?? "";
        d.View.Started(hit.Id);
        Aside(() =>
        {
            if (app.Package.Contains('!')) { if (!DockWindows.OpenWith(app.Package, files)) MessageBeep(0x30); return; }
            if (exe == "" || DockWindows.IsHost(exe)) { MessageBeep(0x30); return; }
            try { var start = new ProcessStartInfo(exe) { UseShellExecute = false }; foreach (var f in files) start.ArgumentList.Add(f); Process.Start(start)?.Dispose(); }
            catch (Exception e) when (e is Win32Exception or IOException) { MessageBeep(0x30); }
        });
    }

    void SwitchDockOff()
    {
        settings.Dock = false;
        settings.Save();
        Keys();
        _dockFresh = true;
        Did("The dock is off", Row("Dock instead of the taskbar"));
    }

    // ---- its menu ----

    void DockMenu(DockPane d, DockHit hit)
    {
        nint menu = CreatePopupMenu();
        void Item(int id, string text, bool ticked = false) => AppendMenuW(menu, ticked ? 8u : 0, id, text.Replace("&", "&&"));
        void Rule() => AppendMenuW(menu, 0x800, 0, null);
        var app = hit.What is DockDo.App or DockDo.Window && !OursIn.Contains(hit.Id) && !DockExtras.Is(hit.Id) ? AppIn(hit.Id) : null;
        nint front = _frontApp;
        if (DockExtras.Is(hit.Id)) { Item(40, "Take out of the dock"); Item(26, "Dock settings"); }
        else if (app != null)
        {
            for (int i = 0; i < Math.Min(12, app.Windows.Count); i++) Item(100 + i, app.Windows[i].Title is { Length: > 60 } t ? t[..58] + "..." : app.Windows[i].Title, app.Windows[i].Id == front);
            if (app.Windows.Count > 0) Rule();
            // Some programs run other people's, such as Java, and can't be started or kept by themselves.
            if (!app.Id.StartsWith("window:")) Item(1, app.Windows.Count > 0 ? "New window" : "Open");
            if (app.Pinned || Known(app.Id) is { } known && DockWindows.Keep(known) != "") Item(2, app.Pinned ? "Take out of the dock" : "Keep in the dock");
            if (app.Windows.Count > 0) { Rule(); Item(3, "End task"); }
        }
        else
        {
            if (hit.Id == DockApp.Start) { Item(20, "Windows' tools for this button"); Rule(); }
            if (hit.Id == DockApp.Bin) { Item(21, "Open"); if (_binFull) Item(22, "Empty Recycle Bin"); Rule(); }
            Item(30, "Start button", _dockApps.Any(a => a.Id == DockApp.Start));
            Item(31, "Search", _dockApps.Any(a => a.Id == DockApp.Search));
            Item(32, "Recycle Bin", _dockApps.Any(a => a.Id == DockApp.Bin));
            Item(23, "The taskbar's apps again");
            Rule();
            if (_barAway) Item(24, "Show Windows' taskbar for a moment");
            Item(25, "Task Manager");
            Item(26, "Dock settings");
            Item(27, "Switch the dock off" + (_dockKeys ? "\tCtrl+Alt+" + (Letters('D') ? "Shift+" : "") + "D" : ""));
        }
        d.View.Shut();
        GetCursorPos(out var p);
        SetForegroundWindow(d.Hwnd); // or the menu wouldn't close when clicking elsewhere
        _menu = true;
        int chosen = TrackPopupMenu(menu, 0x100 | 0x2 | (DockSide == 0 ? 0x20u : 0), p.X, p.Y, 0, d.Hwnd, 0);
        _menu = false;
        PostMessageW(d.Hwnd, 0, 0, 0);
        DestroyMenu(menu);
        d.View.Leave();
        d.Inside = false;
        // What was in front gets the keyboard back.
        if (GetForegroundWindow() == d.Hwnd && front != 0 && !Minimised(front)) SetForegroundWindow(front);
        switch (chosen)
        {
            case >= 100: ToFront(app!.Windows[chosen - 100].Id); break;
            case 1: NewWindow(d, app!.Id); break;
            case 2: if (app!.Pinned) { settings.DockItems = d.View.Items(app.Id, true); KeepApps(d.View.Order(app.Id, true)); } else { var ids = d.View.Order(); ids.Insert(ids.Count > 0 && ids[^1] == DockApp.Bin ? ids.Count - 1 : ids.Count, app.Id); KeepApps(ids); } break;
            case 3: EndTask([.. app!.Windows.Select(w => w.Id)]); break;
            case 20: Taskbar.Press(0x5B, 'X'); break;
            case 21: Launch("shell:RecycleBinFolder"); break;
            case 22: Aside(() => { DockWindows.EmptyBin(0); Quietly(() => _binAt = _windowsAt = 0); }); break;
            case 23: settings.DockApps = null; settings.Save(); _pinsAt = _windowsAt = 0; break;
            case 24: ShowOwn(); break;
            case 25: Launch("taskmgr.exe"); break;
            case 26: Tuck(false); Open(Page.Settings, 6); _view.ShowRow("Dock instead of the taskbar"); break;
            case 27: SwitchDockOff(); break;
            case 30: Toggle(DockApp.Start, true); break;
            case 31: Toggle(DockApp.Search, true); break;
            case 32: Toggle(DockApp.Bin, false); break;
            case 40: settings.DockItems = [.. settings.DockItems.Where(i => DockExtras.Id(i.Kind) != hit.Id)]; settings.Save(); break;
        }
        void Toggle(string id, bool first)
        {
            var ids = d.View.Order();
            if (!ids.Remove(id)) ids.Insert(!first ? ids.Count : id == DockApp.Search && ids.Count > 0 && ids[0] == DockApp.Start ? 1 : 0, id);
            KeepApps(ids);
        }
    }

    /// <summary>Stops the app at once, as "End task" on Windows' taskbar does. Unsaved work in it is lost.</summary>
    void EndTask(nint[] windows)
    {
        foreach (nint window in windows)
        {
            GetWindowThreadProcessId(window, out uint id);
            try
            {
                using var p = Process.GetProcessById((int)id);
                if (p.ProcessName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                {
                    // The frame is Windows'. The app is what sits inside it.
                    nint inside = FindWindowExW(window, 0, "Windows.UI.Core.CoreWindow", null);
                    if (inside == 0) { PostMessageW(window, 0x10, 0, 0); continue; }
                    GetWindowThreadProcessId(inside, out id);
                    using var app = Process.GetProcessById((int)id);
                    app.Kill();
                }
                // Explorer also draws the desktop, and ending ourselves is what Quit is for.
                else if (p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase) || p.Id == Environment.ProcessId) PostMessageW(window, 0x10, 0, 0);
                else p.Kill(entireProcessTree: true);
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or Win32Exception or AggregateException) { Trouble("Windows didn't let that one be ended"); }
        }
    }

    // ---- what Windows tells ----

    /// <summary>Looks at what the notch's own window is told. True when that was all.</summary>
    bool DockHears(uint msg, nint w, nint l)
    {
        if (msg == Tray.Created)
        {
            // Explorer has started again, and knows nothing of what was there.
            if (settings.Tray) _tray.Again();
            if (_docks.Count > 0) { WatchBar(); _taskbar?.Again(); _dockFresh = true; }
            return true;
        }
        if (msg == _shellHook && _shellHook != 0) { WindowSaid((int)w, l); return true; }
        if (msg is 0x7E or 0x2E0 || msg == 0x1A && w == 0x2F) { _dockFresh = true; if (msg == 0x7E) _dockScreensAt = 0; }
        if (msg == 0x312 && w == 9) { SwitchDockOff(); return true; }
        // The session ends as soon as this returns.
        if (msg == 0x16 && w != 0) EndDock();
        return false;
    }

    nint DockSaid(nint hwnd, uint msg, nint w, nint l)
    {
        if (msg == 0x21) return 3; // clicking never activates it
        if (msg == 0x10) return 0;
        if (_docks.Find(o => o.Hwnd == hwnd || o.Rim == hwnd) is not { } d) return DefWindowProcW(hwnd, msg, w, l);
        if (hwnd == d.Rim)
        {
            if (msg == 0x200 && d.RimSince < 0) { d.RimSince = Now; Follow(); }
            else if (msg == 0x2A3) d.RimSince = -1;
            return DefWindowProcW(hwnd, msg, w, l);
        }
        void Follow() { var t = new Native.Track { Size = Marshal.SizeOf<Native.Track>(), Flags = 2, Hwnd = hwnd }; TrackMouseEvent(ref t); }
        try
        {
            GetCursorPos(out var p);
            var (x, y) = d.In(p);
            switch (msg)
            {
                case 0x20: SetCursor(_arrow); return 1;
                case 0x200: if (!d.Inside) { d.Inside = true; Follow(); } d.View.Point(x, y); return 0;
                case 0x2A3: d.Inside = false; d.View.Leave(); return 0;
                case 0x201 or 0x203: SetCapture(hwnd); d.View.Press(x, y); return 0;
                case 0x202:
                    var done = d.View.Release(x, y);
                    ReleaseCapture();
                    Act(d, done);
                    if (!d.View.Contains(x, y)) d.View.Leave();
                    return 0;
                case 0x215: d.View.Cancel(); return 0;
                case 0x208: if (d.View.HitTest(x, y) is { What: DockDo.App } hit && !OursIn.Contains(hit.Id)) NewWindow(d, hit.Id); else if (d.View.HitTest(x, y) is { What: DockDo.Window } one) CloseOther(one.Window); return 0;
                case 0x205: DockMenu(d, d.View.HitTest(x, y)); return 0;
                case 0x20A: if (d.View.HitTest(x, y).What == DockDo.System) SetVolume(Math.Clamp((_view.Volume.Muted ? 0 : _view.Volume.Level) + (short)(w >> 16) / 120.0 * 0.04, 0, 1)); return 0;
                // Others have taken or given back an edge. Not at once, or two docks could go on answering each other.
                case Taskbar.RoomMessage: if (w == 1 && _roomsAgain < 0) _roomsAgain = Now + 1; else if (w == 2) _dockFresh = true; return 0;
            }
        }
        catch (Exception e) { Crash.Note(e); }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    /// <summary>The taskbar is back when this returns, or the watcher brings it back.</summary>
    void EndDock()
    {
        if (_dockEnds) return;
        _dockEnds = true;
        _taskbar?.Leave();
        foreach (var d in _docks) d.Dispose();
        _docks.Clear();
    }
}
