using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What a music or video app says it is playing.</summary>
public sealed record Track(string Title, string Artist, SKImage? Art, bool Playing, TimeSpan Position, TimeSpan Length,
    DateTime ReadAt, bool CanSeek, bool CanNext, bool CanPrevious)
{
    /// <summary>What Windows calls the program that plays it.</summary>
    public string Player { get; init; } = "";
    /// <summary>Null when the player doesn't let others change it.</summary>
    public bool? Shuffle { get; init; }
    /// <summary>0 is off, 1 everything, 2 only this one. Null when the player doesn't let others change it.</summary>
    public int? Repeat { get; init; }
    public double Seconds(DateTime now) => Math.Clamp(Position.TotalSeconds + (Playing ? (now - ReadAt).TotalSeconds : 0), 0, Math.Max(Length.TotalSeconds, 0));
}

/// <param name="Percent">Null on a PC without a battery.</param>
public readonly record struct Power(int? Percent, bool PluggedIn, int SecondsLeft);

/// <summary>Something that was copied.</summary>
public sealed record Clip(int Id, string Text, SKImage? Picture, bool Pinned);

public sealed record ShelfFile(string Path, SKImage? Icon)
{
    /// <summary>How large it is, or how much is in it.</summary>
    public string More { get; init; } = "";
    public string Name => System.IO.Path.GetFileName(Path.TrimEnd('\\', '/')) is { Length: > 0 } n ? n : Path;
}

public sealed class Countdown
{
    public TimeSpan Length = TimeSpan.FromMinutes(25);
    DateTime? _ends;
    TimeSpan? _paused;
    public bool Running => _ends != null;
    public bool Paused => _paused != null;
    public bool Active => Running || Paused;
    public TimeSpan Left(DateTime utc) => _ends is { } e ? e > utc ? e - utc : TimeSpan.Zero : _paused ?? Length;
    public void Start(DateTime utc) { _ends = utc + (_paused ?? Length); _paused = null; }
    public void Pause(DateTime utc) { _paused = Left(utc); _ends = null; }
    public void Reset() { _ends = null; _paused = null; }
    /// <summary>A few minutes more or fewer, also while it counts. There is always at least a minute left.</summary>
    public void Add(int minutes, DateTime utc)
    {
        var more = TimeSpan.FromMinutes(minutes);
        var left = Left(utc) + more;
        if (left < TimeSpan.FromMinutes(1) || left > TimeSpan.FromMinutes(120)) return;
        if (_ends != null) _ends += more; else if (_paused != null) _paused = left;
        Length += more;
    }
    /// <summary>True once, when it runs out.</summary>
    public bool Finish(DateTime utc) { if (_ends is not { } e || utc < e) return false; Reset(); return true; }
}

public enum Page { Home, Copy, Shelf, Timer, Quick, Settings, Claude, Welcome, Calendar, Note, Find, Mirror, Mixer, Desktop, Weather, Tray, Discord, More, Music, Tools, Calc, Voice, Computer, Speed, Snippets, Guide,
    /// <summary>A voice command being heard and answered.</summary>
    Talk }

public enum Do { None, Previous, Play, Next, Seek, Page, Clip, Pin, Forget, ClearClips, File, Unshelve, ClearShelf, Preset, StartTimer, ResetTimer,
    Volume, Mute, Screenshot, Lock, Dark, Setting, Connect, Allow, Deny, Later, Welcome,
    Slide, Pipette, Weather, Group, Month, Today, Session, Type, Town, CopyNote, ClearNote, Awake, MuteMic, Join, Agenda, Help,
    Query, Found, NewQuestion, StopAnswer, CopyAnswer, Lyrics, Locate, Key, Limits, Glance,
    Mode, StartWatch, Round, Remind, RemindIn, AddReminder, TickOff, Mirror, Back, Brightness, Wifi, Bluetooth, Mixer, AppVolume, AppMute, Words, Tape, Color, Unlink, Update, Tour,
    Part, TrayPart, Desktop, DeskPart, DeskStyle, DeskMove, Wall, WallKind, OwnWall, OldWall, Phone, EndPhone, Discord,
    Player, Links, Network, Focus, Arrange, Held, TakeOut, PutIn, SendAll, ZipAll, ForDays,
    // widgets
    WidgetPick, WidgetLock,
    // the steps before something is connected
    Guide,
    // looks and surfaces
    LookPick, LookSave, LookBack, Surface, Window,
    // the inbox: its address field and its button
    MailField, Mail,
    // the stocks widget
    Stock, StockDrop, StockPick, StockKey,
    // moving wallpapers
    WallMove, WallFilm,
    // permissions
    Permit,
    // the wallpaper maker
    // a wallpaper seen large
    WallLook, WallSlide, WallAlive,
    // the tools: the grid, and what each tool page can do
    Tool, ToolType, Calc, Voice, Speed, Ruler,
    // lists
    Undo, Toast, Apps,
    // the page of the music
    Shuffle, Repeat, Singer, SongVolume, SongMute,
    // power
    PowerMode, Boost,
    // the focus timer widget
    LapGo, LapLess, LapMore,
    // one widget's own choices, the groups of widgets to add, and pinning a page to the desktop
    WidgetStyle, WidgetFilter, PinPage,
    // snippets
    SnipUse, SnipPin, SnipForget, SnipNew, SnipEdit, SnipSave, SnipCancel, SnipFromNote, SnipFromClip, SnipName, SnipText,
    // puts the songs from before away
    HeardAway,
    // voice commands
    Talk }

/// <summary>Something that can be clicked, and which one of its kind.</summary>
public readonly record struct Hot(Do What, int Which = 0);

/// <summary>A value that moves like something on a spring.</summary>
struct Spring(double x)
{
    public double X = x, V;
    public void Step(double to, double dt, double stiffness, double damping, double near = 0.02)
    {
        for (double left = dt; left > 0; left -= 0.004)
        {
            double h = Math.Min(left, 0.004);
            V += ((to - X) * stiffness - V * damping) * h;
            X += V * h;
        }
        if (Math.Abs(to - X) < near && Math.Abs(V) < near * 10) { X = to; V = 0; }
    }
    public readonly bool Still(double to) => X == to && V == 0;
}

/// <summary>
/// The notch itself: a black shape hanging from the top of the screen. It knows nothing about Windows, so the
/// tests can draw it anywhere. Sizes are in points; the canvas is scaled to the screen. Black, white and red only.
/// This part has the shape and what shows while it's closed; Pages.cs has what shows once it's open.
/// </summary>
public sealed partial class NotchView
{
    public const double FaceSeconds = 2.5, NoteSeconds = 2.6;
    public const double OpenWidth = 468;
    const double RestHeight = 38, Sunk = RestHeight / 2 - 16; // what is in the closed notch was made for one of 32
    /// <summary>How far the upper corners reach out into the edge of the screen.</summary>
    double Flare => Lerp(8, 14, _open);
    static readonly SKColor White = SKColors.White, Red = new(255, 69, 58), Orange = new(255, 159, 10);
    const SKFontStyleWeight Semi = SKFontStyleWeight.SemiBold;

