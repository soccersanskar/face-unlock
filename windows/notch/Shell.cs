using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// The window. Each frame is drawn into a picture with see-through parts, which Windows puts on screen in one go
/// together with the window's new size. Clicks on the see-through parts go to whatever is behind. The window never
/// takes the focus, so what you were typing in stays active.
/// </summary>
sealed partial class Shell(Settings settings)
{
    public const string ClassName = "FaceUnlockNotch";
    public const uint ShowMessage = 0x8001, SetupMessage = 0x8002;
    const uint WorkMessage = 0x8000;

    readonly NotchView _view = new() { Settings = settings, SignsIn = Google.Ours != null };
    readonly ConcurrentQueue<Action> _work = new();
    readonly Copies _copies = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly Dictionary<string, SKImage?> _icons = [];
    WndProc _proc = null!; // kept, or it would be cleaned up while Windows still calls it
    Sound _sound = null!;
    DropTarget _drop = null!;
#if WINDOWS
    Music _music = null!;
    Bluetooth _bluetooth = null!;
#endif
    nint _hwnd, _arrow, _hand, _monitor;
    Pane _pane = null!;
    double _scale = 1, _scaleTo = 1;
    Rc _screen;
    bool _quit, _dirty = true, _locked, _inside, _menu, _hotkey;
    double _overSince = -1, _outSince = -1, _holdUntil, _pollAt, _soundAt, _loadAt;
    Hot _down;
    Pt _downAt;
    int? _lowWarned;
    bool? _plugged;
    string? _song;
    (long Idle, long All) _cpu;
    readonly ClaudeState _claude = new();
    TaskCompletionSource<string>? _answer;

    double Now => _clock.Elapsed.TotalSeconds;
    void Later(Action a) { _work.Enqueue(a); PostMessageW(_hwnd, WorkMessage, 0, 0); }

    public void Run(bool show)
    {
        OleInitialize(0);
        _arrow = LoadCursorW(0, 32512);
        _hand = LoadCursorW(0, 32649);
        _proc = Handle;
        var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _proc, Instance = GetModuleHandleW(null), Cursor = _arrow, Name = ClassName };
        if (RegisterClassExW(ref c) == 0) throw new Win32Exception();
        // Layered, always on top, not in the taskbar or Alt+Tab, never active.
        _hwnd = CreateWindowExW(0x80000 | 0x8 | 0x80 | 0x8000000, ClassName, "FaceNotch", 0x80000000, 0, 0, 1, 1, 0, 0, c.Instance, 0);
        if (_hwnd == 0) throw new Win32Exception();
        _pane = new(_hwnd);
        _view.Calm = SystemParametersInfoW(0x1042, 0, out int animate, 0) && animate == 0;
        _view.Dark = IsDark();
        ReadSheer();
        Place(true);
        ReadPower();
        _view.Clock = DateTime.Now;
        if (settings.FaceAnimation && FaceUsed(60)) _view.PlayFace(0.6, true);
        // Something is on screen before the slower parts start. The starter's picture is already, so it takes over as it is.
        if (FindWindowW(Startup.First, null) != 0) _view.Settle();
        Frame(1 / 60.0);
        Startup.Mark("on screen");

        WTSRegisterSessionNotification(_hwnd, 0);
        _copies.LoadPins();
        LoadSnippets();
        _view.Clips = _copies.Clips;
        AddClipboardFormatListener(_hwnd);
        _drop = new DropTarget(() => settings.Shelf, DraggedOver, p => { int at = _view.ChoiceAt(InView(p).X); if (at != _view.DropOver) { _view.DropOver = at; _dirty = true; } }, Dropped);
        RegisterDragDrop(_hwnd, _drop);
        LoadFiles();
        _sound = new Sound((level, muted) => Later(() => VolumeChanged(level, muted)));
#if WINDOWS
        _music = new Music(t => Later(() => SongChanged(t)), all => Later(() => { _view.Singers = all; _dirty = true; }));
        _ = Task.Run(_music.Start);
        _bluetooth = new Bluetooth((all, one, came) => Later(() => GadgetsChanged(all, one, came)));
        _ = Task.Run(_bluetooth.Start);
#endif
        // Whoever follows Claude Code sees its limits as well from now on.
        bool limitsToo = settings is { Renewed: true, ClaudeCode: true, ClaudeLimits: false };
        if (settings.ClaudeCode) _ = Task.Run(() =>
        {
            lock (_links) { if (_linked != 0) return; Claude.Follow(Exe); }
            if (limitsToo && Claude.StatusLine(true, ShortPath(Exe)) == null) Later(() => { settings.ClaudeLimits = true; settings.Save(); });
        });
        if (settings.LeaveAi) _ = Task.Run(() =>
        {
            // Its hooks and its status line are the normal edition's, and would call for something that isn't here.
            if ((Claude.Connect(false, "") ?? Claude.StatusLine(false, "")) == null) Later(() => { settings.LeaveAi = false; settings.Save(); });
        });
        if (Edition.Ai) _ = Task.Run(() => Claude.Listen(e => Later(() => ClaudeSaid(e)), AskHere));
        try { _view.NoteText.Text = File.ReadAllText(NoteFile); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        _view.Town.Text = settings.Town;
        _view.Limits = settings.LastLimits;
        _view.CanAsk = settings.Key != "";
        if (settings.Renewed) settings.Save();
        Updated();
        ReadyToRecord();
        EndBoost();
        if (settings.Tray) _tray.Show();
        Tray.DarkMenus();
        Keys();
        PointerPictureRead();
        Pointers_();
        if (settings.SetUp < NotchView.SetupVersion) Open(Page.Welcome); else if (show) Open(Page.Home, 3);
        Startup.Mark("everything");
        Frugal();
        _startAt = Now + 15;
        try { Loop(); PointersOff(); Chime.GiveBack(); Hush.GiveBack(true); Rise(); } finally { PointersOff(); EndBoost(); EndDock(); EndWalls(); EndPhone(); FinishRecording(); EndVoice(); Chime.GiveBack(); Hush.GiveBack(true); _tray?.Hide(); if (_settingsAt > 0) settings.Save(); }
    }

    void Loop()
    {
        double last = Now, passed = last;
        while (!_quit)
        {
            while (PeekMessageW(out var m, 0, 0, 0, 1)) { if (m.Id == 0x12) return; TranslateMessage(ref m); DispatchMessageW(ref m); }
            while (_work.TryDequeue(out var a)) { try { a(); } catch (Exception e) { Crash.Note(e); } if (_quietly) _quietly = false; else _dirty = true; }
            double now = Now;
            _view.Pass(now - passed);
            if ((_view.TicksOn || _twins.Any(t => t.View.TicksOn)) && DateTime.Now.Second != _view.Clock.Second) _dirty = true;
            passed = now;
            if (now >= _pollAt) { Poll(); _pollAt = now + 0.5; Tidy(); }
            Follow(now);
            OverTwins();
            Pointing(now);
            FollowTalk();
            Attend();
            Behold();
            TellTwins();
            Grab.Step();
            Desks(now);
            KeepOnDesktop(now);
            Windows(now);
            SearchTick(now);
            SafeDocks(now);

            bool moving = !_locked && (_view.Moving || _dirty || TwinsMove);
            if (moving || (_view.Dancing || TwinsDance) && !_locked)
            {
                Frame(_pace.Step(now - last));
                last = now;
                if (moving)
                {
                    InStep(now, 0);
                    continue;
                }
                // The bars are smoother when there is no battery to save. Sixty times a second is enough for them.
                if (_view.Power.PluggedIn || _windowMoves || _dockMoves) InStep(now, _dockMoves ? 0 : 0.012); else Wait(33);
                continue;
            }
            if (_windowMoves || _dockMoves && !_locked) { InStep(now, 0); last = Now - 1 / 60.0; _pace.Restart(); continue; }
            Wait(Math.Min(Math.Min(_deskMoves ? 12 : Grab.Open ? 8 : _overSince >= 0 && !_view.Open ? 20 : _view.Open ? 60 : Following ? 150 : 500, (int)(Math.Min(_view.Until, _dockUntil) * 1000) + 5), (_view.TicksOn || _twins.Any(t => t.View.TicksOn)) && !_locked ? 1003 - DateTime.Now.Millisecond : Math.Min(_widgetWait, _winWait)));
            last = Now - 1 / 60.0;
            _pace.Restart();
        }
    }

    readonly Pace _pace = new();

    /// <summary>Goes up out of sight before it closes.</summary>
    void Rise()
    {
        _view.Rising = true;
        double begun = Now, last = begun;
        _quit = true;
        FollowWalls();
        while ((_view.Visible || _twins.Count > 0 || _desks.Count > 0 || _widgets.Count > 0 || _docks.Count > 0) && !_view.Calm && !_locked && Now - begun < 0.35)
        {
            double now = Now;
            Frame(Math.Clamp(now - last, 0.001, 0.05));
            Desks(now);
            Docks(now);
            last = now;
            InStep(now, 0);
        }
    }

    /// <summary>Waits until the screen has shown the frame that began then, and at least this many seconds.</summary>
    void InStep(double since, double least)
    {
        do
        {
            double before = Now;
            DwmFlush();
            // If Windows doesn't wait here, wait a moment instead.
            if (Now - since < 0.003) Thread.Sleep(Math.Max(1, (int)(14 - (Now - since) * 1000)));
            else if (least > 0 && Now - before < 0.0005) Thread.Sleep(1);
        }
        while (Now - since < least);
    }

    static void Wait(int ms) => MsgWaitForMultipleObjectsEx(0, 0, (uint)ms, 0x1CFF, 4);

    // ---- on screen ----

    void Frame(double dt)
    {
        _dirty = false;
        _view.Clock = DateTime.Now;
        if (_beating) _beat.Read(_levels);
        _view.Travel = (Side(1) - Side(-1)) / _scaleTo;
        _view.Move(dt);
        SwipedByWheel();
        // Out of sight, it can change screens.
        if (_view.Rising && !_view.Visible && !_quit) { _view.Rising = false; Place(true); }
        bool on = _view.Visible;
        if (_scale != _scaleTo)
        {
            // Another size grows into it.
            _scale = _view.Calm || !on || Math.Abs(_scale - _scaleTo) < 0.0015 ? _scaleTo : _scaleTo + (_scale - _scaleTo) * Math.Exp(-14 * dt);
            _dirty = true;
        }
        _pane.Paint(_view, Middle, _screen, _scale);
        DrawTwins(dt);
    }

