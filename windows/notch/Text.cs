using System.Globalization;
using HarfBuzzSharp;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace FaceUnlock.Notch;

/// <summary>Draws text in one of the fonts that come along, and in one of Windows' fonts for the letters they don't have.</summary>
public static class Text
{
    static readonly Dictionary<string, SKTypeface> Faces = [];
    static readonly Dictionary<nint, HarfBuzzSharp.Font> Shapers = [];
    /// <summary>A line that is ready to be drawn. While something moves it's asked for in every frame, and shaping it again is most of the work.</summary>
    sealed class Ready : IDisposable
    {
        /// <summary>Each run as outlines, or as letters where it comes from one of Windows' fonts, whose signs may have colours.</summary>
        public readonly List<(SKPath? Outline, SKTextBlob? Letters, float At)> Runs = [];
        public float Wide, Small; // Small: how high a small letter is
        public void Dispose() { foreach (var (outline, letters, _) in Runs) { outline?.Dispose(); letters?.Dispose(); } }
    }
    // Pictures of the screen are read on other threads, and some of those write on them.
    [ThreadStatic] static Dictionary<(string, float, float, SKFontStyleWeight, int), Ready>? _ready;
    [ThreadStatic] static Dictionary<(string, SKTypeface), float>? _widths;
    /// <summary>Some letters are smaller than others at the same size. This evens that out.</summary>
    static readonly Dictionary<nint, float> Evened = [];

    /// <summary>What can be chosen. The names of the files are the same.</summary>
    public static readonly string[] Families = ["Inter", "Rounded", "Modern", "Serif", "Mono", "Narrow", "Digital", "Pixel", "Soft"];
    static readonly float[] Grown = [1, 1.02f, 1, 1.1f, 0.93f, 1.13f, 1, 1.02f, 1.04f];
    /// <summary>The one for everything that doesn't ask for another.</summary>
    public static int Family { get; set; }
    /// <summary>How strong second lines are, which are drawn at 0.62. On glass that wouldn't be enough, so all that is fainter than the main text is lifted with them.</summary>
    public static double Second { get; set; } = 0.62;

    /// <summary>How dark the soft shadow around the letters is, for a surface that is as clear as glass. 0 is none.</summary>
    public static double Shade { get; set; }

    /// <summary>Large letters have a cut of their own, with finer details and closer together.</summary>
    static SKTypeface Face(SKFontStyleWeight weight, float size, int family = -1)
    {
        family = Math.Clamp(family < 0 ? Family : family, 0, Families.Length - 1);
        var cut = weight < SKFontStyleWeight.Normal ? "Light" : weight < SKFontStyleWeight.Medium || weight < SKFontStyleWeight.SemiBold && family != 0 ? "Regular" : weight < SKFontStyleWeight.SemiBold ? "Medium" : weight < SKFontStyleWeight.Bold ? "SemiBold" : "Bold";
        if (Families[family] == "Pixel" && cut == "Light") cut = "Regular"; // the thinnest there is
        var name = family == 0 && cut == "SemiBold" && size >= 19 ? "InterDisplay-SemiBold" : Families[family] + "-" + cut;
        if (Faces.TryGetValue(name, out var face)) return face;
        using var file = typeof(Text).Assembly.GetManifestResourceStream(name);
        var made = file == null ? null : SKTypeface.FromStream(file);
        if (made != null) Evened[made.Handle] = Grown[family];
        return Faces[name] = made ?? SKFontManager.Default.MatchFamily("Segoe UI", new SKFontStyle(weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)) ?? SKTypeface.Default;
    }

    static SKFont Font(SKTypeface face, float size) => new(face, size) { Edging = SKFontEdging.Antialias, Subpixel = true, Hinting = SKFontHinting.None };

