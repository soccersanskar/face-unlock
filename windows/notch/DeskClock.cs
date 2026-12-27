using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What the clock on the desktop shows, and how.</summary>
/// <param name="Below">The lines under it, such as the weather and what plays, one after the other. Nothing for none.</param>
public sealed record DeskLook(int Style, DateTime Clock, SKColor Colour, string Below, CultureInfo Culture)
{
    /// <summary>The lines over it.</summary>
    public string Above { get; init; } = "";
    public ClockExtras More { get; init; } = new();
    public SKColor Accent { get; init; } = SKColors.White;
    /// <summary>The font and the way of the hours that were chosen. Without them, those of whatever was drawn last.</summary>
    public int? Family { get; init; }
    public int? Hours { get; init; }

    /// <summary>Several lines as one text.</summary>
    public static string Lines(params IEnumerable<string> all) => string.Join('\n', all.Where(l => l != "").Select(l => l.ReplaceLineEndings(" ")));
}

/// <summary>
/// The clock on the desktop. It knows nothing about Windows. Everything is centred around the middle at the top, and
/// drawn for a screen of 1080 points high.
/// </summary>
public static class DeskClock
{
    public static readonly string[] Styles = ["Day", "Time", "Stacked", "Dial", "Two cities"];
    const SKFontStyleWeight Light = SKFontStyleWeight.Light, Regular = SKFontStyleWeight.Normal, Semi = SKFontStyleWeight.SemiBold;
    const int Soft = 8; // the font it comes with, one of Text.Families
    /// <summary>One font for everything, but not for the day clock: its letters are what it is. The others take a chosen one.</summary>
    static int Font(DeskLook l) => l.Style != 0 && (l.Family ?? Text.Family) is > 0 and var chosen ? chosen : Soft;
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
    static float DayWide(string word, float cap, int font) => Ours(word) && font == Soft ? (word.Sum(c => Letters[c].Wide) + Between * (word.Length - 1)) * cap / 100 : Spaced(word, cap * 1.4f, Semi, cap * 0.5f, font);
    static float Spaced(string text, float size, SKFontStyleWeight weight, float gap, int font) => text.Sum(c => Text.Width(c.ToString(), size, weight, font)) + gap * (text.Length - 1);

    static string Day(DeskLook l) => (l.Culture.TwoLetterISOLanguageName == "en" ? l.Clock.ToString("dd  MMMM,  yyyy.", l.Culture) : l.Clock.ToString("D", l.Culture).Replace(l.Clock.ToString("dddd", l.Culture), "").Trim(' ', ',', '.')).ToUpper(l.Culture);

    /// <summary>One thing of the face: how high it is, how wide, and how it draws itself from its own top.</summary>
    sealed record Piece(float High, float Wide, Action<SKCanvas> Draw);

    /// <summary>What the face is made of, top to bottom. What is switched off isn't there, and the rest moves up.</summary>
    static List<Piece> Pieces(DeskLook l)
    {
        var x = l.More;
        int font = Font(l);
        if (l.Hours is { } way) Times.Way = way;
        var c = l.Colour;
        var second = x.DateInk switch { 1 => SKColors.White, 2 => SKColors.Black, 3 => l.Accent, _ => c };
        float k = x.DateSize / 100f;
        var all = new List<Piece>();
        Piece Middle(string text, float high, float baseline, float size, SKFontStyleWeight weight, SKColor ink, double a = 1) =>
            new(high, Text.Width(text, size, weight, font), g => Text.Draw(g, text, -Text.Width(text, size, weight, font) / 2, baseline, size, ink, a, weight, family: font));
        Piece Wide(string text, float high, float baseline, float size, float gap, SKColor ink) =>
            new(high, Spaced(text, size, Semi, gap, font), g =>
            {
                float at = -Spaced(text, size, Semi, gap, font) / 2;
                foreach (var letter in text) at += Text.Draw(g, letter.ToString(), at, baseline, size, ink, 1, Semi, family: font) + gap;
            });
        Piece Date(float high, float baseline, float size, SKFontStyleWeight weight, double a = 1) => Middle(LongDay(l), high * k, baseline * k, size * k, weight, second, a);

        switch (l.Style)
        {
            case 0:
                var day = Weekday(l);
                if (x.Name)
                    all.Add(Ours(day) && font == Soft ? new(Cap, DayWide(day, Cap, font), g => Word(g, day, Cap, c)) : Wide(day, Cap, Cap, Cap * 1.4f, Cap * 0.5f, c));
                if (x.Date) all.Add(Wide(Day(l), 59 * k, 59 * k, DateSize * k, 1.6f, second));
                if (x.Time) all.Add(Wide("-  " + Times.Full(l.Clock).ToUpper(l.Culture) + "  -", 73, 64, DateSize - 1, 1.6f, c));
                break;
            case 1:
                if (x.Time) all.Add(Middle(Times.Digits(l.Clock), 124, 114, 150, Light, c));
                if (x.Date) all.Add(Date(54, 44, 25, Regular, 0.95));
                break;
            case 2:
                var parts = Times.Digits(l.Clock).Split(':', '.');
                if (x.Time)
                {
                    all.Add(Middle(parts[0].PadLeft(2, '0'), 144, 144, 190, Semi, c));
                    all.Add(Middle(parts[^1], 154, 154, 190, Semi, c, 0.62));
                }
                if (x.Date) all.Add(Date(54, 46, 22, Regular));
                break;
            case 3:
                if (x.Time) all.Add(new(234, 236, g => Dial(g, l)));
                if (x.Date) all.Add(Date(52, 44, 22, Regular));
                break;
            default:
                if (x.Time) all.Add(Cities(l, font));
                if (x.Date) all.Add(Date(48, 36, 22, Regular));
                break;
        }
        return all;
    }

