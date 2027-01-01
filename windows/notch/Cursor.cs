using SkiaSharp;

namespace FaceUnlock.Notch;

public sealed partial class Settings
{
    /// <summary>The pointer: 0 is Windows' own, then ours in the order of <see cref="Pointers.Styles"/>.</summary>
    public int Cursor { get; set; }
    public int CursorColor { get; set; } = 5;
    public int CursorOwn { get; set; } = 0x57CFFF;
    public int CursorSize { get; set; } = 1;
    /// <summary>A picture of their own for the arrow: a file in the app's folder, or empty.</summary>
    public string CursorPicture { get; set; } = "";
    /// <summary>Where the picture points, as parts of its width and height.</summary>
    public string CursorTip { get; set; } = "0,0";
    public int CursorClicks { get; set; }

    [System.Text.Json.Serialization.JsonIgnore] public SKColor CursorInk => CursorColor >= Look.Own ? new(0xFF000000 | (uint)CursorOwn) : Look.Colour(CursorColor);
    [System.Text.Json.Serialization.JsonIgnore] public bool CursorChanged => Cursor > 0 || CursorPicture != "";

    public (float X, float Y) Tip
    {
        get
        {
            var p = (CursorTip ?? "").Split(',');
            var c = System.Globalization.CultureInfo.InvariantCulture;
            return p.Length == 2 && float.TryParse(p[0], c, out float x) && float.TryParse(p[1], c, out float y) ? (Math.Clamp(x, 0, 1), Math.Clamp(y, 0, 1)) : (0, 0);
        }
        set => CursorTip = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{value.X:0.###},{value.Y:0.###}");
    }
}

public enum PointerKind { Arrow, Hand, Text, Wait, Starting, Cross, SizeFall, SizeRise, SizeWide, SizeTall, Move, No, Help }

/// <summary>Our own pointers, drawn here on a square of 32 by 32, and the .cur and .ani files Windows reads.</summary>
public static class Pointers
{
    public static readonly string[] Styles = ["Windows", "Ink", "Paper", "Color", "Gradient", "Glass", "Neon", "Dot"];
    public static readonly float[] Sizes = [0.85f, 1f, 1.4f, 2f];
    public const int Frames = 18;

    static SKPath Poly(params float[] p)
    {
        var path = new SKPath();
        path.MoveTo(p[0], p[1]);
        for (int i = 2; i < p.Length; i += 2) path.LineTo(p[i], p[i + 1]);
        path.Close();
        return path;
    }

    static SKPath Joined(params SKPath[] all)
    {
        var path = all[0];
        foreach (var next in all.Skip(1)) path = path.Op(next, SKPathOp.Union) ?? path;
        return path;
    }

    static SKPath Round(float l, float t, float r, float b, float by) { var p = new SKPath(); p.AddRoundRect(new SKRect(l, t, r, b), by, by); return p; }
    static SKPath Turned(SKPath p, float degrees) { p.Transform(SKMatrix.CreateRotationDegrees(degrees, 16, 16)); return p; }

    static SKPath Arrow() => Poly(2, 2, 2, 20.5f, 6.6f, 16.4f, 9.6f, 23, 13.2f, 21.4f, 10.3f, 15, 16.5f, 15);
    // A finger that points, three that are folded, and a thumb.
    static SKPath Hand() => Joined(Round(10, 2, 14.4f, 18, 2.2f), Round(13.8f, 9.5f, 18, 19, 2.1f), Round(17.4f, 10.5f, 21.6f, 20, 2.1f), Round(21, 12, 25, 21, 2),
        Round(10, 14, 25, 26, 6), Poly(5, 15.5f, 7.6f, 13.8f, 12.5f, 19, 12.5f, 23.5f, 10.5f, 23));
    static SKPath Beam() => Joined(Round(14.9f, 7, 17.1f, 25, 1), Round(11.5f, 6, 20.5f, 8.4f, 1.2f), Round(11.5f, 23.6f, 20.5f, 26, 1.2f));
    static SKPath Both() => Poly(4, 16, 10, 10, 10, 14, 22, 14, 22, 10, 28, 16, 22, 22, 22, 18, 10, 18, 10, 22);
    static SKPath Four() => Joined(Both(), Turned(Both(), 90));
    static SKPath Plus() => Joined(Round(15, 5, 17, 27, 0.8f), Round(5, 15, 27, 17, 0.8f));
    static SKPath Stop()
    {
        var ring = new SKPath { FillType = SKPathFillType.EvenOdd };
        ring.AddCircle(16, 16, 10); ring.AddCircle(16, 16, 6.8f);
        return Joined(ring, Turned(Round(14.4f, 8, 17.6f, 24, 0.5f), -45));
    }

