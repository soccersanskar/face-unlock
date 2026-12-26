using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What shows once the notch is open: a row of tabs, and one page below it.</summary>
public sealed partial class NotchView
{
    const float L = -200, R = 200, Top = 52; // the edges of a page
    const float Song = 122; // where the player begins on the home page
    const float ClipW = 126, FileW = 92, CardH = 98, Gap = 10, RowH = 36, RowsFrom = 90, PeekRoom = 64;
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

    double PageHeight => Page switch { Page.Home => (Music != null ? 224 + LyricsRoom * (Sings ? 1 : 0) : 184) + (Soon != null ? CardRoom : 0) + (InCall ? CardRoom : 0) + NewerLine, Page.Settings => 284 + Peek, Page.Welcome => WelcomeStep == 0 ? 236 : 254 + Peek, Page.Calendar => 262 + (Next != null ? CardRoom : 0), Page.Note => 214 + TrayLow, Page.Timer => TimerHeight, Page.Mirror => 314, Page.Mixer => MixerHeight, Page.Discord => DiscordHeight, Page.Desktop => DeskHeight, Page.Weather => SkyHeight, Page.Find => FindHeight, Page.Shelf when PhoneThere => 206 + TrayLow, Page.Copy or Page.Shelf => 190 + TrayLow,
        Page.Claude when Ask != null => 154 + 18 * Math.Clamp(LinesOf(Ask.Detail).Count, 1, MaxAskLines),
        Page.Claude when Reading is { } r => 154 + 18 * Math.Clamp(LinesOf(r.Line).Count, 1, MaxAskLines),
        Page.Quick => ControlsHeight, Page.Claude when Agents && LimitRows > 0 => 190 + 24 * LimitRows, _ => 190 };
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
    /// <summary>The one that is being typed in.</summary>
    public Editor? Typing => Query.Focused ? Query : NoteText.Focused ? NoteText : Town.Focused ? Town : Remind.Focused ? Remind : null;
    /// <summary>How many months the calendar is away from this one.</summary>
    public int Months { get; set; }
    public int Group { get; set; }

