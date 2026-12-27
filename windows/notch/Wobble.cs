namespace FaceUnlock.Notch;

/// <summary>
/// How a widget of liquid glass changes its shape while it's dragged: longer along its way and thinner across, and with one
/// small wobble when it stops. It's a spring, so it goes on from wherever it is.
/// </summary>
public struct Wobble
{
    /// <summary>How much longer and thinner it gets at most, and how fast it has to be for that, in points per second.</summary>
    public const double Longer = 0.16, Thinner = 0.09, Fast = 0.16 * 2600;
    const double Speed = 22.6, Damping = 0.35;
    Spring _pull;
    double _along = 0.5, _vx, _vy;
    bool _landed;
    public Wobble() { }

    /// <summary>How wide and how high it is now, compared to how it is at rest.</summary>
    public readonly (double Wide, double High) Now => (One(_along), One(1 - _along));
    readonly double One(double part) => 1 + Math.Min(_pull.X, Longer) * (part - (1 - part) * Thinner / Longer);
    public readonly bool Still => _pull.Still(0);
    /// <summary>How much the light on it turns, as it's moved to the side.</summary>
    public readonly float Turned => (float)Math.Clamp(_vx / 900, -0.9, 0.9);

    /// <param name="x">How far it went since the last time, in points.</param>
    public void Step(double x, double y, double dt)
    {
        // The pointer comes in jumps, so its speed is evened out a little.
        double soft = Math.Exp(-dt * 26);
        (_vx, _vy) = (x / dt + (_vx - x / dt) * soft, y / dt + (_vy - y / dt) * soft);
        double speed = Math.Sqrt(_vx * _vx + _vy * _vy);
        if (speed < 2) _vx = _vy = speed = 0;
        if (x != 0 || y != 0 || speed == 0) _landed = false;
        // Its direction only counts while it goes somewhere.
        if (speed > 60) _along += (_vx * _vx / (speed * speed) - _along) * (1 - Math.Exp(-dt * 18));
        _pull.Step(_landed ? 0 : Longer * Math.Min(1, speed / Fast), dt, Speed * Speed, 2 * Damping * Speed, 0.0006);
    }

    /// <summary>Let go of: it lands softly and wobbles once.</summary>
    public void Land() { _landed = true; _pull.V -= 1.7 * (1 - Math.Clamp(_pull.X / Longer, 0, 1)); }
}
