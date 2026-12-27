namespace FaceUnlock;

public enum SignState { Asleep, Awake, Looking, Checking, Yes, No }

/// <summary>Draws the few shapes of the sign, always on black. Bright goes from 0, black, to 1; red from 0, white, to 1.</summary>
public interface IInk
{
    /// <summary>A line with round ends and corners.</summary>
    void Line((double X, double Y)[] points, double width, double bright, double red);
    /// <summary>A filled shape with round corners and a round hole in its middle.</summary>
    /// <param name="shade">1 gets a little darker towards the bottom, 0 is all one colour.</param>
    /// <param name="sheen">Where a soft shadow passes over it, from 0 at the top to 1 at the bottom.</param>
    /// <param name="deep">How dark that shadow is.</param>
    void Block(double x, double y, double w, double h, double corner, double hole, double bright, double red, double shade, double sheen, double deep);
}

/// <summary>
/// The sign for face unlock: a lock. It breathes a little while it looks for you, and a soft shadow passes over it
/// while your face is checked. When it's you it springs open, and its body opens up into the ring of a check mark.
/// The lock screen and the setup both show this one.
/// Sizes are in points around the middle at 0; the ring is 56 across. No drawing library and no Windows code in here.
/// </summary>
public sealed class Sign
{
    /// <summary>When the check mark is drawn, in seconds after it knew you. The unlock never waits for it.</summary>
    const double TickFrom = 0.42, TickTo = 0.68;
    const double Breath = 0.9;

    /// <summary>Lift: the shackle springs up. Round: the body turns into a disc. Hole: the disc opens into the ring.</summary>
    readonly Spring _lift = new(0, 0.26, 0.5), _round = new(0, 0.4, 0.72), _hole = new(0, 0.34, 1), _shake = new(0, 0.227, 0.25);
    readonly Spring _red = new(0, 0.2, 1, fade: true), _bright = new(0.5, 0.3, 1, fade: true), _busy = new(0, 0.3, 1, fade: true), _shackle = new(1, 0.16, 1, fade: true), _tick = new(0, 0.24, 1, fade: true);
    /// <summary>The breath follows a little behind, so that it never stops with a jump. Swap: without motion, the lock fades out and the ring fades in.</summary>
    readonly Spring _breath = new(0, 0.1, 1, fade: true), _swap = new(0, 0.3, 1, fade: true);
    SignState _state = SignState.Asleep;
    double _since, _pass;

    public SignState State
    {
        get => _state;
        set
        {
            if (_state == value) return;
            if (value == SignState.No && !Still) _shake.Kick(170);
            (_state, _since) = (value, 0);
        }
    }

    /// <summary>How large the lock is next to the ring. Smaller where it sits in a round disc, or its corners would touch the edge.</summary>
    public double Fit { get; init; } = 1;

    /// <summary>Only fades, nothing moves. Also when animations are off in Windows.</summary>
    public bool Calm { get; set; }
    bool Still => Calm || Motion.Reduced;

    /// <summary>Goes on by dt seconds. False when nothing moves any more, so nothing has to be drawn again.</summary>
    public bool Step(double dt)
    {
        _since += dt;
        bool yes = _state == SignState.Yes, checking = _state == SignState.Checking;
        // One thing after the other: open, turn round, open up.
        _lift.Target = yes ? 1 : 0;
        _round.Target = yes && _since > 0.13 ? 1 : 0;
        _hole.Target = yes && _since > 0.24 ? 1 : 0;
        _shackle.Target = yes ? (_since > 0.14 ? 0 : 1) : _hole.Value > 0.1 ? 0 : 1; // on the way back it waits until the body is whole again
        _tick.Target = yes ? 1 : 0;
        _red.Target = _state == SignState.No ? 1 : 0;
        _busy.Target = checking ? 1 : 0;
        _bright.Target = _state == SignState.Asleep ? 0.5 : 1;
        _swap.Target = yes ? 1 : 0;
        _breath.Target = Still ? 0 : checking ? 0.5 - 0.5 * Math.Cos(_since * 2 * Math.PI / Breath)
            : _state == SignState.Looking && _since % Pause < Breath ? 0.5 - 0.5 * Math.Cos(_since % Pause * 2 * Math.PI / Breath) : 0;
        if (_busy.Value > 0.01) _pass += dt; else _pass = 0;
        bool moving = yes && _since < TickTo + 0.1 || !Still && (checking || _state == SignState.Looking && _since % Pause < Breath + 0.05);
        foreach (var s in new[] { _lift, _round, _hole, _shake, _red, _bright, _busy, _shackle, _tick, _breath, _swap }) { moving |= s.Moving; s.Step(dt); }
        return moving;
    }

