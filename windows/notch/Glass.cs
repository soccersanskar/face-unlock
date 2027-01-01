using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// What is behind a piece of glass, prepared once for as long as it stays the same: hardly softened at one dot per point
/// for what is seen through it, and very soft in cells, so small that it costs nothing.
/// </summary>
public sealed unsafe class Behind : IDisposable
{
    /// <summary>How many points one cell of the soft one covers.</summary>
    internal const float Cell = 8;
    readonly SKBitmap _plain;
    SKBitmap? _sharp;
    float[]? _soft;
    internal readonly float Dots;          // of the kept picture for each point, one at most
    internal readonly int Across, Down;    // cells
    /// <summary>Dots of the picture it was made from for each point.</summary>
    public float Scale { get; }
    /// <summary>Its size in points.</summary>
    public SKSize Size { get; }
    /// <summary>Where its upper left corner is on the desktop, in dots. For whoever took it from there.</summary>
    public SKPoint At { get; init; }

    /// <param name="picture">Only the part around the glass, about 24 points more on each side.</param>
    /// <param name="scale">Dots for each point.</param>
    public Behind(SKImage picture, float scale)
    {
        Scale = scale;
        Size = new(picture.Width / scale, picture.Height / scale);
        // The light blur leaves nothing finer than a point, so more dots than that would only take time.
        Dots = Math.Min(1, scale);
        _plain = Make(Math.Max(2, (int)MathF.Round(Size.Width * Dots)), Math.Max(2, (int)MathF.Round(Size.Height * Dots)));
        // Never to less than half at once, so that no dot is left out.
        SKImage from = picture;
        for (; from.Width > 2 * _plain.Width + 2;)
        {
            using var half = Make((from.Width + 1) / 2, (from.Height + 1) / 2);
            using (var c = new SKCanvas(half)) c.DrawImage(from, new SKRect(0, 0, half.Width, half.Height), new SKSamplingOptions(SKFilterMode.Linear));
            if (from != picture) from.Dispose();
            half.SetImmutable();
            from = SKImage.FromBitmap(half);
        }
        using (var c = new SKCanvas(_plain)) c.DrawImage(from, new SKRect(0, 0, _plain.Width, _plain.Height), new SKSamplingOptions(Dots < scale ? SKFilterMode.Linear : SKFilterMode.Nearest));
        if (from != picture) from.Dispose();
        _plain.SetImmutable();
        (Across, Down) = ((int)MathF.Ceiling(Size.Width / Cell), (int)MathF.Ceiling(Size.Height / Cell));
    }

