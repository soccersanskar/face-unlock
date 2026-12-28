using System.ComponentModel;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// The window of our search panel, which the dock's Start and search buttons open instead of Windows' own. Windows' key still
/// opens Windows' Start. It lives only while it shows, and goes when something else is clicked.
/// </summary>
sealed unsafe partial class Shell
{
    const string FindClass = ClassName + "Search";
    const int FindRoom = 24; // for the shadow around it, and how far it stays from the dock, which it so never covers

    NotchView.SearchPanel? _find;
    nint _findHwnd;
    WndProc? _findProc;
    bool _findClass, _findDirty, _findGoes, _findInside;
    readonly Sheet _findSheet = new();
    SKImage? _findShadow;
    double _findIn, _findLast, _findScale = 1, _findClosedAt = -1;
    int _findX, _findY, _findSide;
    Rc _findScreen;
    nint _findBefore;
    Behind? _findBehind;
    SKPoint _findBehindAt;
    CancellationTokenSource? _findLooking;
    char _findHalf;

    [DllImport("powrprof.dll")] static extern bool SetSuspendState(bool hibernate, bool force, bool noWake);

    int FindWide => (int)Math.Ceiling((NotchView.SearchPanel.Wide + 2 * FindRoom) * _findScale);
    int FindHigh => (int)Math.Ceiling((NotchView.SearchPanel.High + 2 * FindRoom) * _findScale);

    /// <summary>Opens the panel by the dock it was asked from, or closes it if it's there.</summary>
    void ToggleSearch(DockPane d)
    {
        // The click on the button may itself have closed it a moment ago.
        if (_find != null && !_findGoes) { CloseSearch(true); return; }
        if (Now - _findClosedAt < 0.25) return;
        if (_find != null) EndSearch();
        if (!OpenSearch(d)) Taskbar.Press(0x5B, 'S'); // Windows' own is better than nothing
    }

    bool OpenSearch(DockPane d)
    {
        if (_locked) return false;
        nint instance = GetModuleHandleW(null);
        if (!_findClass)
        {
            _findProc = SearchSaid;
            var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _findProc, Instance = instance, Cursor = _arrow, Name = FindClass };
            if (RegisterClassExW(ref c) == 0) return false;
            _findClass = true;
        }
        d.View.Shut();
        var screen = d.Screen;
        double scale = GetDpiForMonitor(d.Monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        var work = WorkArea(d.Monitor);
        if (work.Right <= work.Left) work = screen;
        // Never larger than the screen has room for.
        scale = Math.Max(0.5, Math.Min(scale, Math.Min((work.Right - work.Left - 16) / (double)NotchView.SearchPanel.Wide, (work.Bottom - work.Top - 16) / (double)(NotchView.SearchPanel.High + 90))));
        (_findScale, _findScreen, _findSide) = (scale, screen, DockSide);

        // Beside the dock, in the middle of that edge.
        int w = (int)(NotchView.SearchPanel.Wide * scale), h = (int)(NotchView.SearchPanel.High * scale), gap = (int)Math.Ceiling(FindRoom * scale);
        int keep = (int)Math.Ceiling(DockShape.Of(settings.DockStyle).Keeps * d.Scale);
        int x = (screen.Left + screen.Right - w) / 2, y = (screen.Top + screen.Bottom - h) / 2;
        if (_findSide == 1) x = screen.Left + keep + gap; else if (_findSide == 2) x = screen.Right - keep - gap - w; else y = screen.Bottom - keep - gap - h;
        y = Math.Max(work.Top + 8, y);
        int room = (int)(FindRoom * scale);
        (_findX, _findY) = (x - room, y - room);

        _find = new() { User = Environment.UserName };
        _find.Reset();
        _find.Picture = f => Pictured(f).Icon;
        _findHwnd = CreateWindowExW(0x80000 | 0x80 | 0x8, FindClass, "FaceNotch Search", 0x80000000, _findX, _findY, FindWide, FindHigh, 0, 0, instance, 0);
        if (_findHwnd == 0) { _find = null; return false; }
        (_findIn, _findLast, _findGoes, _findDirty, _findInside) = (0, Now, false, true, false);
        nint front = GetForegroundWindow();
        _findBefore = front == d.Hwnd ? 0 : front;
        FindApps();
        ShowWindow(_findHwnd, 5);
        SetForegroundWindow(_findHwnd);
        SetFocus(_findHwnd);
        return true;
    }