    Spring _w = new(120), _h = new(0), _r = new(12);
    double _open, _music, _big, _rest, _face, _note, _timerShown, _time;
    double _faceAt = -100, _noteAt = -100, _noteFor = NoteSeconds;
    string _noteText = "";
    bool _noteBad, _noteVolume, _fading;
    double _swell, _playing, _part;
    bool _growing;
    (double W, double H, double R) _headed;

    // ---- what to show ----
    public Settings Settings { get; set; } = new();
    public Track? Track { get; set; }
    public Power Power { get; set; }
    public DateTime Clock { get; set; } = DateTime.Now;
    public bool Open { get; set; }
    /// <summary>Out of the way, for a full-screen game or video.</summary>
    public bool Hidden { get; set; }
    /// <summary>Only a thin strip.</summary>
    public bool Slim { get; set; }
    /// <summary>For people who switched animations off in Windows.</summary>
    public bool Calm { get => field || Settings.Motion == 3; set; }

    /// <summary>How far it hangs below the edge of the screen, when it's an island.</summary>
    public double Lift => 6 * (_placed ? _island : Settings.Shape == 1 ? 1 : 0);
    double Round => Math.Clamp(Settings.Corners, 0, 100) / 100.0;
    public WeatherNow? Weather { get; set; }

    /// <param name="matched">The sign-in screen has just shown the scan and the tick, so it goes on from the check mark.</param>
    public void PlayFace(double delay = 0, bool matched = false) => (_faceAt, _faceSkips, _lock) = (_time + delay, matched ? 0.92 : 0, null);
    double _faceSkips;
    /// <summary>A reminder stays until it has been read. Only trouble and a timer that is up may take its place.</summary>
    bool Kept => Alert is { Open: "reminder:" };
    public void Note(string text, bool bad = false, double seconds = NoteSeconds, string icon = "")
    {
        if (Kept && !bad) return;
        // One that only counts on, such as a download, doesn't start all over.
        if (!(InNote && _alert == null && !_noteVolume && icon != "" && icon == _noteIcon)) _livelyAt = _time;
        (_noteText, _noteBad, _noteVolume, _noteAt, _noteFor, _noteIcon, _noteGadget, _alert, _noteSign) = (text, bad, false, _time, seconds, icon, null, null, Sign.None);
        _noteColor = null;
    }
    string _noteIcon = "";
    Gadget? _noteGadget;
    bool _noteCame;
    /// <summary>A Bluetooth device came or went. The battery may still arrive while this is on screen.</summary>
    public void NoteGadget(Gadget d, bool came) { if (Kept) return; Note(d.Name, false, came ? 4 : 2.6); (_noteGadget, _noteCame) = (d, came); }
    public IReadOnlyList<Gadget> Gadgets { get; set; } = [];
    Gadget? Beside => Settings.Gadgets && Gadgets.Count > 0 ? Gadgets[0] : null;
    Gadget? _beside;
    double _gadget;
    public void NoteVolume() { if (!Kept) (_noteGadget, _alert, _noteVolume, _noteBad, _noteAt, _noteFor, _noteSign) = (null, null, true, false, _time, 1.1, Sign.None); }

    bool InFace => _time >= _faceAt && _time < _faceAt + FaceSeconds - _faceSkips;
    bool InNote => _time >= _noteAt && _time < _noteAt + _noteFor;
    Track? Music => Settings.Music ? Track : null;
    bool RestMusic => Music is { Playing: true };
    /// <summary>What plays, for beside its cover in the closed notch.</summary>
    string SongText => !Settings.SongTitle || !RestMusic ? "" : Music!.Title != "" ? Music.Title : Music.Artist;
    const float SongRoom = 180, BarsRoom = 28;
    /// <summary>How far the closed notch's things keep from its ends, and where the title begins beside the cover.</summary>
    const float EndRoom = 14, CoverSide = 20, SongFrom = EndRoom + CoverSide + 8;
    float SongWide => Titled && SongText is { Length: > 0 } s ? 8 + Text.Width(s, 12.5f, Semi) is var w && w > SongRoom + 8 ? SongRoom + 8 : w : 0;

    (double W, double H, double R) Target =>
        Rising ? (120, 0, 0)
        : InFace ? (168, 148, 45 * Round)
        : Hidden ? (120, 0, 0)
        : Open ? (OpenWidth, PageHeight + (Touring ? TourRoom : 0), 58 * Round)
        : InNote && _alert != null ? (ToastsWide, ToastsTall, 30 * Round)
        : InNote ? (_noteSign != Sign.None ? Math.Max(148, Math.Ceiling(SignWide)) : NoteWide, RestHeight, RestRound)
        : Slim ? Pointed ? (112, 10, 6) : (104, 7, 5)
        : (RestWide + (Pointed ? 14 : 0), RestHeight + (Pointed ? 4 : 0), Pointed ? RestRound + 2 : RestRound);
    /// <summary>
    /// Grows with what the closed notch shows. The middle stays in the exact middle, so both sides are as wide as the
    /// wider one needs.
    /// </summary>
    double RestWide => Rested.Wide;
    (double Wide, double Nudge) Rested
    {
        get
        {
            double gap = Settings.Width == 0 ? 13 : 20, extra = Settings.Width == 2 ? 64 : 0;
            bool aside = RestMusic && ShownLeft == Slot.Clock && ShownMiddle == Slot.Nothing;
            double middle = (aside ? Wide(Slot.Clock) : Wide(ShownMiddle)) + (SenseInMiddle ? SenseWidth : 0);
            double left = 14 + (SenseAtRight || SenseInMiddle ? 0 : SenseWidth) + (RestMusic ? CoverSide + SongWide : Wide(ShownLeft)) + (MainLight ? LightRoom : 0);
            double right = 14 + (SenseAtRight ? SenseWidth : 0) + (Aside != Ticks.None ? AsideWide : Wide(ShownRight) is var wide && RestMusic ? wide > 0 ? wide + BarsRoom : 17 : wide) + BesideWide;
            // Without anything in the middle, what plays only needs the room it takes.
            double need = middle > 0 ? middle + 2 * (gap + Math.Max(left, right)) : left + right + (MusicOn ? gap : 2 * gap);
            if (OnlyDot) return (90, 0);
            // In steps, so that it doesn't twitch with every minute.
            return (Math.Min(OpenWidth, Math.Max(Alone ? Settings.Width == 0 ? 96 : 112 : Settings.Width == 0 ? MusicOn ? 200 : 176 : MusicOn ? 220 : 200, Math.Ceiling(need / 4) * 4) + extra), Nudged(left, right, middle));
        }
    }

    /// <summary>The numbers of a timer, the stopwatch or a recording at the right.</summary>
    double AsideWide => Aside is Ticks.Tape or Ticks.Voice ? Snug(Minutes(Aside == Ticks.Voice ? VoiceSeconds : TapeSeconds), 13) + 16 : Aside == Ticks.Timer ? Snug(Minutes(Math.Ceiling(Timer.Length.TotalSeconds)), 13) + 2 : Aside == Ticks.Watch ? Snug(Minutes(Math.Floor(Watch.Time(Clock.ToUniversalTime()).TotalSeconds)), 13) + 2 : 0;

    /// <summary>Nothing but the middle is there, so it only needs to be as wide as that.</summary>
    bool Alone => !MusicOn && !Timeless && ShownLeft == Slot.Nothing && ShownRight == Slot.Nothing && ShownMiddle != Slot.Nothing;

