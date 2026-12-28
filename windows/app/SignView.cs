using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace FaceUnlock;

/// <summary>The lock sign by itself, on the cover of a locked app.</summary>
public sealed class SignView : Control
{
    readonly Sign _sign = new();
    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last;
    bool _running;

    public SignView() => (Width, Height) = (112, 112);

    public SignState State
    {
        get => _sign.State;
        set { _sign.State = value; Run(); }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e) { base.OnAttachedToVisualTree(e); _running = false; Run(); }

    /// <summary>Draws only while something moves, so a waiting cover costs nothing.</summary>
    void Run()
    {
        if (_running || TopLevel.GetTopLevel(this) is not { } top) return;
        _running = true;
        _last = _clock.Elapsed.TotalSeconds;
        void Next() => top.RequestAnimationFrame(_ =>
        {
            double now = _clock.Elapsed.TotalSeconds;
            bool moving = _sign.Step(Math.Min(now - _last, 0.1));
            _last = now;
            InvalidateVisual();
            if (moving || _sign.State is SignState.Looking or SignState.Checking) Next(); else _running = false;
        });
        Next();
    }

    public override void Render(DrawingContext g) => _sign.Draw(new Scene.Ink(g), Bounds.Width / 2, Bounds.Height / 2 + 8, 1.4, 1);
}
