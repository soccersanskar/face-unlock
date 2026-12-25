using SkiaSharp;

namespace FaceUnlock.Notch;

public enum Answering { No, Thinking, Writing, Done, Failed }

/// <summary>One box to open an app or a file, do a sum, or ask Claude. And what there is to choose from while files hang over the notch.</summary>
public sealed partial class NotchView
{
    public Editor Query { get; } = new(false, 600);
    public IReadOnlyList<Found> Results { get => _results; set { _results = value; Chosen = Math.Clamp(Chosen, 0, Math.Max(0, value.Count - 1)); } }
    IReadOnlyList<Found> _results = [];
    /// <summary>The one that Enter opens.</summary>
    public int Chosen { get; set; }
    public Answering Answering { get; set; }
    public string Asked { get; set; } = "";
    public string Answer { get; set; } = "";
    /// <summary>Whether there is an API key.</summary>
    public bool CanAsk { get; set; }

    const int MostFound = 5, AnswerRows = 11;
    const float FoundH = 38;
    static readonly SKRect QueryBox = new(L, 47, R, 85);
    List<string> AnswerLines => Text.Wrap(Answer, 13.5f, R - L - 12, 400);
    int AnswerShown => Answering == Answering.Thinking ? 1 : Math.Clamp(AnswerLines.Count, 1, AnswerRows);
    bool InAnswer => Answering != Answering.No;
    double FindHeight => InAnswer ? 174 + 19 * AnswerShown : 102 + FoundH * Math.Max(1, Math.Min(Results.Count, MostFound));

    double _pick, _answering;
    void StepFind(double dt)
    {
        _pick = Fade(_pick, Chosen, dt, 22);
        _answering = _open < 0.02 ? InAnswer ? 1 : 0 : Fade(_answering, InAnswer ? 1 : 0, dt, 12);
    }

    void Finding(SKCanvas g, double a)
    {
        bool on = Query.Focused;
        Tile(g, QueryBox, 19, a, Lerp(0.09 + 0.04 * Hover(Do.Query), 0.13, Seen("query", on)));
        Icon(g, "find", L + 20, QueryBox.MidY, 17, White, a * 0.7);
        Spot(QueryBox, Do.Query);
        g.Save();
        g.ClipRect(new SKRect(L + 36, QueryBox.Top, R - 14, QueryBox.Bottom));
        if (Query.Text == "") Text.Draw(g, InAnswer ? "Ask something more" : Settings.QuickAsk ? "Open something, or ask Claude" : "Open an app or a file", L + 38, 71, 15, White, a * 0.42);
        // A long question slides along with the caret.
        float caret = Query.Where(15, 100000).X, slide = Math.Max(0, caret - (R - L - 60));
        Text.Draw(g, Query.Text, L + 38 - slide, 71, 15, White, a);
        if (on) Caret(g, L + 38 + caret - slide, 71, a);
        g.Restore();

        var area = new SKRect(-OpenW / 2, 86, OpenW / 2, 420);
        int from = _hot.Count;
        Soft(g, Ramp(1 - _answering, 0.3, 1), 0, -8, area, () => FoundList(g, a * Ramp(1 - _answering, 0.3, 1)));
        if (InAnswer) _hot.RemoveRange(from, _hot.Count - from);
        from = _hot.Count;
        Soft(g, Ramp(_answering, 0.3, 1), 0, 10, area, () => Answered(g, a * Ramp(_answering, 0.3, 1)));
        if (!InAnswer) _hot.RemoveRange(from, _hot.Count - from);
    }