    /// <summary>How much room a place in the closed notch takes.</summary>
    double Wide(Slot s) => s switch
    {
        Slot.Clock => ClockWide(TimeText, 13), Slot.Both => Snug(DayText, 13, DateFont) + BothGap + ClockWide(TimeText, 13), Slot.Date => Snug(DayText, 13, DateFont), Slot.Battery => Bare ? 24.5 : Snug(Power.Percent + "%", 12) + 28,
        Slot.Weather => Snug($"{Weather!.Degrees:0}°", 12.5f) + 21, Slot.Meeting => Math.Min(Snug(Agenda.When(Soon!, Clock), 12), 66) + 19,
        Slot.Limit => Snug(LimitText, 12) + 20, _ => 0
    };
    /// <summary>Rather than hide behind a cover the time moves to the middle, if nothing is there.</summary>
    bool RestAside => Arranged is (Slot.Clock, Slot.Nothing, _);
    const float BothGap = 9;
    /// <summary>The same for every number with as many digits.</summary>
    static double Snug(string text, float size, int family = -1) => Text.Width(string.Concat(text.Select(c => char.IsAsciiDigit(c) ? '0' : c)), size, Semi, family);
    double ClockWide(string text, float size) => Text.Width(string.Concat(text.Select(c => char.IsAsciiDigit(c) ? '0' : c)), size, ClockWeight(size), ClockFont);

    public static readonly string[] DateWays = ["Thu 24", "Thu Dec 24", "Dec 24", "12/24"];
    string DayText
    {
        get
        {
            var c = CultureInfo.CurrentCulture;
            // The day or the month first, whichever is usual here.
            bool dayFirst = c.DateTimeFormat.MonthDayPattern.TrimStart().StartsWith('d');
            return Clock.ToString(Settings.DateAs switch { 1 => dayFirst ? "ddd d MMM" : "ddd MMM d", 2 => dayFirst ? "d MMM" : "MMM d", 3 => dayFirst ? "d/M" : "M/d", _ => "ddd d" }, c);
        }
    }

    int ClockFont => Settings.ClockFont > 0 ? Settings.ClockFont - 1 : Settings.Font;
    int DateFont => Settings.DateFont > 0 ? Settings.DateFont - 1 : Settings.Font;
    /// <summary>Thin numbers are only thin where they're large. Small ones would be hard to read.</summary>
    SKFontStyleWeight ClockWeight(float size) => Settings.ClockWeight switch { 0 => size < 19 ? SKFontStyleWeight.Normal : SKFontStyleWeight.Light, 2 => SKFontStyleWeight.Bold, _ => Semi };
    /// <summary>Everything is measured and drawn in the font of these settings.</summary>
    void Wear() => (Text.Family, Times.Way) = (Settings.Font, Settings.Hours);
    string LimitText => Limit is { } l ? $"{l.Hours:0}%" : "–";
    double BesideWide => Beside is { } d && !DeviceWaits ? AsRing ? RingRoom : d.Battery is { } b ? 33 + Snug(b + "%", 12) : 30 : 0;

    double RestRound => (Settings.Shape == 1 ? 23.75 : 21.25) * Round;

    /// <summary>The small notch swells a little under the pointer, so it feels alive before it opens.</summary>
    bool Pointed => Pointer != null && !Open && !Calm;

    double Margin => Math.Max(Math.Max(_open, _face), Math.Max(Math.Max(_glow, _flash), _halo)) > 0.01 || _island > 0 && Visible || Drips && _note > 0.01 ? Surfaces.Flows(_skin.Surface) ? 42 : 28 : 0; // room for the shadow
    /// <summary>How much of the screen it needs right now, centred on the top edge.</summary>
    public (double Width, double Height) Extent => (_w.X + Stretch + 2 * (Flare + Math.Max(Margin, BubbleRoom)) + 2, Math.Max(0, _h.X) + Margin + 2 + Lift + StackRoom);
    /// <summary>The size it is heading for, for telling whether the pointer has left it.</summary>
    public (double Width, double Height) Goal => (Target.W, Target.H + Lift);
    public bool Visible => _h.X > 0.3;

    /// <summary>Whether the next frame will look different by itself.</summary>
    public bool Moving
    {
        get
        {
            var t = Target;
            return InFace || Marking || Livelies || _faceAt > _time || Ask != null && _time - _askedAt < 1 || Page == Page.Welcome && _open > 0 && _time - _welcomeAt < 2.2 || Open && _time - _cameAt[(int)Page] < 0.36 || !_w.Still(t.W) || !_h.Still(t.H) || !_r.Still(t.R) || Flowing || _fading;
        }
    }
    /// <summary>The little bars that dance along with the music.</summary>
    public bool Dancing => Visible && !Calm && (Gliding || Waving || (Tape == Taping.On || Voicing) && (Open || _rest > 0.01) || !Open && _rest > 0.01 && (RestMusic && Aside == Ticks.None || Light is { Doing: Doing.Working or Doing.Asking }) || _glow > 0.01 || _flash > 0 || Peeking && _sample is { Dancing: true } || Open && Page == Page.Music && _sings > 0 && RestMusic && Sung is { Count: > 0 } || Open && Page == Page.Find && Answering == Answering.Thinking || Listening || Open && Page == Page.Timer && TimerMode == 1 && Watch.Running || !Open && Loading);

    double Fade(double from, double to, double dt, double speed)
    {
        if (Calm)
        {
            if (Math.Abs(from - to) > 0.3) { _still.Jump(); _fading = true; }
            return to;
        }
        double x = to + (from - to) * Math.Exp(-dt * speed);
        if (Math.Abs(x - to) < 0.004) return to;
        _fading = true;
        return x;
    }

    public void Step(double dt) { Pass(dt); Move(dt); }

    /// <summary>Time goes on, also while nothing moves and nothing is drawn. Without that, a pop-up would never know when to leave.</summary>
    public void Pass(double seconds) { _time += seconds; PassUndo(); }

    /// <summary>How long until something changes by itself.</summary>
    public double Until
    {
        get
        {
            double next = 100;
            foreach (var at in new[] { _faceAt, _noteAt + _noteFor, _doneUntil, _failUntil, _lightUntil, _cleanUntil, _titleUntil, _undoUntil }) if (at > _time) next = Math.Min(next, at - _time);
            if (_glideAt > _time) next = Math.Min(next, _glideAt - _time);
            return next;
        }
    }

