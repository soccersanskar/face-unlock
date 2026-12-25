using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The bubble beside the closed notch, the page with the timer, the stopwatch and the reminders, and the mirror.</summary>
public sealed partial class NotchView
{
    // ---- the bubble ----

    public Lapse Watch { get; private set; } = new();
    enum Ticks { None, Tape, Timer, Watch, Light }
    /// <summary>What runs, the most important first. A recording must never be forgotten.</summary>
    Ticks Running(int nth) => new[] { Tape == Taping.On ? Ticks.Tape : Ticks.None, Timer.Active ? Ticks.Timer : Ticks.None, Watch.Active ? Ticks.Watch : Ticks.None }.Where(t => t != Ticks.None).ElementAtOrDefault(nth);

    /// <summary>What runs at the right of the closed notch. While music plays that goes into the bubble instead.</summary>
    Ticks Aside => Apart && RestMusic ? Ticks.None : Running(0);
    /// <summary>The time that runs beside something that already has the notch.</summary>
    Ticks Second => Running(RestMusic ? 0 : 1);
    /// <summary>What is in the bubble at the right. The light of Claude always has its place there, whatever else goes on.</summary>
    Ticks Bubbled => !Apart ? Ticks.None : Light != null ? Ticks.Light : Second;
    /// <summary>Only while Claude has the right, a second time has a bubble at the left.</summary>
    Ticks BubbledLeft => Apart && Light != null ? Second : Ticks.None;
    bool Apart => Settings.Split;
    bool BubblesOut => !Open && !Hidden && !Slim && !InFace && !InNote;

    const double BubbleW = 36, BubbleGap = 7;
    /// <summary>A bubble: how far it is out, what is in it, and since when.</summary>
    sealed class Drop(int side) { public readonly int Side = side; public Spring Out = new(0); public Ticks Inside; public double Since = -100; }
    readonly Drop _drop1 = new(1), _drop2 = new(-1);
    Ticks _aside;
    double _asideShown;
    double BubbleFlare => Flare * (1 - _island);
    /// <summary>How far the bubbles reach beyond the notch's own edge.</summary>
    double BubbleRoom => Math.Max(_drop1.Out.X, _drop2.Out.X) < 0.002 ? 0 : BubbleGap + 2 * BubbleFlare + BubbleW * 1.1 + (_glow > 0.01 && _drop1.Out.X >= 0.002 ? 16 : 0);

    /// <summary>What is in the bubble under the pointer.</summary>
    Ticks Under => !BubblesOut || Pointer is not { } p || p.Y >= RestHeight + 6 ? Ticks.None
        : p.X > _w.X / 2 + BubbleFlare ? Bubbled : p.X < -_w.X / 2 - BubbleFlare ? BubbledLeft : Ticks.None;
    /// <summary>Whether the pointer is on a bubble rather than on the notch.</summary>
    public bool OverBubble => Under != Ticks.None;
    public bool TapeBubble => Under == Ticks.Tape;
    public bool LightBubble => Under == Ticks.Light;
    /// <summary>Whether Claude's light has its own bubble now.</summary>
    public bool LightOut => BubblesOut && Bubbled == Ticks.Light;
    /// <summary>Opens the timer page at what the bubble shows.</summary>
    public void FollowBubble() => TimerMode = Under == Ticks.Watch ? 1 : 0;

    void StepBubble(double dt)
    {
        StepDrop(_drop1, Bubbled);
        StepDrop(_drop2, BubbledLeft);
        if (Aside != Ticks.None) _aside = Aside;
        _asideShown = Fade(_asideShown, Aside != Ticks.None ? 1 : 0, dt, 12);

        void StepDrop(Drop d, Ticks what)
        {
            double to = what != Ticks.None && BubblesOut ? 1 : 0;
            if (what != Ticks.None && what != d.Inside) { if (d.Out.X > 0.3) d.Since = _time; d.Inside = what; }
            if (_time - d.Since < 0.25) _fading = true;
            if (Calm) { d.Out = new(to); return; }
            // Out with a little bounce, like a drop that lets go. Back without one.
            d.Out.Step(to, dt, to > 0 ? 210 : 340, to > 0 ? 21 : 36, 0.002);
            _fading |= !d.Out.Still(to);
        }
    }

