using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// A new wallpaper growing over the old one as a circle with a soft edge. Painted frame after frame on the same
/// picture, which starts out clear: only what changed since the last frame is painted again, so even a large screen is cheap.
/// </summary>
public sealed class Reveal
{
    public const double Seconds = 0.8;

    readonly SKPoint _from;
    readonly float _soft, _full;
    /// <summary>Inside this the new picture is already there, whole.</summary>
    float _solid;

    /// <param name="from">The middle of the circle, on a screen of w by h pixels.</param>
    public Reveal(int w, int h, SKPoint from)
    {
        _from = new(Math.Clamp(from.X, 0, w), Math.Clamp(from.Y, 0, h));
        _soft = Math.Max(24, 0.09f * MathF.Sqrt((float)w * w + (float)h * h));
        float x = Math.Max(_from.X, w - _from.X), y = Math.Max(_from.Y, h - _from.Y);
        _full = MathF.Sqrt(x * x + y * y) + _soft + 2; // at the end even the farthest corner is inside the edge
    }

    /// <summary>Slow at first and at the end.</summary>
    public static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t < 0.5 ? 4 * t * t * t : 1 - Math.Pow(2 - 2 * t, 3) / 2;
    }

    /// <summary>The frame at this part of the way, from 0 to 1. Never go back: earlier frames are built upon.</summary>
    /// <param name="next">The new picture, as large as the screen.</param>
    public void Paint(SKCanvas g, SKImage next, double t)
    {
        float r = _full * (float)Ease(t);
        if (r <= 0) return;
        float inner = Math.Max(_solid, r - _soft);
        using var paint = new SKPaint { BlendMode = SKBlendMode.Src };
        // What has newly come inside the edge is simply copied over.
        if (inner > _solid)
        {
            g.Save();
            using var disc = Circle(inner);
            g.ClipPath(disc);
            if (_solid > 0) { using var done = Circle(_solid); g.ClipPath(done, SKClipOperation.Difference); }
            g.DrawImage(next, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest), paint);
            g.Restore();
            _solid = inner;
        }
        // The edge fades from there to nothing.
        var colours = new SKColor[5];
        var stops = new float[5];
        for (int i = 0; i < 5; i++)
        {
            float at = inner + (r - inner) * i / 4, much = Math.Clamp((r - at) / _soft, 0, 1);
            (colours[i], stops[i]) = (SKColors.White.WithAlpha((byte)Math.Round(255 * much * much * (3 - 2 * much))), at / r);
        }
        using var picture = next.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(SKFilterMode.Nearest));
        using var fade = SKShader.CreateRadialGradient(_from, r, colours, stops, SKShaderTileMode.Clamp);
        using var both = SKShader.CreateCompose(picture, fade, SKBlendMode.DstIn);
        paint.Shader = both;
        g.Save();
        using var outer = Circle(r);
        g.ClipPath(outer);
        if (inner > 0) { using var hole = Circle(inner); g.ClipPath(hole, SKClipOperation.Difference); }
        g.DrawRect(_from.X - r, _from.Y - r, 2 * r, 2 * r, paint);
        g.Restore();

        SKPath Circle(float radius)
        {
            var path = new SKPath();
            path.AddCircle(_from.X, _from.Y, radius);
            return path;
        }
    }
}