    /// <summary>Moves everything along a little, for the next picture.</summary>
    public void Move(double dt)
    {
        _moved += dt;
        Wear();
        Notice();
        (_glides, _glideAt) = (false, 0); // drawing it says so again
        if (RestMusic) _cleanUntil = _time + 2;
        var t = Target;
        _still.Step(dt);
        if (Calm) { if (_w.X != t.W || _h.X != t.H) _still.Jump(); _w = new(t.W); _h = new(t.H); _r = new(t.R); }
        else
        {
            // Growing has a little bounce (what Apple calls 0.4 seconds with 20%), shrinking has almost none. It's decided
            // once per move, so a change halfway carries its speed over into the new one.
            if (t != _headed) { _growing = t.W * t.H > _headed.W * _headed.H; _headed = t; }
            var (k, c) = (_growing, Settings.Motion) switch
            {
                // A pop-up lands with a little more of it.
                (true, 1) when _alert != null && InNote && !Open && Pointer == null => (260.0, 20.5),
                // Liquid glass moves like a drop that has some weight.
                _ when Drips && _growing => (14.5 * 14.5, 2 * (Settings.Motion == 0 ? 1 : 0.72) * 14.5), _ when Drips => (17.0 * 17, 2 * 0.95 * 17),
                // Everything else goes straight to its place, in about 0.28 seconds.
                (true, 0) => (230.0, 30.3), (true, 2) => (270.0, 21.0), (true, _) => (480.0, 43.8),
                (false, 0) => (260.0, 32.2), _ => (620.0, 49.8)
            };
            // The width is a little ahead.
            if (Drips && _growing) _w.Step(t.W, dt, 15.5 * 15.5, 2 * (Settings.Motion == 0 ? 1 : 0.74) * 15.5);
            else _w.Step(t.W, dt, k * (_growing && c > 40 ? 1.3 : 1), c * (_growing && c > 40 ? 1.14 : 1));
            _h.Step(t.H, dt, k, c); _r.Step(t.R, dt, k, Drips ? 2 * Math.Sqrt(k) : 36);
        }
        _fading = _still.Moving;
        bool face = InFace, open = Open && !face && !Hidden, note = InNote && !open && !face && !Hidden;
        _open = Fade(_open, open ? 1 : 0, dt, open ? 11 : 17);
        _face = Fade(_face, face ? 1 : 0, dt, face ? 12 : 16);
        _note = Fade(_note, note ? 1 : 0, dt, 14);
        _rest = Fade(_rest, face || note || Hidden || Slim && !open ? 0 : 1, dt, 13);
        _music = Fade(_music, RestMusic ? 1 : 0, dt, 12);
        StepFlow(dt);
        StepLook(dt);
        StepSkin(dt);
        StepSlots(dt);
        StepMelt(dt);
        _placed = true;
        StepLight(dt);
        StepBubble(dt);
        StepFew(dt);
        StepBeat(dt);
        StepHalo(dt);
        _cleaned = Fade(_cleaned, Clean ? 1 : 0, dt, 12);
        _swell = Fade(_swell, Pointed && !note && !face ? 1 : 0, dt, 16);
        _playing = Fade(_playing, RestMusic ? 1 : 0, dt, 16);
        _nudge = Math.Abs(Rested.Nudge - _nudge) < 0.05 || _rest < 0.02 ? Rested.Nudge : Fade(_nudge, Rested.Nudge, dt, 12);
        StepLyrics(dt);
        StepFind(dt);
        _beside = Beside ?? _beside;
        _gadget = Fade(_gadget, Beside != null && !DeviceWaits ? 1 : 0, dt, 12);
        _timerShown = Fade(_timerShown, Timer.Active ? 1 : 0, dt, 12);
        // Pages only cross-fade while it's open. The next page is in place before it opens again.
        bool settled = _open < 0.02;
        double Swap(double x, bool on) => settled ? on ? 1 : 0 : Fade(x, on ? 1 : 0, dt, 14);
        StepMusicPage(settled, dt);
        _big = Swap(_big, Page == Page.Home);
        StepTurning(settled, dt);
        double part = Music is { Length.Ticks: > 0 } song ? song.Seconds(Clock.ToUniversalTime()) / song.Length.TotalSeconds : 0;
        _part = settled || Math.Abs(part - _part) < 0.004 ? part : Fade(_part, part, dt, 14);
        StepLive(dt);
        StepCover();
        StepGlow(dt);
        StepPages(dt);
        StepTalk(dt);
        StepPeek(dt);
    }

    // ---- drawing ----

    static float Lerp(double a, double b, double t) => (float)(a + (b - a) * t);
    static double Ramp(double x, double from, double to) => Math.Clamp((x - from) / (to - from), 0, 1);
    static double Smooth(double t) => t * t * (3 - 2 * t);
    static SKPaint Ink(SKColor c, double alpha) => new() { Color = c.WithAlpha((byte)(255 * Math.Clamp(alpha, 0, 1))), IsAntialias = true };
    static SKPaint Line(SKColor c, double alpha, double w)
    {
        var p = Ink(c, alpha);
        p.Style = SKPaintStyle.Stroke; p.StrokeWidth = (float)w; p.StrokeCap = SKStrokeCap.Round; p.StrokeJoin = SKStrokeJoin.Round;
        return p;
    }

    /// <summary>The top corners curve outwards into the edge of the screen, the bottom ones inwards.</summary>
    static SKPath Shape(float w, float h, float r, float flare)
    {
        float x = w / 2;
        flare = Math.Min(flare, h / 2);
        r = Math.Min(r, Math.Min(h - flare, x));
        // 0.62 instead of a circle's 0.55 gives the softer corner that phones have.
        const float soft = 0.64f;
        var p = new SKPath();
        p.MoveTo(-x - flare, 0);
        p.CubicTo(-x - flare * (1 - soft), 0, -x, flare * (1 - soft), -x, flare);
        p.LineTo(-x, h - r);
        p.CubicTo(-x, h - r * (1 - soft), -x + r * (1 - soft), h, -x + r, h);
        p.LineTo(x - r, h);
        p.CubicTo(x - r * (1 - soft), h, x, h - r * (1 - soft), x, h - r);
        p.LineTo(x, flare);
        p.CubicTo(x, flare * (1 - soft), x + flare * (1 - soft), 0, x + flare, 0);
        p.Close();
        return p;
    }

    /// <summary>The same soft corners all round, for the floating island.</summary>
    static SKPath Island(float w, float h, float r)
    {
        float x = w / 2;
        r = Math.Min(r, Math.Min(h / 2, x));
        // The softer corner would bulge on a small capsule, so it turns into a real circle there.
        float soft = r > h / 2 - 0.5f ? 0.5523f : 0.62f, c = r * (1 - soft);
        var p = new SKPath();
        p.MoveTo(-x + r, 0);
        p.LineTo(x - r, 0); p.CubicTo(x - c, 0, x, c, x, r);
        p.LineTo(x, h - r); p.CubicTo(x, h - c, x - c, h, x - r, h);
        p.LineTo(-x + r, h); p.CubicTo(-x + c, h, -x, h - c, -x, h - r);
        p.LineTo(-x, r); p.CubicTo(-x, c, -x + c, 0, -x + r, 0);
        p.Close();
        return p;
    }

    /// <summary>Draws with (0, 0) at the middle of the top edge of the screen.</summary>
    public void Draw(SKCanvas g)
    {
        if (!Visible) { _still.Forget(); return; }
        Wear();
        if (Lift > 0)
        {
            // Too faint to see, but it lets the pointer reach the island from the very edge of the screen.
            using var catcher = new SKPaint { Color = new(0, 0, 0, 2) };
            g.DrawRect(SKRect.Create((float)-(_w.X + Stretch) / 2, 0, (float)(_w.X + Stretch), (float)Lift + 4), catcher);
        }
        var before = (Text.Second, Text.Shade);
        (Text.Second, Text.Shade) = (SecondLine, TextShade);
        g.Save();
        g.Translate(0, (float)Lift);
        if (!Calm && !_still.Moving) DrawAll(g);
        else _still.Draw(g, new SKRect((float)-(_w.X + Stretch) / 2 - 60, -(float)Lift, (float)(_w.X + Stretch) / 2 + 60, (float)_h.X + 60), Calm, DrawAll);
        g.Restore();
        (Text.Second, Text.Shade) = before;
    }

