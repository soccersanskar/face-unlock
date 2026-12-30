using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What shows once the notch is open: a row of tabs, and one page below it.</summary>
public sealed partial class NotchView
{
    const float L = -214, R = 214, Top = PageTop; // the edges of a page
    const float TabY = 27, PageTop = 56; // the middle of the row of tabs, and where the pages begin
    const float Low = 6; // pages that were made for a page that began 6 higher
    const float Song = PageTop + 122, StripH = 64, BigTime = 40; // where what plays begins on the home page
    const float ClipW = (R - L - 2 * Gap) / 3, FileW = (R - L - 3 * Gap) / 4, CardH = 104, Gap = 10, RowH = 36, RowsFrom = 90, PeekRoom = 64;
    static readonly int Count = Enum.GetValues<Page>().Length;

    // ---- what to show ----
    public Page Page { get; set; }
    public IReadOnlyList<Clip> Clips { get; set; } = [];
    public IReadOnlyList<ShelfFile> Files { get; set; } = [];
    /// <summary>Files are being dragged over the notch.</summary>
    public bool Dropping { get; set; }
    public Countdown Timer { get; private set; } = new();
    public (double Level, bool Muted) Volume { get; set; } = (0.5, false);
    public (double Cpu, double Memory) Load { get; set; }
    /// <summary>The graphics card and the drive, each from 0 to 1, or null when the PC doesn't count it.</summary>
    public (double? Gpu, double? Disk) More { get; set; }
    public bool Ssd { get; set; } = true;
    /// <summary>The device that is being disconnected.</summary>
    public string Leaving { get; set; } = "";
    /// <summary>Where the pointer is, or null when it isn't over the notch.</summary>
    public (double X, double Y)? Pointer { get; set; }

    public IReadOnlyList<ClaudeSession> Sessions { get; set; } = [];
    public ClaudeAsk? Ask { get => _ask; set { if (value != null && value != _ask) _askedAt = _time; _ask = value; } }
    const int MaxAskLines = 9;
    static List<string> LinesOf(string words) => Text.Wrap(words, 12.5f, R - L - 28, MaxAskLines + 2);
    ClaudeAsk? _ask;
    double _askedAt;

    readonly double[] _page = new double[Count];
    readonly double[] _scroll = new double[Count], _scrollTo = new double[Count];
    readonly Dictionary<Hot, double> _hover = [];
    readonly List<(SKRect Area, Hot Hot)> _hot = [];
    double _volume = 0.5, _cpu, _memory, _gpu, _disk;

    double PageHeight => Page switch
    {
        Page.Home => HomeHeight, Page.Music => MusicHeight, Page.Quick => PanelHeight, Page.Calendar => 290, Page.Weather => SkyHeight, Page.More => OthersHeight, Page.Copy or Page.Shelf or Page.Note or Page.Snippets => TrayHeight,
        Page.Settings => Older + 284 + Peek, Page.Welcome => WelcomeStep == 0 ? 236 : 254 + Peek + (WelcomeStep == InsideStep ? InsideMore : WelcomeStep > InsideStep ? AskDown : 0), Page.Timer => Older + TimerHeight, Page.Mirror => Older + 314, Page.Mixer => Older + MixerHeight, Page.Discord => Older + DiscordHeight, Page.Tools => Older + ToolsHeight, Page.Calc => Older + CalcHeight, Page.Voice => Older + VoiceHeight, Page.Computer => Older + ComputerHeight, Page.Speed => Older + SpeedHeight, Page.Guide => Older + 208, Page.Desktop => Older + DeskHeight, Page.Find => Older + FindHeight, Page.Talk => TalkHeight,
        Page.Claude when Ask != null => Older + 154 + 18 * Math.Clamp(LinesOf(Ask.Detail).Count, 1, MaxAskLines),
        Page.Claude when Reading is { } r => Older + 154 + 18 * Math.Clamp(LinesOf(r.Line).Count, 1, MaxAskLines),
        Page.Claude when Agents && LimitRows > 0 => Older + 190 + 24 * LimitRows, _ => Older + 190
    };
    /// <summary>The pages from before begin lower now, and the larger corners need more room below them.</summary>
    const double Older = Low + 6;
    /// <summary>Whether any coding agent is being followed.</summary>
    bool Agents => Settings.ClaudeCode || Settings.Codex;

    /// <summary>How much of each plan is used, without what has started over since.</summary>
    public IReadOnlyList<Limits> Limits { get => [.. _limits.Select(Fresh).Where(l => l.Hours != null || l.Week != null)]; set => _limits = value; }
    IReadOnlyList<Limits> _limits = [];
    Limits Fresh(Limits l)
    {
        var now = Clock.ToUniversalTime();
        if (l.HoursReset < now) l = l with { Hours = null };
        return l.WeekReset < now ? l with { Week = null } : l;
    }
    /// <summary>Claude Code is connected, but there's nothing to tell about its limits yet.</summary>
    bool NoLimits => Settings.ClaudeCode && Limits.All(l => l.Agent != "Claude");
    int LimitRows => Math.Min(2, Limits.Count + (NoLimits ? 1 : 0));
    /// <summary>The session whose answer is open to read.</summary>
    public string? ReadingId { get; set; }
    ClaudeSession? Reading => Ask == null && ReadingId != null ? Sessions.FirstOrDefault(s => s.Id == ReadingId) : null;
    ClaudeSession? _lastRead;
    /// <summary>The PC is kept from falling asleep.</summary>
    public bool Awake { get; set; }
    public Editor NoteText { get; } = new(true, 4000);
    public Editor Town { get; } = new(false, 60);
    public Editor MailName { get; } = new(false, 80);
    /// <summary>What went wrong with the inbox, if anything.</summary>
    public string MailState { get; set; } = "";
    /// <summary>The one that is being typed in.</summary>
    public Editor? Typing => Query.Focused ? Query : SnipName.Focused ? SnipName : SnipText.Focused ? SnipText : NoteText.Focused ? NoteText : Town.Focused ? Town : Remind.Focused ? Remind : ToolQuery.Focused ? ToolQuery : CalcLine.Focused ? CalcLine : null;
    /// <summary>How many months the calendar is away from this one.</summary>
    public int Months { get; set; }
    public int Group { get; set; }

    bool Has(Page p) => p switch { Page.Desktop => false, Page.More => TabRest.Count > 0, Page.Tray => InTray.Any(Has), Page.Music => Settings.Music && Settings.MusicPage, Page.Tools or Page.Calc or Page.Voice or Page.Computer or Page.Speed => Settings.ToolsPage, Page.Copy => Settings.CopyBar, Page.Shelf => Settings.Shelf, Page.Timer => Settings.Timer, Page.Quick => Settings.Quick, Page.Calendar => Settings.Calendar, Page.Note => Settings.Note, Page.Snippets => Settings.Snippets, Page.Weather => Settings.WeatherPage, Page.Discord => Settings.Discord, Page.Find => Settings.Search || Settings.QuickAsk, Page.Claude => Edition.Ai && (Agents || !Settings.ClaudeAsked), _ => true };
    /// <summary>A page that is switched off can't stay open.</summary>
    public void Go(Page p)
    {
        if (p == Page.Tray && Has(p)) p = Has(_tray) ? _tray : InTray.First(Has);
        p = Has(p) ? p : Page.Home;
        if (InTray.Contains(p)) _tray = p;
        if (p == Page.Welcome && Page != p) { _welcomeAt = _time; WelcomeStep = 0; }
        if (p != Page) _cameFrom = Math.Sign(Array.IndexOf(Order, p) - Array.IndexOf(Order, Page));
        Page = p;
        NoteText.Focused = Town.Focused = Query.Focused = Remind.Focused = ToolQuery.Focused = CalcLine.Focused = SnipName.Focused = SnipText.Focused = false;
    }
    Spring _tab = new(0);
    static readonly Page[] Order = [Page.Welcome, Page.Home, Page.Music, Page.Quick, Page.Mirror, Page.Mixer, Page.Discord, Page.Shelf, Page.Copy, Page.Note, Page.Snippets, Page.Calendar, Page.Desktop, Page.More, Page.Weather, Page.Timer, Page.Tools, Page.Calc, Page.Voice, Page.Computer, Page.Speed, Page.Find, Page.Guide, Page.Claude, Page.Talk, Page.Settings];

    /// <summary>What's under a point, from the way it was last drawn. The newest on top wins.</summary>
    public Hot HitTest(double x, double y)
    {
        if (!Open || _open < 0.6) return default;
        if (KeptTab(x, y) is { What: not Do.None } tab) return tab;
        for (int i = _hot.Count - 1; i >= 0; i--) if (_hot[i].Area.Contains((float)x, (float)y)) return _hot[i].Hot;
        return default;
    }

    void Spot(SKRect area, Do what, int which = 0) => _hot.Add((area, new(what, which)));

    public double ScrollRoom(Page p) => Math.Max(0, p switch
    {
        Page.Copy => Clips.Count * (ClipW + Gap) - Gap - (R - L),
        Page.Shelf => Files.Count * (FileW + Gap) - Gap - (R - L),
        Page.Settings => GroupRows.Count * RowH - 284 + RowsFrom + 10,
        Page.Snippets => SnipEditing ? 0 : Snippets.Count * (ClipW + Gap) - Gap - (R - L),
        Page.Weather => (Weather?.Hours.Count ?? 0) * HourW + 36 - (R - L),
        Page.Music => _songs.Count * (HeardWide + Gap) - Gap - (R - L),
        Page.Mixer => ((Apps?.Count ?? 0) - AppRows) * AppH,
        Page.Quick => AppsOpen ? ((Apps?.Count ?? 0) - GrownRows(AppH)) * AppH : 0,
        Page.Desktop => DeskPart == 0 ? WidgetsRoom : 0,
        Page.Voice => (Memos.Count - MemoRows) * MemoApart,
        Page.Find => InAnswer ? (AnswerLines.Count - AnswerRows) * 19 : 0,
        _ => 0
    });

    /// <summary>Moves a page's cards or rows, or changes the timer's length.</summary>
    public void Wheel(double notches)
    {
        int p = (int)Page;
        if (Page == Page.Timer && TimerMode == 0 && !Timer.Active) Timer.Length = TimeSpan.FromMinutes(Math.Clamp(Timer.Length.TotalMinutes + Math.Sign(notches), 1, 180));
        else if (Page == Page.Calendar) TurnMonth(-Math.Sign(notches));
        else if (Page == Page.Desktop && WallLook >= 0) WallRoll(notches);
        else _scrollTo[p] = Math.Clamp(_scrollTo[p] - notches * 72, 0, ScrollRoom(Page));
        _fading = true;
    }
    public void TurnMonth(int months) { Months = months == 0 ? 0 : Math.Clamp(Months + months, -1200, 1200); _fading = true; }
    public void ScrollToStart(Page p) => _scrollTo[(int)p] = _scroll[(int)p] = 0;

    public static readonly int[] Presets = [5, 15, 25, 50];
    static readonly SKRect MusicBar = new(L, PageTop + 126, R, PageTop + 131);
    public TimeSpan SeekTo(double x) => (Track?.Length ?? TimeSpan.Zero) * Math.Clamp((x - MusicBar.Left) / MusicBar.Width, 0, 1);

