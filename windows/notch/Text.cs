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
    static readonly Dictionary<(string, float, float, SKFontStyleWeight, int), List<(string Text, SKTypeface Face)>> Fitted = [];
    /// <summary>Some letters are smaller than others at the same size. This evens that out.</summary>
    static readonly Dictionary<nint, float> Evened = [];

    /// <summary>What can be chosen. The names of the files are the same.</summary>
    public static readonly string[] Families = ["Inter", "Rounded", "Modern", "Serif", "Mono", "Narrow", "Digital", "Pixel", "Soft"];
    static readonly float[] Grown = [1, 1.02f, 1, 1.1f, 0.93f, 1.13f, 1, 1.02f, 1.04f];
    /// <summary>The one for everything that doesn't ask for another.</summary>
    public static int Family { get; set; }

    /// <summary>Large letters have a cut of their own, with finer details and closer together.</summary>
    static SKTypeface Face(SKFontStyleWeight weight, float size, int family = -1)
    {
        family = Math.Clamp(family < 0 ? Family : family, 0, Families.Length - 1);
        var cut = weight < SKFontStyleWeight.Normal ? "Light" : weight < SKFontStyleWeight.SemiBold ? "Regular" : weight < SKFontStyleWeight.Bold ? "SemiBold" : "Bold";
        if (Families[family] == "Pixel" && cut == "Light") cut = "Regular"; // the thinnest there is
        var name = family == 0 && cut == "SemiBold" && size >= 19 ? "InterDisplay-SemiBold" : Families[family] + "-" + cut;
        if (Faces.TryGetValue(name, out var face)) return face;
        using var file = typeof(Text).Assembly.GetManifestResourceStream(name);
        var made = file == null ? null : SKTypeface.FromStream(file);
        if (made != null) Evened[made.Handle] = Grown[family];
        return Faces[name] = made ?? SKFontManager.Default.MatchFamily("Segoe UI", new SKFontStyle(weight, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright)) ?? SKTypeface.Default;
    }

    static SKFont Font(SKTypeface face, float size) => new(face, size) { Edging = SKFontEdging.Antialias, Subpixel = true, Hinting = SKFontHinting.None };

    const int Unit = 2048;
    static readonly Feature[] Even = [new(new Tag('t', 'n', 'u', 'm'), 1)];

    /// <summary>The letters as the font wants them, and where each goes at size 1.</summary>
    static (ushort[] Glyphs, SKPoint[] At, float Width) Shape(string text, SKTypeface face)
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
        font.Shape(letters, text.All(c => char.IsAsciiDigit(c) || c is ':' or '%' or '-') ? Even : []);
        var info = letters.GlyphInfos;
        var place = letters.GlyphPositions;
        var glyphs = new ushort[info.Length];
        var at = new SKPoint[info.Length];
        float x = 0;
        for (int i = 0; i < info.Length; i++)
        {
            glyphs[i] = (ushort)info[i].Codepoint;
            at[i] = new(x + place[i].XOffset / (float)Unit, -place[i].YOffset / (float)Unit);
            x += place[i].XAdvance / (float)Unit;
        }
        return (glyphs, at, x);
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

    public static float Width(string text, float size, SKFontStyleWeight weight, int family = -1) => Width(Split(text, Face(weight, size, family)), size);

    /// <summary>Draws one line, cut short with an ellipsis if it's wider than there is room for. Returns its width.</summary>
    public static float Draw(SKCanvas g, string text, float x, float baseline, float size, SKColor colour, double alpha,
        SKFontStyleWeight weight = SKFontStyleWeight.Normal, float room = 0, int family = -1)
    {
        if (text.Length == 0 || alpha < 0.01) return 0;
        // Control characters and line breaks in a song title would draw as boxes.
        if (family < 0) family = Family;
        var key = (text, size, room, weight, family);
        if (room == 0 || !Fitted.TryGetValue(key, out var runs))
        {
            text = string.Concat(text.Where(c => !char.IsControl(c)));
            runs = Split(text, Face(weight, size, family));
            if (room > 0)
            {
                if (Width(runs, size) > room)
                {
                    var starts = StringInfo.ParseCombiningCharacters(text);
                    int low = 0, high = starts.Length - 1;
                    while (low < high)
                    {
                        int mid = (low + high + 1) / 2;
                        if (Width(Split(text[..starts[mid]].TrimEnd() + "…", Face(weight, size, family)), size) <= room) low = mid; else high = mid - 1;
                    }
                    runs = Split(text[..starts[low]].TrimEnd() + "…", Face(weight, size, family));
                }
                if (Fitted.Count > 40) Fitted.Clear();
                Fitted[key] = runs;
            }
        }
        using var paint = new SKPaint { Color = colour.WithAlpha((byte)(255 * Math.Clamp(alpha, 0, 1))), IsAntialias = true };
        float at = x;
        foreach (var (t, f) in runs)
        {
            float tall = size * Evened.GetValueOrDefault(f.Handle, 1);
            using var font = Font(f, tall);
            var (glyphs, places, wide) = Shape(t, f);
            for (int i = 0; i < places.Length; i++) places[i] = new(places[i].X * tall, places[i].Y * tall);
            using var letters = new SKTextBlobBuilder();
            if (glyphs.Length > 0) letters.AddPositionedRun(glyphs, font, places);
            using var blob = letters.Build();
            if (blob != null) g.DrawText(blob, at, baseline, paint);
            at += wide * tall;
        }
        return at - x;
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
