using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What things are made of. The notch, the widgets, the dock and the settings all ask here.</summary>
public static class Surfaces
{
    /// <summary>The tint liquid glass gets when it is chosen over the clear one.</summary>
    public const int Tinted = 45;
    /// <summary>Liquid glass always has this little, and no slider for it.</summary>
    public const int LiquidTint = 15;
    static int TintFor(int surface, Settings s) => surface == 3 ? LiquidTint : Math.Clamp(s.Tint, 0, 100);
    public static readonly string[] Names = ["Color", "Graphite", "Frosted", "Liquid glass", "Gradient", "Your music", "Your wallpaper"];
    public const int YourWallpaper = 6;

    /// <summary>The picture on the desktop, small, for the surface that is made from it. Null until it was read.</summary>
    public static SKImage? Wallpaper { get; private set; }
    /// <summary>Counts the pictures, so that nothing made from the last one is kept.</summary>
    public static int WallpaperTurn { get; private set; }
    public static void Hang(SKImage? picture)
    {
        lock (All) { (Wallpaper, _soft) = (picture, null); WallpaperTurn++; }
    }
    static SKBitmap? _soft; // the same, a little out of focus
    public static readonly string[] Gradients = ["Dusk", "Dawn", "Ocean", "Forest", "Mono", "Oatmeal", "Your own", "Wallpaper"];
    /// <summary>The gradient of their own two colours, always the last one.</summary>
    public const int OwnGradient = 6, WallGradient = 7;

    /// <summary>What it takes to paint a surface, besides its shape.</summary>
    /// <param name="Box">Where the body of the shape lies on the picture behind, in points. The shape can be wider, where a notch reaches out into the edge of the screen.</param>
    /// <param name="OpenTop">It hangs from the edge of the screen, so it has no edge up there.</param>
    /// <param name="Behind">A <see cref="Notch.Behind"/>, or null when there is none (it falls back to graphite then).</param>
    /// <param name="First">The two strongest colours of the cover, or of the wallpaper. For black, the first is another colour than black.</param>
    /// <param name="Moving">Its shape changes right now, so half the dots are enough.</param>
    public sealed record Paint(int Surface, Settings Settings, SKRect Box, float RoundTop, float RoundBottom, bool OpenTop, double Alpha = 1, object? Behind = null, SKColor First = default, SKColor Second = default, bool Moving = false)
    {
        /// <summary>The first color is the one on its way to a new background color.</summary>
        public bool Eased { get; init; }
        /// <summary>Where the light on liquid glass comes from. It turns a little while the glass moves.</summary>
        public float Light { get; init; } = Glass.Light;
    }

    /// <summary>Windows' "Transparency effects" are off, so nothing shines through anything.</summary>
    public static bool Plain { get; set; }
    /// <summary>Windows is asked for more contrast.</summary>
    public static bool Contrast { get; set; }
    /// <summary>How much larger it will be drawn, while something is only being recorded. The canvas can't tell then.</summary>
    [field: ThreadStatic] public static float Recorded { get => field == 0 ? 1 : field; set; }

    /// <summary>What is really painted, for what was chosen.</summary>
    public static int Real(int surface, object? behind) => surface is 2 or 3 && (Plain || behind is not Behind) ? 1 : Math.Clamp(surface, 0, Names.Length - 1);
    public static bool IsGlass(int surface) => surface is 2 or 3;

    /// <summary>How strong second lines have to be on it: 0.62, or 0.82 on glass.</summary>
    public static double SecondLine(int surface, int gradient = -1) => surface is 2 or 3 || surface == 4 && gradient == OatmealGradient ? 0.82 : Contrast ? 0.8 : 0.62;
    /// <summary>How dark the soft shadow of the text on it is. Only liquid glass is clear enough to need one.</summary>
    public static double TextShade(int surface, int gradient = -1) => surface == 3 ? 0.75 : surface == 4 && gradient == OatmealGradient ? 0.7 : 0;
    /// <summary>Where the light comes from while nothing moves.</summary>
    public const float Daylight = Glass.Light;
    /// <summary>What moves like a drop. Everything else keeps the calm movement.</summary>
    public static bool Flows(int surface) => surface == 3;

