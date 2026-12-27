using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The page about the desktop: its widgets, its clock, its wallpaper, and whole looks.</summary>
public sealed partial class NotchView
{
    static readonly string[] DeskParts = ["Widgets", "Clock", "Wallpaper", "Looks"];
    public int DeskPart { get; set; }
    readonly Parted _desk = new(4);
    static readonly string[] AllDeskRows = ["Clock on the desktop", "Its color", "Any other color", "Its size", "Weather with the clock", "Music with the clock", "Its screen"];
    /// <summary>Only worth asking with more than one.</summary>
    public static bool ManyScreens => Settings.ScreensHere.Length > 1;
    const float StyleTop = 50, MapW = 224, MapH = 126, StyleW = (R - L - MapW - 2 * Gap) / 2, StyleH = (MapH - Gap) / 2, RowsAt = StyleTop + MapH + 34;
    static string[] DeskRows => ManyScreens ? AllDeskRows : AllDeskRows[..^1];
    /// <summary>How high the part "Looks" is below the switch. Whoever draws it sets it.</summary>
    double LooksHeight => 200;

    double DeskHeight => Below + DeskPart switch { 0 => WidgetsHeight, 1 => RowsAt + DeskRows.Length * RowH + 8, 2 => WallsHeight, _ => LooksHeight };

    /// <summary>What the clock on the desktop looks like now.</summary>
    public DeskLook DeskLook => new(Math.Clamp(Settings.DeskStyle, 0, DeskClock.Styles.Length - 1), Clock, Settings.DeskInk, ClockLines(2), CultureInfo.CurrentCulture) { Above = ClockLines(1), Family = Settings.Font, Hours = Settings.Hours, More = Settings.DeskExtras, Accent = Settings.Accent == Look.Own ? Settings.OwnColour : Look.Colour(Settings.Accent) };

    /// <summary>What is written above the clock (1) or below it (2). The weather comes before the music.</summary>
    string ClockLines(int where) => DeskLook.Lines(
        Settings.DeskWeather == where && Weather is { } w ? $"{w.Degrees:0}°  {w.Words}" : "",
        Settings.DeskMusic == where && Music is { Playing: true } t ? t.Artist == "" ? t.Title : t.Title + ", " + t.Artist : "");

    void DeskPage(SKCanvas g, double a)
    {
        Switcher(g, DeskParts, _desk.Pill, Do.DeskPart, a);
        InParts(g, _desk, DeskPart, a, (g, part, x) => Lowered(g, Below, () => { if (part == 0) WidgetsPart(g, x); else if (part == 1) DeskClocks(g, x); else if (part == 2) DeskWalls(g, x); else LooksPart(g, x); }));
    }

    /// <summary>The screen with the clock on it, the four styles beside it, and everything else about it below.</summary>
    void DeskClocks(SKCanvas g, double a)
    {
        var ink = Settings.DeskInk;
        // A dark clock can only be seen on something light.
        double on = Seen("desk on", Settings.Desk), light = Seen("desk dark ink", Look.On(ink) == White && ink.Red + ink.Green + ink.Blue < 250);
        DeskMap(g, a, on);
        for (int n = 0; n < DeskClock.Styles.Length; n++)
        {
            int i = n;
            var at = SKRect.Create(L + MapW + Gap + i % 2 * (StyleW + Gap), StyleTop + i / 2 * (StyleH + Gap), StyleW, StyleH);
            Arrive(g, Page.Desktop, i + 1, p =>
            {
                Push(g, at, Do.DeskStyle, i);
                Plate(g, at, a * p, Seen("desk style " + i, Settings.DeskStyle == i) * on, Do.DeskStyle, i);
                using (var paper = Ink(White, a * p * light * 0.8)) g.DrawRoundRect(SKRect.Inflate(at, -4, -4), 8, 8, paper);
                var look = new DeskLook(i, Clock, ink, "", CultureInfo.CurrentCulture);
                var room = DeskClock.Room(look);
                float s = Math.Min((StyleW - 12) / (room.Width - 2 * DeskClock.Edge), (StyleH - 14) / (room.Height - 2 * DeskClock.Edge));
                using var seen = new SKPaint { Color = White.WithAlpha((byte)(255 * a * p * Lerp(0.6, 1, on))) };
                g.SaveLayer(at, seen);
                g.Translate(at.MidX, at.MidY);
                g.Scale(s);
                g.Translate(-room.Width / 2, -room.Height / 2);
                DeskClock.Draw(g, look, false);
                g.Restore();
                g.Restore();
            });
            Spot(at, Do.DeskStyle, i);
        }
        // Its name, or that of the one that is pointed at.
        int named = Array.FindIndex(DeskClock.Styles, s => Hover(Do.DeskStyle, Array.IndexOf(DeskClock.Styles, s)) > 0.5);
        float below = StyleTop + MapH + 18, middle = L + MapW + Gap + StyleW + Gap / 2;
        Turn(g, "desk style name", DeskClock.Styles[named < 0 ? Math.Clamp(Settings.DeskStyle, 0, DeskClock.Styles.Length - 1) : named], a, new SKRect(L + MapW + 4, below - 16, R + 4, below + 8), (word, k) => Text.Draw(g, word, middle - Text.Width(word, 12, SKFontStyleWeight.Normal) / 2, below, 12, White, k * 0.72));
        var rows = DeskRows;
        for (int i = 0; i < rows.Length; i++)
        {
            int row = Settings.Find(rows[i]);
            float cy = RowsAt + 16 + i * RowH;
            Arrive(g, Page.Desktop, i + 2, p => Option(g, row, cy, a * p));
        }
    }

