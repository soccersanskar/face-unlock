using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What the clock on the desktop shows, and how.</summary>
/// <param name="Below">A line with the weather and what plays, or nothing.</param>
public sealed record DeskLook(int Style, DateTime Clock, SKColor Colour, string Below, CultureInfo Culture);

/// <summary>
/// The clock on the desktop. It knows nothing about Windows. Everything is centred around the middle at the top, and
/// drawn for a screen of 1080 points high.
/// </summary>
public static class DeskClock
{
    public static readonly string[] Styles = ["Day", "Time", "Stacked", "Dial"];
    const SKFontStyleWeight Light = SKFontStyleWeight.Light, Regular = SKFontStyleWeight.Normal, Semi = SKFontStyleWeight.SemiBold;
    const int Soft = 8; // its font, one of Text.Families
    /// <summary>Room around it, for its soft shadow.</summary>
    public const float Edge = 26;

    /// <summary>
    /// Our own capital letters, for a height of 100: how wide each is, and what it is made of. A part is a filled shape,
    /// a line of 17 when it starts with ~, or something cut away when it starts with -.
    /// </summary>
    static readonly Dictionary<char, (float Wide, string[] Parts)> Letters = new()
    {
        ['A'] = (100, ["M50 0 L100 100 H80 L50 39 L20 100 H0 Z", "-M54 70 H100 V79 H54 Z", "M68 79 H89.5 L100 100 H80 Z"]),
        ['B'] = (84, ["~M0 8.5 H54 A20.75 20.75 0 0 1 54 50 H0", "~M54 50 A20.75 20.75 0 0 1 54 91.5 H14", "-M-1 -1 L17 17 H-1 Z"]),
        ['C'] = (88, ["~M50 8.5 A41.5 41.5 0 1 0 50 91.5 A41.5 41.5 0 1 0 50 8.5 Z", "-M54 50 L96 6 H110 V102 H96 Z"]),
        ['D'] = (88, ["~M0 8.5 H38 A41.5 41.5 0 0 1 38 91.5 H0", "-M-1 -1 L17 17 H-1 Z", "-M-1 101 L17 83 H-1 Z"]),
        ['E'] = (74, ["M0 0 H74 V17 H17 Z", "M0 41.5 H74 V58.5 H0 Z", "M17 83 H74 V100 H0 Z"]),
        ['F'] = (74, ["M0 0 H74 V17 H17 Z", "M0 48 H72 V65 H17 V100 H0 Z"]),
        ['G'] = (94, ["~M50 8.5 A41.5 41.5 0 1 0 50 91.5 A41.5 41.5 0 1 0 50 8.5 Z", "-M56 47 L96 6 H110 V47 Z", "M56 47 H94 V64 H56 Z"]),
        ['H'] = (84, ["M0 0 L17 15 V100 H0 Z", "M67 0 H84 V100 H67 Z", "M29 41.5 H70 V58.5 H29 Z"]),
        ['I'] = (17, ["M0 0 L17 15 V85 L0 100 Z"]),
        ['J'] = (66, ["~M57.5 0 V58.5 A33 33 0 0 1 24.5 91.5 H0", "-M-1 101 L17 83 H-1 Z"]),
        ['K'] = (84, ["M0 0 L17 15 V100 H0 Z", "M61 0 H84 L43 50 L84 100 H61 L22 50 Z"]),
        ['L'] = (68, ["M0 0 L17 15 V83 H68 V100 H0 Z"]),
        ['M'] = (104, ["M0 0 L60 51 L104 0 V100 H87 V46 L60 76 L0 25 Z"]),
        ['N'] = (88, ["M0 0 L71 62 V0 H88 V100 L0 24 Z"]),
        ['O'] = (100, ["~M50 8.5 A41.5 41.5 0 1 0 50 91.5 A41.5 41.5 0 1 0 50 8.5 Z"]),
        ['P'] = (80, ["~M0 8.5 H47 A24.5 24.5 0 0 1 47 57.5 H17 V100", "-M-1 -1 L17 17 H-1 Z", "-M0 40 H8.5 V101 H0 Z"]),
        ['Q'] = (104, ["~M50 8.5 A41.5 41.5 0 1 0 50 91.5 A41.5 41.5 0 1 0 50 8.5 Z", "M56 58 H79 L104 100 H81 Z"]),
        ['R'] = (82, ["~M0 8.5 H48 A24.5 24.5 0 0 1 48 57.5 H47", "-M-1 -1 L17 17 H-1 Z", "M29.5 49 H53 L82 100 H61 Z"]),
        ['S'] = (80, ["~M80 8.5 H29.25 A20.75 20.75 0 0 0 29.25 50 H50.75 A20.75 20.75 0 0 1 50.75 91.5 H0", "-M81 -1 L63 17 H81 Z", "-M-1 101 L17 83 H-1 Z"]),
        ['T'] = (76, ["M0 0 H76 V17 H38 V100 H21 V17 H17 Z"]),
        ['U'] = (86, ["~M8.5 0 V57 A34.5 34.5 0 0 0 77.5 57 V0", "-M-1 -1 L17 15 V-1 Z", "-M66 -1 H90 V26 L66 40 Z"]),
        ['V'] = (100, ["M0 0 H20 L50 61 L80 0 H100 L50 100 Z", "-M56 22 H110 V31 H56 Z"]),
        ['W'] = (142, ["M0 0 H20 L45 58 L71 0 L97 58 L122 0 H142 L97 100 L71 42 L45 100 Z", "-M100 22 H146 V31 H100 Z"]),
        ['X'] = (92, ["M0 0 H22 L92 100 H70 Z", "M70 0 H92 L62 43 L51 27 Z", "M30 57 L41 73 L22 100 H0 Z"]),
        ['Y'] = (100, ["M78 0 H100 L22 100 H0 Z", "M0 0 H22 L60 51 L49 65 Z"]),
        ['Z'] = (82, ["M0 0 H82 L25 83 H82 V100 H0 L57 17 H17 Z"])
    };
    static readonly Dictionary<char, SKPath> Shapes = [];
    const float Between = 74, Cap = 64;