    /// <summary>Finds the screen it belongs on, and how large things are there.</summary>
    void Place(bool always = false)
    {
        nint monitor = Wanted();
        var r = MonitorRect(monitor);
        double scale = ScaleOn(monitor, r);
        if (monitor == _monitor) _view.Rising = false;
        Pair();
        if (!always && monitor == _monitor && scale == _scaleTo && r.Equals(_screen)) return;
        bool other = monitor != _monitor;
        if (other && _monitor != 0 && _view.Visible && !_view.Calm && !_locked) 
        {
            if (_view.Shut && settings.Screen != OnAll) Cross(monitor, r, scale); else _view.Rising = _dirty = true;
            return;
        }
        (_monitor, _screen, _scaleTo, _dirty) = (monitor, r, scale, true);
        if (other || !_view.Visible || _view.Calm) _scale = scale;
        if (other) Pair();
    }

    /// <summary>Where its middle is on the screen. At a side there is just room for the open notch.</summary>
    double Middle => Side(-1) + (Side(1) - Side(-1)) * _view.At;
    double Side(int which) => Side(which, _screen, _scale);
    static double Side(int which, Rc screen, double scale) => (which < 0 ? screen.Left : screen.Right) - which * Math.Ceiling((NotchView.OpenWidth / 2 + 38) * scale);
    (double X, double Y) InView(Pt p) => ((p.X - Middle) / _scale, (p.Y - _screen.Top) / _scale - _view.Lift);

    // ---- twice a second ----

    int _tone = -1, _toneVolume;
    void Tones() => Chime.Take(_tone = settings.Tone, _toneVolume = settings.ToneVolume);

    void Poll()
    {
        if (_locked) return;
        // Also after another profile came on. A slider that is still held isn't set yet.
        if ((_tone, _toneVolume) != (settings.Tone, settings.ToneVolume) && _down.What != Do.Slide) Tones();
        FollowTones();
        FollowDesktop();
        _several = settings.Screen == OnPointers && Monitors().Count > 1;
        if (!_view.Open) Place();
        var before = (_view.Hidden, _view.Slim, _view.Clock.Minute, _view.Power);
        StayOnTop();
        nint front = GetForegroundWindow();
        var (full, large) = Covered(front, _screen);
        foreach (var t in _twins)
        {
            var (all, most) = Covered(front, t.Screen);
            bool hidden = _away || settings.HideFullScreen && all, slim = settings.SlimOverMaximised && most && _view.Tape == Taping.No && !_view.Voicing;
            if ((hidden, slim) != (t.View.Hidden, t.View.Slim)) (t.View.Hidden, t.View.Slim, _dirty) = (hidden, slim, true);
        }
        _view.Hidden = !_talking && (_away || settings.HideFullScreen && full);
        _view.Slim = settings.SlimOverMaximised && large && _view.Tape == Taping.No && !_view.Voicing; // a recording has to stay in sight
        AllowedYet();
        FollowLevelBar();
        FollowWalls();
        ReadPower();
        if (before != (_view.Hidden, _view.Slim, DateTime.Now.Minute, _view.Power)) _dirty = true;
        if (_view.Timer.Finish(DateTime.UtcNow)) TimeUp();
        if (_view.LapOver(DateTime.UtcNow)) { _view.NoteDone(_view.Resting ? "Time for a break" : "Break is over", 8); Chime.Up(settings.Tone); _dirty = true; }
        if (_phone != null && DateTime.UtcNow >= _view.PhoneUntil) EndPhone();
        if (_view.PhoneCode != null && _view.Open) _dirty = true; // the minutes that are left
        Locks();
        Live();
        ForNextStart();
        LookForUpdates();
        TellNews();
        TellUpdate();
        if (_saveAt > 0 && Now > _saveAt) { _saveAt = -1; if (_view.NoteText.Focused) SaveNote(); }
        if (_settingsAt > 0 && Now > _settingsAt) { _settingsAt = -1; settings.Save(); }
        if (settings.Timer) TellReminders();
        ReadControls();
        WatchLevel();
        ReadApps();
        ReadComputer();
        FollowDiscord();
        if (_view.Typing != null) _dirty = true; // the caret blinks
        if (_view.Timer.Running || _view.Watch.Running || _view.Voicing || _view.Open && _view.Track is { Playing: true }) _dirty = true;

        if (settings.Codex && Now >= _codexAt && !_codexBusy) { _codexAt = Now + 1.5; ReadCodex(); }
        if (Now >= _weatherAt) { _weatherAt = Now + 900; ReadWeather(); }
        if (_view.Sessions.Count > 0) { _view.Sessions = _claude.Sessions(DateTime.UtcNow); if (_view.Open) _dirty = true; }

        if (Now >= _flyoutAt)
        {
            _flyoutAt = Now + 1;
            FollowFlyout();
        }
        if (Now >= _soundAt)
        {
            _soundAt = Now + 3;
            if (_sound.Follow() && _sound.Now is { } v) _view.Volume = v;
        }
        if (_view.Open && _view.Page == Page.Quick && Now >= _loadAt) { _loadAt = Now + 1; ReadLoad(); ReadPowerMode(); }
    }