    /// <summary>Where it points, on the square of 32.</summary>
    public static SKPoint Hot(int style, PointerKind kind) => kind switch
    {
        PointerKind.Arrow or PointerKind.Starting or PointerKind.Help => style == 7 ? new(8, 8) : new(2, 2),
        PointerKind.Hand => style == 7 ? new(16, 16) : new(12, 2),
        _ => new(16, 16)
    };

    static SKPath Shape(int style, PointerKind kind)
    {
        if (style == 7 && kind is PointerKind.Arrow or PointerKind.Starting or PointerKind.Help) { var dot = new SKPath(); dot.AddCircle(8, 8, 5.5f); return dot; }
        if (style == 7 && kind == PointerKind.Hand)
        {
            var ring = new SKPath { FillType = SKPathFillType.EvenOdd };
            ring.AddCircle(16, 16, 9); ring.AddCircle(16, 16, 6.5f); ring.AddCircle(16, 16, 3);
            return ring;
        }
        return kind switch
        {
            PointerKind.Hand => Hand(), PointerKind.Text => Beam(), PointerKind.Cross => Plus(),
            PointerKind.SizeWide => Both(), PointerKind.SizeTall => Turned(Both(), 90), PointerKind.SizeFall => Turned(Both(), 45), PointerKind.SizeRise => Turned(Both(), -45),
            PointerKind.Move => Four(), PointerKind.No => Stop(), _ => Arrow()
        };
    }