    static SKPath Shape(char letter)
    {
        if (Shapes.TryGetValue(letter, out var known)) return known;
        var all = new SKPath();
        foreach (var part in Letters[letter].Parts)
        {
            using var one = SKPath.ParseSvgPathData(part.TrimStart('~', '-'))!;
            using var line = Stroke(SKColors.White, 17, 1);
            using var filled = part[0] == '~' ? line.GetFillPath(one) : new SKPath(one);
            var next = all.Op(filled, part[0] == '-' ? SKPathOp.Difference : SKPathOp.Union);
            if (next == null) continue;
            all.Dispose();
            all = next;
        }
        return Shapes[letter] = all;
    }

    static string Weekday(DeskLook l) => l.Clock.ToString("dddd", l.Culture).ToUpper(l.Culture);
    static bool Ours(string word) => word.All(Letters.ContainsKey);
    static float DayWide(string word, float cap) => Ours(word) ? (word.Sum(c => Letters[c].Wide) + Between * (word.Length - 1)) * cap / 100 : Spaced(word, cap * 1.4f, Semi, cap * 0.5f);
    static float Spaced(string text, float size, SKFontStyleWeight weight, float gap) => text.Sum(c => Text.Width(c.ToString(), size, weight, Soft)) + gap * (text.Length - 1);

    static string Day(DeskLook l) => (l.Culture.TwoLetterISOLanguageName == "en" ? l.Clock.ToString("dd  MMMM,  yyyy.", l.Culture) : l.Clock.ToString("D", l.Culture).Replace(l.Clock.ToString("dddd", l.Culture), "").Trim(' ', ',', '.')).ToUpper(l.Culture);

    /// <summary>How much room it takes at size 1, with the edge around it.</summary>
    public static SKSize Room(DeskLook l)
    {
        var (w, h) = l.Style switch
        {
            0 => (Math.Max(DayWide(Weekday(l), Cap), Spaced(Day(l), DateSize, Semi, 1.6f)), 196f),
            1 => (Math.Max(Text.Width(Times.Digits(l.Clock), 150, Light, Soft), Text.Width(LongDay(l), 25, Regular, Soft)), 178f),
            2 => (Math.Max(Text.Width("00", 190, Semi, Soft), Text.Width(LongDay(l), 22, Regular, Soft)), 352f),
            _ => (Math.Max(236, Text.Width(LongDay(l), 22, Regular, Soft)), 286f)
        };
        if (l.Below != "") (w, h) = (Math.Max(w, Math.Min(Text.Width(l.Below, 17, Regular, Soft), 620)), h + 34);
        return new(w + 2 * Edge, h + 2 * Edge);
    }

    const float DateSize = 26;
    static string LongDay(DeskLook l) => l.Clock.ToString(l.Culture.TwoLetterISOLanguageName == "en" ? "dddd, MMMM d" : "dddd, " + l.Culture.DateTimeFormat.MonthDayPattern, l.Culture);

