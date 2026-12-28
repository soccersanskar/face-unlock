using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

sealed partial class Shell
{
    MovingWalls? _moving;
    bool _filming;

    /// <summary>Tells the wallpaper what should move. Twice a second, and cheap when it's the same as before.</summary>
    void FollowWalls()
    {
        WallPlan? plan = null;
        // Only our own switches stop it. Windows' "Animation effects" is off on many PCs where the person still wants a
        // wallpaper they chose for its movement.
        bool Still = settings.Motion == 3 || _view.Boost;
        var why = !settings.WallMoves ? "" : settings.Motion == 3 ? "Animations are off under Look." : _view.Boost ? "Performance mode is on." : MovingWalls.PowerRests(settings.WallOnBattery);
        if (why == "" && settings.WallMoves && Wallpapers.Find(settings.Wall) is >= 0 and var film && Wallpapers.All[film].Video is { } need && !File.Exists(Path.Combine(WallFolder, need.File)))
            why = "Its film isn't on this PC yet. Pick the wallpaper again to download it.";
        if (why != _view.WallResting) (_view.WallResting, _dirty, _winDirty) = (why, true, true);
        if (settings.WallMoves && !_quit)
        {
            if (settings.Wall == "own" && settings.WallFilm != "") plan = new(settings.WallOwn, -1, settings.WallFilm, Still, Speed: settings.MoveSpeed / 100.0, OnBattery: settings.WallOnBattery);
            else if (Wallpapers.Find(settings.Wall) is >= 0 and var video && Wallpapers.All[video].Video is { } loop)
            {
                if (Path.Combine(WallFolder, loop.File) is var file && File.Exists(file)) plan = new(Path.Combine(WallFolder, settings.Wall + " "), -1, file, Still, Speed: settings.MoveSpeed / 100.0, OnBattery: settings.WallOnBattery);
            }
            else if (Wallpapers.Find(settings.Wall) is >= 0 and var which && Wallpapers.All[which].Moves.Length > 0) plan = new(Path.Combine(WallFolder, settings.Wall + " "), which, "", Still, settings.MoveStrength / 100.0, settings.MoveSpeed / 100.0, settings.WallOnBattery);
        }
        if (plan == null && _moving == null) return;
        _moving ??= new MovingWalls(why => Later(() => { if (why != "") Trouble(why); }));
        _moving.Want(plan);
    }

    void EndWalls() { _moving?.Dispose(); _moving = null; }

    /// <summary>A video of their own. A still picture from it is the wallpaper itself, so that something good is there whenever it doesn't play.</summary>
    void AskFilm()
    {
        if (_view.Hanging >= 0 || _filming) return;
        _view.Hanging = int.MaxValue;
        Close();
        var screens = Monitors().Select(MonitorRect).ToArray();
        int w = Math.Clamp(screens.Select(r => r.Right - r.Left).DefaultIfEmpty(1920).Max(), 1280, 3840), h = Math.Clamp(screens.Select(r => r.Bottom - r.Top).DefaultIfEmpty(1080).Max(), 720, 2400);
        string film = "";
        _filming = true;
        Hang(() =>
        {
            try
            {
                if (Wall.AskFilm() is not { } chosen) return null;
                using var picture = Film.Still(chosen, w, h);
                if (picture == null) { Later(() => Trouble("Windows can't play that video")); return null; }
                Directory.CreateDirectory(WallFolder);
                // Another name each time, or Windows wouldn't notice that it's another picture.
                var file = Path.Combine(WallFolder, $"Film {DateTime.UtcNow.Ticks / 10_000_000 % 100_000_000} {w}x{h}.jpg");
                using (var data = picture.Encode(SKEncodedImageFormat.Jpeg, 95)) File.WriteAllBytes(file, data.ToArray());
                foreach (var old in Directory.EnumerateFiles(WallFolder, "Film *.jpg")) if (old != file) try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
                film = chosen;
                return file;
            }
            finally { Later(() => _filming = false); }
        }, "own", () => { (settings.WallFilm, settings.WallMoves) = (film, true); FollowWalls(); });
    }
}