    static SKBitmap Make(int w, int h) => new(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));

    /// <summary>Does what this surface needs, so that it can be done away from the window's thread.</summary>
    public Behind Ready(int surface)
    {
        lock (_plain) { _ = Soft; if (surface != 2) _ = Sharp; }
        return this;
    }

    /// <summary>How far what is seen through liquid glass is out of focus, in points. Shapes and colours come through, writing
    /// doesn't: less than this, and the words behind fight with those on the glass; more, and it looks fogged, which was asked away.</summary>
    const float Haze = 2f;
    internal SKBitmap Plain => _plain;
    internal SKBitmap Sharp
    {
        get
        {
            if (_sharp != null) return _sharp;
            var made = Make(_plain.Width, _plain.Height);
            using (var c = new SKCanvas(made))
            using (var blur = SKImageFilter.CreateBlur(Haze * Dots, Haze * Dots, SKShaderTileMode.Clamp))
            using (var p = new SKPaint { ImageFilter = blur })
                c.DrawBitmap(_plain, 0, 0, p);
            return _sharp = made;
        }
    }
    internal float[] Soft => _soft ??= Blurred(18);

    float[]? _cells;
    /// <summary>The average of every cell, red, green and blue one after another, then blurred this many points wide.</summary>
    float[] Blurred(float wide)
    {
        if (_cells == null)
        {
            var sum = new float[Across * Down * 3];
            var count = new int[Across * Down];
            uint* p = (uint*)_plain.GetPixels();
            int w = _plain.Width, h = _plain.Height, stride = _plain.RowBytes / 4;
            float per = 1 / (Cell * Dots);
            for (int y = 0; y < h; y++)
            {
                int row = Math.Min((int)(y * per), Down - 1) * Across;
                for (int x = 0; x < w;)
                {
                    int cell = Math.Min((int)(x * per), Across - 1), end = cell == Across - 1 ? w : Math.Min(w, (int)MathF.Ceiling((cell + 1) / per)), from = x;
                    uint r = 0, g = 0, b = 0;
                    for (; x < end; x++) { uint c = p[y * stride + x]; r += c >> 16 & 255; g += c >> 8 & 255; b += c & 255; }
                    if (x == from) x++;
                    int at = (row + cell) * 3;
                    sum[at] += r; sum[at + 1] += g; sum[at + 2] += b; count[row + cell] += end - from;
                }
            }
            for (int i = 0; i < count.Length; i++) for (int k = 0; k < 3; k++) sum[i * 3 + k] /= Math.Max(1, count[i]);
            _cells = sum;
        }
        float sigma = wide / Cell;
        int reach = (int)MathF.Ceiling(sigma * 2.6f);
        var weight = new float[2 * reach + 1];
        for (int i = -reach; i <= reach; i++) weight[i + reach] = MathF.Exp(-i * i / (2 * sigma * sigma));
        float all = weight.Sum();
        for (int i = 0; i < weight.Length; i++) weight[i] /= all;
        return Once(Once(_cells, Across, Down, 1, Across), Down, Across, Across, 1);

        // Along one way. What is past the edge is like the edge.
        float[] Once(float[] of, int length, int lines, int step, int next)
        {
            var made = new float[of.Length];
            for (int l = 0; l < lines; l++)
                for (int i = 0; i < length; i++)
                {
                    float r = 0, g = 0, b = 0;
                    for (int k = -reach; k <= reach; k++)
                    {
                        int at = (l * next + Math.Clamp(i + k, 0, length - 1) * step) * 3;
                        float w = weight[k + reach];
                        r += of[at] * w; g += of[at + 1] * w; b += of[at + 2] * w;
                    }
                    int to = (l * next + i * step) * 3;
                    (made[to], made[to + 1], made[to + 2]) = (r, g, b);
                }
            return made;
        }
    }

    /// <summary>The colour of a point in the soft one.</summary>
    internal void Pick(float[] of, float x, float y, out float r, out float g, out float b)
    {
        x = Math.Clamp(x / Cell - 0.5f, 0, Across - 1); y = Math.Clamp(y / Cell - 0.5f, 0, Down - 1);
        int x0 = (int)x, y0 = (int)y, right = x0 + 1 < Across ? 3 : 0, down = y0 + 1 < Down ? Across * 3 : 0, at = (y0 * Across + x0) * 3;
        float fx = x - x0, fy = y - y0, a = (1 - fx) * (1 - fy), c = fx * (1 - fy), d = (1 - fx) * fy, e = fx * fy;
        r = of[at] * a + of[at + right] * c + of[at + down] * d + of[at + right + down] * e;
        g = of[at + 1] * a + of[at + right + 1] * c + of[at + down + 1] * d + of[at + right + down + 1] * e;
        b = of[at + 2] * a + of[at + right + 2] * c + of[at + down + 2] * d + of[at + right + down + 2] * e;
    }

    public void Dispose() { Surfaces.Forget(this); lock (_plain) { _plain.Dispose(); _sharp?.Dispose(); } }
}

/// <summary>
/// Our own glass, worked out on the processor, with the numbers of Apple's clear glass (measured on a recording of iOS 26).
/// Liquid: only the outer 20 points bend what is behind, the middle is clear, and it darkens itself where it's bright behind,
/// so that white can be read on it. Frosted: soft, milky and even, and nothing bends. Lengths are in points.
/// </summary>
static unsafe class Glass
{
    /// <summary>How wide the bent edge is, and how much further inside the very edge takes its picture from.</summary>
    public const float Band = 20, Bend = 40;
    /// <summary>The brightest any surface may get, from 0 to 1. At that, second lines still have a contrast of 4.5 to 1, also on a card.</summary>
    public const float Brightest = 0.205f;
    /// <summary>The same for the glasses, whose second lines are stronger, from 0 to 255.</summary>
    public const float Cap = 85;
    const float Lift = 9, Colourful = 1.28f, Area = 56, Split = 0.025f;
    /// <summary>Where the light comes from: the upper left. It turns a little while the glass moves.</summary>
    public const float Light = -2.36f;

    // How far each depth of the edge reaches inwards, 1 at the rim and 0 at the end of the band.
    static readonly float[] Depths = [0, .0167f, .033f, .05f, .083f, .133f, .2f, .267f, .333f, .417f, .5f, .6f, .7f, .833f, 1f], Reaches = [1, .99f, .92f, .86f, .76f, .65f, .52f, .42f, .32f, .242f, .167f, .1f, .05f, .017f, 0];
    const int Steps = 512;
    static readonly float[] Lens = new float[Steps + 2];

    static Glass()
    {
        for (int i = 0; i <= Steps; i++)
        {
            float t = (float)i / Steps;
            int k = 1;
            while (k < Depths.Length - 1 && Depths[k] < t) k++;
            Lens[i] = Reaches[k - 1] + (Reaches[k] - Reaches[k - 1]) * (t - Depths[k - 1]) / (Depths[k] - Depths[k - 1]);
        }
    }