    void DrawBubbles(SKCanvas g) { DrawBubble(g, _drop2); DrawBubble(g, _drop1); }

    /// <summary>It comes out from behind the notch, so it's drawn before it.</summary>
    void DrawBubble(SKCanvas g, Drop d)
    {
        double way = d.Out.X;
        if (way < 0.002) return;
        double shown = Math.Clamp(way, 0, 1);
        float h = (float)Math.Min(_h.X, RestHeight), w = (float)BubbleW, x = d.Side * (float)((_w.X + Stretch) / 2 + (BubbleGap + 2 * BubbleFlare + BubbleW / 2) * way - BubbleW / 2 * (1 - way));
        g.Save();
        g.Translate(x, 0);
        using var shape = Body(w, h, Lerp(RestRound * 1.1, h / 2, _island));
        if (d.Inside == Ticks.Light) DrawGlow(g, shape, Ramp(shown, 0.2, 1));
        using (var back = Ink(Backing, Ramp(shown, 0, 0.2) * Solid)) g.DrawPath(shape, back);
        g.ClipPath(shape, SKClipOperation.Intersect, true);
        Sheen(g, shape, h, Lerp(0.35, 0.6, _island));
        double a = Ramp(shown, 0.45, 1) * (Calm ? 1 : Ramp(_time - d.Since, 0, 0.22));
        var utc = Clock.ToUniversalTime();
        const float cy = 16, r = 11;
        if (d.Inside == Ticks.Light) DrawLight(g, 0, a, 1);
        else if (d.Inside == Ticks.Tape)
        {
            Dial(TapeSeconds % 60 / 60, Red, false);
            TapeDot(g, 0, cy, 4.5f, a);
        }
        else if (d.Inside == Ticks.Timer)
        {
            var left = Timer.Left(utc);
            bool soon = left.TotalSeconds <= 10;
            var warm = Mix(Accent, Red, Seen("dial soon", soon, 8));
            Dial(left / Timer.Length, warm, Timer.Paused);
            // Minutes, and the last one in seconds.
            double seconds = Math.Ceiling(left.TotalSeconds);
            Number(seconds <= 60 ? $"{seconds:0}" : $"{Math.Ceiling(seconds / 60):0}", Mix(White, Red, Seen("dial soon", soon, 8)), Timer.Paused);
        }
        else
        {
            var time = Watch.Time(utc);
            Dial(time.TotalSeconds % 60 / 60, Accent, !Watch.Running);
            Number(time.TotalSeconds < 60 ? $"{(int)time.TotalSeconds}" : $"{(int)time.TotalMinutes}", White, !Watch.Running);
        }
        g.Restore();

        void Dial(double part, SKColor c, bool rests)
        {
            double calm = Seen("dial rests" + d.Side, rests);
            using (var rail = Line(White, a * 0.2, 2.2)) g.DrawCircle(0, cy, r, rail);
            using var arc = Line(c, a * Lerp(1, 0.5, calm), 2.2);
            if (part > 0.004) g.DrawArc(SKRect.Create(-r, cy - r, 2 * r, 2 * r), -90, 360 * (float)Math.Min(part, 0.9999), false, arc);
        }
        void Number(string text, SKColor c, bool rests)
        {
            float size = text.Length > 2 ? 8.5f : 10.5f;
            Turn(g, "drop" + d.Side, text, a, new SKRect(-r, cy - r, r, cy + r), (words, k) => Text.Draw(g, words, -Text.Width(words, size, Semi) / 2, cy + size * 0.36f, size, c, k * Lerp(1, 0.6, Seen("dial rests" + d.Side, rests)), Semi));
        }
    }

    // ---- timer, stopwatch and reminders ----

