using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The page of the pointer: how it looks now, the styles to choose from, and a picture of their own.</summary>
public sealed partial class NotchView
{
    /// <summary>Their own picture, if it's one that can be shown, as the window read it.</summary>
    public SKImage? PointerPicture { get; set; }

    void CursorBlocks(List<Block> all)
    {
        all.Add(new("", [new("pointer show", "Preview", "", 118, PointerShow) { Words = "cursor pointer preview mouse" }], false));
        all.Add(new("Style", [new("pointers", "Pointer", "", 188, PointerTiles) { Row = Settings.Find("Pointer"), Words = "cursor pointer mouse " + string.Join(' ', Pointers.Styles) }], false));
    }

    /// <summary>Their own picture, after the style, its color and its size.</summary>
    void CursorOwnBlock(List<Block> all)
    {
        bool png = Settings.CursorPicture.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
        var own = new List<Entry>
        {
            Link("pointer pick", "Your own picture", Settings.CursorPicture == "" ? "A PNG, CUR or ANI file takes the arrow's place" : "Yours is the arrow now", "Choose", new(Do.Window, WinPointerPick)),
            Link("pointer drop", "Take your picture out", "", "Remove", new(Do.Window, WinPointerDrop), Settings.CursorPicture != "")
        };
        own.Add(new("pointer tip", "Where it points", "", 196, PointerTipPicker) { There = png && PointerPicture != null });
        all.Add(new("Your own", own));
    }

    static readonly PointerKind[] Shown3 = [PointerKind.Arrow, PointerKind.Hand, PointerKind.Text];

    /// <summary>One pointer drawn so that its square of 32 has this side.</summary>
    void PointerAt(SKCanvas g, int style, PointerKind kind, float x, float y, float side, double a)
    {
        if (a < 0.01) return;
        using var layer = new SKPaint { Color = White.WithAlpha((byte)(255 * Math.Clamp(a, 0, 1))) };
        g.SaveLayer(SKRect.Create(x - 6, y - 6, side + 12, side + 12), layer);
        g.Translate(x, y);
        g.Scale(side / 32);
        // Windows' own is shown as its white arrow with a black edge.
        Pointers.Draw(g, style == 0 ? 2 : style, kind, Settings.CursorInk);
        g.Restore();
    }

    /// <summary>The pointer as it is now, large, on light and on dark.</summary>
    void PointerShow(SKCanvas g, SKRect at, double a)
    {
        float half = (at.Width - 10) / 2;
        float grow = (float)Ease("pointer grow", 40 * Pointers.Sizes[Math.Clamp(Settings.CursorSize, 0, 3)] + 12, 12);
        for (int side = 0; side < 2; side++)
        {
            var box = SKRect.Create(at.Left + side * (half + 10), at.Top + 4, half, 108);
            using (var back = Ink(side == 0 ? new SKColor(236, 236, 240) : new SKColor(44, 44, 50), a)) g.DrawRoundRect(box, 16, 16, back);
            for (int k = 0; k < 3; k++)
            {
                float x = box.Left + box.Width * (2 * k + 1) / 6 - grow / 2, y = box.MidY - grow / 2;
                if (k == 0 && PointerPicture is { } own)
                {
                    using var paint = new SKPaint { Color = White.WithAlpha((byte)(255 * a)) };
                    float s = grow / Math.Max(own.Width, own.Height);
                    g.DrawImage(own, SKRect.Create(x, y, own.Width * s, own.Height * s), new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
                }
                else PointerAt(g, Settings.Cursor, Shown3[k], x, y, grow, a);
            }
        }
    }

    void PointerTiles(SKCanvas g, SKRect at, double a)
    {
        int row = Settings.Find("Pointer"), now = Settings.Cursor;
        const int across = 4;
        float wide = (at.Width - (across - 1) * 8) / across;
        for (int i = 0; i < Pointers.Styles.Length; i++)
        {
            var box = SKRect.Create(at.Left + i % across * (wide + 8), at.Top + i / across * 94, wide, 62);
            int which = row * 10 + i;
            double on = Seen("pointer " + i, now == i, 16), hover = Hover(Do.Setting, which);
            Push(g, box, Do.Setting, which);
            using (var back = Ink(new SKColor(110, 114, 128), a * (0.55 + 0.2 * hover))) g.DrawRoundRect(box, 14, 14, back);
            PointerAt(g, i, PointerKind.Arrow, box.MidX - 30, box.MidY - 17, 34, a);
            PointerAt(g, i, PointerKind.Hand, box.MidX - 2, box.MidY - 16, 34, a);
            Chosen_(g, box, 14, a * on);
            g.Restore();
            NameUnder(this, g, Pointers.Styles[i], box, a, on);
            Spot(SKRect.Create(box.Left - 4, box.Top - 5, wide + 8, 90), Do.Setting, which);
        }
        Stopping("row " + row, SKRect.Inflate(SKRect.Create(at.Left, at.Top, at.Width, 156), 6, 6), default, 18, row);
    }

    /// <summary>Their picture, large: a click says where it points.</summary>
    void PointerTipPicker(SKCanvas g, SKRect at, double a)
    {
        Write(g, "Click the spot that should point", at.Left + WinIn, at.Top + 22, 12.5f, a * 0.62, room: at.Width - 2 * WinIn);
        if (PointerPicture is not { } own) return;
        var box = SKRect.Create(at.MidX - 76, at.Top + 34, 152, 152);
        using (var back = Ink(new SKColor(110, 114, 128), a * 0.5)) g.DrawRoundRect(box, 12, 12, back);
        float s = 144f / Math.Max(own.Width, own.Height);
        var picture = SKRect.Create(box.Left + 4, box.Top + 4, own.Width * s, own.Height * s);
        using (var paint = new SKPaint { Color = White.WithAlpha((byte)(255 * a)) }) g.DrawImage(own, picture, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
        const int cells = 16;
        float w = picture.Width / cells, h = picture.Height / cells;
        for (int y = 0; y < cells; y++)
            for (int x = 0; x < cells; x++) Spot(SKRect.Create(picture.Left + x * w, picture.Top + y * h, w, h), Do.Window, WinTip + y * cells + x);
        var (tx, ty) = Settings.Tip;
        float cx = picture.Left + tx * picture.Width, cy = picture.Top + ty * picture.Height;
        using (var under = Line(SKColors.Black, a * 0.6, 3.5f)) g.DrawCircle(cx, cy, 6, under);
        using (var ring = Line(White, a, 1.8f)) g.DrawCircle(cx, cy, 6, ring);
    }
}
