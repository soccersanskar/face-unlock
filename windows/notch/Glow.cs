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

    /// <summary>A power mode was picked: the notch lights up once in its colour. Green saves, white is balanced, red is all it has.</summary>
    public void Flash(int mode) { (_flashColour, _flashAt) = (mode == 0 ? new(48, 209, 88) : mode == 2 ? new(255, 59, 48) : White, _time); _flash = Math.Max(_flash, 0.002); }
    const double FlashLasts = 1.6;
    double _flash, _flashAt = -100;
    SKColor _flashColour = White;
    /// <summary>Comes up quickly, stays a moment and lets go slowly.</summary>
    double FlashNow
    {
        get
        {
            double t = _time - _flashAt;
            if (t < 0 || t >= FlashLasts || Hidden) return 0;
            double up = Math.Min(1, t / (Calm ? 0.3 : 0.16)), down = Math.Clamp((FlashLasts - t) / 1.0, 0, 1);
            return up * down * down * (3 - 2 * down);
        }
    }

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
        _flash = _time - _flashAt < FlashLasts && !Hidden ? Math.Max(FlashNow, 0.002) : 0;
    }

    void DrawGlow(SKCanvas g, SKPath shape, double part)
    {
        DrawFlash(g, shape, part);
        if (_glow * part < 0.01) return;
        double breath = Calm ? 0.8 : 0.72 + 0.28 * Math.Sin(_time * (Asks ? 6 : 2.6));
        using var soft = Line(_glowColour, 0.75 * _glow * part * breath, 6);
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 6);
        soft.MaskFilter = blur;
        g.DrawPath(shape, soft);
        using var edge = Line(_glowColour, 0.9 * _glow * part * breath, 2);
        g.DrawPath(shape, edge);
    }

    void DrawFlash(SKCanvas g, SKPath shape, double part)
    {
        double f = _flash * part;
        if (f < 0.005) return;
        // A wash of the colour over the whole notch, and a bright edge that spreads out as it arrives.
        using (var wash = new SKPaint { Color = _flashColour.WithAlpha((byte)(255 * 0.16 * f)), IsAntialias = true }) g.DrawPath(shape, wash);
        float spread = Calm ? 0 : (float)Math.Clamp((_time - _flashAt) / 0.5, 0, 1);
        spread = 1 - (1 - spread) * (1 - spread);
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 8);
        using (var soft = Line(_flashColour, 0.9 * f, 6 + 8 * spread)) { soft.MaskFilter = blur; g.DrawPath(shape, soft); }
        using var edge = Line(_flashColour, f, 2.5);
        g.DrawPath(shape, edge);
    }
}
