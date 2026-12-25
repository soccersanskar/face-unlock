using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The page about the desktop: its clock, and its wallpaper.</summary>
public sealed partial class NotchView
{
    static readonly string[] DeskParts = ["Clock", "Place", "Wallpaper"];
    public int DeskPart { get; set; }
    readonly Parted _desk = new(3);
    static readonly string[] DeskRows = ["Clock on the desktop", "Its color", "Any other color", "Its size"], PlaceRows = ["Weather and music below it", "Its screen"];
    /// <summary>Only worth asking with more than one.</summary>
    public static bool ManyScreens => Settings.ScreensHere.Length > 1;
    /// <summary>Small pictures of our own wallpapers, once they are drawn.</summary>
    public SKImage?[] Walls { get; set; } = new SKImage?[Wallpapers.Names.Length];
    /// <summary>One is being drawn or put on.</summary>
    public int Hanging { get; set; } = -1;
    /// <summary>A small one of their own picture.</summary>
    public SKImage? OwnWall { get; set; }
    const float StyleH = 62, StyleTop = 50, WallH = 56;
    const float ShownH = 104, ShownTop = StyleTop + StyleH + 28, RowsAt = ShownTop + ShownH + 6, MapW = 224, MapH = 126;
    static string[] RowsOfPlace => ManyScreens ? PlaceRows : PlaceRows[..1];

    double DeskHeight => Below + (DeskPart == 0 ? RowsAt + DeskRows.Length * RowH + 8 : DeskPart == 1 ? StyleTop + MapH + 8 + RowsOfPlace.Length * RowH + 32 : StyleTop + 3 * (WallH + 26) + 32);

    /// <summary>What the clock on the desktop looks like now.</summary>
    public DeskLook DeskLook => new(Math.Clamp(Settings.DeskStyle, 0, DeskClock.Styles.Length - 1), Clock, Settings.DeskInk, Settings.DeskMore ? BelowClock : "", CultureInfo.CurrentCulture);

    string BelowClock
    {
        get
        {
            var weather = Weather is { } w ? $"{w.Degrees:0}°  {w.Words}" : "";
            var song = Music is { Playing: true } t ? t.Artist == "" ? t.Title : t.Title + ", " + t.Artist : "";
            return weather != "" && song != "" ? weather + "   ·   " + song : weather + song;
        }
    }

    void DeskPage(SKCanvas g, double a)
    {
        Switcher(g, DeskParts, _desk.At, i => _desk.In[i], Do.DeskPart, a);
        InParts(g, _desk, DeskPart, a, (part, x) => Lowered(g, Below, () => { if (part == 0) DeskClocks(g, x); else if (part == 1) DeskMap(g, x); else DeskWalls(g, x); }));
    }

    void DeskClocks(SKCanvas g, double a)
    {
        int count = DeskClock.Styles.Length;
        float wide = (R - L - (count - 1) * Gap) / count;
        var ink = Settings.DeskInk;
        // A dark clock can only be seen on something light.
        double on = Seen("desk on", Settings.Desk), light = Seen("desk dark ink", Look.On(ink) == White && ink.Red + ink.Green + ink.Blue < 250);
        for (int n = 0; n < count; n++)
        {
            int i = n;
            var at = SKRect.Create(L + i * (wide + Gap), StyleTop, wide, StyleH);
            Arrive(g, Page.Desktop, i, p =>
            {
                Push(g, at, Do.DeskStyle, i);
                Plate(g, at, a * p, Seen("desk style " + i, Settings.DeskStyle == i) * on, Do.DeskStyle, i);
                using (var paper = Ink(White, a * p * light * 0.8)) g.DrawRoundRect(SKRect.Inflate(at, -4, -4), 8, 8, paper);
                var look = new DeskLook(i, Clock, ink, "", CultureInfo.CurrentCulture);
                var room = DeskClock.Room(look);
                float s = Math.Min((wide - 12) / (room.Width - 2 * DeskClock.Edge), (StyleH - 16) / (room.Height - 2 * DeskClock.Edge));
                using var seen = new SKPaint { Color = White.WithAlpha((byte)(255 * a * p * Lerp(0.6, 1, on))) };
                g.SaveLayer(at, seen);
                g.Translate(at.MidX, at.MidY);
                g.Scale(s);
                g.Translate(-room.Width / 2, -room.Height / 2);
                DeskClock.Draw(g, look, false);
                g.Restore();
                g.Restore();
                Name(g, DeskClock.Styles[i], at, a * p, Seen("desk style " + i, Settings.DeskStyle == i) * on);
            });
            Spot(new SKRect(at.Left, at.Top, at.Right, at.Bottom + 18), Do.DeskStyle, i);
        }
        Arrive(g, Page.Desktop, 2, p => Shown(g, SKRect.Create(L, ShownTop, R - L, ShownH), a * p));
        for (int i = 0; i < DeskRows.Length; i++)
        {
            int row = Settings.Find(DeskRows[i]);
            float cy = RowsAt + 16 + i * RowH;
            Arrive(g, Page.Desktop, i + 3, p => Option(g, row, cy, a * p));
        }
    }