    /// <summary>Draws it with its shadow, so that it can be read on a light picture too.</summary>
    public static void Draw(SKCanvas g, DeskLook l, bool shadow = true)
    {
        var room = Room(l);
        g.Save();
        g.Translate(room.Width / 2, Edge);
        if (shadow)
        {
            // A black clock gets no dark cloud around it.
            bool dark = Look.On(l.Colour) == SKColors.White && l.Colour.Red + l.Colour.Green + l.Colour.Blue < 200;
            using var soft = new SKPaint { ImageFilter = SKImageFilter.CreateDropShadowOnly(0, 2, 7, 7, (dark ? SKColors.White : SKColors.Black).WithAlpha(90)) };
            g.SaveLayer(soft);
            Parts(g, l, room.Height - 2 * Edge);
            g.Restore();
        }
        Parts(g, l, room.Height - 2 * Edge);
        g.Restore();
    }

    static void Parts(SKCanvas g, DeskLook l, float high)
    {
        var c = l.Colour;
        void Middle(string text, float y, float size, SKFontStyleWeight weight, double a = 1) => Text.Draw(g, text, -Text.Width(text, size, weight, Soft) / 2, y, size, c, a, weight, family: Soft);
        void Wide(string text, float y, float size, float gap)
        {
            float x = -Spaced(text, size, Semi, gap) / 2;
            foreach (var letter in text) x += Text.Draw(g, letter.ToString(), x, y, size, c, 1, Semi, family: Soft) + gap;
        }
        if (l.Style == 0)
        {
            var day = Weekday(l);
            if (Ours(day)) Word(g, day, Cap, c); else Wide(day, Cap, Cap * 1.4f, Cap * 0.5f);
            Wide(Day(l), 123, DateSize, 1.6f);
            Wide("-  " + Times.Full(l.Clock).ToUpper(l.Culture) + "  -", 187, DateSize - 1, 1.6f);
        }
        else if (l.Style == 1)
        {
            Middle(Times.Digits(l.Clock), 114, 150, Light);
            Middle(LongDay(l), 168, 25, Regular, 0.95);
        }
        else if (l.Style == 2)
        {
            var parts = Times.Digits(l.Clock).Split(':', '.');
            Middle(parts[0].PadLeft(2, '0'), 144, 190, Semi);
            Middle(parts[^1], 298, 190, Semi, 0.62);
            Middle(LongDay(l), 344, 22, Regular);
        }
        else
        {
            const float r = 116;
            g.Save();
            g.Translate(0, r + 2);
            using (var ring = Stroke(c, 2.6f, 0.55)) g.DrawCircle(0, 0, r, ring);
            for (int i = 0; i < 12; i++)
            {
                using var tick = Stroke(c, i % 3 == 0 ? 4.4f : 2.6f, i % 3 == 0 ? 1 : 0.6);
                tick.StrokeCap = SKStrokeCap.Round;
                g.DrawLine(0, -r + 14, 0, -r + (i % 3 == 0 ? 29 : 22), tick);
                g.RotateDegrees(30);
            }
            double hours = l.Clock.Hour % 12 + l.Clock.Minute / 60.0;
            Hand((float)hours * 30, 56, 8);
            Hand(l.Clock.Minute * 6, 86, 5);
            using (var hub = new SKPaint { Color = c, IsAntialias = true }) g.DrawCircle(0, 0, 7.5f, hub);
            g.Restore();
            Middle(LongDay(l), 278, 22, Regular);

            void Hand(float turned, float length, float thick)
            {
                g.Save();
                g.RotateDegrees(turned);
                using var line = Stroke(c, thick, 1);
                line.StrokeCap = SKStrokeCap.Round;
                g.DrawLine(0, 0, 0, -length, line);
                g.Restore();
            }
        }
        if (l.Below == "") return;
        float room = Math.Min(Text.Width(l.Below, 17, Regular, Soft), 620);
        Text.Draw(g, l.Below, -room / 2, high - 6, 17, c, 0.9, Regular, 621, Soft);
    }

    static void Word(SKCanvas g, string word, float cap, SKColor colour)
    {
        g.Save();
        g.Scale(cap / 100);
        g.Translate(-DayWide(word, 100) / 2, 0);
        using var ink = new SKPaint { Color = colour, IsAntialias = true };
        foreach (var letter in word)
        {
            g.DrawPath(Shape(letter), ink);
            g.Translate(Letters[letter].Wide + Between, 0);
        }
        g.Restore();
    }

    static SKPaint Stroke(SKColor c, float width, double alpha) => new() { Color = c.WithAlpha((byte)(255 * alpha)), Style = SKPaintStyle.Stroke, StrokeWidth = width, IsAntialias = true };
}
