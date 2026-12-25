using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace FaceUnlock;

/// <summary>Moves controls in and out with springs. It only asks for frames while something moves.</summary>
public sealed class Stage(TopLevel top)
{
    sealed class Pose
    {
        // X only shakes: a stiff spring that takes a few swings to settle.
        public readonly Spring Opacity = new(1, 0.3, 1, fade: true), Y = new(0), Scale = new(1, 0.3, 0.7), Blur = new(0, 0.3, 1), X = new(0, 0.12, 0.22);
        public double From = double.MinValue; // when a delayed arrival starts
        public Action? Gone;
        public bool Waiting, Leaving;
    }

    readonly Dictionary<Control, Pose> _poses = [];
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last;
    bool _running;

    Pose For(Control c)
    {
        if (!_poses.TryGetValue(c, out var p))
        {
            _poses[c] = p = new Pose();
            c.RenderTransformOrigin = RelativePoint.Center;
        }
        if (!_running) { _running = true; _last = _clock.Elapsed.TotalSeconds; Next(); }
        return p;
    }

    /// <summary>Rises into place out of a slight blur.</summary>
    public void Arrive(Control c, double delay = 0, double rise = 12)
    {
        var p = For(c);
        p.Opacity.Snap(0); p.Y.Snap(rise); p.Blur.Snap(6);
        (p.From, p.Waiting, p.Leaving, p.Gone) = (_clock.Elapsed.TotalSeconds + delay, true, false, null);
        Apply(c, p);
    }

    /// <summary>Leaves upwards, faster than things arrive.</summary>
    public void Leave(Control c, Action? gone = null)
    {
        var p = For(c);
        p.Opacity.Response = p.Y.Response = p.Blur.Response = 0.16;
        p.Opacity.Target = 0; p.Y.Target = -8; p.Blur.Target = 5;
        (p.Waiting, p.Leaving, p.Gone) = (false, true, gone);
    }

    public void Press(Control c, bool down) => For(c).Scale.Target = down ? 0.965 : 1;

    public void Shake(Control c) => For(c).X.Kick(520);

    void Next() => top.RequestAnimationFrame(_ =>
    {
        double now = _clock.Elapsed.TotalSeconds, dt = now - _last;
        _last = now;
        foreach (var (c, p) in _poses.ToArray())
        {
            if (p.Waiting && now >= p.From)
            {
                p.Waiting = false;
                (p.Opacity.Response, p.Y.Response, p.Blur.Response) = (0.32, Spring.Calm, 0.3);
                p.Opacity.Target = 1; p.Y.Target = 0; p.Blur.Target = 0;
            }
            foreach (var s in new[] { p.Opacity, p.Y, p.Scale, p.Blur, p.X }) s.Step(dt);
            Apply(c, p);
            if (p.Leaving && p.Opacity.Value < 0.02) { p.Leaving = false; var gone = p.Gone; p.Gone = null; gone?.Invoke(); }
            if (!p.Waiting && !p.Leaving && !p.Opacity.Moving && !p.Y.Moving && !p.Scale.Moving && !p.Blur.Moving && !p.X.Moving) _poses.Remove(c);
        }
        if (_poses.Count > 0) Next(); else _running = false;
    });

    static void Apply(Control c, Pose p)
    {
        c.Opacity = p.Opacity.Part;
        c.RenderTransform = new MatrixTransform(Matrix.CreateScale(p.Scale.Value, p.Scale.Value) * Matrix.CreateTranslation(p.X.Value, p.Y.Value));
        c.Effect = p.Blur.Value > 0.3 ? new ImmutableBlurEffect(p.Blur.Value) : null;
    }
}