    // Nothing may get brighter than the cap, and small lights come close to it softly.
    const float Free = Cap * 0.74f, Near = Cap - Free;
    /// <summary>What to multiply a colour with, so that it isn't too bright. The strength of its light is squared.</summary>
    static float Hold(float squared, float from = Free, float near = Near)
    {
        if (squared <= from * from) return 1;
        float m = MathF.Sqrt(squared), u = (m - from) / near;
        return (from + near * u / MathF.Sqrt(1 + u * u)) / m;
    }
    /// <summary>The brightest liquid glass gets with no tint: nearly what is behind it. The tint takes it down to the cap.</summary>
    const float Clearest = 232;
    /// <summary>How much of the light behind liquid glass stays with this tint. The lower half of the slider is light.</summary>
    public static float Kept(double tint) => 1 - 0.7f * MathF.Pow((float)Math.Clamp(tint, 0, 100) / 100, 1.5f);
    /// <summary>Yellow that is made darker turns to olive for the eye. This much of it goes from green, and half as much to red, so that it stays gold. More where it can be seen clearly; leaves stay green.</summary>
    const float Gold = 0.34f, Golden = 0.8f;
    /// <summary>Close to how much light a colour gives, squared. Unlike the plain sum it doesn't take a full red for a dark one.</summary>
    static float Strength(float r, float g, float b) => 0.2126f * r * r + 0.7152f * g * g + 0.0722f * b * b;

    /// <summary>The outline, in points: its body, how far the upper corners reach out, how round it is, and how full the corners are (2 is a circle).</summary>
    /// <param name="X">How far its middle is from that of the first one, for several that flow together.</param>
    public readonly record struct Cut(float W, float H, float Flare, float Top, float Bottom, bool Open, float Full, float X = 0)
    {
        internal float[]? Up { get; init; }
        internal float[]? Back { get; init; }
        /// <summary>With what its corners need worked out before, as powers take long.</summary>
        internal Cut Prepared()
        {
            if (Full is > 1.98f and < 2.02f) return this;
            var (up, back) = (new float[Fine + 2], new float[Fine + 2]);
            for (int i = 0; i < Fine + 2; i++) { up[i] = MathF.Pow((float)i / Fine, Full - 1); back[i] = MathF.Pow((float)i / Fine * 2, 1 / Full); }
            return this with { Up = up, Back = back };
        }
    }
    const int Fine = 256;
    static float From(float[] table, float x) { x = MathF.Min(x, 0.9999f) * Fine; int i = (int)x; return table[i] + (table[i + 1] - table[i]) * (x - i); }

    /// <summary>How far a point is from the edge (less than 0 is inside), and which way out is. (0, 0) is the middle of the upper edge.</summary>
    static float Edge(in Cut c, float x, float y, out float nx, out float ny)
    {
        x -= c.X;
        float side = x < 0 ? -1 : 1, ax = MathF.Abs(x);
        if (c.Open && c.Flare > 0.01f && y < c.Flare)
        {
            // Where it grows out of the edge of the screen.
            float dx = c.W / 2 + c.Flare - ax, dy = c.Flare - y, l = MathF.Sqrt(dx * dx + dy * dy);
            if (l > 0.001f && dx > 0) { nx = side * dx / l; ny = dy / l; return c.Flare - l; }
        }
        bool up = y < c.H / 2 && !c.Open;
        float r = MathF.Max(up ? c.Top : c.Bottom, 0.01f), qx = ax - c.W / 2 + r, below = up ? -y : y - c.H, qy = below + r;
        if (c.Open && y < c.H - r && ax - c.W / 2 > below) { nx = side; ny = 0; return ax - c.W / 2; }
        if (qx <= 0 || qy <= 0)
        {
            bool across = ax - c.W / 2 > below;
            (nx, ny) = across ? (side, 0f) : (0f, up ? -1 : 1);
            return MathF.Max(ax - c.W / 2, below);
        }
        qx /= r; qy /= r;
        // The tables end at the edge. Further out it's the same corner, only larger.
        float far = MathF.Max(MathF.Max(qx, qy), 1);
        if (c.Up == null) { float l = MathF.Sqrt(qx * qx + qy * qy); nx = side * qx / l; ny = (up ? -qy : qy) / l; return (l - 1) * r; }
        qx /= far; qy /= far;
        float a = From(c.Up, qx), b = From(c.Up, qy), n = MathF.Sqrt(a * a + b * b) + 1e-6f;
        nx = side * a / n; ny = (up ? -b : b) / n;
        return (From(c.Back!, (a * qx + b * qy) / 2) * far - 1) * r;
    }

    /// <summary>The same for several that are near each other: closer than "melt" they flow together like drops.</summary>
    static float Edge(Cut[] all, float melt, float x, float y, out float nx, out float ny)
    {
        float d = Edge(all[0], x, y, out nx, out ny);
        for (int i = 1; i < all.Length; i++)
        {
            float e = Edge(all[i], x, y, out float ex, out float ey), h = melt > 0.01f ? MathF.Max(melt - MathF.Abs(d - e), 0) / melt : 0, k = d < e ? h / 2 : 1 - h / 2;
            d = MathF.Min(d, e) - h * h * melt * 0.25f;
            nx += (ex - nx) * k; ny += (ey - ny) * k;
            float l = MathF.Sqrt(nx * nx + ny * ny);
            if (l > 1e-4f) { nx /= l; ny /= l; }
        }
        return d;
    }

