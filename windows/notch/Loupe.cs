using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The magnifying glass for picking a color off the screen. No Windows in here, so it can be drawn anywhere.</summary>
static class Loupe
{
    const int Cells = 11; // odd, so that one is in the middle
    const float Cell = 11, Side = Cells * Cell, Foot = 36, Gap = 22;
    public static readonly string[] Ways = ["HEX", "RGB", "HSL"];

    public static string Write(SKColor c, int way)
    {
        if (way == 1) return $"rgb({c.Red}, {c.Green}, {c.Blue})";
        if (way != 2) return $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";
        c.ToHsl(out float h, out float s, out float l);
        return string.Create(CultureInfo.InvariantCulture, $"hsl({(int)Math.Round(h) % 360}, {s:0}%, {l:0}%)");
    }

    /// <summary>Where it goes for a pointer at this spot: below and right of it, or on the other side where there is no room.</summary>
    public static SKRect Place(float x, float y, SKRect screen, float scale)
    {
        float w = Side * scale, h = (Side + Foot) * scale, gap = Gap * scale;
        float left = x + gap + w > screen.Right ? x - gap - w : x + gap, top = y + gap + h > screen.Bottom ? y - gap - h : y + gap;
        return SKRect.Create(MathF.Round(Math.Max(left, screen.Left)), MathF.Round(Math.Max(top, screen.Top)), MathF.Ceiling(w), MathF.Ceiling(h));
    }
    /// <summary>With its edge and shadow.</summary>
    public static SKRectI Around(SKRect at, float scale) => SKRectI.Ceiling(SKRect.Inflate(at, 12 * scale, 12 * scale));

    /// <param name="color">Gives the color of a point, or null outside the screens.</param>
    public static void Draw(SKCanvas g, SKRect at, float scale, int x, int y, Func<int, int, SKColor?> color, int way)
    {
        var now = color(x, y) ?? SKColors.Black;
        g.Save();
        g.Translate(at.Left, at.Top);
        g.Scale(scale);
        var whole = SKRect.Create(Side, Side + Foot);
        using (var round = new SKRoundRect(whole, 16))
        {
            using (var shadow = new SKPaint { Color = new(0, 0, 0, 120), IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4) }) g.DrawRoundRect(round, shadow);
            g.Save();
            g.ClipRoundRect(round, SKClipOperation.Intersect, true);
            g.Clear(new SKColor(12, 12, 13));
            using var ink = new SKPaint();
            for (int r = 0; r < Cells; r++)
                for (int c = 0; c < Cells; c++)
                {
                    ink.Color = color(x + c - Cells / 2, y + r - Cells / 2) ?? new SKColor(12, 12, 13);
                    // A hair larger, so no seams show between them.
                    g.DrawRect(SKRect.Create(c * Cell, r * Cell, Cell + 0.5f, Cell + 0.5f), ink);
                }
            using (var foot = new SKPaint { Color = new(12, 12, 13) }) g.DrawRect(SKRect.Create(0, Side, Side, Foot), foot);
            g.Restore();
            using var edge = new SKPaint { Color = SKColors.White.WithAlpha(90), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
            g.DrawRoundRect(round, edge);
        }
        // The one that counts, seen on any color.
        var mid = SKRect.Create(Cells / 2 * Cell, Cells / 2 * Cell, Cell, Cell);
        using (var dark = new SKPaint { Color = new(0, 0, 0, 170), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.4f }) g.DrawRoundRect(mid, 2, 2, dark);
        using (var light = new SKPaint { Color = SKColors.White, IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.6f }) g.DrawRoundRect(mid, 2, 2, light);
        var words = Write(now, way);
        float size = way == 0 ? 13 : 11, wide = Text.Width(words, size, SKFontStyleWeight.SemiBold), from = (Side - wide - (way == 0 ? 20 : 0)) / 2;
        if (way == 0)
        {
            using var dot = new SKPaint { Color = now, IsAntialias = true };
            g.DrawCircle(from + 7, Side + Foot / 2, 6.5f, dot);
            using var ring = new SKPaint { Color = SKColors.White.WithAlpha(110), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
            g.DrawCircle(from + 7, Side + Foot / 2, 6.5f, ring);
            from += 20;
        }
        Text.Draw(g, words, from, Side + Foot / 2 + size * 0.36f, size, SKColors.White, 1, SKFontStyleWeight.SemiBold);
        g.Restore();
    }
}