    /// <summary>Which of the three the timer page shows.</summary>
    public int TimerMode { get; set; }
    public Editor Remind { get; } = new(false, 90);
    /// <summary>Which of the usual times is chosen, for when none is written down.</summary>
    public int RemindIn { get; set; } = 2;
    static readonly string[] Modes = ["Timer", "Stopwatch", "Reminders"];
    readonly double[] _modes = [1, 0, 0];
    double _modeAt;
    const float TimerTop = 88;
    const int MostReminders = 3;
    IReadOnlyList<Reminder> Coming => Settings.Reminders;
    double TimerHeight => TimerMode == 2 ? Coming.Count == 0 ? 200 : 190 + 38 * Math.Min(Coming.Count, MostReminders) : 226;

    void StepModes(double dt)
    {
        bool unseen = _open < 0.02 || _page[(int)Page.Timer] < 0.02;
        for (int i = 0; i < _modes.Length; i++) _modes[i] = unseen ? i == TimerMode ? 1 : 0 : Fade(_modes[i], i == TimerMode ? 1 : 0, dt, 14);
        _modeAt = unseen ? TimerMode : Fade(_modeAt, TimerMode, dt, 16);
    }

    void TimerPage(SKCanvas g, double a)
    {
        // One capsule that glides to the chosen one.
        const float wide = (R - L) / 3, y = 50, tall = 28;
        using (var rail = Ink(White, a * 0.1)) g.DrawRoundRect(new SKRect(L, y, R, y + tall), tall / 2, tall / 2, rail);
        using (var back = Ink(White, a * 0.2)) g.DrawRoundRect(SKRect.Create(L + (float)_modeAt * wide + 2, y + 2, wide - 4, tall - 4), tall / 2 - 2, tall / 2 - 2, back);
        for (int i = 0; i < Modes.Length; i++)
        {
            var at = SKRect.Create(L + i * wide, y, wide, tall);
            PushSmall(g, at.MidX, at.MidY, Do.Mode, i);
            Text.Draw(g, Modes[i], at.MidX - Text.Width(Modes[i], 12.5f, Semi) / 2, at.MidY + 4.4f, 12.5f, White, a * Lerp(0.6 + 0.3 * Hover(Do.Mode, i), 1, _modes[i]), Semi);
            g.Restore();
            Spot(at, Do.Mode, i);
        }
        var area = new SKRect(-OpenW / 2, 80, OpenW / 2, 340);
        for (int i = 0; i < Modes.Length; i++)
        {
            int mode = i, from = _hot.Count;
            double seen = mode == TimerMode ? Ramp(_modes[i], 0.2, 1) : Ramp(_modes[i], 0.45, 1);
            Soft(g, seen, Math.Sign(mode - TimerMode) * 22, 0, area, () => { if (mode == 0) Timing(g, a * seen); else if (mode == 1) Stopping(g, a * seen); else Reminding(g, a * seen); });
            if (mode != TimerMode) _hot.RemoveRange(from, _hot.Count - from);
        }
    }

    static string Exact(TimeSpan t) => Minutes(Math.Floor(t.TotalSeconds)) + "." + t.Milliseconds / 100;

    void Stopping(SKCanvas g, double a)
    {
        var time = Watch.Time(Clock.ToUniversalTime());
        const float cx = -146, cy = 151, r = 50;
        using (var rail = Line(White, a * 0.16, 6)) g.DrawCircle(cx, cy, r, rail);
        using (var arc = Line(Accent, a * (Watch.Running ? 1 : 0.5), 6))
            if (time > TimeSpan.Zero) g.DrawArc(SKRect.Create(cx - r, cy - r, 2 * r, 2 * r), -90, (float)Math.Max(time.TotalSeconds % 60 / 60 * 360, 0.5), false, arc);
        var whole = Minutes(Math.Floor(time.TotalSeconds));
        // As wide as any time of this length, so that it doesn't shake.
        float size = whole.Length > 5 ? 17 : 22;
        Text.Draw(g, whole, cx - (float)Snug(whole, size) / 2, cy + size * 0.36f, size, White, a, Semi);

        Text.Draw(g, Watch.Rounds.Count == 0 ? "Time" : "Round " + (Watch.Rounds.Count + 1), -66, 104, 12.5f, White, a * 0.55, Semi);
        Text.Draw(g, Exact(time - (Watch.Rounds.Count == 0 ? TimeSpan.Zero : Watch.Rounds[^1])), -66, 131, 24, White, a, Semi);
        // The last three rounds, the newest on top.
        for (int i = 0; i < Math.Min(3, Watch.Rounds.Count); i++)
        {
            int n = Watch.Rounds.Count - 1 - i;
            var lasted = Exact(Watch.Rounds[n] - (n == 0 ? TimeSpan.Zero : Watch.Rounds[n - 1]));
            float y = (float)Ease("round at " + n, 103 + i * 18);
            double seen = a * Come("rounds", n + "");
            Text.Draw(g, "Round " + (n + 1), 78, y, 12.5f, White, seen * 0.55);
            Text.Draw(g, lasted, R - 2 - Text.Width(lasted, 12.5f, Semi), y, 12.5f, White, seen * 0.95, Semi);
        }
        Pill(g, SKRect.Create(-66, 168, 128, 34), Watch.Running ? "Pause" : Watch.Active ? "Carry on" : "Start", a, Do.StartWatch, strong: true);
        double going = Seen("watch goes", Watch.Active);
        int from = _hot.Count;
        Pill(g, SKRect.Create(70, 168, 128, 34), Watch.Running || !Watch.Active ? "Round" : "Reset", a * going, Do.Round);
        if (!Watch.Active) _hot.RemoveRange(from, _hot.Count - from);
    }