    void StepPages(double dt)
    {
        _dt = dt;
        if (Open && !Hidden && (!_wasOpen || Page != _wasPage))
        {
            _cameAt[(int)Page] = _time;
            _cameSide = _wasOpen ? _cameFrom : 0;
        }
        (_wasOpen, _wasPage) = (Open && !Hidden, Page);
        double Emptied(double now, Page page, int count) => _open < 0.02 || _page[(int)page] < 0.02 ? count == 0 ? 1 : 0 : Fade(now, count == 0 ? 1 : 0, dt, 13);
        _emptyCopy = Emptied(_emptyCopy, Page.Copy, Clips.Count);
        _emptyShelf = Emptied(_emptyShelf, Page.Shelf, Files.Count);
        _micOff = Fade(_micOff, MicMuted ? 1 : 0, dt, 14);
        _awake = Fade(_awake, Awake ? 1 : 0, dt, 14);
        _drop = Fade(_drop, Dropping ? 1 : 0, dt, 14);
        int claude = Face;
        for (int i = 0; i < _claude.Length; i++) _claude[i] = _open < 0.02 || _page[6] < 0.02 ? i == claude ? 1 : 0 : Fade(_claude[i], i == claude ? 1 : 0, dt, 14);
        foreach (var turn in _turns.Values) turn.In = Fade(turn.In, 1, dt, 14);
        var at = Pointer is { } p ? HitTest(p.X, p.Y) : default;
        StepButtons(at, dt);
        StepDark(dt);
        StepLamp(dt);
        StepNames(at, dt);
        StepModes(dt);
        StepControls(dt);
        StepMixer(dt);
        StepTape(dt);
        StepParts(dt);
        StepLists(dt);
        StepTools(dt);
        double tab = TabX(Page);
        if (Calm || _open < 0.02) _tab = new(tab);
        else { _tab.Step(tab, dt, Pilled.K, Pilled.C); _fading |= !_tab.Still(tab); }
        StepPill(dt);
        _step = _open < 0.02 ? WelcomeStep : Fade(_step, WelcomeStep, dt, 9);
        for (int i = 0; i < _scroll.Length; i++)
        {
            _scrollTo[i] = Math.Min(_scrollTo[i], ScrollRoom((Page)i));
            double d = _scrollTo[i] - _scroll[i];
            _scroll[i] = Math.Abs(d) < 0.3 ? _scrollTo[i] : Fade(_scroll[i], _scrollTo[i], dt, 14);
        }
        _volume = Fade(_volume, Volume.Muted ? 0 : Volume.Level, dt, 22);
        // The meters glide only where they can be seen. Out of sight they would redraw the page for nothing, every second.
        if (_open > 0.01 && (Page == Page.Computer || Page == Page.Quick && ControlsPart == 2)) { _cpu = Fade(_cpu, Load.Cpu, dt, 6); _memory = Fade(_memory, Load.Memory, dt, 6); _gpu = Fade(_gpu, More.Gpu ?? 0, dt, 6); _disk = Fade(_disk, More.Disk ?? 0, dt, 6); }
        else (_cpu, _memory, _gpu, _disk) = (Load.Cpu, Load.Memory, More.Gpu ?? 0, More.Disk ?? 0);
    }

    readonly double[] _cameAt = [.. Enumerable.Repeat(-100.0, Count)], _claude = new double[5];
    double _awake, _micOff;
    double _emptyCopy = 1, _emptyShelf = 1, _drop;
    int _cameSide;
    bool _wasOpen;
    Page _wasPage;
    ClaudeAsk? _lastAsk;

    /// <summary>Draws one thing of a row or list. They arrive one just after the other, from where the page comes from.</summary>
    void Arrive(SKCanvas g, Page page, int place, Action<double> draw)
    {
        // When another page comes from the side, everything on it comes along.
        double at = Math.Clamp(place, 0, 7) * 0.012, p = Calm || _cameSide != 0 ? 1 : 1 - Math.Pow(1 - Ramp(_time - _cameAt[(int)page], at, at + 0.25), 3);
        if (p < 0.01) return;
        g.Save();
        float left = 1 - (float)p;
        g.Translate(0, 8 * left);
        draw(p);
        g.Restore();
    }

    sealed class Turned(string now) { public string Now = now, Was = ""; public double In = 1; }
    readonly Dictionary<string, Turned> _turns = [];

    /// <summary>Draws a word or an icon that can change. The old one leaves upwards, then the new one rises into its place.</summary>
    void Turn(SKCanvas g, string which, string now, double alpha, SKRect area, Action<string, double> draw)
    {
        if (!_turns.TryGetValue(which, out var t)) _turns[which] = t = new(now);
        if (t.Now != now)
        {
            (t.Was, t.Now) = (t.Now, now);
            t.In = Calm || alpha < 0.3 ? 1 : 0;
            _fading = true;
        }
        if (t.In >= 1) { draw(now, alpha); return; }
        double old = 1 - Ramp(t.In, 0, 0.45), fresh = Ramp(t.In, 0.35, 1);
        Soft(g, old, 0, -7, area, () => draw(t.Was, alpha * old));
        Soft(g, fresh, 0, 7, area, () => draw(now, alpha * fresh));
    }

    /// <summary>Things come and go out of focus, moving a little, instead of just fading.</summary>
    void Soft(SKCanvas g, double shown, float dx, float dy, SKRect area, Action draw)
    {
        if (shown < 0.01) return;
        g.Save();
        g.Translate(dx * (float)(1 - shown), dy * (float)(1 - shown));
        if (shown < 0.97)
        {
            float blur = 5 * (float)(1 - shown);
            // Nobody can tell how fine something was that is blurred this much. With half the dots it takes much less time.
            bool coarse = blur > 1.2f;
            using var soft = SKImageFilter.CreateBlur(coarse ? blur / 2 : blur, coarse ? blur / 2 : blur);
            using var filter = coarse ? SKImageFilter.CreateMatrix(SKMatrix.CreateScale(2, 2), new SKSamplingOptions(SKFilterMode.Linear), soft) : null;
            using var paint = new SKPaint { ImageFilter = filter ?? soft };
            // Half as large it also lies half as far from the middle. Measured by its real place, small words would be cut off there.
            g.SaveLayer(coarse ? new SKRect(area.Left / 2 - 2, area.Top / 2 - 2, area.Right / 2 + 2, area.Bottom / 2 + 2) : area, paint);
            if (coarse) g.Scale(0.5f);
            draw();
            g.Restore();
        }
        else draw();
        g.Restore();
    }

    /// <summary>The same for something as large as a page. It's drawn on a canvas of its own, which is quicker still.</summary>
    static void Soft(SKCanvas g, double shown, float dx, float dy, SKRect area, Action<SKCanvas> draw)
    {
        if (shown < 0.01) return;
        g.Save();
        g.Translate(dx * (float)(1 - shown), dy * (float)(1 - shown));
        if (shown < 0.9) Blurred(g, area, 5 * (float)(1 - shown), draw); else draw(g);
        g.Restore();
    }

    // ---- small parts ----

