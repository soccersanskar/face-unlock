using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The other way volume and brightness can show: a slim bar at the left or right edge of the screen. It slides in, stays
/// while the level changes, and fades away. All sizes are in points.
/// </summary>
public sealed class LevelBar
{
    public const float Wide = 40, Tall = 196, Edge = 14;
    const double Stays = 1.4, Fades = 0.35, Comes = 0.18;

    double _left, _level;
    public bool Brightness { get; private set; }
    public bool Muted { get; private set; }
    public double Level { get; private set; }
    /// <summary>What the bar is filled to, on its way to the level.</summary>
    public double Filled => _level;
    /// <summary>How much of it can be seen, from 0 to 1.</summary>
    public double Seen { get; private set; }
    public bool Gone => _left <= 0 && Seen <= 0;

    public void Show(bool brightness, double level, bool muted = false)
    {
        level = Math.Clamp(level, 0, 1);
        // A bar that wasn't there is at its level at once.
        if (Seen <= 0 || brightness != Brightness) _level = muted ? 0 : level;
        (Brightness, Level, Muted, _left) = (brightness, level, muted, Stays);
    }

    /// <summary>Away at once, such as when something takes the whole screen.</summary>
    public void Hide() => (_left, Seen) = (0, 0);

    public void Step(double dt)
    {
        _left = Math.Max(0, _left - dt);
        Seen = Math.Clamp(Seen + (_left > 0 ? dt / Comes : -dt / Fades), 0, 1);
        double to = Muted ? 0 : Level;
        _level = Math.Abs(to - _level) < 0.002 ? to : to + (_level - to) * Math.Exp(-22 * dt);
    }
}

public sealed partial class NotchView
{
    /// <summary>Draws the bar with its upper left corner at 0, 0.</summary>
    /// <param name="left">It's at the left edge, so that is where it comes from.</param>
    public void DrawLevelBar(SKCanvas g, LevelBar bar, bool left)
    {
        double a = bar.Seen * bar.Seen * (3 - 2 * bar.Seen);
        if (a <= 0) return;
        g.Save();
        if (!Calm) g.Translate((float)((left ? -1 : 1) * 12 * (1 - a)), 0);
        var body = SKRect.Create(LevelBar.Wide, LevelBar.Tall);
        using (var back = Ink(new SKColor(22, 22, 25), a * 0.92)) g.DrawRoundRect(body, LevelBar.Wide / 2, LevelBar.Wide / 2, back);
        using (var rim = Line(White, a * 0.14, 1)) g.DrawRoundRect(SKRect.Inflate(body, -0.5f, -0.5f), LevelBar.Wide / 2, LevelBar.Wide / 2, rim);
        var rail = new SKRect(LevelBar.Wide / 2 - 4, 18, LevelBar.Wide / 2 + 4, LevelBar.Tall - 42);
        using (var track = Ink(White, a * 0.16)) g.DrawRoundRect(rail, 4, 4, track);
        if (bar.Filled > 0.001)
        {
            g.Save();
            g.ClipRoundRect(new SKRoundRect(rail, 4), SKClipOperation.Intersect, true);
            using var fill = Ink(White, a);
            g.DrawRoundRect(new SKRect(rail.Left, rail.Bottom - rail.Height * (float)bar.Filled, rail.Right, rail.Bottom + 4), 4, 4, fill);
            g.Restore();
        }
        Icon(g, bar.Brightness ? "sun" : bar.Muted || bar.Level <= 0 ? "muted" : "speaker", LevelBar.Wide / 2, LevelBar.Tall - 21, 17, White, a);
        g.Restore();
    }
}
