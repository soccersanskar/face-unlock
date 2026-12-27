using SkiaSharp;

namespace FaceUnlock.Notch;

// The ruler below the timer: drag it sideways to set from 1 to 180 minutes.
public sealed partial class NotchView
{
    const float RulerStep = 8, RulerTop = PageTop + 156, RulerRoom = 50;
    const int RulerMost = 180;
    /// <summary>The minute in the middle, between whole ones while it moves.</summary>
    Spring _ruler = new(5);
    bool _rulerHeld;
    double _rulerX, _rulerFrom, _rulerFar, _rulerSpeed, _rulerLast, _rulerMoved;

    public bool RulerHeld => _rulerHeld;
    /// <summary>The minute that is in the middle of the ruler now.</summary>
    public double RulerAt => _ruler.X;

    void SetMinutes(double minutes) => Timer.Length = TimeSpan.FromMinutes(Math.Clamp(Math.Round(minutes), 1, RulerMost));

    public void RulerHold(double x)
    {
        if (Timer.Active) return;
        (_rulerHeld, _rulerX, _rulerFrom, _rulerFar, _rulerSpeed, _rulerLast, _rulerMoved) = (true, x, _ruler.X, 0, 0, _ruler.X, _time);
        _fading = true;
    }

    public void RulerDrag(double x)
    {
        if (!_rulerHeld) return;
        _rulerFar = Math.Max(_rulerFar, Math.Abs(x - _rulerX));
        double to = _rulerFrom - (x - _rulerX) / RulerStep;
        // Past the ends it only gives a little.
        double over = to < 1 ? to - 1 : to > RulerMost ? to - RulerMost : 0;
        if (over != 0) to = to - over + 4 * Math.Tanh(over / 12);
        double since = _time - _rulerMoved;
        if (since > 0.001)
        {
            _rulerSpeed = since > 0.1 ? 0 : _rulerSpeed * 0.4 + (to - _rulerLast) / since * 0.6;
            (_rulerLast, _rulerMoved) = (to, _time);
        }
        _ruler = new(to) { V = _rulerSpeed };
        SetMinutes(to);
        _fading = true;
    }

    /// <summary>Let go: it glides on a little and comes to rest on a whole minute. A click brings that minute to the middle.</summary>
    public void RulerDrop()
    {
        if (!_rulerHeld) return;
        _rulerHeld = false;
        double speed = _time - _rulerMoved > 0.1 ? 0 : Math.Clamp(_rulerSpeed, -240, 240);
        if (_rulerFar < 4) SetMinutes(_ruler.X + _rulerX / RulerStep);
        else SetMinutes(_ruler.X + speed * 0.16);
        _ruler = new(_ruler.X) { V = _rulerFar < 4 ? 0 : speed };
        _fading = true;
    }

    void StepRuler(double dt)
    {
        if (_rulerHeld && (!Open || Page != Page.Timer)) _rulerHeld = false;
        if (_rulerHeld) return;
        double to = Math.Clamp(Timer.Length.TotalMinutes, 1, RulerMost);
        if (Calm || _open < 0.02 || Page != Page.Timer) { _ruler = new(to); return; }
        _ruler.Step(to, dt, 220, 28, 0.004);
        _fading |= !_ruler.Still(to);
    }

    void Ruler(SKCanvas g, double a)
    {
        double seen = a * (1 - Ramp(_timerShown, 0, 0.6));
        if (seen < 0.01) return;
        var box = SKRect.Create(L, RulerTop, R - L, RulerRoom - 6);
        Push(g, box, Do.Ruler);
        Tile(g, box, 14, seen, 0.07 + 0.04 * Math.Max(Hover(Do.Ruler), _rulerHeld ? 1 : 0));
        float half = (R - L) / 2 - 6;
        double at = _ruler.X;
        using var tick = Line(White, 1, 1.4);
        tick.StrokeCap = SKStrokeCap.Round;
        int first = Math.Max(1, (int)Math.Floor(at - half / RulerStep)), last = Math.Min(RulerMost, (int)Math.Ceiling(at + half / RulerStep));
        for (int m = first; m <= last; m++)
        {
            float x = (float)(m - at) * RulerStep;
            // They fade out toward the ends, as on a wheel that turns away.
            double near = 1 - Ramp(Math.Abs(x), half * 0.45, half);
            if (near <= 0) continue;
            bool five = m % 5 == 0;
            tick.Color = White.WithAlpha((byte)(255 * seen * near * (five ? 0.75 : 0.35)));
            g.DrawLine(x, RulerTop + (five ? 7 : 11), x, RulerTop + 21, tick);
            if (!five && m != 1) continue;
            var text = m.ToString();
            Text.Draw(g, text, x - Text.Width(text, 11, Semi) / 2, RulerTop + 37, 11, White, seen * near * 0.6, Semi);
        }
        using (var mark = Line(Accent, seen, 2.4))
        {
            mark.StrokeCap = SKStrokeCap.Round;
            g.DrawLine(0, RulerTop + 4, 0, RulerTop + 24, mark);
        }
        g.Restore();
        if (!Timer.Active) Spot(box, Do.Ruler);
    }
}
