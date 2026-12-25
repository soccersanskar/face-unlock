using System.Runtime.InteropServices.WindowsRuntime;
using SkiaSharp;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace FaceUnlock.Notch;

/// <summary>Reads the words in a picture with the reader that is part of Windows. Nothing leaves the PC.</summary>
static class Reader
{
    /// <summary>Null if Windows has no reader for any language here.</summary>
    public static async Task<string?> Read(SKBitmap picture)
    {
        var reader = OcrEngine.TryCreateFromUserProfileLanguages();
        if (reader == null && OcrEngine.AvailableRecognizerLanguages.FirstOrDefault() is Language other) reader = OcrEngine.TryCreateFromLanguage(other);
        if (reader == null) return null;
        double scale = Scan.Scale(picture.Width, picture.Height, (int)OcrEngine.MaxImageDimension);
        var info = new SKImageInfo((int)(picture.Width * scale) + 2 * Scan.Edge, (int)(picture.Height * scale) + 2 * Scan.Edge, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var large = new SKBitmap(info);
        using (var g = new SKCanvas(large))
        using (var all = SKImage.FromBitmap(picture))
        {
            g.Clear(picture.GetPixel(0, 0));
            g.DrawImage(all, SKRect.Create(Scan.Edge, Scan.Edge, info.Width - 2 * Scan.Edge, info.Height - 2 * Scan.Edge), new SKSamplingOptions(SKCubicResampler.Mitchell));
        }
        using var asked = SoftwareBitmap.CreateCopyFromBuffer(large.Bytes.AsBuffer(), BitmapPixelFormat.Bgra8, info.Width, info.Height, BitmapAlphaMode.Premultiplied);
        var found = await reader.RecognizeAsync(asked);
        return Scan.Tidy(found.Lines.Select(l => l.Text));
    }
}