    void DrawAll(SKCanvas g)
    {
        _frame++;
        float w = (float)_w.X, h = (float)_h.X, all = w + (float)Stretch;
        using var shape = Body(all, h, (float)Math.Max(_r.X, 0));
        double raised = Math.Max(Math.Max(_open, _face), 0.55 * _island);
        bool liquid = Surfaces.Flows(_skin.Surface), joined = Joined;
        if (liquid) raised = Math.Max(raised, _note);
        if (joined) PaintJoined(g, shape, all, (float)Math.Max(_r.X, 0), raised);
        DrawBubbles(g);
        if (_stack.Length > 0 && _note > 0.01) DrawStack(g, shape, all, h, (float)Math.Max(_r.X, 0));
        g.Save();
        // It belongs to the bubble that has the light, while there is one.
        DrawGlow(g, shape, _drop1.Inside == Ticks.Light ? 1 - Math.Clamp(_drop1.Out.X, 0, 1) : 1);
        DrawHalo(g, shape);
        if (raised > 0.01 && !joined)
        {
            Shadow(g, shape, all, h, (liquid ? Surfaces.DropDark : 0.42) * raised, liquid);
        }
        g.Restore();
        if (!joined) Paint(g, shape, all, (float)Math.Max(_r.X, 0), 1);
        g.Save();
        g.ClipPath(shape, SKClipOperation.Intersect, true);
        // Kept, for when something in it is suddenly different.
        using (var recorder = new SKPictureRecorder())
        {
            float recorded = Surfaces.Recorded;
            Surfaces.Recorded = recorded * Surfaces.Large(g.TotalMatrix);
            _lit_ = (_lampAt, _lamp);
            Within(recorder.BeginRecording(new SKRect(-all / 2 - 20, -10, all / 2 + 20, h + 20)), shape, w);
            _lit_ = default;
            _shown?.Dispose();
            _shown = recorder.EndRecording();
            Surfaces.Recorded = recorded;
        }
        if (_before is { } before) Mixed(g, _shown, before);
        else if (_wiping) Wiped(g, _shown, new SKRect(-all / 2, 0, all / 2, h));
        else g.DrawPicture(_shown);
        g.Restore();
    }

    /// <summary>What is in the notch, without the notch itself.</summary>
    void Within(SKCanvas g, SKPath shape, float w)
    {
        if (_rest > 0.01)
        {
            g.Save();
            g.Translate(0, (float)((Sunk + 2 * _swell) * (1 - _open)));
            // The time leaves before the lock comes, or one would shine through the other.
            double rest = _rest;
            _rest *= 1 - Ramp(_face, 0, 0.35);
            Rest(g, w);
            _rest = rest;
            g.Restore();
            DrawProgress(g, shape, _rest * (1 - _open));
        }
        _hot.Clear();
        _swipes.Clear();
        if (_open > 0.01) Pages(g, w);
        if (_note > 0.01) { DrawShine(g, shape, w, (float)_h.X); Noted(g, w); }
        if (_face > 0.01) Recognised(g);
    }

    string TimeText
    {
        get
        {
            Wear();
            return Clock.ToString(Settings.Seconds == 2 ? Times.Short + ":ss" : Times.Short, CultureInfo.CurrentCulture);
        }
    }
    /// <summary>The clock on the home page can have seconds that the closed notch doesn't have.</summary>
    string HomeTime => Settings.Seconds == 1 ? TimeText + Clock.ToString(":ss", CultureInfo.InvariantCulture) : TimeText;
    /// <summary>It has to be drawn again with every second that passes.</summary>
    public bool TicksOn => Visible && (Settings.Seconds == 2 && (Open || _rest > 0.01) || Settings.Seconds == 1 && Open && (Page == Page.Home || Peeking));
    /// <summary>As large as fits beside the date.</summary>
    float ClockSize => (float)Math.Min(BigTime, BigTime * 177 / ClockWide(HomeTime, BigTime));

    /// <summary>Beside what plays there is no need for the weather and the battery. They wait a moment before they come back, for between two songs.</summary>
    bool Clean => Settings.Clean && (RestMusic || _time < _cleanUntil);
    double _cleanUntil = -100, _cleaned;
    /// <summary>What a place in the closed notch has to show. Without a battery, that place has the date, or else the weather.</summary>
    Slot Placed(Slot s) => s switch { Slot.Battery when Power.Percent == null => !Has(Slot.Date) ? Slot.Date : Weather != null && !Has(Slot.Weather) ? Slot.Weather : Slot.Nothing, Slot.Weather when Weather == null => Slot.Nothing, Slot.Meeting when Soon == null => Slot.Nothing, _ => s };
    bool Has(Slot s) => Settings.Left == s || Settings.Middle == s || Settings.Right == s;
    Limits? Limit => Limits.FirstOrDefault(l => l.Hours != null);

