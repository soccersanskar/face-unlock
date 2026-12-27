using SkiaSharp;

namespace FaceUnlock;

/// <summary>The sign, drawn with SkiaSharp: on the sign-in screen and in the notch.</summary>
/// <param name="clear">What isn't bright lets through what is behind it. Otherwise it is mixed with black.</param>
public sealed class SkiaInk(SKCanvas g, bool clear = false) : IInk
{
    SKColor Tone(double red, double bright, double shade = 0)
    {
        double b = Math.Clamp(bright, 0, 1), k = (clear ? 1 : b) * (1 - shade);
        return new((byte)(255 * k), (byte)((255 - 173 * red) * k), (byte)((255 - 181 * red) * k), (byte)(255 * (clear ? b : 1)));
    }

    public void Line((double X, double Y)[] points, double width, double bright, double red)
    {
        using var pen = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = (float)width, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = Tone(red, bright),
            // Where two pieces of a ring overlap, the later one counts, or each joint would show as a bead.
            BlendMode = clear ? SKBlendMode.Src : SKBlendMode.SrcOver };
        using var path = new SKPath();
        path.MoveTo((float)points[0].X, (float)points[0].Y);
        foreach (var (x, y) in points.Skip(1)) path.LineTo((float)x, (float)y);
        g.DrawPath(path, pen);
    }

    public void Block(double x, double y, double w, double h, double corner, double hole, double bright, double red, double shade, double sheen, double deep)
    {
        var box = new SKRect((float)x, (float)y, (float)(x + w), (float)(y + h));
        using var path = new SKPath { FillType = SKPathFillType.EvenOdd };
        path.AddRoundRect(box, (float)corner, (float)corner);
        if (hole > 0.2) path.AddCircle(box.MidX, box.MidY, (float)hole);
        using (var shader = SKShader.CreateLinearGradient(new(0, box.Top), new(0, box.Bottom), [Tone(red, bright), Tone(red, bright, 0.12 * shade * (1 - red))], SKShaderTileMode.Clamp))
        // What is under it never shines through, also while both are half gone.
        using (var fill = new SKPaint { IsAntialias = true, Shader = shader, BlendMode = clear ? SKBlendMode.Src : SKBlendMode.SrcOver }) g.DrawPath(path, fill);
        if (deep < 0.01) return;
        float at = box.Top + (float)(sheen * 1.7 - 0.35) * box.Height, half = box.Height * 0.4f;
        var dark = new SKColor(20, 24, 40, (byte)(255 * deep));
        using var soft = SKShader.CreateLinearGradient(new(0, at - half), new(0, at + half), [dark.WithAlpha(0), dark, dark.WithAlpha(0)], SKShaderTileMode.Clamp);
        using var pass = new SKPaint { IsAntialias = true, Shader = soft };
        g.DrawPath(path, pass);
    }
}
