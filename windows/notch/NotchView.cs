using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What a music or video app says it is playing.</summary>
public sealed record Track(string Title, string Artist, SKImage? Art, bool Playing, TimeSpan Position, TimeSpan Length,
    DateTime ReadAt, bool CanSeek, bool CanNext, bool CanPrevious)
{
    public double Seconds(DateTime now) => Math.Clamp(Position.TotalSeconds + (Playing ? (now - ReadAt).TotalSeconds : 0), 0, Math.Max(Length.TotalSeconds, 0));
}

/// <param name="Percent">Null on a PC without a battery.</param>
public readonly record struct Power(int? Percent, bool PluggedIn, int SecondsLeft);

/// <summary>Something that was copied.</summary>
public sealed record Clip(int Id, string Text, SKImage? Picture, bool Pinned);

public sealed record ShelfFile(string Path, SKImage? Icon)
{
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
    /// <summary>True once, when it runs out.</summary>
    public bool Finish(DateTime utc) { if (_ends is not { } e || utc < e) return false; Reset(); return true; }
}

public enum Page { Home, Copy, Shelf, Timer, Quick, Settings, Claude, Welcome, Calendar, Note, Find, Mirror, Mixer, Desktop, Weather, Tray, Discord }

public enum Do { None, Previous, Play, Next, Seek, Page, Clip, Pin, Forget, ClearClips, File, Unshelve, ClearShelf, Preset, StartTimer, ResetTimer,
    Volume, Mute, Screenshot, Lock, Dark, Setting, Connect, Allow, Deny, Later, Welcome,
    Slide, Pipette, Weather, Group, Month, Today, Session, Type, Town, CopyNote, ClearNote, Awake, MuteMic, Join, Agenda, Help,
    Query, Found, NewQuestion, StopAnswer, CopyAnswer, Lyrics, Locate, Key, Limits, Glance,
    Mode, StartWatch, Round, Remind, RemindIn, AddReminder, TickOff, Mirror, Back, Brightness, Wifi, Bluetooth, Mixer, AppVolume, AppMute, Words, Tape, Color, Unlink, Update, Tour,
    Part, TrayPart, Desktop, DeskPart, DeskStyle, DeskMove, Wall, WallKind, OwnWall, OldWall, Phone, EndPhone, Discord }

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
    public const double OpenWidth = 460;
    const double RestHeight = 32, Flare = 8;
    static readonly SKColor White = SKColors.White, Red = new(255, 69, 58), Orange = new(255, 159, 10);
    const SKFontStyleWeight Semi = SKFontStyleWeight.SemiBold;

    Spring _w = new(120), _h = new(0), _r = new(12);
    double _open, _music, _homeMusic, _big, _rest, _face, _note, _timerShown, _time;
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
    public bool Calm { get; set; }

    /// <summary>How far it hangs below the edge of the screen, when it's an island.</summary>
    public double Lift => 6 * (_placed ? _island : Settings.Shape == 1 ? 1 : 0);
    double Round => Math.Clamp(Settings.Corners, 0, 100) / 100.0;
    public WeatherNow? Weather { get; set; }

    /// <param name="matched">The sign-in screen has just shown the scan and the tick, so it goes on from the white disc.</param>
    public void PlayFace(double delay = 0, bool matched = false) => (_faceAt, _faceSkips) = (_time + delay, matched ? 0.92 : 0);
    double _faceSkips;
    /// <summary>A reminder stays until it has been read. Only trouble and a timer that is up may take its place.</summary>
    bool Kept => Alert is { Open: "reminder:" };
    public void Note(string text, bool bad = false, double seconds = NoteSeconds, string icon = "")
    {
        if (Kept && !bad) return;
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
    const float SongRoom = 104, BarsRoom = 28;
    float SongWide => Titled && SongText is { Length: > 0 } s ? 8 + Text.Width(s, 12.5f, Semi) is var w && w > SongRoom + 8 ? SongRoom + 8 : w : 0;

    (double W, double H, double R) Target =>
        Rising ? (120, 0, 0)
        : InFace ? (168, 148, 36 * Round)
        : Hidden ? (120, 0, 0)
        : Open ? (OpenWidth, PageHeight + (Touring ? TourRoom : 0), 32 * Round)
        : InNote && _alert != null ? (AlertWide(_alert), AlertH, 20 * Round)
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
            bool aside = RestMusic && Shown(Settings.Left) == Slot.Clock && Shown(Settings.Middle) == Slot.Nothing;
            double middle = aside ? Wide(Slot.Clock) : Wide(Shown(Settings.Middle));
            double left = 14 + (SenseAtRight ? 0 : SenseWidth) + (RestMusic ? 16 + SongWide : Wide(ShownLeft)) + (MainLight ? LightRoom : 0);
            double right = 14 + (SenseAtRight ? SenseWidth : 0) + (Aside == Ticks.Tape ? Snug(Minutes(TapeSeconds), 13) + 16 : Aside == Ticks.Timer ? Snug(Minutes(Math.Ceiling(Timer.Length.TotalSeconds)), 13) + 2 : Aside == Ticks.Watch ? Snug(Minutes(Math.Floor(Watch.Time(Clock.ToUniversalTime()).TotalSeconds)), 13) + 2 : Wide(Shown(AtRight)) is var wide && RestMusic ? wide > 0 ? wide + BarsRoom : 19 : wide) + BesideWide;
            // Without anything in the middle, what plays only needs the room it takes.
            double need = middle > 0 ? middle + 2 * (gap + Math.Max(left, right)) : (Timeless ? left + right : 2 * Math.Max(left, right)) + gap;
            // In steps, so that it doesn't twitch with every minute.
            return (Math.Min(OpenWidth, Math.Max(Alone ? Settings.Width == 0 ? 96 : 112 : Settings.Width == 0 || Timeless ? 176 : 200, Math.Ceiling(need / 4) * 4) + extra), Nudged(left, right, middle));
        }
    }

    /// <summary>Nothing but the middle is there, so it only needs to be as wide as that.</summary>
    bool Alone => !MusicOn && !Timeless && ShownLeft == Slot.Nothing && Shown(AtRight) == Slot.Nothing && Shown(Settings.Middle) != Slot.Nothing;

    /// <summary>How much room a place in the closed notch takes.</summary>
    double Wide(Slot s) => s switch
    {
        Slot.Clock => ClockWide(TimeText, 13), Slot.Both => Snug(DayText, 13, DateFont) + BothGap + ClockWide(TimeText, 13), Slot.Date => Snug(DayText, 13, DateFont), Slot.Battery => Bare ? 24.5 : Snug(Power.Percent + "%", 12) + 28,
        Slot.Weather => Snug($"{Weather!.Degrees:0}°", 12.5f) + 21, Slot.Meeting => Math.Min(Snug(Agenda.When(Soon!, Clock), 12), 66) + 19,
        Slot.Limit => Snug(LimitText, 12) + 20, _ => 0
    };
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

    double RestRound => (Settings.Shape == 1 ? 16 : 13) * Round;

    /// <summary>The small notch swells a little under the pointer, so it feels alive before it opens.</summary>
    bool Pointed => Pointer != null && !Open && !Calm;

    double Margin => Math.Max(Math.Max(_open, _face), _glow) > 0.01 || _island > 0 && Visible ? 28 : 0; // room for the shadow
    /// <summary>How much of the screen it needs right now, centred on the top edge.</summary>
    public (double Width, double Height) Extent => (_w.X + Stretch + 2 * (Flare + Math.Max(Margin, BubbleRoom)) + 2, Math.Max(0, _h.X) + Margin + 2 + Lift);
    /// <summary>The size it is heading for, for telling whether the pointer has left it.</summary>
    public (double Width, double Height) Goal => (Target.W, Target.H + Lift);
    public bool Visible => _h.X > 0.3;

    /// <summary>Whether the next frame will look different by itself.</summary>
    public bool Moving
    {
        get
        {
            var t = Target;
            return InFace || Marking || _faceAt > _time || Ask != null && _time - _askedAt < 1 || Page == Page.Welcome && _open > 0 && _time - _welcomeAt < 2.2 || Open && _time - _cameAt[(int)Page] < 0.9 || !_w.Still(t.W) || !_h.Still(t.H) || !_r.Still(t.R) || Flowing || _fading;
        }
    }
    /// <summary>The little bars that dance along with the music.</summary>
    public bool Dancing => Visible && !Calm && (Gliding || Tape == Taping.On && (Open || _rest > 0.01) || !Open && _rest > 0.01 && (RestMusic && Aside == Ticks.None || Light is { Doing: Doing.Working or Doing.Asking }) || _glow > 0.01 || Peeking && _sample is { Dancing: true } || Open && Page == Page.Home && _sings > 0 && RestMusic && Sung is { Count: > 0 } || Open && Page == Page.Find && Answering == Answering.Thinking || Open && Page == Page.Timer && TimerMode == 1 && Watch.Running || !Open && Loading);

    double Fade(double from, double to, double dt, double speed)
    {
        if (Calm) return to;
        double x = to + (from - to) * Math.Exp(-dt * speed);
        if (Math.Abs(x - to) < 0.004) return to;
        _fading = true;
        return x;
    }

    public void Step(double dt) { Pass(dt); Move(dt); }

    /// <summary>Time goes on, also while nothing moves and nothing is drawn. Without that, a pop-up would never know when to leave.</summary>
    public void Pass(double seconds) => _time += seconds;

    /// <summary>How long until something changes by itself.</summary>
    public double Until
    {
        get
        {
            double next = 100;
            foreach (var at in new[] { _faceAt, _noteAt + _noteFor, _doneUntil, _failUntil, _lightUntil, _cleanUntil, _titleUntil }) if (at > _time) next = Math.Min(next, at - _time);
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
        if (Calm) { _w = new(t.W); _h = new(t.H); _r = new(t.R); }
        else
        {
            // Growing has a little bounce (what Apple calls 0.4 seconds with 20%), shrinking has almost none. It's decided
            // once per move, so a change halfway carries its speed over into the new one.
            if (t != _headed) { _growing = t.W * t.H > _headed.W * _headed.H; _headed = t; }
            var (k, c) = (_growing, Settings.Motion) switch
            {
                (true, 0) => (150.0, 24.5), (true, 2) => (270.0, 19.0), (true, _) => (247.0, 25.0),
                (false, 0) => (200.0, 28.3), _ => (340.0, 35.0)
            };
            _w.Step(t.W, dt, k, c); _h.Step(t.H, dt, k, c); _r.Step(t.R, dt, k, 36);
        }
        _fading = false;
        bool face = InFace, open = Open && !face && !Hidden, note = InNote && !open && !face && !Hidden;
        _open = Fade(_open, open ? 1 : 0, dt, open ? 11 : 17);
        _face = Fade(_face, face ? 1 : 0, dt, face ? 12 : 16);
        _note = Fade(_note, note ? 1 : 0, dt, 14);
        _rest = Fade(_rest, face || note || Hidden || Slim && !open ? 0 : 1, dt, 13);
        _music = Fade(_music, RestMusic ? 1 : 0, dt, 12);
        StepFlow(dt);
        StepLook(dt);
        StepSlots(dt);
        StepMelt(dt);
        _placed = true;
        StepLight(dt);
        StepBubble(dt);
        StepFew(dt);
        StepBeat(dt);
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
        _homeMusic = Swap(_homeMusic, Page == Page.Home && Music != null);
        _big = Swap(_big, Page == Page.Home);
        for (int i = 0; i < _page.Length; i++) _page[i] = Swap(_page[i], (int)Page == i);
        double part = Music is { Length.Ticks: > 0 } song ? song.Seconds(Clock.ToUniversalTime()) / song.Length.TotalSeconds : 0;
        _part = settled || Math.Abs(part - _part) < 0.004 ? part : Fade(_part, part, dt, 14);
        StepLive(dt);
        StepCover();
        StepGlow(dt);
        StepPages(dt);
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
        const float soft = 0.62f;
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
        if (!Visible) return;
        Wear();
        if (Lift > 0)
        {
            // Too faint to see, but it lets the pointer reach the island from the very edge of the screen.
            using var catcher = new SKPaint { Color = new(0, 0, 0, 2) };
            g.DrawRect(SKRect.Create((float)-(_w.X + Stretch) / 2, 0, (float)(_w.X + Stretch), (float)Lift + 4), catcher);
        }
        g.Save();
        g.Translate(0, (float)Lift);
        DrawAll(g);
        g.Restore();
    }

    void DrawAll(SKCanvas g)
    {
        _frame++;
        float w = (float)_w.X, h = (float)_h.X, all = w + (float)Stretch;
        using var shape = Body(all, h, (float)Math.Max(_r.X, 0));
        double raised = Math.Max(Math.Max(_open, _face), 0.55 * _island);
        DrawBubbles(g);
        double solid = Solid;
        g.Save();
        // What is under it would show through it.
        if (solid < 1) g.ClipPath(shape, SKClipOperation.Difference, true);
        // It belongs to the bubble that has the light, while there is one.
        DrawGlow(g, shape, _drop1.Inside == Ticks.Light ? 1 - Math.Clamp(_drop1.Out.X, 0, 1) : 1);
        if (raised > 0.01)
        {
            Shadow(g, shape, all, h, 0.42 * raised);
        }
        g.Restore();
        using (var black = Ink(Backing, solid)) g.DrawPath(shape, black);
        g.Save();
        g.ClipPath(shape, SKClipOperation.Intersect, true);
        Sheen(g, shape, h, Math.Max(_open, Lerp(0.35, 0.6, _island)));
        // Kept, for when something in it is suddenly different.
        using (var recorder = new SKPictureRecorder())
        {
            Within(recorder.BeginRecording(new SKRect(-all / 2 - 20, -10, all / 2 + 20, h + 20)), shape, w);
            _shown?.Dispose();
            _shown = recorder.EndRecording();
        }
        if (_before is { } before)
        {
            // Added together, what is the same in both doesn't dim halfway.
            g.SaveLayer();
            using (var comes = Ink(White, 1 - _melt)) g.DrawPicture(_shown, comes);
            using (var goes = Ink(White, _melt)) { goes.BlendMode = SKBlendMode.Plus; g.DrawPicture(before, goes); }
            g.Restore();
        }
        else g.DrawPicture(_shown);
        g.Restore();
    }

    /// <summary>What is in the notch, without the notch itself.</summary>
    void Within(SKCanvas g, SKPath shape, float w)
    {
        if (_rest > 0.01)
        {
            g.Save();
            g.Translate(0, 2 * (float)(_swell * (1 - _open)));
            Rest(g, w);
            g.Restore();
            DrawProgress(g, shape, _rest * (1 - _open));
        }
        _hot.Clear();
        if (_open > 0.01) Pages(g, w);
        if (_note > 0.01) Noted(g, w);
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
    float ClockSize => (float)Math.Min(54, 54 * 172 / ClockWide(HomeTime, 54));
    /// <summary>How solid the notch itself is. Open there is much more to read on it, so then half as much shines through.</summary>
    double Solid => 1 - _through * Lerp(1, 0.5, Math.Max(_open, _note));

    /// <summary>What a place in the closed notch shows. Without a battery, that place has the date, or else the weather.</summary>
    Slot Shown(Slot s) => Placed(s) is var at && Clean && at is Slot.Battery or Slot.Weather || Timeless && at is Slot.Clock or Slot.Both ? Slot.Nothing : at;
    Slot ShownLeft => LeftTaken && CanWait(Placed(Settings.Left)) ? Slot.Nothing : Shown(Settings.Left);
    /// <summary>Beside what plays there is no need for the weather and the battery. They wait a moment before they come back, for between two songs.</summary>
    bool Clean => Settings.Clean && (RestMusic || _time < _cleanUntil);
    double _cleanUntil = -100, _cleaned;
    Slot Placed(Slot s) => s switch { Slot.Battery when Power.Percent == null => !Has(Slot.Date) ? Slot.Date : Weather != null && !Has(Slot.Weather) ? Slot.Weather : Slot.Nothing, Slot.Weather when Weather == null => Slot.Nothing, Slot.Meeting when Soon == null => Slot.Nothing, _ => s };
    bool Has(Slot s) => Settings.Left == s || Settings.Middle == s || Settings.Right == s;
    Limits? Limit => Limits.FirstOrDefault(l => l.Hours != null);

    /// <summary>The clock, the cover and the battery stay on screen and travel to their places in the open notch.</summary>
    void Rest(SKCanvas g, float w)
    {
        double o = _open, m = _music, a = _rest * (1 - _page[7] * _open), closed = Ramp(1 - o, 0.5, 1);
        float left = -w / 2 + (float)(Math.Max(0, _nudge) * (1 - o)), right = w / 2 + (float)(Math.Min(0, _nudge) * (1 - o));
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
        if (_sense > 0.01 && _senseRight) { DrawSenseDot(g, right - 15, a * closed * Math.Clamp(_sense / DotRoom, 0, 1)); right -= (float)(_sense * (1 - o)); }
        else if (_sense > 0.01) left += DrawSenses(g, left, a * closed) * (float)(1 - o);
        var places = _slots;
        // Music takes the left for its cover and title, and its bars sit at the far right. A running timer takes the right from anything, unless it has the bubble.
        // What leaves is gone before what comes can be read.
        double[] free = [Ramp(1 - m, 0.45, 1) * _slotIn[0], _slotIn[1], (1 - _asideShown) * _slotIn[2]];
        for (int i = 0; i < 3; i++) if (places[i] is Slot.Battery or Slot.Weather) free[i] *= Ramp(1 - _cleaned, 0.45, 1);
        if (Few && CanWait(places[0])) free[0] *= 1 - _waits;
        double barsShown = m * (1 - _asideShown);
        int At(Slot s) => Array.IndexOf(places, s);
        // Where something of this width sits in its place.
        float X(int place, float wide) => place switch { 0 => left + 14, 1 => -wide / 2, _ => right - 14 - BarsRoom * (float)(barsShown * (1 - o)) - wide };

        float header = right - 58 - (float)GearRoom; // where the open notch's right side begins, left of the settings button
        if (Power.Percent is { } p && !_forStarter)
        {
            int place = At(Slot.Battery);
            var text = p + "%";
            float tw = Text.Width(text, 12, Semi), bare = (float)(_bare * (1 - o)), wide = (tw + 28) * (1 - bare) + 24.5f * bare;
            double side = a * Lerp(place < 0 ? 0 : free[place], 1, Ramp(o, 0.2, 0.8));
            float edge = Lerp(X(Math.Max(place, 0), wide) + wide, header, place < 0 ? 1 : o), y = Lerp(16, 21, o);
            side *= Lerp(1, Clear(edge - 28 - tw), o);
            Battery(g, edge, y, 1, side);
            Roll(g, "percent", text, edge - 28 - tw, y + 4.3f, 12, White, side * Ramp(1 - bare, 0.4, 1), Semi, -1);
            header -= 72;
        }
        if (_asideShown > 0.01)
        {
            bool down = _aside == Ticks.Timer;
            bool tape = _aside == Ticks.Tape;
            double seconds = tape ? TapeSeconds : down ? Math.Ceiling(Timer.Left(Clock.ToUniversalTime()).TotalSeconds) : Math.Floor(Watch.Time(Clock.ToUniversalTime()).TotalSeconds);
            var text = Minutes(seconds);
            Text.Draw(g, text, right - 16 - Text.Width(text, 13, Semi), 20.6f, 13, down && seconds <= 10 ? Red : White,
                a * _asideShown * closed * (!tape && (down ? Timer.Paused : !Watch.Running) ? 0.5 : 1), Semi);
            if (tape) TapeDot(g, right - 16 - Text.Width(text, 13, Semi) - 10, 16, 4, a * _asideShown * closed);
        }
        for (int i = 0; i < 3 && closed > 0; i++)
        {
            double seen = a * free[i] * closed;
            if (places[i] == Slot.Date)
            {
                var day = DayText;
                Text.Draw(g, day, X(i, Text.Width(day, 13, Semi, DateFont)), 20.6f, 13, White, seen, Semi, family: DateFont);
            }
            else if (places[i] == Slot.Both)
            {
                // The day right before the time, as one line.
                var day = DayText;
                Text.Draw(g, day, X(i, Text.Width(day, 13, Semi, DateFont) + BothGap + Text.Width(TimeText, 13, ClockWeight(13), ClockFont)), 20.6f, 13, White, seen * Ramp(1 - _timeless, 0.45, 1), Semi, family: DateFont);
            }
            else if (places[i] == Slot.Weather && Weather is { } now)
            {
                var text = $"{now.Degrees:0}°";
                float x = X(i, Text.Width(text, 12.5f, Semi) + 21);
                Icon(g, now.Icon, x + 8, 16, 17, White, seen);
                Roll(g, "degrees", text, x + 21, 20.5f, 12.5f, White, seen, Semi, -1);
            }
            else if (places[i] == Slot.Meeting && Soon is { } next)
            {
                var text = Agenda.When(next, Clock);
                float wide = Math.Min(Text.Width(text, 12, Semi), 66), x = X(i, wide + 19);
                Icon(g, "calendar", x + 7, 16, 14, White, seen);
                Text.Draw(g, text, x + 19, 20.3f, 12, White, seen, Semi, 67);
            }
            else if (places[i] == Slot.Limit)
            {
                var text = LimitText;
                float x = X(i, Text.Width(text, 12, Semi) + 20);
                Ring(g, x + 7, 16, 5.6f, 2.4f, (Limit?.Hours ?? 0) / 100, seen);
                Roll(g, "limit", text, x + 20, 20.3f, 12, White, seen * (Limit == null ? 0.5 : 1), Semi, -1);
            }
        }

        // The clock: in its place, then small beside the battery or large on the home page.
        {
            int both = At(Slot.Both), place = At(Slot.Clock) is var c && c >= 0 ? c : both;
            float large = ClockSize, size = Lerp(13, Lerp(13, large, _big), o);
            var weight = ClockWeight(size);
            float tw = Text.Width(TimeText, size, weight, ClockFont);
            // Rather than hide behind a cover it moves to the middle, if nothing is there.
            bool withDay = both >= 0 && both == place, aside = place == 0 && !withDay && Shown(Settings.Middle) == Slot.Nothing;
            float before = withDay ? Text.Width(DayText, 13, Semi, DateFont) + BothGap : 0;
            float from = place < 0 ? -tw / 2 : withDay ? X(place, before + tw) + before : Lerp(X(place, tw), X(1, tw), aside ? m : 0);
            float x = Lerp(from, Lerp(header - tw, left + 27, _big), o);
            // A smaller one, with seconds, keeps to the middle of the two lines beside it.
            float baseline = Lerp(20.6, Lerp(25.6, 98.5 - (54 - large) * 0.36, _big), o);
            if (_forStarter) { _clockAt = place == 0 || withDay ? (0, x) : place == 2 ? (2, x + tw) : (1, x + tw / 2); }
            double shown = _forStarter ? 0 : a * Lerp(place < 0 ? 0 : (aside ? 1 : free[place]) * Ramp(1 - _timeless, 0.45, 1), 1, o) * Lerp(1, Lerp(Clear(header - tw), 1, _big), o);
            // One that has seconds changes all the time, so that one just ticks.
            if (Settings.Seconds == 2) Text.Draw(g, TimeText, x, baseline, size, ClockColour, shown, weight, family: ClockFont);
            else Roll(g, "clock", TimeText, x, baseline, size, ClockColour, shown, weight, ClockFont);
            if (HomeTime.Length > TimeText.Length) Text.Draw(g, HomeTime[TimeText.Length..], x + tw, baseline, size, ClockColour, shown * _big * Ramp(o, 0.35, 0.9), weight, family: ClockFont);
        }

        if (Music is { } t)
        {
            float side = Lerp(13, 20, Ramp(m, 0.2, 1));
            var small = SKRect.Create(left + 19 - side / 2, 16 - side / 2, side, side);
            var large = SKRect.Create(L, Song, 84, 84);
            Cover(g, new SKRect(Lerp(small.Left, large.Left, o), Lerp(small.Top, large.Top, o), Lerp(small.Right, large.Right, o), Lerp(small.Bottom, large.Bottom, o)),
                Lerp(6, 14, o), a * Lerp(Ramp(m, 0.2, 0.9), Page == Page.Home ? _homeMusic : Ramp(_homeMusic, 0.35, 1), o));
            if (SongText != "" && closed > 0)
            {
                // It fades out where the middle begins, so a long title never touches it, also while the notch is still growing.
                float from = left + 37, middle = Shown(Settings.Middle) is var s && s != Slot.Nothing ? -(float)Wide(s) / 2 - 12 : right - 40;
                middle = (float)Ease("song ends", middle - right, 12) + right;
                float to = Math.Min(from + SongRoom + 2, middle);
                if (to > from + 8)
                {
                    g.Save();
                    g.ClipRect(new SKRect(from - 1, 0, to, 32));
                    Turn(g, "rest song", SongText, a * Ramp(m, 0.55, 1) * closed * _titled, new SKRect(from - 8, 0, to, 32), (text, x) => Glide(g, "rest", text, from, 20.4f, 12.5f, x * 0.85, SongRoom, Semi));
                    g.Restore();
                }
            }
            Bars(g, right - 16, 16, _playing, a * Ramp(barsShown, 0.2, 1) * closed);
            if (Settings.SongLine && _progress < 0.5 && t.Length > TimeSpan.Zero && w > 150)
            {
                float y = (float)_h.X - 2.6f, from = left + 18, wide = w - 36;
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

    void Battery(SKCanvas g, float right, float cy, float scale, double alpha)
    {
        if (alpha < 0.01 || Power.Percent is not { } p) return;
        g.Save();
        g.Translate(right, cy);
        g.Scale(scale);
        var body = SKRect.Create(-24.5f, -5.5f, 21.5f, 11);
        using (var edge = Line(White, alpha * 0.5, 1)) g.DrawRoundRect(body, 3.4f, 3.4f, edge);
        using (var nub = Ink(White, alpha * 0.5)) g.DrawRoundRect(SKRect.Create(-1.9f, -2, 1.6f, 4), 0.8f, 0.8f, nub);
        double low = Seen("low", p <= 20 && !Power.PluggedIn, 8), charging = Seen("charging", Power.PluggedIn, 10);
        using (var fill = Ink(Mix(White, Red, low), alpha))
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
    double NoteWide => _noteVolume || _noteText is "Charging" or "Battery low" ? 292 : Math.Clamp(Math.Ceiling(Text.Width(_noteText, 13, Semi)) + (_noteGadget != null ? 156 : 62), 292, 432);

    void Noted(SKCanvas g, float w) => Soft(g, _note, 0, 6, new SKRect(-w / 2, 0, w / 2, _alert != null ? AlertH + 8 : 44), () =>
    {
        if (_alert is { } alert) { DrawAlert(g, alert, AlertWide(alert)); return; }
        var area = new SKRect(-w / 2, 0, w / 2, 44);
        if (_noteVolume)
        {
            Turn(g, "note icon", Volume.Muted ? "muted" : "speaker", _note, area, (name, a) => Icon(g, name, -w / 2 + 25, 16, 17, White, a));
            Slider(g, SKRect.Create(-w / 2 + 44, 14, w - 100, 4), _volume, _note);
            var level = Volume.Muted ? "Off" : $"{Volume.Level * 100:0}";
            Text.Draw(g, level, w / 2 - 16 - Text.Width(level, 12.5f, Semi), 20.5f, 12.5f, White, _note, Semi);
            return;
        }
        if (_noteGadget is { } d)
        {
            d = _noteCame ? Gadgets.FirstOrDefault(x => x.Name == d.Name) ?? d : d with { Battery = null };
            Turn(g, "gadget", d.Kind, _note, area, (kind, a) => Badge(g, d with { Kind = kind }, -w / 2 + 25, 16, 1, a * (_noteCame ? 1 : 0.5)));
            var end = d.Battery is { } b ? b + "%" : _noteCame ? "Connected" : "Disconnected";
            float room = w - 44 - 18 - Text.Width(end, 12.5f, Semi) - 10;
            Turn(g, "note", _noteText, _note, area, (text, a) => Text.Draw(g, text, -w / 2 + 44, 20.6f, 13, White, a, Semi, room));
            Turn(g, "gadget end", end, _note, area, (text, a) => Text.Draw(g, text, w / 2 - 18 - Text.Width(text, 12.5f, Semi), 20.5f, 12.5f, d.Battery is <= 15 ? Red : White, a * (d.Battery == null ? 0.6 : 1), Semi));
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
        if (_noteIcon != "") Icon(g, _noteIcon, w / 2 - 24, 16, 16, White, _note);
        Turn(g, "note", _noteText, _note, area, (text, a) => Text.Draw(g, text, -w / 2 + 16, 20.6f, 13, _noteBad ? Red : White, a, Semi, w - (power ? 110 : _noteIcon != "" ? 58 : 32)));
        if (!power || Power.Percent is not { } p) return;
        Battery(g, w / 2 - 14, 16, 1, _note);
        var percent = p + "%";
        Text.Draw(g, percent, w / 2 - 42 - Text.Width(percent, 12, Semi), 20.3f, 12, _noteBad ? Red : White, _note, Semi);
    });

    /// <summary>A small version of the portrait from setup: light sweeps over a face, which folds up into a white tick.</summary>
    void Recognised(SKCanvas g)
    {
        double t = _time - _faceAt + _faceSkips, a = _face;
        double lit = Calm ? 1 : Smooth(Ramp(t, 0.22, 0.8)), flash = Calm ? 0 : t > 0.8 ? 1 - Ramp(t, 0.8, 1.15) : 0;
        double fold = Calm ? 1 : Smooth(Ramp(t, 0.86, 1.12)), tick = Calm ? 1 : Ramp(t, 1.08, 1.36);
        double pop = 1 + 0.07 * Math.Sin(Math.PI * Ramp(t, 1.0, 1.35));
        if (_faceSkips > 0) { flash = 0; fold = 1; pop = Lerp(1.1, 1, Smooth(Ramp(t, 1.36, 1.8))); }
        // It comes out of the notch and goes back into it.
        g.Save();
        g.Scale(Lerp(0.55, 1, a), Lerp(0.55, 1, a), 0, 0);
        float w = Lerp(58, 58 * pop, fold), h = Lerp(74, 58 * pop, fold), cy = 60;
        var card = SKRect.Create(-w / 2, cy - h / 2, w, h);
        using var round = new SKRoundRect(card, Lerp(17, 31, fold));

        using (var glow = Ink(White, a * (0.10 * lit + 0.3 * flash)))
        using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 11)) { glow.MaskFilter = blur; g.DrawRoundRect(round, glow); }
        using (var back = Ink(new SKColor(20, 20, 20), a)) g.DrawRoundRect(round, back);
        if (fold < 1)
        {
            g.Save();
            g.ClipRoundRect(round, SKClipOperation.Intersect, true);
            float beam = card.Left + card.Width * (float)lit;
            double ink = a * (1 - fold);
            void Face(double alpha)
            {
                using var line = Line(White, alpha, 3.4);
                // The same face as the app's icon: two capsule eyes and a smile.
                using var eye = Ink(White, alpha);
                g.DrawRoundRect(SKRect.Create(-12.5f, cy - 15, 6, 14), 3, 3, eye);
                g.DrawRoundRect(SKRect.Create(6.5f, cy - 15, 6, 14), 3, 3, eye);
                using var smile = new SKPath();
                smile.MoveTo(-10, cy + 9);
                smile.QuadTo(0, cy + 19, 10, cy + 9);
                g.DrawPath(smile, line);
            }
            Face(ink * 0.25);
            g.Save();
            g.ClipRect(new SKRect(card.Left, card.Top, beam, card.Bottom));
            Face(ink);
            g.Restore();
            if (lit is > 0 and < 1)
            {
                using var trail = SKShader.CreateLinearGradient(new(beam - 26, 0), new(beam, 0), [White.WithAlpha(0), White.WithAlpha((byte)(110 * ink))], SKShaderTileMode.Clamp);
                using (var p = new SKPaint { Shader = trail }) g.DrawRect(new SKRect(beam - 26, card.Top, beam, card.Bottom), p);
                using (var p = Ink(White, ink)) g.DrawRect(SKRect.Create(beam - 0.8f, card.Top, 1.6f, card.Height), p);
            }
            g.Restore();
            using var edge = Line(White, ink * (0.25 + 0.35 * lit), 1.2);
            g.DrawRoundRect(round, edge);
        }
        using (var white = Ink(White, a * Math.Max(fold, flash * 0.9))) g.DrawRoundRect(round, white);
        if (tick > 0)
        {
            using var path = new SKPath();
            path.MoveTo(-11.5f, cy + 1);
            path.LineTo(-3.5f, cy + 9);
            path.LineTo(12, cy - 8.5f);
            using var measure = new SKPathMeasure(path);
            using var part = new SKPath();
            measure.GetSegment(0, measure.Length * (float)Smooth(tick), part, true);
            using var line = Line(SKColors.Black, a, 4.6);
            g.DrawPath(part, line);
        }
        const string words = "Unlocked";
        Text.Draw(g, words, -Text.Width(words, 14, SKFontStyleWeight.SemiBold) / 2, 124, 14, White, a * (Calm ? 1 : Ramp(t, 1.0, 1.3)), SKFontStyleWeight.SemiBold);
        g.Restore();
    }
}