    /// <summary>The clock, the cover and the battery stay on screen and travel to their places in the open notch.</summary>
    void Rest(SKCanvas g, float w)
    {
        double o = _open, m = _music, a = _rest * (1 - _page[7] * _open), closed = Ramp(1 - o, 0.5, 1);
        float left = -w / 2 + (float)(Math.Max(0, _nudge) * (1 - o)), right = w / 2 + (float)(Math.Min(0, _nudge) * (1 - o));
        float shift = 0;
        if (_gadget > 0.01 && _beside is { } near)
        {
            // Rightmost, with its battery as a ring or in numbers.
            double seen = a * _gadget * closed;
            if (AsRing)
            {
                Badge(g, near, right - 19, 16, 1, seen);
                right -= (float)(RingRoom * _gadget * (1 - o));
            }
            else
            {
                var text = near.Battery is { } b ? b + "%" : "";
                float tw = Text.Width(text, 12, Semi), room = near.Battery == null ? 30 : 33 + (float)Snug(text, 12);
                Icon(g, near.Kind, right - 14 - tw - (tw > 0 ? 12 : 8), 16, 16, White, seen);
                Roll(g, "device", text, right - 14 - tw, 20.3f, 12, near.Battery <= 15 ? Red : White, seen, Semi, -1);
                right -= room * (float)(_gadget * (1 - o));
            }
        }
        if (_light > 0.01) { DrawLight(g, left + 19, a * closed, _light); left += LightRoom * (float)(_light * (1 - o)); }
        // While something plays the dot is right before the bars, so that these keep their place at the end.
        float dotted = _senseRight ? (float)_sense : 0;
        if (_sense > 0.01 && _senseRight) DrawSenseDot(g, right - EndRoom - (Aside != Ticks.None ? (float)AsideWide : 17) - 9, a * closed * Math.Clamp(_sense / DotRoom, 0, 1));
        else if (_sense > 0.01)
        {
            // Before the first thing: at the left, or right beside what is alone in the middle.
            float mid = (float)_senseMiddle, wide = (float)(OnlyDot || ShownMiddle == Slot.Nothing ? 0 : Wide(ShownMiddle));
            shift = (float)_sense / 2 * mid;
            float at = left + (MainLight ? 11.5f : EndRoom + 3), beside = (float)Ease("dot beside", wide > 0 ? -wide / 2 - 9 : -shift, 16) + shift;
            DrawSenseDot(g, Lerp(at, beside, mid), a * closed * Math.Clamp(_sense / DotRoom, 0, 1));
            left += (float)(_sense * (1 - mid) * (1 - o));
            shift *= (float)(1 - o);
        }
        var places = _slots;
        // Music takes the left for its cover and title, and its bars sit at the far right. A running timer takes the right from anything, unless it has the bubble.
        // What leaves is gone before what comes can be read.
        double[] free = [Ramp(1 - m, 0.45, 1) * _slotIn[0], _slotIn[1], (1 - _asideShown) * _slotIn[2]];
        for (int i = 0; i < 3; i++) if (places[i] is Slot.Battery or Slot.Weather) free[i] *= Ramp(1 - _cleaned, 0.45, 1);
        if (Few && CanWait(places[0])) free[0] *= 1 - _waits;
        double barsShown = m * (1 - _asideShown);
        int At(Slot s) => Array.IndexOf(places, s);
        // Where something of this width sits in its place.
        float X(int place, float wide) => place switch { 0 => left + 14, 1 => shift - wide / 2, _ => right - 14 - (BarsRoom + dotted) * (float)(barsShown * (1 - o)) - wide };

        // With your color on, everything that rests in the closed notch has it. Open, it's white again.
        var rests = Mix(ClockColour, White, o);
        float header = right - 49 - (float)GearRoom - TalkButtonWide * (float)(o * Seen("talk there", Settings.Commands)); // where the open notch's right side begins, left of the settings button and the microphone
        if (Power.Percent is { } p && !_forStarter)
        {
            int place = At(Slot.Battery);
            var text = p + "%";
            float tw = Text.Width(text, 12, Semi), bare = (float)(_bare * (1 - o)), wide = (tw + 28) * (1 - bare) + 24.5f * bare;
            // Open, it only shows once it runs low.
            double few = Seen("low open", p <= 20 && !Power.PluggedIn), side = a * Lerp(place < 0 ? 0 : free[place], few, Ramp(o, 0.2, 0.8));
            float edge = Lerp(X(Math.Max(place, 0), wide) + wide, header, place < 0 ? 1 : o), y = Lerp(16, TabY, o);
            side *= Lerp(1, Clear(edge - 28 - tw), o);
            Battery(g, edge, y, 1, side, rests);
            Roll(g, "percent", text, edge - 28 - tw, y + 4.3f, 12, rests, side * Ramp(1 - bare, 0.4, 1), Semi, -1);
            header -= 72 * (float)few;
        }
        if (_asideShown > 0.01)
        {
            bool down = _aside == Ticks.Timer;
            bool tape = _aside is Ticks.Tape or Ticks.Voice;
            double seconds = _aside == Ticks.Voice ? VoiceSeconds : tape ? TapeSeconds : down ? Math.Ceiling(Timer.Left(Clock.ToUniversalTime()).TotalSeconds) : Math.Floor(Watch.Time(Clock.ToUniversalTime()).TotalSeconds);
            var text = Minutes(seconds);
            Roll(g, "aside " + _aside, text, right - 16 - Text.Width(text, 13, Semi), 20.6f, 13, down && seconds <= 10 ? Red : White,
                a * _asideShown * closed * (!tape && (down ? Timer.Paused : !Watch.Running) ? 0.5 : 1), Semi);
            if (tape) TapeDot(g, right - 16 - Text.Width(text, 13, Semi) - 10, 16, 4, a * _asideShown * closed);
        }
        for (int i = 0; i < 3 && closed > 0; i++)
        {
            double seen = a * free[i] * closed;
            if (places[i] == Slot.Date)
            {
                var day = DayText;
                Text.Draw(g, day, X(i, Text.Width(day, 13, Semi, DateFont)), 20.6f, 13, rests, seen, Semi, family: DateFont);
            }
            else if (places[i] == Slot.Both)
            {
                // The day right before the time, as one line.
                var day = DayText;
                Text.Draw(g, day, X(i, Text.Width(day, 13, Semi, DateFont) + BothGap + Text.Width(TimeText, 13, ClockWeight(13), ClockFont)), 20.6f, 13, rests, seen * Ramp(1 - _timeless, 0.45, 1), Semi, family: DateFont);
            }
            else if (places[i] == Slot.Weather && Weather is { } now)
            {
                var text = $"{now.Degrees:0}°";
                float x = X(i, Text.Width(text, 12.5f, Semi) + 21);
                Icon(g, now.Icon, x + 8, 16, 17, rests, seen);
                Roll(g, "degrees", text, x + 21, 20.5f, 12.5f, rests, seen, Semi, -1);
            }
            else if (places[i] == Slot.Meeting && Soon is { } next)
            {
                var text = Agenda.When(next, Clock);
                float wide = Math.Min(Text.Width(text, 12, Semi), 66), x = X(i, wide + 19);
                Icon(g, "calendar", x + 7, 16, 14, rests, seen);
                Text.Draw(g, text, x + 19, 20.3f, 12, rests, seen, Semi, 67);
            }
            else if (places[i] == Slot.Limit)
            {
                var text = LimitText;
                float x = X(i, Text.Width(text, 12, Semi) + 20);
                Ring(g, x + 7, 16, 5.6f, 2.4f, (Limit?.Hours ?? 0) / 100, seen);
                Roll(g, "limit", text, x + 20, 20.3f, 12, rests, seen * (Limit == null ? 0.5 : 1), Semi, -1);
            }
        }

        // The clock: in its place, then small beside the battery or large on the home page.
        {
            int both = At(Slot.Both), place = At(Slot.Clock) is var c && c >= 0 ? c : both;
            // It sets off gently: large as it is, a first step that is too long can be seen.
            double big = Smooth(_big), way = Smooth(o);
            float large = ClockSize, size = Lerp(13, Lerp(13, large, big), way);
            var weight = ClockWeight(size);
            float tw = Text.Width(TimeText, size, weight, ClockFont);
            // Rather than hide behind a cover it moves to the middle, if nothing is there.
            bool withDay = both >= 0 && both == place, aside = place == 0 && !withDay && RestAside;
            float before = withDay ? Text.Width(DayText, 13, Semi, DateFont) + BothGap : 0;
            float from = place < 0 ? shift - tw / 2 : withDay ? X(place, before + tw) + before : Lerp(X(place, tw), X(1, tw), aside ? m : 0);
            float x = Lerp(from, Lerp(header - tw, left + 36, big), way);
            // A smaller one, with seconds, keeps to the middle of the two lines beside it.
            float baseline = Lerp(20.6, Lerp(TabY + 4.7, Base(PageTop + 14, 44, large), big), way);
            if (_forStarter) { _clockAt = place == 0 || withDay ? (0, x) : place == 2 ? (2, x + tw) : (1, x + tw / 2); }
            double shown = _forStarter ? 0 : a * Lerp(place < 0 ? 0 : (aside ? 1 : free[place]) * Ramp(1 - _timeless, 0.45, 1), 1, o) * Lerp(1, Lerp(Clear(header - tw), 1, _big), o);
            Roll(g, "clock", TimeText, x, baseline, size, ClockColour, shown, weight, ClockFont, 1);
            if (HomeTime.Length > TimeText.Length) Roll(g, "clock seconds", HomeTime[TimeText.Length..], x + tw, baseline, size, ClockColour, shown * _big * Ramp(o, 0.35, 0.9), weight, ClockFont, 1);
        }

        if (Music is { } t)
        {
            float side = Lerp(13, 20, Ramp(m, 0.2, 1));
            var small = SKRect.Create(left + EndRoom + CoverSide / 2 - side / 2, 16 - side / 2, side, side);
            // It grows into the large one on the page of the music. Elsewhere it just leaves.
            float page = BigCover / 2 * Lerp(0.88, 1, _playing), px = L + BigCover / 2, py = PageTop + BigCover / 2;
            var large = new SKRect(px - page, py - page, px + page, py + page);
            double alone = _onMusic;
            Cover(g, new SKRect(Lerp(small.Left, large.Left, o), Lerp(small.Top, large.Top, o), Lerp(small.Right, large.Right, o), Lerp(small.Bottom, large.Bottom, o)),
                Lerp(6, 20, o), a * Lerp(1, Lerp(1, 0.85, (1 - _playing) * alone), o) * Lerp(Ramp(m, 0.2, 0.9), _onMusic, o));
            if (SongText != "" && closed > 0)
            {
                // It has all the room up to the next thing, and fades out there, also while the notch is still growing.
                bool clock = RestAside && ShownLeft == Slot.Clock;
                double next = clock || ShownMiddle != Slot.Nothing ? -(clock ? Wide(Slot.Clock) : Wide(ShownMiddle)) / 2 - 12
                    : RestWide / 2 - (Aside != Ticks.None ? EndRoom + AsideWide + 10 : Wide(ShownRight) is var wide && wide > 0 ? EndRoom + BarsRoom + wide + 10 : EndRoom + 17 + 8) - (_senseRight ? _sense : 0);
                float from = left + SongFrom, room = Math.Max(20, (float)(next + RestWide / 2 - SongFrom - (MainLight ? LightRoom : 0)));
                float to = Math.Min(from + room + 2, (float)Ease("song ends", next - RestWide / 2, 12) + w / 2);
                if (to > from + 8)
                {
                    g.Save();
                    g.ClipRect(new SKRect(from - 1, 0, to, 32));
                    Turn(g, "rest song", SongText, a * Ramp(m, 0.55, 1) * closed * _titled, new SKRect(from - 8, 0, to, 32), (text, x) => Glide(g, "rest", text, from, 20.4f, 12.5f, x * 0.85, room, Semi));
                    g.Restore();
                }
            }
            Bars(g, right - EndRoom, 16, _playing, a * Ramp(barsShown, 0.2, 1) * closed);
            if (Settings.SongLine && _progress < 0.5 && t.Length > TimeSpan.Zero && w > 150)
            {
                float y = (float)_h.X - 2.6f, from = left + EndRoom, wide = w - 2 * EndRoom;
                using (var rail = Ink(White, a * m * closed * 0.16)) g.DrawRoundRect(SKRect.Create(from, y, wide, 1.6f), 0.8f, 0.8f, rail);
                using (var ink = Ink(CoverTint, a * m * closed * 0.95)) g.DrawRoundRect(SKRect.Create(from, y, Math.Max(1.6f, wide * (float)Math.Clamp(_part, 0, 1)), 1.6f), 0.8f, 0.8f, ink);
            }
        }
    }

