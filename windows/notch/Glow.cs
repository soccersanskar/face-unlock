using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The glow around the notch, which tells how the coding agents are doing.</summary>
public sealed partial class NotchView
{
    bool Asks => Sessions.Any(s => s.Doing == Doing.Asking);
    bool Works => Sessions.Any(s => s.Doing == Doing.Working);

    /// <summary>Something went well.</summary>
    public void Cheer() { _doneUntil = _time + 5; _failUntil = -100; }
    /// <summary>Something went wrong.</summary>
    public void Sigh() { _failUntil = _time + 7; _doneUntil = -100; }

    double _glow, _doneUntil = -100, _failUntil = -100;
    SKColor _glowColour = White;

    void StepGlow(double dt)
    {
        SKColor? want = !Settings.Glow || Hidden ? null : Asks ? Look.Colour(Settings.GlowAsk) : _time < _failUntil ? Look.Colour(Settings.GlowFail) : _time < _doneUntil ? Look.Colour(Settings.GlowDone) : Works ? Look.Colour(Settings.GlowBusy) : null;
        if (want is { } c)
        {
            // One colour runs over into the next.
            float k = Calm ? 1 : (float)(1 - Math.Exp(-dt * 6));
            byte Mix(byte a, byte b) => (byte)Math.Round(a + (b - a) * k + (b > a && k < 0.1 ? 0.5 : 0));
            _glowColour = _glow < 0.05 ? c : new(Mix(_glowColour.Red, c.Red), Mix(_glowColour.Green, c.Green), Mix(_glowColour.Blue, c.Blue));
        }
        _glow = Fade(_glow, want != null ? 1 : 0, dt, 5);
    }

    void DrawGlow(SKCanvas g, SKPath shape, double part)
    {
        if (_glow * part < 0.01) return;
        double breath = Calm ? 0.8 : 0.72 + 0.28 * Math.Sin(_time * (Asks ? 6 : 2.6));
        using var soft = Line(_glowColour, 0.75 * _glow * part * breath, 6);
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 6);
        soft.MaskFilter = blur;
        g.DrawPath(shape, soft);
        using var edge = Line(_glowColour, 0.9 * _glow * part * breath, 2);
        g.DrawPath(shape, edge);
    }
}
