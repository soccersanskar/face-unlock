using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The settings in a window of their own: pages at the left, rows at the right, search on top. It's a notch view of its own that
/// is never a notch, so that everything moves, answers and is drawn the same way. What the rows do is in Settings, what the pages are is in SettingsPages.cs.
/// </summary>
public sealed partial class NotchView
{
    public const float WindowWide = 1000, WindowHigh = 720, WindowLeast = 620;
    const float SideW = 228, WinL = 262, WinR = 966, WinIn = 18, WinTop = 69;
    static readonly SKColor WinPaper = new(0x14, 0x14, 0x18), CardInk = new(0x1E, 0x1E, 0x23), On = new(0x34, 0xC7, 0x59);

    bool _windowed;
    /// <summary>As high as fits the screen.</summary>
    public float WindowTall { get; set; } = WindowHigh;
    /// <summary>What hangs on the desktop, for the preview.</summary>
    public SKImage? Backdrop { get; set; }
    /// <summary>What is behind the side of the window, prepared for the surface.</summary>
    public object? SideBehind { get; set; }
    /// <summary>How wide the side with the pages is.</summary>
    public const float SideWide = SideW;
    /// <summary>Where the window's upper left corner is on that picture, in points.</summary>
    public SKPoint SideAt { get; set; }
    public (SKColor First, SKColor Second) SideTones { get; set; }

    public static NotchView ForSettings(Settings settings) => new() { Settings = settings, _windowed = true };

    string _winPage = "Look";
    /// <summary>The page that shows, by the name it has at the left.</summary>
    public string WindowPage => _winPage;
    public Editor Seek { get; } = new(false, 40);
    public Editor LookName { get; } = new(false, 24);
    double _winScroll, _winTo, _winRoom;
    float _winFrom = WinTop;
    int _winFound = -1, _winMode;
    double _winFoundAt = -100;
    string _toast = "";
    bool _toastBad;
    double _toastAt = -100, _toastFor = 2.6;

    bool Seeking => Seek.Text.Trim() != "";
    /// <summary>The field that is being typed in.</summary>
    public Editor? WindowTyping => Seek.Focused ? Seek : Town.Focused ? Town : LookName.Focused ? LookName : CountDay.Focused ? CountDay : WidgetSeek.Focused ? WidgetSeek : StockName.Focused ? StockName : DockSeek.Focused ? DockSeek : MailName.Focused ? MailName : PersonName.Focused ? PersonName : null;
    /// <summary>A town that was typed, once its field was left.</summary>
    public string? TownTyped { get; set; }

    // ---- what it follows ----

    /// <summary>What the notch knows, and the rows show.</summary>
    public void Follow(NotchView of)
    {
        (Track, Power, Clock, Weather, Gadgets, Meetings) = (of.Track, of.Power, of.Clock, of.Weather, of.Gadgets, of.Meetings);
        (CanAsk, Awaited, SigningIn, SignsIn, AgendaState) = (of.CanAsk, of.Awaited, of.SigningIn, of.SignsIn, of.AgendaState);
        (DockReadings, DockSeen) = (of.DockReadings, of.DockSeen);
        MailState = of.MailState;
        if (!MailName.Focused && Settings.MailAddress != "") MailName.Text = Settings.MailAddress;
        (TownTrouble, Locating, Newer, Walls, OwnWall, OldLook, Hanging, Loaded) = (of.TownTrouble, of.Locating, of.Newer, of.Walls, of.OwnWall, of.OldLook, of.Hanging, of.Loaded);
        Calm = of.Calm;
        if (!Town.Focused && Town.Text != Settings.Town) Town.Text = Settings.Town;
    }

    /// <summary>Everything that shows, in one number. As long as it stays the same, nothing has to be drawn.</summary>
    public int WindowLooks()
    {
        var h = new HashCode();
        foreach (var row in Settings.Rows) h.Add(row.Get(Settings));
        h.Add(HashCode.Combine(CanAsk, Awaited, SigningIn, AgendaState, TownTrouble, Locating, Newer, Hanging));
        h.Add(HashCode.Combine(MailName.Text, MailState, Settings.MailAddress));
        h.Add(HashCode.Combine(Loaded, Town.Text, Settings.TownName, Settings.HereName, Settings.Here, Settings.Agenda, Settings.Wall, Settings.WallBefore));
        h.Add(HashCode.Combine(Weather, OwnWall, OldLook, Backdrop, HashCode.Combine(SideBehind, SideAt), SideTones, Track?.Title, Track?.Art));
        h.Add(HashCode.Combine(Clock.Minute, Settings.Seconds == 2 || Settings.Seconds == 1 && _winMode == 1 ? Clock.Second : 0, Power, Calm, Settings.ScreensHere.Length, Settings.LookBefore, Settings.Looks.Count, Settings.DeskStyle));
        h.Add(HashCode.Combine(Settings.People.Count, PersonName.Text, PersonName.Focused));
        // The widgets' page shows each of them as it is right now.
        foreach (var w in Settings.Widgets) h.Add(w);
        h.Add(WallResting);
        if (_winPage == "Widgets") { foreach (var kind in WidgetKinds) h.Add(WidgetLooks(new Widget("", kind, 0, 0, 0), Clock)); h.Add(CountDay.Text); h.Add(CountDay.Caret); h.Add(_countWrong); h.Add(WidgetSeek.Text); h.Add(WidgetSeek.Caret); h.Add(StockName.Text); h.Add(StockName.Caret); foreach (var s in Settings.Stocks) h.Add(s); h.Add(Settings.StockKey); h.Add(WidgetGroup); h.Add(Styled); }
        h.Add(FaceNow);
        if (_winPage == "Permissions") foreach (var p in Permits) h.Add(p);
        h.Add(LibraryLooks());
        foreach (var tone in Settings.WallTones) h.Add(tone);
        h.Add(Settings.GlassColor); h.Add(Settings.GlassOwn); h.Add(Surfaces.WallpaperTurn);
        foreach (var w in Walls) h.Add(w != null);
        if (WindowTyping != null) h.Add(Clock.Millisecond >= 500);
        if (_toast != "") h.Add(_time < _toastAt + _toastFor);
        return h.ToHashCode();
    }

    /// <summary>Whether the next picture will be another one by itself.</summary>
    public bool WindowMoving => _plays && _time - _playedAt >= PlayStep || _fading || StopBreathes || _time - _markAt < MarkSeconds + 0.1 || _winAt.X < 1 || _time - _winFoundAt < 2 || _toast != "" && _time - _toastAt < 0.5 || !Seeking && Shows(_winPage) && _sample is { RestMusic: false, Until: < 3 };

    /// <summary>In how many seconds a small moving picture wants its next frame.</summary>
    public double PlayIn => _plays ? Math.Max(0, _playedAt + PlayStep - _time) : double.PositiveInfinity;

    /// <summary>A short word at the bottom of the window.</summary>
    public void WindowSay(string words, bool bad = false) => (_toast, _toastBad, _toastAt, _toastFor) = (words, bad, _time, bad ? 5 : 2.6);