    /// <summary>A device's picture in a ring that shows its battery.</summary>
    void Badge(SKCanvas g, Gadget d, float cx, float cy, float scale, double alpha)
    {
        if (alpha < 0.01) return;
        Icon(g, d.Kind, cx, cy, (d.Battery == null ? 17 : 11.5f) * scale, White, alpha);
        if (d.Battery is not { } b) return;
        using (var rail = Line(White, alpha * 0.22, 1.9 * scale)) g.DrawCircle(cx, cy, 9.4f * scale, rail);
        using var arc = Line(b <= 15 ? Red : Accent, alpha, 1.9 * scale);
        g.DrawArc(SKRect.Create(cx - 9.4f * scale, cy - 9.4f * scale, 18.8f * scale, 18.8f * scale), -90, 3.6f * Math.Min(b, 99.99f), false, arc);
    }

    /// <summary>A small ring that fills up, red once there is little left.</summary>
    void Ring(SKCanvas g, float cx, float cy, float r, float thick, double part, double alpha)
    {
        using (var rail = Line(White, alpha * 0.22, thick)) g.DrawCircle(cx, cy, r, rail);
        using var arc = Line(part >= 0.9 ? Red : Accent, alpha, thick);
        if (part > 0.004) g.DrawArc(SKRect.Create(cx - r, cy - r, 2 * r, 2 * r), -90, 360 * (float)Math.Min(part, 0.9999), false, arc);
    }

    string PowerWords => Power.PluggedIn ? Power.Percent >= 100 ? "  full" : "  charging"
        : Power.SecondsLeft > 60 ? Power.SecondsLeft >= 3600 ? $"  {Power.SecondsLeft / 3600} h {Power.SecondsLeft % 3600 / 60} min left" : $"  {Power.SecondsLeft / 60} min left" : "";

    void Battery(SKCanvas g, float right, float cy, float scale, double alpha, SKColor? tint = null)
    {
        if (alpha < 0.01 || Power.Percent is not { } p) return;
        var own = tint ?? White;
        g.Save();
        g.Translate(right, cy);
        g.Scale(scale);
        var body = SKRect.Create(-24.5f, -5.5f, 21.5f, 11);
        using (var edge = Line(own, alpha * 0.5, 1)) g.DrawRoundRect(body, 3.4f, 3.4f, edge);
        using (var nub = Ink(own, alpha * 0.5)) g.DrawRoundRect(SKRect.Create(-1.9f, -2, 1.6f, 4), 0.8f, 0.8f, nub);
        double low = Seen("low", p <= 20 && !Power.PluggedIn, 8), charging = Seen("charging", Power.PluggedIn, 10);
        using (var fill = Ink(Mix(own, Red, low), alpha))
            g.DrawRoundRect(SKRect.Create(body.Left + 1.8f, body.Top + 1.8f, Math.Max(2, (body.Width - 3.6f) * Math.Min(p, 100) / 100f), body.Height - 3.6f), 1.9f, 1.9f, fill);
        if (charging > 0.01)
        {
            using var bolt = SKPath.ParseSvgPathData("M1.2 -5.6 L-3.4 0.9 L-0.5 0.9 L-1.2 5.6 L3.4 -0.9 L0.5 -0.9 Z")!;
            g.Translate(body.MidX, 0);
            g.Scale(Lerp(0.4, 1, charging));
            using (var halo = Line(SKColors.Black, alpha * charging, 2.2)) g.DrawPath(bolt, halo);
            using (var ink = Ink(White, alpha * charging)) g.DrawPath(bolt, ink);
        }
        g.Restore();
    }

    SKImage? _cover, _coverWas;
    double _coverIn = 1, _coverGone = -1;