    static readonly Dictionary<string, (string Data, bool Filled)> Icons = new()
    {
        ["home"] = ("M4 11 L12 4.5 L20 11 M6 9.6 L6 19.5 L18 19.5 L18 9.6", false),
        ["copy"] = ("M9 5.5 L6 5.5 L6 20 L18 20 L18 5.5 L15 5.5 M9 4 L15 4 L15 7.5 L9 7.5 Z M9 12 L15 12 M9 15.5 L13 15.5", false),
        ["shelf"] = ("M4 13 L7 5 L17 5 L20 13 L20 19 L4 19 Z M4 13 L9 13 L10.3 15.4 L13.7 15.4 L15 13 L20 13", false),
        ["timer"] = ("M12 6 A7.2 7.2 0 1 1 11.99 6 Z M12 9.5 L12 13.2 L14.4 14.8 M10 3 L14 3", false),
        ["quick"] = ("M4 7.5 L12 7.5 M17 7.5 L20 7.5 M14.5 5 A2.5 2.5 0 1 1 14.49 5 Z M4 16.5 L7 16.5 M12 16.5 L20 16.5 M9.5 14 A2.5 2.5 0 1 1 9.49 14 Z", false),
        ["gear"] = ("M12 8.8 A3.2 3.2 0 1 1 11.99 8.8 Z M12 5.6 A6.4 6.4 0 1 1 11.99 5.6 Z M12 3.2 L12 5.4 M12 18.6 L12 20.8 M3.2 12 L5.4 12 M18.6 12 L20.8 12 M5.8 5.8 L7.4 7.4 M16.6 16.6 L18.2 18.2 M18.2 5.8 L16.6 7.4 M7.4 16.6 L5.8 18.2", false),
        ["spark"] = ("M13.2 12.1 L21.4 12.7 M13.0 12.7 L19.2 16.7 M12.6 13.1 L16.3 20.1 M11.9 13.2 L11.1 20.4 M11.3 13.0 L6.7 19.9 M10.9 12.6 L4.3 16.1 M10.8 12.0 L2.7 11.8 M11.0 11.4 L4.5 7.3 M11.5 10.9 L7.9 4.0 M12.0 10.8 L12.2 2.5 M12.7 11.0 L16.6 4.9 M13.1 11.5 L20.2 8.0", false),
        ["prompt"] = ("M5.5 7 L10.5 12 L5.5 17 M13 17 L19 17", false),
        ["pin"] = ("M9 4 L15 4 L14.4 10 L17.5 13.5 L6.5 13.5 L9.6 10 Z M12 13.5 L12 20", false),
        ["pinned"] = ("M9 4 L15 4 L14.4 10 L17.5 13.5 L6.5 13.5 L9.6 10 Z M11.2 13.5 L12.8 13.5 L12.5 20.5 L11.5 20.5 Z", true),
        ["undo"] = ("M5 9.5 L14 9.5 A4.75 4.75 0 0 1 14 19 L9 19 M9 5.5 L5 9.5 L9 13.5", false),
        ["x"] = ("M7 7 L17 17 M17 7 L7 17", false),
        ["snippet"] = ("M7 4.5 L17 4.5 L17 19.5 L12 15.5 L7 19.5 Z", false),
        ["speaker"] = ("M4.5 9.5 L8 9.5 L12.5 5.5 L12.5 18.5 L8 14.5 L4.5 14.5 Z M15.5 9 A4.2 4.2 0 0 1 15.5 15 M17.8 6.6 A7.6 7.6 0 0 1 17.8 17.4", false),
        ["muted"] = ("M4.5 9.5 L8 9.5 L12.5 5.5 L12.5 18.5 L8 14.5 L4.5 14.5 Z M16 9.5 L21 14.5 M21 9.5 L16 14.5", false),
        ["tools"] = ("M5 5 H10 V10 H5 Z M14 5 H19 V10 H14 Z M5 14 H10 V19 H5 Z M16.5 13.5 V19.5 M13.5 16.5 H19.5", false),
        ["calc"] = ("M6.5 3.5 H17.5 A2 2 0 0 1 19.5 5.5 V18.5 A2 2 0 0 1 17.5 20.5 H6.5 A2 2 0 0 1 4.5 18.5 V5.5 A2 2 0 0 1 6.5 3.5 Z M8 8 H16 M8.5 13 H8.51 M12 13 H12.01 M15.5 13 H15.51 M8.5 16.5 H8.51 M12 16.5 H12.01 M15.5 16.5 H15.51", false),
        ["speed"] = ("M4.5 17 A8.5 8.5 0 1 1 19.5 17 M12 13.5 L15.5 9.5 M12 13.4 A0.6 0.6 0 1 1 11.99 13.4", false),
        ["shot"] = ("M4 9 L4 5 L8 5 M16 5 L20 5 L20 9 M20 15 L20 19 L16 19 M8 19 L4 19 L4 15 M12 9 A3 3 0 1 1 11.99 9 Z", false),
        ["record"] = ("M12 4 A8 8 0 1 1 11.99 4 Z M12 9.5 A2.5 2.5 0 1 1 11.99 9.5 Z M12 11 A1 1 0 1 1 11.99 11 Z", false),
        ["drop"] = ("M13.2 7.6 L16.4 10.8 M12.4 8.4 L15.6 11.6 L8.4 18.8 L5 19 L5.2 15.6 Z M14 8.6 L16.4 5.4 A2 2 0 0 1 18.8 7.8 L15.4 10", false),
        ["case"] = ("M4 8 L20 8 L20 19 L4 19 Z M9 8 L9 5 L15 5 L15 8 M4 12.8 L20 12.8", false),
        ["book"] = ("M12 7 C10 5.4 7 5 4 5.4 L4 18 C7 17.6 10 18 12 19.6 C14 18 17 17.6 20 18 L20 5.4 C17 5 14 5.4 12 7 Z M12 7 L12 19.4", false),
        ["lock"] = ("M6 11 L18 11 L18 20 L6 20 Z M8.5 11 L8.5 8 A3.5 3.5 0 0 1 15.5 8 L15.5 11", false),
        ["unlock"] = ("M6 11 L18 11 L18 20 L6 20 Z M8.5 11 L8.5 6.5 A3.5 3.5 0 0 1 15.5 6.5 L15.5 7.6", false),
        ["calendar"] = ("M4.5 6.5 L19.5 6.5 L19.5 19.5 L4.5 19.5 Z M4.5 10.5 L19.5 10.5 M8.5 4 L8.5 7.5 M15.5 4 L15.5 7.5", false),
        ["note"] = ("M5 19 L5.6 15.4 L15.6 5.4 L18.6 8.4 L8.6 18.4 Z M13.4 7.6 L16.4 10.6", false),
        ["headphones"] = ("M4.5 15 L4.5 12.5 A7.5 7.5 0 0 1 19.5 12.5 L19.5 15 M4.5 14 L7.5 14 L7.5 20 L4.5 20 Z M16.5 14 L19.5 14 L19.5 20 L16.5 20 Z", false),
        ["gamepad"] = ("M7.5 7.5 L16.5 7.5 A5 5 0 0 1 21 13 L20.5 17 L17.5 17 L15.5 14.5 L8.5 14.5 L6.5 17 L3.5 17 L3 13 A5 5 0 0 1 7.5 7.5 Z M8.5 9.7 L8.5 12.3 M7.2 11 L9.8 11 M15.5 11 L15.5 11.1", false),
        ["keyboard"] = ("M3.5 7 L20.5 7 L20.5 17 L3.5 17 Z M7 10.5 L7 10.6 M10.3 10.5 L10.3 10.6 M13.7 10.5 L13.7 10.6 M17 10.5 L17 10.6 M8.5 14 L15.5 14", false),
        ["mouse"] = ("M12 3.5 A5.5 5.5 0 0 1 17.5 9 L17.5 15 A5.5 5.5 0 0 1 6.5 15 L6.5 9 A5.5 5.5 0 0 1 12 3.5 Z M12 7 L12 10", false),
        ["folder"] = ("M3.5 7.5 A1.8 1.8 0 0 1 5.3 5.7 L9.2 5.7 L11.4 8 L18.7 8 A1.8 1.8 0 0 1 20.5 9.8 L20.5 16.7 A1.8 1.8 0 0 1 18.7 18.5 L5.3 18.5 A1.8 1.8 0 0 1 3.5 16.7 Z", false),
        ["phone"] = ("M8 3.5 L16 3.5 L16 20.5 L8 20.5 Z M11 17.7 L13 17.7", false),
        ["bluetooth"] = ("M7 7.8 L16.5 16 L12 20.5 L12 3.5 L16.5 8 L7 16.2", false),
        ["mic"] = ("M12 3.5 A2.8 2.8 0 0 1 14.8 6.3 L14.8 11 A2.8 2.8 0 0 1 9.2 11 L9.2 6.3 A2.8 2.8 0 0 1 12 3.5 Z M6 11 A6 6 0 0 0 18 11 M12 17 L12 20.5", false),
        ["micoff"] = ("M9.2 9 L9.2 6.3 A2.8 2.8 0 0 1 14.8 6.3 L14.8 10.6 M9.6 12.6 A2.8 2.8 0 0 0 12 13.8 M6 11 A6 6 0 0 0 15.4 15.9 M17.8 12.6 A6 6 0 0 0 18 11 M12 17 L12 20.5 M4.5 4.5 L19.5 19.5", false),
        ["deaf"] = ("M4.5 15 L4.5 12.5 A7.5 7.5 0 0 1 7 6.9 M9.6 5.4 A7.5 7.5 0 0 1 19.5 12.5 L19.5 15 M4.5 14 L7.5 14 L7.5 20 L4.5 20 Z M16.5 16.5 L16.5 20 L19.5 20 M4 4 L20 20", false),
        ["hangup"] = ("M3.5 14.5 C3.5 9 20.5 9 20.5 14.5 L20.5 16 L15.8 15 L15.5 12.4 C13.5 11.7 10.5 11.7 8.5 12.4 L8.2 15 L3.5 16 Z", true),
        ["talk"] = ("M4 5 L15.5 5 L15.5 13 L9.5 13 L6.5 16 L6.5 13 L4 13 Z M18 9 L20.5 9 L20.5 16.5 L18.5 16.5 L18.5 19.5 L15.5 16.5 L11.5 16.5", false),
        ["camera"] = ("M3.5 7.5 L15 7.5 L15 16.5 L3.5 16.5 Z M15 11 L20.5 8 L20.5 16 L15 13", false),
        ["grab"] = ("M4 8.5 L4 4.5 L8 4.5 M16 4.5 L20 4.5 L20 8.5 M20 15.5 L20 19.5 L16 19.5 M8 19.5 L4 19.5 L4 15.5 M8.5 9 L15.5 9 M12 9 L12 15.5", false),
        ["bell"] = ("M6 16.5 L6 11 A6 6 0 0 1 18 11 L18 16.5 L19.5 16.5 L4.5 16.5 Z M10.3 19.5 L13.7 19.5", false),
        ["mail"] = ("M4 7.5 A2 2 0 0 1 6 5.5 L18 5.5 A2 2 0 0 1 20 7.5 L20 16.5 A2 2 0 0 1 18 18.5 L6 18.5 A2 2 0 0 1 4 16.5 Z M4.6 7 L12 13 L19.4 7", false),
        ["down"] = ("M12 4 L12 14.5 M7.5 10.5 L12 15 L16.5 10.5 M5 19.5 L19 19.5", false),
        ["cup"] = ("M5 9 L16 9 L16 14.5 A4 4 0 0 1 12 18.5 L9 18.5 A4 4 0 0 1 5 14.5 Z M16 10.5 L17.5 10.5 A2.2 2.2 0 0 1 17.5 15 L16 15 M8.5 3.5 L8.5 6 M12.5 3.5 L12.5 6", false),
        ["sun"] = ("M12 8 A4 4 0 1 1 11.99 8 Z M12 3 L12 5 M12 19 L12 21 M3 12 L5 12 M19 12 L21 12 M5.6 5.6 L7 7 M17 17 L18.4 18.4 M18.4 5.6 L17 7 M7 17 L5.6 18.4", false),
        ["weather"] = ("M7.4 19.5 A3.7 3.7 0 0 1 7.4 12.1 A4.7 4.7 0 0 1 16.2 13 A3.3 3.3 0 0 1 16.2 19.5 Z M12.6 6.9 A3.8 3.8 0 0 1 19.2 10.9 M15.8 2.4 L15.8 3.9 M21.9 8.5 L20.6 8.9 M20.8 4 L19.8 5 M10.9 4 L11.8 5", false),
        ["cloud"] = ("M7.5 18 A4 4 0 0 1 7.5 10 A5 5 0 0 1 17 11 A3.5 3.5 0 0 1 17 18 Z", false),
        ["rain"] = ("M7.5 14.5 A4 4 0 0 1 7.5 6.5 A5 5 0 0 1 17 7.5 A3.5 3.5 0 0 1 17 14.5 Z M8.5 17.5 L7.5 20.5 M12.5 17.5 L11.5 20.5 M16.5 17.5 L15.5 20.5", false),
        ["snow"] = ("M7.5 14.5 A4 4 0 0 1 7.5 6.5 A5 5 0 0 1 17 7.5 A3.5 3.5 0 0 1 17 14.5 Z M8 18 L8 18.1 M12 20 L12 20.1 M16 18 L16 18.1", false),
        ["storm"] = ("M7.5 14.5 A4 4 0 0 1 7.5 6.5 A5 5 0 0 1 17 7.5 A3.5 3.5 0 0 1 17 14.5 Z M13 12.5 L10.5 17 L13.5 17 L11.5 21", false),
        ["fog"] = ("M5 8 L19 8 M7 12 L21 12 M4 16 L16 16", false),
        ["sunrise"] = ("M7.6 17 A4.4 4.4 0 0 1 16.4 17 M3.5 17 L20.5 17 M7 20.5 L17 20.5 M12 9 L12 3.5 M9.4 6 L12 3.4 L14.6 6 M5.2 11.2 L6.4 12.3 M18.8 11.2 L17.6 12.3", false),
        ["sunset"] = ("M7.6 17 A4.4 4.4 0 0 1 16.4 17 M3.5 17 L20.5 17 M7 20.5 L17 20.5 M12 3.5 L12 9 M9.4 6.5 L12 9.1 L14.6 6.5 M5.2 11.2 L6.4 12.3 M18.8 11.2 L17.6 12.3", false),
        ["caps"] = ("M12 4.5 L19 12 L15.5 12 L15.5 16 L8.5 16 L8.5 12 L5 12 Z M8.5 19.5 L15.5 19.5", false),
        ["find"] = ("M10.8 4.6 A6.2 6.2 0 1 1 10.79 4.6 Z M15.4 15.4 L19.8 19.8", false),
        ["app"] = ("M5 5 L10.5 5 L10.5 10.5 L5 10.5 Z M13.5 5 L19 5 L19 10.5 L13.5 10.5 Z M5 13.5 L10.5 13.5 L10.5 19 L5 19 Z M13.5 13.5 L19 13.5 L19 19 L13.5 19 Z", false),
        ["file"] = ("M6.5 4 L13.5 4 L17.5 8 L17.5 20 L6.5 20 Z M13 4.3 L13 8.5 L17.2 8.5", false),
        ["sum"] = ("M6 8.5 L18 8.5 M6 15.5 L18 15.5", false),
        ["music"] = ("M9 17.5 L9 6.6 L19 4.4 L19 15.3 M6.5 15 A2.5 2.5 0 1 1 6.49 15 Z M16.5 12.8 A2.5 2.5 0 1 1 16.49 12.8 Z", false),
        ["shuffle"] = ("M3.8 7.5 L6.4 7.5 C11.2 7.5 12.4 16.5 16.6 16.5 L20 16.5 M3.8 16.5 L6.4 16.5 C8.2 16.5 9.4 15.2 10.4 13.6 M13 10.2 C13.9 8.7 15 7.5 16.6 7.5 L20 7.5 M17.5 5 L20 7.5 L17.5 10 M17.5 14 L20 16.5 L17.5 19", false),
        ["repeat"] = ("M4.5 11.5 L4.5 10.5 A3.5 3.5 0 0 1 8 7 L19 7 M16.4 4.4 L19 7 L16.4 9.6 M19.5 12.5 L19.5 13.5 A3.5 3.5 0 0 1 16 17 L5 17 M7.6 14.4 L5 17 L7.6 19.6", false),
        ["repeat1"] = ("M4.5 11.5 L4.5 10.5 A3.5 3.5 0 0 1 8 7 L19 7 M16.4 4.4 L19 7 L16.4 9.6 M19.5 12.5 L19.5 13.5 A3.5 3.5 0 0 1 16 17 L5 17 M7.6 14.4 L5 17 L7.6 19.6 M11 10.9 L12.4 10 L12.4 14.2", false),
        ["words"] = ("M4.5 7 L15 7 M4.5 12 L19.5 12 M4.5 17 L12 17", false),
        ["zip"] = ("M4.5 7.5 L19.5 7.5 L19.5 19.5 L4.5 19.5 Z M6.5 4.5 L17.5 4.5 M12 10.5 L12 16.5 M9.5 14 L12 16.5 L14.5 14", false),
        ["shrink"] = ("M4.5 19.5 L10 14 M10 18.5 L10 14 L5.5 14 M19.5 4.5 L14 10 M14 5.5 L14 10 L18.5 10", false),
        ["swap"] = ("M5 8.5 L18.5 8.5 M15 5 L18.5 8.5 L15 12 M19 15.5 L5.5 15.5 M9 12 L5.5 15.5 L9 19", false),
        ["tick"] = ("M5.5 12.5 L10 17 L18.5 7.5", false),
        ["wifi"] = ("M3.5 9.8 A12.2 12.2 0 0 1 20.5 9.8 M6.6 13.2 A7.7 7.7 0 0 1 17.4 13.2 M9.7 16.4 A3.4 3.4 0 0 1 14.3 16.4 M12 19.2 L12 19.3", false),
        ["person"] = ("M12 4.5 A3.8 3.8 0 1 1 11.99 4.5 Z M4.8 19.8 A7.3 7.3 0 0 1 19.2 19.8", false),
        ["bolt"] = ("M13.5 3.5 L6.5 13 L11.5 13 L10.5 20.5 L17.5 11 L12.5 11 Z", false),
        ["battery"] = ("M3 7.5 L18.5 7.5 L18.5 16.5 L3 16.5 Z M21.4 10.8 L21.4 13.2 M6.6 11 L6.6 13 M10 11 L10 13", false),
        ["more"] = ("M4.2 9.9 A2.1 2.1 0 1 1 4.19 9.9 Z M12 9.9 A2.1 2.1 0 1 1 11.99 9.9 Z M19.8 9.9 A2.1 2.1 0 1 1 19.79 9.9 Z", true),
        ["chip"] = ("M7 7 L17 7 L17 17 L7 17 Z M10.2 10.2 L13.8 10.2 L13.8 13.8 L10.2 13.8 Z M10 7 L10 4 M14 7 L14 4 M10 17 L10 20 M14 17 L14 20 M7 10 L4 10 M7 14 L4 14 M17 10 L20 10 M17 14 L20 14", false),
        ["ethernet"] = ("M4 5 L20 5 L20 16 L16.5 16 L16.5 19 L7.5 19 L7.5 16 L4 16 Z M8.5 5 L8.5 8.5 M12 5 L12 8.5 M15.5 5 L15.5 8.5", false),
        ["screen"] = ("M3.5 5 L20.5 5 L20.5 16 L3.5 16 Z M9 20 L15 20 M12 16 L12 20", false),
        ["photo"] = ("M4.5 7.5 L8 7.5 L9.8 4.8 L14.2 4.8 L16 7.5 L19.5 7.5 A1.8 1.8 0 0 1 21.3 9.3 L21.3 17.7 A1.8 1.8 0 0 1 19.5 19.5 L4.5 19.5 A1.8 1.8 0 0 1 2.7 17.7 L2.7 9.3 A1.8 1.8 0 0 1 4.5 7.5 Z M12 9.9 A3.3 3.3 0 1 1 11.99 9.9 Z", false),
        ["globe"] = ("M12 3 A9 9 0 1 1 11.99 3 Z M3 12 L21 12 M12 3 C6.8 8.2 6.8 15.8 12 21 M12 3 C17.2 8.2 17.2 15.8 12 21", false),
        ["moon"] = ("M19.5 14.2 A8 8 0 1 1 9.8 4.5 A6.4 6.4 0 0 0 19.5 14.2 Z", false),
    };
    static readonly Dictionary<string, SKPath> IconPaths = [];