    /// <summary>Never brighter than what white text can be read on. Small lights stay lights, as it's the area around that decides.</summary>
    /// <returns>What to multiply a colour with.</returns>
    public static float Dimmed(float r, float g, float b, float most)
    {
        float light = 0.2126f * r + 0.7152f * g + 0.0722f * b, half = most * 255 * 0.5f;
        return light <= half ? 1 : (half + half * (1 - MathF.Exp((half - light) / half))) / light;
    }

    /// <summary>The colour between four dots: blue, green, red.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static Vector128<float> Pick(uint* p, int w, int h, int stride, float x, float y)
    {
        x = MathF.Min(MathF.Max(x, 0), w - 1.001f); y = MathF.Min(MathF.Max(y, 0), h - 1.001f);
        int xi = (int)x, yi = (int)y;
        uint* q = p + yi * stride + xi;
        // Two dots of each row at once, their channels as 16 bits.
        var up = Vector128.WidenLower(Vector128.CreateScalar(*(ulong*)q).AsByte()).AsInt16();
        var low = Vector128.WidenLower(Vector128.CreateScalar(*(ulong*)(q + stride)).AsByte()).AsInt16();
        var one = Vector128.ConvertToSingle(Vector128.WidenLower(up)); var two = Vector128.ConvertToSingle(Vector128.WidenUpper(up));
        var three = Vector128.ConvertToSingle(Vector128.WidenLower(low)); var four = Vector128.ConvertToSingle(Vector128.WidenUpper(low));
        var fy = Vector128.Create(y - yi);
        one += (three - one) * fy; two += (four - two) * fy;
        return one + (two - one) * (x - xi);
    }

    /// <summary>A little noise around 0, from -1 to 1, against bands.</summary>
    static float Grain(int x, int y)
    {
        uint z = (uint)x * 374761393u + (uint)y * 668265263u;
        z = (z ^ z >> 13) * 1274126177u;
        return (z >> 24) * (2f / 255) - 1;
    }

    public delegate void Colour(float x, float y, out float r, out float g, out float b);

    /// <summary>What frosted glass looks like at a point of the shape: soft, milky and grey, whatever is behind it.</summary>
    /// <param name="own">A colour of its own that was chosen for it, or transparent.</param>
    public static Colour Frosted(Behind back, SKPoint at, SKColor own, float dark)
    {
        float lr = 50, lg = 50, lb = 50;
        if (own.Alpha > 0)
        {
            float k = 50 / MathF.Sqrt(MathF.Max(1, Strength(own.Red, own.Green, own.Blue)));
            (lr, lg, lb) = (Own(own.Red), Own(own.Green), Own(own.Blue));
            float Own(byte c) => 50 + 0.7f * (MathF.Min(c * k, 110) - 50);
        }
        return (float x, float y, out float r, out float g, out float b) =>
        {
            back.Pick(back.Soft, at.X + x, at.Y + y, out r, out g, out b);
            float light = 0.2126f * r + 0.7152f * g + 0.0722f * b;
            r = lr + 0.2f * light + 0.5f * (r - light); g = lg + 0.2f * light + 0.5f * (g - light); b = lb + 0.2f * light + 0.5f * (b - light);
            r = MathF.Max(r, 0); g = MathF.Max(g, 0); b = MathF.Max(b, 0);
            float gain = Hold(Strength(r, g, b)) * dark;
            r *= gain; g *= gain; b *= gain;
            float gold = MathF.Max(MathF.Min(r, g) - b, 0) * Gold * MathF.Min(light / 160, 1);
            r += gold / 2; g -= gold;
        };
    }

    static SKBitmap Paper(int w, int h, SKAlphaType how) => new(new SKImageInfo(w, h, SKColorType.Bgra8888, how));
    static SKImage Done(SKBitmap made)
    {
        made.SetImmutable();
        var picture = SKImage.FromBitmap(made);
        made.Dispose(); // the picture holds on to what is in it
        return picture;
    }
    static void Rows(int w, int h, Action<int> row)
    {
        // What is only for one frame isn't worth waking the other cores for.
        if (w * h < 200_000) for (int j = 0; j < h; j++) row(j); else Parallel.For(0, h, new ParallelOptions { MaxDegreeOfParallelism = 4 }, row);
    }

