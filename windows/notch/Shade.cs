using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The shadow under the open notch. Blurring something this large takes long without a graphics card, so it's made at
/// half the size, and kept for as long as the notch keeps its shape.
/// </summary>
public sealed partial class NotchView
{
    const float ShadeBlur = 7, ShadeDown = 4, ShadeRoom = 3 * ShadeBlur + 2;
    SKSurface? _shade;
    SKImage? _shadePicture;
    SKRect _shadeOf;
    (float W, float H, double R, int Shape) _shadeFor;

    void Shadow(SKCanvas g, SKPath shape, float w, float h, double alpha)
    {
        var now = (w, h, _r.X, Settings.Shape);
        if (_shadePicture == null || now != _shadeFor)
        {
            var b = shape.Bounds;
            int wide = (int)Math.Ceiling((b.Width + 2 * ShadeRoom) / 2) + 1, tall = (int)Math.Ceiling((b.Height + 2 * ShadeRoom) / 2) + 1;
            if (_shade == null || _shade.Canvas.DeviceClipBounds is var had && (had.Width < wide || had.Height < tall))
            {
                _shade?.Dispose();
                _shade = SKSurface.Create(new SKImageInfo(wide + 40, tall + 40, SKColorType.Bgra8888, SKAlphaType.Premul));
            }
            _shadePicture?.Dispose();
            var c = _shade.Canvas;
            c.Clear();
            c.Save();
            c.Scale(0.5f);
            c.Translate(ShadeRoom - b.Left, ShadeRoom - b.Top);
            using (var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true })
            using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, ShadeBlur)) { ink.MaskFilter = blur; c.DrawPath(shape, ink); }
            c.Restore();
            var size = _shade.Canvas.DeviceClipBounds;
            _shadePicture = _shade.Snapshot();
            _shadeOf = SKRect.Create(b.Left - ShadeRoom, b.Top - ShadeRoom + ShadeDown, 2 * size.Width, 2 * size.Height);
            _shadeFor = now;
        }
        using var paint = Ink(SKColors.Black, alpha);
        g.DrawImage(_shadePicture, _shadeOf, new SKSamplingOptions(SKFilterMode.Linear), paint);
    }
}
