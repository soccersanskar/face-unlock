using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// How the notch gets to another place along the top of the screen. It stretches like a drop: the edge in front goes
/// first and the one behind follows, with what is in it in the middle between them.
/// </summary>
public sealed partial class NotchView
{
    Spring _front, _behind;
    bool _placed;
    double _island;

    /// <summary>How many points there are from the place at the left to the one at the right.</summary>
    public double Travel { get; set; }
    /// <summary>Where it's heading: 0 is the left, 1 the right.</summary>
    double Goes => _leaves ?? Settings.Place switch { 1 => 0, 2 => 1, _ => 0.5 };
    /// <summary>Where its middle is now, from 0 at the left to 1 at the right.</summary>
    public double At => _placed ? (_front.X + _behind.X) / 2 : Goes;
    /// <summary>How much wider it is on its way.</summary>
    public double Stretch => Math.Abs(_front.X - _behind.X) * Travel;
    public bool Flowing => _placed && (!_front.Still(Goes) || !_behind.Still(Goes));
    /// <summary>It goes up out of sight, to come down on another screen, or because it's being closed.</summary>
    public bool Rising { get; set; }

    double? _leaves;
    double _late;

    /// <summary>How far its middle is past the last place at a side when nothing of it is on the screen any more.</summary>
    double Beyond => (OpenWidth / 2 + 38 + _w.X / 2 + Flare + Math.Max(Margin, BubbleRoom) + 4) / Math.Max(1, Travel);

    /// <summary>It leaves over the edge at that side, -1 or 1, for the screen next to this one. 0 is up.</summary>
    public void Leave(int side)
    {
        if (side == 0) { Rising = true; return; }
        // It aims past the edge, so that it doesn't slow down in sight.
        double way = 1.3 * Beyond;
        _leaves = side < 0 ? -way : 1 + way;
    }

    /// <summary>Gone over the edge.</summary>
    public bool Left => _leaves is { } to && (to < 0 ? Math.Max(_front.X, _behind.X) < -Beyond : Math.Min(_front.X, _behind.X) > 1 + Beyond) || Rising && !Visible;

    /// <summary>It comes in over the edge at that side, a moment after it left the other screen. 0 is from above.</summary>
    public void Enter(int side)
    {
        _leaves = null;
        _late = 0.1;
        if (side == 0) (_w, _h, _front, _behind) = (new(120), new(0), new(Goes), new(Goes));
        else _front = _behind = new(side < 0 ? -Beyond : 1 + Beyond);
    }

    void StepFlow(double dt)
    {
        if (_late > 0 && !Calm) { _late -= dt; _fading = true; return; }
        double to = Goes, shape = Settings.Shape == 1 ? 1 : 0;
        if (!_placed || Calm || !Visible) { _front = _behind = new(to); _island = shape; return; }
        // Both run without a bounce, so they carry their speed over when it's changed again halfway.
        double seconds = Settings.Motion switch { 0 => 0.75, 2 => 0.5, _ => 0.6 }, fast = 16 / seconds, slow = 9.5 / seconds;
        if (!_front.Still(to)) _front.Step(to, dt, fast * fast, 2 * fast, 0.0004);
        if (!_behind.Still(to)) _behind.Step(to, dt, slow * slow, 2 * slow, 0.0004);
        _fading |= Flowing;
        _island = Fade(_island, shape, dt, 9);
    }

    /// <summary>The notch's outline. On its way to an island the corners at the top first become straight, and then round.</summary>
    SKPath Body(float w, float h, float r)
    {
        if (_island <= 0) return Shape(w, h, r, (float)Flare);
        if (_island >= 1) return Island(w, h, r);
        const double turn = 0.35;
        if (_island < turn) return Shape(w, h, r, (float)(Flare * (1 - _island / turn)));
        float x = w / 2, soft = Lerp(0.62, r > h / 2 - 0.5f ? 0.5523 : 0.62, _island);
        r = Math.Min(r, Math.Min(h / 2, x));
        float t = r * (float)((_island - turn) / (1 - turn)), c = r * (1 - soft), d = t * (1 - soft);
        var p = new SKPath();
        p.MoveTo(-x + t, 0);
        p.LineTo(x - t, 0); p.CubicTo(x - d, 0, x, d, x, t);
        p.LineTo(x, h - r); p.CubicTo(x, h - c, x - c, h, x - r, h);
        p.LineTo(-x + r, h); p.CubicTo(-x + c, h, -x, h - c, -x, h - r);
        p.LineTo(-x, t); p.CubicTo(-x, d, -x + d, 0, -x + t, 0);
        p.Close();
        return p;
    }
}