    /// <summary>
    /// Paints a soft surface. Its colours are only worked out every few points and spread between those, with a little
    /// noise, so that no bands can be seen.
    /// </summary>
    /// <param name="dots">For each point.</param>
    /// <param name="at0">Where the middle of the upper edge is in the picture, in dots.</param>
    /// <param name="noise">How strong the grain is, out of 255.</param>
    public static SKImage Soft(Cut c, int w, int h, float dots, SKPoint at0, Colour colour, float noise)
    {
        float cell = Math.Clamp(c.H / 10, 2, 8), per = 1 / dots, left = Math.Min(-c.W / 2 - c.Flare - 1, -at0.X * per), up = -at0.Y * per;
        int cols = (int)MathF.Ceiling((w * per + 2) / cell) + 2, rows = (int)MathF.Ceiling((h * per + 2) / cell) + 2;
        var grid = new float[cols * rows * 4];
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < cols; i++)
            {
                int k = (j * cols + i) * 4;
                colour(left + i * cell, up + j * cell, out grid[k + 2], out grid[k + 1], out grid[k]);
            }
        var made = Paper(w, h, SKAlphaType.Opaque);
        uint* dst = (uint*)made.GetPixels();
        int stride = made.RowBytes / 4;
        Rows(w, h, j =>
        {
            uint* row = dst + j * stride;
            float gy = Math.Clamp(((j + 0.5f - at0.Y) * per - up) / cell, 0, rows - 1.001f), fy = gy - (int)gy;
            fixed (float* cells = grid)
            {
                float* one = cells + (int)gy * cols * 4, two = one + cols * 4;
                float gx = ((0.5f - at0.X) * per - left) / cell, step = per / cell;
                int now = -1;
                Vector128<float> base0 = default, base1 = default, zero = default, most = Vector128.Create(255f);
                for (int i = 0; i < w; i++, gx += step)
                {
                    int k = Math.Clamp((int)gx, 0, cols - 2);
                    if (k != now)
                    {
                        now = k;
                        var p = Vector128.Load(one + k * 4); var q = Vector128.Load(one + k * 4 + 4);
                        base0 = p + (Vector128.Load(two + k * 4) - p) * fy;
                        base1 = q + (Vector128.Load(two + k * 4 + 4) - q) * fy - base0;
                    }
                    row[i] = Packed(Vector128.Min(Vector128.Max(base0 + base1 * (gx - k) + Vector128.Create(Grain(i, j) * noise + 0.5f), zero), most));
                }
            }
        });
        return Done(made);
    }

    static uint Packed(Vector128<float> c)
    {
        var all = Vector128.ConvertToInt32(c);
        return 0xFF000000 | Vector128.Narrow(Vector128.Narrow(all, all), default).AsUInt32().ToScalar();
    }

    /// <summary>
    /// Paints liquid glass: what is behind, bent like by a lens in the outer band, clear in the middle. The line of light on
    /// its edge isn't in it, except where several flow together.
    /// </summary>
    /// <param name="all">One shape, or several that flow into each other.</param>
    /// <param name="at0">Where the middle of the first one's upper edge is in the picture, in dots.</param>
    /// <param name="at">Where that is on the picture behind, in points.</param>
    /// <param name="alone">It's cut to its shape and has its light on it, as nobody else knows the outline of drops that melt.</param>
    public static SKImage Liquid(Cut[] all, float melt, int w, int h, float dots, SKPoint at0, Behind back, SKPoint at, float dark, bool alone, float light = Light, float rim = 1)
    {
        float per = 1 / dots, kept = back.Dots;
        // With little tint it is clear: what is behind keeps its own light. More tint darkens it, up to what white writing is sure to show on.
        float open = Math.Clamp((dark - 0.3f) / 0.7f, 0, 1);
        open *= open;
        float cap = Cap + (Clearest - Cap) * open, start = cap * 0.74f, rest = cap - start;
        for (int i = 0; i < all.Length; i++) all[i] = all[i].Prepared();
        // How much darker it has to be, depending on how bright the area is. That changes slowly.
        const float cell = 8;
        int cols = (int)(w * per / cell) + 3, rows = (int)(h * per / cell) + 3;
        float left = -at0.X * per, up = -at0.Y * per;
        var gains = new float[cols * rows];
        // The soft colour there as the glass shows it. What is too bright takes on some of it, like light that spreads in glass:
        // only darker, stars would turn olive and clouds brown.
        var mild = new float[cols * rows * 4];
        for (int j = 0; j < rows; j++)
            for (int i = 0; i < cols; i++)
            {
                back.Pick(back.Soft, at.X + left + i * cell, at.Y + up + j * cell, out float r, out float g, out float b);
                float area = MathF.Sqrt(Strength(r, g, b));
                const float low = Area * 0.5f;
                float gain = area <= low ? 1 : (low + low * (1 - MathF.Exp((low - area) / low))) / area;
                gain = gains[j * cols + i] = gain + (1 - gain) * open;
                float grey = Lift + (0.2126f * r + 0.7152f * g + 0.0722f * b) * gain * (1 - Colourful);
                int k = (j * cols + i) * 4;
                (mild[k], mild[k + 1], mild[k + 2]) = (MathF.Max(b * gain * Colourful + grey, 0), MathF.Max(g * gain * Colourful + grey, 0), MathF.Max(r * gain * Colourful + grey, 0));
            }

        // Also the clear one, with no tint, is a little out of focus, as Apple's is.
        var sharp = back.Sharp;
        uint* src = (uint*)sharp.GetPixels();
        int sw = sharp.Width, sh = sharp.Height, ss = sharp.RowBytes / 4;
        var made = Paper(w, h, alone ? SKAlphaType.Premul : SKAlphaType.Opaque);
        uint* dst = (uint*)made.GetPixels();
        int stride = made.RowBytes / 4;
        var c = all[0];
        float lx = MathF.Cos(light), ly = MathF.Sin(light), noise = dots > 1.01f ? 0.6f : 0.4f;
        Rows(w, h, Row);
        return Done(made);

        void Row(int j)
        {
            Vector128<float> weigh = Vector128.Create(0.0722f, 0.7152f, 0.2126f, 0), zero = default, most = Vector128.Create(255f), half = Vector128.Create(0.5f);
            uint* row = dst + j * stride;
            float y = (j + 0.5f - at0.Y) * per, gy = Math.Clamp((y - up) / cell, 0, rows - 1.001f), fy = gy - (int)gy;
            fixed (float* gain = gains, soft = mild)
            {
                float* one = gain + (int)gy * cols, two = one + cols, calm = soft + (int)gy * cols * 4, calm2 = calm + cols * 4;
                float Gain(float gx) { int k = Math.Clamp((int)gx, 0, cols - 2); float f = gx - k, a = one[k] + (two[k] - one[k]) * fy, b = one[k + 1] + (two[k + 1] - one[k + 1]) * fy; return a + (b - a) * f; }
                // Between these it's clear.
                int from = w, till = w;
                float under = c.H - y;
                if (!alone && under > Band && (c.Open || y > Band))
                {
                    float side = Band;
                    if (under < c.Bottom) side = Math.Max(side, c.Bottom);
                    if (!c.Open && y < c.Top) side = Math.Max(side, c.Top);
                    if (c.Open && y < c.Flare) side += c.Flare;
                    if (side * 2 < c.W) (from, till) = (Math.Clamp((int)MathF.Ceiling((side - c.W / 2) * dots + at0.X), 0, w), Math.Clamp((int)((c.W / 2 - side) * dots + at0.X), 0, w));
                }
                for (int i = 0; i < Math.Min(from, w); i++) row[i] = Bent(i);
                for (int i = Math.Max(till, from); i < w; i++) row[i] = Bent(i);
                if (till <= from) return;

                Clear(row + from, till - from, (at.X + (from + 0.5f - at0.X) * per) * kept - 0.5f, per * kept, (at.Y + y) * kept - 0.5f, (from + 0.5f) * per / cell, per / cell, one, two, calm, calm2, cols, fy, i0: from, j);

                uint Bent(int i)
                {
                    float x = (i + 0.5f - at0.X) * per, d = alone ? Edge(all, melt, x, y, out float nx, out float ny) : Edge(c, x, y, out nx, out ny), cover = 1;
                    if (alone) { cover = 0.5f - d * dots; if (cover <= 0) return 0; if (cover > 1) cover = 1; }
                    else if (d > 2) return 0xFF000000; // cut off anyway
                    float inside = MathF.Max(-d, 0), t = inside / Band, X = (at.X + x) * kept - 0.5f, Y = (at.Y + y) * kept - 0.5f;
                    Vector128<float> v;
                    if (t < 1)
                    {
                        float q = t * Steps; int k = (int)q;
                        float off = -(Lens[k] + (Lens[k + 1] - Lens[k]) * (q - k)) * Bend * kept, ox = nx * off, oy = ny * off;
                        // Red is bent a little less than blue.
                        var red = Pick(src, sw, sh, ss, X + ox * (1 - Split), Y + oy * (1 - Split)); var blue = Pick(src, sw, sh, ss, X + ox * (1 + Split), Y + oy * (1 + Split));
                        v = blue * Vector128.Create(1, 0.5f, 0, 0) + red * Vector128.Create(0, 0.5f, 1, 0);
                    }
                    else v = Pick(src, sw, sh, ss, X, Y);
                    float gain = Gain((x - left) / cell);
                    v *= gain;
                    v = Vector128.Max(v * Colourful + Vector128.Create(Lift + Vector128.Dot(v, weigh) * (1 - Colourful)), zero);
                    // At the very edge, where there is never any text, it may shine more.
                    float free = 1 + 0.7f * Math.Clamp(1 - inside / 8, 0, 1), squared = Vector128.Dot(v * v, weigh), held = Hold(squared / (free * free), start, rest);
                    if (held < 1)
                    {
                        float gx = Math.Clamp((x - left) / cell, 0, cols - 1.001f); int k = (int)gx * 4;
                        var a = Vector128.Load(calm + k); var b = Vector128.Load(calm + k + 4);
                        a += (Vector128.Load(calm2 + k) - a) * fy; b += (Vector128.Load(calm2 + k + 4) - b) * fy;
                        a += (b - a) * (gx - (int)gx);
                        float m = MathF.Sqrt(squared), most = MathF.Sqrt(Vector128.Dot(a * a, weigh)), f = Math.Clamp(m * (1 - held) / MathF.Max(m - most, 0.5f), 0, 1);
                        v += (a - v) * f;
                    }
                    float vr = v.GetElement(2), vg = v.GetElement(1), gold = MathF.Max(MathF.Min(vr, vg) - v.GetElement(0) - 2 * MathF.Max(vg - vr, 0), 0) * Golden * MathF.Max(1 - gain, 0);
                    v += Vector128.Create(0, -gold, gold / 2, 0);
                    held = dark;
                    // On something as bright as paper only a darker edge tells where the glass is.
                    if (gain < 0.5f && inside < 9) { float deep = 1 - inside / 9, low = c.Open ? Math.Clamp(y / MathF.Min(48, c.H * 0.6f), 0, 1) : 1; held *= 1 - 0.34f * MathF.Min(1, (0.5f - gain) * 4.5f) * deep * deep * low; }
                    v *= held;
                    // Apple's glass also glows softly just inside the rim where the light catches it.
                    if (inside < 10)
                    {
                        float reach = MathF.Abs(lx) * c.W / 2 + MathF.Abs(ly) * c.H / 2, along = MathF.Min(MathF.Abs(x * lx + (y - c.H / 2) * ly) / reach, 1);
                        float deep = 1 - inside / 10, e = rim * deep * deep * 0.14f * along * along * (c.Open ? Math.Clamp(y / MathF.Min(48, c.H * 0.6f), 0, 1) : 1);
                        v += (Vector128.Create(246f, 244, 244, 0) - v) * e;
                    }
                    if (alone && inside < 1.6f)
                    {
                        float reach = MathF.Abs(lx) * c.W / 2 + MathF.Abs(ly) * c.H / 2, along = MathF.Min(MathF.Abs(x * lx + (y - c.H / 2) * ly) / reach, 1);
                        float line = inside < 0.34f ? 1 : inside < 1 ? 1 - (inside - 0.34f) * 0.62f : inside < 1.34f ? 0.59f * (1 - (inside - 1) / 0.34f) : 0;
                        float e = rim * line * (0.36f + 0.40f * along * MathF.Sqrt(along)) * (c.Open ? Math.Clamp(y / MathF.Min(48, c.H * 0.6f), 0, 1) : 1);
                        v += (Vector128.Create(246f, 244, 244, 0) - v) * e;
                    }
                    v = Vector128.Min(Vector128.Max(v + Vector128.Create(Grain(i, j) * noise), zero), most) * cover + half;
                    return Packed(v) & 0xFFFFFF | (uint)(cover * 255 + 0.5f) << 24;
                }
            }
        }

        // The clear middle: several dots at once, each colour in a row of its own.
        void Clear(uint* to, int n, float sx, float step, float sy, float gx, float gstep, float* one, float* two, float* calm, float* calm2, int cols, float fy, int i0, int j)
        {
            sy = Math.Clamp(sy, 0, sh - 1.001f);
            int y0 = (int)sy, V = Vector<float>.Count, begin = Math.Clamp((int)sx - 1, 0, sw - 2), have = Math.Min((int)(n * step) + 4, sw - begin), room = Math.Max(have, n) + V + 1;
            var space = stackalloc float[room * 10];
            float* sb = space, sg = sb + room, sr = sg + room, b = sr + room, g = b + room, r = g + room, gain = r + room, mb = gain + room, mg = mb + room, mr = mg + room;
            // Both rows of what is behind, mixed.
            uint* p = src + y0 * ss + begin, q = p + ss;
            var ky = new Vector<float>(sy - y0);
            var low = new Vector<uint>(255);
            int k = 0;
            for (; k <= have - V; k += V)
            {
                var up = Unsafe.ReadUnaligned<Vector<uint>>(p + k); var down = Unsafe.ReadUnaligned<Vector<uint>>(q + k);
                Mixed(up & low, down & low, sb + k); Mixed((up >> 8) & low, (down >> 8) & low, sg + k); Mixed((up >> 16) & low, (down >> 16) & low, sr + k);
            }
            for (; k < have; k++)
            {
                float f = sy - y0; uint up = p[k], down = q[k];
                sb[k] = (up & 255) + ((int)(down & 255) - (int)(up & 255)) * f; sg[k] = (up >> 8 & 255) + ((int)(down >> 8 & 255) - (int)(up >> 8 & 255)) * f; sr[k] = (up >> 16 & 255) + ((int)(down >> 16 & 255) - (int)(up >> 16 & 255)) * f;
            }
            sx -= begin;
            int i = 0;
            if (MathF.Abs(step - 1) < 1e-4f && sx >= 0 && sx + n + 1 < have)
            {
                // One dot of it for each of ours, so all of them lie the same way between two.
                int first = (int)sx;
                var fx = new Vector<float>(sx - first);
                for (; i <= n - V; i += V) { Beside(sb + first + i, b + i); Beside(sg + first + i, g + i); Beside(sr + first + i, r + i); }
                void Beside(float* of, float* into) { var a = Unsafe.ReadUnaligned<Vector<float>>(of); Unsafe.WriteUnaligned(into, a + (Unsafe.ReadUnaligned<Vector<float>>(of + 1) - a) * fx); }
            }
            for (; i < n; i++)
            {
                float x = Math.Clamp(sx + i * step, 0, have - 1.001f); int m = (int)x; float f = x - m;
                b[i] = sb[m] + (sb[m + 1] - sb[m]) * f; g[i] = sg[m] + (sg[m + 1] - sg[m]) * f; r[i] = sr[m] + (sr[m + 1] - sr[m]) * f;
            }
            for (i = 0; i < n; i++)
            {
                float x = gx + i * gstep; int m = Math.Min((int)x, cols - 2);
                float g0 = one[m] + (two[m] - one[m]) * fy, g1 = one[m + 1] + (two[m + 1] - one[m + 1]) * fy;
                gain[i] = g0 + (g1 - g0) * (x - m);
                float* p0 = calm + m * 4, p1 = calm2 + m * 4;
                float f = x - m, f0 = (1 - f) * (1 - fy), f1 = f * (1 - fy), f2 = (1 - f) * fy, f3 = f * fy;
                mb[i] = p0[0] * f0 + p0[4] * f1 + p1[0] * f2 + p1[4] * f3; mg[i] = p0[1] * f0 + p0[5] * f1 + p1[1] * f2 + p1[5] * f3; mr[i] = p0[2] * f0 + p0[6] * f1 + p1[2] * f2 + p1[6] * f3;
            }
            // And now what the glass makes of it.
            Vector<float> wb = new(0.0722f), wg = new(0.7152f), wr = new(0.2126f), full = new(Colourful), lift = new(Lift), less = new(1 - Colourful), from = new(start), near = new(rest), unit = Vector<float>.One, zero = default, most = new(255f), tint = new(dark), amber = new(Golden), half = new(0.5f), loud = new(noise * (2f / 255)), quiet = new(0.5f - noise);
            var solid = new Vector<uint>(0xFF000000);
            Span<uint> steps = stackalloc uint[V];
            for (int m = 0; m < V; m++) steps[m] = (uint)(i0 + m) * 374761393u;
            var seed = new Vector<uint>(steps) + new Vector<uint>((uint)j * 668265263u); var next = new Vector<uint>(unchecked((uint)V * 374761393u)); var stir = new Vector<uint>(1274126177u);
            uint* last = stackalloc uint[V];
            for (i = 0; i < n; i += V, seed += next)
            {
                var k0 = Unsafe.ReadUnaligned<Vector<float>>(gain + i);
                var vb = Unsafe.ReadUnaligned<Vector<float>>(b + i) * k0; var vg = Unsafe.ReadUnaligned<Vector<float>>(g + i) * k0; var vr = Unsafe.ReadUnaligned<Vector<float>>(r + i) * k0;
                var l = lift + (vb * wb + vg * wg + vr * wr) * less;
                vb = Vector.Max(vb * full + l, zero); vg = Vector.Max(vg * full + l, zero); vr = Vector.Max(vr * full + l, zero);
                var strong = Vector.SquareRoot(vb * vb * wb + vg * vg * wg + vr * vr * wr);
                var u = (strong - from) / near;
                var held = Vector.ConditionalSelect(Vector.GreaterThan(strong, from), (from + near * u / Vector.SquareRoot(unit + u * u)) / strong, unit);
                if (Vector.LessThanAny(held, unit))
                {
                    var softB = Unsafe.ReadUnaligned<Vector<float>>(mb + i); var softG = Unsafe.ReadUnaligned<Vector<float>>(mg + i); var softR = Unsafe.ReadUnaligned<Vector<float>>(mr + i);
                    var calmest = Vector.SquareRoot(softB * softB * wb + softG * softG * wg + softR * softR * wr);
                    var f = Vector.Min(Vector.Max(strong * (unit - held) / Vector.Max(strong - calmest, half), zero), unit);
                    vb += (softB - vb) * f; vg += (softG - vg) * f; vr += (softR - vr) * f;
                }
                var gold = Vector.Max(Vector.Min(vr, vg) - vb - Vector.Max(vg - vr, zero) * 2, zero) * amber * Vector.Max(unit - k0, zero);
                vg -= gold; vr += gold * half;
                vb *= tint; vg *= tint; vr *= tint;
                var z = (seed ^ (seed >> 13)) * stir;
                var grain = Vector.ConvertToSingle(Vector.AsVectorInt32(z >> 24)) * loud + quiet;
                var made = solid | Whole(vr + grain) << 16 | Whole(vg + grain) << 8 | Whole(vb + grain);
                if (i + V <= n) Unsafe.WriteUnaligned(to + i, made);
                else { Unsafe.WriteUnaligned(last, made); for (int m = 0; i + m < n; m++) to[i + m] = last[m]; }
            }
            Vector<uint> Whole(Vector<float> c) => Vector.AsVectorUInt32(Vector.ConvertToInt32(Vector.Min(Vector.Max(c, zero), most)));
            void Mixed(Vector<uint> up, Vector<uint> down, float* into) { var a = Vector.ConvertToSingle(Vector.AsVectorInt32(up)); Unsafe.WriteUnaligned(into, a + (Vector.ConvertToSingle(Vector.AsVectorInt32(down)) - a) * ky); }
        }
    }
}