    /// <summary>While it only looks, it breathes once and then waits, in seconds. So hardly anything is drawn while nobody is there.</summary>
    const double Pause = 3.6;

    /// <param name="k">How large, 1 for a ring of 56 points.</param>
    /// <param name="show">How visible, 0 to 1.</param>
    public void Draw(IInk ink, double x, double y, double k, double show)
    {
        if (show < 0.01) return;
        double red = _red.Part, bright = _bright.Part * show;
        if (Still)
        {
            // First the one goes, then the other comes, each at its place and in its last shape.
            double gone = _swap.Part;
            if (gone < 0.5) Shape(ink, x, y, k * Fit, 0, 0, 1, 0, 0, bright * (1 - 2 * gone), red, 0);
            else Shape(ink, x, y, k, 0, 1, 0, 1, 1, bright * (2 * gone - 1), red, 1);
            return;
        }
        double t = _state != SignState.Yes ? 1 : Motion.Between(_since, TickFrom, TickTo);
        Shape(ink, x + _shake.Value * k, y, k * (Fit + (1 - Fit) * _round.Value) * (1 - 0.035 * _breath.Value), _lift.Value, _round.Value, _shackle.Part, _hole.Value, t, bright, red, _tick.Part * _hole.Part);
    }

    /// <summary>One moment of it, between the lock and the check mark.</summary>
    /// <param name="m">How round the body is.</param>
    /// <param name="open">How far the ring is open.</param>
    /// <param name="drawn">How far the check mark is drawn, and tick how visible it is.</param>
    void Shape(IInk ink, double x, double y, double k, double lift, double m, double shackle, double open, double drawn, double bright, double red, double tick)
    {

        double part = Math.Clamp(m, 0, 1);
        if (shackle > 0.01)
        {
            // Up when it opens, then down into the body as that turns round.
            double up = y + (-9 * lift + 14 * part) * k, end = 2 - 15 * Math.Clamp(lift * 1.6, 0, 1);
            var bow = new (double, double)[27];
            bow[0] = (x - 14.5 * k, up + 2 * k);
            for (int i = 0; i <= 24; i++) { double a = Math.PI * i / 24; bow[i + 1] = (x - 14.5 * Math.Cos(a) * k, up + (-17 - 14.5 * Math.Sin(a)) * k); }
            bow[26] = (x + 14.5 * k, up + end * k);
            ink.Line(bow, 7 * k, bright * shackle, red);
        }
        double w = Mix(50, 58.4, m), h = Mix(40, 58.4, m), top = Mix(-7, -29.2, m);
        double sheen = 0.5 - 0.5 * Math.Cos(_pass * Math.PI / Breath);
        // On an ordinary screen a ring thinner than two points would look grey.
        double hole = Math.Clamp(open, 0, 1) * (w / 2 - Math.Max(2.4, 2 / k));
        ink.Block(x - w / 2 * k, y + top * k, w * k, h * k, Math.Min(Mix(11.5, 29.2, part), h / 2) * k, hole * k, bright, red, 1 - part, sheen, Still ? 0 : 0.16 * _busy.Part);

        if (tick > 0.01 && drawn > 0) Tick(ink, x, y, k, drawn, Math.Max(2.8 * k, 2), bright * tick);
    }

    /// <summary>The check mark, drawn as far as t, from 0 to 1.</summary>
    static void Tick(IInk ink, double x, double y, double k, double t, double width, double bright)
    {
        (double X, double Y) a = (-10.5, 0.8), b = (-3.4, 8), c = (11, -7.4);
        const double first = 0.33;
        double one = Math.Min(t / first, 1), two = Math.Clamp((t - first) / (1 - first), 0, 1);
        (double, double) At((double X, double Y) p, (double X, double Y) q, double s) => (x + Mix(p.X, q.X, s) * k, y + Mix(p.Y, q.Y, s) * k);
        ink.Line(two > 0 ? [At(a, b, 0), At(a, b, 1), At(b, c, two)] : [At(a, b, 0), At(a, b, one)], width, bright, 0);
    }

    static double Mix(double a, double b, double t) => a + (b - a) * t;
}