    static readonly SKMaskFilter Around = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 3);
    const int Unit = 2048;
    static readonly Feature[] Even = [new(new Tag('t', 'n', 'u', 'm'), 1)];
    static bool Counts(string text) { foreach (char c in text) if (!(char.IsAsciiDigit(c) || c is ':' or '%' or '-' or '\u00B0')) return false; return true; }

    /// <summary>The letters as the font wants them, and where each goes at size 1.</summary>
    static (ushort[] Glyphs, SKPoint[] At, float Width) Shape(string text, SKTypeface face) { var (glyphs, at, wide, _) = Shaped(text, face); return (glyphs, at, wide); }
    static (ushort[] Glyphs, SKPoint[] At, float Width, int[] Of) Shaped(string text, SKTypeface face)
    {
        if (!Shapers.TryGetValue(face.Handle, out var font))
        {
            var stream = face.OpenStream(out int index); // let go of by the blob, once that is done with it
            using var blob = stream.ToHarfBuzzBlob();
            var hb = new Face(blob, index) { Index = index, UnitsPerEm = face.UnitsPerEm };
            font = Shapers[face.Handle] = new HarfBuzzSharp.Font(hb);
            font.SetScale(Unit, Unit);
            font.SetFunctionsOpenType();
        }
        using var letters = new HarfBuzzSharp.Buffer();
        letters.AddUtf16(text);
        letters.GuessSegmentProperties();
        // A number that counts would tremble if its digits weren't equally wide.
        font.Shape(letters, Counts(text) ? Even : []);
        var info = letters.GlyphInfos;
        var place = letters.GlyphPositions;
        var glyphs = new ushort[info.Length];
        var at = new SKPoint[info.Length];
        var of = new int[info.Length];
        float x = 0;
        for (int i = 0; i < info.Length; i++)
        {
            (glyphs[i], of[i]) = ((ushort)info[i].Codepoint, (int)info[i].Cluster);
            at[i] = new(x + place[i].XOffset / (float)Unit, -place[i].YOffset / (float)Unit);
            x += place[i].XAdvance / (float)Unit;
        }
        return (glyphs, at, x, of);
    }

    /// <summary>Not every font has Greek or Cyrillic letters, but Inter does.</summary>
    static SKTypeface? Inter(int c, SKTypeface main) => Face(main.FontWeight >= 600 ? SKFontStyleWeight.SemiBold : SKFontStyleWeight.Normal, 12, 0) is var inter && inter.GetGlyph(c) != 0 ? inter : null;

    /// <summary>Splits text wherever the font has to change.</summary>
    static List<(string, SKTypeface)> Split(string text, SKTypeface main)
    {
        var runs = new List<(string, SKTypeface)>();
        int from = 0;
        SKTypeface? now = null;
        for (int i = 0; i < text.Length;)
        {
            var part = StringInfo.GetNextTextElement(text, i);
            int c = char.IsSurrogatePair(part, 0) ? char.ConvertToUtf32(part, 0) : part[0];
            var want = now != null && (part == " " || now.GetGlyph(c) != 0 && now != main && main.GetGlyph(c) == 0) ? now
                : main.GetGlyph(c) != 0 ? main : Inter(c, main) ?? SKFontManager.Default.MatchCharacter(c) ?? main;
            if (now != null && want != now) { runs.Add((text[from..i], now)); from = i; }
            now = want;
            i += part.Length;
        }
        if (now != null) runs.Add((text[from..], now));
        return runs;
    }

    static float Width(List<(string Text, SKTypeface Face)> runs, float size)
    {
        float w = 0;
        foreach (var (t, f) in runs) w += Shape(t, f).Width * size * Evened.GetValueOrDefault(f.Handle, 1);
        return w;
    }

    public static float Width(string text, float size, SKFontStyleWeight weight, int family = -1)
    {
        var face = Face(weight, size, family);
        var known = _widths ??= [];
        if (known.TryGetValue((text, face), out float w)) return w * size;
        if (known.Count > 1200) known.Clear();
        return (known[(text, face)] = Width(Split(text, face), 1)) * size;
    }

    /// <summary>Draws one line, cut short with an ellipsis if it's wider than there is room for. Returns its width.</summary>
    public static float Draw(SKCanvas g, string text, float x, float baseline, float size, SKColor colour, double alpha,
        SKFontStyleWeight weight = SKFontStyleWeight.Normal, float room = 0, int family = -1)
    {
        if (text.Length == 0 || alpha < 0.01) return 0;
        if (Second > 0.62) alpha = alpha <= 0.62 ? alpha * Second / 0.62 : Second + (alpha - 0.62) * (1 - Second) / 0.38;
        if (family < 0) family = Family;
        var line = Line(text, size, room, weight, family);
        using var paint = new SKPaint { Color = colour.WithAlpha((byte)(255 * Math.Clamp(alpha, 0, 1))), IsAntialias = true };
        // Only light letters need it. A black one on a white button would just get dirty.
        using var shade = Shade > 0.01 && Math.Max(colour.Red, Math.Max(colour.Green, colour.Blue)) > 140 ? new SKPaint { Color = SKColors.Black.WithAlpha((byte)(255 * Math.Clamp(Shade * alpha, 0, 1))), IsAntialias = true, MaskFilter = Around } : null;
        // On whole dots from top to bottom, so that the flat tops and feet of small letters stay sharp.
        var m = g.TotalMatrix;
        if (m.SkewY == 0 && m.ScaleY > 0) baseline += (MathF.Round(m.ScaleY * baseline + m.TransY) - m.TransY) / m.ScaleY - baseline;
        foreach (var (outline, letters, at) in line.Runs)
        {
            if (outline != null)
            {
                g.Save();
                g.Translate(x + at, baseline);
                // Small letters also end on a whole dot at the top, or their round tops come out soft and uneven.
                float tall = line.Small * m.ScaleY;
                if (m.SkewY == 0 && tall is > 3 and < 14) g.Scale(1, MathF.Round(tall) / tall);
                if (shade != null) g.DrawPath(outline, shade);
                g.DrawPath(outline, paint);
                g.Restore();
            }
            else { if (shade != null) g.DrawText(letters, x + at, baseline, shade); g.DrawText(letters, x + at, baseline, paint); }
        }
        return line.Wide;
    }

    static Ready Line(string text, float size, float room, SKFontStyleWeight weight, int family)
    {
        var all = _ready ??= [];
        var key = (text, size, room, weight, family);
        if (all.TryGetValue(key, out var line)) return line;
        // Letters that are still in a picture stay there for as long as that is needed.
        if (all.Count > 500) { foreach (var old in all.Values) old.Dispose(); all.Clear(); }
        all[key] = line = new();
        float at = 0;
        foreach (var (t, f) in Fit(text, size, room, weight, family))
        {
            float tall = size * Evened.GetValueOrDefault(f.Handle, 1);
            using var font = Font(f, tall);
            var (glyphs, places, wide) = Shape(t, f);
            if (at == 0) line.Small = Math.Abs(font.Metrics.XHeight);
            for (int i = 0; i < places.Length; i++) places[i] = new(places[i].X * tall, places[i].Y * tall);
            // Our own fonts are drawn as shapes. Windows' way with small letters leaves steps in their curves,
            // above all for light letters on the black notch and in the dock.
            if (Evened.ContainsKey(f.Handle))
            {
                var outline = new SKPath();
                for (int i = 0; i < glyphs.Length; i++)
                {
                    using var one = font.GetGlyphPath(glyphs[i]);
                    if (one != null) outline.AddPath(one, places[i].X, places[i].Y);
                }
                line.Runs.Add((outline, null, at));
            }
            else
            {
                using var letters = new SKTextBlobBuilder();
                if (glyphs.Length > 0) letters.AddPositionedRun(glyphs, font, places);
                if (letters.Build() is { } blob) line.Runs.Add((null, blob, at));
            }
            at += wide * tall;
        }
        line.Wide = at;
        return line;
    }

    static List<(string, SKTypeface)> Fit(string text, float size, float room, SKFontStyleWeight weight, int family)
    {
        // Control characters and line breaks in a song title would draw as boxes.
        text = string.Concat(text.Where(c => !char.IsControl(c)));
        var runs = Split(text, Face(weight, size, family));
        if (room <= 0 || Width(runs, size) <= room) return runs;
        var starts = StringInfo.ParseCombiningCharacters(text);
        int low = 0, high = starts.Length - 1;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (Width(Split(text[..starts[mid]].TrimEnd() + "…", Face(weight, size, family)), size) <= room) low = mid; else high = mid - 1;
        }
        return Split(text[..starts[low]].TrimEnd() + "…", Face(weight, size, family));
    }

    /// <summary>One letter of a line, for drawing them one by one.</summary>
    /// <param name="Of">Which character of the text it is.</param>
    public readonly record struct Letter(SKTypeface Face, ushort Glyph, float X, float Y, float Size, int Of);

    /// <summary>Every letter where it stands in the whole line, so that a line drawn in parts looks the same.</summary>
    public static List<Letter> Letters(string text, float size, SKFontStyleWeight weight, int family = -1)
    {
        var all = new List<Letter>();
        float at = 0;
        int from = 0;
        foreach (var (t, f) in Split(text, Face(weight, size, family)))
        {
            float tall = size * Evened.GetValueOrDefault(f.Handle, 1);
            var (glyphs, places, wide, of) = Shaped(t, f);
            for (int i = 0; i < glyphs.Length; i++) all.Add(new(f, glyphs[i], at + places[i].X * tall, places[i].Y * tall, tall, from + of[i]));
            at += wide * tall;
            from += t.Length;
        }
        return all;
    }

    public static void Draw(SKCanvas g, in Letter letter, float x, float baseline, SKColor colour, double alpha)
    {
        if (alpha < 0.01) return;
        if (Second > 0.62) alpha = alpha <= 0.62 ? alpha * Second / 0.62 : Second + (alpha - 0.62) * (1 - Second) / 0.38;
        using var font = Font(letter.Face, letter.Size);
        using var one = new SKTextBlobBuilder();
        one.AddPositionedRun([letter.Glyph], font, [new SKPoint(0, 0)]);
        using var blob = one.Build();
        if (blob == null) return;
        if (Shade > 0.01 && Math.Max(colour.Red, Math.Max(colour.Green, colour.Blue)) > 140) using (var shade = new SKPaint { Color = SKColors.Black.WithAlpha((byte)(255 * Math.Clamp(Shade * alpha, 0, 1))), IsAntialias = true, MaskFilter = Around }) g.DrawText(blob, x + letter.X, baseline + letter.Y, shade);
        using var paint = new SKPaint { Color = colour.WithAlpha((byte)(255 * Math.Clamp(alpha, 0, 1))), IsAntialias = true };
        g.DrawText(blob, x + letter.X, baseline + letter.Y, paint);
    }

    static readonly Dictionary<(string, float, float, int, int), List<string>> Wrapped = [];

    /// <summary>Breaks text into lines that fit. The last line keeps all that's left, so that drawing it adds the ellipsis.</summary>
    public static List<string> Wrap(string text, float size, float width, int lines, SKFontStyleWeight weight = SKFontStyleWeight.Normal)
    {
        var key = (text, size, width, lines, Family);
        if (Wrapped.TryGetValue(key, out var done)) return done;
        var result = new List<string>();
        // No card can show more than this, however much was copied.
        foreach (var raw in (text.Length > 60 * lines + 300 ? text[..(60 * lines + 300)] : text).Replace("\t", "  ").Split('\n'))
        {
            var rest = raw.TrimEnd();
            if (result.Count == 0 && rest.Trim() == "") continue;
            while (result.Count < lines - 1 && Width(rest, size, weight) > width)
            {
                var starts = StringInfo.ParseCombiningCharacters(rest);
                int low = 1, high = starts.Length - 1;
                while (low < high)
                {
                    int mid = (low + high + 1) / 2;
                    if (Width(rest[..starts[mid]], size, weight) <= width) low = mid; else high = mid - 1;
                }
                int cut = starts[Math.Min(low, starts.Length - 1)], space = rest.LastIndexOf(' ', Math.Max(0, cut - 1));
                if (space > cut / 2) cut = space;
                if (cut <= 0) break;
                result.Add(rest[..cut]);
                rest = rest[cut..].TrimStart();
            }
            result.Add(rest);
            if (result.Count >= lines) break;
        }
        if (Wrapped.Count > 120) Wrapped.Clear();
        return Wrapped[key] = result;
    }
}