    /// <summary>Whether the window in front fills that screen completely, or is just maximised there.</summary>
    (bool Full, bool Large) Covered(nint w, Rc on)
    {
        if (w == 0 || w == _hwnd || Grab.Open || !GetWindowRect(w, out var r)) return default;
        if (r.Left > on.Left || r.Top > on.Top || r.Right < on.Right) return default;
        // The desktop itself, the Start menu and Task View fill the screen too.
        if (ClassOf(w) is "#32769" or "Progman" or "WorkerW" or "Windows.UI.Core.CoreWindow" or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame") return default;
        // Our own windows never count, nor does a see-through overlay that can't be clicked or typed in.
        ThreadOf(w, out uint whose);
        if (whose == Environment.ProcessId || (GetWindowLongW(w, -20) & 0x08000020) != 0) return default;
        int style = GetWindowLongW(w, -16);
        bool title = (style & 0xC00000) == 0xC00000;
        bool exact = r.Left == on.Left && r.Top == on.Top && r.Right == on.Right && r.Bottom == on.Bottom;
        // Without the taskbar a maximised window reaches the bottom too. One that can still be resized is not full screen,
        // also when it has no title bar of Windows' own.
        bool zoomed = IsZoomed(w), maximised = zoomed && !exact && (style & 0x40000) != 0;
        return (r.Bottom >= on.Bottom && (!title || exact) && !maximised, zoomed);
    }

    double _startAt = -1;
    (int, DateTime, Rc, double) _startFor;
    /// <summary>Once it's quiet, it keeps what the next start shows first.</summary>
    void ForNextStart()
    {
        if (_startAt > 0 && Now > _startAt) { _startAt = 0; Startup.Note(); }
        if (_startAt == 0) Listed();
        if (_startAt != 0 || !settings.StartWithWindows || _view.Open || _view.Flowing || _scale != _scaleTo) return;
        var now = (settings.Saves, DateTime.Today, _screen, _scale);
        if (now.Equals(_startFor)) return;
        _startFor = now;
        var picture = NotchView.ForStarter(settings, _view.Power, DateTime.Now, (_screen.Left, _screen.Top, _screen.Right, _screen.Bottom), Middle, _scale);
        _ = Task.Run(() => Startup.Keep(picture));
    }

    bool? _listed;
    /// <summary>Windows' list of startup apps follows the switch in the settings.</summary>
    void Listed()
    {
        if (_listed == settings.StartWithWindows) return;
        bool turned = _listed != null;
        _listed = settings.StartWithWindows;
        Startup.List(settings.StartWithWindows, turned);
        _startFor = default;
    }

    void TimeUp()
    {
        int held = _held;
        _held = 0;
        _view.NoteDone(held > 0 ? $"Time's up, {held} waited" : "Time's up", 8);
        if (settings.FocusLent) { settings.FocusBack(); settings.Save(); }
        Chime.Up(settings.Tone);
        _dirty = true;
    }

    /// <summary>Tells when Caps Lock or Num Lock goes on or off.</summary>
    void Locks()
    {
        bool caps = Lit(0x14), num = Lit(0x90);
        if (_locks is { } was && settings.LockKeys && !_view.Open)
        {
            if (caps != was.Caps) { _view.Note(caps ? "Caps Lock on" : "Caps Lock off", false, 1.3, "caps"); _dirty = true; }
            else if (num != was.Num) { _view.Note(num ? "Num Lock on" : "Num Lock off", false, 1.3); _dirty = true; }
        }
        _locks = (caps, num);
    }
    (bool Caps, bool Num)? _locks;

    /// <summary>Only looks at the lights, so it knows nothing about what is typed.</summary>
    static bool Lit(int key) { GetAsyncKeyState(key); return (GetKeyState(key) & 1) != 0; }

    void ReadCodex()
    {
        _codexBusy = true;
        Task.Run(() =>
        {
            var (events, limits) = _codex.Read(DateTime.UtcNow);
            Later(() =>
            {
                _codexBusy = false;
                if (!settings.Codex) return;
                if (limits != null) Used(limits);
                foreach (var e in events) ClaudeSaid(e);
            });
        });
    }
    readonly Codex _codex = new();
    double _codexAt, _weatherAt = 2;
    bool _codexBusy;

    void Used(Limits l)
    {
        List<Limits> all = [.. settings.LastLimits.Where(o => o.Agent != l.Agent).Append(l).OrderBy(o => o.Agent)];
        if (all.SequenceEqual(settings.LastLimits)) return;
        _view.Limits = settings.LastLimits = all;
        _settingsAt = Now + 2;
        _dirty = true;
    }

    void NoLimits(string agent) => _view.Limits = settings.LastLimits = [.. settings.LastLimits.Where(l => l.Agent != agent)];

    /// <summary>Claude Code tells its limits through its status line. Returns what went wrong, or null.</summary>
    string? ClaudeLimits(bool on)
    {
        var problem = Claude.StatusLine(on, ShortPath(Exe));
        settings.ClaudeLimits = on && problem == null;
        if (!settings.ClaudeLimits) NoLimits("Claude");
        settings.Save();
        return problem;
    }

    bool _townAsked;
    int _weatherMissed;

    void ReadWeather()
    {
        var town = settings.Town.Trim();
        bool here = settings.Here;
        if (town == "" && !here) { _view.Weather = null; return; }
        bool f = settings.Fahrenheit;
        Task.Run(async () =>
        {
            bool Old() => settings.Town.Trim() != town || settings.Here != here || settings.Fahrenheit != f;
            try
            {
                var at = here ? (settings.Lat, settings.Lon, settings.HereName) : settings.TownName != "" ? (settings.TownLat, settings.TownLon, settings.TownName) : await Weather.Find(town);
                if (at is not { } place) { Later(() => { if (!Old()) { _townAsked = false; TownWrong("Can't find that town"); } }); return; }
                if (!here) Later(() => { if (Old()) return; (settings.TownLat, settings.TownLon, settings.TownName) = place; settings.Save(); });
                var w = await Weather.At(place.Item1, place.Item2, place.Item3, f);
                Later(() =>
                {
                    if (Old()) return;
                    _view.Weather = w;
                    _view.TownTrouble = "";
                    _weatherMissed = 0;
                    if (_townAsked) Did($"{(w.Place == "" ? "Weather" : w.Place.Split(',')[0])}, {w.Degrees:0}°", Row("Weather for")); else RainAhead(w);
                    _townAsked = false;
                });
            }
            // No connection, or an answer that makes no sense: soon another try, and then less and less often.
            catch (Exception)
            {
                Later(() =>
                {
                    if (Old()) return;
                    _weatherAt = Math.Min(_weatherAt, Now + (_weatherMissed++ switch { 0 => 1.5, 1 => 30, _ => 180 }));
                    if (_townAsked && _weatherMissed == 2) TownWrong("No weather right now");
                });
            }
        });
    }

    /// <summary>What went wrong with the town, in its own row if that is on screen.</summary>
    void TownWrong(string words)
    {
        _view.TownTrouble = words;
        _dirty = true;
        if (WindowTold(words, -1, true)) return;
        if (!_view.Open || _view.Page is not (Page.Settings or Page.Welcome)) _view.Say(words, true);
    }

    static int Row(string label) => Settings.Find(label);

    // ---- saying that something worked ----

    string _did = "";

    /// <summary>Shows that a change took effect: a tick in the open notch, and with a word once it's closed.</summary>
    void Did(string words, int row = -1)
    {
        _dirty = true;
        if (WindowTold(words, row)) return;
        if (!_view.Open) { if (!_view.Hidden && !_locked) _view.Say(words); return; }
        _view.Mark(row);
        _did = _did == "" || _did == words ? words : "All saved";
    }

    /// <summary>Says what went wrong, in the setup if that's open.</summary>
    void Trouble(string words)
    {
        _dirty = true;
        if (_view.Open && _view.Page == Page.Welcome) { _view.SetupTrouble = words; return; }
        Close();
        if (WindowTold(words, -1, true)) return;
        _view.Say(words, true);
    }

    // ---- what is going on ----

    int _held;
    /// <summary>During a focus timer pop-ups wait. The timer says how many there were.</summary>
    bool Waits() { if (_view.Quiet) _held++; return _view.Quiet; }

    bool Show(Alert a, double seconds = 5)
    {
        if (_view.Open || _view.Hidden || _locked || Waits()) return false;
        _view.ShowAlert(a, seconds);
        return _dirty = true;
    }

    double _sensorsAt, _agendaAt, _rainSaid = -1e9, _lookAt;
    bool _sensing, _looking;
    volatile bool _touched = true;
    readonly Downloads _downloads = new();
    FileSystemWatcher? _folder;
    double _sunAt = 8;
#if WINDOWS
    Alerts? _alerts;
    bool? _hushed;
    double _hushAt;
    double _alertsAt;
#endif

    void Live()
    {
        // A call is known by its microphone too, so that is looked at even without the dot.
        if (!settings.Sensors && !(settings.Discord && settings.DiscordCall)) (_view.InUse, _view.DiscordTalks) = (default, false);
        else if (Now >= _sensorsAt && !_sensing)
        {
            _sensorsAt = Now + 1;
            _sensing = true;
            Task.Run(() =>
            {
                var use = Sensors.Read();
                bool? muted = use.Mic != null || _view.MicMuted || _view.Open ? Microphones.Muted : false;
                Later(() => { _sensing = false; (_view.InUse, _view.DiscordTalks) = ((use.Mic, use.Camera), use.Discord); _view.MicMuted = muted ?? false; }, (use.Mic, use.Camera) != _view.InUse || use.Discord != _view.DiscordTalks || (muted ?? false) != _view.MicMuted);
            });
        }
        if (Now >= _agendaAt) { _agendaAt = Now + 300; ReadAgenda(); }
        LookAtPermits();
        FollowMail();
        TellMail();
        if (settings.MeetingPopup) Remind();
        if (Now >= _sunAt) { _sunAt = Now + 20; SunAhead(); }
        if (settings.Progress || settings.DownloadPopup) LookAtDownloads(); else _view.Downloading = 0;
#if WINDOWS
        if (settings.Alerts && Now >= _alertsAt)
        {
            _alertsAt = Now + 1.4;
            _alerts ??= new(a => Later(() =>
            {
                if (a.Icon == "mail" && !MailNew(a.Title, a.Body)) return;
                // A call waits longer for its answer than a message does. A click on it opens Discord, as on any of its notifications.
                bool call = a.From.Contains("Discord", StringComparison.OrdinalIgnoreCase) && System.Text.RegularExpressions.Regex.IsMatch(a.Title + " " + a.Body, @"\b(incoming call|is calling|started a call)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                if (Show(call ? a with { Icon = "headphones" } : a, call ? 20 : 6)) Chime.Came(settings.Tone);
            }));
            _alerts.MailCards = settings.MailCards;
            _ = Task.Run(_alerts.Look);
        }
        if (!PermitsFirst) TellHere();
        // Only while the notch really shows them all, so that nothing stays unseen.
        bool hush = settings is { Alerts: true, OnlyHere: true };
        if (hush != _hushed || hush && Now >= _hushAt)
        {
            (_hushed, _hushAt) = (hush, Now + 20);
            _ = Task.Run(() => { if (hush && Alerts.IsAllowed) Hush.Take(); else Hush.GiveBack(); });
        }
#endif
    }

    /// <summary>Only draws again when something is different.</summary>
    void Later(Action a, bool changed) { if (changed) Later(a); else _work.Enqueue(() => { bool was = _dirty; a(); _quietly = !was; }); }
    bool _quietly;

    void MuteMic()
    {
        bool on = !_view.MicMuted;
        if (!Microphones.Mute(on)) { if (_view.Open) MessageBeep(0x30); else _view.Say("No microphone found", true); _dirty = true; return; }
        _view.MicMuted = on;
        if (!_view.Open) _view.Note(on ? "Microphone is off" : "Microphone is on", false, 1.5, on ? "micoff" : "mic");
        _dirty = true;
    }

    /// <summary>In the setup, at the page about what's inside: notifications start chosen. Windows is asked on their own screen.</summary>
    void Listen()
    {
        if (settings.HereSaid) return;
        settings.HereSaid = true;
        settings.Alerts = true;
        settings.Save();
    }

#if WINDOWS
    double _hereAt = 10;
    /// <summary>Once, to whoever had the app before this was usual: where notifications show from now on, and how to change it.</summary>
    void TellHere()
    {
        if (settings.HereSaid || Now < _hereAt) return;
        _hereAt = Now + 2;
        if (_news || settings.SetUp < NotchView.SetupVersion || Busy || _view.Alert != null || _view.Quiet) return;
        settings.HereSaid = true;
        settings.Save();
        if (!settings.OnlyHere) return;
        bool on = settings.Alerts || Alerts.IsAllowed;
        if (on && !settings.Alerts) { settings.Alerts = true; settings.Save(); }
        Show(on ? new("", "Notifications show only here now", "They no longer slide in at the side", "here:", null, "bell", Button: "Change")
            : new("", "Show notifications here?", "Then they no longer slide in at the side", "here on:", null, "bell", Button: "Turn on", Second: "Not now"), 14);
    }
#endif

    /// <param name="unasked">Nobody switched it on just now, so a no stays a no.</param>
    void AskForAlerts(bool unasked = false)
    {
        if (!settings.Alerts) return;
#if WINDOWS
        _alerts?.Forget();
        // This runs on the window's own thread, and Windows may show a question.
        var asked = Alerts.Allowed();
        asked.ContinueWith(t => Later(() =>
        {
            if (!settings.Alerts) return;
            _view.AlertsRefused = !t.Result;
            if (t.Result) { if (unasked) _dirty = true; else Did("Notifications are on"); return; }
            settings.Alerts = false;
            settings.Save();
            if (unasked) { _dirty = true; return; }
            // The row says so, with a button that opens the right page. Once it's allowed there, it switches on.
            if (_view.Page is Page.Settings or Page.Welcome && _view.Open) { if (_view.Page == Page.Welcome) Trouble(Permissions.SwitchedOff); Permits.Read(); } else Trouble("Notifications are switched off in Windows");
            _dirty = true;
            _allowTill = Now + 300;
        }));
#else
        settings.Alerts = false;
#endif
    }

    // The calendar's address is as good as a key to it, so it's kept encrypted.
    string? AgendaAddress
    {
        get
        {
            return Secret.Open(settings.Agenda);
        }
    }

    void SetAgenda(string text)
    {
        _view.SetupTrouble = "";
        if (text == "") { if (GoogleToken is { } token) Task.Run(() => _google!.Forget(token)); settings.Agenda = ""; settings.Save(); _view.Meetings = []; _view.AgendaState = ""; Did("Calendar disconnected", Row("Google Calendar")); return; }
        if (Agenda.Address(text) is not { } address) { Trouble("Copy the secret address first. It ends in .ics"); return; }
        Unlist(text);
        Keep(address);
    }

    /// <summary>What it reads the calendar with from now on: an address, or what Google gave after signing in.</summary>
    void Keep(string key)
    {
        settings.Agenda = Secret.Close(key);
        settings.Save();
        _view.AgendaState = "Connecting";
        _agendaAsked = true;
        _agendaTold = false;
        _agendaAt = Now + 300;
        ReadAgenda();
    }

    bool _agendaAsked, _agendaTold;
    void ReadAgenda()
    {
        if (AgendaAddress is not { } address || address.StartsWith(ByGoogle) && _google == null) return;
        var of = settings.Agenda;
        Task.Run(async () =>
        {
            try
            {
                var all = address.StartsWith(ByGoogle) ? await _google!.Read(address[ByGoogle.Length..], DateTime.UtcNow) : await Agenda.Read(address, DateTime.UtcNow);
                Later(() => { if (settings.Agenda != of) return; (_view.Meetings, _view.AgendaState) = (all, "Connected"); if (_agendaAsked) Did("Calendar connected", Row("Google Calendar")); _agendaAsked = false; });
            }
            // What was read before stays. Without a connection there is nothing wrong with the address.
            catch (Exception e) { Later(() => { if (settings.Agenda != of) return; bool offline = e is HttpRequestException { StatusCode: null } or TaskCanceledException; bool gone = e is SignedOutException; _view.AgendaState = gone ? NotchView.SignedOut : offline ? "Not online" : "Can't read it"; if (gone) { _view.Meetings = []; Trouble("Google signed the calendar out"); _agendaAt = double.MaxValue; _agendaAsked = false; _dirty = true; return; } _agendaAt = Math.Min(_agendaAt, Now + 60); if (_agendaAsked) Trouble(offline ? "Can't get online. It tries again in a minute" : address.StartsWith(ByGoogle) ? "Google didn't give the calendar" : "Google won't open that address, copy it again"); _agendaAsked = offline && _agendaAsked && !_agendaTold; _agendaTold = offline; }); }
        });
    }

    readonly Ahead _ahead = new();
    bool Busy => _view.Open || _view.Hidden || _locked;

    void Remind()
    {
        var utc = DateTime.UtcNow;
        foreach (var m in _view.Meetings)
        {
            if (Busy || !_ahead.Due(m.Title, m.Start, utc, m.Before)) continue;
            _ahead.Told(m.Title, m.Start, utc, m.Before);
            var left = m.Start - utc;
            bool now = left <= TimeSpan.FromSeconds(6);
            // A meeting doesn't wait for a focus timer.
            _view.ShowAlert(new("", m.Title, now ? "Starts now" : left > TimeSpan.FromHours(1) ? "Starts " + Agenda.When(m, DateTime.Now) : $"Starts in {Math.Ceiling(left.TotalMinutes):0} min", m.Link, null, "calendar", Button: m.Link == "" ? "" : "Join"), now ? 12 : 8);
            Chime.Came(settings.Tone);
            _dirty = true;
            return; // the next one half a second later, once this one has been seen
        }
    }

    /// <summary>Half an hour before the sun comes or goes, where the weather is for.</summary>
    void SunAhead()
    {
        if (settings.Spot is not { } at || Busy || _view.Alert != null) return;
        var utc = DateTime.UtcNow;
        if (Sun.Next(at.Lat, at.Lon, utc, settings.Tells) is not { } next || !_ahead.Due(next.Turn.ToString(), next.At, utc, Ahead.Usual)) return;
        var card = new Alert("", $"{next.Turn} in {Math.Ceiling((next.At - utc).TotalMinutes):0} min", "At " + Times.Digits(next.At.ToLocalTime()), "", null, next.Turn == SunTurn.Sunrise ? "sunrise" : "sunset");
        if (!Show(card, 8)) return;
        _ahead.Told(next.Turn.ToString(), next.At, utc, Ahead.Usual);
        Chime.Came(settings.Tone);
    }

    void RainAhead(WeatherNow w)
    {
        if (!settings.RainPopup || w.Rain is not { } at || Now - _rainSaid < 3 * 3600 || _view.Open || _view.Hidden || _locked || Waits()) return;
        double min = (at - DateTime.UtcNow).TotalMinutes;
        if (min is < 2 or > 65) return;
        _rainSaid = Now;
        _view.Note(w.Degrees <= (settings.Fahrenheit ? 33 : 0.5) ? $"Snow in about {Math.Round(min / 5) * 5:0} min" : $"Rain in about {Math.Round(min / 5) * 5:0} min", false, 5, "rain");
    }

    void LookAtDownloads()
    {
        if (_folder == null)
        {
            if (Now < _lookAt) return;
            _lookAt = Now + 60;
            try
            {
                if (DownloadsFolder() is not { } path || !Directory.Exists(path)) return;
                var w = new FileSystemWatcher(path) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.Size };
                w.Created += (_, _) => _touched = true; w.Changed += (_, _) => _touched = true;
                w.Deleted += (_, _) => _touched = true; w.Renamed += (_, _) => _touched = true;
                w.EnableRaisingEvents = true;
                (_folder, _lookAt) = (w, 0);
            }
            catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { return; }
        }
        if (_looking || !_touched && _view.Downloading == 0 || Now < _lookAt) return;
        (_looking, _touched, _lookAt) = (true, false, Now + 1);
        var folder = _folder.Path;
        Task.Run(() =>
        {
            (int Coming, List<string> Done) seen = (0, []);
            try { seen = _downloads.Look(new DirectoryInfo(folder).EnumerateFiles().Select(f => (f.Name, f.Length)), DateTime.UtcNow); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            Later(() =>
            {
                _looking = false;
                _view.Downloading = seen.Coming;
                if (settings.DownloadPopup && seen.Done.Count > 0)
                    // Shown in its folder instead of started, because it may be a program.
                    Show(new("", seen.Done[0], seen.Done.Count > 1 ? $"And {seen.Done.Count - 1} more downloaded" : "Downloaded", Path.Combine(folder, seen.Done[0]), null, "down", Button: "Show"));
            });
        });
    }

    // ---- typing ----

    static string NoteFile => Path.Combine(Settings.Folder, "note.txt");
    nint _before;
    double _saveAt = -1, _settingsAt = -1, _typingSince;

    /// <summary>Typing needs the keyboard, so this is the one time the notch becomes the active window. It gives that back afterwards.</summary>
    void StartTyping(Hot hot, double x, double y)
    {
        _view.PutCaret(hot, x, y);
        _typingSince = Now;
        if (GetForegroundWindow() is var front && front != _hwnd) { _before = front; SetWindowLongW(_hwnd, -20, GetWindowLongW(_hwnd, -20) & ~0x8000000); SetForegroundWindow(_hwnd); SetFocus(_hwnd); }
    }

    void StopTyping(bool back = true)
    {
        if (_view.Typing == null) return;
        bool town = _view.Town.Focused;
        bool note = _view.NoteText.Focused;
        _view.NoteText.Focused = _view.Town.Focused = _view.Query.Focused = _view.Remind.Focused = _view.ToolQuery.Focused = _view.CalcLine.Focused = _view.SnipName.Focused = _view.SnipText.Focused = false;
        if (note) SaveNote();
        if (town && _view.Town.Text.Trim() is var typed && (typed != settings.Town || typed != "" && settings.Here)) TakeTown(typed);
        SetWindowLongW(_hwnd, -20, GetWindowLongW(_hwnd, -20) | 0x8000000);
        if (back && _before != 0 && GetForegroundWindow() == _hwnd) SetForegroundWindow(_before);
        _dirty = true;
    }

    void TakeTown(string typed)
    {
        settings.Here = false;
        (settings.Town, settings.TownName) = (typed, "");
        settings.Save();
        _view.Weather = null;
        _view.TownTrouble = _view.SetupTrouble = "";
        (_townAsked, _weatherMissed) = (typed != "", 0);
        if (typed == "") Did("Weather is off", Row("Weather for"));
        _weatherAt = _pollAt = 0;
    }

    void SaveNote()
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.WriteAllText(NoteFile + ".new", _view.NoteText.Text);
            File.Move(NoteFile + ".new", NoteFile, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    void Key(int key)
    {
        if (_view.Typing is not { } t) return;
        bool ctrl = (GetKeyState(0x11) & 0x8000) != 0 && (GetKeyState(0x12) & 0x8000) == 0;
        switch (key)
        {
            case 0x1B: Close(); return;
            case 0x25: t.Left(); break;
            case 0x27: t.Right(); break;
            case 0x26 or 0x28 when t == _view.Query: Choose(key == 0x26 ? -1 : 1); return;
            case 0x26 or 0x28 when t == _view.SnipText: t.Up(key == 0x26 ? -1 : 1, 13.5f, 400); break;
            case 0x26 when t == _view.NoteText: _view.CaretUp(-1); break;
            case 0x28 when t == _view.NoteText: _view.CaretUp(1); break;
            case 0x24: t.Home(); break;
            case 0x23: t.End(); break;
            case 0x2E: t.Delete(); break;
            case 'V' when ctrl: t.Type(Copies.Text(_hwnd)); break;
            default: return;
        }
        Typed();
    }

    void Letter(char c)
    {
        if (_view.Typing is not { } t) return;
        if (c == '\r' && t == _view.Query) { Enter(); return; }
        if (c == '\r' && t == _view.Remind) { AddReminder(); return; }
        if (c == '\r' && t == _view.SnipName) { if (_view.SnipText.Text.Trim() != "") SaveWritten(); else (t.Focused, _view.SnipText.Focused, _dirty) = (false, true, true); return; }
        if (t == _view.ToolQuery && ToolKey(c)) return;
        if (t == _view.CalcLine) { CalcType(c); return; }
        if (c == '\b') t.Back();
        else if (c == 0x7F) t.Back(true); // with Ctrl
        else if (c == '\r') { if (t == _view.Town) { StopTyping(); return; } t.Type("\n"); }
        // Emoji come in two halves.
        else if (char.IsHighSurrogate(c)) { _half = c; return; }
        else if (char.IsLowSurrogate(c)) t.Type(new string([_half, c]));
        else if (!char.IsControl(c)) t.Type(c.ToString());
        else return;
        Typed();
    }
    char _half;

    void Typed() { _view.Typed(); if (_view.Query.Focused) LookFor(); else if (!_view.ToolQuery.Focused && !_view.CalcLine.Focused) _saveAt = Now + 1; _dirty = true; }

    void ReadPower()
    {
        if (!GetSystemPowerStatus(out var s)) return;
        // Bit 128 means there is no battery.
        int? percent = (s.Flag & 128) != 0 || s.Percent > 100 ? null : s.Percent;
        bool plugged = s.Ac == 1;
        _view.Power = new(percent, plugged, s.Left);
        if (percent is not { } p) return;
        if (_plugged == false && plugged) _view.Note("Charging");
        if (plugged) _lowWarned = null;
        else if (p <= 20 && (_lowWarned == null || p <= 10 && _lowWarned > 10)) { _lowWarned = p; _view.Note("Battery low", true, 5); }
        _plugged = plugged;
    }

    void ReadLoad()
    {
        if (GetSystemTimes(out long idle, out long kernel, out long user))
        {
            long all = kernel + user; // the kernel's time includes the idle time
            double cpu = all > _cpu.All && _cpu.All > 0 ? 1 - (idle - _cpu.Idle) / (double)(all - _cpu.All) : _view.Load.Cpu;
            var m = new MemoryStatus { Size = Marshal.SizeOf<MemoryStatus>() };
            GlobalMemoryStatusEx(ref m);
            _view.Load = (Math.Clamp(cpu, 0, 1), m.Load / 100.0);
            _cpu = (idle, all);
        }
        if (!_statsBusy)
        {
            _statsBusy = true;
            Task.Run(() => { var more = _stats.Read(); Later(() => { _statsBusy = false; if (more == default) return; (_view.More, _view.Ssd) = (more, _stats.Ssd); _dirty = true; }); });
        }
        _dirty = true;
    }
    readonly Stats _stats = new();
    bool _statsBusy;

    /// <summary>Whether face unlock recognised someone in the last few seconds, as noted by the lock screen part.</summary>
    static bool FaceUsed(double seconds)
    {
        try
        {
            using var m = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var k = m.OpenSubKey(@"SOFTWARE\FaceUnlock");
            return k?.GetValue("LastFace") is long t && (DateTime.UtcNow - DateTime.FromFileTimeUtc(t)).TotalSeconds is var ago && ago >= -2 && ago < seconds;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentOutOfRangeException) { return false; }
    }

    // ---- opening and closing ----

    /// <summary>The page it opens on when it's pointed at.</summary>
    /// <summary>A recording is stopped on Tools.</summary>
    Page RecordingPage { get { _view.ControlsPart = 1; return Page.Quick; } }

    Page StartPage => _view.InCall ? Page.Home : _view.Tape != Taping.No && settings.Quick ? RecordingPage : _view.Voicing && settings.ToolsPage ? Page.Voice
        // While a song plays it opens on the music, where it can be stopped and skipped.
        : _view.Track is { Playing: true } && settings is { Music: true, MusicPage: true } ? Page.Music : settings.OpensOn switch { 1 => _view.Page is Page.Welcome or Page.Settings or Page.Mirror or Page.Discord or Page.Desktop or Page.Guide or Page.Talk ? Page.Home : _view.Page, 2 => Page.Copy, 3 => Page.Shelf, 4 => Page.Timer, 5 => Page.Calendar, 6 => Page.Note, 7 => Page.Find, 8 => Page.Weather, 9 => Page.Music, _ => Page.Home };

    void Open(Page? page = null, double hold = 0)
    {
        if (_view.Hidden && page != Page.Welcome) return;
        // A voice command that is over isn't something to come back to.
        if (page == null && _view.Page == Page.Talk && !_talking) page = Page.Home;
        // Leaving the welcome for anything else, such as a dropped file, counts as having seen it.
        if (_view.Open && _view.Page == Page.Welcome && page != Page.Welcome) Introduced();
        if (page is { } p) _view.Go(p);
        if (!_view.Open) { _loadAt = 0; _room = default; _view.ScrollToStart(Page.Copy); }
        _view.Open = true;
        _holdUntil = Now + hold;
        _outSince = -1;
        _dirty = true;
        if (_view.Page == Page.Find) GetReady(hold > 1); // only pointing at it doesn't take the keyboard away from another window
    }

    /// <summary>Opens at what the pointer is on.</summary>
    void OpenHere()
    {
        if (_view.OverBubble && _view.LightBubble) Open(Page.Claude);
        else if (_view.OverBubble && _view.CallBubble) { Open(Page.Discord); FindFaces(); }
        else if (_view.OverBubble && _view.VoiceBubble) Open(Page.Voice);
        else if (_view.OverBubble && !_view.TapeBubble && settings.Timer) { _view.FollowBubble(); Open(Page.Timer); } else Open(StartPage);
        // A bubble can lie farther out than the page it opens. The pointer is still on it then, and that isn't leaving.
        GetCursorPos(out var p);
        var (x, y) = InView(p);
        _room = (Math.Abs(x) * 2, Math.Max(0, y));
    }

    /// <summary>A button of the setup: to another of its screens, or out of it.</summary>
    void SetupGo(int step)
    {
        if (step == NotchView.NotNow) { Introduced(); Close(); return; }
        // Leaving the second page, how Windows has things is looked at first. What's given already isn't asked.
        if (_view.WelcomeStep == NotchView.InsideStep && step > NotchView.InsideStep)
        {
            Permits.Read(() =>
            {
                if (!_view.Open || _view.Page != Page.Welcome || _view.WelcomeStep != NotchView.InsideStep) return;
                _view.SetupAsks = _view.ChosenAsks();
                SetupShow(step);
                _dirty = true;
            });
            return;
        }
        SetupShow(step);
    }

    void SetupShow(int step)
    {
        if (step <= _view.LastStep)
        {
            _view.WelcomeStep = step;
            if (step == NotchView.InsideStep) Listen();
            return;
        }
        Introduced();
        Tour(false);
    }

    /// <summary>The setup is over, or was left. It asked for what it wanted, so the page with all permissions doesn't come by itself.</summary>
    void Introduced()
    {
#if WINDOWS
        // Chosen, and then not allowed.
        if (settings.Alerts && !Alerts.IsAllowed) settings.Alerts = false;
#endif
        Asked(settings);
        settings.Welcomed = true;
        settings.SetUp = NotchView.SetupVersion;
        settings.Save();
    }

    void Close()
    {
        StopTyping();
        if (_view.Query.Text != "") { _view.Query.Text = ""; _view.Results = []; }
        if (_view.Open && _did != "" && !_locked) _view.Say(_did);
        _did = "";
        _view.Open = false;
        _view.EndTour();
        _view.ReadingId = null;
        _view.Months = 0;
        _view.Pointer = null;
        _overSince = -1;
        _down = _view.Pressed = default;
        _dirty = true;
        if (!_limitsOffered && !settings.ClaudeLimits && !settings.Codex && new[] { settings.Left, settings.Middle, settings.Right }.Contains(Slot.Limit))
        {
            _limitsOffered = true;
            Show(new("", "Show Claude Code's limits?", "Adds a line to its status line", "limits:", null, "spark", Button: "Turn on"), 9);
        }
    }
    bool _limitsOffered;

    (double W, double H) _room; // how large it was when the pointer was last in it
    /// <summary>Opens after a short rest on the notch, so passing over it does nothing. Closes when the pointer has left.</summary>
    void Pointing(double now)
    {
        if (_menu || _locked) return;
        if (!_view.Open)
        {
            // A pop-up is there to be read or clicked, so the notch doesn't open over it.
            if (_view.Alert != null) { if (_inside) { _view.KeepAlert(); _overSince = now; } return; }
            if (_inside && _overSince >= 0 && settings.OpenOnHover && now - _overSince > 0.12)
            {
                // A held button means a window is being dragged past.
                if ((GetAsyncKeyState(1) & 0x8000) == 0) OpenHere(); else _overSince = now;
            }
            return;
        }
        if (_view.Dropping || _view.Listening || _view.Typing != null || _view.Page == Page.Welcome || _view.Touring || _view.Ask != null && _view.Page == Page.Claude || _down.What != Do.None || RowHeld || now < _holdUntil) return;
        GetCursorPos(out var p);
        var (x, y) = InView(p);
        bool In((double W, double H) of) => Math.Abs(x) < of.W / 2 + 14 && y < of.H + 14 && y > -1 - _view.Lift;
        if (In(_view.Goal)) { (_room, _outSince) = (_view.Goal, -1); return; }
        // A click led to a page that is smaller, and the pointer is where the larger one was. It hasn't left then.
        if (In(_room)) { _outSince = -1; return; }
        if (_outSince < 0) _outSince = now;
        else if (now - _outSince > 0.3) { _outSince = -1; Close(); }
    }

    // ---- what Windows tells it ----

    nint Handle(nint hwnd, uint msg, nint w, nint l)
    {
        if (_hwnd != 0 && hwnd != _hwnd) return TwinSaid(hwnd, msg, w, l);
        if (DockHears(msg, w, l)) return 0;
        try
        {
            switch (msg)
            {
                case 0x21: return 3; // clicking never activates it
                case 0x20u: SetCursor(_view.Pointer is { } at && _view.HitTest(at.X, at.Y).What != Do.None || _view.Alert != null ? _hand : _arrow); return 1;
                case 0x200: Moved(Point(l)); return 0;
                case 0x2A3: _inside = false; _overSince = -1; _view.Pointer = null; _dirty = true; return 0;
                case 0x201: case 0x203: Pressed(Point(l)); return 0;
                case 0x202: Released(Point(l)); return 0;
                case 0x215: _down = _view.Pressed = default; _view.DragEnd(); _view.WallDrop(); LoseRow(); _dirty = true; return 0; // something else took the mouse
                case 0x205: Menu(false); return 0;
                case 0x11A: Touched(l); break;
                case 0x20A: case 0x20E:
                    if (msg == 0x20E && _view.SwipeWheel((short)(w >> 16) / 120.0)) { _dirty = true; return 0; }
                    if (_view.Open) { if (!WheelLevel((short)(w >> 16) / 120.0)) _view.Wheel((short)(w >> 16) / 120.0 * (msg == 0x20E ? -1 : 1)); _dirty = true; }
                    return 0;
                case 0x312 when w == 2: MuteMic(); return 0;
                case 0x312 when w is 3 or 4 or 5: Shortcut((int)w); return 0;
                case 0x312 when w == 6: GrabText(); return 0;
                case 0x312 when w == 7: PickColor(); return 0;
                case 0x312 when w == 8: Record(); return 0;
                case 0x312 when w == 40: OpenTools(); return 0;
                case 0x312 when w == TalkHotKey: Talk(); return 0;
                case 0x312 when w == EscHotKey: Escape(); return 0;
                case 0x312 when w is DeleteKey or BackKey: DeletePressed(); return 0;
                case 0x113 when w == DeleteWatch: ArmDelete(); return 0;
                case TrayMessage: Trayed((int)(l & 0xFFFF)); return 0;
                case 0x312:
                    var asked = w == 1 ? Page.Copy : NotchView.Keyed[(int)w - 10];
                    if (_view.Open && _view.Page == asked) Close(); else Open(asked, 5);
                    return 0;
                case 0x100: Key((int)w); return 0;
                case 0x102: Letter((char)w); return 0;
                case 0x08:
                    // Another window became active. Right after the click it can only be a hiccup, because nothing else was clicked.
                    if (Now - _typingSince > 0.4) StopTyping(false);
                    return 0;
                case 0x31D:
                    if (DiscordCopied() || Awaited()) return 0;
                    HearClipboard();
                    if (settings.CopyBar) { _copies.Changed(hwnd); _view.Clips = _copies.Clips; _dirty = true; }
                    return 0;
                case 0x2B1: Session((int)w); return 0;
                case 0x113 when w == PointerSoon: Pointers_(); return 0;
                case 0x31A when settings.CursorChanged: PointersSoon(); break; // another theme brings its own pointers
                case 0x7E: case 0x2E0: if (settings.CursorChanged) PointersSoon(); _deskFresh = true; Place(true); return 0;
                case 0x1A:
                    if (settings.CursorChanged && w is 0 or 0x57 or 0x101D) PointersSoon();
                    if (w is 0x2F or 0x14) _deskFresh = true; // the taskbar takes more or less room, or there is another wallpaper
                    _view.Calm = SystemParametersInfoW(0x1042, 0, out int animate, 0) && animate == 0;
                    if (_view.Dark != (_view.Dark = IsDark())) _dirty = true;
                    ReadSheer();
                    if (settings.Tray) _tray.Follow();
                    if (w == 0x14) NewWallpaper();
                    return 0;
                case 0x218: if (w == 4) StopVoice(); if (w == 0x12 && settings.CursorChanged) PointersSoon(); _pollAt = 0; return 1;
                case ShowMessage: Open(Page.Home, 3); return 0;
                case SetupMessage: Open(Page.Welcome); _view.WelcomeStep = NotchView.LookStep; return 0; // from the app's window
                case PermitMessage: ShowPermits(() => { }); return 0;
                case WorkMessage: return 0; // only wakes the loop
                case 0x10: case 0x16: if (msg == 0x10 || w != 0) _quit = true; return 0;
            }
        }
        catch (Exception e) { Crash.Note(e); }
        return DefWindowProcW(hwnd, msg, w, l);
    }

    Pt Point(nint l)
    {
        GetWindowRect(_hwnd, out var r);
        return new Pt { X = r.Left + (short)l, Y = r.Top + (short)(l >> 16) };
    }

    void Session(int what)
    {
        if (what == 7) { _locked = true; Grab.Cancel(); StopRecording(); StopVoice(); _answer?.TrySetResult(""); Close(); ReadApps(); }
        if (what != 8) return;
        _locked = false;
        _deskFresh = true;
        if (_newer != null && Now - _toldAt > 20 * 3600) _tell = true;
        _pollAt = 0;
        _dirty = true;
        if (_taped is { } told) { _taped = null; Task.Delay(4000).ContinueWith(_ => Later(() => { if (!_view.Open) _view.ShowAlert(told, 9); })); }
        // Starts once the desktop has faded in.
        if (settings.FaceAnimation && FaceUsed(20)) _view.PlayFace(0.35, true);
        LookAfterUnlock();
    }

    // ---- pointer ----

    void Moved(Pt p)
    {
        if (!_inside)
        {
            _inside = true;
            _overSince = Now;
            var t = new Native.Track { Size = Marshal.SizeOf<Native.Track>(), Flags = 2, Hwnd = _hwnd };
            TrackMouseEvent(ref t);
        }
        var (x, y) = InView(p);
        _view.Pointer = (x, y);
        _dirty = true;
        if (MoveRow(x, y)) return;
        if (_down.What is Do.Volume or Do.Brightness) DragLevel(x);
        else if (_down.What == Do.Held) _view.DragTo(x, y);
        else if (_down.What == Do.AppVolume) SetApp(x);
        else if (_down.What == Do.SongVolume) SetSong(x);
        else if (_down.What == Do.Slide) Slide(x);
        else if (_down.What == Do.WallSlide) _view.WallDrag(x);
        else if (_down.What == Do.Ruler) _view.RulerDrag(x);
        else if (_down.What == Do.WidgetPick && _down.Which < NotchView.WidgetKinds.Length && Math.Abs(p.X - _downAt.X) + Math.Abs(p.Y - _downAt.Y) > 6) TakeOut(_down.Which, p);
    }

    void Pressed(Pt p)
    {
        var (x, y) = InView(p);
        if (_view.Alert != null) { _view.Pointer = (x, y); HoldToast(x, y); return; }
        if (!_view.Open) { OpenHere(); return; }
        _down = _view.Pressed = _view.HitTest(x, y);
        _dirty = true;
        _downAt = p;
        HoldRow(x, y);
        if (_down.What == Do.None) return;
        if (_down.What is Do.Type or Do.Town or Do.Query or Do.Remind or Do.ToolType or Do.SnipName or Do.SnipText) { StartTyping(_down, x, y); _down = _view.Pressed = default; return; }
        SetCapture(_hwnd);
        if (_down.What is Do.Volume or Do.Brightness) HoldLevel(x); else if (_down.What == Do.Held) _view.DragStart(_down.Which, x, y); else if (_down.What == Do.AppVolume) HoldApp(_down.Which, x); else if (_down.What == Do.SongVolume) SetSong(x); else if (_down.What == Do.Slide) Slide(x); else if (_down.What == Do.WallSlide) _view.WallHold(x); else if (_down.What == Do.Ruler) _view.RulerHold(x);
    }

    /// <summary>A pop-up was clicked.</summary>
    void Answer(Alert alert)
    {
        if (alert.Lands is { } lands) Lander.Go(lands, () => Later(() => Start(alert.Open)));
        else if (alert.Open == UpdateLink) GetUpdate();
        else if (alert.Open == "undo:") Undone();
        else if (alert.Open == "awaited:") Start(PageOf(_awaits));
        else if (alert.Open == "discord:") Open(Page.Discord, 4);
        else if (alert.Open == "news:") Tour(true);
        else if (alert.Open == "here:") { Open(Page.Settings, 6); _view.ShowRow("Only in the notch"); }
        else if (alert.Open == "here on:") Change(Settings.Find("Only in the notch"), 1);
        else if (alert.Open == "limits:") { if (ClaudeLimits(true) is { } wrong) Trouble(wrong); else _view.Say("Shows after Claude Code's next answer", false, 5); }
        else if (alert.Open.StartsWith("session:")) { Open(Page.Claude, 4); if (_view.Sessions.FirstOrDefault(s => "session:" + s.Id == alert.Open) is { Doing: Doing.Done, Line.Length: > 12 } s) _view.ReadingId = s.Id; }
        else if (alert.Open == "reminder:") { _view.TimerMode = 2; Open(Page.Timer, 4); }
        else if (alert.Open == "copied:") Open(settings.CopyBar ? Page.Copy : StartPage, 4);
        else if (alert.Open == "answer:") Open(Page.Find, 4);
        else if (alert.Open == "") Open(Page.Calendar, 1.5);
        else if (alert.Icon is "down" or "record") ShowInFolder(alert.Open);
        else Start(alert.Open);
    }

    void Released(Pt p)
    {
        var (x, y) = InView(p);
        if (LeaveRow(x, y)) { _down = _view.Pressed = default; _dirty = true; return; }
        var down = _down;
        _down = _view.Pressed = default;
        _dirty = true;
        if (down.What == Do.None) return;
        ReleaseCapture();
        if (down.What == Do.Slide) { Slid(down.Which); return; }
        if (down.What == Do.WallSlide) { _view.WallDrop(); return; }
        if (down.What == Do.Ruler) { _view.RulerDrop(); return; }
        if (down.What is Do.Volume or Do.Brightness) { LeaveLevel(down.What, x); return; }
        if (down.What == Do.Held) { _view.DragEnd(); settings.Save(); return; }
        if (down.What is Do.AppVolume or Do.SongVolume || _view.HitTest(x, y) != down) return;
        Act(down, x);
        _dirty = true;
    }

    void SetVolume(double level)
    {
        _view.Volume = (level, false);
        _sound.Set(level);
        _sound.Mute(false);
        _dirty = true;
    }

    void Act(Hot hot, double x)
    {
        int n = hot.Which;
        switch (hot.What)
        {
#if WINDOWS
            case Do.Previous: _music.Previous(); break;
            case Do.Next: _music.Next(); break;
            case Do.Play: _music.Toggle(); break;
            case Do.Seek: _music.Seek(_view.SeekTo(x)); break;
            // It shows at once, and what the player says about it a moment later counts.
            case Do.Shuffle: if (_view.Track is { Shuffle: { } mixed } a) { _view.Track = a with { Shuffle = !mixed }; _music.Shuffle(!mixed); } break;
            case Do.Repeat: if (_view.Track is { Repeat: { } again } b) { _view.Track = b with { Repeat = (again + 1) % 3 }; _music.Repeat((again + 1) % 3); } break;
            case Do.Singer: if (_view.NextSinger is { } singer) _music.Choose(singer.Id); break;
#endif
            case Do.Weather: StopTyping(); _view.GoWeather(n == 1); break;
            case Do.Unlink: Disconnect(n); break;
            case Do.Pipette: PickColor(own: true, desk: n == 1); break;
            case Do.MuteMic: if (_view.InUse.Mic != null || _view.MicMuted) MuteMic(); break;
            case Do.HeardAway: _view.PutAwayHeard(); break;
            case Do.Join: if (_view.Next is { Link: not "" } m) { Close(); Start(m.Link); } break;
            case Do.Agenda: if (n == 0) SetAgenda(""); else Connect(n == 1 && _google != null ? Connects.Google : Connects.Address); break;
            case Do.Help: Close(); Start("ms-settings:privacy-webcam"); break;
            case Do.Key: if (n == 1) Connect(Connects.Key); else SetKey(""); break;
            case Do.Mail: if (n == 2) { Tuck(false); ShowSettings(); } break;
            case Do.Guide:
                if (n == 0) _view.Go(Page.Home);
                else if (_view.Connecting == Connects.Google) SignIn(); else Await(_view.Connecting == Connects.Key ? Do.Key : Do.Agenda);
                break;
            case Do.Locate:
                if (n == 0) { StopTyping(); Locate(); }
                else if (_view.Typing == _view.Town) StopTyping();
                else if (!_view.Locating) { _view.TownTrouble = ""; (_townAsked, _weatherMissed) = (true, 0); _weatherAt = _pollAt = 0; }
                break;
            case Do.Lyrics: settings.Lyrics = !settings.Lyrics; settings.Save(); ReadLyrics(); Did(settings.Lyrics ? "Lyrics are on" : "Lyrics are off"); break;
            case Do.Found: _view.Chosen = n; Enter(); break;
            case Do.NewQuestion: Forget(); GetReady(); break;
            case Do.StopAnswer: _asking1?.Cancel(); break;
            case Do.CopyAnswer: if (_copies.Put(_view.Answer, _hwnd)) { Close(); _view.Say("Copied"); } break;
            case Do.Group: StopTyping(); _view.GoGroup(n); break;
            case Do.Month: _view.TurnMonth(n); break;
            case Do.Today: _view.TurnMonth(0); break;
            case Do.Session: _view.ReadingId = n >= 0 && n < _view.Sessions.Count ? _view.Sessions[n].Id : null; break;
            case >= Do.SnipUse and <= Do.SnipFromClip: ActSnippet(hot); break;
            case Do.CopyNote: if (_copies.Put(_view.NoteText.Text, _hwnd)) { Close(); _view.Say("Copied"); } break;
            case Do.ClearNote: _view.TakeNote(); SaveNote(); break;
            case Do.Awake: _view.Awake = !_view.Awake; StayUp(); Did(_view.Awake ? "Staying awake" : "May sleep again"); break;
            case Do.Glance: StopTyping(); _view.FollowCard(n); _loadAt = 0; _pollAt = 0; break;
            case Do.Page: StopTyping(); _view.Go(_view.Behind((Page)n)); _loadAt = 0; _pollAt = 0; if (_view.Page == Page.Find) GetReady(); else if (_view.Page == Page.Desktop) ReadDesktop(); break;
            case Do.Clip:
                if (!_copies.Use(n, _hwnd)) break;
                Close();
                if (settings.PasteOnClick) Paste(); else _view.Say("Copied");
                break;
            case Do.Pin: _copies.Pin(n); _view.Clips = _copies.Clips; Did("Pin saved"); break;
            case Do.Forget: _view.CanUndo(Page.Copy, _copies.Forget(n)); _view.Clips = _copies.Clips; break;
            case Do.ClearClips: _view.CanUndo(Page.Copy, _copies.Clear()); _view.Clips = _copies.Clips; break;
            case Do.File: if (n < _view.Files.Count) Start(_view.Files[n].Path); break;
            case Do.Unshelve: _view.TakeFiles(n); settings.Save(); LoadFiles(); break;
            case Do.ClearShelf: _view.TakeFiles(null); settings.Save(); LoadFiles(); break;
            case Do.Preset: _view.Timer.Length = TimeSpan.FromMinutes(NotchView.Presets[n % NotchView.PresetStarts]); if (n >= NotchView.PresetStarts) _view.Timer.Start(DateTime.UtcNow); break;
            case Do.StartTimer: if (_view.Timer.Running) _view.Timer.Pause(DateTime.UtcNow); else _view.Timer.Start(DateTime.UtcNow); break;
            case Do.ResetTimer: _view.Timer.Reset(); _held = 0; if (settings.FocusLent) { settings.FocusBack(); settings.Save(); } break;
            case Do.LapGo: if (_view.FocusLap.Running) _view.FocusLap.Pause(DateTime.UtcNow); else _view.FocusLap.Start(DateTime.UtcNow); break;
            case Do.LapLess: case Do.LapMore: _view.LapStep(hot.What == Do.LapMore ? 1 : -1, DateTime.UtcNow); break;
            case Do.Mode: StopTyping(); _view.TimerMode = n; break;
            case Do.StartWatch: if (_view.Watch.Running) _view.Watch.Pause(DateTime.UtcNow); else _view.Watch.Start(DateTime.UtcNow); break;
            case Do.Round: if (_view.Watch.Running) _view.Watch.Round(DateTime.UtcNow); else _view.Watch.Reset(); break;
            case Do.RemindIn: _view.RemindIn = n; break;
            case Do.AddReminder: AddReminder(); break;
            case Do.TickOff: if (_view.TakeReminder(n)) { settings.Save(); Did("Reminder done"); } break;
            case Do.Mirror: _view.Go(Page.Mirror); _holdUntil = Now + 20; break; // the eyes are on the picture, not on the pointer
            case Do.Back: _view.Go(Page.Quick); _holdUntil = 0; break;
            case Do.SongMute: MuteSong(); break;
            case Do.Mixer: if (!_view.GrowApps()) _view.Go(Page.Mixer); ReadApps(); break;
            case Do.Apps: _view.AppsOpen = false; break;
            case Do.Undo: Undone(); break;
            case Do.Toast: _view.DropToast(n); break;
            case Do.Discord: ActDiscord(n); if (n == NotchView.VoicePage) FindFaces(); break;
            case Do.AppMute: MuteApp(n); break;
            case Do.Words: GrabText(); break;
            case Do.Tape: Record(); break;
            case Do.Color: PickColor(); break;
            case Do.Desktop: StopTyping(); ShowDesktop(); Close(); break;
            case Do.DeskPart: _view.DeskPart = n; break;
            case Do.DeskStyle: ChooseDesk(n); break;
            case Do.DeskMove: MoveDesk(); break;
            case Do.WidgetPick: PickWidget(n); break;
            case Do.WidgetLock: LockWidgets(); break;
            case Do.WidgetStyle: StyleWidget(n); break;
            case Do.WidgetFilter: _view.WidgetGroup = n; break;
            case Do.PinPage: PinPage((Page)n); break;
                        case Do.Wall: Hang(n, false); break;
            case Do.WallAlive: Hang(n, true); break;
            case Do.WallKind: _view.WallKind = n; ReadKind(n); break;
            case Do.WallLook: _view.WallLook = n; ReadLarge(); break;
            case Do.OwnWall: AskPicture(); break;
            case Do.OldWall: PutBack(); break;
            case Do.WallFilm: AskFilm(); break;
            case Do.Part: _view.ControlsPart = n; _loadAt = 0; break;
            case Do.PowerMode: SetPowerMode(n); break;
            case Do.Boost: SwitchBoost(); break;
            case Do.Links: ShowLinks(n); break;
            case Do.Network: JoinNetwork(n); break;
            case Do.Focus: SwitchFocus(); break;
            case Do.Arrange: _view.Arranging = !_view.Arranging; if (!_view.Arranging) settings.Save(); break;
            case Do.TakeOut: _view.Take(n); settings.Save(); break;
            case Do.PutIn: _view.Put(n); settings.Save(); break;
            case Do.SendAll: SendAll(); break;
            case Do.ZipAll: ZipAll(); break;
            case Do.TrayPart: StopTyping(); _view.Go(NotchView.InTray[n]); break;
            case Do.Phone: SendToPhone(n); break;
            case Do.EndPhone: EndPhone(); break;
            case Do.Wifi: SwitchRadio(false); break;
            case Do.Bluetooth: SwitchRadio(true); break;
            case Do.Mute: _sound.Mute(!_view.Volume.Muted); break;
            case Do.Screenshot: Close(); Start("ms-screenclip:"); break;
            case Do.Talk: TalkAct(n); break;
            case Do.Lock: Close(); LockWorkStation(); break;
            case Do.Dark: Did((_view.Dark = SwitchDark()) ? "Dark mode is on" : "Light mode is on"); break;
            case Do.Welcome: StopTyping(); SetupGo(n); break;
            case Do.Tour: TourStep(n); break;
            case Do.Permit: Permit(n); break;
            case Do.Connect:
                settings.ClaudeAsked = true;
                Link(n == 1);
                if (n == 0) _view.Go(Page.Home);
                break;
            case Do.Limits: if (ClaudeLimits(true) is { } wrong) Trouble(wrong); else Did("Claude limits are on"); break;
            case Do.Allow: _answer?.TrySetResult("allow"); break;
            case Do.Deny: _answer?.TrySetResult("deny"); break;
            case Do.Later: _answer?.TrySetResult(""); break;
            case Do.Update: GetUpdate(); break;
            case Do.LookPick or Do.LookSave or Do.LookBack: ActLooks(hot); break;
            case Do.Window: ActWindow(n); break;
            case Do.Setting: Change(n / 10, n % 10); break;
            case Do.Tool or Do.ToolType: ActTools(hot); break;
            case Do.Calc: ActCalc(n); break;
            case Do.Voice: ActVoice(n); break;
            case Do.Speed: ActSpeed(n); break;
        }
    }

    /// <summary>A slider follows the pointer. The size waits until it's let go, because the slider itself would run away otherwise.</summary>
    void Slide(double x)
    {
        _view.SlideTo(_down.Which, x);
        _dirty = true;
    }

    void Slid(int row)
    {
        _view.SlideEnd();
        if (settings.ToneVolume != _toneVolume) { Tones(); Chime.Try(settings.Tone); }
        settings.Save();
        Place(true);
        Did("Saved", row);
    }

    void Change(int row, int value)
    {
        _view.SetupTrouble = "";
        // Switching the clock off takes it off the desktop, which the lock is there to stop.
        if (Settings.Rows[row].Label == "Clock on the desktop" && value == 0 && settings.Desk && settings.WidgetsLocked) { Did("Widgets are locked", Row("Lock widgets")); return; }
        bool fine = true, alerts = settings.Alerts, claude = settings.ClaudeCode, limits = settings.ClaudeLimits, degrees = settings.Fahrenheit;
        int tone = settings.Tone, place = settings.Place;
        if (Settings.Rows[row] is { Group: "Fonts", Swatches: null } or { Label: "Temperature" } && Settings.Rows[row].Get(settings) != value) _view.Melt();
        Settings.Rows[row].Set(settings, value);
        if (settings.ClaudeCode != claude) { settings.ClaudeAsked = true; Link(settings.ClaudeCode); }
        if (settings.ClaudeLimits != limits)
        {
            if (ClaudeLimits(settings.ClaudeLimits) is { } problem) { Trouble(problem); fine = false; }
        }
        if (settings.Tone != tone) { Tones(); Chime.Try(settings.Tone); }
        // It flows away from under the pointer, and stays open so that another place can be tried.
        if (settings.Place != place) _holdUntil = Now + 2.5;
        // The setup asks for them on a screen of its own.
        if (settings.Alerts != alerts && !(_view.Open && _view.Page == Page.Welcome)) AskForAlerts();
        if (settings.Tray) _tray.Show(); else _tray.Hide();
        if (settings.Lyrics && _view.Sung == null) ReadLyrics();
        if (settings.Fahrenheit != degrees) _weatherAt = 0;
        if (!settings.Codex) { NoLimits("Codex"); _claude.Forget("Codex"); _view.Sessions = _claude.Sessions(DateTime.UtcNow); }
        settings.Save();
        if (Settings.Rows[row].Group == "Cursor") PointersSoon();
        Place(true);
        Keys();
        _pollAt = 0;
        if (!settings.CopyBar) { _copies.Clear(); _view.Clips = _copies.Clips; }
        // These two only know after a moment whether it worked, and say so then.
        if (fine && settings.ClaudeCode == claude && (settings.Alerts == alerts || !settings.Alerts)) Did("Saved", row);
    }

    bool _pageKeys, _micKeys, _openKeys, _wordKeys, _colorKeys, _tapeKeys;

    void Keys()
    {
        if (settings.PageKeys != _pageKeys)
        {
            _pageKeys = settings.PageKeys;
            for (int i = 0; i < NotchView.Keyed.Length; i++) if (_pageKeys) RegisterHotKey(_hwnd, 10 + i, 0x1 | 0x2 | 0x4000, (uint)('0' + (i + 1) % 10)); else UnregisterHotKey(_hwnd, 10 + i);
        }
        if (settings.OpenKeys != _openKeys)
        {
            _openKeys = settings.OpenKeys;
            foreach (var (id, key) in new[] { (3, 'N'), (4, 'H'), (5, 'K'), (40, 'G') }) if (!_openKeys) UnregisterHotKey(_hwnd, id); else if (!Letters(key)) RegisterHotKey(_hwnd, id, 0x1 | 0x2 | 0x4000, key);
        }
        if (settings.MicKeys != _micKeys) { _micKeys = settings.MicKeys; if (_micKeys) RegisterHotKey(_hwnd, 2, 0x1 | 0x2 | 0x4000, 'M'); else UnregisterHotKey(_hwnd, 2); }
        if (settings.WordKeys != _wordKeys)
        {
            _wordKeys = settings.WordKeys;
            // On some keyboards these keys together write a letter.
            if (!_wordKeys) UnregisterHotKey(_hwnd, 6); else if (!Letters('T')) RegisterHotKey(_hwnd, 6, 0x1 | 0x2 | 0x4000, 'T');
        }
        void Key(ref bool had, bool want, int id, char key)
        {
            if (want == had) return;
            had = want;
            if (!want) UnregisterHotKey(_hwnd, id); else if (!Letters(key)) RegisterHotKey(_hwnd, id, 0x1 | 0x2 | 0x4000, key);
        }
        // The way out has to be there on every keyboard. Where these keys write a letter, Shift goes with them.
        if (settings.Dock != _dockKeys) { _dockKeys = settings.Dock; if (_dockKeys) RegisterHotKey(_hwnd, 9, 0x1 | 0x2 | 0x4000 | (Letters('D') ? 0x4u : 0), 'D'); else UnregisterHotKey(_hwnd, 9); _dockFresh = true; }
        Key(ref _colorKeys, settings.ColorKeys, 7, 'C');
        Key(ref _tapeKeys, settings.TapeKeys, 8, 'R');
        TalkKeys();
        bool want = settings.CopyBar && settings.CopyKeys && _talkKey != 2;
        if (want == _hotkey) return;
        if (want) _hotkey = RegisterHotKey(_hwnd, 1, 0x1 | 0x2 | 0x4000, 'V'); // Ctrl+Alt, no repeat
        else { UnregisterHotKey(_hwnd, 1); _hotkey = false; }
    }

    /// <summary>Presses Ctrl+V in the window that has been active all along.</summary>
    static void Paste()
    {
        var keys = new List<Input>();
        void Key(ushort k, bool up) => keys.Add(new Input { Type = 1, Key = k, Flags = up ? 2u : 0 });
        // Alt or Shift may still be down from a shortcut.
        foreach (ushort k in new ushort[] { 0x12, 0x10 }) if ((GetAsyncKeyState(k) & 0x8000) != 0) Key(k, true);
        Key(0x11, false); Key(0x56, false); Key(0x56, true); Key(0x11, true);
        SendInput((uint)keys.Count, [.. keys], Marshal.SizeOf<Input>());
    }

    static void Start(string what)
    {
        try { Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose(); }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException) { MessageBeep(0x30); }
    }

    static void ShowInFolder(string path)
    {
        try { Process.Start("explorer.exe", $"/select,\"{path}\"")?.Dispose(); }
        catch (Win32Exception) { MessageBeep(0x30); }
    }

    /// <summary>Whether apps are dark now, however that came about.</summary>
    static bool IsDark()
    {
        using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return k?.GetValue("AppsUseLightTheme") is 0;
    }

    static bool SwitchDark()
    {
        using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        int light = k.GetValue("AppsUseLightTheme") is 0 ? 1 : 0;
        k.SetValue("AppsUseLightTheme", light);
        k.SetValue("SystemUsesLightTheme", light);
        // Told from another thread, because every open app is asked in turn.
        Task.Run(() => SendMessageTimeoutW(0xFFFF, 0x1A, 0, "ImmersiveColorSet", 2, 200, out _));
        return light == 0;
    }

    // ---- Claude Code ----

    static string Exe => Path.Combine(AppContext.BaseDirectory, "FaceUnlockNotch.exe");

    readonly object _links = new();
    int _linked;

    void Link(bool on)
    {
        bool was = !on;
        settings.ClaudeCode = on;
        if (!on) { _claude.Forget("Claude"); _view.Sessions = _claude.Sessions(DateTime.UtcNow); }
        // It asks Claude Code for its version first, which takes a second.
        int mine = Interlocked.Increment(ref _linked);
        Task.Run(() =>
        {
            string? problem;
            // One after the other, and only the last choice counts.
            lock (_links) { if (mine != Volatile.Read(ref _linked)) return; problem = Claude.Connect(on, Exe); }
            Later(() =>
            {
                if (mine != _linked) return;
                if (problem != null) settings.ClaudeCode = was;
                settings.Save();
                // The limits come along. What goes wrong with them shouldn't stop the rest.
                if (problem == null) { ClaudeLimits(on); Did(on ? "Claude Code connected" : "Claude Code disconnected", Row("Claude Code")); } else Trouble(problem);
            });
        });
    }

    void ClaudeSaid(ClaudeEvent e)
    {
        if (e.Event == Claude.LimitsEvent)
        {
            if (settings.ClaudeLimits && JsonSerializer.Deserialize<Limits>(e.Detail) is { } l) { Used(l); _dirty = true; }
            return;
        }
        if (e.Agent == "Codex" ? !settings.Codex : !settings.ClaudeCode) return;
        bool asked = _view.Sessions.Any(s => s.Id == e.Session && s.Doing == Doing.Asking);
        var done = _claude.Feed(e);
        _view.Sessions = _claude.Sessions(DateTime.UtcNow);
        // Requests open the notch by themselves. Anything else that waits for an answer gets a pop-up.
        if (!asked && (e.Tool is "AskUserQuestion" or "ExitPlanMode" || !settings.ClaudeAnswers) && _view.Sessions.FirstOrDefault(s => s.Id == e.Session && s.Doing == Doing.Asking) is { } waits)
            Tell(waits, $"{waits.Agent} needs you in {waits.Project}", "spark");
        // What was already finished when the notch started is no news.
        if (done == null || DateTime.UtcNow - done.At > TimeSpan.FromSeconds(20)) return;
        bool bad = done.Doing == Doing.Failed;
        if (bad) _view.Sigh(); else _view.Cheer();
        if (settings.DoneSound && !_view.Quiet) Chime.Went(settings.Tone, !bad);
        Tell(done, bad ? $"{done.Agent} failed in {done.Project}" : $"{done.Agent} is done with {done.Project}", bad ? "x" : "tick");
    }

    /// <summary>A pop-up in the colour of how it went. A click opens the whole answer.</summary>
    void Tell(ClaudeSession s, string title, string icon) => Show(new("", title, s.Line, "session:" + s.Id, null, icon, Tone: _view.Tone(s.Doing)), 6);

    /// <summary>One request at a time. The others wait their turn, for as long as Claude Code waits for them.</summary>
    readonly SemaphoreSlim _asking = new(1);

    async Task<string> AskHere(ClaudeEvent e, CancellationToken gone)
    {
        // These need more than a yes or no.
        if (!settings.ClaudeCode || !settings.ClaudeAnswers || e.Tool is "AskUserQuestion" or "ExitPlanMode") return "";
        using var end = CancellationTokenSource.CreateLinkedTokenSource(gone);
        end.CancelAfter(TimeSpan.FromSeconds(Claude.AskSeconds));
        try { await _asking.WaitAsync(end.Token); } catch (OperationCanceledException) { return ""; }
        try
        {
            var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stop = end.Token.Register(() => answer.TrySetResult(""));
            Later(() =>
            {
                if (_locked || _view.Hidden) { answer.TrySetResult(""); return; }
                _answer = answer;
                _view.Ask = new(e.Session, e.Project, ClaudeState.Wants(e.Tool), e.Detail);
                Open(Page.Claude);
            });
            var said = await answer.Task;
            Later(() =>
            {
                if (_answer != answer) return;
                _answer = null;
                _view.Ask = null;
                if (said != "") _claude.Answered(e.Session, said == "allow");
                _view.Sessions = _claude.Sessions(DateTime.UtcNow);
                _holdUntil = Now + 0.6;
            });
            return said;
        }
        finally { _asking.Release(); }
    }

    // ---- files, sound and music ----

    void AddFiles(string[] paths)
    {
        foreach (var p in paths)
        {
            settings.Files.RemoveAll(f => f.Equals(p, StringComparison.OrdinalIgnoreCase));
            settings.Files.Insert(0, p);
        }
        if (settings.Files.Count > 30) settings.Files.RemoveRange(30, settings.Files.Count - 30);
        settings.Save();
        _view.ScrollToStart(Page.Shelf);
        LoadFiles();
        Open(Page.Shelf, 1.5);
    }

    readonly Dictionary<string, string> _sizes = [];

    void LoadFiles()
    {
        void Show() { _view.Files = [.. settings.Files.Select(f => new ShelfFile(f, _icons.GetValueOrDefault(f)) { More = _sizes.GetValueOrDefault(f, "") })]; _dirty = true; }
        Show();
        var missing = settings.Files.Where(f => !_icons.ContainsKey(f)).ToArray();
        if (missing.Length == 0) return;
        foreach (var f in missing) _icons[f] = null;
        // Previews can be slow, such as on a network drive.
        Task.Run(() =>
        {
            foreach (var f in missing)
            {
                var (icon, size) = (ShelfIcons.Load(f), SizeOf(f));
                if (icon != null || size != "") Later(() => { (_icons[f], _sizes[f]) = (icon, size); Show(); });
            }
        });
    }

    static string SizeOf(string path)
    {
        try
        {
            if (Directory.Exists(path)) return Directory.EnumerateFileSystemEntries(path).Take(1000).Count() is var n && n == 1 ? "1 item" : n == 1000 ? "Over 1000 items" : n + " items";
            return Converter.Size(new FileInfo(path).Length);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return ""; }
    }

    void VolumeChanged(double level, bool muted)
    {
        bool same = Math.Abs(level - _view.Volume.Level) < 0.002 && muted == _view.Volume.Muted;
        _view.Volume = (level, muted);
        // Windows makes its pop-up at the first change, so it is looked for right now and again in a moment.
        FollowFlyout();
        _flyoutAt = 0;
        if (!settings.VolumePopup || same || _view.Open) return;
        if (settings.LevelBar == 0) _view.NoteVolume(); else ShowLevel(false, level, muted);
    }

    /// <param name="one">The device that has just come or gone, if any.</param>
    void GadgetsChanged(IReadOnlyList<Gadget> all, Gadget? one, bool came)
    {
        _view.Gadgets = all;
        if (_view.Leaving != "" && all.All(d => d.Name != _view.Leaving)) { Did(_view.Leaving + " disconnected"); _view.Leaving = ""; one = null; _dirty = true; }
        if (!settings.GadgetPopup || _view.Open || _locked || _view.Quiet) return;
        if (one != null) { _view.NoteGadget(one, came); return; }
        // Once per device, until it has been charged again.
        foreach (var d in all)
            if (d.Battery is > 25) _lowGadgets.Remove(d.Name);
            else if (d.Battery is <= 15 && _lowGadgets.Add(d.Name)) _view.NoteGadget(d, true);
    }
    readonly HashSet<string> _lowGadgets = [];

    void Disconnect(int which)
    {
        if (which >= _view.Gadgets.Count || _view.Leaving != "" || _view.Gadgets[which] is not { Address: not "" } d) return;
        _view.Leaving = d.Name;
        Task.Run(async () =>
        {
            bool asked = Unlink.Go(d.Address);
            // Windows tells when it's gone, which can take a few seconds.
            if (asked) await Task.Delay(8000);
            Later(() => { if (_view.Leaving != d.Name) return; _view.Leaving = ""; Trouble($"Windows didn't disconnect {d.Name}"); });
        });
    }

    void SongChanged(Track? t)
    {
        var name = t == null ? null : t.Artist == "" ? t.Title : t.Title + ", " + t.Artist;
        if (settings is { Music: true, SongNames: true } && t is { Playing: true } && name != _song && _song != null && !_view.Open && !_view.Quiet) _view.Note(name!);
        if (t is { Playing: true } || _song == null) _song = name ?? _song;
        _view.Hear(t, DateTime.UtcNow);
        _view.Track = t;
        ReadLyrics();
    }
}