    /// <summary>A new cover fades in over the last one. It often comes a moment after the song's name, so the last one waits for it.</summary>
    void StepCover()
    {
        if (Track?.Art is var art && art == _cover) _coverGone = -1;
        else
        {
            if (_coverGone < 0) _coverGone = _time;
            if (Calm || art != null || Track == null || _time - _coverGone > 0.7) { (_coverWas, _cover, _coverIn, _coverGone) = (_cover, art, 0, -1); (_tintWas, _tint) = (_tint, TintOf(art)); if (_music < 0.3 && !Open) _coverIn = 1; }
            _fading = true;
        }
        if ((_coverIn = Fade(_coverIn, 1, _dt, 8)) == 1) _coverWas = null;
    }

    void Cover(SKCanvas g, SKRect at, float radius, double alpha)
    {
        if (alpha < 0.01) return;
        using var round = new SKRoundRect(at, radius);
        using (var back = Ink(new SKColor(38, 38, 38), alpha)) g.DrawRoundRect(round, back);
        g.Save();
        g.ClipRoundRect(round, SKClipOperation.Intersect, true);
        if (_coverIn < 1) Art(_coverWas, _cover == null ? 1 - _coverIn : 1);
        Art(_cover, _coverIn);
        g.Restore();

        void Art(SKImage? art, double shown)
        {
            if (art != null)
            {
                float side = Math.Min(art.Width, art.Height);
                using var paint = Ink(White, alpha * shown);
                g.DrawImage(art, SKRect.Create((art.Width - side) / 2, (art.Height - side) / 2, side, side), at, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Nearest), paint);
                return;
            }
            // A plain note, for apps that send no cover.
            float s = at.Width / 24;
            g.Save();
            g.Translate(at.MidX - 12 * s, at.MidY - 12 * s);
            g.Scale(s);
            using var ink = Ink(White, alpha * shown * 0.8);
            g.DrawOval(9, 16.6f, 2.6f, 2.1f, ink);
            g.DrawOval(15.6f, 15.2f, 2.6f, 2.1f, ink);
            using var stem = SKPath.ParseSvgPathData("M10.2 16.6 L10.2 7.4 L18.2 5.7 L18.2 15.2 L16.8 15.2 L16.8 9 L11.6 10.1 L11.6 16.6 Z")!;
            g.DrawPath(stem, ink);
            g.Restore();
        }
    }

    void Bars(SKCanvas g, float right, float cy, double playing, double alpha)
    {
        if (alpha < 0.01) return;
        using var ink = Ink(CoverTint, alpha);
        for (int i = 0; i < 4; i++)
        {
            double beat = Calm ? 0.35 : 0.35 * (1 - playing) + playing * (0.5 + 0.3 * Math.Sin(_time * (5.1 + i * 1.3) + i * 1.9) + 0.2 * Math.Sin(_time * (9.7 - i) + i));
            if (!Calm) beat = Beating(i, beat);
            float h = Lerp(3, 14, Math.Clamp(beat, 0, 1));
            g.DrawRoundRect(SKRect.Create(right - 17 + i * 4.8f, cy - h / 2, 2.6f, h), 1.3f, 1.3f, ink);
        }
    }

    static string Minutes(double seconds) => seconds >= 3600 ? $"{(int)seconds / 3600}:{(int)seconds / 60 % 60:00}:{(int)seconds % 60:00}" : $"{(int)seconds / 60}:{(int)seconds % 60:00}";

    /// <summary>A message is as wide as its words need, and never wider than the open notch.</summary>
    double NoteWide => _noteVolume || _noteText is "Charging" or "Battery low" ? 300 : Math.Clamp(Math.Ceiling(Text.Width(_noteText, 13, Semi)) + (_noteGadget != null ? 156 : 62), 300, 432);

    void Noted(SKCanvas g, float w) => Soft(g, _note, 0, 6, new SKRect(-w / 2, 0, w / 2, _alert != null ? (float)_h.X + 8 : 44), () =>
    {
        if (_alert != null) { DrawToasts(g, w); return; }
        var area = new SKRect(-w / 2, -4, w / 2, 40);
        g.Translate(0, (float)Sunk);
        if (_noteVolume)
        {
            Morph(g, "note icon", Volume.Muted ? "muted" : "speaker", -w / 2 + 25, 16, 17, White, _note);
            Slider(g, SKRect.Create(-w / 2 + 43, 13, w - 98, 6), _volume, _note);
            var level = Volume.Muted ? "Off" : $"{Volume.Level * 100:0}";
            Roll(g, "note level", level, w / 2 - 16 - Text.Width(level, 12.5f, Semi), 20.5f, 12.5f, White, _note, Semi);
            return;
        }
        if (_noteGadget is { } d)
        {
            d = _noteCame ? Gadgets.FirstOrDefault(x => x.Name == d.Name) ?? d : d with { Battery = null };
            Turn(g, "gadget", d.Kind, _note, area, (kind, a) => Badge(g, d with { Kind = kind }, -w / 2 + 25, 16, 1, a * (_noteCame ? 1 : 0.5)));
            if (_noteCame) Disc(g, -w / 2 + 33.5f, 24, 5.5f, _time - _noteAt - 0.1, _note);
            var end = d.Battery is { } b ? b + "%" : _noteCame ? "Connected" : "Disconnected";
            float room = w - 44 - 18 - Text.Width(end, 12.5f, Semi) - 10;
            Turn(g, "note", _noteText, _note, area, (text, a) => Text.Draw(g, text, -w / 2 + 44, 20.6f, 13, White, a, Semi, room));
            Word(g, "gadget end", end, _note, area, text => w / 2 - 18 - Text.Width(text, 12.5f, Semi), 20.5f, 12.5f, d.Battery is <= 15 ? Red : White, d.Battery == null ? 0.6 : 1, Semi);
            return;
        }
        if (_noteSign != Sign.None)
        {
            float from = -(float)SignWide / 2;
            Disc(g, from + 22, 16, 9, _time - _noteAt, _note, _noteSign == Sign.Cross, _noteColor);
            Turn(g, "note", _noteText, _note, area, (text, a) => Text.Draw(g, text, from + 40, 20.6f, 13, White, a, Semi, NoteRoom));
            return;
        }
        bool power = _noteText is "Charging" or "Battery low";
        if (_noteIcon != "")
        {
            g.Save();
            float size = (float)Lerp(0.4, 1, Pop(Lively - 0.06));
            g.Scale(size, size, w / 2 - 24, 16);
            Play(g, _noteIcon, w / 2 - 24, 16, 17, Mix(NoteColour, White, 0.15), _note);
            g.Restore();
        }
        Turn(g, "note", _noteText, _note, area, (text, a) => Text.Draw(g, text, -w / 2 + 16, 20.6f, 13, _noteBad ? Red : White, a, Semi, w - (power ? 110 : _noteIcon != "" ? 58 : 32)));
        if (!power || Power.Percent is not { } p) return;
        Battery(g, w / 2 - 14, 16, 1, _note);
        var percent = p + "%";
        Roll(g, "note percent", percent, w / 2 - 42 - Text.Width(percent, 12, Semi), 20.3f, 12, _noteBad ? Red : White, _note, Semi);
    });
}
