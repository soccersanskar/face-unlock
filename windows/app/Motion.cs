using System.Runtime.InteropServices;

namespace FaceUnlock;

/// <summary>
/// A value that moves like something with weight. Giving it a new target on the way keeps its speed, so
/// motion can be interrupted at any moment without a jump. Nothing else from the app is needed here.
/// </summary>
public sealed class Spring(double value, double response = Spring.Calm, double damping = 0.86, bool fade = false)
{
    /// <summary>Roughly how many seconds it takes to arrive.</summary>
    public const double Calm = 0.45, Quick = 0.25;

    public double Value { get; private set; } = value;
    public double Speed { get; private set; }
    public double Target { get; set; } = value;
    public double Response { get; set; } = response;
    public bool Moving => Math.Abs(Target - Value) > 0.0005 || Math.Abs(Speed) > 0.005;
    /// <summary>The value kept between 0 and 1, for opacity and mixing colours.</summary>
    public double Part => Math.Clamp(Value, 0, 1);

    public void Snap(double value) { Value = Target = value; Speed = 0; }
    /// <summary>Puts it somewhere else on its way, without changing where it goes.</summary>
    public void Nudge(double by) => Value += by;
    public void Kick(double speed) { if (!Motion.Reduced) Speed += speed; }

    public double Step(double dt)
    {
        if (!Moving || Motion.Reduced && !fade) { Value = Target; Speed = 0; return Value; }
        double w = 2 * Math.PI / Response;
        for (double left = Math.Min(dt, 0.1); left > 0; left -= 1 / 240.0)
        {
            double h = Math.Min(left, 1 / 240.0);
            Speed += (w * w * (Target - Value) - 2 * damping * w * Speed) * h;
            Value += Speed * h;
        }
        return Value;
    }
}

public static class Motion
{
    [DllImport("user32.dll")] static extern bool SystemParametersInfoW(int action, int size, out int value, int how);

    /// <summary>True when "Animation effects" is off in Windows. Things then fade, but don't move.</summary>
    public static bool Reduced { get; set; } =
        OperatingSystem.IsWindows() && SystemParametersInfoW(0x1042 /* SPI_GETCLIENTAREAANIMATION */, 0, out int on, 0) && on == 0;

    /// <summary>0 before a, 1 after b, and smooth in between.</summary>
    public static double Between(double t, double a, double b)
    {
        double x = Math.Clamp((t - a) / (b - a), 0, 1);
        return x * x * (3 - 2 * x);
    }

    /// <summary>How closed the eyes are at this time, 0 to 1. Blinks come unevenly, and sometimes twice.</summary>
    public static double Blink(double t)
    {
        static double One(double t, double at) => Math.Max(0, 1 - Math.Abs(t - at) / 0.09);
        t %= 11.3;
        return Math.Max(Math.Max(One(t, 1.6), One(t, 5.2)), Math.Max(One(t, 5.48), One(t, 9.1)));
    }

    /// <summary>Where calm eyes look at this time, -1 to 1: a glance to one side, a stop, the other side, then
    /// straight ahead for a while. Meant as the target of a spring, which makes the way there smooth.</summary>
    public static double Glance(double t) => Reduced ? 0 : (t % 7.4) switch { < 1.1 => 0, < 2.0 => -0.85, < 2.5 => -0.3, < 3.6 => 0.85, _ => 0 };

    /// <summary>One turn of the light that runs round the ring while a face is checked, in seconds.</summary>
    public const double Lap = 0.9;
    /// <summary>When it's you: the ring closes, white fills it inwards, and the tick is drawn. In seconds from the start.</summary>
    public const double Closed = 0.18, TickFrom = 0.34, TickTo = 0.58;
}