    /// <summary>The list of apps is kept from the last time, and made anew when it's old.</summary>
    void FindApps()
    {
        ListApps();
        if (_find is { } open) open.Listed = _apps.Count > 0;
        if (_apps.Count > 0 && Now - _appsAt < 120) return;
        _appsAt = Now;
        Finder.Downloads = DownloadsFolder();
        OnShellThread(() => { var all = Finder.Apps(); Later(() => { _apps = all; if (_find is { } v) v.Listed = true; ListApps(); LookFor(); }); });
    }

    void ListApps()
    {
        if (_find is not { } v) return;
        var often = settings.Used.OrderByDescending(u => u.Value).Select(u => _apps.FirstOrDefault(a => a.Open == u.Key)).OfType<Found>().Take(6).ToList();
        v.Apps(often, [.. _apps.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)]);
        if (v.Query.Text.Trim() != "") FindTyped();
        _findDirty = true;
    }

    /// <summary>What was typed: apps, settings and sums at once, files a moment later.</summary>
    void FindTyped()
    {
        if (_find is not { } v) return;
        _findLooking?.Cancel();
        v.Changed();
        _findDirty = true;
        var typed = v.Query.Text.Trim();
        if (typed == "") return;
        var sum = Finder.Sum(typed);
        var apps = Finder.Best(_apps, typed, settings.Used, 5);
        // An app of the same name is the same thing.
        var pages = Searching.Settings(typed).Where(p => apps.All(a => a.Name != p.Name)).ToList();
        Fill([]);
        if (Finder.Query(typed) == null) return;
        var stop = _findLooking = new CancellationTokenSource();
        Task.Delay(140, stop.Token).ContinueWith(_ => OnShellThread(() =>
        {
            if (stop.IsCancellationRequested) return;
            var files = Finder.Best(Finder.Files(typed, stop.Token), typed, settings.Used, 5);
            Later(() => { if (!stop.IsCancellationRequested && _find == v && files.Count > 0) { var chosen = v.Picked; Fill(files); if (chosen is { Kind: not "web" }) while (v.Picked?.Open != chosen.Open && v.Chosen < v.Items.Count - 1) v.Move(0, 1); } });
        }), stop.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);

        void Fill(List<Found> files)
        {
            var all = new List<Found>();
            if (sum != null) all.Add(new("sum", sum, "Copy", sum));
            // The one that fits best comes first, whether it's an app or a setting.
            bool pageFirst = pages.Count > 0 && Finder.Fit(pages[0].Name, typed) > (apps.Count > 0 ? Finder.Fit(apps[0].Name, typed) : 0);
            if (pageFirst) { all.Add(pages[0]); all.AddRange(apps); all.AddRange(pages.Skip(1)); }
            else { all.AddRange(apps); all.AddRange(pages); }
            all.AddRange(files);
            all.Add(Searching.Web(typed));
            v.Results(all);
            _findDirty = true;
        }
    }

    void CloseSearch(bool back)
    {
        if (_find == null || _findGoes) return;
        _findLooking?.Cancel();
        (_findGoes, _findDirty, _findClosedAt) = (true, true, Now);
        if (back && _findBefore != 0 && GetForegroundWindow() == _findHwnd) SetForegroundWindow(_findBefore);
    }

    void EndSearch()
    {
        if (_find == null) return;
        var window = _findHwnd;
        (_find, _findHwnd, _findGoes) = (null, 0, false);
        DestroyWindow(window);
        _findSheet.Dispose();
        _findShadow?.Dispose();
        _findShadow = null;
        _findBehind?.Dispose();
        _findBehind = null;
    }

    // ---- every time around ----

    void SearchTick(double now)
    {
        if (_find == null) return;
        if (_locked) { EndSearch(); return; }
        // Windows doesn't always let it come to the front, and then it is never told that a click went elsewhere, and stayed.
        if (!_findGoes && GetForegroundWindow() != _findHwnd && ((GetAsyncKeyState(1) | GetAsyncKeyState(2)) & 0x8000) != 0 && GetCursorPos(out var at))
        {
            int room = (int)(FindRoom * _findScale);
            if (at.X < _findX + room || at.Y < _findY + room || at.X > _findX + FindWide - room || at.Y > _findY + FindHigh - room) CloseSearch(false);
        }
        double to = _findGoes ? 0 : 1, passed = Math.Clamp(now - _findLast, 0.001, 0.05);
        _findLast = now;
        if (_findIn != to)
        {
            _findIn = _view.Calm ? to : _findGoes ? Math.Max(0, _findIn - passed / 0.12) : Math.Min(1, _findIn + passed / 0.18);
            _findDirty = true;
            _windowMoves = true; // keeps the loop going in step with the screen
        }
        if (_findGoes && _findIn <= 0) { EndSearch(); return; }
        if (!_findDirty) return;
        _findDirty = false;
        PaintSearch();
    }

    void PaintSearch()
    {
        var v = _find!;
        int wide = FindWide, high = FindHigh;
        var g = _findSheet.Room(wide, high);
        g.Clear(SKColors.Transparent);
        if (_findShadow == null)
        {
            // Blurred at a quarter of the size, which looks the same and is quick.
            using var small = SKSurface.Create(new SKImageInfo(wide / 4 + 1, high / 4 + 1, SKColorType.Bgra8888, SKAlphaType.Premul));
            var c = small.Canvas;
            c.Scale((float)_findScale / 4);
            using var ink = new SKPaint { Color = SKColors.Black.WithAlpha(120), IsAntialias = true };
            using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 9);
            ink.MaskFilter = blur;
            c.DrawRoundRect(SKRect.Create(FindRoom, FindRoom + 6, NotchView.SearchPanel.Wide, NotchView.SearchPanel.High - 4), NotchView.SearchPanel.Round, NotchView.SearchPanel.Round, ink);
            _findShadow = small.Snapshot();
        }
        g.DrawImage(_findShadow, SKRect.Create(_findShadow.Width * 4, _findShadow.Height * 4), new SKSamplingOptions(SKFilterMode.Linear));
        g.Scale((float)_findScale);
        g.Translate(FindRoom, FindRoom);
        var plate = SKRect.Create(NotchView.SearchPanel.Wide, NotchView.SearchPanel.High);
        using (var shape = new SKPath())
        {
            shape.AddRoundRect(plate, NotchView.SearchPanel.Round, NotchView.SearchPanel.Round);
            int surface = settings.Surface;
            var box = plate;
            box.Offset(-_findBehindAt.X, -_findBehindAt.Y);
            var (one, two) = _view.SurfaceColours;
            // It covers the shadow that lies below it.
            using (var clear = new SKPaint { BlendMode = SKBlendMode.Clear, IsAntialias = true }) g.DrawPath(shape, clear);
            Surfaces.Fill(g, shape, new(surface, settings, box, NotchView.SearchPanel.Round, NotchView.SearchPanel.Round, false, 1, _findBehind, one, two, false));
            // Clear glass under something this large gets a little smoke, so that the names stay easy to read.
            if (Surfaces.Real(surface, _findBehind) == 3) { using var smoke = new SKPaint { Color = SKColors.Black.WithAlpha(72), IsAntialias = true }; g.DrawPath(shape, smoke); }
            double shade = Text.Shade;
            Text.Shade = Surfaces.TextShade(Surfaces.Real(surface, _findBehind));
            g.Save();
            g.ClipPath(shape, antialias: true);
            v.Draw(g);
            g.Restore();
            Text.Shade = shade;
        }
        // It comes out of the dock and goes back to it.
        double t = 1 - Math.Pow(1 - _findIn, 3);
        int by = (int)Math.Round((1 - t) * 16 * _findScale);
        _findSheet.Show(_findHwnd, _findX + (_findSide == 1 ? -by : _findSide == 2 ? by : 0), _findY + (_findSide == 0 ? by : 0), t);
    }

    // ---- what Windows tells it ----

    (double X, double Y) InSearch(nint l) => ((short)l / _findScale - FindRoom, (short)(l >> 16) / _findScale - FindRoom);

    nint SearchSaid(nint hwnd, uint msg, nint w, nint l)
    {
        if (hwnd != _findHwnd || _find is not { } v) return DefWindowProcW(hwnd, msg, w, l);
        try
        {
            switch (msg)
            {
                case 0x14: return 1;
                case 0x20 when (l & 0xFFFF) == 1:
                    SetCursor(v.Over.What == PanelDo.None ? _arrow : v.Over.What == PanelDo.Box ? _beam != 0 ? _beam : _beam = LoadCursorW(0, 32513) : _hand);
                    return 1;
                case 0x200:
                    if (!_findInside)
                    {
                        _findInside = true;
                        var t = new Native.Track { Size = Marshal.SizeOf<Native.Track>(), Flags = 2, Hwnd = hwnd };
                        TrackMouseEvent(ref t);
                    }
                    var (mx, my) = InSearch(l);
                    if (v.Point(mx, my)) _findDirty = true;
                    return 0;
                case 0x2A3: _findInside = false; if (v.Point(-1000, -1000)) _findDirty = true; return 0;
                case 0x202:
                    var (x, y) = InSearch(l);
                    // The shadow is outside of it.
                    if (x < 0 || y < 0 || x > NotchView.SearchPanel.Wide || y > NotchView.SearchPanel.High) { CloseSearch(true); return 0; }
                    SearchPressed(v.HitTest(x, y));
                    return 0;
                case 0x20A: v.Wheel((short)(w >> 16) / 120.0); _findDirty = true; return 0;
                case 0x100: SearchKey(v, (int)w); return 0;
                case 0x102: SearchLetter(v, (char)w); return 0;
                case 0x06: if ((w & 0xFFFF) == 0) CloseSearch(false); break;
                case 0x10: CloseSearch(true); return 0;
            }
        }
        catch (Exception e) when (e is Win32Exception or COMException or IOException or UnauthorizedAccessException or InvalidOperationException) { }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    void SearchKey(NotchView.SearchPanel v, int key)
    {
        var t = v.Query;
        bool ctrl = (GetKeyState(0x11) & 0x8000) != 0 && (GetKeyState(0x12) & 0x8000) == 0, shift = (GetKeyState(0x10) & 0x8000) != 0;
        _findDirty = true;
        bool typed = t.Text != "";
        switch (key)
        {
            case 0x1B: if (typed) { t.Clear(); FindTyped(); } else CloseSearch(true); return;
            case 0x26: v.Move(0, -1); return;
            case 0x28: v.Move(0, 1); return;
            case 0x09: v.Move(shift ? -1 : 1, 0); return;
            case 0x25: if (typed) t.Left(); else v.Move(-1, 0); return;
            case 0x27: if (typed) t.Right(); else v.Move(1, 0); return;
            case 0x24: t.Home(); return;
            case 0x23: t.End(); return;
            case 0x2E: t.Delete(); break;
            case 'V' when ctrl: t.Type(Copies.Text(_findHwnd)); break;
            default: return;
        }
        FindTyped();
    }

    void SearchLetter(NotchView.SearchPanel v, char c)
    {
        var t = v.Query;
        if (c == '\r') { if (v.Picked is { } f) OpenFound(f); return; }
        if (c == '\b') t.Back();
        else if (c == 0x7F) t.Back(true);
        else if (char.IsHighSurrogate(c)) { _findHalf = c; return; }
        else if (char.IsLowSurrogate(c)) t.Type(new string([_findHalf, c]));
        else if (!char.IsControl(c)) t.Type(c.ToString());
        else return;
        FindTyped();
    }

    void SearchPressed(PanelHit hit)
    {
        var v = _find!;
        _findDirty = true;
        if (hit.What == PanelDo.None) return;
        if (v.Ask(hit.What)) return;
        switch (hit.What)
        {
            case PanelDo.Item when hit.Which < v.Items.Count: OpenFound(v.Items[hit.Which]); return;
            case PanelDo.Settings: Gone(); Launch("ms-settings:"); return;
            case PanelDo.Files: Gone(); Launch("explorer.exe"); return;
            case PanelDo.Lock: Gone(); LockWorkStation(); return;
            case PanelDo.Sleep: Gone(); Aside(() => SetSuspendState(false, false, false)); return;
            case PanelDo.Restart: Gone(); Aside(() => Start("shutdown.exe", "/r /t 0")); return;
            // As Windows' own button does it, so that the next start is as quick.
            case PanelDo.Off: Gone(); Aside(() => Start("shutdown.exe", "/s /hybrid /t 0")); return;
        }
    }

    void Gone() => CloseSearch(false);

    void OpenFound(Found f)
    {
        if (f.Kind == "sum") { if (_copies.Put(f.Open, _findHwnd)) { CloseSearch(true); _view.Say("Copied " + f.Open); _dirty = true; } return; }
        if (f.Kind is "app" or "file")
        {
            settings.Used[f.Open] = settings.Used.GetValueOrDefault(f.Open) + 1;
            foreach (var old in settings.Used.OrderByDescending(u => u.Value).Skip(60).Select(u => u.Key).ToArray()) if (old != f.Open) settings.Used.Remove(old);
            settings.Save();
        }
        CloseSearch(false);
        Launch(f.Open);
    }
}