    static readonly SKRect RemindBox = new(L, TimerTop, R, TimerTop + 36);

    void Reminding(SKCanvas g, double a)
    {
        bool on = Remind.Focused;
        var now = Clock;
        Tile(g, RemindBox, 18, a, Lerp(0.09 + 0.04 * Hover(Do.Remind), 0.13, Seen("remind", on)));
        Icon(g, "bell", L + 20, RemindBox.MidY, 16, White, a * 0.7);
        Spot(RemindBox, Do.Remind);
        var (_, written) = Reminder.Read(Remind.Text, now);
        bool any = Remind.Text.Trim() != "";
        var when = new Reminder("", (written ?? Reminder.Chosen(RemindIn, now)).ToUniversalTime()).When(now);
        double adds = Seen("remind any", any);
        float button = (float)Ease("remind button", Math.Max(58, Text.Width(when, 13, Semi) + 26)) * (float)adds, right = R - 14 - button;
        g.Save();
        g.ClipRect(new SKRect(L + 36, RemindBox.Top, right, RemindBox.Bottom));
        if (Remind.Text == "") Text.Draw(g, "Call home at 5, or pizza in 20 min", L + 38, RemindBox.MidY + 5, 14, White, a * 0.42);
        float caret = Remind.Where(14, 100000).X, slide = Math.Max(0, caret - (right - L - 48));
        Text.Draw(g, Remind.Text, L + 38 - slide, RemindBox.MidY + 5, 14, White, a);
        if (on) Caret(g, L + 38 + caret - slide, RemindBox.MidY + 5, a);
        g.Restore();
        int before = _hot.Count;
        if (adds > 0.5) Pill(g, SKRect.Create(R - 5 - button, RemindBox.Top + 5, button, 26), when, a * Ramp(adds, 0.5, 1), Do.AddReminder, strong: true);
        if (!any) _hot.RemoveRange(before, _hot.Count - before);

        float x = L;
        const float space = 7, wide = (R - L - 4 * space) / 5;
        for (int i = 0; i < Reminder.Choices.Length; i++, x += wide + space)
            Pill(g, SKRect.Create(x, TimerTop + 46, wide, 28), Reminder.Choices[i], a * Lerp(1, 0.45, Seen("written", written != null)), Do.RemindIn, i, chosen: written == null && RemindIn == i);
        if (Coming.Count == 0) { Text.Draw(g, "Write what and when, then press Enter.", L + 2, 184, 12, White, a * 0.5); return; }
        for (int i = 0; i < Math.Min(Coming.Count, MostReminders); i++)
        {
            var r = Coming[i];
            // The ones below one that is ticked off move up.
            string me = r.Text + r.At.Ticks;
            var at = SKRect.Create(L, (float)Ease("todo at " + me, 172 + i * 38), R - L, 32);
            double seen = a * Come("todos", me);
            bool due = r.At <= Clock.ToUniversalTime();
            Tile(g, at, 11, seen, 0.1);
            // Ticking it off takes it out of the list.
            float cx = L + 18;
            double hover = Hover(Do.TickOff, i);
            PushSmall(g, cx, at.MidY, Do.TickOff, i);
            using (var ring = Line(due ? Red : White, seen * (due ? 1 : 0.5 + 0.5 * hover), 1.6)) g.DrawCircle(cx, at.MidY, 7.5f, ring);
            Icon(g, "tick", cx, at.MidY, 11, White, seen * hover);
            g.Restore();
            Spot(SKRect.Create(L, at.Top, 36, at.Height), Do.TickOff, i);
            var text = i == MostReminders - 1 && Coming.Count > MostReminders ? $"{r.When(now)}, {Coming.Count - MostReminders} more" : r.When(now);
            float w = Text.Width(text, 12, Semi);
            Text.Draw(g, text, R - 14 - w, at.MidY + 4.3f, 12, due ? Red : White, seen * (due ? 1 : 0.6), Semi);
            Text.Draw(g, r.Text, L + 36, at.MidY + 4.6f, 13, White, seen, Semi, R - 26 - w - (L + 36));
        }
    }