    /// <summary>Fills a shape the way of the style, with its edge and shadow.</summary>
    static void Painted(SKCanvas g, SKPath path, int style, SKColor color)
    {
        bool pale = (color.Red * 299 + color.Green * 587 + color.Blue * 114) / 1000 > 200;
        SKColor edge = style switch { 2 => new(20, 20, 22), 3 or 7 => pale ? new(30, 30, 34) : SKColors.White, 5 => new(255, 255, 255, 240), 6 => color, _ => SKColors.White };
        SKColor fill = style switch { 2 => SKColors.White, 3 or 7 => color, 5 => new(255, 255, 255, 80), 6 => new(16, 16, 22), _ => new(18, 18, 20) };
        using var paint = new SKPaint { IsAntialias = true, StrokeJoin = SKStrokeJoin.Round };
        // A soft shadow, and for neon a glow in its color.
        using (var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, style == 6 ? 1.8f : 0.9f))
        {
            paint.MaskFilter = blur;
            paint.Style = SKPaintStyle.StrokeAndFill;
            paint.StrokeWidth = style == 6 ? 3.6f : 2.2f;
            paint.Color = style == 6 ? color.WithAlpha(210) : new(0, 0, 0, style == 5 ? (byte)120 : (byte)75);
            g.Save();
            // Glass shows what is behind it, so nothing of the shadow lies under it.
            if (style == 5) g.ClipPath(path, SKClipOperation.Difference, true);
            g.Translate(0, style == 6 ? 0 : 0.9f);
            g.DrawPath(path, paint);
            g.Restore();
            paint.MaskFilter = null;
        }
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 2.6f;
        paint.Color = edge;
        g.DrawPath(path, paint);
        if (style == 5) { using var hole = new SKPaint { BlendMode = SKBlendMode.Clear, IsAntialias = true }; g.DrawPath(path, hole); }
        paint.Style = SKPaintStyle.Fill;
        paint.Color = fill;
        if (style is 4 or 5)
        {
            var box = path.TightBounds;
            paint.Color = SKColors.White;
            paint.Shader = SKShader.CreateLinearGradient(new(box.Left, box.Top), new(box.Right, box.Bottom),
                style == 4 ? [new(0x3A, 0x37, 0x32), new(0xA8, 0x9A, 0x8C), new(0xE6, 0xD8, 0xC8)] : [new(255, 255, 255, 150), new(190, 215, 255, 50), new(255, 255, 255, 105)],
                SKShaderTileMode.Clamp);
        }
        g.DrawPath(path, paint);
        paint.Shader?.Dispose();
        // Glass keeps a thin dark line outside, or it would be lost on white.
        if (style == 5)
        {
            paint.Shader = null;
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 0.6f;
            paint.Color = new(0, 0, 0, 120);
            using var stroke = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = 2.8f, StrokeJoin = SKStrokeJoin.Round };
            using var around = new SKPath();
            stroke.GetFillPath(path, around);
            using var outer = path.Op(around, SKPathOp.Union);
            if (outer != null) g.DrawPath(outer, paint);
        }
    }

    static void Spinner(SKCanvas g, int style, SKColor color, float x, float y, float r, int frame)
    {
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
        var box = new SKRect(x - r, y - r, x + r, y + r);
        var lit = style switch { 3 or 6 or 7 => color, 4 => new SKColor(0xE6, 0xD8, 0xC8), _ => SKColors.White };
        paint.StrokeWidth = r * 0.62f; paint.Color = new(0, 0, 0, 90); g.DrawCircle(x, y, r, paint);
        paint.StrokeWidth = r * 0.42f; paint.Color = new(30, 30, 34, 235); g.DrawCircle(x, y, r, paint);
        paint.Color = lit; g.DrawArc(box, frame * 360f / Frames - 90, 105, false, paint);
    }

    /// <summary>Draws one pointer on the square of 32.</summary>
    public static void Draw(SKCanvas g, int style, PointerKind kind, SKColor color, int frame = 0)
    {
        if (kind == PointerKind.Wait) { Spinner(g, style, color, 16, 16, 9, frame); return; }
        using (var path = Shape(style, kind)) Painted(g, path, style, color);
        if (kind == PointerKind.Starting) Spinner(g, style, color, 23, 23, 5.5f, frame);
        if (kind != PointerKind.Help) return;
        using var back = new SKPaint { IsAntialias = true, Color = style == 3 ? color : new(30, 30, 34) };
        g.DrawCircle(23, 22, 6.5f, back);
        using var ink = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.7f, StrokeCap = SKStrokeCap.Round, Color = SKColors.White };
        g.DrawCircle(23, 22, 6.5f, ink);
        using var mark = new SKPath();
        mark.MoveTo(21, 20.4f); mark.CubicTo(21, 17.6f, 25.2f, 17.8f, 25, 20.2f); mark.CubicTo(25, 21.8f, 23, 21.8f, 23, 23.5f);
        g.DrawPath(mark, ink);
        g.DrawPoint(23, 25.8f, ink);
    }

    /// <summary>One pointer as a picture of so many dots each way, colors not multiplied by how solid they are.</summary>
    public static byte[] Pixels(int style, PointerKind kind, SKColor color, int side, int frame = 0, SKBitmap? own = null)
    {
        using var picture = new SKBitmap(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var g = new SKCanvas(picture))
        {
            g.Clear(SKColors.Transparent);
            if (own != null) { using var image = SKImage.FromBitmap(own); g.DrawImage(image, Fitted(own, side), new SKSamplingOptions(SKCubicResampler.Mitchell)); }
            else { g.Scale(side / 32f); Draw(g, style, kind, color, frame); }
        }
        var info = picture.Info.WithAlphaType(SKAlphaType.Unpremul);
        var bytes = new byte[info.BytesSize];
        var held = System.Runtime.InteropServices.GCHandle.Alloc(bytes, System.Runtime.InteropServices.GCHandleType.Pinned);
        try { picture.PeekPixels().ReadPixels(info, held.AddrOfPinnedObject(), info.RowBytes); }
        finally { held.Free(); }
        return bytes;
    }

    /// <summary>Where a picture of their own sits in the square: as large as fits, from the top left, no larger than the pointer's 32.</summary>
    public static SKRect Fitted(SKBitmap own, int side)
    {
        float s = side / (float)Math.Max(own.Width, own.Height);
        return SKRect.Create(0, 0, own.Width * s, own.Height * s);
    }

    /// <summary>The bytes of a .cur file with one picture.</summary>
    public static byte[] Cur(byte[] bgra, int side, int hotX, int hotY)
    {
        int mask = (side + 31) / 32 * 4 * side, data = 40 + side * side * 4 + mask;
        var file = new MemoryStream();
        var w = new BinaryWriter(file);
        w.Write((ushort)0); w.Write((ushort)2); w.Write((ushort)1);
        w.Write((byte)(side >= 256 ? 0 : side)); w.Write((byte)(side >= 256 ? 0 : side)); w.Write((byte)0); w.Write((byte)0);
        w.Write((ushort)Math.Clamp(hotX, 0, side - 1)); w.Write((ushort)Math.Clamp(hotY, 0, side - 1)); w.Write(data); w.Write(22);
        w.Write(40); w.Write(side); w.Write(side * 2); w.Write((ushort)1); w.Write((ushort)32); w.Write(0); w.Write(side * side * 4); w.Write(0L); w.Write(0L);
        for (int y = side - 1; y >= 0; y--) w.Write(bgra, y * side * 4, side * 4);
        w.Write(new byte[mask]);
        return file.ToArray();
    }

    /// <summary>The bytes of a .ani file: the same pointer in turn.</summary>
    public static byte[] Ani(IReadOnlyList<byte[]> frames)
    {
        static void Chunk(BinaryWriter w, string id, byte[] body)
        {
            w.Write(System.Text.Encoding.ASCII.GetBytes(id)); w.Write(body.Length); w.Write(body);
            if (body.Length % 2 != 0) w.Write((byte)0);
        }
        var head = new MemoryStream();
        var h = new BinaryWriter(head);
        // Its size, frames, steps, no size of its own, each for 3/60 of a second, as icons.
        foreach (int n in new[] { 36, frames.Count, frames.Count, 0, 0, 0, 0, 3, 1 }) h.Write(n);
        var list = new MemoryStream();
        var l = new BinaryWriter(list);
        l.Write("fram"u8);
        foreach (var f in frames) Chunk(l, "icon", f);
        var all = new MemoryStream();
        var a = new BinaryWriter(all);
        a.Write("ACON"u8);
        Chunk(a, "anih", head.ToArray());
        Chunk(a, "LIST", list.ToArray());
        var file = new MemoryStream();
        Chunk(new BinaryWriter(file), "RIFF", all.ToArray());
        return file.ToArray();
    }

    /// <summary>The file of one pointer, and whether it moves.</summary>
    public static (byte[] File, bool Moves) Make(Settings s, PointerKind kind, int side, SKBitmap? own = null)
    {
        if (own != null)
        {
            var at = Fitted(own, side);
            var (x, y) = s.Tip;
            return (Cur(Pixels(0, kind, default, side, 0, own), side, (int)(x * at.Width), (int)(y * at.Height)), false);
        }
        var hot = Hot(s.Cursor, kind);
        byte[] One(int frame) => Cur(Pixels(s.Cursor, kind, s.CursorInk, side, frame), side, (int)Math.Round(hot.X * side / 32), (int)Math.Round(hot.Y * side / 32));
        return kind is PointerKind.Wait or PointerKind.Starting ? (Ani([.. Enumerable.Range(0, Frames).Select(One)]), true) : (One(0), false);
    }
}