    /// <summary>Fills a shape, with its rim. The canvas is in points. The shadow is up to whoever calls.</summary>
    public static void Fill(SKCanvas g, SKPath shape, Paint how)
    {
        int real = Real(how.Surface, how.Behind);
        byte alpha = (byte)(255 * Math.Clamp(how.Alpha, 0, 1));
        var bounds = shape.Bounds;
        if (alpha == 0 || bounds.Width < 1 || bounds.Height < 1) return;
        if (real == 0)
        {
            using var ink = new SKPaint { Color = (how.Eased && how.First.Alpha > 0 ? how.First : how.Settings.Backing).WithAlpha(alpha), IsAntialias = true };
            g.DrawPath(shape, ink);
        }
        else Soft(g, shape, bounds, how, real, alpha);
        // Where there can be no glass, the chosen color and tint still show.
        if (real == 1 && IsGlass(how.Surface))
        {
            using var ink = new SKPaint { Color = Instead(how).WithAlpha((byte)(Instead(how).Alpha * alpha / 255)), IsAntialias = true };
            g.DrawPath(shape, ink);
        }
        if (real == 3 && !Contrast) Sheen(g, shape, bounds, how);
        Rim(g, shape, bounds, how, real);
    }

    /// <summary>What lies over the plain surface where glass was asked for and can't be had.</summary>
    static SKColor Instead(Paint how)
    {
        var s = how.Settings;
        float tint = TintFor(how.Surface, s) / 100f;
        if (s.GlassColor is >= 1 and <= Look.Own)
        {
            var c = s.GlassColor == Look.Own ? new SKColor(0xFF000000 | (uint)(s.GlassOwn & 0xFFFFFF)) : Look.Colour(s.GlassColor);
            return new((byte)(c.Red * 0.72f), (byte)(c.Green * 0.72f), (byte)(c.Blue * 0.72f), (byte)(255 * (0.45f + 0.45f * tint)));
        }
        // Without a color: lighter with little tint, black with all of it.
        return tint < 0.45f ? SKColors.White.WithAlpha((byte)(40 * (1 - tint / 0.45f))) : SKColors.Black.WithAlpha((byte)(255 * (tint - 0.45f) / 0.55f * 0.85f));
    }

    /// <summary>The colour someone chose for their glass, or nothing for clear glass.</summary>
    static SKColorFilter? Coloured(Settings s)
    {
        if (s.GlassColor is < 1 or > Look.Own) return null;
        var c = s.GlassColor == Look.Own ? new SKColor(0xFF000000 | (uint)(s.GlassOwn & 0xFFFFFF)) : Look.Colour(s.GlassColor);
        // Darker than the colour itself, so that white stays readable on it.
        return SKColorFilter.CreateBlendMode(new SKColor((byte)(c.Red * 0.72f), (byte)(c.Green * 0.72f), (byte)(c.Blue * 0.72f), 105), SKBlendMode.SrcATop);
    }

