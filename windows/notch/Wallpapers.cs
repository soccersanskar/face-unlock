using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The pictures that come along for the desktop. Where each is from stands in walls/SOURCES.md.</summary>
public static class Wallpapers
{
    public static readonly string[] Names = ["Summits", "Aurora", "Dunes", "Canyon", "Mirror", "Storm", "Willow", "Galaxy", "Peak", "Glacier", "Sky"];

    public static string Folder { get; set; } = Path.Combine(AppContext.BaseDirectory, "Walls");

    public static SKImage? Read(int which, int w, int h) => Read(Path.Combine(Folder, Names[which] + ".webp"), w, h);

    /// <summary>A picture, cut and scaled to fill this size. Null if it can't be read. Takes a moment, so not for the window's thread.</summary>
    public static SKImage? Read(string file, int w, int h)
    {
        using var codec = SKCodec.Create(file);
        if (codec == null) return null;
        // A small one is read small right away, which takes far less memory.
        var full = codec.Info;
        var near = codec.GetScaledDimensions(Math.Clamp(1.5f * Math.Max((float)w / full.Width, (float)h / full.Height), 0.05f, 1));
        using var all = new SKBitmap(new SKImageInfo(near.Width, near.Height, SKColorType.Bgra8888, SKAlphaType.Opaque, SKColorSpace.CreateSrgb()));
        if (codec.GetPixels(all.Info, all.GetPixels()) != SKCodecResult.Success) return null;
        all.SetImmutable();
        using var picture = SKImage.FromBitmap(all);
        using var s = SKSurface.Create(new SKImageInfo(w, h));
        float scale = Math.Max((float)w / near.Width, (float)h / near.Height), pw = w / scale, ph = h / scale;
        s.Canvas.DrawImage(picture, SKRect.Create((near.Width - pw) / 2, (near.Height - ph) / 2, pw, ph), new SKRect(0, 0, w, h), scale < 0.999f ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKCubicResampler.CatmullRom));
        return s.Snapshot();
    }
}