    static void Icon(SKCanvas g, string name, float cx, float cy, float size, SKColor colour, double alpha)
    {
        if (alpha < 0.01) return;
        var (data, filled) = Icons[name];
        if (!IconPaths.TryGetValue(name, out var path)) IconPaths[name] = path = SKPath.ParseSvgPathData(data)!;
        g.Save();
        g.Translate(cx, cy);
        g.Scale(size / 24);
        g.Translate(-12, -12);
        using var ink = filled ? Ink(colour, alpha) : Line(colour, alpha, 1.75);
        g.DrawPath(path, ink);
        g.Restore();
    }

    void Slider(SKCanvas g, SKRect at, double part, double alpha, double grow = 0, SKColor? tint = null)
    {
        float h = at.Height + 2 * (float)grow, y = at.MidY - h / 2;
        using (var rail = Ink(White, alpha * 0.2)) g.DrawRoundRect(SKRect.Create(at.Left, y, at.Width, h), h / 2, h / 2, rail);
        using (var fill = Ink(tint ?? Accent, alpha)) if (part > 0.002) g.DrawRoundRect(SKRect.Create(at.Left, y, Math.Max(h, at.Width * (float)Math.Min(part, 1)), h), h / 2, h / 2, fill);
    }

    /// <summary>A rounded button with a word on it. The strong one is white with black text, one that is chosen among others is only lighter than those.</summary>
    void Pill(SKCanvas g, SKRect at, string text, double alpha, Do what, int which = 0, bool strong = false, bool chosen = false)
    {
        if (alpha < 0.01) return;
        double hover = Hover(what, which);
        // A button that does the opposite once it was pressed is still the same button.
        var name = what is Do.Setting ? $"{what} {which / 10}" : (what is Do.Key or Do.Locate || what == Do.Agenda && which != 2) ? $"{what}" : $"{what} {which}";
        double light = Seen("pill " + name, strong, 16), picked = Seen("picked " + name, chosen, 16);
        Push(g, at, what, which);
        using (var back = Ink(White, alpha * Lerp(Lerp(0.09, 0.26, picked) + 0.08 * hover, 1 - 0.14 * hover, light))) g.DrawRoundRect(at, at.Height / 2, at.Height / 2, back);
        Turn(g, name, text, alpha, at, (word, x) => Text.Draw(g, word, at.MidX - Text.Width(word, 13, Semi) / 2, at.MidY + 4.6f, 13, Mix(White, SKColors.Black, light), x, Semi));
        g.Restore();
        Spot(at, what, which);
    }

    void Words(SKCanvas g, string text, double alpha) => Text.Draw(g, text, L + 2, 184, 12, White, alpha * 0.5);

    /// <summary>A quiet word at the bottom right.</summary>
    void Link(SKCanvas g, string text, double alpha, Do what)
    {
        Quietly(g, text, R - 2, 184, alpha, what);
    }

    void SmallButton(SKCanvas g, string icon, float cx, float cy, double alpha, Do what, int which)
    {
        if (alpha < 0.01) return;
        PushSmall(g, cx, cy, what, which);
        using (var back = Ink(Mix(new SKColor(60, 60, 60), new SKColor(84, 84, 84), Hover(what, which)), alpha * (0.95 + 0.05 * Hover(what, which)))) g.DrawCircle(cx, cy, 10.5f, back);
        Icon(g, icon, cx, cy, 13, White, alpha * (0.75 + 0.25 * Hover(what, which)));
        g.Restore();
        if (alpha > 0.5) Spot(SKRect.Create(cx - 12, cy - 12, 24, 24), what, which);
    }

    // ---- pages ----

    void Pages(SKCanvas g, float w)
    {
        double a = _rest * Ramp(_open, 0.25, 0.95);
        if (a < 0.01) return;
        // No larger than what is seen of it, because all of it gets blurred.
        var area = new SKRect(-w / 2, 44, w / 2, Math.Max(40, (float)_h.X));
        void Show(Page page, double shown, Action<SKCanvas, double> draw)
        {
            // Sideways between pages, from the side of its tab. Upwards when the notch opens.
            if (shown < 0.01) return;
            int from = _hot.Count;
            double seen = Smooth(shown);
            g.Save();
            g.Translate((float)_pageX[(int)page].X, 0);
            // Sideways it only fades. Out of focus as well, two pages at once would take longer than a picture has time.
            if (_open > 0.97) { if (seen * a > 0.01) draw(g, seen * a); }
            else Soft(g, seen * a, 0, 10, page == Page.Welcome ? new(area.Left, 0, area.Right, area.Bottom) : area, g => draw(g, seen * a));
            g.Restore();
            // Only the page that is staying can be clicked, not one that is on its way out.
            if (page != Page || shown < 0.5) _hot.RemoveRange(from, _hot.Count - from);
        }
        // What is on it grows and shrinks a little along with the notch.
        float grown = Lerp(0.95, 1, Ramp(_open, 0.2, 1));
        g.Save();
        if (Seen("tour", Touring, 14) is > 0.01 and var toured) g.ClipRect(new SKRect(-OpenW, 0, OpenW, (float)(_h.X - TourRoom * toured)));
        g.Scale(grown, grown, 0, 38);
        Show(Page.Home, _page[0], (g, x) => Home(g, x));
        Show(Page.Music, _page[(int)Page.Music], (g, x) => MusicFace(g, x));
        Show(Page.More, _page[(int)Page.More], (g, x) => Others(g, x));
        Show(Page.Copy, _page[1], (g, x) => Lowered(g, TrayLow, () => Copied(g, x)));
        Show(Page.Shelf, _page[2], (g, x) => Lowered(g, TrayLow, () => Shelved(g, x)));
        Show(Page.Timer, _page[3], (g, x) => Lowered(g, Low, () => TimerPage(g, x)));
        Show(Page.Quick, _page[4], (g, x) => Panel(g, x));
        Show(Page.Settings, _page[5], (g, x) => Lowered(g, Low, () => Options(g, x)));
        Show(Page.Claude, _page[6], (g, x) => Lowered(g, Low, () => AgentsPage(g, x)));
        Show(Page.Calendar, _page[8], (g, x) => Month(g, x));
        Show(Page.Note, _page[9], (g, x) => Lowered(g, TrayLow, () => Writing(g, x)));
        Show(Page.Snippets, _page[(int)Page.Snippets], (g, x) => Lowered(g, TrayLow, () => Snipping(g, x)));
        Show(Page.Find, _page[10], (g, x) => Lowered(g, Low, () => Finding(g, x)));
        Show(Page.Mirror, _page[11], (g, x) => Lowered(g, Low, () => Mirrored(g, x)));
        Show(Page.Mixer, _page[12], (g, x) => Lowered(g, Low, () => Mixer(g, x)));
        Show(Page.Desktop, _page[13], (g, x) => Lowered(g, Low, () => DeskPage(g, x)));
        Show(Page.Weather, _page[14], (g, x) => Sky(g, x));
        Show(Page.Discord, _page[(int)Page.Discord], (g, x) => Lowered(g, Low, () => DiscordPage(g, x)));
        Show(Page.Tools, _page[(int)Page.Tools], (g, x) => Lowered(g, Low, () => ToolsPage(g, x)));
        Show(Page.Calc, _page[(int)Page.Calc], (g, x) => Lowered(g, Low, () => CalcPage(g, x)));
        Show(Page.Voice, _page[(int)Page.Voice], (g, x) => Lowered(g, Low, () => VoiceNotes(g, x)));
        Show(Page.Computer, _page[(int)Page.Computer], (g, x) => Lowered(g, Low, () => ComputerPage(g, x)));
        Show(Page.Speed, _page[(int)Page.Speed], (g, x) => Lowered(g, Low, () => SpeedPage(g, x)));
        Show(Page.Guide, _page[(int)Page.Guide], (g, x) => Lowered(g, Low, () => GuidePage(g, x)));
        Show(Page.Talk, _page[(int)Page.Talk], (g, x) => TalkPage(g, x));
        Show(Page.Welcome, _page[7], (g, x) => Greet(g, x));
        TraySwitch(g, a);
        g.Restore();
        Caption(g, a);

        float wide = Math.Min(w / OpenW, 1); // the tabs spread out as it opens
        double tabs = a * (1 - _page[7]);
        if (tabs < 0.01) return;
        DrawTabs(g, wide, tabs);
        MicButton(g, tabs * Ramp(_open, 0.7, 1));
        TalkButton(g, tabs * Ramp(_open, 0.7, 1));
        Ringed(g, tabs * Ramp(_open, 0.7, 1));
        UsedBy(g, tabs * Ramp(_open, 0.7, 1));
    }

