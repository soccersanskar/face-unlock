using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What is going on right now: pop-ups of other apps, the microphone and camera, progress, and the next meeting.</summary>
public sealed partial class NotchView
{
    /// <summary>The apps that are using these, or null.</summary>
    public (string? Mic, string? Camera) InUse { get; set; }
    public bool MicMuted { get; set; }
    /// <summary>How many downloads are coming in.</summary>
    public int Downloading { get; set; }
    public IReadOnlyList<Meeting> Meetings { get; set; } = [];
    /// <summary>What to say about the calendar in the settings.</summary>
    public string AgendaState { get; set; } = "";
    /// <summary>Signing in with Google is possible. Without it there is only the calendar's address.</summary>
    public bool SignsIn { get; set; }
    public const string SignedOut = "Signed out";
    /// <summary>The browser is open at Google's page.</summary>
    public bool SigningIn { get; set; }

    /// <summary>While a focus timer runs, nothing pops up that can wait.</summary>
    public bool Quiet => Settings.Focus && Timer.Running;

    // ---- the pop-up with two lines ----

    Alert? _alert;
    /// <summary>The one on screen now.</summary>
    public Alert? Alert => _alert != null && InNote && !Open && !Hidden ? _alert : null;
    /// <summary>It stays for as long as the pointer rests on it.</summary>
    public void KeepAlert() { if (Alert != null) _noteFor = Math.Max(_noteFor, _time - _noteAt + 1.2); }
    public void DropAlert() => _noteFor = 0;
    /// <summary>Lets the button that was clicked give way before the pop-up leaves.</summary>
    public void HitAlert(bool on = true) => _alertHit = !on || OnClearAll ? 0 : OnSecond ? 2 : 1;
    int _alertHit;
    /// <summary>Whether the pointer is on the pop-up's quieter button, which only sends it away.</summary>
    public bool OnSecond => Toast is { Second: not "" } a && !OnClearAll && Pointer is { } p && ToastsWide is var wide && p.X < wide / 2 - 16 - ButtonWide(a) && p.X > wide / 2 - 20 - ButtonWide(a) - SecondWide(a);

    // ---- the light of Claude ----

    const float LightRoom = 29;
    /// <summary>How long the outcome stays on, unless the notch is opened before that.</summary>
    const double LightMinutes = 5;
    bool _wasLit;
    double _light, _lightUntil = -100;
    SKColor _lightColour = White;
    ClaudeSession? _lit;
    DateTime _lookedAt;

    /// <summary>What the small section at the left of the closed notch tells: who needs an answer, who works, or else how the last one went.</summary>
    ClaudeSession? Light => Sessions.FirstOrDefault(s => s.Doing == Doing.Asking) ?? Sessions.FirstOrDefault(s => s.Doing == Doing.Working)
        ?? Sessions.FirstOrDefault(s => s.Doing is Doing.Done or Doing.Failed && s.At > _lookedAt && Clock.ToUniversalTime() - s.At < TimeSpan.FromMinutes(LightMinutes));

    double _turned;

    void StepLight(double dt)
    {
        if (!Calm && _lit is { Doing: Doing.Working }) _turned = (_turned + dt * 40) % 360;
        // What was there when the notch was open has been seen.
        if (Open && _open > 0.9) _lookedAt = Clock.ToUniversalTime();
        var now = Light;
        if (now != null)
        {
            _lit = now;
            var c = Tone(now.Doing);
            float k = !_wasLit || Calm ? 1 : (float)(1 - Math.Exp(-dt * 9));
            byte Mix(byte a, byte b) => Math.Abs(a - b) < 3 ? b : (byte)Math.Round(a + (b - a) * k);
            var mixed = new SKColor(Mix(_lightColour.Red, c.Red), Mix(_lightColour.Green, c.Green), Mix(_lightColour.Blue, c.Blue));
            _fading |= mixed != _lightColour;
            _lightColour = mixed;
            _lightUntil = now.Doing is Doing.Done or Doing.Failed ? _time + Math.Max(0, LightMinutes * 60 - (Clock.ToUniversalTime() - now.At).TotalSeconds) + 0.05 : -100;
        }
        _wasLit = now != null;
        _light = Fade(_light, MainLight ? 1 : 0, dt, 11);
    }