    /// <summary>The second city's choices, and what Windows calls their time.</summary>
    public static readonly (string Name, string Zone)[] Places =
    [
        ("London", "Europe/London"), ("New York", "America/New_York"), ("Los Angeles", "America/Los_Angeles"), ("Toronto", "America/Toronto"), ("Paris", "Europe/Paris"),
        ("Dubai", "Asia/Dubai"), ("Mumbai", "Asia/Kolkata"), ("Singapore", "Asia/Singapore"), ("Tokyo", "Asia/Tokyo"), ("Sydney", "Australia/Sydney")
    ];

    static Piece Cities(DeskLook l, int font)
    {
        var (name, zone) = Places[Math.Clamp(l.More.City, 0, Places.Length - 1)];
        DateTime there;
        try { there = TimeZoneInfo.ConvertTime(DateTime.SpecifyKind(l.Clock, DateTimeKind.Local), TimeZoneInfo.FindSystemTimeZoneById(zone)); }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException) { there = l.Clock; }
        const float each = 250;
        return new(150, 2 * each, g =>
        {
            One(g, -each / 2, Times.Digits(l.Clock), "Here", 1);
            One(g, each / 2, Times.Digits(there), name, 0.8);
            using var line = new SKPaint { Color = l.Colour.WithAlpha(80), IsAntialias = true };
            g.DrawRect(SKRect.Create(-0.75f, 26, 1.5f, 100), line);
        });
        void One(SKCanvas g, float x, string time, string under, double a)
        {
            Text.Draw(g, time, x - Text.Width(time, 82, Light, font) / 2, 88, 82, l.Colour, a, Light, family: font);
            Text.Draw(g, under, x - Text.Width(under, 24, Semi, font) / 2, 128, 24, l.Colour, a, Semi, family: font);
        }
    }

    /// <summary>How much room it takes at size 1, with the edge around it.</summary>
    public static SKSize Room(DeskLook l)
    {
        var pieces = Pieces(l);
        float w = pieces.Select(p => p.Wide).DefaultIfEmpty(236).Max(), h = pieces.Sum(p => p.High);
        float room = Math.Max(w, LineRoom);
        foreach (var line in Of(l.Above).Concat(Of(l.Below))) w = Math.Max(w, Math.Min(LineWide(l, line), room));
        return new(w + 2 * Edge, h + Lines(l.Above, l).High + Lines(l.Below, l).High + 2 * Edge);
    }

    // ---- the lines above and below it ----

    /// <summary>A longer line gets an ellipsis, unless the clock itself is wider than this.</summary>
    const float LineRoom = 500;
    static string[] Of(string lines) => lines == "" ? [] : lines.Split('\n');
    /// <summary>How the date of each style is written. The other lines are written in just the same way.</summary>
    static (float Size, SKFontStyleWeight Weight, float Gap, double Alpha) Written(int style) => style switch { 0 => (DateSize, Semi, 1.6f, 1), 1 => (25, Regular, 0, 0.95), _ => (22, Regular, 0, 1) };
    /// <summary>How far one line is from the next, and how much all of them take.</summary>
    static (float Pitch, float High) Lines(string lines, DeskLook l)
    {
        int n = Of(lines).Length;
        float pitch = Written(l.Style).Size * (l.Style == 0 ? 1.7f : 1.5f);
        return (pitch, n == 0 ? 0 : n * pitch + (l.Style == 0 ? 20 : 6));
    }
    static string AsWritten(DeskLook l, string line) => l.Style == 0 ? line.ToUpper(l.Culture) : line;
    /// <summary>Some scripts join their letters, so those can't be moved apart.</summary>
    static bool Apart(string text) => !text.Any(c => c is >= '\u0590' and < '\u1100' or >= '\uFB1D' and < '\uFE00' or >= '\uFE70' and < '\uFEFF');
    static IEnumerable<string> Signs(string text) { var all = StringInfo.GetTextElementEnumerator(text); while (all.MoveNext()) yield return all.GetTextElement(); }
    static float LineWide(DeskLook l, string line)
    {
        var (size, weight, gap, _) = Written(l.Style);
        line = AsWritten(l, line);
        int font = Font(l);
        return gap > 0 && Apart(line) ? Signs(line).Sum(c => Text.Width(c, size, weight, font) + gap) - gap : Text.Width(line, size, weight, font);
    }

    static void Line(SKCanvas g, DeskLook l, string line, float baseline, float room)
    {
        var (size, weight, gap, alpha) = Written(l.Style);
        line = AsWritten(l, line);
        float wide = LineWide(l, line);
        int font = Font(l);
        if (gap == 0 || !Apart(line)) { Text.Draw(g, line, -Math.Min(wide, room) / 2, baseline, size, l.Colour, alpha, weight, room + 1, font); return; }
        var all = Signs(line).ToList();
        if (wide > room)
        {
            float dots = Text.Width("…", size, weight, font);
            while (all.Count > 1 && (wide > room - dots - gap || all[^1] is " " or ",")) { wide -= Text.Width(all[^1], size, weight, font) + gap; all.RemoveAt(all.Count - 1); }
            all.Add("…");
            wide += dots + gap;
        }
        float x = -wide / 2;
        foreach (var letter in all) x += Text.Draw(g, letter, x, baseline, size, l.Colour, alpha, weight, family: font) + gap;
    }

    const float DateSize = 26;
    static string LongDay(DeskLook l) => l.Clock.ToString(l.Culture.TwoLetterISOLanguageName == "en" ? "dddd, MMMM d" : "dddd, " + l.Culture.DateTimeFormat.MonthDayPattern, l.Culture);

    /// <summary>Draws it with its shadow, so that it can be read on a light picture too.</summary>
    public static void Draw(SKCanvas g, DeskLook l, bool shadow = true)
    {
        var room = Room(l);
        var x = l.More;
        g.Save();
        if (x.Solid < 100) { using var thin = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * Math.Clamp(x.Solid, 10, 100) / 100)) }; g.SaveLayer(thin); }
        if (x.Behind > 0)
        {
            using var plate = new SKPaint { Color = (x.Behind == 1 ? SKColors.Black : SKColors.White).WithAlpha(x.Behind == 1 ? (byte)115 : (byte)135), IsAntialias = true };
            g.DrawRoundRect(SKRect.Create(4, 4, room.Width - 8, room.Height - 8), 30, 30, plate);
        }
        g.Translate(room.Width / 2, Edge);
        if (shadow && x.Shadow > 0)
        {
            // A black clock gets no dark cloud around it.
            bool dark = Look.On(l.Colour) == SKColors.White && l.Colour.Red + l.Colour.Green + l.Colour.Blue < 200, strong = x.Shadow > 1;
            using var soft = new SKPaint { ImageFilter = SKImageFilter.CreateDropShadowOnly(0, 2, strong ? 9 : 7, strong ? 9 : 7, (dark ? SKColors.White : SKColors.Black).WithAlpha(strong ? (byte)200 : (byte)90)) };
            g.SaveLayer(soft);
            Parts(g, l, room.Height - 2 * Edge);
            g.Restore();
        }
        Parts(g, l, room.Height - 2 * Edge);
        if (x.Solid < 100) g.Restore();
        g.Restore();
    }

    static void Parts(SKCanvas g, DeskLook l, float high)
    {
        float room = Math.Max(Room(l with { Above = "", Below = "" }).Width - 2 * Edge, LineRoom), size0 = Written(l.Style).Size;
        var (above, below) = (Of(l.Above), Of(l.Below));
        var (pitch, top) = Lines(l.Above, l);
        for (int i = 0; i < above.Length; i++) Line(g, l, above[i], size0 * 0.8f + i * pitch, room);
        for (int i = 0; i < below.Length; i++) Line(g, l, below[i], high - (below.Length - 1 - i) * pitch - size0 * 0.3f, room);
        g.Save();
        g.Translate(0, top);
        foreach (var piece in Pieces(l))
        {
            piece.Draw(g);
            g.Translate(0, piece.High);
        }
        g.Restore();
    }

    static void Dial(SKCanvas g, DeskLook l)
    {
        var c = l.Colour;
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

    static void Word(SKCanvas g, string word, float cap, SKColor colour)
    {
        g.Save();
        g.Scale(cap / 100);
        g.Translate(-DayWide(word, 100, Soft) / 2, 0);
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