    // ---- going somewhere ----

    public void GoWindow(string page)
    {
        // Parts of a page now, which still go by their names.
        var bring = page == "Looks" ? "look save" : page == "Desktop clock" ? $"row {Settings.Find("Clock on the desktop")}" : "";
        bool controls = page == "Controls";
        if (controls) bring = "arrange";
        page = page == "Looks" ? "Look" : page == "Desktop clock" ? "Widgets" : controls ? "Notch" : page;
        if (page != _winPage && Shows(page)) _winMode = page switch { "Notifications" => 2, "Look" when Shows(_winPage) => _winMode, _ => 0 };
        if (controls) _winMode = 1;
        LeaveFields();
        Seek.Text = "";
        if (page != _winPage) { LeaveWinPage(page); _aliveTab = false; }
        (_winPage, _winFound, _bringKey) = (page, -1, bring);
        _libThere = false;
        LibraryCancel();
        _fading = true;
    }

    /// <summary>Goes to a setting, and lights it up.</summary>
    public void ShowInWindow(int row)
    {
        if (row < 0 || row >= Settings.Rows.Length) return;
        GoWindow(PageOf(row));
        // The settings for movement are in the Animated section of the wallpapers.
        if (PageOf(row) == "Wallpaper") _aliveTab = Movement(Settings.Rows[row]);
        (_winFound, _winFoundAt, _winBring) = (row, _time, true);
    }
    bool _winBring;
    string _bringKey = "";

    /// <summary>The group of the old page, for whoever still asks for that one.</summary>
    public void ShowInWindow(string group)
    {
        int row = Array.FindIndex(Settings.Rows, r => r.Group == group);
        if (row >= 0) GoWindow(PageOf(row));
    }

    /// <summary>The setting somebody wants to be shown.</summary>
    public string RowAsked { get; set; } = "";
    /// <summary>The setting with a fresh tick, or -1.</summary>
    public int JustMarked => _time - _markAt < 0.5 ? _markRow : -1;

    /// <summary>Lets go of what takes room, when the window closes.</summary>
    public void FreeWindow()
    {
        EndPlaying(all: true);
        _past.Clear();
        _known = null;
        _sidePicture?.Dispose();
        _sideWas?.Dispose();
        _sidePicture = _sideWas = null;
        _winOld?.Dispose();
        _winOld = null;
        foreach (var small in _smalls.Values) small.Dispose();
        _smalls.Clear();
        foreach (var kept in _pasted.Values) kept.Made.Dispose();
        _pasted.Clear();
    }

    public void LeaveField() => LeaveFields();
    void LeaveFields()
    {
        if (Town.Focused) { TownTyped = Town.Text.Trim(); Town.Focused = false; }
        MailName.Focused = Seek.Focused = LookName.Focused = CountDay.Focused = WidgetSeek.Focused = StockName.Focused = DockSeek.Focused = PersonName.Focused = false;
    }

    // ---- moving ----

    public void StepWindow(double dt)
    {
        _dt = dt;
        _time += dt;
        _moved += dt;
        Wear();
        _still.Step(dt);
        _fading = _still.Moving;
        if (Calm) _winAt = new(1); else _winAt.Step(1, dt, Paging.K, Paging.C, 0.004);
        StepLook(dt);
        _placed = true;
        foreach (var turn in _turns.Values) turn.In = Fade(turn.In, 1, dt, 14);
        StepButtons(Pointer is { } p ? WindowHit(p.X, p.Y) : default, dt);
        _winTo = Math.Clamp(_winTo, 0, _winRoom);
        double d = _winTo - _winScroll;
        _winScroll = Math.Abs(d) < 0.3 ? _winTo : Fade(_winScroll, _winTo, dt, 16);
        if (_toast != "" && _time > _toastAt + _toastFor + 0.4) _toast = "";
        if (!Seeking && Shows(_winPage)) StepShow(dt);
        StepLibrary(dt);
    }

    /// <summary>The page has the small desktop with the notch on it.</summary>
    static bool Shows(string page) => page is "Look" or "Notch" or "General" or "Notifications";

