using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The shadow under the open notch. Blurring something this large takes long without a graphics card, so it's made at
/// half the size or less, and kept for as long as the notch keeps its shape.
/// </summary>
public sealed partial class NotchView
{
    SKSurface? _shade;
    SKImage? _shadePicture;
    SKRect _shadeOf, _shadePart;
    (float W, float H, double R, double Shape, bool Drop) _shadeFor;

    void Shadow(SKCanvas g, SKPath shape, float w, float h, double alpha, bool drop)
    {
        var now = (w, h, _r.X, _island, drop);
        if (_shadePicture == null || now != _shadeFor)
        {
            // Liquid glass has a softer one, further down. The softer it is, the fewer dots it needs.
            var (blur, down, less) = drop ? (Surfaces.DropBlur, Surfaces.DropDown, 4) : (7f, 4f, 3);
            float room = 3 * blur + 2;
            var b = shape.Bounds;
            int wide = (int)Math.Ceiling((b.Width + 2 * room) / less) + 1, tall = (int)Math.Ceiling((b.Height + 2 * room) / less) + 1;
            if (_shade == null || _shade.Canvas.DeviceClipBounds is var had && (had.Width < wide || had.Height < tall))
            {
                _shade?.Dispose();
                _shade = SKSurface.Create(new SKImageInfo(wide + 40, tall + 40, SKColorType.Bgra8888, SKAlphaType.Premul));
            }
            _shadePicture?.Dispose();
            var c = _shade.Canvas;
            c.Clear();
            c.Save();
            c.Scale(1f / less);
            c.Translate(room - b.Left, room - b.Top);
            using (var ink = new SKPaint { Color = SKColors.Black, IsAntialias = true })
            using (var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, blur)) { ink.MaskFilter = soft; c.DrawPath(shape, ink); }
            c.Restore();
            _shadePicture = _shade.Snapshot();
            _shadePart = SKRect.Create(wide, tall);
            _shadeOf = SKRect.Create(b.Left - room, b.Top - room + down, less * wide, less * tall);
            _shadeFor = now;
        }
        // Most of it lies under the notch, where nobody sees it.
        g.Save();
        float side = _island < 0.35 ? (float)Flare + 1 : 1, round = Math.Min((float)Math.Max(_r.X, 0) + 1, h / 2);
        var under = shape.Bounds;
        g.ClipRect(new SKRect(under.Left + side, under.Top + (_island > 0 ? round : 0), under.Right - side, under.Bottom - round), SKClipOperation.Difference);
        using var paint = Ink(SKColors.Black, alpha);
        g.DrawImage(_shadePicture, _shadePart, _shadeOf, new SKSamplingOptions(SKFilterMode.Linear), paint);
        g.Restore();
    }
}