    const float OpenW = (float)OpenWidth;
    /// <summary>Every page that can have a tab, in their usual order.</summary>
    static readonly (Page, string)[] TabIcons = [(Page.Home, "home"), (Page.Music, "music"), (Page.Quick, "quick"), (Page.Tray, "shelf"), (Page.Calendar, "calendar"), (Page.Weather, "weather"), (Page.Desktop, "screen"), (Page.Timer, "timer"), (Page.Tools, "tools"), (Page.Find, "find"), (Page.Claude, "spark"), (Page.More, "more"), (Page.Settings, "gear")];
    int _cameFrom;
    /// <summary>The pages that Ctrl+Alt with a number open. Weather came last, so that the others keep theirs. The tenth has the 0.</summary>
    public static readonly Page[] Keyed = [Page.Home, Page.Quick, Page.Find, Page.Copy, Page.Shelf, Page.Timer, Page.Calendar, Page.Note, .. Edition.Ai ? [Page.Claude] : Array.Empty<Page>(), Page.Weather];

    /// <summary>A small card on the home page.</summary>
    /// <param name="Page">Where a click goes, with the group if that's the settings.</param>
    sealed record Glimpse(string Icon, string Main, string More, Page Page, string Group = "", double? Ring = null, bool Bad = false, int Mode = 0);

    /// <summary>What runs right now, then the next event, and the battery. Nothing else: the rest has a page of its own.</summary>
    List<Glimpse> Glimpses
    {
        get
        {
            var all = new List<Glimpse>();
            var c = CultureInfo.CurrentCulture;
            if (Timer.Active) all.Add(new("timer", Minutes(Math.Ceiling(Timer.Left(Clock.ToUniversalTime()).TotalSeconds)), Timer.Paused ? "Timer, paused" : "Timer", Page.Timer));
            if (Watch.Active) all.Add(new("timer", Minutes(Math.Floor(Watch.Time(Clock.ToUniversalTime()).TotalSeconds)), Watch.Running ? "Stopwatch" : "Paused", Page.Timer, Mode: 1));
            if (Downloading > 0) all.Add(new("down", Downloading == 1 ? "1 download" : Downloading + " downloads", "Coming in", Page.Home));
            // One that is near has a card of its own below.
            if (Settings.Calendar && Soon == null) all.Add(Next is { } m ? new("calendar", m.Title, Agenda.When(m, Clock), Page.Calendar) : new("calendar", "Week " + ISOWeek.GetWeekOfYear(Clock), Clock.ToString("MMMM", c), Page.Calendar));
            if (Power.Percent is { } p) all.Add(new(Power.PluggedIn ? "bolt" : "battery", p + "%", PowerWords.Trim() is { Length: > 0 } more ? char.ToUpper(more[0], c) + more[1..] : "Battery", Page.Quick, Bad: p <= 20 && !Power.PluggedIn));
            return all.Count > 2 ? [all[0], all[^1]] : all;
        }
    }

    /// <summary>Rain that is on its way, or else when the sun comes up or goes down next.</summary>
    Glimpse? Outside
    {
        get
        {
            var utc = Clock.ToUniversalTime();
            if (Weather is { Rain: { } wet } w && (wet - utc).TotalMinutes is > 1 and < 180 and var min)
                return new(w.Degrees <= (Settings.Fahrenheit ? 33 : 0.5) ? "snow" : "rain", w.Degrees <= (Settings.Fahrenheit ? 33 : 0.5) ? "Snow" : "Rain", min < 60 ? $"In about {Math.Max(5, Math.Round(min / 5) * 5):0} min" : "Around " + Times.Digits(wet.ToLocalTime()), Page.Weather);
            if (Weather == null || Settings.Spot is not { } at || Sun.Next(at.Lat, at.Lon, utc, t => t is SunTurn.Sunrise or SunTurn.Sunset) is not { } next) return null;
            // In the time of that town, like the weather page.
            return new(next.Turn == SunTurn.Sunrise ? "sunrise" : "sunset", $"{next.Turn} {Times.Digits(next.At + Weather.Offset)}", In(next.At - utc), Page.Weather);
            static string In(TimeSpan left) => left.TotalHours >= 1 ? $"In {Math.Floor(left.TotalHours):0} h {left.Minutes} min" : $"In {Math.Ceiling(left.TotalMinutes):0} min";
        }
    }

    /// <summary>Goes where a card on the home page leads.</summary>
    public void FollowCard(int i)
    {
        var all = Glimpses;
        if (i < 0 || i >= all.Count) return;
        if (all[i].Group != "") GoGroup(Array.IndexOf(Settings.Groups, all[i].Group));
        if (all[i].Page == Page.Timer) TimerMode = all[i].Mode;
        // The battery is with the numbers of this PC, the devices are on the first part.
        if (all[i].Page == Page.Quick) ControlsPart = all[i].Icon is "battery" or "bolt" ? 2 : 0;
        Go(all[i].Page);
    }

    // ---- the note, and typing ----

    const float WriteSize = 13.5f, WriteW = R - L - 28, WriteLine = 19;
    const int WriteRows = 6;
    static readonly SKRect Paper = new(L, Top, R, 180);

    void Writing(SKCanvas g, double a)
    {
        bool on = NoteText.Focused;
        Tile(g, Paper, 14, a, Lerp(0.09 + 0.03 * Hover(Do.Type), 0.13, Seen("writing", on)));
        Spot(Paper, Do.Type);
        var rows = NoteText.Rows(WriteSize, WriteW);
        var (row, x) = NoteText.Where(WriteSize, WriteW);
        int top = NoteTop;
        g.Save();
        g.ClipRect(new SKRect(Paper.Left, Paper.Top + 2, Paper.Right, Paper.Bottom - 2));
        if (NoteText.Text == "" && !on) Text.Draw(g, "Click to write something down", L + 14, 80, WriteSize, White, a * 0.45);
        for (int i = top; i < Math.Min(rows.Count, top + WriteRows); i++)
            Text.Draw(g, NoteText.Text.Substring(rows[i].From, rows[i].Length).TrimEnd(), L + 14, 80 + (i - top) * WriteLine, WriteSize, White, a * 0.95);
        if (on) Caret(g, L + 14 + x, 80 + (row - top) * WriteLine, a);
        g.Restore();
        Text.Draw(g, on ? "Saved as you type" : "It stays here until you clear it", L + 2, 201, 12, White, a * 0.5);
        UndoButton(g, Page.Note, SKRect.Create(R - UndoW, 184, UndoW, 26), a);
        double some = Seen("note there", NoteText.Text != "");
        if (some < 0.01) return;
        int from = _hot.Count;
        float room = (UndoW + 8) * (float)UndoSeen(Page.Note);
        Quietly(g, "Clear", R - 2 - room, 201, a * some, Do.ClearNote);
        Quietly(g, "Copy", R - 50 - room, 201, a * some, Do.CopyNote);
        if (Settings.Snippets) Quietly(g, "Save as snippet", R - 94 - room, 201, a * some, Do.SnipFromNote);
        if (NoteText.Text == "") _hot.RemoveRange(from, _hot.Count - from);
    }

    /// <summary>The first row in view: always such that the caret is.</summary>
    int NoteTop { get { int row = NoteText.Where(WriteSize, WriteW).Row; return _noteTop = Math.Clamp(_noteTop, Math.Max(0, row - WriteRows + 1), row); } }
    int _noteTop;

    void Caret(SKCanvas g, float x, float baseline, double a)
    {
        if (Clock.Millisecond >= 500 && _time - _typedAt > 0.5) return;
        using var ink = Ink(Accent, a);
        g.DrawRoundRect(SKRect.Create(x, baseline - 12.5f, 1.8f, 16), 0.9f, 0.9f, ink);
    }
    double _typedAt;
    public void Typed() => _typedAt = _time;

    /// <summary>Starts typing where the pointer clicked.</summary>
    public void PutCaret(Hot hot, double x, double y)
    {
        NoteText.Focused = hot.What == Do.Type;
        Town.Focused = hot.What == Do.Town;
        Query.Focused = hot.What == Do.Query;
        Remind.Focused = hot.What == Do.Remind;
        SnipName.Focused = hot.What == Do.SnipName;
        SnipText.Focused = hot.What == Do.SnipText;
        PutSnippetCaret(x, y);
        ToolQuery.Focused = hot.What == Do.ToolType;
        if (ToolQuery.Focused) ToolQuery.End();
        CalcLine.Focused = hot.What == Do.Calc;
        if (Remind.Focused) Remind.End();
        if (Query.Focused) Query.End();
        if (NoteText.Focused) NoteText.PutCaret(NoteTop + (int)Math.Floor((y - TrayLow - 66) / WriteLine), (float)x - L - 14, WriteSize, WriteW);
        if (Town.Focused) Town.End();
        Typed();
    }
    public void CaretUp(int rows) => NoteText.Up(rows, WriteSize, WriteW);

    void Empty(SKCanvas g, string title, string more, double a, double lit = 0)
    {
        var box = new SKRect(L, Top, R, Top + CardH + 14);
        using (var line = Line(White, a * Lerp(0.25, 0.9, lit), 1.4))
        using (var dash = SKPathEffect.CreateDash([6, 6], 0)) { line.PathEffect = dash; g.DrawRoundRect(box, 14, 14, line); }
        Turn(g, more, title, a, box, (word, x) => Text.Draw(g, word, -Text.Width(word, 15, Semi) / 2, 112, 15, White, x, Semi));
        Text.Draw(g, more, -Text.Width(more, 12.5f, SKFontStyleWeight.Normal) / 2, 132, 12.5f, White, a * 0.55);
    }

    /// <summary>A row of cards that can be scrolled sideways, and swept out upwards. One in the hand is above the others.</summary>
    void Cards<T>(SKCanvas g, IReadOnlyList<T> things, Rail rail, float width, Page page, double a, Func<int, T, Hot> goes, Action<T, int, SKRect, double> draw)
    {
        float scroll = (float)_scroll[(int)page];
        int first = (int)(scroll / (width + Gap));
        g.Save();
        g.ClipRoundRect(new SKRoundRect(new SKRect(L - 4, Top - 2, R + 4, Top + CardH + 2), 20), SKClipOperation.Intersect, true);
        bool cut = true;
        foreach (var p in rail.Drawn.ToArray())
        {
            if (cut && p.Lift > 0) { g.Restore(); cut = false; }
            var at = SKRect.Create(L + (float)p.X.X - scroll, Top + (float)p.Y.X, width, CardH);
            if (at.Right <= L - 4 || at.Left >= R + 4) continue;
            Arrive(g, page, p.Place - first, k => InPlace(g, p, at, 20, a * k, seen =>
            {
                var does = p.Gone ? default : goes(p.Place, (T)p.Thing);
                BehindIt(g, at, p, true, "x", Red, 20, seen);
                g.Save();
                g.Translate(0, (float)p.Pull.X);
                draw((T)p.Thing, p.Gone ? -1 : p.Place, at, seen);
                g.Restore();
                if (page == Page) Swipes(Seen(at), p, true, does, CardH);
            }));
        }
        if (cut) g.Restore();
    }

    static SKRect Seen(SKRect r) => new(Math.Max(r.Left, L - 4), r.Top, Math.Min(r.Right, R + 4), r.Bottom);