/// <summary>What should move: the picture that has to hang there for it, and one of ours or a video.</summary>
/// <param name="Hangs">What the path of the wallpaper begins with. When someone hangs up another one in Windows, ours stops.</param>
sealed record WallPlan(string Hangs, int Which, string Film, bool Calm, double Bold = 1, double Speed = 1, bool OnBattery = false);

/// <summary>
/// The moving wallpaper: a window on each screen, above Windows' own wallpaper and below the icons. It has a thread of its own, because
/// a window inside the desktop shares its queue of clicks with the desktop, and nothing the notch does may ever hold that up.
/// The still picture always hangs behind it, so when this goes, whatever the reason, the desktop looks as it should.
/// </summary>
sealed unsafe class MovingWalls : IDisposable
{
    const string Name = "FaceUnlockNotchWall";
    const uint Wake = 0x8000 + 7;

    /// <summary>One picture that moves, and the screens of that size which show it.</summary>
    sealed class Scene(WallMotion motion, nint groundDc, nint groundBits, SKBitmap ground, nint stripDc, nint stripBits, nint strip, int w, int h)
    {
        public readonly WallMotion Motion = motion;
        public readonly nint GroundDc = groundDc, StripDc = stripDc, Strip = strip;
        public readonly int W = w, H = h;
        public double Clock = Environment.TickCount64 / 1000 % 5000, Seen;
        public void Dispose()
        {
            Motion.Dispose();
            ground.Dispose();
            DeleteDC(GroundDc); DeleteObject(groundBits);
            DeleteDC(StripDc); DeleteObject(stripBits);
        }
    }

    sealed class Pane
    {
        public nint Hwnd, Dc;
        public Rc Room;
        public Scene? Scene;
        public bool Covered, Fresh = true;
        public int Asked;
    }

