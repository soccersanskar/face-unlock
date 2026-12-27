using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// Colours that run over into each other along a line. Skia works them out again for every dot, which takes fifteen times as long as
/// taking them from a small picture. So they are written into one, and that is made as large as it has to be.
/// </summary>
static class Strand
{
    const int Many = 256;

    /// <summary>The colour at one point of the way.</summary>
    static SKColor At(float t, ReadOnlySpan<SKColor> colours, ReadOnlySpan<float> stops)
    {
        int last = colours.Length - 1, at = 0;
        while (at < last - 1 && t > Stop(stops, at + 1)) at++;
        float a = Stop(stops, at), b = Stop(stops, at + 1), k = b <= a ? 1 : Math.Clamp((t - a) / (b - a), 0, 1);
        var (x, y) = (colours[at], colours[at + 1]);
        return new(One(x.Red, y.Red), One(x.Green, y.Green), One(x.Blue, y.Blue), One(x.Alpha, y.Alpha));

        float Stop(ReadOnlySpan<float> all, int i) => all.IsEmpty ? i / (float)last : all[i];
        byte One(byte x, byte y) => (byte)(x + (y - x) * k + 0.5f);
    }

    static SKImage Made(int wide, int tall, ReadOnlySpan<SKPMColor> dots) => SKImage.FromPixelCopy(new SKImageInfo(wide, tall, SKImageInfo.PlatformColorType, SKAlphaType.Premul), System.Runtime.InteropServices.MemoryMarshal.AsBytes(dots));

    /// <summary>Straight down, or straight across.</summary>
    public static SKShader Along(SKPoint from, SKPoint to, ReadOnlySpan<SKColor> colours, ReadOnlySpan<float> stops = default)
    {
        Span<SKPMColor> dots = stackalloc SKPMColor[Many];
        for (int i = 0; i < Many; i++) dots[i] = (SKPMColor)At((i + 0.5f) / Many, colours, stops);
        // Straight down it stands upright, as a picture that is only made larger is drawn quickest.
        bool upright = from.X == to.X;
        using var picture = Made(upright ? 1 : Many, upright ? Many : 1, dots);
        float dx = to.X - from.X, dy = to.Y - from.Y, long_ = Math.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
        var lies = upright ? SKMatrix.CreateScaleTranslation(1, dy / Many, from.X, from.Y) : new SKMatrix(dx / Many, -dy / long_, from.X, dy / Many, dx / long_, from.Y, 0, 0, 1);
        return SKShader.CreateImage(picture, SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Nearest), lies);
    }

    /// <summary>At a slant, all over a tile. For that the picture has both sides, and nobody can tell that it's a small one.</summary>
    public static SKShader Over(SKRect at, SKPoint from, SKPoint to, ReadOnlySpan<SKColor> colours, ReadOnlySpan<float> stops = default)
    {
        const int side = 40;
        Span<SKPMColor> dots = stackalloc SKPMColor[side * side];
        float dx = to.X - from.X, dy = to.Y - from.Y, all = Math.Max(0.001f, dx * dx + dy * dy);
        // The middles of the outer dots lie on the edges.
        float wide = at.Width / (side - 1), tall = at.Height / (side - 1);
        for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
                dots[y * side + x] = (SKPMColor)At(Math.Clamp(((at.Left + x * wide - from.X) * dx + (at.Top + y * tall - from.Y) * dy) / all, 0, 1), colours, stops);
        using var picture = Made(side, side, dots);
        return SKShader.CreateImage(picture, SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Linear), SKMatrix.CreateScaleTranslation(wide, tall, at.Left - wide / 2, at.Top - tall / 2));
    }
}
