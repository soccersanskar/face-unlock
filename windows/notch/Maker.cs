using System.Globalization;
using System.Text.Json;
using SkiaSharp;

namespace FaceUnlock.Notch;

// The wallpaper maker: what a made wallpaper consists of, and how it's painted. The page is in MakerView.cs, hanging it in Maker.Shell.cs.

/// <summary>One thing on a made wallpaper.</summary>
public sealed record MakerLayer
{
    /// <summary>time, date, words, picture or rays.</summary>
    public string Kind { get; init; } = "words";
    /// <summary>Its middle, as parts of the width and the height. For rays, where they come from.</summary>
    public double X { get; init; } = 0.5;
    public double Y { get; init; } = 0.5;
    /// <summary>As a part of the height: of the letters, of the picture, or how far the light reaches.</summary>
    public double Size { get; init; } = 0.1;
    /// <summary>In degrees, to the right.</summary>
    public double Turn { get; init; }
    public int Color { get; init; } = 0xFFFFFF;
    /// <summary>One of Text.Families.</summary>
    public int Font { get; init; }
    public bool Bold { get; init; } = true;
    public string Words { get; init; } = "";
    public string File { get; init; } = "";

    public static readonly string[] Kinds = ["time", "date", "words", "picture", "rays"];
    public static readonly string[] Names = ["Time", "Date", "Words", "Picture", "Light rays"];
    public string Name => Names[Math.Max(0, Array.IndexOf(Kinds, Kind))];
    public bool Written => Kind is "time" or "date" or "words";
    public (double Least, double Most) Sizes => Kind switch { "rays" => (0.2, 2), "picture" => (0.05, 1.5), _ => (0.02, 0.6) };

    public static MakerLayer New(string kind, string file = "") => kind switch
    {
        "time" => new() { Kind = kind, Y = 0.4, Size = 0.22 },
        "date" => new() { Kind = kind, Y = 0.56, Size = 0.05, Bold = false },
        "picture" => new() { Kind = kind, Size = 0.4, File = file },
        "rays" => new() { Kind = kind, X = 0.5, Y = 0, Size = 1.1, Color = 0xFFF1D0 },
        _ => new() { Kind = "words", Y = 0.7, Size = 0.08, Words = "Your words" }
    };
}

/// <summary>A wallpaper somebody has put together. The first layer is at the back.</summary>
public sealed record MakerDesign
{
    /// <summary>wall (one that comes along), own (their picture) or gradient.</summary>
    public string Back { get; init; } = "wall";
    public string Wall { get; init; } = "anime-lantern-lake";
    public string File { get; init; } = "";
    public int ColorA { get; init; } = 0x3A2C8F;
    public int ColorB { get; init; } = 0xFF7A8A;
    public List<MakerLayer> Layers { get; init; } = [MakerLayer.New("time"), MakerLayer.New("date")];

    /// <summary>Its time or date has to be painted again as they change.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Ticks => Layers.Any(l => l.Kind is "time" or "date");

    public string Written() => JsonSerializer.Serialize(this);
    public static MakerDesign Read(string written) => JsonSerializer.Deserialize<MakerDesign>(written) ?? new();
    public MakerDesign Copy() => Read(Written());
}

/// <summary>What is kept: what is on the page, and what was last put on the desktop, which may be an older one.</summary>
public sealed class MakerState
{
    public MakerDesign Design { get; set => field = value ?? new(); } = new();
    public MakerDesign? Hung { get; set; }
}

/// <summary>Paints a made wallpaper. The same for the small one on the page and the large one for the screen, so both look alike.</summary>
public static class MakerArt
{
    public static SKColor Colour(int c) => new(0xFF000000 | (uint)(c & 0xFFFFFF));

    public static string Words(MakerLayer l, DateTime at) => l.Kind switch
    {
        "time" => Times.Digits(at),
        "date" => at.ToString("dddd, d MMMM", CultureInfo.CurrentCulture),
        _ => l.Words
    };

    static SKFontStyleWeight Weight(MakerLayer l) => l.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal;

    /// <summary>How large a layer is on a wallpaper of this size, before it's turned. For rays only the part to take hold of.</summary>
    public static SKSize Box(MakerLayer l, float w, float h, DateTime at, Func<string, SKImage?> pictures)
    {
        float size = (float)l.Size * h;
        if (l.Kind == "rays") return new(h * 0.14f, h * 0.14f);
        if (l.Kind == "picture")
        {
            var p = pictures(l.File);
            return new(p == null ? size * 1.5f : size * p.Width / p.Height, size);
        }
        float wide = Text.Width(Words(l, at), size, Weight(l), l.Font);
        return new(Math.Max(wide, size * 0.6f) + size * 0.2f, size * 1.15f);
    }