    /// <summary>What hangs behind the clock, as far as we know it.</summary>
    void Behind(SKCanvas g, SKRect at, double a)
    {
        var picture = Settings.Wall == "own" ? OwnWall : Array.IndexOf(Wallpapers.Names, Settings.Wall) is >= 0 and var i ? Walls[i] : null;
        double there = Seen("shown wall", picture != null, 9);
        using (var sky = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new(at.Left, at.Top), new(at.Right, at.Bottom), [new(58, 74, 104), new(112, 96, 132), new(168, 128, 120)], SKShaderTileMode.Clamp) })
        {
            sky.Color = White.WithAlpha((byte)(255 * a));
            g.DrawRect(at, sky);
        }
        if (picture == null) return;
        float s = Math.Max(at.Width / picture.Width, at.Height / picture.Height), w = at.Width / s, h = at.Height / s;
        using var paint = Ink(White, a * there);
        g.DrawImage(picture, SKRect.Create((picture.Width - w) / 2, (picture.Height - h) / 2, w, h), at, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
    }

    /// <summary>The clock as it will be, with its colour, and larger or smaller with its size.</summary>
    void Shown(SKCanvas g, SKRect at, double a)
    {
        using var round = new SKRoundRect(at, 12);
        g.Save();
        g.ClipRoundRect(round, SKClipOperation.Intersect, true);
        Behind(g, at, a);
        var look = DeskLook with { Below = "" };
        var room = DeskClock.Room(look);
        float most = Math.Min((at.Width - 16) / (room.Width - 2 * DeskClock.Edge), (at.Height - 14) / (room.Height - 2 * DeskClock.Edge));
        float size = most * Lerp(0.36, 1, Ease("shown size", Ramp(Settings.DeskSize, 50, 200), 18));
        using (var seen = Ink(White, a * Lerp(0.4, 1, Seen("desk on", Settings.Desk))))
        {
            g.SaveLayer(at, seen);
            g.Translate(at.MidX, at.MidY);
            g.Scale(size);
            g.Translate(-room.Width / 2, -room.Height / 2);
            DeskClock.Draw(g, look);
            g.Restore();
        }
        g.Restore();
    }

    static readonly (float X, float Y)[] PlaceAt = [(0.5f, 0.5f), (0.5f, 0.17f), (0.5f, 0.83f), (0.16f, 0.17f), (0.16f, 0.5f), (0.16f, 0.83f), (0.84f, 0.17f), (0.84f, 0.5f), (0.84f, 0.83f)];

    /// <summary>A small screen. A click on one of its nine places puts the clock there.</summary>
    void DeskMap(SKCanvas g, double a)
    {
        var at = SKRect.Create(-MapW / 2, StyleTop, MapW, MapH);
        int row = Settings.Find("Its place"), place = Settings.DeskPlace;
        double on = Seen("desk on", Settings.Desk);
        Arrive(g, Page.Desktop, 0, p =>
        {
            using var round = new SKRoundRect(at, 12);
            g.Save();
            g.ClipRoundRect(round, SKClipOperation.Intersect, true);
            Behind(g, at, a * p * 0.75);
            g.Restore();
            using (var edge = Line(White, a * p * 0.25, 1.2)) g.DrawRoundRect(round, edge);
            for (int i = 0; i < PlaceAt.Length; i++)
            {
                float x = at.Left + PlaceAt[i].X * MapW, y = at.Top + PlaceAt[i].Y * MapH;
                double hover = Hover(Do.Setting, row * 10 + i);
                using var dot = Ink(White, a * p * Lerp(0.55, 1, hover));
                g.DrawCircle(x, y, Lerp(3, 5.5, hover) * Lerp(1, 0.6, Press(Do.Setting, row * 10 + i)), dot);
            }
            // The clock glides from place to place.
            var (tx, ty) = place < PlaceAt.Length ? PlaceAt[place] : ((float)Math.Clamp(Settings.DeskX, 0.14, 0.86), (float)Math.Clamp(Settings.DeskY, 0.16, 0.84));
            float cx = at.Left + (float)Ease("desk map x", tx, 11) * MapW, cy = at.Top + (float)Ease("desk map y", ty, 11) * MapH;
            double under = place < PlaceAt.Length ? Math.Max(Hover(Do.Setting, row * 10 + place), 0) : 0, held = place < PlaceAt.Length ? Press(Do.Setting, row * 10 + place) : 0;
            g.Save();
            g.Translate(cx, cy);
            g.Scale(Calm ? 1 : Lerp(1, 1.06, under) * Lerp(1, 0.9, held));
            g.Translate(-cx, -cy);
            var plate = SKRect.Create(cx - 29, cy - 14, 58, 28);
            using (var back = Ink(White, a * p * Lerp(0.45, 1, on))) g.DrawRoundRect(plate, 8, 8, back);
            var look = new DeskLook(Settings.DeskStyle, Clock, SKColors.Black, "", CultureInfo.CurrentCulture);
            var room = DeskClock.Room(look);
            float s = Math.Min(50 / (room.Width - 2 * DeskClock.Edge), 22 / (room.Height - 2 * DeskClock.Edge));
            using var seen = Ink(White, a * p);
            g.SaveLayer(plate, seen);
            g.Translate(cx, cy);
            g.Scale(s);
            g.Translate(-room.Width / 2, -room.Height / 2);
            DeskClock.Draw(g, look, false);
            g.Restore();
            g.Restore();
        });
        for (int i = 0; i < PlaceAt.Length; i++) Spot(SKRect.Create(at.Left + i switch { 0 or 1 or 2 => 1, 3 or 4 or 5 => 0, _ => 2 } * MapW / 3, at.Top + i switch { 0 or 4 or 7 => 1, 1 or 3 or 6 => 0, _ => 2 } * MapH / 3, MapW / 3, MapH / 3), Do.Setting, row * 10 + i);
        var rows = RowsOfPlace;
        float from = at.Bottom + 8;
        for (int i = 0; i < rows.Length; i++)
        {
            int which = Settings.Find(rows[i]);
            float cy = from + 16 + i * RowH;
            Arrive(g, Page.Desktop, i + 1, p => Option(g, which, cy, a * p));
        }
        float below = from + rows.Length * RowH + 14;
        Text.Draw(g, "Click a place, or put it anywhere yourself.", L + 4, below, 12, White, a * 0.5);
        double can = Seen("desk move", Settings.Desk);
        int kept = _hot.Count;
        Quietly(g, "Move it", R - 2, below, a * can, Do.DeskMove);
        if (!Settings.Desk) _hot.RemoveRange(kept, _hot.Count - kept);
    }

    void DeskWalls(SKCanvas g, double a)
    {
        const int across = 4;
        float wide = (R - L - (across - 1) * Gap) / across;
        // Their own comes first, and then ours.
        for (int n = -1; n < Wallpapers.Names.Length; n++)
        {
            int i = n, place = n + 1;
            bool own = i < 0;
            var (what, which, name) = own ? (Do.OwnWall, 0, "Your own") : (Do.Wall, i, Wallpapers.Names[i]);
            var at = SKRect.Create(L + place % across * (wide + Gap), StyleTop + place / across * (WallH + 26), wide, WallH);
            Arrive(g, Page.Desktop, place, p =>
            {
                Push(g, at, what, which);
                double chosen = Seen("wall " + i, Settings.Wall == (own ? "own" : name));
                Plate(g, at, a * p, 0, what, which);
                var small = own ? OwnWall : Walls[i];
                double there = Seen("wall drawn " + i, small != null, 9);
                if (small != null)
                {
                    using var round = new SKRoundRect(at, 12);
                    g.Save();
                    g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                    using var paint = Ink(White, a * p * there * Lerp(1, 0.45, Seen("wall hangs " + i, !own && Hanging == i)));
                    float s = Math.Max(at.Width / small.Width, at.Height / small.Height), w = at.Width / s, h = at.Height / s;
                    g.DrawImage(small, SKRect.Create((small.Width - w) / 2, (small.Height - h) / 2, w, h), at, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
                    using (var light = Ink(White, a * p * 0.1 * Hover(what, which))) g.DrawRect(at, light);
                    g.Restore();
                }
                if (own)
                {
                    using (var disc = Ink(SKColors.Black, a * p * there * 0.5)) g.DrawCircle(at.MidX, at.MidY, 13, disc);
                    using var plus = Line(White, a * p * Lerp(0.8, 1, Hover(what, which)), 2);
                    g.DrawLine(at.MidX - 7, at.MidY, at.MidX + 7, at.MidY, plus);
                    g.DrawLine(at.MidX, at.MidY - 7, at.MidX, at.MidY + 7, plus);
                }
                if (chosen > 0.01) using (var edge = Line(White, a * p * chosen, 2)) g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(at, -1, -1), 11), edge);
                g.Restore();
                Name(g, name, at, a * p, own ? 1 : chosen);
            });
            Spot(new SKRect(at.Left, at.Top, at.Right, at.Bottom + 18), what, which);
        }
        float y = StyleTop + 3 * (WallH + 26) + 14;
        Text.Draw(g, "Click the plus for any picture on this PC.", L + 4, y, 12, White, a * 0.5);
        double back = Seen("wall back", Settings.WallBefore != "");
        int from = _hot.Count;
        Quietly(g, "Put my old one back", R - 2, y, a * back, Do.OldWall);
        if (Settings.WallBefore == "") _hot.RemoveRange(from, _hot.Count - from);
    }

    /// <summary>The plate of something that can be chosen, with a white edge once it is.</summary>
    void Plate(SKCanvas g, SKRect at, double a, double chosen, Do what, int which)
    {
        Tile(g, at, 12, a, 0.1 + 0.07 * Hover(what, which));
        if (chosen > 0.01) using (var edge = Line(White, a * chosen, 2)) g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(at, -1, -1), 11), edge);
    }

    static void Name(SKCanvas g, string name, SKRect at, double a, double chosen) =>
        Text.Draw(g, name, at.MidX - Text.Width(name, 11.5f, SKFontStyleWeight.Normal) / 2, at.Bottom + 15, 11.5f, White, a * Lerp(0.55, 1, chosen));

    // ---- a file on its way to the phone ----

    /// <summary>The code for the phone's camera, or null when nothing is being sent.</summary>
    public bool[,]? PhoneCode { get; set { if (value != null) _lastCode = value; field = value; } }
    public string PhoneFile { get; set; } = "";
    public DateTime PhoneUntil { get; set; }
    /// <summary>What the phone did last: nothing yet, "opened" or "sent".</summary>
    public string PhoneSaid { get; set; } = "";
    bool Phoning => PhoneCode != null;
    bool PhoneThere => Phoning && !Dropping;
    bool[,]? _lastCode;

    /// <summary>Takes the place of the files. True once those are no longer seen.</summary>
    bool PhoneFace(SKCanvas g, ref double a)
    {
        double seen = Seen("phone", Phoning, 12);
        if (seen < 0.01 || _lastCode is not { } code) return false;
        int from = _hot.Count;
        double x = a * Ramp(seen, 0.4, 1);
        Soft(g, Ramp(seen, 0.4, 1), 0, 8, new SKRect(L - 10, Top - 10, R + 10, 200), () =>
        {
            const float side = 132;
            var plate = SKRect.Create(L, Top, side, side);
            using (var back = Ink(White, x)) g.DrawRoundRect(plate, 14, 14, back);
            int n = code.GetLength(0);
            float dot = (side - 18) / n;
            using (var ink = new SKPaint { Color = SKColors.Black.WithAlpha((byte)(255 * x)), IsAntialias = false })
            using (var all = new SKPath())
            {
                for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) if (code[r, c]) all.AddRect(SKRect.Create(plate.Left + 9 + c * dot, plate.Top + 9 + r * dot, dot, dot));
                g.DrawPath(all, ink);
            }
            float left = plate.Right + 20, room = R - left;
            var title = PhoneSaid == "sent" ? "It's on your phone" : PhoneSaid == "opened" ? "Your phone found it" : "Point your phone's camera at it";
            Turn(g, "phone title", title, x, new SKRect(left - 4, Top, R + 4, Top + 30), (words, k) => Text.Draw(g, words, left, Top + 22, 15, White, k, Semi, room));
            Text.Draw(g, PhoneFile, left, Top + 43, 12.5f, White, x * 0.7, room: room);
            double min = Math.Max(1, Math.Ceiling((PhoneUntil - Clock.ToUniversalTime()).TotalMinutes));
            Text.Draw(g, $"Same Wi-Fi, {min:0} min left", left, Top + 62, 12.5f, White, x * 0.5, room: room);
            Pill(g, SKRect.Create(left, plate.Bottom - 34, 96, 34), PhoneSaid == "sent" ? "Done" : "Stop", x, Do.EndPhone, strong: true);
        });
        if (!Phoning) _hot.RemoveRange(from, _hot.Count - from);
        a *= 1 - Ramp(seen, 0, 0.5);
        return a < 0.01;
    }
}