    /// <summary>What hangs behind the clock, as far as we know it.</summary>
    void Behind(SKCanvas g, SKRect at, double a)
    {
        var picture = Settings.Wall switch { "" => null, "own" => OwnWall, var id => Small(Wallpapers.Find(id)) ?? OldLook };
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

    static readonly (float X, float Y)[] PlaceAt = [(0.5f, 0.5f), (0.5f, 0.17f), (0.5f, 0.83f), (0.16f, 0.17f), (0.16f, 0.5f), (0.16f, 0.83f), (0.84f, 0.17f), (0.84f, 0.5f), (0.84f, 0.83f)];

    /// <summary>A small screen. A click on one of its nine places puts the clock there.</summary>
    void DeskMap(SKCanvas g, double a, double on)
    {
        var at = SKRect.Create(L, StyleTop, MapW, MapH);
        int row = Settings.Find("Its place"), place = Settings.DeskPlace;
        Arrive(g, Page.Desktop, 0, p =>
        {
            using var round = new SKRoundRect(at, 12);
            g.Save();
            g.ClipRoundRect(round, SKClipOperation.Intersect, true);
            Behind(g, at, a * p * 0.9);
            g.Restore();
            using (var line = Line(White, a * p * 0.25, 1.2)) g.DrawRoundRect(round, line);
            for (int i = 0; i < PlaceAt.Length; i++)
            {
                float x = at.Left + PlaceAt[i].X * MapW, y = at.Top + PlaceAt[i].Y * MapH;
                double hover = Hover(Do.Setting, row * 10 + i);
                using var dot = Ink(White, a * p * Lerp(0.4, 1, hover));
                g.DrawCircle(x, y, Lerp(2, 5, hover) * Lerp(1, 0.6, Press(Do.Setting, row * 10 + i)), dot);
            }
            // The clock as it will be, only smaller. It glides from place to place.
            var look = DeskLook with { Above = "", Below = "" };
            var room = DeskClock.Room(look);
            float tall = room.Height - 2 * DeskClock.Edge, wide = room.Width - 2 * DeskClock.Edge, most = Math.Min((MapW - 12) / wide, (MapH - 10) / tall);
            float s = Math.Min(most, MapH / 1080 * (float)Ease("desk map size", Settings.DeskSize, 18) / 100);
            float halfX = s * wide / 2 / MapW, halfY = s * tall / 2 / MapH, edge = 0.045f;
            // The same sum as for the real one.
            (float X, float Y) part = place switch { 1 => (0.5f, 0.24f), 2 => (0.5f, 0.84f), 3 => (0, 0), 4 => (0, 0.5f), 5 => (0, 1), 6 => (1, 0), 7 => (1, 0.5f), 8 => (1, 1), _ => (0.5f, 0.5f) };
            float tx = place == 9 ? (float)Settings.DeskX : edge + halfX + part.X * (1 - 2 * edge - 2 * halfX), ty = place == 9 ? (float)Settings.DeskY : edge + halfY + part.Y * (1 - 2 * edge - 2 * halfY);
            (tx, ty) = (Math.Clamp(tx, Math.Min(halfX, 0.5f), Math.Max(1 - halfX, 0.5f)), Math.Clamp(ty, Math.Min(halfY, 0.5f), Math.Max(1 - halfY, 0.5f)));
            float cx = at.Left + (float)Ease("desk map x", tx, 11) * MapW, cy = at.Top + (float)Ease("desk map y", ty, 11) * MapH;
            double under = place < PlaceAt.Length ? Hover(Do.Setting, row * 10 + place) : 0, held = place < PlaceAt.Length ? Press(Do.Setting, row * 10 + place) : 0;
            using var seen = Ink(White, a * p * Lerp(0.4, 1, on));
            g.SaveLayer(at, seen);
            g.Translate(cx, cy);
            g.Scale(s * (Calm ? 1 : Lerp(1, 1.06, under) * Lerp(1, 0.9, held)));
            g.Translate(-room.Width / 2, -room.Height / 2);
            DeskClock.Draw(g, look);
            g.Restore();
        });
        for (int i = 0; i < PlaceAt.Length; i++) Spot(SKRect.Create(at.Left + i switch { 0 or 1 or 2 => 1, 3 or 4 or 5 => 0, _ => 2 } * MapW / 3, at.Top + i switch { 0 or 4 or 7 => 1, 1 or 3 or 6 => 0, _ => 2 } * MapH / 3, MapW / 3, MapH / 3), Do.Setting, row * 10 + i);
        double can = Seen("desk move", Settings.Desk);
        int kept = _hot.Count;
        float below = at.Bottom + 18;
        Text.Draw(g, "Click a place", L + 4, below, 12, White, a * 0.5);
        Quietly(g, "Move it yourself", at.Right - 2, below, a * can, Do.DeskMove);
        if (!Settings.Desk) _hot.RemoveRange(kept, _hot.Count - kept);
    }

    /// <summary>The plate of something that can be chosen, with a white edge once it is.</summary>
    void Plate(SKCanvas g, SKRect at, double a, double chosen, Do what, int which)
    {
        Tile(g, at, 12, a, 0.1 + 0.07 * Hover(what, which));
        if (chosen > 0.01) using (var edge = Line(White, a * chosen, 2)) g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(at, -1, -1), 11), edge);
    }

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
