using System.Collections.Concurrent;
using System.ComponentModel;
using System.Net.Http;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// Asks for what this edition needs, on one page and once. The edition with face unlock shows it between its welcome and the
/// face setup, so there it runs without the notch (--permissions). The notch's own setup asks on screens of its own instead.
/// </summary>
sealed partial class Shell
{
    /// <summary>From the app's window, for the notch that's already running.</summary>
    public const uint PermitMessage = 0x8010;
    /// <summary>The app waits for a window with this name to come and go.</summary>
    public const string PermitClass = "FaceNotchPermissions";
    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);
    [DllImport("user32.dll")] static extern bool IsWindow(nint hwnd);

    /// <summary>What happens behind the buttons, the same for the window and for the settings.</summary>
    /// <param name="later">Runs something on the window's own thread.</param>
    /// <param name="given">Something was allowed on the page just now. With what Google gave, if it was that.</param>
    sealed class Asker(Settings settings, Google? google, Action<Action> later, Action<string, string> given, Action changed)
    {
        readonly HashSet<string> _just = [];
        string _asking = "";
        int _turn;
        bool _reading;
        CancellationTokenSource? _signing;

        /// <summary>What Windows allows isn't in use before someone said so here.</summary>
        Grant Really(string key, Grant windows) => windows != Grant.Given || _just.Contains(key) ? windows : key switch
        {
            Permissions.Notifications => settings.Alerts ? Grant.Given : Grant.NotYet,
            Permissions.Location => settings.Here ? Grant.Given : Grant.NotYet,
            _ => windows
        };

        void Set(string key, Grant state, string said = "")
        {
            var now = Permissions.Rows;
            if (now.FirstOrDefault(r => r.Key == key) is not { } row || row.State == state && row.Said == said) return;
            Permissions.Rows = [.. now.Select(r => r.Key == key ? r with { State = state, Said = said } : r)];
            changed();
        }

        /// <summary>Looks how everything stands. Someone may be back from Windows' settings.</summary>
        public void Read(Action? then = null)
        {
            if (_reading && then == null) return;
            _reading = true;
            Task.Run(() =>
            {
                var all = Permissions.Rows.Where(r => r.Key != Permissions.Calendar).Select(r => (r.Key, State: Access.Read(r.Key))).ToList();
                later(() =>
                {
                    _reading = false;
                    foreach (var (key, state) in all)
                    {
                        if (key == _asking) continue;
                        var was = Permissions.Of(key)?.State;
                        // It was asked and said no, although its switches look as if nobody had.
                        if (was == Grant.Refused && state == Grant.NotYet && _said.Contains(key)) continue;
                        // An older Windows only says it when it's asked, and then without a question.
                        if (was == Grant.Refused && state == Grant.NotYet && _opened.Contains(key) && !Access.Tells(key) && _asking == "") { _opened.Remove(key); AskFor(key); continue; }
                        // They went to Windows' settings from here and switched it on, so that is the yes.
                        if (was == Grant.Refused && state == Grant.Given && _opened.Remove(key)) Yes(key, ""); else Set(key, Really(key, state));
                    }
                    if (_asking != Permissions.Calendar && Permissions.Of(Permissions.Calendar) is { } row && (settings.Agenda != "" || row.State != Grant.Refused)) Set(Permissions.Calendar, settings.Agenda != "" ? Grant.Given : Grant.NotYet);
                    then?.Invoke();
                });
            });
        }
        /// <summary>Whose page in Windows' settings was opened from here, and what Windows refused although it looks open.</summary>
        readonly HashSet<string> _opened = [], _said = [];

        void Yes(string key, string token)
        {
            _just.Add(key);
            Set(key, Grant.Given);
            given(key, token);
        }

        public void Press(int i)
        {
            if (i < 0 || i >= Permissions.Rows.Count) return;
            var row = Permissions.Rows[i];
            if (row.State == Grant.Asking) { if (row.Optional) _signing?.Cancel(); return; }
            if (row.State == Grant.Given || _asking != "") return;
            if (row.State == Grant.Refused && !row.Optional) { _said.Remove(row.Key); _opened.Add(row.Key); Start(Access.PageOf(row.Key)); return; }
            if (row.Optional) { _asking = row.Key; SignIn(++_turn); } else AskFor(row.Key);
        }

        void AskFor(string key)
        {
            _asking = key;
            int mine = ++_turn;
            Set(key, Grant.Asking);
            // On this thread, because Windows may show its question.
            var asked = Access.Ask(key);
            // Nobody has to wait for a question that never comes.
            Task.WhenAny(asked, Task.Delay(TimeSpan.FromMinutes(3))).ContinueWith(_ => later(() =>
            {
                if (mine != _turn) return;
                _asking = "";
                var state = asked.IsCompletedSuccessfully ? asked.Result : Grant.NotYet;
                if (state == Grant.Given) { Yes(key, ""); return; }
                if (state == Grant.Refused) _said.Add(key);
                Set(key, state);
            }));
        }

        void SignIn(int mine)
        {
            if (google == null) { _asking = ""; return; }
            Set(Permissions.Calendar, Grant.Asking, "Finish in your browser");
            var stop = _signing = new(TimeSpan.FromMinutes(10));
            Task.Run(async () =>
            {
                string? token = null, wrong = null;
                try { token = await google.SignIn(page => later(() => Start(page)), stop.Token); }
                catch (OperationCanceledException) { }
                catch (Exception e) { wrong = e is HttpRequestException { StatusCode: null } ? "Can't get online right now" : "Google didn't let it in"; }
                later(() =>
                {
                    if (mine != _turn) return;
                    _asking = "";
                    if (token != null) Yes(Permissions.Calendar, token); else if (wrong != null) Set(Permissions.Calendar, Grant.Refused, wrong); else Set(Permissions.Calendar, Grant.NotYet);
                });
            });
        }

        /// <summary>The page is closed. What the browser still says is of no use then.</summary>
        public void End()
        {
            _turn++;
            _signing?.Cancel();
            if (_asking != "") { var key = _asking; _asking = ""; Set(key, Grant.NotYet); }
        }
    }

    /// <summary>
    /// The page in a window of its own, in the middle of the screen. It draws itself while something on it moves, and otherwise only
    /// looks now and then whether someone is back from Windows' settings. Not above all others, because Windows' questions have to be.
    /// </summary>
    sealed class PermitWindow
    {
        static WndProc? _proc; // kept, or it would be cleaned up while Windows still calls it
        static PermitWindow? _open;
        [DllImport("user32.dll")] static extern nint SetTimer(nint hwnd, nint id, uint ms, nint zero);
        [DllImport("user32.dll")] static extern bool KillTimer(nint hwnd, nint id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint LoadIconW(nint instance, nint id);
        const uint Work = 0x8000;

        readonly NotchView _view;
        readonly Asker _asker;
        readonly Action _done;
        readonly ConcurrentQueue<Action> _work = new();
        readonly nint _dc = CreateCompatibleDC(0);
        nint _hwnd, _bitmap;
        SKSurface? _surface;
        int _wide, _high, _x, _y;
        double _scale = 1;
        long _last, _shownAt;
        bool _runs, _keys;

        public static nint Handle => _open?._hwnd ?? 0;
        public nint Hwnd => _hwnd;

        public PermitWindow(Settings settings, bool calm, Google? google, Action<string, string> given, Action done)
        {
            _done = done;
            _view = new NotchView { Settings = settings, Calm = calm };
            _asker = new(settings, google, Later, given, Wake);
            var c = Class();
            var from = GetForegroundWindow();
            GetCursorPos(out var p);
            nint monitor = MonitorFromPoint(p, 1);
            _scale = GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
            var work = WorkArea(monitor);
            // Also on a small screen all of it has to be seen, as it never scrolls.
            float high = _view.PermitHigh;
            _scale = Math.Min(_scale, Math.Min((work.Right - work.Left) / (NotchView.PermitWide + 24.0), (work.Bottom - work.Top) / (high + 24.0)));
            _wide = (int)Math.Ceiling((NotchView.PermitWide + 2 * NotchView.PermitSide) * _scale);
            _high = (int)Math.Ceiling((high + NotchView.PermitAbove + NotchView.PermitBelow) * _scale);
            _x = (int)Math.Round((work.Left + work.Right) / 2.0 - _wide / 2.0);
            _y = (int)Math.Round((work.Top + work.Bottom) / 2.0 - (NotchView.PermitAbove + high / 2) * _scale);
            _open = this;
            _hwnd = CreateWindowExW(0x80000 | 0x40000, PermitClass, "FaceNotch: what it may use", 0x80000000, _x, _y, _wide, _high, 0, 0, c.Instance, 0);
            if (_hwnd == 0) { _open = null; throw new Win32Exception(); }
            var info = new BitmapInfo { Size = 40, Width = _wide, Height = -_high, Planes = 1, Bits = 32 };
            _bitmap = CreateDIBSection(_dc, ref info, 0, out nint bits, 0, 0);
            if (_bitmap == 0) { _open = null; DestroyWindow(_hwnd); throw new Win32Exception(); }
            SelectObject(_dc, _bitmap);
            _surface = SKSurface.Create(new SKImageInfo(_wide, _high, SKColorType.Bgra8888, SKAlphaType.Premul), bits, _wide * 4);
            // How everything stands is known before it's seen, so nothing changes while it comes in.
            _asker.Read(() =>
            {
                if (_open != this) return;
                _shownAt = Environment.TickCount64;
                Paint(0.001);
                ShowWindow(_hwnd, 5);
                SetForegroundWindow(_hwnd);
                SetFocus(_hwnd);
                SetTimer(_hwnd, 2, 700, 0);
                Wake();
            });
        }

        static WindowClass Class()
        {
            nint own = GetModuleHandleW(null);
            var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _proc ??= Said, Instance = own, Cursor = LoadCursorW(0, 32512), Icon = LoadIconW(own, 32512), Name = PermitClass };
            RegisterClassExW(ref c); // fails the second time, because it's still there
            return c;
        }

        /// <summary>Lets the app know that there's nothing to ask: a window that nobody sees, for a moment.</summary>
        public static void Nothing()
        {
            nint made = CreateWindowExW(0, PermitClass, "", 0x80000000, 0, 0, 1, 1, 0, 0, Class().Instance, 0);
            Thread.Sleep(700);
            DestroyWindow(made);
        }

        void Later(Action a) { _work.Enqueue(a); PostMessageW(_hwnd, Work, 0, 0); }

        void Wake()
        {
            if (_runs || _shownAt == 0) return;
            _runs = true;
            _last = Environment.TickCount64;
            SetTimer(_hwnd, 1, 15, 0);
        }

        void Paint(double dt)
        {
            bool goes = _view.StepPermit(dt);
            var g = _surface!.Canvas;
            g.ResetMatrix();
            g.Clear(SKColors.Black.WithAlpha(0));
            g.Translate((float)(NotchView.PermitSide * _scale), (float)(NotchView.PermitAbove * _scale));
            g.Scale((float)_scale);
            _view.DrawPermit(g, (float)_scale);
            g.Flush();
            var at = new Pt { X = _x, Y = _y };
            var size = new Sz { W = _wide, H = _high };
            var from = new Pt();
            var blend = new Blend { Alpha = 255, Format = 1 };
            UpdateLayeredWindow(_hwnd, 0, ref at, ref size, _dc, ref from, 0, ref blend, 2);
            if (_view.PermitGone) { Destroy(); return; }
            if (_runs && !goes && !_view.PermitMoves && !_view.PermitLeaves) { _runs = false; KillTimer(_hwnd, 1); }
        }

        void Destroy()
        {
            _asker.End();
            _open = null;
            nint gone = _hwnd;
            _done(); // what was chosen is saved before the app sees the window go
            _hwnd = 0;
            AllowSetForegroundWindow(-1); // the app's own window comes back to the front
            DestroyWindow(gone);
            _surface?.Dispose();
            _view.EndPermit();
            DeleteDC(_dc);
            DeleteObject(_bitmap);
        }

        public void Leave() { _view.PermitLeaves = true; Wake(); }

        void Act(Hot hot)
        {
            if (hot.What != Do.Permit) return;
            if (hot.Which is NotchView.PermitSkip or NotchView.PermitDone) Leave(); else _asker.Press(hot.Which);
            Wake();
        }

        (double X, double Y) InView(nint l) => ((short)l / _scale - NotchView.PermitSide, (short)(l >> 16) / _scale - NotchView.PermitAbove);

        static nint Said(nint hwnd, uint msg, nint w, nint l) => _open is { } o && o._hwnd == hwnd ? o.Handled(msg, w, l) : DefWindowProcW(hwnd, msg, w, l);

        nint Handled(uint msg, nint w, nint l)
        {
            switch (msg)
            {
                case Work: while (_work.TryDequeue(out var a)) a(); return 0;
                case 0x113 when w == 1:
                    long now = Environment.TickCount64;
                    double dt = Math.Clamp((now - _last) / 1000.0, 0.001, 0.05);
                    _last = now;
                    Paint(dt);
                    return 0;
                case 0x113: _asker.Read(); return 0;
                case 0x200:
                    if (_view.Pointer == null) { var t = new Native.Track { Size = Marshal.SizeOf<Native.Track>(), Flags = 2, Hwnd = _hwnd }; TrackMouseEvent(ref t); }
                    _view.Pointer = InView(l);
                    if (_keys) { _keys = false; _view.PermitFocus = default; }
                    Wake();
                    return 0;
                case 0x2A3: _view.Pointer = null; Wake(); return 0;
                case 0x20:
                    if ((short)l != 1) break;
                    SetCursor(LoadCursorW(0, _view.Pointer is { } at && _view.PermitHit(at.X, at.Y).What != Do.None ? 32649 : 32512));
                    return 1;
                case 0x201 or 0x203:
                    var (x, y) = InView(l);
                    var hot = _view.PermitHit(x, y);
                    if (hot.What == Do.None)
                    {
                        // Anywhere else it can be moved.
                        if (x is > 0 and < NotchView.PermitWide && y > 0 && y < _view.PermitHigh) { ReleaseCapture(); DefWindowProcW(_hwnd, 0xA1, 2, 0); GetWindowRect(_hwnd, out var r); (_x, _y) = (r.Left, r.Top); }
                        return 0;
                    }
                    _view.Pressed = hot;
                    SetCapture(_hwnd);
                    Wake();
                    return 0;
                case 0x202:
                    var down = _view.Pressed;
                    _view.Pressed = default;
                    ReleaseCapture();
                    var (ux, uy) = InView(l);
                    if (down.What != Do.None && _view.PermitHit(ux, uy) == down) Act(down);
                    Wake();
                    return 0;
                case 0x215: _view.Pressed = default; Wake(); return 0;
                case 0x100: Key((int)w); return 0;
                case 0x06 when (w & 0xFFFF) != 0: _asker.Read(); return 0;
                case 0x10: Leave(); return 0;
                case 0x16 when w != 0: _done(); return 0;
                case 0x03: (_x, _y) = ((short)l, (short)(l >> 16)); return 0;
            }
            return DefWindowProcW(_hwnd, msg, w, l);
        }

        void Key(int key)
        {
            var stops = _view.PermitStops.ToList();
            int at = stops.IndexOf(_view.PermitFocus);
            switch (key)
            {
                case 0x1B: Leave(); return;
                case 0x09 or 0x28 or 0x26:
                    int by = key == 0x26 || key == 0x09 && (GetKeyState(0x10) & 0x8000) != 0 ? -1 : 1;
                    _view.PermitFocus = stops[at < 0 ? by > 0 ? 0 : stops.Count - 1 : (at + by + stops.Count) % stops.Count];
                    _keys = true;
                    break;
                case 0x0D or 0x20: Act(at >= 0 ? stops[at] : new(Do.Permit, NotchView.PermitDone)); break;
                default: return;
            }
            Wake();
        }
    }

    // ---- without the notch, during the setup of face unlock ----

    /// <summary>Shows only the page, and ends with it. A notch that's running shows it itself, because it also has the settings.</summary>
    public static int AskOnly(Settings settings)
    {
        if (settings.PermissionsSeen) { PermitWindow.Nothing(); return 0; }
        if (FindWindowW(ClassName, null) is var running && running != 0) { AllowSetForegroundWindow(-1); PostMessageW(running, PermitMessage, 0, 0); return 0; }
        OleInitialize(0);
        var google = Google.Ours;
        Permissions.Rows = Permissions.For(Edition.Face, google != null);
        bool calm = SystemParametersInfoW(0x1042, 0, out int animate, 0) && animate == 0, over = false;
        Task finding = Task.CompletedTask;
        void Save() { lock (settings) settings.Save(); }
        _ = new PermitWindow(settings, calm, google, (key, token) =>
        {
            if (key == Permissions.Notifications) settings.Alerts = true;
            else if (key == Permissions.Calendar) settings.Agenda = Secret.Close(ByGoogle + token);
            else if (key == Permissions.Location) finding = Task.Run(async () => { if (await Access.Where() is { } at) { lock (settings) Place(settings, at); Save(); } });
            Save();
        }, () => { Asked(settings); Save(); over = true; });
        while (!over)
        {
            while (PeekMessageW(out var m, 0, 0, 0, 1)) { TranslateMessage(ref m); DispatchMessageW(ref m); }
            if (!over) Wait(500);
        }
        finding.Wait(TimeSpan.FromSeconds(25)); // the weather then knows where it's for
        return 0;
    }

    static void Place(Settings s, (double Lat, double Lon, string Name) at) => (s.Here, s.Lat, s.Lon, s.HereName, s.Town, s.TownName) = (true, at.Lat, at.Lon, at.Name, "", "");

    /// <summary>The page was there, so nothing asks for the same again. Whatever was skipped is in the settings.</summary>
    static void Asked(Settings s)
    {
        s.PermissionsSeen = true;
        if (Permissions.Of(Permissions.Notifications) is not { State: Grant.Given }) s.HereSaid = true;
    }

    // ---- in the notch ----

    Asker? _asker;
    PermitWindow? _permit;
    double _permitAt;
    bool _permitLooks;

    /// <summary>The page is still to come, or there right now. What has something to say waits for it.</summary>
    bool PermitsFirst => !settings.PermissionsSeen || _permit != null;

    Asker Permits
    {
        get
        {
            if (_asker == null)
            {
                Permissions.Rows = Permissions.For(Edition.Face, _google != null);
                _asker = new(settings, _google, Later, Allowed, () => _dirty = true);
            }
            return _asker;
        }
    }

    /// <summary>Something was allowed on the page, so what it's for is switched on.</summary>
    void Allowed(string key, string token)
    {
        if (key == Permissions.Notifications) { _view.AlertsRefused = false; settings.Alerts = true; ForgetAlerts(); }
        else if (key == Permissions.Calendar) Keep(ByGoogle + token);
        else if (key == Permissions.Location) Task.Run(async () =>
        {
            if (await Access.Where() is not { } at) return;
            Later(() =>
            {
                Place(settings, at);
                (_view.Town.Text, _view.TownTrouble, _view.Weather) = ("", "", null);
                settings.Save();
                _weatherAt = _pollAt = 0;
            });
        });
        settings.Save();
        _dirty = true;
    }
    void ForgetAlerts()
    {
#if WINDOWS
        _alerts?.Forget();
#endif
    }

    /// <summary>Every half second: once to someone who had the app before, if something is missing, and how things stand while they're looked at.</summary>
    void LookAtPermits()
    {
        if (_permit != null) return;
        if (Permissions.Wanted && (_view.Open || _win?.WindowPage == "Permissions") && Now >= _permitAt) { _permitAt = Now + 0.9; Permits.Read(); }
        if (settings.PermissionsSeen || settings.SetUp < NotchView.SetupVersion || _permitLooks || Now < 2.5 || Busy || _view.Alert != null) return;
        _permitLooks = true;
        var read = Permissions.For(Edition.Face, false).Select(p => p.Key).ToArray();
        Task.Run(() =>
        {
            var all = read.ToDictionary(k => k, Access.Read);
            Later(() =>
            {
                _permitLooks = false;
                if (settings.PermissionsSeen || _permit != null) return;
                if (Permissions.Missing(settings, k => all.GetValueOrDefault(k, Grant.Given))) ShowPermits(() => { });
                else { settings.PermissionsSeen = true; settings.Save(); }
            });
        });
    }

    /// <param name="then">What goes on once it's closed.</param>
    void ShowPermits(Action then)
    {
        if (_permit is { } there) { SetForegroundWindow(there.Hwnd); return; }
        _ = Permits; // its rows
        Close();
        try { _permit = new(settings, _view.Calm, _google, Allowed, () => { _permit = null; Asked(settings); settings.Save(); Later(then); }); }
        catch (Win32Exception) { settings.PermissionsSeen = true; settings.Save(); then(); }
    }

    void Permit(int which)
    {
        if (which == NotchView.PermitPage) ShowPermits(() => { });
        else if (which < NotchView.PermitSkip)
        {
            // Windows wants the window that asks to be in front.
            if (_view.Page == Page.Welcome) SetForegroundWindow(_hwnd);
            Permits.Press(which);
            _dirty = true;
        }
    }
}