    void FoundList(SKCanvas g, double a)
    {
        if (Results.Count == 0)
        {
            var words = Query.Text.Trim() == "" ? "Apps, files and sums. What you open often shows up here." : "Nothing found";
            Turn(g, "found nothing", words, a, new SKRect(L, 92, R, 124), (text, k) => Text.Draw(g, text, L + 12, 113, 13, White, k * 0.5));
            return;
        }
        var bar = SKRect.Create(L, 92 + (float)_pick * FoundH, R - L, FoundH - 2);
        Tile(g, bar, 12, a, 0.13);
        for (int i = 0; i < Math.Min(Results.Count, MostFound); i++)
        {
            var f = Results[i];
            float y = 92 + i * FoundH, cy = y + FoundH / 2 - 1;
            double here = Math.Max(0, 1 - Math.Abs(_pick - i));
            double b = a * Come("found", f.Name + f.More);
            Push(g, SKRect.Create(L, y, R - L, FoundH - 2), Do.Found, i);
            if (f.Icon is { } icon)
            {
                using var paint = Ink(White, b);
                float s = 22f / Math.Max(icon.Width, icon.Height);
                g.DrawImage(icon, SKRect.Create(L + 20 - icon.Width * s / 2, cy - icon.Height * s / 2, icon.Width * s, icon.Height * s), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            }
            else Icon(g, f.Glyph, L + 20, cy, 18, White, b * 0.85);
            float more = Math.Min(Text.Width(f.More, 12, SKFontStyleWeight.Normal), 120);
            Text.Draw(g, f.More, R - 14 - more, cy + 4.3f, 12, White, b * (0.4 + 0.2 * here), room: 121);
            Text.Draw(g, f.Name, L + 40, cy + 4.8f, 14, White, b * (0.8 + 0.2 * here), Semi, R - L - 66 - more);
            g.Restore();
            Spot(SKRect.Create(L, y, R - L, FoundH), Do.Found, i);
        }
    }

    void Answered(SKCanvas g, double a)
    {
        Text.Draw(g, Asked, L + 6, 108, 12.5f, White, a * 0.5, room: R - L - 12);
        const float top = 131;
        if (Answering == Answering.Thinking)
        {
            // Three dots that take turns.
            for (int i = 0; i < 3; i++)
            {
                double beat = Calm ? 0.6 : 0.5 + 0.5 * Math.Sin(_time * 5 - i * 0.9);
                using var dot = Ink(White, a * (0.3 + 0.6 * beat));
                g.DrawCircle(L + 11 + i * 12, top - 4 - (float)beat * 2, 3.2f, dot);
            }
        }
        else
        {
            var lines = AnswerLines;
            var paper = new SKRect(L, top - 16, R + 4, top - 12 + 19 * AnswerShown);
            g.Save();
            g.ClipRect(paper);
            float scroll = (float)_scroll[(int)Page.Find];
            for (int i = 0; i < lines.Count; i++)
            {
                float y = top + i * 19 - scroll;
                if (y > paper.Top - 4 && y < paper.Bottom + 16) Text.Draw(g, lines[i], L + 6, y, 13.5f, Answering == Answering.Failed ? Red : White, a * 0.95 * Come("answer", i + ""), room: R - L);
            }
            g.Restore();
            if (ScrollRoom(Page.Find) is > 0 and var room)
            {
                float part = AnswerRows / (float)lines.Count, tall = paper.Height * part;
                using var bar = Ink(White, a * 0.3);
                g.DrawRoundRect(SKRect.Create(R + 7, paper.Top + (paper.Height - tall) * (float)(scroll / room), 3, tall), 1.5f, 1.5f, bar);
            }
        }
        float below = top + 19 * AnswerShown - 3;
        Pill(g, SKRect.Create(L, below, 84, 30), "New", a, Do.NewQuestion);
        if (Answering is Answering.Thinking or Answering.Writing) Pill(g, SKRect.Create(L + 92, below, 84, 30), "Stop", a, Do.StopAnswer);
        else if (Answering == Answering.Done) Pill(g, SKRect.Create(L + 92, below, 84, 30), "Copy", a, Do.CopyAnswer);
        var who = "Claude can be wrong";
        Text.Draw(g, who, R - 4 - Text.Width(who, 11.5f, SKFontStyleWeight.Normal), below + 19, 11.5f, White, a * 0.4);
    }

    // ---- files over the notch ----

    public IReadOnlyList<DropChoice> Choices { get; set; } = [];
    public int DropOver { get; set; }

    /// <summary>Which of the choices is at this place.</summary>
    public int ChoiceAt(double x) => Choices.Count == 0 ? 0 : Math.Clamp((int)((x - L) / (R - L) * Choices.Count), 0, Choices.Count - 1);

    readonly double[] _over = new double[4];
    void DropZones(SKCanvas g, double a)
    {
        int n = Math.Min(Choices.Count, 4);
        float wide = (R - L - Gap * (n - 1)) / n;
        for (int i = 0; i < n; i++)
        {
            _over[i] = Fade(_over[i], Dropping && DropOver == i ? 1 : 0, _dt, 18);
            var at = SKRect.Create(L + i * (wide + Gap), Top, wide, 122);
            double p = Calm ? 1 : Smooth(Ramp(_drop, i * 0.1, 0.65 + i * 0.1)), lit = _over[i];
            g.Save();
            float s = Lerp(0.86, 1, p) * Lerp(1, 1.025, lit);
            g.Scale(s, s, at.MidX, at.MidY);
            Tile(g, at, 18, a * p, 0.09);
            using (var white = Ink(White, a * p * lit)) g.DrawRoundRect(at, 18, 18, white);
            byte dark = (byte)(255 * (1 - lit));
            var ink = new SKColor(dark, dark, dark);
            Icon(g, Choices[i].Icon, at.MidX, at.MidY - 13 - 3 * (float)lit, 32, ink, a * p);
            Text.Draw(g, Choices[i].Name, at.MidX - Text.Width(Choices[i].Name, 13, Semi) / 2, at.MidY + 28, 13, ink, a * p, Semi);
            g.Restore();
        }
    }

    // ---- what everything is made of ----

    /// <summary>A card of glass: a little lighter than the notch, with light along its upper edge.</summary>
    static void Tile(SKCanvas g, SKRect at, float round, double alpha, double light)
    {
        if (alpha < 0.01) return;
        using (var back = Ink(White, alpha * light)) g.DrawRoundRect(at, round, round, back);
        using var shine = SKShader.CreateLinearGradient(new(0, at.Top), new(0, at.Bottom), [White.WithAlpha((byte)(46 * alpha)), White.WithAlpha((byte)(9 * alpha))], SKShaderTileMode.Clamp);
        using var edge = new SKPaint { Shader = shine, IsAntialias = true, IsStroke = true, StrokeWidth = 0.8f };
        at.Inflate(-0.4f, -0.4f);
        g.DrawRoundRect(at, round - 0.4f, round - 0.4f, edge);
    }

    /// <summary>The notch's own sheen. It fades towards the top, where the notch grows out of the edge of the screen.</summary>
    void Sheen(SKCanvas g, SKPath shape, float h, double alpha)
    {
        if (alpha < 0.01 || h < 4) return;
        byte Of(double x) => (byte)(255 * x * alpha);
        // It has so few steps that plain strips look the same as a gradient, and they are drawn many times faster.
        int steps = Of(0.055);
        using (var strip = new SKPaint())
            for (int i = 1; i <= steps; i++)
            {
                strip.Color = White.WithAlpha((byte)i);
                float from = h * (i - 0.5f) / steps, to = i == steps ? h : h * (i + 0.5f) / steps;
                g.DrawRect(new SKRect(shape.Bounds.Left, from, shape.Bounds.Right, to), strip);
            }
        using var rim = SKShader.CreateLinearGradient(new(0, 0), new(0, h), [White.WithAlpha(Of(0.3 * _island)), White.WithAlpha(Of(Lerp(0.08, 0.12, _island))), White.WithAlpha(Of(0.26))], [0, 0.55f, 1], SKShaderTileMode.Clamp);
        using var line = new SKPaint { Shader = rim, IsAntialias = true, IsStroke = true, StrokeWidth = 1.6f }; // half of it is cut off
        g.DrawPath(shape, line);
    }
}