    /// <summary>
    /// The thickness of liquid glass: light that stays in it along its edge. Over a plain wallpaper there is nothing to bend,
    /// and without this it would look frosted there.
    /// </summary>
    static void Sheen(SKCanvas g, SKPath shape, SKRect at, Paint how)
    {
        float x = MathF.Cos(how.Light), y = MathF.Sin(how.Light), reach = MathF.Abs(x) * at.Width / 2 + MathF.Abs(y) * at.Height / 2;
        var colours = new SKColor[5];
        for (int i = 0; i < 5; i++) { float along = MathF.Abs(i / 2f - 1); colours[i] = SKColors.White.WithAlpha((byte)(255 * Math.Clamp((0.05 + 0.25 * along * along) * how.Alpha, 0, 1))); }
        using var light = Strand.Along(new(at.MidX - x * reach, at.MidY - y * reach), new(at.MidX + x * reach, at.MidY + y * reach), colours);
        float wide = Math.Min(9, at.Height * 0.22f);
        using var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, wide / 3);
        using var from = how.OpenTop ? FromBelow(light, at) : null;
        using var ink = new SKPaint { Shader = from ?? light, IsAntialias = true, IsStroke = true, StrokeWidth = wide, MaskFilter = soft };
        g.Save();
        g.ClipPath(shape, SKClipOperation.Intersect, true);
        g.DrawPath(shape, ink);
        g.Restore();
    }

    /// <summary>Nothing where a shape grows out of the edge of the screen: the light on it comes in softly on the way down.</summary>
    static SKShader FromBelow(SKShader light, SKRect at)
    {
        float from = at.Top + Math.Min(8, at.Height * 0.2f), to = at.Top + Math.Clamp(at.Height * 0.6f, 16, 56);
        using var fades = SKShader.CreateLinearGradient(new(0, from), new(0, to), [SKColors.Black.WithAlpha(0), SKColors.Black], SKShaderTileMode.Clamp);
        return SKShader.CreateCompose(fades, light, SKBlendMode.SrcIn);
    }

    static void Rim(SKCanvas g, SKPath shape, SKRect at, Paint how, int real)
    {
        SKColor Of(double x) => new SKColor(244, 244, 246).WithAlpha((byte)(255 * Math.Clamp(x * how.Alpha, 0, 1)));
        SKShader light;
        if (real == 3 && !Contrast)
        {
            // A line of light, brightest at the corner towards the light and at the opposite one.
            float x = MathF.Cos(how.Light), y = MathF.Sin(how.Light), reach = MathF.Abs(x) * at.Width / 2 + MathF.Abs(y) * at.Height / 2;
            var colours = new SKColor[9];
            for (int i = 0; i < 9; i++) { float along = MathF.Abs(i / 4f - 1); colours[i] = Of(0.36 + 0.40 * along * MathF.Sqrt(along)); }
            light = Strand.Along(new(at.MidX - x * reach, at.MidY - y * reach), new(at.MidX + x * reach, at.MidY + y * reach), colours);
            if (how.OpenTop)
            {
                using var one = light;
                light = FromBelow(one, at);
            }
        }
        else
        {
            double most = Contrast ? 0.6 : real switch { 0 => 0.10, 1 => 0.14, 2 => 0.26, _ => 0.42 };
            SKColor[] colours = real == 2 ? how.OpenTop ? [Of(0), Of(most * 0.55), Of(most * 0.8)] : [Of(most), Of(most * 0.65), Of(most * 0.46)]
                : how.OpenTop ? [Of(0), Of(most * 0.45), Of(most)] : [Of(most * 0.85), Of(most * 0.4), Of(most * 0.6)];
            light = Strand.Along(new(0, at.Top), new(0, at.Bottom), colours, [0, how.OpenTop ? real == 2 ? 0.3f : 0.6f : 0.5f, 1]);
        }
        using var line = new SKPaint { Shader = light, IsAntialias = true, IsStroke = true, StrokeWidth = real == 3 ? 1.15f : 1 };
        g.DrawPath(shape, line);
        light.Dispose();
    }

    // ---- several that flow together ----

    /// <summary>One of them: its body, the place of its middle beside that of the first, and its corners.</summary>
    public readonly record struct Piece(SKPath Shape, float Wide, float X, float Round);

    /// <summary>
    /// Fills several shapes of liquid glass that are near each other as one, so that they let go of each other like drops,
    /// with the shadow around them all. (0, 0) is in the middle of the first one's upper edge.
    /// </summary>
    /// <param name="melt">How near they have to be to flow together, in points.</param>
    /// <param name="shadow">How strong the shadow is, from 0 to 1.</param>
    public static void Drops(SKCanvas g, Piece[] all, float melt, Paint how, double shadow = 0)
    {
        var bounds = all[0].Shape.Bounds;
        var m = g.TotalMatrix;
        float dots = Math.Max(0.1f, Large(m) * Recorded), wide = all[0].Wide, low = bounds.Bottom, from = bounds.Left, to = bounds.Right;
        foreach (var p in all) { var b = p.Shape.Bounds; from = Math.Min(from, b.Left + p.X); to = Math.Max(to, b.Right + p.X); low = Math.Max(low, b.Bottom); }
        // What flows together bulges out a little further than each of them.
        from -= 1; to += 1; low += melt * 0.25f + 1;
        float x = MathF.Ceiling(-from * dots) + 1, y = 0;
        var mid = m.MapPoint(new(0, 0));
        bool sharp = m.SkewX == 0 && Recorded == 1;
        if (sharp) (x, y) = (x + mid.X - MathF.Floor(mid.X), y + mid.Y - MathF.Floor(mid.Y));
        (x, y) = (MathF.Round(x * 16) / 16, MathF.Round(y * 16) / 16);
        int pw = (int)MathF.Ceiling(x + to * dots) + 1, ph = (int)MathF.Ceiling(y + low * dots) + 1;
        var cuts = new Glass.Cut[all.Length];
        var more = new HashCode();
        for (int i = 0; i < all.Length; i++)
        {
            var b = all[i].Shape.Bounds;
            cuts[i] = new(all[i].Wide, b.Height, Math.Max(0, (b.Width - all[i].Wide) / 2), Math.Min(how.RoundTop, b.Height / 2), Math.Min(all[i].Round, Math.Min(all[i].Wide, b.Height) / 2), how.OpenTop, 0, all[i].X);
            more.Add(cuts[i]);
        }
        more.Add(melt); more.Add(how.Light); more.Add(Contrast);
        var key = new Key(3, cuts[0], pw, ph, x, y, dots, how.Box.Left, how.Box.Top, (Behind)how.Behind!, more.ToHashCode(), 1 + all.Length, LiquidTint);
        byte alpha = (byte)(255 * Math.Clamp(how.Alpha, 0, 1));
        lock (All)
        {
            var kept = Keep(key, pw * ph, () =>
            {
                for (int i = 0; i < cuts.Length; i++) cuts[i] = cuts[i] with { Full = Fullness(all[i].Shape, all[i].Shape.Bounds, cuts[i]) };
                return Glass.Liquid(cuts, melt, pw, ph, dots, new(x, y), key.Behind!, new(how.Box.MidX, how.Box.Top), Glass.Kept(key.Dark), true, how.Light, Contrast ? 1.5f : 1);
            });
            var where = SKRect.Create(-x / dots, -y / dots, pw / dots, ph / dots);
            if (shadow > 0.004)
            {
                using var soft = SKImageFilter.CreateBlur(DropBlur, DropBlur);
                using var black = SKColorFilter.CreateBlendMode(SKColors.Black.WithAlpha((byte)(255 * DropDark * shadow)), SKBlendMode.SrcIn);
                using var ink = new SKPaint { ImageFilter = soft, ColorFilter = black };
                g.DrawImage(kept, SKRect.Create(where.Left, where.Top + DropDown, where.Width, where.Height), new SKSamplingOptions(SKFilterMode.Linear), ink);
            }
            using var coloured = Coloured(how.Settings);
            using var paint = new SKPaint { Color = SKColors.White.WithAlpha(alpha), ColorFilter = coloured };
            g.DrawImage(kept, where, new SKSamplingOptions(sharp ? SKFilterMode.Nearest : SKFilterMode.Linear), paint);
        }
    }

    /// <summary>The shadow around a shape, never below it. Blurred with few dots, as it's soft anyway, which is much quicker.</summary>
    public static void Shade(SKCanvas g, SKPath shape, int surface, double alpha = 1, bool cut = true)
    {
        var (down, blur, dark) = Flows(surface) ? (DropDown, DropBlur, DropDark) : (8f, 9f, 0.5f);
        if (alpha < 0.01) return;
        var at = shape.Bounds;
        at.Inflate(3 * blur, 3 * blur);
        float full = Math.Max(0.1f, Large(g.TotalMatrix) * Recorded), dots = Math.Min(full, 3 / blur);
        using var small = SKSurface.Create(new SKImageInfo((int)MathF.Ceiling(at.Width * dots) + 1, (int)MathF.Ceiling(at.Height * dots) + 1, SKColorType.Bgra8888, SKAlphaType.Premul));
        small.Canvas.Scale(dots);
        small.Canvas.Translate(-at.Left, -at.Top);
        using (var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true })
        using (var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, blur)) { ink.MaskFilter = soft; small.Canvas.DrawPath(shape, ink); }
        using var made = small.Snapshot();
        using var paint = new SKPaint { Color = SKColors.Black.WithAlpha((byte)(255 * dark * Math.Clamp(alpha, 0, 1))) };
        g.Save();
        if (cut) g.ClipPath(shape, SKClipOperation.Difference, true);
        g.DrawImage(made, SKRect.Create(at.Left, at.Top + down, made.Width / dots, made.Height / dots), new SKSamplingOptions(SKFilterMode.Linear), paint);
        g.Restore();
    }

    /// <summary>The shadow of liquid glass: how far down, how soft, and how dark.</summary>
    public const float DropDown = 6, DropBlur = 12, DropDark = 0.25f;

    /// <summary>How many dots a point has with this.</summary>
    internal static float Large(SKMatrix m) => MathF.Sqrt(Math.Abs(m.ScaleX * m.ScaleY - m.SkewX * m.SkewY));

    // ---- everything that isn't one plain colour ----

    readonly record struct Key(int Surface, Glass.Cut Cut, int W, int H, float X, float Y, float Dots, float BoxX, float BoxY, Behind? Behind, long Colours, long More, int Dark);
    sealed class Kept { public required SKImage Picture; public long Used; public int Size; }
    static readonly Dictionary<Key, Kept> All = [];
    static long _turn;
    const int Most = 2_500_000; // dots, which is 10 MB

    static void Soft(SKCanvas g, SKPath shape, SKRect bounds, Paint how, int real, byte alpha)
    {
        var m = g.TotalMatrix;
        float full = Math.Max(0.1f, Large(m) * Recorded), dots = how.Moving ? Math.Max(Math.Min(1, full), full / 2) : full;
        float w = how.Box.Width, h = bounds.Height, flare = Math.Max(0, (bounds.Width - w) / 2);
        // On the dots of the screen, so that the light on the edge stays sharp.
        var mid = m.MapPoint(new(bounds.MidX, bounds.Top));
        float x = MathF.Ceiling((w / 2 + flare) * dots) + 1, y = 1;
        bool sharp = dots == full && m.SkewX == 0 && Recorded == 1;
        if (sharp) (x, y) = (x + mid.X - MathF.Floor(mid.X), y + mid.Y - MathF.Floor(mid.Y));
        (x, y) = (MathF.Round(x * 16) / 16, MathF.Round(y * 16) / 16);
        int pw = (int)MathF.Ceiling(x + (w / 2 + flare) * dots) + 1, ph = (int)MathF.Ceiling(y + h * dots) + 1;
        var s = how.Settings;
        bool glass = IsGlass(real);
        long Pack(SKColor a, SKColor b) => (long)(uint)a << 32 | (uint)b;
        var cut = new Glass.Cut(w, h, flare, Math.Min(how.RoundTop, Math.Min(w, h) / 2), Math.Min(how.RoundBottom, Math.Min(w, h) / 2), how.OpenTop, 0);
        var key = new Key(real, cut, pw, ph, x, y, dots, glass ? how.Box.Left : 0, glass ? how.Box.Top : 0, glass ? (Behind)how.Behind! : null,
            real == 4 && s.Gradient == WallGradient && s.WallTones is [var t0, var t1, var t2] ? (long)t0 << 40 ^ (long)t1 << 20 ^ (uint)t2 :
            real == 4 && s.Gradient == OwnGradient ? (long)s.GradientA << 32 | (uint)s.GradientB : real == 5 ? Pack(how.First, how.Second) : real == YourWallpaper ? (long)WallpaperTurn << 48 ^ s.WallTones.Sum(t => (long)t) : 0, real == 4 ? s.Gradient : real == 2 ? s.Back >= Look.Backs.Length ? (long)0x1000000 + s.BackOwn : s.Back : 0, glass ? TintFor(real, s) : 0);
        lock (All)
        {
            var kept = Keep(key, pw * ph, () => Made(real, real == 3 ? cut with { Full = Fullness(shape, bounds, cut) } : cut, key, how, pw, ph, dots, new(x, y)));
            var where = SKMatrix.CreateScaleTranslation(1 / dots, 1 / dots, bounds.MidX - x / dots, bounds.Top - y / dots);
            using var shader = kept.ToShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, new SKSamplingOptions(sharp ? SKFilterMode.Nearest : SKFilterMode.Linear), where);
            using var coloured = glass ? Coloured(s) : null;
            using var ink = new SKPaint { Shader = shader, Color = SKColors.White.WithAlpha(alpha), IsAntialias = true, ColorFilter = coloured };
            g.DrawPath(shape, ink);
        }
    }

    /// <summary>The picture for this, made only if there is none yet.</summary>
    static SKImage Keep(Key key, int size, Func<SKImage> make)
    {
        if (!All.TryGetValue(key, out var kept))
        {
            Renders++;
            All[key] = kept = new() { Picture = make(), Size = size };
            // While it moves each one is only for one frame.
            for (int room = All.Values.Sum(k => k.Size); room > Most && All.Count > 1;)
            {
                var old = All.Where(k => k.Value != kept).MinBy(k => k.Value.Used);
                room -= old.Value.Size;
                All.Remove(old.Key);
                old.Value.Picture.Dispose();
            }
        }
        kept.Used = ++_turn;
        return kept.Picture;
    }
    /// <summary>How many pictures were made so far. At rest there may be no more of them.</summary>
    internal static int Renders { get; private set; }

    /// <summary>What is behind has changed, so nothing made from the last one is needed any more.</summary>
    internal static void Forget(Behind of)
    {
        lock (All) foreach (var k in All.Keys.Where(k => k.Behind == of).ToArray()) { All[k].Picture.Dispose(); All.Remove(k); }
    }

    /// <summary>How full the corners at the bottom are, measured on the shape itself: 2 is a circle, more is softer.</summary>
    static float Fullness(SKPath shape, SKRect at, Glass.Cut cut)
    {
        float r = cut.Bottom, x = at.MidX + cut.W / 2;
        if (r < 2) return 2;
        float near = 0.05f, far = 0.5f;
        for (int i = 0; i < 9; i++) { float k = (near + far) / 2; if (shape.Contains(x - k * r, at.Bottom - k * r)) far = k; else near = k; }
        return Math.Clamp(MathF.Log(0.5f) / MathF.Log(1 - far), 1.6f, 4);
    }

    static SKImage Made(int real, Glass.Cut cut, Key key, Paint how, int w, int h, float dots, SKPoint at0)
    {
        float dark = 1 - 0.7f * key.Dark / 100;
        var at = new SKPoint(how.Box.MidX, how.Box.Top);
        var back = key.Behind;
        if (real == 3) return Glass.Liquid([cut], 0, w, h, dots, at0, back!, at, Glass.Kept(key.Dark), false);
        Glass.Colour colour = real switch
        {
            1 => Between(new(0x17, 0x18, 0x1B), new(0x23, 0x25, 0x29), cut.H),
            // Another background colour that was chosen before is in the glass now.
            2 => Glass.Frosted(back!, at, how.Settings.Back > 0 ? how.Settings.Backing : default, dark),
            4 when how.Settings.Gradient == OatmealGradient => Oatmeal(cut),
            4 => Lights(cut, Preset(how.Settings)),
            YourWallpaper => OfWallpaper(cut, how.Settings),
            _ => Lights(cut, FromColours(how.First, how.Second))
        };
        // The grain of frosted glass is fine enough to be seen, and only as fine as that where there are dots enough.
        return Glass.Soft(cut, w, h, dots, at0, colour, real == 2 ? how.Moving ? 1.4f : 2.2f : 1.2f);
    }

    static Glass.Colour Between(SKColor a, SKColor b, float h) => (float x, float y, out float r, out float g, out float bl) =>
    {
        float k = Math.Clamp(y / h, 0, 1);
        r = a.Red + (b.Red - a.Red) * k; g = a.Green + (b.Green - a.Green) * k; bl = a.Blue + (b.Blue - a.Blue) * k;
    };

    // ---- lights from below ----

    /// <summary>A soft light: its colour, how strong, how large and where, each as a part of the shape.</summary>
    readonly record struct Light(SKColor Colour, float Strong, float Wide, float High, float X, float Y, float End);
    readonly record struct Scene(SKColor Top, SKColor Low, Light[] Lights);

    static Light[] Three(uint left, uint right, uint mid) =>
        [new(new(0xFF000000 | left), 0.8f, 0.9f, 1.2f, 0.12f, 1.1f, 0.6f), new(new(0xFF000000 | right), 0.73f, 0.8f, 1.1f, 0.9f, 1.15f, 0.58f), new(new(0xFF000000 | mid), 0.67f, 0.7f, 0.8f, 0.55f, 1.3f, 0.6f)];

    static Scene Preset(Settings s) => s.Gradient switch
    {
        1 => new(new(10, 5, 6), new(24, 12, 14), Three(0xFF6A3D, 0xFFB45C, 0xFF5F8F)),
        2 => new(new(3, 6, 12), new(7, 18, 32), Three(0x1E5BFF, 0x17B8C4, 0x5FA2FF)),
        3 => new(new(4, 8, 6), new(9, 20, 15), Three(0x1F9D63, 0x9DBB45, 0x1C8C86)),
        4 => new(new(8, 9, 11), new(18, 19, 23), Three(0x7D8598, 0xAEB4C2, 0x646B7C)),
        // The picture's own three colours, as strong as those of Dusk.
        WallGradient when s.WallTones is [var left, var right, var mid] => new(new(5, 5, 9), new(12, 11, 20), Three((uint)left & 0xFFFFFF, (uint)right & 0xFFFFFF, (uint)mid & 0xFFFFFF)),
        OwnGradient => new(new(5, 5, 9), new(12, 11, 20), Three((uint)s.GradientA & 0xFFFFFF, (uint)s.GradientB & 0xFFFFFF, Halfway(s.GradientA, s.GradientB))),
        _ => new(new(5, 5, 9), new(12, 11, 22), Three(0x5B3DF5, 0xFF5FA2, 0x27C7FF))
    };
    static uint Halfway(int a, int b) => (uint)(((a & 0xFEFEFE) >> 1) + ((b & 0xFEFEFE) >> 1));

    static Scene FromColours(SKColor a, SKColor b)
    {
        if (a.Alpha == 0) (a, b) = (new(0x5B, 0x3D, 0xF5), new(0xFF, 0x5F, 0xA2));
        static SKColor Trace(SKColor c, float k) => new((byte)(4 + c.Red * k), (byte)(4 + c.Green * k), (byte)(4 + c.Blue * k));
        return new(Trace(a, 0.015f), Trace(a, 0.06f), [new(a, 0.8f, 1.1f, 1.3f, 0.08f, 1, 0.58f), new(b, 0.73f, 0.9f, 1.2f, 0.95f, 1.1f, 0.6f)]);
    }

    static Glass.Colour Lights(Glass.Cut cut, Scene of)
    {
        float w = cut.W, h = cut.H, rim = Math.Min(20, h * 0.24f);
        return (float x, float y, out float r, out float g, out float b) =>
        {
            float u = x / w + 0.5f, v = Math.Clamp(y / h, 0, 1);
            r = of.Top.Red + (of.Low.Red - of.Top.Red) * v; g = of.Top.Green + (of.Low.Green - of.Top.Green) * v; b = of.Top.Blue + (of.Low.Blue - of.Top.Blue) * v;
            for (int i = of.Lights.Length - 1; i >= 0; i--)
            {
                ref readonly var l = ref of.Lights[i];
                float dx = (u - l.X) / l.Wide, dy = (v - l.Y) / l.High, near = Math.Clamp(1 - MathF.Sqrt(dx * dx + dy * dy) / l.End, 0, 1);
                float a = l.Strong * near * Math.Min(1, 0.5f + near * 2.5f); // no edge where it ends
                r += (l.Colour.Red - r) * a; g += (l.Colour.Green - g) * a; b += (l.Colour.Blue - b) * a;
            }
            // It may shine along the lower edge, where there is never any text.
            float edge = Math.Clamp((y - h) / rim + 1, 0, 1), gain = Glass.Dimmed(r, g, b, Glass.Brightest * (0.97f + 1.3f * edge * edge));
            r *= gain; g *= gain; b *= gain;
        };
    }

    // ---- oatmeal ----

    const int OatmealGradient = 5;

    /// <summary>
    /// The three colours that were asked for, exactly, and nothing laid over them: charcoal #3a3732 at the upper left, taupe
    /// #a89a8c in the middle, oatmeal #e6d8c8 at the lower right. The same as on the Mac.
    /// </summary>
    static Glass.Colour Oatmeal(Glass.Cut cut)
    {
        float w = cut.W, h = cut.H;
        (float R, float G, float B) charcoal = (0x3A, 0x37, 0x32), taupe = (0xA8, 0x9A, 0x8C), oat = (0xE6, 0xD8, 0xC8);
        return (float x, float y, out float r, out float g, out float b) =>
        {
            float along = (Math.Clamp(x / w + 0.5f, 0, 1) + Math.Clamp(y / h, 0, 1)) / 2;
            var (from, to, k) = along < 0.5f ? (charcoal, taupe, along * 2) : (taupe, oat, along * 2 - 1);
            r = from.R + (to.R - from.R) * k; g = from.G + (to.G - from.G) * k; b = from.B + (to.B - from.B) * k;
        };
    }

    // ---- your wallpaper ----

    /// <summary>The picture on the desktop, filling the shape from its middle, a little out of focus and never too bright for white text.</summary>
    static Glass.Colour OfWallpaper(Glass.Cut cut, Settings s)
    {
        if (Wallpaper is not { } picture) return Lights(cut, Preset(new Settings { Gradient = WallGradient, WallTones = s.WallTones }));
        if (_soft == null)
        {
            int sw = Math.Min(360, picture.Width), sh = Math.Max(2, sw * picture.Height / picture.Width);
            _soft = new SKBitmap(new SKImageInfo(sw, sh, SKColorType.Bgra8888, SKAlphaType.Opaque));
            using var c = new SKCanvas(_soft);
            using var blur = SKImageFilter.CreateBlur(5, 5, SKShaderTileMode.Clamp);
            using var p = new SKPaint { ImageFilter = blur };
            c.DrawImage(picture, new SKRect(0, 0, sw, sh), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), p);
        }
        var of = _soft;
        float w = cut.W, h = cut.H, rim = Math.Min(20, h * 0.24f);
        // Never less than 420 points of it across, so that a small notch still shows a picture and not a few dots.
        float per = Math.Max(Math.Max(w, 420) / of.Width, h / of.Height);
        return (float x, float y, out float r, out float g, out float b) =>
        {
            float px = Math.Clamp(of.Width / 2f + x / per, 0, of.Width - 1.001f), py = Math.Clamp(of.Height / 2f + (y - h / 2) / per, 0, of.Height - 1.001f);
            int x0 = (int)px, y0 = (int)py;
            float fx = px - x0, fy = py - y0;
            SKColor a = of.GetPixel(x0, y0), c = of.GetPixel(x0 + 1, y0), d = of.GetPixel(x0, y0 + 1), e = of.GetPixel(x0 + 1, y0 + 1);
            float Mix(byte one, byte two, byte three, byte four) => (one + (two - one) * fx) * (1 - fy) + (three + (four - three) * fx) * fy;
            r = Mix(a.Red, c.Red, d.Red, e.Red); g = Mix(a.Green, c.Green, d.Green, e.Green); b = Mix(a.Blue, c.Blue, d.Blue, e.Blue);
            float edge = Math.Clamp((y - h) / rim + 1, 0, 1), gain = Glass.Dimmed(r, g, b, Glass.Brightest * (0.97f + 1.3f * edge * edge));
            r *= gain; g *= gain; b *= gain;
        };
    }

    // ---- the colours of a cover or a wallpaper ----

    /// <summary>The two strongest colours of a picture, different from each other, and light enough to shine.</summary>
    public static (SKColor First, SKColor Second) Strongest(SKImage picture)
    {
        const int side = 32, hues = 24;
        using var small = new SKBitmap(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using (var c = new SKCanvas(small)) c.DrawImage(picture, new SKRect(0, 0, side, side), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        var weight = new double[hues];
        var sum = new (double R, double G, double B)[hues];
        double grey = 0, all = 0;
        foreach (var p in small.Pixels)
        {
            p.ToHsv(out float h, out float s, out float v);
            double k = Math.Pow(s / 100, 1.5) * (v / 100);
            int at = (int)(h / 360 * hues) % hues;
            weight[at] += k; sum[at] = (sum[at].R + p.Red * k, sum[at].G + p.Green * k, sum[at].B + p.Blue * k);
            grey += v / 100; all += k;
        }
        if (all < 0.03 * side * side) { byte l = (byte)(110 + 90 * grey / (side * side)); return (new(l, l, (byte)Math.Min(255, l + 8)), new((byte)(l * 0.65), (byte)(l * 0.66), (byte)(l * 0.72))); }
        // Neighbours count too, so one colour isn't cut in two.
        double Near(int i) => weight[i] + 0.5 * (weight[(i + 1) % hues] + weight[(i + hues - 1) % hues]);
        int one = Enumerable.Range(0, hues).MaxBy(Near), two = Enumerable.Range(0, hues).Where(i => Math.Min((i - one + hues) % hues, (one - i + hues) % hues) >= 3).MaxBy(Near);
        SKColor Of(int i, float turned)
        {
            var (r, g, b) = sum[i];
            double w = Math.Max(weight[i], 1e-9);
            new SKColor((byte)(r / w), (byte)(g / w), (byte)(b / w)).ToHsv(out float h, out float s, out float v);
            return SKColor.FromHsv((h + turned + 360) % 360, Math.Clamp(s * 1.05f, 0, 100), Math.Clamp(v, 72, 96));
        }
        // With only one colour in it, the second is close to that.
        return Near(two) < 0.06 * Near(one) ? (Of(one, 0), Of(one, 28)) : (Of(one, 0), Of(two, 0));
    }
}