    /// <summary>Whether that spot is on the layer.</summary>
    public static bool On(MakerLayer l, float x, float y, float w, float h, DateTime at, Func<string, SKImage?> pictures)
    {
        var box = Box(l, w, h, at, pictures);
        var p = Turned(x - (float)l.X * w, y - (float)l.Y * h, -l.Turn);
        return Math.Abs(p.X) <= box.Width / 2 + 4 && Math.Abs(p.Y) <= box.Height / 2 + 4;
    }

    public static SKPoint Turned(float x, float y, double degrees)
    {
        double r = degrees * Math.PI / 180, c = Math.Cos(r), s = Math.Sin(r);
        return new((float)(x * c - y * s), (float)(x * s + y * c));
    }

    /// <param name="back">The picture behind everything, or null for the two colors.</param>
    /// <param name="pictures">The picture of a file, or null if it can't be read.</param>
    public static void Draw(SKCanvas g, MakerDesign d, float w, float h, DateTime at, SKImage? back, Func<string, SKImage?> pictures)
    {
        var (family, second, shade) = (Text.Family, Text.Second, Text.Shade);
        (Text.Family, Text.Second, Text.Shade) = (0, 0.62, 0);
        g.Save();
        g.ClipRect(SKRect.Create(w, h));
        Behind(g, d, w, h, back);
        foreach (var l in d.Layers) Layer(g, l, w, h, at, pictures);
        g.Restore();
        (Text.Family, Text.Second, Text.Shade) = (family, second, shade);
    }

    /// <summary>One thing by itself, as it looks on the wallpaper.</summary>
    public static void Alone(SKCanvas g, MakerLayer l, float w, float h, DateTime at, Func<string, SKImage?> pictures)
    {
        var (family, second, shade) = (Text.Family, Text.Second, Text.Shade);
        (Text.Family, Text.Second, Text.Shade) = (0, 0.62, 0);
        Layer(g, l, w, h, at, pictures);
        (Text.Family, Text.Second, Text.Shade) = (family, second, shade);
    }

    static void Behind(SKCanvas g, MakerDesign d, float w, float h, SKImage? back)
    {
        if (d.Back != "gradient" && back != null)
        {
            float s = Math.Max(w / back.Width, h / back.Height), pw = back.Width * s, ph = back.Height * s;
            // Smaller versions of it are only worth making when it shrinks a lot, as that takes long.
            g.DrawImage(back, SKRect.Create((w - pw) / 2, (h - ph) / 2, pw, ph), new SKSamplingOptions(SKFilterMode.Linear, s < 0.6f ? SKMipmapMode.Linear : SKMipmapMode.None));
            return;
        }
        using var paint = new SKPaint { IsDither = true };
        // A picture that can't be read, or isn't there yet, leaves a dark ground.
        paint.Shader = SKShader.CreateLinearGradient(new(0, 0), new(w * 0.6f, h),
            d.Back == "gradient" ? [Colour(d.ColorA), Colour(d.ColorB)] : [new SKColor(34, 34, 42), new SKColor(16, 16, 20)], SKShaderTileMode.Clamp);
        g.DrawRect(0, 0, w, h, paint);
    }

    static void Layer(SKCanvas g, MakerLayer l, float w, float h, DateTime at, Func<string, SKImage?> pictures)
    {
        float cx = (float)l.X * w, cy = (float)l.Y * h, size = (float)l.Size * h;
        g.Save();
        g.Translate(cx, cy);
        g.RotateDegrees((float)l.Turn);
        if (l.Kind == "rays") Rays(g, size * 1.2f, Colour(l.Color));
        else if (l.Kind == "picture")
        {
            var box = Box(l, w, h, at, pictures);
            var room = SKRect.Create(-box.Width / 2, -box.Height / 2, box.Width, box.Height);
            using var round = new SKRoundRect(room, Math.Min(box.Width, box.Height) * 0.05f);
            if (pictures(l.File) is { } picture)
            {
                g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                g.DrawImage(picture, room, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            }
            else
            {
                using var empty = new SKPaint { Color = SKColors.White.WithAlpha(40), IsAntialias = true };
                g.DrawRoundRect(round, empty);
            }
        }
        else
        {
            var words = Words(l, at);
            float wide = Text.Width(words, size, Weight(l), l.Font);
            var ink = Colour(l.Color);
            // A soft shadow below light letters, so that they can be read on a light picture too.
            if (ink.Red * 0.3 + ink.Green * 0.6 + ink.Blue * 0.1 > 110)
            {
                using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, Math.Max(0.5f, size * 0.07f));
                using var soft = new SKPaint { MaskFilter = blur, ColorFilter = SKColorFilter.CreateBlendMode(SKColors.Black.WithAlpha(110), SKBlendMode.SrcIn) };
                g.SaveLayer(soft);
                Text.Draw(g, words, -wide / 2, size * 0.39f, size, SKColors.White, 1, Weight(l), family: l.Font);
                g.Restore();
            }
            Text.Draw(g, words, -wide / 2, size * 0.36f, size, ink, 1, Weight(l), family: l.Font);
        }
        g.Restore();
    }

