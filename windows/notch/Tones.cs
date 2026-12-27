using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The three colours of a picture that the notch can be made of.</summary>
public static class WallTones
{
    /// <summary>
    /// The three strongest hues of it, at least 30 degrees apart: the two strongest at the sides, each at the side where it is in the picture,
    /// and the third in the middle. None is brighter than white text can be read on. A grey picture gives three greys.
    /// </summary>
    public static int[] Of(SKImage picture)
    {
        const int w = 48, h = 27, hues = 12;
        using var small = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        using (var c = new SKCanvas(small)) c.DrawImage(picture, new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        var weight = new double[hues];
        var sum = new (double R, double G, double B, double X)[hues];
        double all = 0, light = 0;
        var pixels = small.Pixels;
        for (int i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            p.ToHsv(out float hue, out float s, out float v);
            double k = s / 100.0 * (v / 100.0);
            int at = (int)(hue / 30) % hues;
            weight[at] += k;
            sum[at] = (sum[at].R + p.Red * k, sum[at].G + p.Green * k, sum[at].B + p.Blue * k, sum[at].X + i % w * k);
            all += k;
            light += 0.3 * p.Red + 0.59 * p.Green + 0.11 * p.Blue;
        }
        light /= pixels.Length;
        if (all < 0.06 * pixels.Length) return [Grey(1.1), Grey(0.85), Grey(0.95)];
        var picked = new List<(SKColor Colour, float Hue, double X)>();
        foreach (int i in Enumerable.Range(0, hues).OrderByDescending(i => weight[i]))
        {
            if (weight[i] <= 0.04 * all || picked.Count == 3) break;
            var (r, g, b, x) = sum[i];
            var colour = new SKColor((byte)(r / weight[i]), (byte)(g / weight[i]), (byte)(b / weight[i]));
            colour.ToHsv(out float hue, out _, out _);
            if (picked.All(o => Apart(o.Hue, hue) >= 30)) picked.Add((colour, hue, x / weight[i]));
        }
        // A picture of one or two hues gets its neighbours.
        for (int turn = 32; picked.Count < 3; turn = -turn)
        {
            picked[0].Colour.ToHsv(out float hue, out float s, out float v);
            picked.Add((SKColor.FromHsv((hue + turn + 360) % 360, s, v), (hue + turn + 360) % 360, picked.Count == 1 ? w : picked[0].X));
        }
        var (one, two) = picked[0].X <= picked[1].X ? (picked[0], picked[1]) : (picked[1], picked[0]);
        return [Capped(one.Colour), Capped(two.Colour), Capped(picked[2].Colour)];

        int Grey(double times) { byte l = (byte)Math.Clamp(light * times, 40, 255); return Capped(new(l, l, l)); }
    }

    static float Apart(float a, float b) => Math.Min(Math.Abs(a - b), 360 - Math.Abs(a - b));

    static int Capped(SKColor c)
    {
        double k = Math.Min(1, 0.55 * 255 / Math.Max(1, 0.3 * c.Red + 0.59 * c.Green + 0.11 * c.Blue));
        return (int)(c.Red * k) << 16 | (int)(c.Green * k) << 8 | (int)(c.Blue * k);
    }
}
