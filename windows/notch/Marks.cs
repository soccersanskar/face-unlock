using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The tick that says a change took effect, and the cross for when it didn't.</summary>
public sealed partial class NotchView
{
    const double MarkSeconds = 1.7;
    enum Sign { None, Tick, Cross }
    Sign _noteSign;
    double _markAt = -100;
    int _markRow = -1;

    /// <summary>A short word in the closed notch, behind a tick that draws itself. A cross if it went wrong.</summary>
    public void Say(string words, bool bad = false, double seconds = 0)
    {
        if (Kept && !bad) return;
        Note(words, bad, seconds > 0 ? seconds : bad ? 5 : MarkSeconds + 0.3);
        _noteSign = bad ? Sign.Cross : Sign.Tick;
    }

    /// <summary>A tick in the open notch: beside the setting that changed, or else at the top right.</summary>
    public void Mark(int row = -1) => (_markAt, _markRow) = (_time, row);

    bool Marking => _time - _markAt < MarkSeconds + 0.1 || InNote && _noteSign != Sign.None && _time - _noteAt < 0.7;
    double MarkShown(int row) => _markRow != row ? 0 : Ramp(_time - _markAt, 0, 0.12) * (1 - Ramp(_time - _markAt, MarkSeconds - 0.3, MarkSeconds));

    /// <summary>As much as fits beside the sign in the widest a message gets. Anything longer ends in dots.</summary>
    const float NoteRoom = 372;
    double SignWide => 13 + 18 + 9 + Math.Min(Text.Width(_noteText, 13, Semi), NoteRoom + 1) + 18;

    /// <summary>A timer that is done, or anything else that is good news and must not be missed.</summary>
    public void NoteDone(string words, double seconds) { Note(words, true, seconds); _noteSign = Sign.Tick; }

    /// <summary>A ring that closes in 0.22 seconds, a tick or a cross that is drawn in 0.16, and one small push at the end.</summary>
    void Disc(SKCanvas g, float cx, float cy, float r, double t, double alpha, bool cross = false, SKColor? color = null)
    {
        if (alpha < 0.01) return;
        if (Calm) t = 9;
        double closed = Smooth(Ramp(t, 0, 0.22)), drawn = 1 - Math.Pow(1 - Ramp(t, 0.22, 0.38), 2);
        r *= 1 + 0.04f * (float)Math.Sin(Math.PI * Ramp(t, 0.34, 0.52));
        var fill = color ?? (cross ? Red : White);
        // It fills while the ring closes, so the ring never stands around an empty hole.
        if (closed < 1)
        {
            float thick = r * 0.2f;
            using var ring = Line(color != null ? White : fill, alpha, thick);
            g.DrawArc(SKRect.Create(cx - r + thick / 2, cy - r + thick / 2, 2 * r - thick, 2 * r - thick), -90, 360 * (float)Math.Max(0.02, closed), false, ring);
        }
        using (var back = Ink(fill, alpha * Ramp(closed, 0.55, 1))) g.DrawCircle(cx, cy, r, back);
        // A black one would vanish in the black notch.
        if (color != null && closed >= 1) using (var ring = Line(White, alpha * 0.35, 1)) g.DrawCircle(cx, cy, r, ring);
        if (drawn <= 0) return;
        using var ink = Line(color is { } on ? Look.On(on) : cross ? White : SKColors.Black, alpha, r * 0.23);
        if (cross)
        {
            float a = r * 0.34f;
            void Stroke(float x, float y, double part) { if (part > 0) g.DrawLine(cx - x, cy - y, cx - x + 2 * x * (float)part, cy - y + 2 * y * (float)part, ink); }
            Stroke(a, a, Ramp(drawn, 0, 0.5));
            Stroke(-a, a, Ramp(drawn, 0.5, 1));
            return;
        }
        using var path = new SKPath();
        path.MoveTo(cx - r * 0.42f, cy + r * 0.04f);
        path.LineTo(cx - r * 0.12f, cy + r * 0.34f);
        path.LineTo(cx + r * 0.44f, cy - r * 0.32f);
        using var measure = new SKPathMeasure(path);
        using var part = new SKPath();
        measure.GetSegment(0, measure.Length * (float)drawn, part, true);
        g.DrawPath(part, ink);
    }

    /// <summary>The gear makes way for the tick for a moment, on any page.</summary>
    void DrawMark(SKCanvas g, float x, double a) => Disc(g, x, 21, 9.5f, _time - _markAt, a * MarkShown(-1));

    /// <summary>How far the closed notch's side with less in it moves inwards, so the time has the same gap on both sides.</summary>
    double Nudged(double left, double right, double middle) =>
        middle > 0 && left > 14 && right > 14 && !MainLight && !RestMusic && Aside == Ticks.None && BesideWide == 0 ? Math.Clamp(right - left, -26, 26) : 0;
    double _nudge;
}