    /// <summary>Beams that fall from a point, downwards unless turned: a fan of soft stripes that fade out with the distance.</summary>
    static void Rays(SKCanvas g, float reach, SKColor colour)
    {
        // Where each beam is, in degrees from the right, how wide, and how bright.
        ReadOnlySpan<(float At, float Half, byte Light)> beams = [(48, 4, 90), (62, 6, 150), (76, 3, 100), (90, 7, 190), (105, 4, 120), (117, 6, 160), (132, 4, 80)];
        var stops = new List<(float At, byte Light)> { (0, 0) };
        foreach (var (at, half, light) in beams) { stops.Add((at - half, 0)); stops.Add((at, light)); stops.Add((at + half, 0)); }
        stops.Add((360, 0));
        stops.Sort((a, b) => a.At.CompareTo(b.At));
        using var sweep = SKShader.CreateSweepGradient(new(0, 0), [.. stops.Select(s => colour.WithAlpha(s.Light))], [.. stops.Select(s => s.At / 360)]);
        using var fade = SKShader.CreateRadialGradient(new(0, 0), Math.Max(1, reach), [SKColors.White, SKColors.White.WithAlpha(150), SKColors.White.WithAlpha(0)], [0, 0.45f, 1], SKShaderTileMode.Clamp);
        using var both = SKShader.CreateCompose(fade, sweep, SKBlendMode.SrcIn);
        using var paint = new SKPaint { IsAntialias = true, IsDither = true, BlendMode = SKBlendMode.Screen, Shader = both };
        g.DrawCircle(0, 0, reach, paint);
        using var glow = SKShader.CreateRadialGradient(new(0, 0), Math.Max(1, reach * 0.3f), [colour.WithAlpha(130), colour.WithAlpha(0)], SKShaderTileMode.Clamp);
        using var sun = new SKPaint { IsAntialias = true, IsDither = true, BlendMode = SKBlendMode.Screen, Shader = glow };
        g.DrawCircle(0, 0, reach * 0.3f, sun);
    }

    /// <summary>A picture in its own shape, no longer than this on either side. Null if it can't be read.</summary>
    public static SKImage? Load(string file, int most)
    {
        try
        {
            if (file == "" || !File.Exists(file)) return null;
            using var codec = SKCodec.Create(file);
            if (codec == null) return null;
            var full = codec.Info;
            float want = Math.Min(1, (float)most / Math.Max(full.Width, full.Height));
            var near = codec.GetScaledDimensions(want);
            using var all = new SKBitmap(new SKImageInfo(near.Width, near.Height, SKColorType.Bgra8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
            if (codec.GetPixels(all.Info, all.GetPixels()) != SKCodecResult.Success) return null;
            // A phone's photo lies on its side, and says so.
            var origin = codec.EncodedOrigin;
            bool side = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
            float shrink = Math.Min(1, (float)most / Math.Max(near.Width, near.Height));
            int w = Math.Max(1, (int)((side ? near.Height : near.Width) * shrink)), h = Math.Max(1, (int)((side ? near.Width : near.Height) * shrink));
            using var s = SKSurface.Create(new SKImageInfo(w, h));
            var g = s.Canvas;
            g.Translate(w / 2f, h / 2f);
            var (turn, flip) = origin switch
            {
                SKEncodedOrigin.TopRight => (0, true), SKEncodedOrigin.BottomRight => (180, false), SKEncodedOrigin.BottomLeft => (180, true),
                SKEncodedOrigin.LeftTop => (90, true), SKEncodedOrigin.RightTop => (90, false), SKEncodedOrigin.RightBottom => (270, true), SKEncodedOrigin.LeftBottom => (270, false), _ => (0, false)
            };
            g.RotateDegrees(turn);
            if (flip) g.Scale(-1, 1);
            float dw = side ? h : w, dh = side ? w : h;
            all.SetImmutable();
            using var picture = SKImage.FromBitmap(all);
            g.DrawImage(picture, SKRect.Create(-dw / 2, -dh / 2, dw, dh), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            return s.Snapshot();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
