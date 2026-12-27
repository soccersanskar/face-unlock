using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>What passes over the widgets: the light under the pointer, and the edge of the circle when Windows gets dark or light.</summary>
public sealed partial class Shell
{
    /// <summary>On liquid glass a faint light follows the pointer. Says whether it has to be painted again.</summary>
    bool Shines(WidgetWindow d, double dt, bool calm)
    {
        bool glass = Surfaces.Flows(Surfaces.Real(_view.WidgetSurface(d.Is), d.Behind)) && NotchView.WidgetClear(d.Is.Kind);
        return d.Touch.Shine(glass && d.Over != default && d != _carried, dt, calm);
    }

    Pt _wipeAt;
    bool _wiping;
    double WipeEdge
    {
        get
        {
            double far = 0;
            foreach (var d in _widgets) foreach (var (x, y) in new[] { (d.X, d.Y), (d.X + d.W, d.Y), (d.X, d.Y + d.H), (d.X + d.W, d.Y + d.H) }) far = Math.Max(far, Math.Sqrt((x - _wipeAt.X) * (x - _wipeAt.X) + (y - _wipeAt.Y) * (y - _wipeAt.Y)));
            return _view.WipePart * (far + 40);
        }
    }

    /// <summary>The circle grows from the button over the whole desktop. A widget is only painted again while the edge is on it.</summary>
    bool Wiped(WidgetWindow d)
    {
        bool on = _view.WipePart > 0;
        if (on && !_wiping) GetCursorPos(out _wipeAt);
        if (!(_wiping = on)) { bool was = d.Lit; d.Lit = false; return was; }
        double edge = WipeEdge, soft = 2 * NotchView.WipeSoft * d.Scale;
        double nearX = Math.Clamp(_wipeAt.X, d.X, d.X + d.W) - _wipeAt.X, nearY = Math.Clamp(_wipeAt.Y, d.Y, d.Y + d.H) - _wipeAt.Y;
        double farX = Math.Max(Math.Abs(d.X - _wipeAt.X), Math.Abs(d.X + d.W - _wipeAt.X)), farY = Math.Max(Math.Abs(d.Y - _wipeAt.Y), Math.Abs(d.Y + d.H - _wipeAt.Y));
        bool lit = edge > Math.Sqrt(nearX * nearX + nearY * nearY) && edge - soft < Math.Sqrt(farX * farX + farY * farY), changes = lit || d.Lit;
        d.Lit = lit;
        return changes;
    }
}
