using System.Diagnostics;
using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>Frames of a new wallpaper spreading over the old one, and whether it ends as the new one.
/// dotnet NotchTest.dll output-folder reveal</summary>
static class RevealShots
{
    public static int Run(string output)
    {
        int failed = 0;
        void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) failed++; }
        const int w = 1920, h = 1080;
        SKImage Read(string id) => Wallpapers.Read(Path.Combine(Wallpapers.Folder, id + ".webp"), w, h) ?? throw new IOException(id);
        using var old = Read("anime-full-moon");
        using var next = Read("anime-lantern-lake");
        using var over = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var desktop = SKSurface.Create(new SKImageInfo(w, h));
        var from = new SKPoint(1500, 140);
        var reveal = new Reveal(w, h, from);
        over.Canvas.Clear(SKColors.Transparent);
        double worst = 0, sum = 0;
        const int frames = 48; // 0.8 s at 60
        for (int f = 1; f <= frames; f++)
        {
            var clock = Stopwatch.StartNew();
            reveal.Paint(over.Canvas, next, (double)f / frames);
            over.Flush();
            double ms = clock.Elapsed.TotalMilliseconds;
            (worst, sum) = (Math.Max(worst, ms), sum + ms);
            if (f is not (12 or 24 or 32 or 48)) continue;
            using var layer = over.Snapshot();
            desktop.Canvas.DrawImage(old, 0, 0);
            desktop.Canvas.DrawImage(layer, 0, 0);
            using var whole = desktop.Snapshot();
            using var small = SKSurface.Create(new SKImageInfo(960, 540));
            small.Canvas.DrawImage(whole, SKRect.Create(960, 540), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            using var shot = small.Snapshot();
            using var data = shot.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(output, $"reveal-{f:00}.png"), data.ToArray());
            // Built up frame by frame it has to look like the same frame painted at once.
            using var fresh = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            fresh.Canvas.Clear(SKColors.Transparent);
            new Reveal(w, h, from).Paint(fresh.Canvas, next, (double)f / frames);
            using var once = fresh.Snapshot();
            using var a = SKBitmap.FromImage(layer);
            using var b = SKBitmap.FromImage(once);
            int most = 0;
            byte[] x = a.Bytes, y = b.Bytes;
            for (int i = 0; i < x.Length; i++) most = Math.Max(most, Math.Abs(x[i] - y[i]));
            Check($"frame {f} is the same built up as painted at once (off by {most})", most <= 3);
            if (f != frames) continue;
            using var target = SKBitmap.FromImage(next);
            bool same = true;
            for (int py = 0; py < h; py += 3) for (int px = 0; px < w; px += 3) same &= a.GetPixel(px, py) == target.GetPixel(px, py);
            Check("at the end only the new picture is there", same);
        }
        Console.WriteLine($"painting {w}x{h}: {sum / frames:0.0} ms a frame, worst {worst:0.0}");
        return failed;
    }
}