    static readonly Alert Example = new("", "Dinner at seven", "Nora: I'll bring the dessert", "", null, "bell", Tone: new(255, 110, 175));
    static readonly Lazy<SKImage> PretendCover = new(() =>
    {
        using var s = SKSurface.Create(new SKImageInfo(96, 96));
        using var ink = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(70, 96), [new(255, 138, 92), new(214, 51, 108), new(90, 30, 110)], SKShaderTileMode.Clamp) };
        s.Canvas.DrawRect(0, 0, 96, 96, ink);
        using var sun = new SKPaint { IsAntialias = true, Shader = SKShader.CreateRadialGradient(new(66, 34), 24, [new(255, 236, 200), new(255, 200, 150, 0)], SKShaderTileMode.Clamp) };
        s.Canvas.DrawCircle(66, 34, 24, sun);
        return s.Snapshot();
    });

    /// <summary>A real second notch. It plays something, so that there is something to see.</summary>
    void StepShow(double dt)
    {
        var s = _sample ??= new NotchView { _w = new(200), _h = new(RestHeight), _r = new(13), _rest = 1 };
        (s.Settings, s.Clock, s.Power, s.Calm, s.Gadgets, s.Meetings, s.Weather) = (Settings, Clock, Power, Calm, Gadgets, Meetings, Weather);
        // On the other pages the clock and what is beside it matter more, unless it points at what is about music.
        bool sings = _winPage == "Look" || OfMusic.Any(i => Hover(Do.Setting, i * 10) > 0.4);
        s.Track = Track is { Playing: true } t ? t : !sings ? null : _pretend ??= new("Paper Boats", "Nora Lind", PretendCover.Value, true, TimeSpan.FromSeconds(70), TimeSpan.FromMinutes(3), Clock.ToUniversalTime(), true, true, true);
        s.Page = Page.Home;
        s.Open = _winMode == 1;
        if (_winMode == 2 && (s._alert != Example || !s.InNote)) s.ShowAlert(Example, 1e8);
        else if (_winMode != 2 && s._alert == Example && s.InNote) s.DropAlert();
        s.Pass(dt);
        s.Move(dt);
        if (s.Moving) _fading = true;
    }

    // ---- the pointer ----

    /// <summary>What can be pressed at a place of the window.</summary>
    public Hot WindowHit(double x, double y)
    {
        for (int i = _hot.Count - 1; i >= 0; i--) if (_hot[i].Area.Contains((float)x, (float)y)) return _hot[i].Hot;
        return default;
    }

    /// <summary>The empty parts at the top and at the side move the window.</summary>
    public bool WindowGrip(double x, double y) => WindowHit(x, y).What == Do.None && (y < WinTop || x < SideW);

    public void WindowWheel(double notches) { _winTo = Math.Clamp(_winTo - notches * 84, 0, _winRoom); _fading = true; }

    /// <summary>The mouse button went down. A field takes the keyboard right away.</summary>
    public Hot WindowDown(double x, double y)
    {
        var hot = WindowHit(x, y);
        _byKeys = false;
        if (WindowTyping != null && hot.What is not (Do.Town or Do.Locate or Do.MailField) && hot is not { What: Do.LookSave } && hot != new Hot(Do.Window, WinSeek) && hot != new Hot(Do.Window, WinName) && hot != new Hot(Do.Window, WinCount) && hot != new Hot(Do.Window, WinCountSet) && hot != new Hot(Do.Window, WinWidgetSeek) && hot != new Hot(Do.Window, WinStock) && hot != new Hot(Do.Window, WinStockAdd) && hot != new Hot(Do.Window, WinDockSeek) && hot != new Hot(Do.Window, WinPersonSeek) && hot != new Hot(Do.Window, WinPersonAdd)) LeaveFields();
        if (hot.What is Do.Town or Do.MailField || hot == new Hot(Do.Window, WinSeek) || hot == new Hot(Do.Window, WinName) || hot == new Hot(Do.Window, WinCount) || hot == new Hot(Do.Window, WinDockSeek) || hot == new Hot(Do.Window, WinWidgetSeek) || hot == new Hot(Do.Window, WinStock) || hot == new Hot(Do.Window, WinPersonSeek)) { FocusOn(hot); return default; }
        LibraryDown(hot, x, y);
        Pressed = hot;
        return hot;
    }

    void FocusOn(Hot field)
    {
        LeaveFields();
        var t = field.What == Do.Town ? Town : field.What == Do.MailField ? MailName : field.Which == WinSeek ? Seek : field.Which == WinCount ? CountDay : field.Which == WinWidgetSeek ? WidgetSeek : field.Which == WinStock ? StockName : field.Which == WinDockSeek ? DockSeek : field.Which == WinPersonSeek ? PersonName : LookName;
        t.Focused = true;
        t.End();
        Typed();
        _fading = true;
    }

    readonly Dictionary<int, SKRect> _winSlides = [];
    /// <summary>A slider goes to where the pointer is. What it sets shows at once.</summary>
    public void WindowSlide(int row, double x)
    {
        if (!_winSlides.TryGetValue(row, out var bar)) return;
        SlideTo(row, SlideFrom + (x - bar.Left) / bar.Width * (SlideTill - SlideFrom));
        SlideEnd();
    }

    /// <summary>Whether the window is on the page of the widgets.</summary>
    public bool OnWidgetsPage => _winPage == "Widgets";

    // Do.Window: what only this window has.
    public const int WinClose = 1, WinDown = 2, WinBack = 3, WinClear = 4, WinSeek = 5, WinName = 6, WinIdea = 7, WinIssue = 8, WinUninstall = 9, WinFeedback = 13, WinCount = 14, WinCountSet = 15, WinWidgetSeek = 16, WinResetDesk = 17, WinShow = 10, WinLook = 20, WinApp = 21, WinArrange = 22, WinDesk = 23, WinMore = 24, WinFace = 70, WinAlive = 26, WinVoice = 27, WinRemoveAll = 28, WinStock = 18, WinStockAdd = 19, WinDrop = 40, WinUndo = 30, WinReset = 31, WinDone = 32, WinPages = 100, WinRow = 1000, WinWalls = 29;

    /// <summary>Does what only changes the window itself. False when it's for the notch.</summary>
    public bool WindowTake(Hot hot)
    {
        if (hot.What == Do.Desktop) { GoWindow("Desktop clock"); return true; }
        if (hot.What == Do.WallKind) { (WallKind, _aliveTab) = (hot.Which, false); return true; }
        if (hot.What == Do.WidgetFilter) { WidgetGroup = hot.Which; _fading = true; return true; }
        if (hot.What == Do.WidgetStyle && hot.Which < 100) { Restyled(hot.Which); return true; }
        if (hot == new Hot(Do.Permit, PermitPage)) { GoWindow("Permissions"); return true; }
        if (hot.What != Do.Window) return false;
        int n = hot.Which;
        if (n >= WinPerson && n <= WinPersonAdd) return false;
        if (n >= WinDock && n < WinDockColourEnd) return LibraryTake(n);
        if (n >= WinRow) { ShowInWindow(n - WinRow); return true; }
        if (n >= WinPages) { GoWindow(n - WinPages < AllPages.Length ? AllPages[n - WinPages].Name : "General"); return true; }
        if (n is >= WinShow and < WinShow + 3) { _winMode = n - WinShow; _fading = true; return true; }
        if (n == WinBack) { GoWindow(_winPage == SayPage ? "Notch" : "General"); return true; }
        if (n == WinVoice) { GoWindow(SayPage); return true; }
        if (n == WinClear) { Seek.Text = ""; _winTo = 0; _fading = true; return true; }
        if (n == WinMore) { GoWindow("Looks"); return true; }
        if (n == WinFeedback) { GoWindow(Feedback); return true; }
        if (n == WinAlive) { (_aliveTab, _fading) = (true, true); return true; }
        if (n == WinDone) { _past.Clear(); _fading = true; return false; }
        return false;
    }

    // ---- the keyboard ----

    /// <summary>One place that Tab goes to.</summary>
    /// <param name="Row">A setting with choices or a slider, for the arrows. -1 for a button.</param>
    readonly record struct Halt(string Key, SKRect Area, Hot Press, int Row, float Round, bool Side);
    readonly List<Halt> _halts = [];
    string _halt = "";
    bool _byKeys;

    void Stopping(string key, SKRect area, Hot press, float round = 8, int row = -1) => _halts.Add(new(key, area, press, row, round, _drawsSide));
    bool _drawsSide;

    /// <summary>A key. What it returns is to be done as if it had been pressed.</summary>
    public Hot WindowKey(int key, bool shift, bool ctrl, Func<string>? paste = null)
    {
        _fading = true;
        if (ctrl && key == 'F') { FocusOn(new(Do.Window, WinSeek)); return default; }
        if (WindowTyping is { } t)
        {
            switch (key)
            {
                case 0x1B:
                    if (t == Town) { Town.Text = Settings.Town; Town.Focused = false; }
                    else if (t == Seek && Seek.Text != "") { Seek.Text = ""; _winTo = 0; }
                    else t.Focused = false;
                    return default;
                case 0x25: t.Left(); Typed(); return default;
                case 0x27: t.Right(); Typed(); return default;
                case 0x24: t.Home(); Typed(); return default;
                case 0x23: t.End(); Typed(); return default;
                case 0x2E: t.Delete(); Typed(); return default;
                case 'V' when ctrl: t.Type(paste?.Invoke() ?? ""); Typed(); if (t == Seek) _winTo = 0; return default;
                case 0x0D:
                    if (t == LookName) { LeaveFields(); return new(Do.LookSave); }
                    if (t == Town) { LeaveFields(); return default; }
                    if (t == MailName) { LeaveFields(); return Settings.MailAddress == "" ? new(Do.Mail, 1) : default; }
                    if (t == CountDay) return new(Do.Window, WinCountSet);
                    if (t == StockName) return new(Do.Window, WinStockAdd);
                    if (t == DockSeek) { LeaveFields(); return default; }
                    if (t == PersonName) return new(Do.Window, WinPersonAdd);
                    Seek.Focused = false;
                    key = 9; // from the search on to what it found
                    break;
                case 9 or 0x28: LeaveFields(); if (key == 0x28) key = 9; break;
                default: return default;
            }
        }
        int at = _halts.FindIndex(h => h.Key == _halt);
        switch (key)
        {
            case 9:
                if (_halts.Count == 0) return default;
                if (!_byKeys && at < 0) at = shift ? 0 : -1;
                _byKeys = true;
                Halted(((at + (shift ? -1 : 1)) % _halts.Count + _halts.Count) % _halts.Count);
                return default;
            case 0x1B:
                if (Seeking) { Seek.Text = ""; _winTo = 0; return default; }
                return new(Do.Window, WinClose);
            case 0x21: WindowWheel(5); return default;
            case 0x22: WindowWheel(-5); return default;
            case 0x24: _winTo = 0; return default;
            case 0x23: _winTo = _winRoom; return default;
        }
        if (at < 0 || !_byKeys) { if (key is 0x26 or 0x28) WindowWheel(key == 0x26 ? 1 : -1); return default; }
        var now = _halts[at];
        if (now.Key == "pages" && key is 0x26 or 0x28)
        {
            var all = ShownPages;
            int i = Array.FindIndex(all, p => AllPages[p].Name == _winPage);
            GoWindow(AllPages[all[Math.Clamp(i + (key == 0x26 ? -1 : 1), 0, all.Length - 1)]].Name);
            return default;
        }
        if (key is 0x26 or 0x28) { _byKeys = true; Halted(Math.Clamp(at + (key == 0x26 ? -1 : 1), 0, _halts.Count - 1)); return default; }
        int side = key == 0x25 ? -1 : key == 0x27 ? 1 : 0;
        if (now.Row >= 0 && (side != 0 || key is 0x20 or 0x0D))
        {
            var row = Settings.Rows[now.Row];
            int is_ = row.Get(Settings);
            if (row.Slide is { } s)
            {
                if (side == 0) return default;
                int from = row.Rainbow ? HueOf(is_) : is_;
                SlideTo(now.Row, SlideFrom + Ramp(Math.Clamp(from + side * (row.Rainbow ? 10 : 5), s.From, s.To), s.From, s.To) * (SlideTill - SlideFrom));
                SlideEnd();
                return new(Do.Slide, now.Row);
            }
            if (row.Swatches == null && row.Choices == null) return side == 0 || side > 0 != (is_ > 0) ? new(Do.Setting, now.Row * 10 + 1 - is_) : default;
            int many = row.Count, to = row.Skips != null ? row.Beyond(Settings, is_, side == 0 ? 1 : side) : row.At(side == 0 ? (row.PlaceOf(is_) + 1) % many : Math.Clamp(row.PlaceOf(is_) + side, 0, many - 1));
            return to == is_ ? default : new(Do.Setting, now.Row * 10 + to);
        }
        if (side != 0) { Halted(Math.Clamp(at + side, 0, _halts.Count - 1)); return default; }
        if (key is not (0x20 or 0x0D)) return default;
        if (now.Press.What is Do.Town or Do.MailField || now.Press == new Hot(Do.Window, WinSeek) || now.Press == new Hot(Do.Window, WinName) || now.Press == new Hot(Do.Window, WinCount) || now.Press == new Hot(Do.Window, WinDockSeek) || now.Press == new Hot(Do.Window, WinWidgetSeek) || now.Press == new Hot(Do.Window, WinStock) || now.Press == new Hot(Do.Window, WinPersonSeek)) { FocusOn(now.Press); return default; }
        return now.Press;
    }

    void Halted(int i)
    {
        _halt = _halts[i].Key;
        if (_halts[i].Side || _halts[i].Area.Top < _winFrom && _halts[i].Area.Bottom < _winFrom && _winScroll == 0) return;
        // Into view, with a little around it.
        if (_halts[i].Key.StartsWith("fixed")) return;
        double top = _halts[i].Area.Top + _winScroll - _winFrom, tall = WindowTall - _winFrom;
        if (top - _winTo < 24) _winTo = Math.Clamp(top - 40, 0, _winRoom);
        else if (top + _halts[i].Area.Height - _winTo > tall - 24) _winTo = Math.Clamp(top + _halts[i].Area.Height - tall + 40, 0, _winRoom);
    }

    /// <summary>A letter. Typing anywhere starts the search.</summary>
    public void WindowLetter(char c)
    {
        _fading = true;
        if (c is '\r' or '\n' or '\t' or (char)27) return;
        if (WindowTyping == null)
        {
            if (char.IsControl(c) || c == ' ') return;
            FocusOn(new(Do.Window, WinSeek));
        }
        var t = WindowTyping!;
        if (c == '\b') t.Back(); else if (c == 0x7F) t.Back(true);
        else if (char.IsHighSurrogate(c)) { _winHalf = c; return; }
        else if (char.IsLowSurrogate(c)) t.Type(new string([_winHalf, c]));
        else if (!char.IsControl(c)) t.Type(c.ToString());
        if (t == Seek) _winTo = 0;
        Typed();
    }
    char _winHalf;

    // ---- drawing ----

    /// <summary>For the test: every text of the window, how wide it is, and how much room it has.</summary>
    public List<(string Text, float Needs, float Room)>? Texts { get; set; }
    /// <summary>For the test: every row that was drawn.</summary>
    public HashSet<int>? Drawn { get; set; }

    public IReadOnlyList<(SKRect Area, Hot Hot)> WindowHots => _hot;
    public string WindowHalt => _byKeys ? _halt : "";
    public SKRect WindowHaltArea => _halts.Find(h => h.Key == _halt).Area;

    float Write(SKCanvas g, string text, float x, float baseline, float size, double a, SKFontStyleWeight weight = SKFontStyleWeight.Normal, float room = 0, SKColor? ink = null, int family = -1)
    {
        if (Texts != null && a > 0.5 && room > 0) Texts.Add((text, Text.Width(text, size, weight, family), room));
        return Text.Draw(g, text, x, baseline, size, ink ?? White, a, weight, room, family);
    }
    const SKFontStyleWeight Mid = SKFontStyleWeight.Medium;

    // ---- from one page to the next ----

    /// <summary>How far the page is in. The one before is kept as a picture while it leaves.</summary>
    Spring _winAt = new(1);
    bool _winKeep;
    (string Page, double Scroll, double At, double In)? _winLeaves;
    SKImage? _winOld;
    int _winWay = 1;

    void LeaveWinPage(string page)
    {
        static int Place(string p) => p == "Permissions" ? Array.FindIndex(AllPages, x => x.Name == "General") : p == SayPage ? Array.FindIndex(AllPages, x => x.Name == "Notch") : Array.FindIndex(AllPages, x => x.Name == p);
        // What was only half here leaves from where it is.
        _winLeaves = (_winPage, _winScroll, WinOff, _winAt.X);
        _winKeep = true;
        _winWay = Place(page) >= Place(_winPage) ? 1 : -1;
        (_winScroll, _winTo) = (0, 0);
        if (Calm) { _still.Jump(); _winLeaves = null; _winAt = new(1); return; }
        _winAt = new(0);
    }
    /// <summary>How many points it is away from its place.</summary>
    double WinOff => _winWay * 24 * (1 - _winAt.X);

    void WinPages_(SKCanvas g, float h)
    {
        if (_winAt.X >= 1) { _winLeaves = null; _winOld?.Dispose(); _winOld = null; Content(g, h, 1, 0); return; }
        bool stays = _winLeaves is { } l && Shows(l.Page) && Shows(_winPage) && !Seeking;
        if (_winLeaves is { } old)
        {
            if (_winKeep) KeepOld(old.Page, old.Scroll, stays);
            _winKeep = false;
            double goes = Math.Clamp(1 - _winAt.X, 0, 1);
            if (_winOld != null && goes > 0.01)
            {
                using var ink = Ink(White, old.In * goes);
                g.Save();
                g.ClipRect(new SKRect(SideW, stays ? _winFrom : WinTop, WindowWide, h));
                var at = SKRect.Create(SideW, WinTop + (float)(old.At * goes - _winWay * 12 * (1 - goes)), WindowWide - SideW, h - WinTop);
                g.DrawImage(_winOld, at, new SKSamplingOptions(SKFilterMode.Linear), ink);
                g.Restore();
            }
        }
        Content(g, h, Math.Clamp(_winAt.X, 0, 1), WinOff, stays);

        void KeepOld(string page, double scroll, bool below)
        {
            float s = Surfaces.Large(g.TotalMatrix) * Surfaces.Recorded;
            using var made = SKSurface.Create(new SKImageInfo((int)Math.Ceiling((WindowWide - SideW) * s), (int)Math.Ceiling((h - WinTop) * s), SKColorType.Bgra8888, SKAlphaType.Premul));
            made.Canvas.Scale(s);
            made.Canvas.Translate(-SideW, -WinTop);
            var now = (_winPage, _winScroll, _winTo, _winRoom, _winFrom, _winBring, Texts, Drawn);
            var (hots, halts, slides) = (_hot.Count, _halts.Count, _winSlides.Count);
            (_winPage, _winScroll, _winTo, _winBring, Texts, Drawn) = (page, scroll, scroll, false, null, null);
            Content(made.Canvas, h, 1, 0, false, below);
            (_winPage, _winScroll, _winTo, _winRoom, _winFrom, _winBring, Texts, Drawn) = now;
            _hot.RemoveRange(hots, _hot.Count - hots);
            _halts.RemoveRange(halts, _halts.Count - halts);
            _winOld?.Dispose();
            _winOld = made.Snapshot();
        }
    }

    /// <summary>The whole window, with (0, 0) at its upper left corner.</summary>
    public void DrawWindow(SKCanvas g) => _still.Draw(g, new SKRect(0, 0, WindowWide, WindowTall), Calm, DrawWindowAll);
    void DrawWindowAll(SKCanvas g)
    {
        _frame++;
        Remember();
        EndPlaying();
        (_plays, _playedAt) = (false, _time);
        // The window has one font. What is chosen shows in its preview.
        (Text.Family, Times.Way) = (0, Settings.Hours);
        _hot.Clear();
        _halts.Clear();
        _winSlides.Clear();
        float h = WindowTall;
        using var whole = new SKRoundRect(new SKRect(0, 0, WindowWide, h), 26);
        g.Save();
        g.ClipRoundRect(whole, SKClipOperation.Intersect, true);
        using (var paper = Ink(WinPaper, 1)) g.DrawRect(0, 0, WindowWide, h, paper);
        SideFill(g, h);
        _drawsSide = true;
        var before = (Text.Second, Text.Shade);
        int side = Surfaces.Real(Settings.Surface, SideBehind);
        (Text.Second, Text.Shade) = (Surfaces.SecondLine(side), Surfaces.TextShade(side));
        Sidebar(g, h);
        (Text.Second, Text.Shade) = before;
        _drawsSide = false;
        WinPages_(g, h);
        Head(g);
        WindowTour(g, h);
        LibraryHand(g);
        Toasted(g, h);
        g.Restore();
        if (_byKeys && _halts.FindIndex(x => x.Key == _halt) is >= 0 and var at)
        {
            var on = _halts[at];
            using var ring = Line(White, 0.9, 2);
            g.Save();
            if (!on.Side && !on.Key.StartsWith("fixed")) g.ClipRect(new SKRect(SideW, _winFrom - 6, WindowWide, h));
            g.DrawRoundRect(SKRect.Inflate(on.Area, 2.5f, 2.5f), on.Round + 2, on.Round + 2, ring);
            g.Restore();
        }
        using (var rim = Line(White, 0.19, 0.75)) g.DrawRoundRect(new SKRoundRect(new SKRect(0.4f, 0.4f, WindowWide - 0.4f, h - 0.4f), 25.6f), rim);
    }

    SKImage? _sidePicture, _sideWas;
    double _sideIn = 1;
    object? _sideFor;
    /// <summary>The surface can take a while to paint, so it's kept until something about it changes.</summary>
    void SideFill(SKCanvas g, float h)
    {
        float s = g.TotalMatrix.ScaleX * Surfaces.Recorded;
        var now = (Settings.Surface, (Settings.Gradient, Settings.GradientA, Settings.GradientB, Settings.Tint, Settings.Back + 7 * Settings.BackOwn + 31 * Settings.WallTones.Sum() + 977 * Settings.GlassColor + 131 * Settings.GlassOwn + 7919 * Surfaces.WallpaperTurn), SideBehind, SideAt, SideTones, s, h);
        if (_sidePicture == null || !now.Equals(_sideFor))
        {
            // Another picture behind it fades in, as when the window was moved.
            _sideWas?.Dispose();
            (_sideWas, _sideIn) = (_sidePicture, _sidePicture == null || Calm ? 1 : 0);
            using var made = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(SideW * s), (int)Math.Ceiling(h * s), SKColorType.Bgra8888, SKAlphaType.Premul));
            made.Canvas.Scale(s);
            using var shape = new SKPath();
            shape.AddRoundRect(new SKRoundRect(new SKRect(0, 0, SideW + 30, h), 26));
            Surfaces.Fill(made.Canvas, shape, new(Settings.Surface, Settings, SKRect.Create(SideAt.X, SideAt.Y, SideW + 30, h), 26, 26, false, 1, SideBehind, SideTones.First, SideTones.Second));
            (_sidePicture, _sideFor) = (made.Snapshot(), now);
        }
        var whole = new SKRect(0, 0, _sidePicture.Width / s, _sidePicture.Height / s);
        g.DrawImage(_sidePicture, whole, new SKSamplingOptions(SKFilterMode.Linear));
        if (_sideWas == null) return;
        _sideIn = Fade(_sideIn, 1, _dt, 9);
        using (var goes = Ink(White, 1 - _sideIn)) g.DrawImage(_sideWas, whole, new SKSamplingOptions(SKFilterMode.Linear), goes);
        if (_sideIn < 1) return;
        _sideWas.Dispose();
        _sideWas = null;
    }

    void Sidebar(SKCanvas g, float h)
    {
        var field = SKRect.Create(12, 18, SideW - 24, 34);
        double lit = Seen("seek", Seek.Focused);
        using (var back = Ink(White, 0.09 + 0.04 * Hover(Do.Window, WinSeek) + 0.05 * lit)) g.DrawRoundRect(field, 11, 11, back);
        Icon(g, "find", field.Left + 18.5f, field.MidY, 18, White, 0.75);
        float left = field.Left + 34;
        if (Seek.Text == "") Write(g, "Search", left, field.MidY + 4.7f, 13, 0.6 - 0.2 * lit);
        else Write(g, Seek.Text, left, field.MidY + 4.7f, 13, 1, room: field.Width - 64);
        Spot(field, Do.Window, WinSeek);
        Stopping("seek", field, new(Do.Window, WinSeek), 11);
        if (Seek.Focused) Caret(g, left + Math.Min(Seek.Where(13, 1000).X, field.Width - 64), field.MidY + 4.5f, 1);
        if (Seek.Text != "")
        {
            PushSmall(g, field.Right - 16, field.MidY, Do.Window, WinClear);
            Icon(g, "x", field.Right - 16, field.MidY, 14, White, 0.6 + 0.4 * Hover(Do.Window, WinClear));
            g.Restore();
            Spot(new SKRect(field.Right - 30, field.Top, field.Right, field.Bottom), Do.Window, WinClear);
        }

        var pages = ShownPages;
        // On a low window they sit closer together.
        const float apart = 14;
        int[] group = [.. pages.Select(p => AllPages[p].Name is "Dock" or "Widgets" or "Wallpaper" ? 1 : AllPages[p].Name is "Face unlock" or "AI" or "About" ? 2 : 0)];
        float pitch = Math.Min(38, (h - 66 - 82 - 2 * apart) / pages.Length);
        float Y(double i)
        {
            int a = Math.Clamp((int)Math.Floor(i), 0, pages.Length - 1), b = Math.Min(a + 1, pages.Length - 1);
            return 66 + (float)i * pitch + Lerp(group[a], group[b], Math.Clamp(i - a, 0, 1)) * apart;
        }
        int now = Array.FindIndex(pages, p => AllPages[p].Name == (_winPage == "Permissions" ? "General" : _winPage == SayPage ? "Notch" : _winPage));
        var pill = Spring("page at", Math.Max(0, now), Pilled);
        double at = pill.X, seen = Seen("page chosen", now >= 0 && !Seeking);
        var chosen = SKRect.Create(12, Y(at), SideW - 24, pitch);
        float taller = pitch * Longer(pill.V) / 2, top = 66, low = Y(pages.Length - 1) + pitch;
        using (var back = Ink(White, 0.14 * seen)) g.DrawRoundRect(new SKRect(chosen.Left, Math.Max(top, chosen.Top - taller), chosen.Right, Math.Min(low, chosen.Bottom + taller)), 11, 11, back);
        Stopping("pages", chosen, new(Do.Window, WinPages + pages[Math.Max(0, now)]), 11);
        for (int i = 0; i < pages.Length; i++)
        {
            int which = WinPages + pages[i];
            var row = SKRect.Create(12, Y(i), SideW - 24, pitch);
            double hover = Hover(Do.Window, which), is_ = seen * Upon(at, i);
            using (var back = Ink(White, 0.06 * hover * (1 - is_))) g.DrawRoundRect(row, 11, 11, back);
            Push(g, row, Do.Window, which);
            var (name, icon) = AllPages[pages[i]];
            Glyph(g, icon, 31.5f, row.MidY, 17, White, Lerp(0.85, 1, Math.Max(is_, hover)));
            Write(g, name, 52, row.MidY + 4.8f, 13.5f, Lerp(0.85, 1, Math.Max(is_, hover)), i == now && !Seeking ? Semi : Mid, row.Right - 60);
            g.Restore();
            Spot(row, Do.Window, which);
        }
        // At the very bottom, apart from the pages.
        SKRect low1 = SKRect.Create(12, h - 74, SideW - 24, 30), low2 = SKRect.Create(12, h - 42, SideW - 24, 30);
        using (var line = Ink(White, 0.1)) g.DrawRect(SKRect.Create(24, h - 80.5f, SideW - 48, 0.5f), line);
        Low(low1, "Suggestions and bugs", "pencil", WinFeedback, _winPage == Feedback);
        Low(low2, "Uninstall FaceNotch", "trash", WinUninstall, false);
        if (_winStop is { Pane: Feedback }) StopRing(g, low1, 11, 1);
        // Uninstall is a white button, so that it is easy to find.
        void Low(SKRect row, string name, string icon, int which, bool on)
        {
            bool white = which == WinUninstall;
            double hover = Math.Max(on ? 1 : 0, Hover(Do.Window, which));
            Push(g, row, Do.Window, which);
            using (var back = Ink(White, white ? Lerp(1, 0.86, hover) : on ? 0.14 : 0.06 * hover)) g.DrawRoundRect(row, 11, 11, back);
            SKColor ink = white ? new SKColor(0x1C, 0x1C, 0x1E) : White;
            Glyph(g, icon, 31.5f, row.MidY, 15, ink, white ? 1 : Lerp(0.6, 1, hover));
            Write(g, name, 52, row.MidY + 4.5f, 12.5f, white ? 1 : Lerp(0.65, 1, hover), Mid, row.Right - 60, ink);
            g.Restore();
            Spot(row, Do.Window, which);
            Stopping("low " + which, row, new(Do.Window, which), 11);
        }
    }

    void Head(SKCanvas g)
    {
        // What is scrolled goes under the title.
        if (_winScroll > 0.5 && !(Shows(_winPage) && !Seeking))
            using (var shade = new SKPaint { Shader = Strand.Along(new(0, WinTop - 7), new(0, WinTop + 9), [WinPaper, WinPaper.WithAlpha(0)]) }) { g.DrawRect(SideW, 0, WindowWide - SideW, WinTop - 7, shade); g.DrawRect(SideW, WinTop - 7, WindowWide - SideW, 16, shade); }
        var title = Seeking ? "Search" : _winPage;
        float x = WinL;
        if (!Seeking && _winPage is "Permissions" or SayPage)
        {
            RoundButton(g, "back", x + 13, 38.5f, WinBack);
            x += 38;
        }
        Turn(g, "window title", title, 1, new SKRect(WinL - 6, 10, 760, WinTop - 6), (words, k) => Write(g, words, x, 47, 24, k, SKFontStyleWeight.Bold, 460));

        RoundButton(g, "x", WinR - 12, 38.5f, WinClose);
        RoundButton(g, "minimise", WinR - 42, 38.5f, WinDown);
        var version = Said(Updates.Mine);
        float vw = Text.Width(version, 12.5f, SKFontStyleWeight.Normal), right = WinR - 68, bw = Text.Width("BETA", 11, SKFontStyleWeight.Bold) + 18;
        Write(g, version, right - vw, 43, 12.5f, 0.62);
        var beta = SKRect.Create(right - vw - 8 - bw, 28.5f, bw, 20);
        using (var back = Ink(White, 0.11)) g.DrawRoundRect(beta, 10, 10, back);
        Write(g, "BETA", beta.Left + 9, 42.6f, 11, 1, SKFontStyleWeight.Bold);
        EditButtons(g, beta.Left - 16);
    }

    /// <summary>A round button with a sign on it.</summary>
    void RoundButton(SKCanvas g, string icon, float cx, float cy, int which)
    {
        double hover = Hover(Do.Window, which);
        PushSmall(g, cx, cy, Do.Window, which);
        using (var back = Ink(White, 0.08 + 0.1 * hover)) g.DrawCircle(cx, cy, 13, back);
        Glyph(g, icon, cx, cy, icon == "x" ? 14 : 16, White, 0.75 + 0.25 * hover);
        g.Restore();
        Spot(SKRect.Create(cx - 15, cy - 15, 30, 30), Do.Window, which);
        Stopping("fixed " + icon, SKRect.Create(cx - 13, cy - 13, 26, 26), new(Do.Window, which), 13);
    }

    void Toasted(SKCanvas g, float h)
    {
        double seen = Seen("toast", _toast != "" && _time < _toastAt + _toastFor, 14);
        if (seen < 0.01 || _toast == "") return;
        float w = Math.Min(Text.Width(_toast, 13, Semi), 520) + 50, y = h - 58 - (_winStop != null ? 84 : 0) + (Calm ? 0 : 10 * (float)(1 - seen));
        var at = SKRect.Create((SideW + WindowWide - w) / 2, y, w, 36);
        using (var shade = Ink(SKColors.Black, seen * 0.4)) { shade.ImageFilter = SKImageFilter.CreateBlur(8, 8); g.DrawRoundRect(at, 18, 18, shade); }
        using (var back = Ink(new SKColor(52, 52, 60), seen)) g.DrawRoundRect(at, 18, 18, back);
        Disc(g, at.Left + 20, at.MidY, 8, _time - _toastAt, seen, _toastBad);
        Write(g, _toast, at.Left + 36, at.MidY + 4.6f, 13, seen, Semi, 520);
    }

    // ---- the walkthrough, when it comes by here ----

    Stop? _winStop;
    int _winStopAt, _winStops = 1;
    /// <summary>Shows a stop of the walkthrough below the page it is about.</summary>
    public void WindowStop(Stop? stop, int at = 0, int of = 1)
    {
        if (stop is { } s)
        {
            (_winStopAt, _winStops, _winStopSince) = (at, of, _time);
            if (s.Row != "") ShowInWindow(Settings.Find(s.Row)); else { GoWindow(s.Pane != "" ? s.Pane : "General"); _aliveTab = false; }
        }
        _winStop = stop;
        _fading = true;
    }
    public bool WindowTouring => _winStop != null;
    double _winStopSince;
    bool StopBreathes => _winStop != null && !Calm && _time - _winStopSince < 6;

    /// <summary>The white ring around what the walkthrough is telling about.</summary>
    void StopRing(SKCanvas g, SKRect at, float round, double a)
    {
        double pulse = StopBreathes ? (1 - Math.Cos((_time - _winStopSince) * Math.PI * 2 / 1.5)) / 2 : 0;
        var ring = SKRect.Inflate(at, 1.5f * (float)pulse, 1.5f * (float)pulse);
        using (var glow = Line(White, a * (0.1 + 0.15 * pulse), 5)) g.DrawRoundRect(ring, round, round, glow);
        using (var line = Line(White, a * (0.95 - 0.25 * pulse), 1.6f)) g.DrawRoundRect(ring, round, round, line);
    }
    Stop? _winTold;

    void WindowTour(SKCanvas g, float h)
    {
        double seen = Seen("window tour", _winStop != null, 14);
        _winTold = _winStop ?? _winTold;
        if (seen < 0.01 || _winTold is not { } s) return;
        var at = new SKRect(WinL - 14, h - 88 + 20 * (float)(1 - seen), WinR + 14, h - 14 + 20 * (float)(1 - seen));
        using (var shade = Ink(SKColors.Black, seen * 0.5)) { shade.ImageFilter = SKImageFilter.CreateBlur(12, 12); g.DrawRoundRect(at, 20, 20, shade); }
        using (var back = Ink(new SKColor(44, 44, 52), seen)) g.DrawRoundRect(at, 20, 20, back);
        _hot.RemoveAll(x => x.Area.MidX > SideW && x.Area.MidY > at.Top);
        Write(g, s.Title, at.Left + 20, at.Top + 30, 15, seen, Semi, 480);
        Write(g, s.Text, at.Left + 20, at.Top + 52, 12.5f, seen * 0.7, room: 480);
        var count = $"{_winStopAt + 1} of {_winStops}";
        Write(g, count, at.Right - 200 - Text.Width(count, 12, SKFontStyleWeight.Normal), at.MidY + 4.4f, 12, seen * 0.55);
        if (_winStop == null) return;
        Knob(g, SKRect.Create(at.Right - 184, at.MidY - 15, 70, 30), "Skip", seen, new(Do.Tour, -1));
        Knob(g, SKRect.Create(at.Right - 106, at.MidY - 15, 86, 30), _winStopAt == _winStops - 1 ? "Done" : "Next", seen, new(Do.Tour, _winStopAt + 1), true);
    }

    /// <summary>A button with words, that Tab finds as well.</summary>
    void Knob(SKCanvas g, SKRect at, string text, double a, Hot hot, bool strong = false)
    {
        Texts?.Add((text, Text.Width(text, 13, Semi) + 16, at.Width));
        Pill(g, at, text, a, hot.What, hot.Which, strong);
        Stopping($"{hot.What} {hot.Which}", at, hot, at.Height / 2);
    }

    // ---- icons of its own ----

    static readonly Dictionary<string, string> Glyphs = new()
    {
        ["grid"] = "M4.5 6 A1.5 1.5 0 0 1 6 4.5 L8.6 4.5 A1.5 1.5 0 0 1 10.1 6 L10.1 8.6 A1.5 1.5 0 0 1 8.6 10.1 L6 10.1 A1.5 1.5 0 0 1 4.5 8.6 Z M13.9 6 A1.5 1.5 0 0 1 15.4 4.5 L18 4.5 A1.5 1.5 0 0 1 19.5 6 L19.5 8.6 A1.5 1.5 0 0 1 18 10.1 L15.4 10.1 A1.5 1.5 0 0 1 13.9 8.6 Z M4.5 15.4 A1.5 1.5 0 0 1 6 13.9 L8.6 13.9 A1.5 1.5 0 0 1 10.1 15.4 L10.1 18 A1.5 1.5 0 0 1 8.6 19.5 L6 19.5 A1.5 1.5 0 0 1 4.5 18 Z M13.9 15.4 A1.5 1.5 0 0 1 15.4 13.9 L18 13.9 A1.5 1.5 0 0 1 19.5 15.4 L19.5 18 A1.5 1.5 0 0 1 18 19.5 L15.4 19.5 A1.5 1.5 0 0 1 13.9 18 Z",
        ["palette"] = "M12 3 A9 9 0 1 0 12 21 C13.4 21 14.1 20 14.1 19 C14.1 18.2 13.6 17.8 13.6 17 C13.6 16.1 14.3 15.4 15.2 15.4 L17.2 15.4 A3.8 3.8 0 0 0 21 11.6 C21 6.8 17 3 12 3 Z M7.4 12 L7.4 12.1 M9.2 7.9 L9.2 8 M13.6 7 L13.6 7.1 M17 9.8 L17 9.9",
        ["stack"] = "M12 4 L20.5 8.5 L12 13 L3.5 8.5 Z M4.5 12.4 L12 16.4 L19.5 12.4 M4.5 16 L12 20 L19.5 16",
        ["type"] = "M5 7.5 L5 5 L19 5 L19 7.5 M12 5 L12 19.5 M9.2 19.5 L14.8 19.5",
        ["notch"] = "M3.5 6 L20.5 6 M7 6 L7 9.5 A3 3 0 0 0 10 12.5 L14 12.5 A3 3 0 0 0 17 9.5 L17 6 M3.5 18.5 L20.5 18.5",
        ["window"] = "M3.5 7 A2.2 2.2 0 0 1 5.7 4.8 L18.3 4.8 A2.2 2.2 0 0 1 20.5 7 L20.5 17 A2.2 2.2 0 0 1 18.3 19.2 L5.7 19.2 A2.2 2.2 0 0 1 3.5 17 Z M3.5 9.4 L20.5 9.4 M15 4.9 L15 9.3",
        ["sliders"] = "M3.5 6.5 L10 6.5 M14 6.5 L20.5 6.5 M14 4.4 L14 8.6 M3.5 12 L7 12 M11 12 L20.5 12 M7 9.9 L7 14.1 M3.5 17.5 L13 17.5 M17 17.5 L20.5 17.5 M17 15.4 L17 19.6",
        ["bell"] = "M6.2 10 A5.8 5.8 0 0 1 17.8 10 C17.8 14.6 19.8 15.4 19.8 17 L4.2 17 C4.2 15.4 6.2 14.6 6.2 10 Z M10.2 20 A2 2 0 0 0 13.8 20",
        ["dock"] = "M3.5 7 A2.2 2.2 0 0 1 5.7 4.8 L18.3 4.8 A2.2 2.2 0 0 1 20.5 7 L20.5 17 A2.2 2.2 0 0 1 18.3 19.2 L5.7 19.2 A2.2 2.2 0 0 1 3.5 17 Z M3.5 9 L20.5 9 M7.5 15.4 L16.5 15.4",
        ["puzzle"] = "M4.5 8 L8.8 8 C7.4 4.4 13.1 3.2 12.9 6.6 L12.7 8 L17 8 L17 12 C20.6 10.8 21.6 16.4 18.2 16.3 L17 16.1 L17 20 L12.6 20 C13.4 16.6 8.6 16.2 9 19 L9.2 20 L4.5 20 L4.5 15.6 C7.8 16.6 8.2 11.4 5.4 11.8 L4.5 12 Z",
        ["clock"] = "M12 4 A8 8 0 1 1 11.99 4 Z M12 7.5 L12 12 L15 14",
        ["play"] = "M4.5 6.5 A2 2 0 0 1 6.5 4.5 L17.5 4.5 A2 2 0 0 1 19.5 6.5 L19.5 17.5 A2 2 0 0 1 17.5 19.5 L6.5 19.5 A2 2 0 0 1 4.5 17.5 Z M10 9 L15 12 L10 15 Z",
        ["maker"] = "M12 3.5 L12 6 M5.2 6.2 L7 8 M18.8 6.2 L17 8 M4 20 L9.5 12.5 L13 16.5 L16 13.5 L20 20 Z",
        ["wallpaper"] = "M3.5 6.5 A2 2 0 0 1 5.5 4.5 L18.5 4.5 A2 2 0 0 1 20.5 6.5 L20.5 14.5 A2 2 0 0 1 18.5 16.5 L5.5 16.5 A2 2 0 0 1 3.5 14.5 Z M9 7.6 A1.4 1.4 0 1 1 8.99 7.6 Z M6.5 16.3 L14.6 9.2 L20.4 14 M12 16.5 L12 20 M8.5 20 L15.5 20",
        ["scan"] = "M6 11 L18 11 L18 20 L6 20 Z M8.5 11 L8.5 8 A3.5 3.5 0 0 1 15.5 8 L15.5 11",
        ["stars"] = "M10.5 7 C11.2 11 12.5 12.3 16.5 13 C12.5 13.7 11.2 15 10.5 19 C9.8 15 8.5 13.7 4.5 13 C8.5 12.3 9.8 11 10.5 7 Z M18.2 3.5 L18.2 8 M15.9 5.75 L20.5 5.75 M5 17.6 A1.4 1.4 0 1 1 4.99 17.6 Z",
        ["info"] = "M12 3.2 A8.8 8.8 0 1 1 11.99 3.2 Z M12 11.2 L12 16.4 M12 7.7 L12 7.8",
        ["minimise"] = "M6.5 12 L17.5 12",
        ["back"] = "M14 7 L9 12 L14 17",
        ["on"] = "M10 7 L15 12 L10 17",
        ["fold"] = "M7 10 L12 15 L17 10",
        ["trash"] = "M5 7 L19 7 M9.5 7 L9.5 4.5 L14.5 4.5 L14.5 7 M7 7 L7.8 19.5 L16.2 19.5 L17 7",
        ["pencil"] = "M5 19 L5.8 15.6 L15.8 5.6 L18.4 8.2 L8.4 18.2 Z M13.8 7.6 L16.4 10.2",
        ["shield"] = "M12 3.5 L19 6 L19 11.5 C19 16 15.8 19.2 12 20.6 C8.2 19.2 5 16 5 11.5 L5 6 Z",
    };
    static readonly Dictionary<string, SKPath> GlyphPaths = [];

    static void Glyph(SKCanvas g, string name, float cx, float cy, float size, SKColor colour, double a)
    {
        if (!Glyphs.TryGetValue(name, out var data)) { Icon(g, name, cx, cy, size, colour, a); return; }
        if (!GlyphPaths.TryGetValue(name, out var path)) GlyphPaths[name] = path = SKPath.ParseSvgPathData(data)!;
        g.Save();
        g.Translate(cx, cy);
        g.Scale(size / 24);
        g.Translate(-12, -12);
        using var ink = Line(colour, a, name is "x" or "minimise" or "back" or "on" or "fold" ? 2.4 : 1.8);
        g.DrawPath(path, ink);
        g.Restore();
    }
}
