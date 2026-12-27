using SkiaSharp;

namespace FaceUnlock.Notch;

public sealed partial class NotchView
{
    /// <summary>One line of a menu. No words make a line between two groups.</summary>
    public sealed record MenuLine(int Id, string Words, bool Ticked = false, bool Off = false, List<MenuLine>? Inside = null, SKImage? Picture = null)
    {
        public bool Rule => Words.Length == 0;
        public bool Choosable => !Rule && !Off;
    }

    /// <summary>
    /// Our own right-click menu, in place of Windows' plain one. It knows nothing about Windows; its window is in Menu.Shell.cs.
    /// One of these is one plate: a list inside a list is another, beside it.
    /// </summary>
    public sealed class MenuPlate
    {
        public const float Round = 14, Edge = 6, RowH = 32, RuleH = 11;
        const float Before = 30, After = 16, Between = 26, Least = 190, Most = 360, Words = 13.5f;

        public IReadOnlyList<MenuLine> Lines { get; }
        public float Wide { get; }
        /// <summary>As tall as all its lines.</summary>
        public float Full { get; }
        /// <summary>As tall as the screen allows. What doesn't fit is reached with the wheel.</summary>
        public float High { get; private set; }
        public float Scroll { get; private set; }
        /// <summary>The line the pointer or the arrow keys are on, or -1.</summary>
        public int Over { get; set; } = -1;

        public MenuPlate(IReadOnlyList<MenuLine> lines)
        {
            Lines = lines;
            bool ticks = lines.Any(l => l.Ticked || l.Picture != null);
            float widest = 0;
            foreach (var l in lines.Where(l => !l.Rule))
            {
                var (words, keys) = Parts(l.Words);
                widest = Math.Max(widest, Text.Width(words, Words, SKFontStyleWeight.Normal) + (keys == "" ? 0 : Between + Text.Width(keys, 12, SKFontStyleWeight.Normal)) + (l.Inside == null ? 0 : 20));
            }
            _ticks = ticks;
            Wide = Math.Clamp(MathF.Ceiling(widest + (ticks ? Before : 14) + After) + 2 * Edge, Least, Most);
            High = Full = lines.Sum(Tall) + 2 * Edge;
        }
        readonly bool _ticks;

        static (string Words, string Keys) Parts(string s) => s.IndexOf('\t') is var at && at >= 0 ? (s[..at], s[(at + 1)..]) : (s, "");
        static float Tall(MenuLine l) => l.Rule ? RuleH : RowH;

        public void Fit(float room) { High = Math.Min(Full, Math.Max(3 * RowH, room)); Scroll = Math.Clamp(Scroll, 0, Full - High); }
        public void Wheel(float by) => Scroll = Math.Clamp(Scroll + by, 0, Full - High);

        /// <summary>Where a line starts, from the plate's top.</summary>
        public float Top(int i) => Edge + Lines.Take(i).Sum(Tall) - Scroll;

        /// <summary>The line at a place on the plate, or -1.</summary>
        public int At(float x, float y)
        {
            if (x < 0 || x >= Wide || y < Edge / 2 || y >= High - Edge / 2) return -1;
            float top = Edge - Scroll;
            for (int i = 0; i < Lines.Count; i++)
            {
                if (y >= top && y < top + Tall(Lines[i])) return Lines[i].Choosable ? i : -1;
                top += Tall(Lines[i]);
            }
            return -1;
        }

        /// <summary>The next line that can be chosen, going down or up and around.</summary>
        public void Step(int down)
        {
            for (int n = 0, i = Over < 0 && down < 0 ? 0 : Over; n < Lines.Count; n++)
            {
                i = ((i + down) % Lines.Count + Lines.Count) % Lines.Count;
                if (!Lines[i].Choosable) continue;
                Over = i;
                Scroll = Math.Clamp(Scroll, Math.Max(0, Top(i) + Scroll + RowH + Edge - High), Math.Max(0, Top(i) + Scroll - Edge));
                Scroll = Math.Min(Scroll, Full - High);
                return;
            }
        }

        /// <summary>What is on the plate. The plate itself is up to the window. The canvas is in points, from the plate's corner.</summary>
        public void Draw(SKCanvas g)
        {
            g.Save();
            g.ClipRect(new SKRect(0, Edge / 2, Wide, High - Edge / 2));
            float from = Edge + (_ticks ? Before - Edge : 8);
            for (int i = 0; i < Lines.Count; i++)
            {
                var l = Lines[i];
                float top = Top(i), mid = top + Tall(l) / 2;
                if (l.Rule)
                {
                    using var thin = new SKPaint { Color = SKColors.White.WithAlpha(28) };
                    g.DrawRect(Edge + 8, mid - 0.5f, Wide - 2 * Edge - 16, 1, thin);
                    continue;
                }
                if (i == Over)
                {
                    using var lit = new SKPaint { Color = SKColors.White.WithAlpha(30), IsAntialias = true };
                    g.DrawRoundRect(new SKRect(Edge, top + 1, Wide - Edge, top + RowH - 1), Round - Edge + 1, Round - Edge + 1, lit);
                }
                var (words, keys) = Parts(l.Words);
                double ink = l.Off ? 0.4 : 0.96;
                float right = Wide - Edge - 10 - (l.Inside == null ? 0 : 16);
                float taken = keys == "" ? 0 : Text.Width(keys, 12, SKFontStyleWeight.Normal) + 12;
                Text.Draw(g, words, from, mid + 4.8f, Words, SKColors.White, ink, SKFontStyleWeight.Normal, right - from - taken);
                if (keys != "") Text.Draw(g, keys, right - Text.Width(keys, 12, SKFontStyleWeight.Normal), mid + 4.3f, 12, SKColors.White, 0.45);
                using var line = new SKPaint { Color = SKColors.White.WithAlpha((byte)(l.Off ? 100 : 230)), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.7f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
                if (l.Ticked)
                {
                    using var tick = new SKPath();
                    tick.MoveTo(Edge + 8, mid + 0.5f); tick.LineTo(Edge + 11.5f, mid + 4); tick.LineTo(Edge + 18, mid - 3.5f);
                    g.DrawPath(tick, line);
                }
                if (l.Picture != null) g.DrawImage(l.Picture, SKRect.Create(Edge + 6, mid - 8, 16, 16), new SKSamplingOptions(SKCubicResampler.Mitchell));
                if (l.Inside != null)
                {
                    float at = Wide - Edge - 14;
                    using var on = new SKPath();
                    on.MoveTo(at, mid - 4); on.LineTo(at + 4, mid); on.LineTo(at, mid + 4);
                    g.DrawPath(on, line);
                }
            }
            g.Restore();
        }
    }
}