    /// <summary>A small tile in the colour of how it goes. Its mark turns slowly while there's work.</summary>
    void DrawLight(SKCanvas g, float cx, double alpha, double grown)
    {
        if (_lit is not { } s || alpha < 0.01) return;
        double seen = alpha * grown, t = Calm ? 0 : _time;
        bool busy = s.Doing is Doing.Working or Doing.Asking;
        float size = Lerp(12, 20, grown);
        var at = SKRect.Create(cx - size / 2, 16 - size / 2, size, size);
        // The light it gives off, which breathes while there's something going on.
        double breath = busy && !Calm ? 0.55 + 0.45 * Math.Sin(t * (s.Doing == Doing.Asking ? 6 : 2.6)) : 0.7;
        using (var glow = Ink(_lightColour, seen * (Few ? 0.3 : 0.55) * breath)) using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4)) { glow.MaskFilter = blur; g.DrawRoundRect(at, 6.5f, 6.5f, glow); }
        using (var back = Ink(_lightColour, seen)) g.DrawRoundRect(at, 6.5f, 6.5f, back);
        g.Save();
        Turn(g, "light", s.Agent == "Claude" ? "spark" : "prompt", seen, at, (icon, k) =>
        {
            // It stops where it is once the work is done.
            if (icon == "spark") g.RotateDegrees((float)_turned, at.MidX, at.MidY);
            Icon(g, icon, at.MidX, at.MidY, size * 0.72f, Mix(White, SKColors.Black, Seen("light mark", Look.On(_lightColour) == SKColors.Black, 9)), k);
        });
        g.Restore();
    }

    // ---- microphone and camera ----

    bool Sensed => Settings.Sensors && InUse != default;
    double SenseWidth => Sensed ? DotRoom : 0;
    double _sense;

    /// <summary>One click mutes the microphone while something listens. It sits beside the tabs.</summary>
    void MicButton(SKCanvas g, double a)
    {
        a *= Seen("mic there", MicThere);
        if (a < 0.01) return;
        var me = new Hot(Do.MuteMic);
        const float y = TabY;
        float x = (float)(Ease("mic at", MicX, 14) + PushedTo(MicX)), own = (float)Spread(me);
        double hover = Hover(Do.MuteMic);
        Push(g, SKRect.Create(x - 13, y - 13, 26, 26), Do.MuteMic);
        using (var back = Ink(Mix(Orange, White, _micOff), a * Lerp(1 - 0.15 * hover, 0.14 + 0.1 * hover, _micOff))) g.DrawRoundRect(SKRect.Create(x - 12, y - 12, 24 + own, 24), 12, 12, back);
        DrawName(g, me, x - 1, a);
        // With only the camera in use it shows that, and a click has nothing to mute.
        Morph(g, "mic", MicMuted ? "micoff" : InUse.Mic == null && InUse.Camera != null ? "camera" : "mic", x, y, 15, White, a);
        g.Restore();
        if (MicThere) Spot(SKRect.Create(x - 13, y - 20, 26 + own, 40), Do.MuteMic);
    }

    (string? Mic, string? Camera) _usedWas;

    /// <summary>While the button of the microphone is pointed at: who uses the microphone and the camera, under the row.</summary>
    void UsedBy(SKCanvas g, double a)
    {
        if (InUse != default) _usedWas = InUse;
        double shown = MicThere && InUse != default ? Math.Clamp(Hover(Do.MuteMic), 0, 1) : 0;
        a *= shown;
        if (a < 0.01) return;
        var lines = new[] { ("mic", _usedWas.Mic), ("camera", _usedWas.Camera) }.Where(l => l.Item2 != null).ToList();
        if (lines.Count == 0) return;
        const float line = 22, size = 12.5f, most = 300;
        float wide = 44 + Math.Min(most, lines.Max(l => Text.Width(l.Item2!, size, Semi)));
        float middle = (float)MicAt, left = Math.Clamp(middle - wide / 2, L, R - wide), top = 40 - 4 * (float)(1 - shown);
        var box = SKRect.Create(left, top, wide, 12 + lines.Count * line);
        using (var back = Ink(new(44, 44, 50), a)) g.DrawRoundRect(box, 12, 12, back);
        for (int i = 0; i < lines.Count; i++)
        {
            float y = box.Top + 6 + i * line;
            Icon(g, lines[i].Item1, box.Left + 18, y + line / 2, 14, Orange, a);
            Text.Draw(g, lines[i].Item2!, box.Left + 32, Base(y, line, size), size, White, a, Semi, most);
        }
    }

    // ---- progress ----

    double _progress, _progressPart, _travel;
    bool Loading => Settings.Progress && Downloading > 0 && !Timer.Active;
    double? Part => !Settings.Progress || !Timer.Active || Bubbled == Ticks.Timer || BubbledLeft == Ticks.Timer ? null : 1 - Timer.Left(Clock.ToUniversalTime()) / Timer.Length;

    void StepLive(double dt)
    {
        _sense = Fade(_sense, SenseWidth, dt, 13);
        _progress = Fade(_progress, Part != null || Loading ? 1 : 0, dt, 9);
        if (Part is { } p) _progressPart = _progress < 0.05 ? p : Fade(_progressPart, p, dt, 8);
        if (Loading) _travel = Calm ? 0.4 : (_travel + dt * 0.45) % 1;
    }

    /// <summary>A line along the edge of the closed notch: a timer fills it, a download runs around it, because nobody knows how much is still to come.</summary>
    void DrawProgress(SKCanvas g, SKPath shape, double alpha)
    {
        if (alpha * _progress < 0.01) return;
        using var measure = new SKPathMeasure(shape, false);
        // The notch's own outline ends with the line along the top of the screen, which nobody sees.
        float all = measure.Length - (_island >= 0.35 ? 0 : (float)(_w.X + Stretch + 2 * Flare * (1 - _island / 0.35)));
        if (all < 10) return;
        using var ink = Line(Timer.Paused ? White : Accent, alpha * _progress * (Timer.Paused ? 0.45 : 0.95), 4.4); // half of it is cut off
        using var part = new SKPath();
        if (Timer.Active) measure.GetSegment(0, all * (float)Math.Clamp(_progressPart, 0.004, 1), part, true);
        else
        {
            double at = _travel * 1.3 - 0.3;
            measure.GetSegment(all * (float)Math.Max(at, 0), all * (float)Math.Min(at + 0.3, 1), part, true);
        }
        g.DrawPath(part, ink);
    }

    // ---- the next meeting ----

    /// <summary>What's going on for less than ten minutes, or else what comes next.</summary>
    public Meeting? Next { get { var now = Clock.ToUniversalTime(); return Meetings.FirstOrDefault(m => m.End > now && m.Start > now.AddMinutes(-10)); } }
    Meeting? Soon => Next is { } m && m.Start - Clock.ToUniversalTime() < TimeSpan.FromHours(12) ? m : null;
    const double CardRoom = 54;

    void MeetingCard(SKCanvas g, Meeting m, float y, double a)
    {
        a *= Come("meeting " + Page, m.Title);
        var at = SKRect.Create(L, y, R - L, 44);
        Tile(g, at, 20, a, 0.09);
        Icon(g, "calendar", L + 18, at.MidY, 17, Accent, a);
        float right = R - 14;
        if (m.Link != "") { Pill(g, SKRect.Create(R - 66, y + 8, 58, 28), "Join", a, Do.Join, strong: m.Start - Clock.ToUniversalTime() < TimeSpan.FromMinutes(15)); right = R - 76; }
        var when = Agenda.When(m, Clock);
        float w = Text.Width(when, 12.5f, SKFontStyleWeight.Normal);
        Text.Draw(g, when, right - w, at.MidY + 4.4f, 12.5f, White, a * 0.6);
        Text.Draw(g, m.Title, L + 34, at.MidY + 4.6f, 13, White, a, Semi, right - w - 12 - (L + 34));
    }
}