    void Copied(SKCanvas g, double a)
    {
        if (_emptyCopy > 0.01) Empty(g, "Nothing copied yet", "Text and pictures you copy show up here.", a * _emptyCopy);
        Cards(g, Clips, _clipRail, ClipW, Page.Copy, a, (_, c) => new(Do.Forget, c.Id), (c, _, at, a) =>
        {
            Push(g, at, Do.Clip, c.Id);
            double here = Math.Max(Hover(Do.Clip, c.Id), Math.Max(Hover(Do.Pin, c.Id), Hover(Do.Forget, c.Id)));
            using var round = new SKRoundRect(at, 20);
            using (var back = Ink(White, a * (0.1 + 0.07 * here))) g.DrawRoundRect(round, back);
            Spot(Seen(at), Do.Clip, c.Id);
            if (c.Picture is { } pic)
            {
                g.Save();
                g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                float s = Math.Max(at.Width / pic.Width, at.Height / pic.Height), w = at.Width / s, h = at.Height / s;
                using var paint = Ink(White, a);
                g.DrawImage(pic, SKRect.Create((pic.Width - w) / 2, (pic.Height - h) / 2, w, h), at, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
                g.Restore();
            }
            else
            {
                // Beside the pin the words end earlier.
                var lines = Text.Wrap(c.Text, 12, at.Width - 42, 5);
                for (int n = 0; n < lines.Count; n++) Text.Draw(g, lines[n], at.Left + 13, at.Top + 24 + n * 16, 12, White, a * 0.92, room: at.Width - 24);
            }
            PinButton(g, "pin " + c.Id, c.Pinned, here, at, a, Do.Pin, c.Id);
            if (c.Picture == null && Settings.Snippets) SmallButton(g, "snippet", at.Left + 15, at.Bottom - 15, a * Math.Max(here, Hover(Do.SnipFromClip, c.Id)), Do.SnipFromClip, c.Id);
            SmallButton(g, "x", at.Right - 15, at.Bottom - 15, a * here, Do.Forget, c.Id);
            g.Restore();
        });
        UndoButton(g, Page.Copy, SKRect.Create(R - UndoW, 167, UndoW, 26), a);
        a *= 1 - _emptyCopy;
        if (a < 0.01) return;
        Words(g, Settings.PasteOnClick ? "Click to paste. Pin what you want to keep." : "Click to copy. Pin what you want to keep.", a);
        int from = _hot.Count;
        Quietly(g, "Clear", R - 2 - (UndoW + 8) * (float)UndoSeen(Page.Copy), 184, a, Do.ClearClips);
        if (Clips.Count == 0) _hot.RemoveRange(from, _hot.Count - from);
    }

    void Shelved(SKCanvas g, double a)
    {
        if (_drop > 0.01) DropZones(g, a);
        a *= 1 - Ramp(_drop, 0, 0.5);
        if (PhoneFace(g, ref a)) return;
        if (a < 0.01) return;
        if (_emptyShelf > 0.01) Empty(g, "Drop files here", Settings.DropTools ? "Keep them at hand, or zip, shrink and convert them." : "They stay where they are. This is a shortcut to them.", a * _emptyShelf);
        Cards(g, Files, _fileRail, FileW, Page.Shelf, a, (i, _) => new(Do.Unshelve, i), (f, i, at, a) =>
        {
            Push(g, at, Do.File, i);
            double here = Math.Max(Hover(Do.File, i), Math.Max(Hover(Do.Unshelve, i), Hover(Do.Phone, i)));
            Tile(g, at, 18, a, 0.09 + 0.05 * here);
            Spot(Seen(at), Do.File, i);
            double pictured = Seen("file icon " + f.Path, f.Icon != null);
            if (f.Icon is { } icon)
            {
                using var paint = Ink(White, a * pictured);
                float s = Math.Min(44f / icon.Width, 44f / icon.Height), w = icon.Width * s, h = icon.Height * s;
                g.DrawImage(icon, SKRect.Create(at.MidX - w / 2, at.Top + 35 - h / 2, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            }
            Icon(g, Path.HasExtension(f.Path) ? "file" : "folder", at.MidX, at.Top + 35, 38, White, a * 0.7 * (1 - pictured));
            bool one = f.More != "";
            var lines = Text.Wrap(f.Name, 12, at.Width - 14, one ? 1 : 2);
            for (int n = 0; n < lines.Count; n++) Below_(lines[n], at.Top + 75 + n * 14, 12, 1, Semi);
            if (one) Below_(f.More, at.Top + 90, 11, 0.62, SKFontStyleWeight.Normal);
            void Below_(string text, float y, float size, double k, SKFontStyleWeight weight) => Text.Draw(g, text, at.MidX - Math.Min(Text.Width(text, size, weight), at.Width - 12) / 2, y, size, White, a * k, weight, at.Width - 11);
            SmallButton(g, "x", at.Right - 14, at.Top + 14, a * here, Do.Unshelve, i);
            SmallButton(g, "phone", at.Left + 14, at.Top + 14, a * here, Do.Phone, i);
            g.Restore();
        });
        // What can be done with all of them at once.
        const float y = Top + CardH + Gap, tall = 44;
        float undo = (UndoW + Gap) * (float)UndoSeen(Page.Shelf), wide = (R - L - tall - 2 * Gap - undo) / 2;
        // Without any files left it's all there is below the empty tray.
        float alone = (float)_emptyShelf, high = Lerp(tall, 26, alone);
        UndoButton(g, Page.Shelf, SKRect.Create(R - UndoW - (tall + Gap) * (1 - alone), Lerp(y, 167, alone), UndoW, high), a);
        a *= 1 - _emptyShelf;
        if (a < 0.01) return;
        int from = _hot.Count;
        Wide(SKRect.Create(L, y, wide, tall), "phone", "Send to phone", Do.SendAll);
        Wide(SKRect.Create(L + wide + Gap, y, wide, tall), "zip", "Zip", Do.ZipAll);
        Wide(SKRect.Create(R - tall, y, tall, tall), "x", "", Do.ClearShelf);
        if (Files.Count == 0) _hot.RemoveRange(from, _hot.Count - from);

        void Wide(SKRect at, string icon, string text, Do what) => Arrive(g, Page.Shelf, 4, p =>
        {
            double k = a * p;
            Push(g, at, what);
            Tile(g, at, tall / 2, k, 0.09 + 0.06 * Hover(what));
            float words = text == "" ? 0 : Text.Width(text, 13, Semi) + 9, from = at.MidX - (18 + words) / 2;
            Icon(g, icon, from + 9, at.MidY + Hop(what), 18, White, k);
            Text.Draw(g, text, from + 27, at.MidY + 4.6f, 13, White, k, Semi);
            g.Restore();
            Spot(at, what);
        });
    }

    void Timing(SKCanvas g, double a)
    {
        var left = Timer.Left(Clock.ToUniversalTime());
        double part = Timer.Active ? left / Timer.Length : 1;
        bool soon = Timer.Active && left.TotalSeconds <= 10;
        const float cx = -146, cy = 151, r = 50;
        using (var rail = Line(White, a * 0.16, 6)) g.DrawCircle(cx, cy, r, rail);
        using (var arc = Line(soon ? Red : Accent, a * (Timer.Paused ? 0.5 : 1), 6))
            if (part > 0.0005) g.DrawArc(SKRect.Create(cx - r, cy - r, 2 * r, 2 * r), -90, 360 * (float)Math.Min(part, 0.99999), false, arc);
        var text = Minutes(Math.Ceiling(left.TotalSeconds));
        float size = text.Length > 5 ? 18 : 23;
        Roll(g, "timer left", text, cx - Text.Width(text, size, Semi) / 2, cy + size * 0.36f, size, soon ? Red : White, a, Semi, direct: RulerHeld);

        Turn(g, "timer", Timer.Paused ? "Paused" : Quiet ? "Focus" : Timer.Running ? "Counting down" : "Timer", a, new SKRect(-70, 88, R, 124), (text, x) => Text.Draw(g, text, -66, 112, 16, White, x, Semi));
        int focus = Settings.Find("Focus: no pop-ups while it runs");
        Pill(g, SKRect.Create(R - 104, 93, 102, 26), Settings.Focus ? "Focus is on" : "Focus", a, Do.Setting, focus * 10 + (Settings.Focus ? 0 : 1), chosen: Settings.Focus);
        double on = Ramp(_timerShown, 0.4, 1), off = 1 - Ramp(_timerShown, 0, 0.6);
        int from = _hot.Count;
        for (int i = 0; i < Presets.Length; i++)
        {
            int n = i;
            Arrive(g, Page.Timer, i, p => Pill(g, SKRect.Create(-66 + n * 68, 126, 60, 30), Presets[n] + " min", a * p * off, Do.Preset, n, chosen: Timer.Length.TotalMinutes == Presets[n]));
        }
        if (Timer.Active) _hot.RemoveRange(from, _hot.Count - from);
        Text.Draw(g, $"of {Timer.Length.TotalMinutes:0} minutes", -66, 134, 13.5f, White, a * 0.6 * on);
        Pill(g, SKRect.Create(-66, 168, 128, 34), Timer.Running ? "Pause" : Timer.Paused ? "Carry on" : "Start", a, Do.StartTimer, strong: true);
        from = _hot.Count;
        Pill(g, SKRect.Create(70, 168, 128, 34), "Stop", a * on, Do.ResetTimer);
        if (!Timer.Active) _hot.RemoveRange(from, _hot.Count - from);
        Text.Draw(g, "Scroll or drag to set", 78, 189, 12, White, a * 0.45 * off);
        Ruler(g, a);
    }

    // ---- coding agents ----

    public static readonly string[] ClaudeSteps = ["1.  Install Claude Code and sign in there, as usual.", "2.  Press Connect. It adds lines to Claude Code's settings.", "3.  Start a new Claude Code session. It shows up here."];

    /// <summary>The Claude page has five faces, which cross over into each other: the offer, a request, nothing going on, the list, and a whole answer.</summary>
    int Face => !Agents ? 0 : Ask != null ? 1 : Reading != null ? 4 : Sessions.Count == 0 ? 2 : 3;

    void AgentsPage(SKCanvas g, double a)
    {
        if (Ask != null) _lastAsk = Ask;
        var area = new SKRect(-OpenW / 2, 38, OpenW / 2, 340);
        if (Reading != null) _lastRead = Reading;
        int now = Face;
        for (int i = 0; i < _claude.Length; i++)
        {
            int face = i, from = _hot.Count;
            double seen = face == now ? Ramp(_claude[i], 0.2, 1) : Ramp(_claude[i], 0.45, 1);
            Soft(g, seen, 0, face == now ? 10 : -10, area, () => AgentsFace(g, face, a * seen));
            if (face != now) _hot.RemoveRange(from, _hot.Count - from);
        }
    }

    void AgentsFace(SKCanvas g, int face, double a)
    {
        if (face == 0)
        {
            const string title = "See what Claude Code is doing";
            Text.Draw(g, title, -Text.Width(title, 16, Semi) / 2, 74, 16, White, a, Semi);
            for (int i = 0; i < ClaudeSteps.Length; i++) Text.Draw(g, ClaudeSteps[i], L + 4, 96 + i * 17, 12.5f, White, a * 0.65, room: R - L - 4);
            Pill(g, SKRect.Create(-120, 150, 116, 30), "Connect", a, Do.Connect, 1, strong: true);
            Pill(g, SKRect.Create(4, 150, 116, 30), "I don't use it", a, Do.Connect, 0);
            return;
        }
        if (face == 1)
        {
            if (_lastAsk is not { } ask) return;
            Icon(g, "spark", L + 9, 63, 18, Tone(Doing.Asking), a);
            Text.Draw(g, "Claude " + ask.What, L + 26, 68, 15, White, a, Semi, 250);
            float w = Math.Min(Text.Width(ask.Project, 12.5f, SKFontStyleWeight.Normal), 110);
            Text.Draw(g, ask.Project, R - 2 - w, 68, 12.5f, White, a * 0.55, room: 111);
            var lines = LinesOf(ask.Detail);
            // Nobody should allow something they can't see all of. That is left to Claude Code's own window.
            bool whole = lines.Count <= MaxAskLines && !ask.Detail.EndsWith(ClaudeAsk.Cut);
            int shown = Math.Clamp(lines.Count, 1, MaxAskLines);
            float below = 94 + 18 * shown;
            Tile(g, new SKRect(L, 80, R, below), 14, a, 0.1);
            for (int i = 0; i < Math.Min(lines.Count, shown); i++) Text.Draw(g, lines[i], L + 14, 100 + i * 18, 12.5f, White, a * 0.95, room: R - L - 26);
            if (whole) Pill(g, SKRect.Create(L, below + 10, 128, 34), "Allow", a, Do.Allow, strong: true);
            else Text.Draw(g, "Too long to show", L + 8, below + 32, 13, White, a * 0.6);
            Pill(g, SKRect.Create(L + 136, below + 10, 128, 34), "Deny", a, Do.Deny);
            Pill(g, SKRect.Create(L + 272, below + 10, 128, 34), "In its window", a, Do.Later);
            // It opens by itself, so a click that was meant for something else doesn't count.
            if (_time - _askedAt < 0.8) _hot.RemoveAll(h => h.Hot.What is Do.Allow or Do.Deny or Do.Later);
            return;
        }
        if (face == 4)
        {
            if (_lastRead is not { } read) return;
            Text.Draw(g, read.Project, L + 4, 68, 15, White, a, Semi, 250);
            Text.Draw(g, read.Agent, R - 2 - Text.Width(read.Agent, 12.5f, SKFontStyleWeight.Normal), 68, 12.5f, White, a * 0.55);
            var words = LinesOf(read.Line);
            int shown = Math.Clamp(words.Count, 1, MaxAskLines);
            float below = 94 + 18 * shown;
            Tile(g, new SKRect(L, 80, R, below), 14, a, 0.1);
            for (int i = 0; i < Math.Min(words.Count, shown); i++) Text.Draw(g, words[i], L + 14, 100 + i * 18, 12.5f, White, a * 0.95, room: R - L - 26);
            Pill(g, SKRect.Create(L, below + 10, 128, 34), "Back", a, Do.Session, -1);
            return;
        }
        if (face == 2 || face == 3) Used(g, a);
        if (face == 2) { Empty(g, "All quiet", "Sessions you start from now on show up here.", a); return; }
        for (int i = 0; i < Math.Min(Sessions.Count, 3); i++)
        {
            var s = Sessions[i];
            float y = (float)Ease("session at " + s.Id, 52 + i * 41);
            int place = i;
            double seen = a * Come("sessions", s.Id);
            Arrive(g, Page.Claude, place, p => Row(s, place, y, seen * p));
        }

        void Row(ClaudeSession s, int i, float y, double a)
        {
            // An answer can be opened to read all of it.
            int nth = Sessions.ToList().IndexOf(s);
            bool whole = s.Doing == Doing.Done && s.Line.Length > 12;
            if (whole) Push(g, SKRect.Create(L, y, R - L, 36), Do.Session, nth); else g.Save();
            Tile(g, SKRect.Create(L, y, R - L, 36), 12, a, (0.1 + (whole ? 0.07 * Hover(Do.Session, nth) : 0)));
            if (whole) Spot(SKRect.Create(L, y, R - L, 36), Do.Session, nth);
            double breath = s.Doing == Doing.Working && !Calm ? 0.65 + 0.35 * Math.Sin(_time * 3.2 + i) : 1;
            if (s.Doing == Doing.Done) using (var tick = Line(Tone(Doing.Done), a, 2)) { using var p = SKPath.ParseSvgPathData("M-4.5 0.5 L-1.2 3.8 L4.8 -3.4")!; g.Save(); g.Translate(L + 18, y + 18); g.DrawPath(p, tick); g.Restore(); }
            else Icon(g, s.Doing == Doing.Failed ? "x" : "spark", L + 18, y + 18, s.Doing == Doing.Failed ? 17 : 15, Tone(s.Doing), a * (s.Doing == Doing.Waiting ? 0.4 : breath));
            float w = Text.Draw(g, s.Project, L + 34, y + 22.6f, 13, White, a, Semi, 120);
            var age = (Clock.ToUniversalTime() - s.At).TotalMinutes is var min && min < 1 ? "now" : min < 60 ? $"{(int)min} min" : $"{(int)min / 60} h";
            if (s.Agent != "Claude") age = s.Agent + ", " + age;
            float aw = Text.Width(age, 11.5f, SKFontStyleWeight.Normal);
            Text.Draw(g, age, R - 14 - aw, y + 22.4f, 11.5f, White, a * 0.45);
            Turn(g, "session " + s.Id, s.Line, a, new SKRect(L + 40 + w, y, R - 20 - aw, y + 36), (line, k) => Text.Draw(g, line, L + 44 + w, y + 22.6f, 12.5f, s.Doing is Doing.Asking or Doing.Failed ? Tone(s.Doing) : White, k * (s.Doing is Doing.Asking or Doing.Failed ? 1 : 0.65), room: R - 24 - aw - (L + 44 + w)));
            g.Restore();
        }
    }

    /// <summary>Blue while it works, green when it went well, red when it failed, unless someone chose other colours.</summary>
    public SKColor Tone(Doing d) => d switch { Doing.Working => Look.Colour(Settings.GlowBusy), Doing.Done => Look.Colour(Settings.GlowDone), Doing.Asking => Look.Colour(Settings.GlowAsk), Doing.Failed => Look.Colour(Settings.GlowFail), _ => White };

    /// <summary>How much of each plan has been used.</summary>
    void Used(SKCanvas g, double a)
    {
        if (NoLimits)
        {
            float y = 196 + (LimitRows - 1) * 24;
            Text.Draw(g, "Claude", L + 2, y, 12, White, a * 0.6);
            if (Settings.ClaudeLimits) Text.Draw(g, "Limits show after its next answer in a terminal", L + 58, y, 12, White, a * 0.5);
            else
            {
                Quietly(g, "Show my limits", L + 58 + Text.Width("Show my limits", 12, Semi), y, a, Do.Limits, dim: 0.8);
            }
        }
        for (int i = 0; i < Math.Min(Limits.Count, 2); i++)
        {
            var l = Limits[i];
            float y = 196 + i * 24;
            Text.Draw(g, l.Agent, L + 2, y, 12, White, a * 0.6);
            if (l.Hours is { } h) One("5 h", h, l.HoursReset, L + 58);
            if (l.Week is { } w) One("Week", w, l.WeekReset, 38);

            void One(string name, double used, DateTime? reset, float x)
            {
                Ring(g, x + 6, y - 4, 5.4f, 2.4f, used / 100, a);
                float at = x + 19 + Text.Draw(g, $"{name} {used:0}%", x + 19, y, 12, White, a, Semi);
                if (reset is { } r) Text.Draw(g, "until " + r.ToLocalTime().ToString(r - Clock.ToUniversalTime() > TimeSpan.FromHours(20) ? "ddd" : Times.Short, CultureInfo.CurrentCulture), at + 7, y, 12, White, a * 0.5);
            }
        }
    }

    List<int> GroupRows => [.. Enumerable.Range(0, Settings.Rows.Length).Where(i => Settings.Rows[i].Group == Settings.Groups[Group] && Settings.Rows[i].If?.Invoke(Settings) != false)];

    void Options(SKCanvas g, double a)
    {
        // The groups, with a capsule that glides to the chosen one.
        float x = L - 4;
        var at = new SKRect[Settings.Groups.Length];
        for (int i = 0; i < at.Length; i++)
        {
            float w = Text.Width(Settings.Groups[i], 12.5f, Semi) + 18;
            at[i] = SKRect.Create(x, 48, w, 26);
            x += w + 1.6f;
        }
        _group = Fade(_group, Group, _dt, 16);
        int low = (int)Math.Floor(_group), high = Math.Min(low + 1, at.Length - 1);
        double between = _group - low;
        using (var back = Ink(White, a * 0.17)) g.DrawRoundRect(new SKRect(Lerp(at[low].Left, at[high].Left, between), 48, Lerp(at[low].Right, at[high].Right, between), 74), 13, 13, back);
        for (int i = 0; i < at.Length; i++)
        {
            PushSmall(g, at[i].MidX, at[i].MidY, Do.Group, i);
            Text.Draw(g, Settings.Groups[i], at[i].Left + 9, 65.4f, 12.5f, White, a * Lerp(0.55 + 0.3 * Hover(Do.Group, i), 1, Math.Max(0, 1 - Math.Abs(_group - i))), Semi);
            g.Restore();
            Spot(at[i], Do.Group, i);
        }

        float lower = (float)_peek * PeekRoom, end = 278 + lower;
        DrawPeek(g, 80, a * _peek);
        g.Save();
        g.ClipRect(new SKRect(-OpenW / 2, 80 + lower, OpenW / 2, end));
        int from = _hot.Count;
        var rows = GroupRows;
        for (int n = 0; n < rows.Count; n++)
        {
            int row = rows[n];
            // One that only makes sense with what was just chosen comes in, and the ones below it make room.
            float cy = RowsFrom + lower + (float)Ease("option " + row, n, 14) * RowH - (float)_scroll[5] + RowH / 2 - 2;
            double comes = Settings.Rows[row].If == null ? 1 : Come("options " + Group, row + "");
            if (cy <= 64 + lower || cy >= end + 22) continue;
            Arrive(g, Page.Settings, n - (int)(_scroll[5] / RowH), p => Option(g, row, cy, a * p * comes * Ramp(cy, 78 + lower, 98 + lower) * Ramp(-cy, -end - 2, 20 - end)));
        }
        // Rows that have slid out of view can't be clicked.
        for (int i = _hot.Count - 1; i >= from; i--) if (_hot[i].Area.MidY < 82 + lower || _hot[i].Area.MidY > end) _hot.RemoveAt(i);
        g.Restore();
    }
    double _group;

    public void GoGroup(int group)
    {
        if (group == Group) return;
        // Its rows come in from the side the group is on.
        _cameSide = Math.Sign(group - Group);
        Group = group;
        ScrollToStart(Page.Settings);
        _cameAt[(int)Page.Settings] = _time;
    }

    readonly Dictionary<int, double> _switch = [];

    /// <summary>True when all the choices fit beside the row's name, so that one click picks any of them.</summary>
    static bool SideBySide(Settings.Row row) => row.Choices is { } all && (all.Length <= 3 || row.Fonts == null && all.Sum(c => Text.Width(c, 13, Semi) + 22) <= R - L - 30 - Text.Width(row.Label, 13.5f, SKFontStyleWeight.Normal));
    /// <summary>Whether a row steps through its choices with two arrows.</summary>
    public static bool Steps(Settings.Row row) => row.Choices != null && !row.Pictured && !SideBySide(row);

    void Option(SKCanvas g, int i, float cy, double seen)
    {
        var row = Settings.Rows[i];
        if (row.Words) { Text.Draw(g, row.Label, L + 4, cy + 1, 12, White, seen * 0.62, room: R - L - 8); return; }
        // Pointing at Find me tells how it does that.
        bool idle = row.Label == "Volume of notifications" && !Settings.OwnTone(Settings.Tone);
        seen *= Lerp(0.35, 1, Seen("row " + i, !idle));
        double how = row.Typed && TownTrouble == "" ? Hover(Do.Locate) : 0;
        TourLight(g, i, cy, seen);
        if (row.Typed && TownTrouble != "") Text.Draw(g, TownTrouble, L + 4, cy + 4.8f, 13, Red, seen, room: -28 - L);
        else Text.Draw(g, row.Label, L + 4, cy + 4.8f, 13.5f, White, seen * (1 - how));
        // A tick right behind the name of what has just changed.
        Disc(g, L + 4 + Text.Width(row.Label, 13.5f, SKFontStyleWeight.Normal) + 15, cy, 7.5f, _time - _markAt, seen * (1 - how) * (TownTrouble == "" || !row.Typed ? MarkShown(i) : 0));
        if (how > 0.01) Text.Draw(g, "Can use internet address", L + 4, cy + 4.8f, 13, White, seen * how * 0.7);
        int now = row.Get(Settings);
        if (row.Label == "Notifications of other apps" && Permissions.Of(Permissions.Notifications) is { State: Grant.Refused } && (now == 1 || AlertsRefused) && PermissionLine(g, Permissions.Notifications, L + 4, R - 2, cy, seen)) return;
        if (row.Paste == Do.Permit) { Pill(g, SKRect.Create(R - 84, cy - 13, 82, 26), "Open", seen, Do.Permit, PermitPage); return; }
        if (row.Paste == Do.Mail) { Pill(g, SKRect.Create(R - 84, cy - 13, 82, 26), "Open", seen, Do.Mail, 2); return; }
        if (row.Paste == Do.Desktop) { Pill(g, SKRect.Create(R - 84, cy - 13, 82, 26), "Open", seen, Do.Desktop); return; }
        if (row.Paste == Do.Tour) { Pill(g, SKRect.Create(R - 84, cy - 13, 82, 26), now == 0 ? "Start" : "Show", seen, Do.Tour, 100 + now); return; }
        if (row.Typed)
        {
            var box = new SKRect(-20, cy - 13, R - 2, cy + 13);
            Tile(g, box, 13, seen, Lerp(0.12 + 0.05 * Hover(Do.Town), 0.2, Seen("town", Town.Focused)));
            var town = Settings.Here && !Town.Focused ? Settings.HereName != "" ? Settings.HereName : "Where this PC is" : !Town.Focused && Settings.TownName != "" && Town.Text.Trim() == Settings.Town ? Settings.TownName : Town.Text;
            if (town == "" && !Town.Focused) Text.Draw(g, "Your town", box.Left + 13, cy + 4.6f, 13, White, seen * 0.45);
            else Text.Draw(g, town, box.Left + 13, cy + 4.6f, 13, White, seen, room: box.Width - 94);
            if (Town.Focused) Caret(g, box.Left + 13 + Math.Min(Town.Where(13, 1000).X, box.Width - 94), cy + 5, seen);
            Spot(box, Do.Town);
            Pill(g, new SKRect(box.Right - 72, cy - 11, box.Right - 2, cy + 11), TownButton is var (word, which) ? word : "", seen, Do.Locate, which, strong: word == "Set" || word == "Find me");
            return;
        }
        void Waits(string words) => Text.Draw(g, words, R - 132 - Text.Width(words, 12, SKFontStyleWeight.Normal), cy + 4.4f, 12, White, seen * 0.55);
        if (row.Paste == Do.Key)
        {
            if (!CanAsk && Awaited == Do.Key) Waits("Copy your new key");
            Pill(g, SKRect.Create(R - 124, cy - 13, 122, 26), CanAsk ? "Remove" : Awaited == Do.Key ? "Open again" : "Get key", seen, Do.Key, CanAsk ? 0 : 1, strong: !CanAsk);
            return;
        }
        if (row.Paste == Do.Agenda)
        {
            bool has = Settings.Agenda != "", gone = AgendaState == SignedOut, bad = AgendaState == "Can't read it" || gone, waits = !has && Awaited == Do.Agenda;
            if (waits) Waits(SigningIn ? "Finish in your browser" : "Copy its secret address");
            else if (!has && SignsIn)
                Quietly(g, "Use an address", R - 138, cy + 4.4f, seen, Do.Agenda, 2);
            if (has && AgendaState != "" && !waits) Text.Draw(g, AgendaState, R - 132 - Text.Width(AgendaState, 12, SKFontStyleWeight.Normal), cy + 4.4f, 12, bad ? Red : White, seen * (bad ? 1 : 0.55));
            Pill(g, SKRect.Create(R - 124, cy - 13, 122, 26), gone ? "Sign in again" : has ? "Disconnect" : waits ? "Open again" : SignsIn ? "Sign in" : "Connect", seen, Do.Agenda, has && !gone ? 0 : waits && !SigningIn && SignsIn ? 2 : 1, strong: !has || gone);
            return;
        }
        // The volume is only that of our own sounds, so with another one there is nothing to choose.
        if (row.Slide is { } slide) { Sliding(g, i, row, slide, cy, seen); if (idle) _hot.RemoveAt(_hot.Count - 1); return; }
        if (row.Swatches is { } colours)
        {
            int skip = row.Label == "Glass color" && Settings.Surface != 3 ? 1 : 0; // Clear is only for liquid glass
            float pitch = 24, first = R - 13 - (colours.Length - 1 - skip) * pitch;
            double sits = Spring("swatch " + i, now, Pilled).X;
            using (var ring = Line(White, seen, 1.7)) g.DrawCircle(first + (float)(sits - skip) * pitch, cy, 10.4f, ring);
            for (int c = skip; c < colours.Length; c++)
            {
                float cx = first + (c - skip) * pitch, r = Lerp(7.2, 8, Hover(Do.Setting, i * 10 + c)) * Given(0, Calm ? 0 : Press(Do.Setting, i * 10 + c));
                if (c == colours.Length - 1)
                {
                    // Their own, in a ring of all colours.
                    using (var all = Line(White, seen, 2.2)) { all.Shader = SKShader.CreateSweepGradient(new(cx, cy), Hues); g.DrawCircle(cx, cy, r - 1.1f, all); }
                    using (var dot = Ink(colours == Look.BackSwatches ? Settings.Backing : OwnOf(row), seen)) g.DrawCircle(cx, cy, r - 3.2f, dot);
                    Spot(SKRect.Create(cx - 12, cy - 13, 24, 26), Do.Setting, i * 10 + c);
                    continue;
                }
                if (c == 0 && row.Label == "Glass color") ClearDot(g, cx, cy, r, seen);
                else using (var dot = Ink(colours[c], seen)) g.DrawCircle(cx, cy, r, dot);
                // No color of its own: struck through, as for the widgets.
                if (c == 1 && row.Label == "Glass color") using (var line = Line(White, seen * 0.85, 1.5)) g.DrawLine(cx - r * 0.55f, cy + r * 0.55f, cx + r * 0.55f, cy - r * 0.55f, line);
                if (colours[c] == SKColors.Black || Look.On(colours[c]) == White && colours == Look.BackSwatches) using (var edge = Line(White, seen * 0.35, 1)) g.DrawCircle(cx, cy, r, edge);
                Spot(SKRect.Create(cx - 12, cy - 13, 24, 26), Do.Setting, i * 10 + c);
            }
            return;
        }
        if (row.Pictured) { Pictured(g, i, row, cy, seen); return; }
        if (row.Choices is { Length: > 3 } many && !SideBySide(row))
        {
            // Too many to show side by side, so two arrows step through them.
            var box = new SKRect(R - 172, cy - 13, R - 2, cy + 13);
            Tile(g, box, 13, seen, 0.12);
            Turn(g, "row " + i, many[now], seen, box, (text, x) =>
            {
                // A font is written in itself.
                int font = row.Fonts is { } first && Array.IndexOf(many, text) is var k && k >= first ? k - first : -1;
                Text.Draw(g, text, box.MidX - Text.Width(text, 13, Semi, font) / 2, cy + 4.6f, 13, White, x, Semi, family: font);
            });
            foreach (int side in new[] { -1, 1 })
            {
                int to = row.Beyond(Settings, now, side);
                float cx = side < 0 ? box.Left + 14 : box.Right - 14;
                using (var line = Line(White, seen * (0.6 + 0.4 * Hover(Do.Setting, i * 10 + to)), 1.7)) { using var p = SKPath.ParseSvgPathData(side < 0 ? "M1.6 -4 L-2.2 0 L1.6 4" : "M-1.6 -4 L2.2 0 L-1.6 4")!; PushSmall(g, cx, cy, Do.Setting, i * 10 + to); g.Translate(cx + side * 2 * (float)Hover(Do.Setting, i * 10 + to), cy); g.DrawPath(p, line); g.Restore(); }
                Spot(side < 0 ? new SKRect(box.Left, box.Top, box.MidX, box.Bottom) : new SKRect(box.MidX, box.Top, box.Right, box.Bottom), Do.Setting, i * 10 + to);
            }
            return;
        }
        if (row.Choices is { } choices)
        {
            // One lighter capsule that glides to the choice, behind the words.
            var at = new SKRect[choices.Length];
            float x = R - 2;
            for (int c = choices.Length - 1; c >= 0; c--)
            {
                float w = Text.Width(choices[c], 13, Semi) + 22;
                x -= w;
                at[c] = SKRect.Create(x, cy - 12.5f, w, 25);
            }
            using (var rail = Ink(White, seen * 0.12)) g.DrawRoundRect(new SKRect(x, cy - 12.5f, R - 2, cy + 12.5f), 12.5f, 12.5f, rail);
            var pill = Spring("switch " + i, now, Pilled);
            double place = Math.Min(pill.X, choices.Length - 1);
            int a = (int)Math.Floor(place), b = Math.Min(a + 1, choices.Length - 1);
            // A mix of their own is none of these.
            double chosen = Math.Clamp(1 + place, 0, 1);
            (a, b) = (Math.Max(a, 0), Math.Max(b, 0));
            var sits = new SKRect(Lerp(at[a].Left, at[b].Left, place - a), at[a].Top, Lerp(at[a].Right, at[b].Right, place - a), at[a].Bottom);
            using (var back = Ink(White, seen * chosen * 0.2)) g.DrawRoundRect(Longer(sits, pill.V, x, R - 2), 12.5f, 12.5f, back);
            for (int c = 0; c < choices.Length; c++)
            {
                PushSmall(g, at[c].MidX, cy, Do.Setting, i * 10 + c);
                Text.Draw(g, choices[c], at[c].Left + 11, cy + 4.6f, 13, White, seen * Lerp(0.7 + 0.3 * Hover(Do.Setting, i * 10 + c), 1, Math.Max(0, 1 - Math.Abs(place - c))), Semi);
                g.Restore();
                Spot(at[c], Do.Setting, i * 10 + c);
            }
            return;
        }
        double on = Spring("switch " + i, now, Pilled).X;
        var track = SKRect.Create(R - 42, cy - 11, 40, 22);
        double held = Press(Do.Setting, i * 10);
        using (var back = Ink(White, seen * (0.2 + 0.08 * Hover(Do.Setting, i * 10)))) g.DrawRoundRect(track, 11, 11, back);
        using (var back = Ink(DoneGreen, seen * on)) g.DrawRoundRect(track, 11, 11, back);
        // The knob stretches while it travels, and while it's held.
        float reach = 8 + 3 * (float)Math.Max(Math.Sin(Math.PI * on), held), mid = Lerp(track.Left + 3 + reach, track.Right - 3 - reach, on);
        using (var knob = Ink(White, seen)) g.DrawRoundRect(new SKRect(mid - reach, cy - 8, mid + reach, cy + 8), 8, 8, knob);
        Spot(new SKRect(L - 6, cy - RowH / 2, R + 6, cy + RowH / 2), Do.Setting, i * 10 + 1 - now);
    }

    /// <summary>Windows is being asked where this PC is.</summary>
    public bool Locating { get; set; }
    /// <summary>What went wrong with the town, shown in its own row.</summary>
    public string TownTrouble { get; set; } = "";
    /// <summary>What it waits for to be copied on the page that was opened: the calendar's address or the API key.</summary>
    public Do Awaited { get; set; }
    /// <summary>
    /// The button in the town's box. While a town is typed it takes that town, never the place of this PC.
    /// 0 finds this PC, 1 takes what is typed, or tries it again.
    /// </summary>
    public (string Word, int Which) TownButton =>
        Town.Focused && Town.Text.Trim() != "" ? ("Set", 1) : Locating ? ("Looking", 1)
        : Settings.Here && !Town.Focused || Town.Text.Trim() != "" ? (Weather is { } w ? $"{w.Degrees:0}°" : TownTrouble != "" ? "Again" : "Looking", 1)
        : ("Find me", 0);
    double _dt = 1 / 60.0;
}