    // ---- the mirror ----

    /// <summary>What the webcam sees, already flipped. Whoever sets it also disposes it.</summary>
    public SKImage? Reflection { get; set; }
    /// <summary>Why there's no picture.</summary>
    public string MirrorTrouble { get; set; } = "";
    static readonly SKRect Glass = new(L, 50, R, 275);

    void Mirrored(SKCanvas g, double a)
    {
        // Its corners run along with those of the notch around it.
        const float round = 20;
        Tile(g, Glass, round, a, 0.08);
        double lit = Seen("mirror", Reflection != null, 7);
        if (Reflection is { } seen)
        {
            g.Save();
            g.ClipRoundRect(new SKRoundRect(Glass, round), SKClipOperation.Intersect, true);
            float s = Math.Max(Glass.Width / seen.Width, Glass.Height / seen.Height), w = Glass.Width / s, h = Glass.Height / s;
            using var paint = Ink(White, a * lit);
            g.DrawImage(seen, SKRect.Create((seen.Width - w) / 2, (seen.Height - h) / 2, w, h), Glass, new SKSamplingOptions(SKFilterMode.Linear), paint);
            g.Restore();
        }
        else
        {
            var words = MirrorTrouble != "" ? MirrorTrouble : "Turning the camera on";
            Icon(g, "camera", 0, Glass.MidY - 14, 30, White, a * 0.6);
            Turn(g, "mirror", words, a, new SKRect(L, Glass.MidY, R, Glass.MidY + 36), (text, k) => Text.Draw(g, text, -Text.Width(text, 13, Semi) / 2, Glass.MidY + 22, 13, White, k * 0.75, Semi));
            if (MirrorTrouble != "") Pill(g, SKRect.Create(-74, Glass.MidY + 42, 148, 30), "Camera settings", a, Do.Help, 3);
        }
        Text.Draw(g, "Only you see this. Nothing is saved.", L + 2, 298, 12, White, a * 0.5);
        Quietly(g, "Done", R - 2, 298, a, Do.Back);
    }

    // ---- the bars ----

    /// <summary>How loud the low to the high tones are right now, from 0 to 1. Null when nobody listens.</summary>
    public float[]? Beat { get; set; }
    /// <summary>Whether the bars that need it are on screen.</summary>
    public bool WantsBeat => Settings.RealBars && !Calm && !Open && !Hidden && !Slim && RestMusic && Aside == Ticks.None && _h.X > 1;
    double _heardAt = -100, _heard;

    void StepBeat(double dt)
    {
        if (Beat is { } b && b.Max() > 0.03) _heardAt = _time;
        // Some apps can't be heard this way. Their bars dance by themselves.
        _heard = Fade(_heard, Beat != null && _time - _heardAt < 4 ? 1 : 0, dt, 5);
    }

    double Beating(int bar, double made) => Beat is { Length: >= 5 } b && _heard > 0 ? made + ((bar == 3 ? Math.Max(b[3], b[4]) : b[bar]) - made) * _heard : made;
}
