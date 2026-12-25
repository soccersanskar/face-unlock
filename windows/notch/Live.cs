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
    public bool Quiet => Settings.Focus && Timer.Running && !OnBreak;

    // ---- the pop-up with two lines ----

    Alert? _alert;
    /// <summary>The one on screen now.</summary>
    public Alert? Alert => _alert != null && InNote && !Open && !Hidden ? _alert : null;
    public void ShowAlert(Alert a, double seconds = 5) { if (Kept) return; Note(a.Title, false, seconds); _alert = a; _alertHit = 0; }
    /// <summary>It stays for as long as the pointer rests on it.</summary>
    public void KeepAlert() { if (Alert != null) _noteFor = Math.Max(_noteFor, _time - _noteAt + 1.2); }
    public void DropAlert() => _noteFor = 0;
    /// <summary>Lets the button that was clicked give way before the pop-up leaves.</summary>
    public void HitAlert() => _alertHit = OnSecond ? 2 : 1;
    int _alertHit;
    const float AlertW = 348, AlertH = 60, ButtonRoom = 66;
    static float AlertWide(Alert a) => a.Second != "" ? 392 + ButtonWide(a) - 58 : AlertW;
    static float ButtonsRoom(Alert a) => a.Button == "" ? 0 : ButtonRoom + ButtonWide(a) - 58 + (a.Second == "" ? 0 : 60 + SecondWide(a) - 58);
    static float ButtonWide(Alert a) => a.Button == "" ? 58 : Math.Max(58, MathF.Ceiling(Text.Width(a.Button, 13, Semi)) + 24);
    static float SecondWide(Alert a) => a.Second == "" ? 58 : Math.Max(58, MathF.Ceiling(Text.Width(a.Second, 13, Semi)) + 20);
    /// <summary>Whether the pointer is on the pop-up's quieter button, which only sends it away.</summary>
    public bool OnSecond => Alert is { Second: not "" } a && Pointer is { } p && p.X < AlertWide(a) / 2 - 16 - ButtonWide(a) && p.X > AlertWide(a) / 2 - 20 - ButtonWide(a) - SecondWide(a);

    void DrawAlert(SKCanvas g, Alert a, float w)
    {
        double seen = _note;
        var body = a.Private && !Settings.AlertText ? "New notification" : a.Body;
        var title = a.Private && !Settings.AlertText && a.From != "" ? a.From : a.Title;
        float left = -w / 2 + 14, x = left + 46, room = w - 46 - 30 - ButtonsRoom(a);
        var tile = SKRect.Create(left, 13, 34, 34);
        g.Save();
        using (var round = new SKRoundRect(tile, 9))
        {
            if (a.Picture is { } pic)
            {
                g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                using var paint = Ink(White, seen);
                g.DrawImage(pic, tile, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            }
            else
            {
                using (var back = Ink(a.Tone ?? White, seen * (a.Tone == null ? 0.13 : 1))) g.DrawRoundRect(round, back);
                Icon(g, a.Icon, tile.MidX, tile.MidY, 20, a.Tone is { } tone ? Look.On(tone) : White, seen);
            }
        }
        g.Restore();
        if (a.From != "" && a.From != title && body != "")
        {
            float fw = Math.Min(Text.Width(a.From, 11, SKFontStyleWeight.Normal), 90);
            Text.Draw(g, a.From, w / 2 - 16 - fw - ButtonsRoom(a), 26, 11, White, seen * 0.45, room: 91);
            Text.Draw(g, title, x, 26.5f, 13.5f, White, seen, Semi, room - fw - 8);
        }
        else Text.Draw(g, title, x, body == "" ? 34.6f : 26.5f, 13.5f, White, seen, Semi, room);
        if (body != "") Text.Draw(g, body.Replace('\n', ' '), x, 44, 12.5f, White, seen * 0.65, room: room);
        if (a.Button == "") return;
        var at = SKRect.Create(w / 2 - 14 - ButtonWide(a), 16, ButtonWide(a), 28);
        double over = Seen("alert over", Alert != null && Pointer != null && !OnSecond, 18), other = Seen("alert other", OnSecond, 18), hit = Seen("alert hit", _alertHit == 1, 30), hit2 = Seen("alert hit 2", _alertHit == 2, 30);
        void Squeeze(double hover, double held) { g.Save(); float s = Calm ? 1 : Lerp(1, 1.03, hover) * Lerp(1, 0.9, held); g.Scale(s, s, at.MidX, at.MidY); }
        Squeeze(over, hit);
        using (var back = Ink(White, seen * (1 - 0.14 * over))) g.DrawRoundRect(at, 14, 14, back);
        Text.Draw(g, a.Button, at.MidX - Text.Width(a.Button, 13, Semi) / 2, at.MidY + 4.6f, 13, SKColors.Black, seen, Semi);
        g.Restore();
        if (a.Second == "") return;
        at = SKRect.Create(at.Left - 4 - SecondWide(a), 16, SecondWide(a), 28);
        Squeeze(other, hit2);
        using (var back = Ink(White, seen * (0.14 + 0.1 * other))) g.DrawRoundRect(at, 14, 14, back);
        Text.Draw(g, a.Second, at.MidX - Text.Width(a.Second, 13, Semi) / 2, at.MidY + 4.6f, 13, White, seen, Semi);
        g.Restore();
    }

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

    /// <summary>Draws the dot at the left of the closed notch, and returns how much room it takes.</summary>
    float DrawSenses(SKCanvas g, float left, double alpha)
    {
        DrawSenseDot(g, left + (MainLight ? 11.5f : 17), alpha * Math.Clamp(_sense / DotRoom, 0, 1));
        return (float)_sense;
    }

    /// <summary>One click mutes the microphone while something listens. It sits beside the tabs.</summary>
    void MicButton(SKCanvas g, double a)
    {
        a *= Seen("mic there", MicThere);
        if (a < 0.01) return;
        var me = new Hot(Do.MuteMic);
        const float y = 21;
        float x = (float)(Ease("mic at", MicX, 14) + PushedTo(MicX)), own = (float)Spread(me);
        double hover = Hover(Do.MuteMic);
        Push(g, SKRect.Create(x - 13, y - 13, 26, 26), Do.MuteMic);
        using (var back = Ink(Mix(Orange, White, _micOff), a * Lerp(1 - 0.15 * hover, 0.14 + 0.1 * hover, _micOff))) g.DrawRoundRect(SKRect.Create(x - 12, y - 12, 24 + own, 24), 12, 12, back);
        DrawName(g, me, x - 1, a);
        Turn(g, "mic", MicMuted ? "micoff" : "mic", a, SKRect.Create(x - 15, y - 15, 30, 30), (icon, s) => Icon(g, icon, x, y, 15, White, s));
        g.Restore();
        if (MicThere) Spot(SKRect.Create(x - 13, y - 17, 26 + own, 34), Do.MuteMic);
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
    const double CardRoom = 44;

    void MeetingCard(SKCanvas g, Meeting m, float y, double a)
    {
        a *= Come("meeting " + Page, m.Title);
        var at = SKRect.Create(L, y, R - L, 36);
        Tile(g, at, 12, a, 0.1);
        Icon(g, "calendar", L + 18, at.MidY, 17, Accent, a);
        float right = R - 14;
        if (m.Link != "") { Pill(g, SKRect.Create(R - 63, y + 5, 58, 26), "Join", a, Do.Join, strong: m.Start - Clock.ToUniversalTime() < TimeSpan.FromMinutes(15)); right = R - 73; }
        var when = Agenda.When(m, Clock);
        float w = Text.Width(when, 12.5f, SKFontStyleWeight.Normal);
        Text.Draw(g, when, right - w, at.MidY + 4.4f, 12.5f, White, a * 0.6);
        Text.Draw(g, m.Title, L + 34, at.MidY + 4.6f, 13, White, a, Semi, right - w - 12 - (L + 34));
    }
}