    [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint thread, uint msg, nint w, nint l);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string? cls, string? name);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern nint Ask(nint hwnd, uint msg, nint w, nint l, uint flags, uint ms, out nint result);
    delegate bool Each(nint hwnd, nint l);
    [DllImport("user32.dll")] static extern bool EnumWindows(Each each, nint l);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] static extern bool ScreenToClient(nint hwnd, ref Pt p);
    [DllImport("user32.dll")] static extern nint SetParent(nint hwnd, nint parent);
    [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(nint hwnd, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")] static extern bool RedrawWindow(nint hwnd, nint rect, nint region, uint flags);
    [DllImport("user32.dll")] static extern bool ValidateRect(nint hwnd, nint rect);
    [DllImport("user32.dll")] static extern nint GetDC(nint hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint hwnd, nint dc);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int which);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessageW(string name);
    [DllImport("user32.dll")] static extern nint RegisterPowerSettingNotification(nint hwnd, in Guid what, uint flags);
    [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(nint handle);
    [DllImport("wtsapi32.dll")] static extern bool WTSUnRegisterSessionNotification(nint hwnd);
    [DllImport("user32.dll")] static extern uint MsgWaitForMultipleObjectsEx(uint n, nint* handles, uint ms, uint wake, uint flags);
    [DllImport("gdi32.dll")] static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, uint how);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint hwnd, uint what, void* value, int size);
    [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
    [DllImport("kernel32.dll")] static extern nint CreateWaitableTimerExW(nint security, nint name, uint flags, uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(nint timer, in long due, int period, nint done, nint arg, bool resume);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);

    readonly Action<string> _tell;
    readonly Thread _thread;
    readonly ConcurrentQueue<Action> _work = new();
    readonly ManualResetEventSlim _ready = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly List<Pane> _panes = [];
    readonly List<Scene> _scenes = [];
    WndProc? _proc;
    WallPlan? _wanted, _plan;
    Film? _film;
    uint _id, _explorerBack;
    nint _host, _parent, _icons, _screenNote;
    bool _raised, _quit, _locked, _dark, _looking, _lookAgain, _gone;
    int _round, _tries, _hung;
    double _tryAt, _checkAt, _last, _stampAt;

    public MovingWalls(Action<string> tell)
    {
        _tell = tell;
        _thread = new Thread(() => { try { Run(); } catch (Exception e) when (e is ExternalException or IOException or InvalidOperationException or OutOfMemoryException) { } finally { _ready.Set(); } }) { IsBackground = true, Name = "Wallpaper" };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait(2000);
    }

    double Now => _clock.Elapsed.TotalSeconds;
    void Later(Action a) { _work.Enqueue(a); PostThreadMessageW(_id, Wake, 0, 0); }

    public void Want(WallPlan? plan)
    {
        if (plan == _wanted) return;
        _wanted = plan;
        Later(() => { _plan = plan; Begin(); });
    }

    public void Dispose()
    {
        Later(() => _quit = true);
        _thread.Join(700);
    }

    // ---- its own small loop ----

    void Run()
    {
        _id = GetCurrentThreadId();
        PeekMessageW(out _, 0, 0, 0, 0); // makes the queue, before anyone posts to it
        _proc = Said;
        var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Style = 0x20, Proc = _proc, Instance = GetModuleHandleW(null), Name = Name };
        RegisterClassExW(ref c);
        // Nobody sees this one. It hears about the lock, the screens and Explorer.
        _host = CreateWindowExW(0x80 | 0x8000000, Name, "FaceNotch wallpaper", 0x80000000, 0, 0, 0, 0, 0, 0, c.Instance, 0);
        _explorerBack = RegisterWindowMessageW("TaskbarCreated");
        WTSRegisterSessionNotification(_host, 0);
        _screenNote = RegisterPowerSettingNotification(_host, new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"), 0); // is the screen on
        // Exact to a millisecond, without making the clock of the whole PC faster.
        nint timer = CreateWaitableTimerExW(0, 0, 2, 0x1F0003);
        if (timer == 0) timer = CreateWaitableTimerExW(0, 0, 0, 0x1F0003);
        _ready.Set();
        while (true)
        {
            while (PeekMessageW(out var m, 0, 0, 0, 1)) { TranslateMessage(ref m); DispatchMessageW(ref m); }
            while (_work.TryDequeue(out var a)) a();
            double now = Now;
            if (now >= _checkAt || _quit) { _checkAt = now + 0.5; Check(now); }
            double next = Frames(now);
            if (_quit && (next <= 0 || now > _byeAt)) break;
            if (next > 0)
            {
                long due = -(long)(Math.Max(0.001, next - (Now - now)) * 10_000_000);
                SetWaitableTimer(timer, due, 0, 0, 0, false);
                MsgWaitForMultipleObjectsEx(1, &timer, 100, 0x1CFF, 4);
            }
            else MsgWaitForMultipleObjectsEx(0, null, _plan == null && _panes.Count == 0 ? 0xFFFFFFFF : (uint)Math.Max(1, (_checkAt - Now) * 1000), 0x1CFF, 4);
        }
        Clear();
        WTSUnRegisterSessionNotification(_host);
        if (_screenNote != 0) UnregisterPowerSettingNotification(_screenNote);
        DestroyWindow(_host);
        CloseHandle(timer);
    }
    double _byeAt = double.MaxValue;

    nint Said(nint hwnd, uint msg, nint w, nint l)
    {
        switch (msg)
        {
            case 0x84: return -1;     // clicks go to the desktop
            case 0x21: return 3;
            case 0x14: return 1;
            case 0x0F:
                ValidateRect(hwnd, 0);
                if (_panes.Find(p => p.Hwnd == hwnd) is { } pane) pane.Fresh = true;
                return 0;
            case 0x02: if (hwnd != _host) _gone = true; break; // the desktop went, and this with it
            case 0x2B1 when hwnd == _host: if (w == 7) _locked = true; else if (w == 8) _locked = false; _checkAt = 0; return 0;
            case 0x218 when hwnd == _host: if (w == 0x8013 && l != 0) _dark = *(int*)(l + 20) == 0; _checkAt = 0; return 1;
            case 0x7E when hwnd == _host: _tries = 0; _again = Now + 0.8; return 0; // other screens. They need a moment.
        }
        if (msg == _explorerBack && msg != 0 && hwnd == _host) { (_gone, _tries, _tryAt) = (true, 0, Now + 1.5); return 0; }
        return DefWindowProcW(hwnd, msg, w, l);
    }
    double _again = double.MaxValue;

    // ---- where it belongs ----

    bool Place() => Under(out _parent, out _icons, out _raised);

    /// <summary>
    /// Between the wallpaper and the icons. Since Windows 11 24H2 the icons are a see-through window right inside the desktop's own
    /// ("raised"), and this goes below them there. Before, Windows makes a second window behind the icons when asked, the same as it does itself
    /// to fade from one wallpaper to the next, and this goes into that one. If neither is there, nothing moves, and that is all.
    /// </summary>
    internal static bool Under(out nint parent, out nint icons, out bool raised)
    {
        (parent, icons, raised) = (0, 0, false);
        nint desktop = FindWindowW("Progman", null);
        if (desktop == 0) return false;
        Ask(desktop, 0x052C, 0xD, 1, 2, 1000, out _);
        if ((GetWindowLongW(desktop, -20) & 0x00200000) != 0)
        {
            icons = FindWindowExW(desktop, 0, "SHELLDLL_DefView", null);
            if (icons == 0) return false;
            (parent, raised) = (desktop, true);
            return true;
        }
        nint found = 0;
        EnumWindows((w, _) =>
        {
            if (FindWindowExW(w, 0, "SHELLDLL_DefView", null) == 0) return true;
            found = FindWindowExW(0, w, "WorkerW", null);
            return false;
        }, 0);
        if (found == 0 || !IsWindowVisible(found)) return false;
        parent = found;
        return true;
    }

    /// <summary>Starts over with what is wanted now. What moved before fades out first.</summary>
    void Begin()
    {
        _round++;
        _tries = 0;
        _tryAt = 0;
        _checkAt = 0;
        _stamp = 0;
        _fresh = true;
    }
    bool _fresh;

    /// <summary>Anything that is against it altogether: then the still picture is there, and everything else is given back.</summary>
    bool MustRest()
    {
        if (_plan is not { Calm: false } || _quit) return true;
        if (PowerRests(_plan.OnBattery) != "") return true;
        return GetSystemMetrics(0x1000) != 0; // on another PC's screen
    }

    /// <summary>Why the battery keeps it still, or nothing.</summary>
    public static string PowerRests(bool onBattery) =>
        !GetSystemPowerStatus(out var power) ? "" : power.Saver == 1 ? "Windows' battery saver is on." : power.Ac == 0 && !onBattery ? "The laptop runs on its battery. Plug it in, or switch on \"Keep moving on battery\" below." : "";

    void Check(double now)
    {
        bool rests = MustRest();
        if (_quit && _byeAt == double.MaxValue) _byeAt = now + 0.45;
        if (now >= _again) { _again = double.MaxValue; _fresh = true; }
        if (_gone || _panes.Count > 0 && !IsWindow(_parent)) { Clear(); _gone = false; if (_tryAt < now) _tryAt = now + 1; }
        _leaving = rests || _fresh;
        if (_leaving)
        {
            _film?.Pause(true);
            // Faded out, or never to be seen anyway.
            if (_panes.Count > 0 && (_film != null || _locked || _dark || _panes.All(p => p.Covered || p.Scene == null) || _scenes.All(s => s.Seen <= 0 || _panes.All(p => p.Scene != s || p.Covered)))) Clear();
            if (_panes.Count == 0) { _fresh = false; if (rests) return; _leaving = false; }
            else return;
        }
        if (_locked || _dark) { _film?.Pause(true); return; }
        if (_panes.Count == 0) { if (now >= _tryAt && !_looking) Look(); return; }
        if (now >= _stampAt) { _stampAt = now + 1; if (Stamp() is var s && s != _stamp) { _stamp = s; if (!_looking) Look(); else _lookAgain = true; } }
        if (_raised && ++_hung % 8 == 0) Below();
        // A game that has the screen to itself, or a presentation. A window that merely fills the screen is seen like any other:
        // Windows can go on saying "busy" after it closed, as it can after our settings, and then nothing would move again.
        bool game = SHQueryUserNotificationState(out int state) == 0 && state is 3 or 4;
        See(game);
        _film?.Pause(_panes.All(p => p.Covered));
    }
    bool _leaving;
    long _stamp;

    /// <summary>Windows writes this down again whenever the wallpaper changes, on whichever screen.</summary>
    static long Stamp()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
            var h = new HashCode();
            if (key?.GetValue("TranscodedImageCache") is byte[] all) h.AddBytes(all);
            h.Add(key?.GetValue("WallPaper") as string);
            return (uint)h.ToHashCode() | 1L << 40;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return 1; }
    }

    /// <summary>Asks Windows on which screens our picture hangs, away from this thread, and goes on there.</summary>
    void Look()
    {
        if (_plan is not { } plan) return;
        (_looking, _lookAgain) = (true, false);
        int round = _round;
        var t = new Thread(() =>
        {
            List<(Rc At, string Picture)>? found = null;
            try { found = Wall.Where(plan.Hangs); } catch (Exception e) when (e is COMException or IOException or InvalidCastException) { }
            Later(() =>
            {
                _looking = false;
                if (round != _round || _lookAgain || _quit) { _tryAt = 0; _stamp = 0; return; }
                Hang(plan, found ?? []);
            });
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    void Hang(WallPlan plan, List<(Rc At, string Picture)> where)
    {
        // Screens on which something else hangs by now.
        for (int i = _panes.Count - 1; i >= 0; i--) if (!where.Any(w => Same(w.At, _panes[i].Room))) { Drop(_panes[i]); _panes.RemoveAt(i); }
        if (_film != null && _panes.Count == 0) { _film.Dispose(); _film = null; }
        if (where.Count == 0) { _tryAt = Now + 3; return; }
        var missing = where.Where(w => !_panes.Any(p => Same(w.At, p.Room))).ToList();
        if (missing.Count == 0) return;
        if (_panes.Count == 0 && !Place())
        {
            // Explorer may only just be starting. After a few times it's left alone.
            _tryAt = Now + (++_tries < 6 ? 3 * _tries : 3600);
            return;
        }
        foreach (var (at, picture) in missing)
        {
            var pane = new Pane { Room = at, Asked = _round };
            _panes.Add(pane);
            if (plan.Film != "") continue;
            int w = at.Right - at.Left, h = at.Bottom - at.Top, round = _round;
            if (_scenes.Find(s => s.W == w && s.H == h) is { } same) { pane.Scene = same; Show(pane); continue; }
            Task.Run(() =>
            {
                Scene? made = null;
                try { made = Make(plan.Which, picture, w, h); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { }
                Later(() =>
                {
                    if (made == null) return;
                    if (round != _round || !_panes.Contains(pane) || _quit) { made.Dispose(); return; }
                    if (_scenes.Find(s => s.W == w && s.H == h) is { } twin) { made.Dispose(); made = twin; } else _scenes.Add(made);
                    pane.Scene = made;
                    Show(pane);
                });
            });
        }
        if (plan.Film != "")
        {
            _film?.Dispose();
            foreach (var p in _panes.ToArray()) if (p.Hwnd == 0) Show(p);
            _film = new Film(plan.Film, [.. _panes.Where(p => p.Hwnd != 0).Select(p => (p.Hwnd, p.Room.Right - p.Room.Left, p.Room.Bottom - p.Room.Top))],
                hwnd => Later(() => { if (_raised && IsWindow(hwnd)) SetLayeredWindowAttributes(hwnd, 0, 255, 2); else ShowWindow(hwnd, 8); }),
                why => Later(() => { Clear(); _tryAt = Now + 3600; _tell(why); }));
        }
        See(false);
    }
    static bool Same(Rc a, Rc b) => a.Left == b.Left && a.Top == b.Top && a.Right == b.Right && a.Bottom == b.Bottom;

    Scene? Make(int which, string picture, int w, int h)
    {
        if (w < 64 || h < 64) return null;
        using var still = Wallpapers.Read(picture, w, h);
        if (still == null) return null;
        var (groundDc, groundBits, ground) = Canvas(w, h);
        var (stripDc, stripBits, strip) = Canvas(w, StripHigh);
        if (ground == 0 || strip == 0) return null;
        var info = new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque);
        var under = new SKBitmap();
        under.InstallPixels(info, ground, w * 4);
        using var map = Wallpapers.Map(which);
        return new Scene(new WallMotion(Wallpapers.Pixels(still), Wallpapers.All[which].Moves, map, _plan?.Bold ?? 1, under) { Amount = 0 }, groundDc, groundBits, under, stripDc, stripBits, strip, w, h);
    }
    const int StripHigh = 96;

    static (nint Dc, nint Bitmap, nint Bits) Canvas(int w, int h)
    {
        nint dc = CreateCompatibleDC(0);
        var info = new BitmapInfo { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
        nint made = CreateDIBSection(dc, ref info, 0, out nint bits, 0, 0);
        if (made == 0) { DeleteDC(dc); return default; }
        SelectObject(dc, made);
        return (dc, made, bits);
    }

    /// <summary>Its window. It shows the same picture as what is behind it at first, so nobody sees it come.</summary>
    void Show(Pane p)
    {
        bool film = p.Scene == null;
        var at = new Pt { X = p.Room.Left, Y = p.Room.Top };
        ScreenToClient(_parent, ref at);
        int w = p.Room.Right - p.Room.Left, h = p.Room.Bottom - p.Room.Top, ex = 0x8000000 | 0x4 | (_raised ? 0x80000 : 0);
        p.Hwnd = CreateWindowExW(ex, Name, "", 0x40000000 | 0x04000000 | 0x08000000, at.X, at.Y, w, h, _parent, 0, GetModuleHandleW(null), 0);
        if (p.Hwnd == 0) { _panes.Remove(p); _tryAt = Now + 30; return; }
        // In the raised desktop only a layered window is shown at all.
        if (_raised) { SetLayeredWindowAttributes(p.Hwnd, 0, (byte)(film ? 0 : 255), 2); SetWindowPos(p.Hwnd, _icons, 0, 0, 0, 0, 0x1 | 0x2 | 0x10); }
        if (film && !_raised) return; // it's shown together with its first frame
        ShowWindow(p.Hwnd, 8);
        if (film) return;
        p.Dc = GetDC(p.Hwnd);
        BitBlt(p.Dc, 0, 0, w, h, p.Scene!.GroundDc, 0, 0, 0xCC0020);
        GdiFlush();
        p.Fresh = false;
        p.Scene.Motion.Refresh();
    }

    /// <summary>Explorer puts its windows in another order now and then.</summary>
    void Below()
    {
        nint icons = FindWindowExW(_parent, 0, "SHELLDLL_DefView", null);
        if (icons != 0) _icons = icons;
        foreach (var p in _panes)
        {
            if (p.Hwnd == 0) continue;
            // Going up from it, there have to be the icons before anything else that isn't ours.
            nint above = p.Hwnd;
            do above = Above(above, 3); while (above != 0 && _panes.Any(o => o.Hwnd == above));
            if (above != _icons) SetWindowPos(p.Hwnd, _icons, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
        }
    }
    [DllImport("user32.dll", EntryPoint = "GetWindow")] static extern nint Above(nint hwnd, uint which);

    void Drop(Pane p)
    {
        if (p.Dc != 0) ReleaseDC(p.Hwnd, p.Dc);
        if (p.Hwnd != 0) DestroyWindow(p.Hwnd);
        (p.Hwnd, p.Dc) = (0, 0);
        if (p.Scene is { } s && !_panes.Any(o => o != p && o.Scene == s)) { _scenes.Remove(s); s.Dispose(); }
        p.Scene = null;
    }

    void Clear()
    {
        _film?.Dispose();
        _film = null;
        bool any = _panes.Count > 0;
        while (_panes.Count > 0) { var p = _panes[^1]; _panes.RemoveAt(_panes.Count - 1); Drop(p); }
        // What is behind it draws itself again.
        if (any && IsWindow(_parent)) RedrawWindow(_parent, 0, 0, 0x1 | 0x4 | 0x80);
        _gone = false;
        _round++;
    }

    // ---- when it stands still ----

    /// <summary>Which screens can't be seen at all right now. The windows that lie on top are looked through at a hundred and some places.</summary>
    void See(bool game)
    {
        var solid = new List<Rc>();
        if (!game) EnumWindows((w, _) => { if (Solid(w) is { } r) solid.Add(r); return true; }, 0);
        foreach (var p in _panes)
        {
            bool was = p.Covered;
            int open = 0;
            if (!game)
            {
                var info = new Native.Monitor { Size = sizeof(Native.Monitor) };
                var room = GetMonitorInfoW(MonitorFromPoint(new Pt { X = (p.Room.Left + p.Room.Right) / 2, Y = (p.Room.Top + p.Room.Bottom) / 2 }, 2), ref info) ? info.Work : p.Room;
                for (int j = 0; j < 9; j++) for (int i = 0; i < 16; i++)
                {
                    int x = room.Left + (room.Right - room.Left) * (2 * i + 1) / 32, y = room.Top + (room.Bottom - room.Top) * (2 * j + 1) / 18;
                    bool hidden = false;
                    foreach (var r in solid) if (x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom) { hidden = true; break; }
                    if (!hidden) open++;
                }
            }
            // Two or three gaps between windows aren't worth it.
            p.Covered = open <= 3;
            if (was && !p.Covered) p.Scene?.Motion.Refresh();
        }
    }

    static Rc? Solid(nint w)
    {
        if (!IsWindowVisible(w) || IsIconic(w)) return null;
        int ex = GetWindowLongW(w, -20);
        if ((ex & 0x20) != 0) return null;
        if ((ex & 0x80000) != 0 && !(GetLayeredWindowAttributes(w, out _, out byte alpha, out uint how) && ((how & 2) == 0 || alpha == 255) && (how & 1) == 0)) return null;
        int cloaked = 0;
        if (DwmGetWindowAttribute(w, 14, &cloaked, 4) == 0 && cloaked != 0) return null;
        if (ClassOf(w) is "Progman" or "WorkerW") return null;
        Rc r;
        if (DwmGetWindowAttribute(w, 9, &r, sizeof(Rc)) != 0 && !GetWindowRect(w, out r)) return null;
        return r.Right - r.Left > 100 && r.Bottom - r.Top > 60 ? r : null;
    }

    // ---- frames ----

    /// <summary>Paints what is due, and says in how many seconds something is again. 0 if nothing moves.</summary>
    double Frames(double now)
    {
        double passed = Math.Clamp(now - _last, 0, 0.2);
        _last = now;
        if (_scenes.Count == 0 || (_locked || _dark) && !_quit) return 0;
        double wait = 0;
        foreach (var s in _scenes)
        {
            bool seen = false;
            foreach (var p in _panes) seen |= p.Scene == s && !p.Covered;
            if (!seen) continue;
            // Everything appears within a second and a half, and goes in a third of one.
            double was = s.Seen;
            s.Seen = Math.Clamp(s.Seen + (_leaving ? -passed / 0.35 : passed / 1.5), 0, 1);
            s.Clock += passed * (_plan?.Speed ?? 1);
            double much = s.Seen * s.Seen * (3 - 2 * s.Seen);
            if (_leaving && s.Seen <= 0 && was <= 0) { _checkAt = 0; continue; }
            s.Motion.Amount = much;
            bool changed = s.Motion.Step(s.Clock);
            foreach (var p in _panes)
            {
                if (p.Scene != s || p.Covered || p.Dc == 0) continue;
                if (p.Fresh) { p.Fresh = false; Paint(s, p, new SKRectI(0, 0, s.W, s.H)); }
                else if (changed) foreach (var r in s.Motion.Changed) Paint(s, p, r);
            }
            // While it fades it's worth every frame.
            int beat = s.Seen is > 0 and < 1 ? 1 : s.Motion.Beat;
            double step = beat / (double)WallMotion.Rate, next = step - s.Clock % step + 0.001;
            wait = wait == 0 ? next : Math.Min(wait, next);
        }
        GdiFlush();
        return wait;
    }

    static void Paint(Scene s, Pane p, SKRectI part)
    {
        // In low strips, so that the one it's put together on stays in the processor's own memory.
        for (int y = part.Top; y < part.Bottom; y += StripHigh)
        {
            var r = new SKRectI(part.Left, y, part.Right, Math.Min(part.Bottom, y + StripHigh));
            if (s.Motion.Bare(r)) { BitBlt(p.Dc, r.Left, r.Top, r.Width, r.Height, s.GroundDc, r.Left, r.Top, 0xCC0020); continue; }
            GdiFlush();
            s.Motion.Paint(s.Strip, s.W * 4, r);
            BitBlt(p.Dc, r.Left, r.Top, r.Width, r.Height, s.StripDc, 0, 0, 0xCC0020);
        }
    }
}