    bool Has(Page p) => p switch { Page.Tray => InTray.Any(Has), Page.Copy => Settings.CopyBar, Page.Shelf => Settings.Shelf, Page.Timer => Settings.Timer, Page.Quick => Settings.Quick, Page.Calendar => Settings.Calendar, Page.Note => Settings.Note, Page.Weather => Settings.WeatherPage, Page.Discord => Settings.Discord, Page.Find => Settings.Search || Settings.QuickAsk, Page.Claude => Edition.Ai && (Agents || !Settings.ClaudeAsked), _ => true };
    /// <summary>A page that is switched off can't stay open.</summary>
    public void Go(Page p)
    {
        if (p == Page.Tray && Has(p)) p = Has(_tray) ? _tray : InTray.First(Has);
        p = Has(p) ? p : Page.Home;
        if (InTray.Contains(p)) _tray = p;
        if (p == Page.Welcome && Page != p) { _welcomeAt = _time; WelcomeStep = 0; }
        if (p != Page) _cameFrom = Math.Sign(Array.IndexOf(Order, p) - Array.IndexOf(Order, Page));
        Page = p;
        NoteText.Focused = Town.Focused = Query.Focused = Remind.Focused = false;
    }
    Spring _tab = new(0);
    static readonly Page[] Order = [Page.Welcome, Page.Home, Page.Quick, Page.Mirror, Page.Mixer, Page.Discord, Page.Find, Page.Copy, Page.Shelf, Page.Note, Page.Timer, Page.Calendar, Page.Weather, Page.Desktop, Page.Claude, Page.Settings];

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
        Page.Weather => (Weather?.Hours.Count ?? 0) * HourW + 8 - (R - L),
        Page.Mixer => ((Apps?.Count ?? 0) - AppRows) * AppH,
        Page.Find => InAnswer ? (AnswerLines.Count - AnswerRows) * 19 : 0,
        _ => 0
    });

    /// <summary>Moves a page's cards or rows, or changes the timer's length.</summary>
    public void Wheel(double notches)
    {
        int p = (int)Page;
        if (Page == Page.Timer && TimerMode == 0 && !Timer.Active) Timer.Length = TimeSpan.FromMinutes(Math.Clamp(Timer.Length.TotalMinutes + Math.Sign(notches), 1, 180));
        else if (Page == Page.Calendar) TurnMonth(-Math.Sign(notches));
        else _scrollTo[p] = Math.Clamp(_scrollTo[p] - notches * 72, 0, ScrollRoom(Page));
        _fading = true;
    }
    public void TurnMonth(int months) { Months = months == 0 ? 0 : Math.Clamp(Months + months, -1200, 1200); _monthSide = Math.Sign(months); _fading = true; }
    int _monthSide;
    public void ScrollToStart(Page p) => _scrollTo[(int)p] = _scroll[(int)p] = 0;

    public static readonly int[] Presets = [5, 15, 25, 50];
    static readonly SKRect MusicBar = new(L + 100, Song + 47, R, Song + 51), VolumeBar = new(-166, 70, 114, 75);
    public TimeSpan SeekTo(double x) => (Track?.Length ?? TimeSpan.Zero) * Math.Clamp((x - MusicBar.Left) / MusicBar.Width, 0, 1);
    public static double VolumeAt(double x) => Math.Clamp((x - VolumeBar.Left) / VolumeBar.Width, 0, 1);

    void StepPages(double dt)
    {
        _dt = dt;
        if (Open && !Hidden && (!_wasOpen || Page != _wasPage))
        {
            _cameAt[(int)Page] = _time;
            _cameSide = _wasOpen ? _cameFrom : 0;
        }
        (_wasOpen, _wasPage) = (Open && !Hidden, Page);
        StepCards(Page.Copy, Clips.Select(c => ((object)c.Id, (object)c)), dt);
        StepCards(Page.Shelf, Files.Select(f => ((object)f.Path, (object)f)), dt);
        double Emptied(double now, Page page, int count) => _open < 0.02 || _page[(int)page] < 0.02 ? count == 0 ? 1 : 0 : Fade(now, count == 0 ? 1 : 0, dt, 13);
        _emptyCopy = Emptied(_emptyCopy, Page.Copy, Clips.Count);
        _emptyShelf = Emptied(_emptyShelf, Page.Shelf, Files.Count);
        _micOff = Fade(_micOff, MicMuted ? 1 : 0, dt, 14);
        _awake = Fade(_awake, Awake ? 1 : 0, dt, 14);
        _drop = Fade(_drop, Dropping ? 1 : 0, dt, 14);
        int claude = Face;
        for (int i = 0; i < _claude.Length; i++) _claude[i] = _open < 0.02 || _page[6] < 0.02 ? i == claude ? 1 : 0 : Fade(_claude[i], i == claude ? 1 : 0, dt, 14);
        foreach (var turn in _turns.Values) turn.In = Fade(turn.In, 1, dt, 11);
        var at = Pointer is { } p ? HitTest(p.X, p.Y) : default;
        StepButtons(at, dt);
        StepDark(dt);
        StepNames(at, dt);
        StepModes(dt);
        StepControls(dt);
        StepMixer(dt);
        StepTape(dt);
        StepParts(dt);
        double tab = TabX(Page);
        if (Calm || _open < 0.02) _tab = new(tab);
        else { _tab.Step(tab, dt, 420, 34); _fading |= !_tab.Still(tab); }
        _step = _open < 0.02 ? WelcomeStep : Fade(_step, WelcomeStep, dt, 9);
        for (int i = 0; i < _scroll.Length; i++)
        {
            _scrollTo[i] = Math.Min(_scrollTo[i], ScrollRoom((Page)i));
            double d = _scrollTo[i] - _scroll[i];
            _scroll[i] = Math.Abs(d) < 0.3 ? _scrollTo[i] : Fade(_scroll[i], _scrollTo[i], dt, 14);
        }
        _volume = Fade(_volume, Volume.Muted ? 0 : Volume.Level, dt, 22);
        if (_open > 0.01) { _cpu = Fade(_cpu, Load.Cpu, dt, 6); _memory = Fade(_memory, Load.Memory, dt, 6); _gpu = Fade(_gpu, More.Gpu ?? 0, dt, 6); _disk = Fade(_disk, More.Disk ?? 0, dt, 6); }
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
        double at = 0.03 + Math.Clamp(place, 0, 7) * 0.035, p = Calm ? 1 : 1 - Math.Pow(1 - Ramp(_time - _cameAt[(int)page], at, at + 0.42), 3);
        if (p < 0.01) return;
        g.Save();
        float left = 1 - (float)p;
        g.Translate(_cameSide * 24 * left, _cameSide == 0 ? 12 * left : 0);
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

    /// <summary>A card's place in its row. It outlives the thing itself for a moment, to leave nicely.</summary>
    sealed class Card(object thing, double place, double shown) { public object Thing = thing; public double Place = place, In = shown; public bool Gone; }
    readonly Dictionary<Page, Dictionary<object, Card>> _cards = new() { [Page.Copy] = [], [Page.Shelf] = [] };

    /// <summary>New cards grow in, the others make room, and removed ones shrink away.</summary>
    void StepCards(Page page, IEnumerable<(object Key, object Thing)> things, double dt)
    {
        var cards = _cards[page];
        bool unseen = _open < 0.02 || _page[(int)page] < 0.02;
        if (unseen) cards.Clear();
        foreach (var c in cards.Values) c.Gone = true;
        int i = 0;
        foreach (var (key, thing) in things)
        {
            if (!cards.TryGetValue(key, out var c)) cards[key] = c = new(thing, i, unseen ? 1 : 0);
            c.Thing = thing;
            c.Gone = false;
            c.Place = Fade(c.Place, i++, dt, 13);
            c.In = Fade(c.In, 1, dt, 12);
        }
        foreach (var (key, c) in cards.ToArray()) if (c.Gone && (c.In = Fade(c.In, 0, dt, 18)) == 0) cards.Remove(key);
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
            using var filter = SKImageFilter.CreateBlur(blur, blur);
            using var paint = new SKPaint { ImageFilter = filter };
            g.SaveLayer(area, paint);
            draw();
            g.Restore();
        }
        else draw();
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
        ["x"] = ("M7 7 L17 17 M17 7 L7 17", false),
        ["speaker"] = ("M4.5 9.5 L8 9.5 L12.5 5.5 L12.5 18.5 L8 14.5 L4.5 14.5 Z M15.5 9 A4.2 4.2 0 0 1 15.5 15 M17.8 6.6 A7.6 7.6 0 0 1 17.8 17.4", false),
        ["muted"] = ("M4.5 9.5 L8 9.5 L12.5 5.5 L12.5 18.5 L8 14.5 L4.5 14.5 Z M16 9.5 L21 14.5 M21 9.5 L16 14.5", false),
        ["shot"] = ("M4 9 L4 5 L8 5 M16 5 L20 5 L20 9 M20 15 L20 19 L16 19 M8 19 L4 19 L4 15 M12 9 A3 3 0 1 1 11.99 9 Z", false),
        ["record"] = ("M12 4 A8 8 0 1 1 11.99 4 Z M12 9.5 A2.5 2.5 0 1 1 11.99 9.5 Z M12 11 A1 1 0 1 1 11.99 11 Z", false),
        ["drop"] = ("M13.2 7.6 L16.4 10.8 M12.4 8.4 L15.6 11.6 L8.4 18.8 L5 19 L5.2 15.6 Z M14 8.6 L16.4 5.4 A2 2 0 0 1 18.8 7.8 L15.4 10", false),
        ["case"] = ("M4 8 L20 8 L20 19 L4 19 Z M9 8 L9 5 L15 5 L15 8 M4 12.8 L20 12.8", false),
        ["book"] = ("M12 7 C10 5.4 7 5 4 5.4 L4 18 C7 17.6 10 18 12 19.6 C14 18 17 17.6 20 18 L20 5.4 C17 5 14 5.4 12 7 Z M12 7 L12 19.4", false),
        ["lock"] = ("M6 11 L18 11 L18 20 L6 20 Z M8.5 11 L8.5 8 A3.5 3.5 0 0 1 15.5 8 L15.5 11", false),
        ["calendar"] = ("M4.5 6.5 L19.5 6.5 L19.5 19.5 L4.5 19.5 Z M4.5 10.5 L19.5 10.5 M8.5 4 L8.5 7.5 M15.5 4 L15.5 7.5", false),
        ["note"] = ("M5 19 L5.6 15.4 L15.6 5.4 L18.6 8.4 L8.6 18.4 Z M13.4 7.6 L16.4 10.6", false),
        ["headphones"] = ("M4.5 15 L4.5 12.5 A7.5 7.5 0 0 1 19.5 12.5 L19.5 15 M4.5 14 L7.5 14 L7.5 20 L4.5 20 Z M16.5 14 L19.5 14 L19.5 20 L16.5 20 Z", false),
        ["gamepad"] = ("M7.5 7.5 L16.5 7.5 A5 5 0 0 1 21 13 L20.5 17 L17.5 17 L15.5 14.5 L8.5 14.5 L6.5 17 L3.5 17 L3 13 A5 5 0 0 1 7.5 7.5 Z M8.5 9.7 L8.5 12.3 M7.2 11 L9.8 11 M15.5 11 L15.5 11.1", false),
        ["keyboard"] = ("M3.5 7 L20.5 7 L20.5 17 L3.5 17 Z M7 10.5 L7 10.6 M10.3 10.5 L10.3 10.6 M13.7 10.5 L13.7 10.6 M17 10.5 L17 10.6 M8.5 14 L15.5 14", false),
        ["mouse"] = ("M12 3.5 A5.5 5.5 0 0 1 17.5 9 L17.5 15 A5.5 5.5 0 0 1 6.5 15 L6.5 9 A5.5 5.5 0 0 1 12 3.5 Z M12 7 L12 10", false),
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
        ["words"] = ("M4.5 7 L15 7 M4.5 12 L19.5 12 M4.5 17 L12 17", false),
        ["zip"] = ("M4.5 7.5 L19.5 7.5 L19.5 19.5 L4.5 19.5 Z M6.5 4.5 L17.5 4.5 M12 10.5 L12 16.5 M9.5 14 L12 16.5 L14.5 14", false),
        ["shrink"] = ("M4.5 19.5 L10 14 M10 18.5 L10 14 L5.5 14 M19.5 4.5 L14 10 M14 5.5 L14 10 L18.5 10", false),
        ["swap"] = ("M5 8.5 L18.5 8.5 M15 5 L18.5 8.5 L15 12 M19 15.5 L5.5 15.5 M9 12 L5.5 15.5 L9 19", false),
        ["tick"] = ("M5.5 12.5 L10 17 L18.5 7.5", false),
        ["wifi"] = ("M3.5 9.8 A12.2 12.2 0 0 1 20.5 9.8 M6.6 13.2 A7.7 7.7 0 0 1 17.4 13.2 M9.7 16.4 A3.4 3.4 0 0 1 14.3 16.4 M12 19.2 L12 19.3", false),
        ["person"] = ("M12 4.5 A3.8 3.8 0 1 1 11.99 4.5 Z M4.8 19.8 A7.3 7.3 0 0 1 19.2 19.8", false),
        ["bolt"] = ("M13.5 3.5 L6.5 13 L11.5 13 L10.5 20.5 L17.5 11 L12.5 11 Z", false),
        ["battery"] = ("M3 7.5 L18.5 7.5 L18.5 16.5 L3 16.5 Z M21.4 10.8 L21.4 13.2 M6.6 11 L6.6 13 M10 11 L10 13", false),
        ["screen"] = ("M3.5 5 L20.5 5 L20.5 16 L3.5 16 Z M9 20 L15 20 M12 16 L12 20", false),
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
        using var ink = filled ? Ink(colour, alpha) : Line(colour, alpha, 1.9);
        g.DrawPath(path, ink);
        g.Restore();
    }

    void Slider(SKCanvas g, SKRect at, double part, double alpha, double grow = 0)
    {
        float h = at.Height + 2 * (float)grow, y = at.MidY - h / 2;
        using (var rail = Ink(White, alpha * 0.2)) g.DrawRoundRect(SKRect.Create(at.Left, y, at.Width, h), h / 2, h / 2, rail);
        using (var fill = Ink(Accent, alpha)) if (part > 0.002) g.DrawRoundRect(SKRect.Create(at.Left, y, Math.Max(h, at.Width * (float)Math.Min(part, 1)), h), h / 2, h / 2, fill);
    }

    /// <summary>A rounded button with a word on it. The strong one is white with black text.</summary>
    void Pill(SKCanvas g, SKRect at, string text, double alpha, Do what, int which = 0, bool strong = false, bool chosen = false)
    {
        if (alpha < 0.01) return;
        double hover = Hover(what, which);
        // A button that does the opposite once it was pressed is still the same button.
        var name = what is Do.Setting ? $"{what} {which / 10}" : (what is Do.Key or Do.Locate || what == Do.Agenda && which != 2) ? $"{what}" : $"{what} {which}";
        double light = Seen("pill " + name, strong || chosen, 16);
        Push(g, at, what, which);
        using (var back = Ink(White, alpha * Lerp(0.12 + 0.1 * hover, 1 - 0.14 * hover, light))) g.DrawRoundRect(at, at.Height / 2, at.Height / 2, back);
        Turn(g, name, text, alpha, at, (word, x) => Text.Draw(g, word, at.MidX - Text.Width(word, 13, Semi) / 2, at.MidY + 4.6f, 13, Mix(White, SKColors.Black, light), x, Semi));
        g.Restore();
        Spot(at, what, which);
    }

    void Words(SKCanvas g, string text, double alpha) => Text.Draw(g, text, L + 2, 172, 12, White, alpha * 0.5);

    /// <summary>A quiet word at the bottom right.</summary>
    void Link(SKCanvas g, string text, double alpha, Do what)
    {
        Quietly(g, text, R - 2, 172, alpha, what);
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
        var area = new SKRect(-w / 2, 38, w / 2, Math.Max(40, (float)_h.X));
        int now = Array.IndexOf(Order, Page);
        void Show(Page page, double shown, Action<double> draw)
        {
            // Sideways between pages, in the direction of the tabs. Upwards when the notch opens.
            int side = Math.Sign(Array.IndexOf(Order, page) - now);
            int from = _hot.Count;
            // Once a page is leaving it goes quickly, so two are never readable at once.
            double seen = side == 0 ? Ramp(shown, 0.15, 1) : Ramp(shown, 0.35, 1);
            Soft(g, seen * a, side * 26 + (side == 0 && _open > 0.97 ? _cameFrom * 26 : 0), _open > 0.97 ? 0 : 10, page == Page.Welcome ? new(area.Left, 0, area.Right, area.Bottom) : area, () => draw(seen * a));
            // Only the page that is staying can be clicked, not one that is on its way out.
            if (page != Page || shown < 0.5) _hot.RemoveRange(from, _hot.Count - from);
        }
        // What is on it grows and shrinks a little along with the notch.
        float grown = Lerp(0.95, 1, Ramp(_open, 0.2, 1));
        g.Save();
        if (Seen("tour", Touring, 14) is > 0.01 and var toured) g.ClipRect(new SKRect(-OpenW, 0, OpenW, (float)(_h.X - TourRoom * toured)));
        g.Scale(grown, grown, 0, 38);
        Show(Page.Home, _big, x => BigClock(g, x));
        if (Music is { } t) Show(Page.Home, _homeMusic, x => Playing(g, t, x));
        Show(Page.Copy, _page[1], x => Lowered(g, TrayLow, () => Copied(g, x)));
        Show(Page.Shelf, _page[2], x => Lowered(g, TrayLow, () => Shelved(g, x)));
        Show(Page.Timer, _page[3], x => TimerPage(g, x));
        Show(Page.Quick, _page[4], x => Controls(g, x));
        Show(Page.Settings, _page[5], x => Options(g, x));
        Show(Page.Claude, _page[6], x => AgentsPage(g, x));
        Show(Page.Calendar, _page[8], x => Month(g, x));
        Show(Page.Note, _page[9], x => Lowered(g, TrayLow, () => Writing(g, x)));
        Show(Page.Find, _page[10], x => Finding(g, x));
        Show(Page.Mirror, _page[11], x => Mirrored(g, x));
        Show(Page.Mixer, _page[12], x => Mixer(g, x));
        Show(Page.Desktop, _page[13], x => DeskPage(g, x));
        Show(Page.Weather, _page[14], x => Sky(g, x));
        Show(Page.Discord, _page[(int)Page.Discord], x => DiscordPage(g, x));
        Show(Page.Welcome, _page[7], x => Greet(g, x));
        TraySwitch(g, a);
        g.Restore();
        Caption(g, a);

        float wide = Math.Min(w / OpenW, 1); // the tabs spread out as it opens
        double tabs = a * (1 - _page[7]);
        if (tabs < 0.01) return;
        DrawTabs(g, wide, tabs);
        MicButton(g, tabs * Ramp(_open, 0.7, 1));
    }

    const float OpenW = (float)OpenWidth;
    static readonly (Page, string)[] TabIcons = [(Page.Home, "home"), (Page.Quick, "quick"), (Page.Find, "find"), (Page.Tray, "shelf"), (Page.Timer, "timer"), (Page.Calendar, "calendar"), (Page.Weather, "weather"), (Page.Desktop, "screen"), (Page.Claude, "spark"), (Page.Settings, "gear")];
    int _cameFrom;
    /// <summary>The pages that Ctrl+Alt with a number open. Weather came last, so that the others keep theirs. The tenth has the 0.</summary>
    public static readonly Page[] Keyed = [Page.Home, Page.Quick, Page.Find, Page.Copy, Page.Shelf, Page.Timer, Page.Calendar, Page.Note, .. Edition.Ai ? [Page.Claude] : Array.Empty<Page>(), Page.Weather];

    /// <summary>The time and the date side by side, equally tall. Below it a few things worth a glance, or what is playing.</summary>
    void BigClock(SKCanvas g, double a)
    {
        var c = CultureInfo.CurrentCulture;
        // The clock itself is drawn with the closed notch's, because it grows out of that.
        float x = L + (float)ClockWide(HomeTime, ClockSize) + 14, room = R - (Settings.HomeWeather ? HomeWeather(g, a) + 14 : 0) - x;
        string weekday = Clock.ToString("dddd", c), date = Clock.ToString("M", c);
        float size = Math.Clamp(19.8f * room / Math.Max(1, Math.Max(Text.Width(weekday, 20, Semi, DateFont), Text.Width(date, 20, SKFontStyleWeight.Normal, DateFont))), 14, 20);
        Turn(g, "weekday", weekday, a, new SKRect(x - 4, 50, x + room, 80), (words, k) => Text.Draw(g, words, x, 73.5f, size, White, k, Semi, room, DateFont));
        Turn(g, "date", date, a, new SKRect(x - 4, 76, x + room, 106), (words, k) => Text.Draw(g, words, x, 98.5f, size, White, k * 0.6, room: room, family: DateFont));
        if (Music == null) Glancing(g, a);
        NewerRow(g, a);
        float cards = Music == null ? 174 : 218 + (float)(LyricsRoom * _sings);
        double call = Seen("home call", InCall);
        if (InCall) CallCard(g, cards, a * call);
        if (Soon is { } m) MeetingCard(g, m, cards + (float)(CardRoom * call), a);
    }

    /// <summary>The weather in two lines at the right, on the same lines as the date. Returns how wide it is.</summary>
    float HomeWeather(SKCanvas g, double a)
    {
        var c = CultureInfo.CurrentCulture;
        bool asked = Settings.Here || Settings.Town != "";
        var (icon, main, more) = Weather is { } w ? (w.Icon, $"{w.Degrees:0}°", w.Rain is { } rain && rain > Clock.ToUniversalTime() ? "Rain at " + rain.ToLocalTime().ToString(Times.Short, c) : w.Words)
            : ("sun", asked ? "–" : "Weather", asked ? "Not here yet" : "Set your town");
        bool none = Weather == null;
        float size = none && !asked ? 14 : 20, wide = Text.Width(main, size, Semi) + 27, little = Math.Clamp(13 * 91 / Text.Width(more, 13, SKFontStyleWeight.Normal), 10.5f, 13), below = Math.Min(Text.Width(more, little, SKFontStyleWeight.Normal), 92), all = Math.Max(wide, below);
        var at = new SKRect(R - all - 8, 52, R + 6, 106);
        double hover = Hover(Do.Weather);
        Push(g, at, Do.Weather, 0);
        if (hover > 0.01) Tile(g, at, 12, a, 0.08 * hover);
        Icon(g, icon, R - wide + 10, 66.5f, 20, White, a * (none ? 0.6 : 1));
        Turn(g, "home weather", main, a, at, (words, k) => Text.Draw(g, words, R - Text.Width(words, size, Semi), size < 20 ? 71.5f : 73.5f, size, White, k, Semi));
        Turn(g, "home sky", more, a, at, (words, k) => Text.Draw(g, words, R - Math.Min(Text.Width(words, little, SKFontStyleWeight.Normal), 92), 97.5f, little, White, k * 0.6, room: 93));
        g.Restore();
        Spot(at, Do.Weather);
        return all;
    }

    /// <summary>A small card on the home page.</summary>
    /// <param name="Page">Where a click goes, with the group if that's the settings.</param>
    sealed record Glimpse(string Icon, string Main, string More, Page Page, string Group = "", double? Ring = null, bool Bad = false, int Mode = 0);

    /// <summary>What there is to tell right now, the most useful first. There's only room for three.</summary>
    List<Glimpse> Glimpses
    {
        get
        {
            var all = new List<Glimpse>();
            var c = CultureInfo.CurrentCulture;
            if (Timer.Active) all.Add(new("timer", Minutes(Math.Ceiling(Timer.Left(Clock.ToUniversalTime()).TotalSeconds)), Timer.Paused ? "Timer, paused" : "Timer", Page.Timer));
            if (Watch.Active) all.Add(new("timer", Minutes(Math.Floor(Watch.Time(Clock.ToUniversalTime()).TotalSeconds)), Watch.Running ? "Stopwatch" : "Paused", Page.Timer, Mode: 1));
            if (Settings.Timer && Coming.FirstOrDefault() is { } todo && todo.At - Clock.ToUniversalTime() < TimeSpan.FromHours(12)) all.Add(new("bell", todo.Text, todo.When(Clock), Page.Timer, Bad: todo.At <= Clock.ToUniversalTime(), Mode: 2));
            if (Outside is { } sky) all.Add(sky);
            foreach (var d in Gadgets.Take(1)) all.Add(new(d.Kind, d.Name, d.Battery is { } b ? b + "%" : "Connected", Page.Quick, Bad: d.Battery <= 15));
            if (Downloading > 0) all.Add(new("down", Downloading == 1 ? "1 download" : Downloading + " downloads", "Coming in", Page.Home));
            if (Files.Count > 0 && Settings.Shelf) all.Add(new("shelf", Files.Count == 1 ? "1 file" : Files.Count + " files", "On the shelf", Page.Shelf));
            if (Power.Percent is { } p) all.Add(new(Power.PluggedIn ? "bolt" : "battery", p + "%", PowerWords.Trim() is { Length: > 0 } more ? char.ToUpper(more[0], c) + more[1..] : "Battery", Page.Quick, Bad: p <= 20 && !Power.PluggedIn));
            if (Settings.CopyBar && all.Count < 3) all.Add(new("copy", "Copied", Clips.Count == 0 ? "Nothing yet" : Clips.Count == 1 ? "1 thing" : Clips.Count + " things", Page.Copy));
            if (Settings.Calendar && all.Count < 3) all.Add(new("calendar", "Week " + ISOWeek.GetWeekOfYear(Clock), Clock.ToString("MMMM", c), Page.Calendar));
            return all.Count > 3 ? all[..3] : all;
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
        Go(all[i].Page);
    }

    void Glancing(SKCanvas g, double a)
    {
        var all = Glimpses;
        float wide = (R - L - Gap * (all.Count - 1)) / all.Count;
        for (int n = 0; n < all.Count; n++)
        {
            int i = n;
            var card = all[i];
            float room_ = (float)Ease("glance wide", wide), left = (float)Ease("glance " + i, L + i * (wide + Gap));
            var at = SKRect.Create(left, 122, room_, 44);
            Arrive(g, Page.Home, i + 1, p =>
            {
                Push(g, at, Do.Glance, i);
                Tile(g, at, 14, a * p, 0.09 + 0.07 * Hover(Do.Glance, i));
                Turn(g, "sign " + i, card.Ring != null ? "ring" : card.Icon, a * p, new SKRect(at.Left, at.Top, at.Left + 36, at.Bottom), (sign, k) =>
                {
                    if (sign == "ring") Ring(g, at.Left + 20, at.MidY, 8, 3, card.Ring ?? 0, k);
                    else Icon(g, sign, at.Left + 20, at.MidY, 19, card.Bad ? Red : White, k);
                });
                float room = at.Width - 44;
                Turn(g, "card " + i, card.Main, a * p, at, (words, k) => Text.Draw(g, words == "Stop" ? TapeName : words, at.Left + 36, at.Top + 19.5f, 12.5f, White, k, Semi, room));
                Turn(g, "more " + i, card.More, a * p, at, (words, k) => Text.Draw(g, words == "Stop" ? TapeName : words, at.Left + 36, at.Top + 33.5f, 11, White, k * 0.55, room: room));
                g.Restore();
            });
            Spot(at, Do.Glance, i);
        }
    }

    // ---- calendar ----

    void Month(SKCanvas g, double a)
    {
        var today = DateOnly.FromDateTime(Clock);
        var c = CultureInfo.CurrentCulture;
        // Today, large at the left. The month beside it.
        Text.Draw(g, today.ToString("dddd", c), L + 2, 74, 14, Accent, a, Semi, 120);
        Text.Draw(g, today.Day.ToString(c), L, 126, 54, White, a, Semi);
        Text.Draw(g, "Week " + ISOWeek.GetWeekOfYear(Clock), L + 2, 150, 13, White, a * 0.55);
        if (Next is { } m) MeetingCard(g, m, 214, a);
        // Connecting it belongs here, and not in the settings.
        Option(g, Settings.Find("Google Calendar"), 232 + (Next != null ? (float)CardRoom : 0), a);
        double away = Seen("other month", Months != 0);
        int from_ = _hot.Count;
        Pill(g, SKRect.Create(L, 166, 84, 28), "Today", a * away, Do.Today);
        if (Months == 0) _hot.RemoveRange(from_, _hot.Count - from_);

        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(Months);
        var area = new SKRect(-66, 46, R + 6, 216);
        Arrow(-46, -1); Arrow(R - 14, 1);
        Turn(g, "month", first.ToString(first.Year == today.Year ? "MMMM" : "MMMM yyyy", c), a, area, (text, x) =>
            Text.Draw(g, text, 77 - Text.Width(text, 14, Semi) / 2, 68, 14, White, x, Semi));
        int start = (int)c.DateTimeFormat.FirstDayOfWeek;
        for (int i = 0; i < 7; i++)
        {
            var name = c.DateTimeFormat.ShortestDayNames[(start + i) % 7];
            Text.Draw(g, name, Column(i) - Text.Width(name, 10.5f, Semi) / 2, 89, 10.5f, White, a * 0.4, Semi);
        }
        Turn(g, "days", first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), a, area, (which, x) =>
        {
            var from = DateOnly.ParseExact(which, "yyyy-MM-dd", CultureInfo.InvariantCulture);
            int skip = ((int)from.DayOfWeek - start + 7) % 7;
            for (int d = 1; d <= DateTime.DaysInMonth(from.Year, from.Month); d++)
            {
                int at = skip + d - 1;
                float cx = Column(at % 7), cy = 105 + at / 7 * 19;
                bool now = from.AddDays(d - 1) == today;
                if (now) using (var dot = Ink(Accent, x)) g.DrawCircle(cx, cy, 10, dot);
                var text = d.ToString(c);
                Text.Draw(g, text, cx - Text.Width(text, 11.5f, Semi) / 2, cy + 4.1f, 11.5f, now ? Look.On(Accent) : White, x * (now ? 1 : at % 7 is var k && (start + k) % 7 is 0 or 6 ? 0.5 : 0.9), Semi);
            }
        });

        float Column(int i) => -46 + i * 38.7f + 7;
        void Arrow(float cx, int side)
        {
            double hover = Hover(Do.Month, side);
            var at = SKRect.Create(cx - 12, 51, 24, 24);
            Push(g, at, Do.Month, side);
            using (var back = Ink(White, a * (0.08 + 0.12 * hover))) g.DrawCircle(cx, 63, 11, back);
            using (var line = Line(White, a, 1.7)) { using var p = SKPath.ParseSvgPathData(side < 0 ? "M1.6 -4 L-2.2 0 L1.6 4" : "M-1.6 -4 L2.2 0 L-1.6 4")!; g.Translate(cx, 63); g.DrawPath(p, line); }
            g.Restore();
            Spot(at, Do.Month, side);
        }
    }

    // ---- the note, and typing ----

    const float WriteSize = 13.5f, WriteW = R - L - 28, WriteLine = 19;
    const int WriteRows = 6;
    static readonly SKRect Paper = new(L, Top, R, 176);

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
        if (NoteText.Text == "" && !on) Text.Draw(g, "Click to write something down", L + 14, 76, WriteSize, White, a * 0.45);
        for (int i = top; i < Math.Min(rows.Count, top + WriteRows); i++)
            Text.Draw(g, NoteText.Text.Substring(rows[i].From, rows[i].Length).TrimEnd(), L + 14, 76 + (i - top) * WriteLine, WriteSize, White, a * 0.95);
        if (on) Caret(g, L + 14 + x, 76 + (row - top) * WriteLine, a);
        g.Restore();
        Text.Draw(g, on ? "Saved as you type" : "It stays here until you clear it", L + 2, 197, 12, White, a * 0.5);
        if (NoteText.Text == "") return;
        Quietly(g, "Clear", R - 2, 197, a, Do.ClearNote);
        Quietly(g, "Copy", R - 50, 197, a, Do.CopyNote);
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
        if (Remind.Focused) Remind.End();
        if (Query.Focused) Query.End();
        if (NoteText.Focused) NoteText.PutCaret(NoteTop + (int)Math.Floor((y - TrayLow - 62) / WriteLine), (float)x - L - 14, WriteSize, WriteW);
        if (Town.Focused) Town.End();
        Typed();
    }
    public void CaretUp(int rows) => NoteText.Up(rows, WriteSize, WriteW);

    void Playing(SKCanvas g, Track t, double a)
    {
        var bar = MusicBar;
        var names = new SKRect(bar.Left - 4, Song - 10, bar.Right + 4, Song + 44);
        Turn(g, "song", t.Title == "" ? "Playing" : t.Title, a, names, (text, x) => Glide(g, "title", text, bar.Left, Song + 15, 16, x, bar.Width - 34, Semi));
        Turn(g, "artist", t.Artist, a, names, (text, x) => Glide(g, "artist", text, bar.Left, Song + 33.5f, 13, x * 0.6, bar.Width - 34));
        if (t.Length > TimeSpan.Zero)
        {
            double at = t.Seconds(Clock.ToUniversalTime());
            Slider(g, bar, _part, a, Hover(Do.Seek) + 0.7 * Press(Do.Seek));
            string left = "-" + Minutes(t.Length.TotalSeconds - at);
            Text.Draw(g, Minutes(at), bar.Left, Song + 67, 11, White, a * 0.55);
            Text.Draw(g, left, bar.Right - Text.Width(left, 11, SKFontStyleWeight.Normal), Song + 67, 11, White, a * 0.55);
            if (t.CanSeek) Spot(new SKRect(bar.Left - 4, bar.MidY - 9, bar.Right + 4, bar.MidY + 9), Do.Seek);
        }
        // The button for the lyrics, at the far end from the cover.
        {
            double hover = Hover(Do.Lyrics);
            var at = SKRect.Create(R - 28, Song, 28, 26);
            Push(g, at, Do.Lyrics);
            using (var back = Ink(White, a * Math.Max(_sings, 0.14 * hover))) g.DrawRoundRect(at, 9, 9, back);
            byte dark = (byte)(255 * (1 - _sings));
            Icon(g, "words", at.MidX, at.MidY, 17, new SKColor(dark, dark, dark), a * Lerp(0.55 + 0.45 * hover, 1, _sings));
            g.Restore();
            Spot(at, Do.Lyrics);
        }
        Singing(g, a * Ramp(_sings, 0.3, 1));
        for (int i = -1; i <= 1; i++)
        {
            bool can = i == 0 || (i < 0 ? t.CanPrevious : t.CanNext);
            var what = i < 0 ? Do.Previous : i > 0 ? Do.Next : Do.Play;
            double hover = can ? Hover(what) : 0;
            float x = bar.MidX + i * 50, y = Song + 72;
            if (can) Spot(SKRect.Create(x - 24, y - 17, 48, 34), what);
            g.Save();
            g.Translate(x, y);
            using (var back = Ink(White, a * 0.14 * hover)) g.DrawCircle(0, 0, 17, back);
            float s = Calm ? 1 : Lerp(1, 1.08, hover) * Lerp(1, 0.86, Press(what));
            g.Scale(i < 0 ? -s : s, s);
            void Triangle(float from, float size, double seen = 1)
            {
                using var ink = Ink(White, a * seen * (can ? 1 : 0.3));
                using var round = Line(White, a * seen * (can ? 1 : 0.3), 1.8);
                using var p = new SKPath();
                p.MoveTo(from, -size); p.LineTo(from + size * 1.55f, 0); p.LineTo(from, size); p.Close();
                g.DrawPath(p, ink);
                g.DrawPath(p, round);
            }
            if (i != 0) { Triangle(-8.5f, 5.4f); Triangle(0.4f, 5.4f); }
            else
            {
                // One shrinks away while the other grows in its place.
                if (_playing < 0.99)
                {
                    g.Save();
                    g.Scale(Lerp(1, 0.4, _playing));
                    Triangle(-5.4f, 8, Ramp(1 - _playing, 0.2, 0.9));
                    g.Restore();
                }
                if (_playing > 0.01)
                {
                    g.Scale(Lerp(0.4, 1, _playing));
                    using var ink = Ink(White, a * Ramp(_playing, 0.2, 0.9));
                    g.DrawRoundRect(SKRect.Create(-7.5f, -9, 5, 18), 1.8f, 1.8f, ink);
                    g.DrawRoundRect(SKRect.Create(2.5f, -9, 5, 18), 1.8f, 1.8f, ink);
                }
            }
            g.Restore();
        }
    }

    void Empty(SKCanvas g, string title, string more, double a, double lit = 0)
    {
        var box = new SKRect(L, Top, R, 172);
        using (var line = Line(White, a * Lerp(0.25, 0.9, lit), 1.4))
        using (var dash = SKPathEffect.CreateDash([6, 6], 0)) { line.PathEffect = dash; g.DrawRoundRect(box, 14, 14, line); }
        Turn(g, more, title, a, box, (word, x) => Text.Draw(g, word, -Text.Width(word, 15, Semi) / 2, 108, 15, White, x, Semi));
        Text.Draw(g, more, -Text.Width(more, 12.5f, SKFontStyleWeight.Normal) / 2, 128, 12.5f, White, a * 0.55);
    }

    /// <summary>A row of cards that can be scrolled sideways. Those on their way out are drawn first and can't be clicked.</summary>
    void Cards<T>(SKCanvas g, IReadOnlyList<T> things, Func<T, object> key, float width, Page page, double a, Action<T, int, SKRect, double> draw)
    {
        var cards = _cards[page];
        float scroll = (float)_scroll[(int)page];
        int first = (int)(scroll / (width + Gap));
        g.Save();
        g.ClipRoundRect(new SKRoundRect(new SKRect(L - 4, Top - 2, R + 4, Top + CardH + 2), 14), SKClipOperation.Intersect, true);
        foreach (var c in cards.Values) if (c.Gone) { int from = _hot.Count; One(c, -1); _hot.RemoveRange(from, _hot.Count - from); }
        for (int i = 0; i < things.Count; i++) if (cards.TryGetValue(key(things[i]), out var c)) One(c, i);
        g.Restore();

        void One(Card c, int i)
        {
            var at = SKRect.Create(L + (float)c.Place * (width + Gap) - scroll, Top, width, CardH);
            if (at.Right <= L - 4 || at.Left >= R + 4) return;
            Arrive(g, page, (int)c.Place - first, p =>
            {
                g.Save();
                float s = Lerp(0.8, 1, c.In);
                g.Scale(s, s, at.MidX, at.MidY);
                draw((T)c.Thing, i, at, a * p * c.In);
                g.Restore();
            });
        }
    }

    static SKRect Seen(SKRect r) => new(Math.Max(r.Left, L - 4), r.Top, Math.Min(r.Right, R + 4), r.Bottom);

    void Copied(SKCanvas g, double a)
    {
        if (_emptyCopy > 0.01) Empty(g, "Nothing copied yet", "Text and pictures you copy show up here.", a * _emptyCopy);
        Cards(g, Clips, c => c.Id, ClipW, Page.Copy, a, (c, _, at, a) =>
        {
            Push(g, at, Do.Clip, c.Id);
            double here = Math.Max(Hover(Do.Clip, c.Id), Math.Max(Hover(Do.Pin, c.Id), Hover(Do.Forget, c.Id)));
            using var round = new SKRoundRect(at, 14);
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
                var lines = Text.Wrap(c.Text, 12, at.Width - 22, 5);
                for (int n = 0; n < lines.Count; n++) Text.Draw(g, lines[n], at.Left + 11, at.Top + 21 + n * 16, 12, White, a * 0.92, room: at.Width - 20);
            }
            if (c.Pinned) SmallButton(g, "pinned", at.Right - 15, at.Top + 15, a, Do.Pin, c.Id);
            else SmallButton(g, "pin", at.Right - 15, at.Top + 15, a * here, Do.Pin, c.Id);
            SmallButton(g, "x", at.Right - 15, at.Bottom - 15, a * here, Do.Forget, c.Id);
            g.Restore();
        });
        a *= 1 - _emptyCopy;
        if (Clips.Count == 0) return;
        Words(g, Settings.PasteOnClick ? "Click to paste it where you're typing" : "Click to copy it again", a);
        Link(g, "Clear", a, Do.ClearClips);
    }

    void Shelved(SKCanvas g, double a)
    {
        if (_drop > 0.01) DropZones(g, a);
        a *= 1 - Ramp(_drop, 0, 0.5);
        if (PhoneFace(g, ref a)) return;
        if (a < 0.01) return;
        if (_emptyShelf > 0.01) Empty(g, "Drop files here", Settings.DropTools ? "Keep them at hand, or zip, shrink and convert them." : "They stay where they are. This is a shortcut to them.", a * _emptyShelf);
        Cards(g, Files, f => f.Path, FileW, Page.Shelf, a, (f, i, at, a) =>
        {
            Push(g, at, Do.File, i);
            double here = Math.Max(Hover(Do.File, i), Math.Max(Hover(Do.Unshelve, i), Hover(Do.Phone, i)));
            Tile(g, at, 14, a, (0.1 + 0.07 * here));
            Spot(Seen(at), Do.File, i);
            if (f.Icon is { } icon)
            {
                using var paint = Ink(White, a);
                float s = Math.Min(44f / icon.Width, 44f / icon.Height), w = icon.Width * s, h = icon.Height * s;
                g.DrawImage(icon, SKRect.Create(at.MidX - w / 2, at.Top + 33 - h / 2, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            }
            else Icon(g, "shelf", at.MidX, at.Top + 33, 34, White, a * 0.7);
            var lines = Text.Wrap(f.Name, 11.5f, at.Width - 14, 2);
            for (int n = 0; n < lines.Count; n++)
                Text.Draw(g, lines[n], at.MidX - Math.Min(Text.Width(lines[n], 11.5f, SKFontStyleWeight.Normal), at.Width - 12) / 2, at.Top + 72 + n * 14, 11.5f, White, a * 0.9, room: at.Width - 12);
            SmallButton(g, "x", at.Right - 14, at.Top + 14, a * here, Do.Unshelve, i);
            SmallButton(g, "phone", at.Left + 14, at.Top + 14, a * here, Do.Phone, i);
            g.Restore();
        });
        a *= 1 - _emptyShelf;
        if (Files.Count == 0) return;
        Words(g, "Click to open, or drag it out", a);
        Link(g, "Clear", a, Do.ClearShelf);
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
        Text.Draw(g, text, cx - Text.Width(text, size, Semi) / 2, cy + size * 0.36f, size, soon ? Red : White, a, Semi);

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
        Text.Draw(g, "Scroll to fine-tune", 78, 189, 12, White, a * 0.45 * off);
    }

    // ---- controls ----

    /// <summary>From 0 to 1, or null when no screen lets it be set.</summary>
    public double? Brightness { get; set; }
    /// <summary>Whether these are on. Null when the PC doesn't have them.</summary>
    public bool? Wifi { get; set; }
    public bool? BluetoothOn { get; set; }
    /// <summary>The network it's on.</summary>
    public string Network { get; set; } = "";
    (string? Mic, string? Camera) _wasInUse;
    double _bright = 0.5, _brightShown, _wifi, _blue, _moreShown;
    
    const float GadgetH = 30;

    void StepControls(double dt)
    {
        _bright = Fade(_bright, Brightness ?? _bright, dt, 22);
        // The page makes room for it once it's known that there is one.
        _brightShown = _open < 0.02 ? Brightness != null ? 1 : 0 : Fade(_brightShown, Brightness != null ? 1 : 0, dt, 12);
        _moreShown = _open < 0.02 ? More != default ? 1 : 0 : Fade(_moreShown, More != default ? 1 : 0, dt, 12);
        _wifi = Fade(_wifi, Wifi == true ? 1 : 0, dt, 14);
        _blue = Fade(_blue, BluetoothOn == true ? 1 : 0, dt, 14);
    }

    static readonly SKRect BrightBar = new(-166, 101, 114, 106);
    const float LevelEnd = 146; // the right edge of the numbers
    const float TileH = 42, TileGap = 8;
    List<(string Icon, string Name, Do What)> ControlTiles
    {
        get
        {
            var all = new List<(string, string, Do)>();
            if (Wifi is { } w) all.Add(("wifi", !w ? "Wi-Fi is off" : Network != "" ? Network : "Wi-Fi", Do.Wifi));
            if (BluetoothOn is { } b) all.Add(("bluetooth", b ? "Bluetooth" : "Bluetooth off", Do.Bluetooth));
            all.AddRange([(Dark ? "sun" : "moon", Dark ? "Light mode" : "Dark mode", Do.Dark), (MicMuted ? "micoff" : "mic", MicMuted ? "Mic is off" : "Mute mic", Do.MuteMic), ("cup", "Stay awake", Do.Awake), ("lock", "Lock PC", Do.Lock)]);
            return all;
        }
    }
    List<(string Icon, string Name, Do What)> ToolTiles
    {
        get
        {
            List<(string, string, Do)> all = [("shot", "Screenshot", Do.Screenshot), ("grab", "Copy text", Do.Words), ("drop", "Pick color", Do.Color), ("person", "Mirror", Do.Mirror)];
            if (!Settings.DeskTab) all.Add(("screen", "Desktop", Do.Desktop));
            if (CanTape) all.Insert(1, ("record", TapeName, Do.Tape));
            return all;
        }
    }
    /// <summary>How many tiles there are side by side. Four look better as two rows of two.</summary>
    static int Across(int tiles) => tiles == 4 ? 2 : 3;
    static double TilesHigh(int tiles) => (tiles + Across(tiles) - 1) / Across(tiles) * (TileH + TileGap);
    public static double BrightnessAt(double x) => Math.Clamp((x - BrightBar.Left) / BrightBar.Width, 0, 1);
    double TilesTop => 96 + (Brightness != null ? 32 : 0);
    void MainControls(SKCanvas g, double a)
    {
        PushSmall(g, -186, VolumeBar.MidY, Do.Mute);
        Turn(g, "mute", Volume.Muted ? "muted" : "speaker", a, new SKRect(-204, 50, -166, 94), (name, x) => Icon(g, name, -186, VolumeBar.MidY, 21, White, x * (0.8 + 0.2 * Hover(Do.Mute))));
        g.Restore();
        Spot(SKRect.Create(-202, VolumeBar.MidY - 16, 32, 32), Do.Mute);
        Slider(g, VolumeBar, _volume, a, Hover(Do.Volume) + 0.7 * Press(Do.Volume));
        Spot(new SKRect(VolumeBar.Left - 4, VolumeBar.Top - 10, VolumeBar.Right + 4, VolumeBar.Bottom + 10), Do.Volume);
        var level = Volume.Muted ? "Off" : $"{Volume.Level * 100:0}";
        Text.Draw(g, level, LevelEnd - Text.Width(level, 13, Semi), VolumeBar.MidY + 4.6f, 13, White, a, Semi);
        Pill(g, SKRect.Create(154, VolumeBar.MidY - 13, 46, 26), "Apps", a, Do.Mixer);
        if (_brightShown > 0.01)
        {
            double x = a * Ramp(_brightShown, 0.3, 1);
            Icon(g, "sun", -186, BrightBar.MidY, 21, White, x * 0.8);
            Slider(g, BrightBar, _bright, x, Hover(Do.Brightness) + 0.7 * Press(Do.Brightness));
            if (Brightness is { } bright)
            {
                Spot(new SKRect(BrightBar.Left - 4, BrightBar.Top - 10, BrightBar.Right + 4, BrightBar.Bottom + 10), Do.Brightness);
                Text.Draw(g, $"{bright * 100:0}", LevelEnd - Text.Width($"{bright * 100:0}", 13, Semi), BrightBar.MidY + 4.6f, 13, White, x, Semi);
            }
        }

        var tiles = ControlTiles;
        float top = 96 + 32 * (float)_brightShown;
        Tiles(g, tiles, top, a);
        double talks = Seen("discord row", DiscordRow);
        if (DiscordRow) VoiceRow(g, top + (float)TilesHigh(tiles.Count), a * talks);
        float below = top + (float)TilesHigh(tiles.Count) - 12 + DiscordRowH * (float)talks;
        double uses = Seen("in use", InUse != default);
        if (InUse != default) _wasInUse = InUse;
        if (uses > 0.01)
        {
            float y = below + 27 + Math.Min(Gadgets.Count, 3) * GadgetH, x = L + 2;
            foreach (var (icon, app) in new[] { ("camera", _wasInUse.Camera), ("mic", _wasInUse.Mic) })
            {
                if (app == null) continue;
                Icon(g, icon, x + 8, y - 4, 16, Orange, a * uses);
                x += 22 + Text.Draw(g, app, x + 22, y, 12, White, a * uses * 0.85, Semi, 160) + 22;
            }
        }
        for (int i = 0; i < Math.Min(Gadgets.Count, 3); i++)
        {
            var d = Gadgets[i];
            float y = below + (float)Ease("gadget at " + d.Name, 27 + i * GadgetH);
            double seen = a * Come("gadgets", d.Name);
            Badge(g, d, L + 12, y, 0.92f, seen);
            float w = Text.Draw(g, d.Name, L + 30, y + 4.2f, 12.5f, White, seen * 0.9, Semi, 200);
            if (d.Battery is { } b) Text.Draw(g, b + "%", L + 38 + w, y + 4.2f, 12, b <= 15 ? Red : White, seen * 0.55);
            // Windows can't disconnect low energy devices, so those have no button.
            if (d.Address != "") Pill(g, SKRect.Create(R - 96, y - 12, 96, 24), Leaving == d.Name ? "One moment" : "Disconnect", seen, Do.Unlink, i);
        }
    }

    void Tiles(SKCanvas g, List<(string Icon, string Name, Do What)> tiles, float top, double a)
    {
        int across = Across(tiles.Count);
        float wide = (R - L - (across - 1) * TileGap) / across;
        for (int i = 0; i < tiles.Count; i++)
        {
            var (icon, name, what) = tiles[i];
            var at = SKRect.Create(L + i % across * (wide + TileGap), top + i / across * (TileH + TileGap), wide, TileH);
            Arrive(g, Page.Quick, i, p =>
            {
                double x = a * p;
                Push(g, at, what);
                double lit = what switch { Do.Awake => _awake, Do.MuteMic => _micOff, Do.Wifi => _wifi, Do.Bluetooth => _blue, Do.Tape => _tape, _ => 0 };
                Tile(g, at, 14, x, (0.1 + 0.08 * Hover(what)));
                using (var back = Ink(what == Do.Tape ? Red : Accent, x * lit * (1 - 0.1 * Hover(what)))) g.DrawRoundRect(at, 14, 14, back);
                var on = what != Do.Tape ? Mix(White, Look.On(Accent), lit) : White;
                float hop = at.MidY + Hop(what);
                if (what == Do.Dark) SunOrMoon(g, at.Left + 20, hop, 19, on, x);
                else Turn(g, "tile icon " + what, icon, x, SKRect.Create(at.Left + 4, at.Top - 4, 32, at.Height + 8), (sign, k) => Icon(g, sign, at.Left + 20, hop, 19, on, k));
                Turn(g, "tile " + what, what == Do.Tape && Tape == Taping.On ? "Stop" : name, x, at, (words, k) => Text.Draw(g, words == "Stop" ? TapeName : words, at.Left + 36, at.MidY + 4.5f, 12.5f, on, k, Semi, at.Width - 44));
                g.Restore();
            });
            Spot(at, what);
        }
    }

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
            const string title = "See what Claude Code is doing", more = "Answer its requests and see your limits. This changes its settings.";
            Text.Draw(g, title, -Text.Width(title, 16, Semi) / 2, 84, 16, White, a, Semi);
            Text.Draw(g, more, -Text.Width(more, 12.5f, SKFontStyleWeight.Normal) / 2, 105, 12.5f, White, a * 0.55);
            Pill(g, SKRect.Create(-120, 126, 116, 34), "Connect", a, Do.Connect, 1, strong: true);
            Pill(g, SKRect.Create(4, 126, 116, 34), "I don't use it", a, Do.Connect, 0);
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
            float y = (float)Ease("session at " + s.Id, Top + i * 41);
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

    /// <summary>One line of the PC's numbers, all across the page.</summary>
    void Meter(SKCanvas g, int row, string name, double part, string text, double a, bool low = false)
    {
        float y = 72 + row * MeterH;
        var ink = Mix(White, Red, Seen("full " + name, low ? part <= 0.2 : part > 0.9, 8));
        Text.Draw(g, name, L + 2, y, 13, White, a * 0.65, room: 96);
        float right = R - 2, bar = 106;
        using (var rail = Ink(White, a * 0.2)) g.DrawRoundRect(SKRect.Create(L + 98, y - 7, right - bar - L - 98, 5), 2.5f, 2.5f, rail);
        using (var fill = Ink(ink, a)) g.DrawRoundRect(SKRect.Create(L + 98, y - 7, Math.Max(5, (right - bar - L - 98) * (float)Math.Clamp(part, 0, 1)), 5), 2.5f, 2.5f, fill);
        Text.Draw(g, text, right - Text.Width(text, 13, Semi), y, 13, ink, a, Semi);
    }

    List<int> GroupRows => [.. Enumerable.Range(0, Settings.Rows.Length).Where(i => Settings.Rows[i].Group == Settings.Groups[Group])];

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
            float cy = RowsFrom + lower + n * RowH - (float)_scroll[5] + RowH / 2 - 2;
            if (cy <= 64 + lower || cy >= end + 22) continue;
            int row = rows[n];
            Arrive(g, Page.Settings, n - (int)(_scroll[5] / RowH), p => Option(g, row, cy, a * p * Ramp(cy, 78 + lower, 98 + lower) * Ramp(-cy, -end - 2, 20 - end)));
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
    public static bool Steps(Settings.Row row) => row.Choices != null && !SideBySide(row);

    void Option(SKCanvas g, int i, float cy, double seen)
    {
        var row = Settings.Rows[i];
        // Pointing at Find me tells how it does that.
        bool idle = row.Label == "Volume of notifications" && Settings.Tone >= Settings.WindowsTone;
        seen *= Lerp(0.35, 1, Seen("row " + i, !idle));
        double how = row.Typed && TownTrouble == "" ? Hover(Do.Locate) : 0;
        TourLight(g, i, cy, seen);
        if (row.Typed && TownTrouble != "") Text.Draw(g, TownTrouble, L + 4, cy + 4.8f, 13, Red, seen, room: -28 - L);
        else Text.Draw(g, row.Label, L + 4, cy + 4.8f, 13.5f, White, seen * (1 - how));
        // A tick right behind the name of what has just changed.
        Disc(g, L + 4 + Text.Width(row.Label, 13.5f, SKFontStyleWeight.Normal) + 15, cy, 7.5f, _time - _markAt, seen * (1 - how) * (TownTrouble == "" || !row.Typed ? MarkShown(i) : 0));
        if (how > 0.01) Text.Draw(g, "Can use internet address", L + 4, cy + 4.8f, 13, White, seen * how * 0.7);
        int now = row.Get(Settings);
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
            float pitch = 24, first = R - 13 - (colours.Length - 1) * pitch;
            double sits = _switch[i] = Fade(_switch.GetValueOrDefault(i, now), now, _dt, 16);
            using (var ring = Line(White, seen, 1.7)) g.DrawCircle(first + (float)sits * pitch, cy, 10.4f, ring);
            for (int c = 0; c < colours.Length; c++)
            {
                float cx = first + c * pitch, r = Lerp(7.2, 8, Hover(Do.Setting, i * 10 + c)) * Lerp(1, 0.86, Calm ? 0 : Press(Do.Setting, i * 10 + c));
                if (c == Look.Own && colours != Look.Backs)
                {
                    // Their own, in a ring of all colours.
                    using (var all = Line(White, seen, 2.2)) { all.Shader = SKShader.CreateSweepGradient(new(cx, cy), Hues); g.DrawCircle(cx, cy, r - 1.1f, all); }
                    using (var dot = Ink(OwnOf(row), seen)) g.DrawCircle(cx, cy, r - 3.2f, dot);
                    Spot(SKRect.Create(cx - 12, cy - 13, 24, 26), Do.Setting, i * 10 + c);
                    continue;
                }
                using (var dot = Ink(colours[c], seen)) g.DrawCircle(cx, cy, r, dot);
                if (colours[c] == SKColors.Black || Look.On(colours[c]) == White && colours == Look.Backs) using (var edge = Line(White, seen * 0.35, 1)) g.DrawCircle(cx, cy, r, edge);
                Spot(SKRect.Create(cx - 12, cy - 13, 24, 26), Do.Setting, i * 10 + c);
            }
            return;
        }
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
                int to = (now + side + many.Length) % many.Length;
                float cx = side < 0 ? box.Left + 14 : box.Right - 14;
                using (var line = Line(White, seen * (0.6 + 0.4 * Hover(Do.Setting, i * 10 + to)), 1.7)) { using var p = SKPath.ParseSvgPathData(side < 0 ? "M1.6 -4 L-2.2 0 L1.6 4" : "M-1.6 -4 L2.2 0 L-1.6 4")!; PushSmall(g, cx, cy, Do.Setting, i * 10 + to); g.Translate(cx + side * 2 * (float)Hover(Do.Setting, i * 10 + to), cy); g.DrawPath(p, line); g.Restore(); }
                Spot(side < 0 ? new SKRect(box.Left, box.Top, box.MidX, box.Bottom) : new SKRect(box.MidX, box.Top, box.Right, box.Bottom), Do.Setting, i * 10 + to);
            }
            return;
        }
        if (row.Choices is { } choices)
        {
            // One white capsule that glides to the choice, behind the words.
            var at = new SKRect[choices.Length];
            float x = R - 2;
            for (int c = choices.Length - 1; c >= 0; c--)
            {
                float w = Text.Width(choices[c], 13, Semi) + 22;
                x -= w;
                at[c] = SKRect.Create(x, cy - 12.5f, w, 25);
            }
            using (var rail = Ink(White, seen * 0.12)) g.DrawRoundRect(new SKRect(x, cy - 12.5f, R - 2, cy + 12.5f), 12.5f, 12.5f, rail);
            double place = _switch[i] = Math.Min(Fade(_switch.GetValueOrDefault(i, now), now, _dt, 16), choices.Length - 1);
            int a = (int)Math.Floor(place), b = Math.Min(a + 1, choices.Length - 1);
            // A mix of their own is none of these.
            double chosen = Math.Clamp(1 + place, 0, 1);
            (a, b) = (Math.Max(a, 0), Math.Max(b, 0));
            var sits = new SKRect(Lerp(at[a].Left, at[b].Left, place - a), at[a].Top, Lerp(at[a].Right, at[b].Right, place - a), at[a].Bottom);
            using (var back = Ink(White, seen * chosen)) g.DrawRoundRect(sits, 12.5f, 12.5f, back);
            for (int c = 0; c < choices.Length; c++)
            {
                byte shade = (byte)(255 * Math.Clamp(Math.Abs(place - c), 0, 1));
                PushSmall(g, at[c].MidX, cy, Do.Setting, i * 10 + c);
                Text.Draw(g, choices[c], at[c].Left + 11, cy + 4.6f, 13, new SKColor(shade, shade, shade), seen * Lerp(0.7 + 0.3 * Hover(Do.Setting, i * 10 + c), 1, Math.Max(0, 1 - Math.Abs(place - c))), Semi);
                g.Restore();
                Spot(at[c], Do.Setting, i * 10 + c);
            }
            return;
        }
        double on = _switch[i] = Fade(_switch.GetValueOrDefault(i, now), now, _dt, 16);
        var track = SKRect.Create(R - 42, cy - 11, 40, 22);
        double held = Press(Do.Setting, i * 10);
        using (var back = Ink(White, seen * (0.2 + 0.08 * Hover(Do.Setting, i * 10)))) g.DrawRoundRect(track, 11, 11, back);
        using (var back = Ink(Accent, seen * on)) g.DrawRoundRect(track, 11, 11, back);
        byte dark = Look.On(Accent) == SKColors.Black ? (byte)(255 * (1 - on)) : (byte)255;
        // The knob stretches while it travels, and while it's held.
        float reach = 8 + 3 * (float)Math.Max(Math.Sin(Math.PI * on), held), mid = Lerp(track.Left + 3 + reach, track.Right - 3 - reach, on);
        using (var knob = Ink(new SKColor(dark, dark, dark), seen)) g.DrawRoundRect(new SKRect(mid - reach, cy - 8, mid + reach, cy + 8), 8, 8, knob);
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
