using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Where widgets can lie: on a grid that leaves 16 points between them, and never on top of each other. All in points.</summary>
public static class WidgetGrid
{
    public const double Gap = 16, Edge = 44, Near = 14, Line = 44;
    /// <summary>The grid goes through the place 44 from the corner, so the first of it is this far from the edge.</summary>
    const double First = Edge % Gap;

    static bool Over(double x, double y, SKSize s, SKRect o) => x < o.Right + Gap - 0.5 && x + s.Width > o.Left - Gap + 0.5 && y < o.Bottom + Gap - 0.5 && y + s.Height > o.Top - Gap + 0.5;
    static double Inside(double at, double size, double room) => Math.Clamp(at, Math.Min(First, Math.Max(0, (room - size) / 2)), Math.Max(First, room - size - First));

    /// <summary>
    /// Where it goes along one side. In line with another one that is near, or 16 beside one that it is side by side with;
    /// else to the screen's edge when that is near; else on a grid of 16 counted from the nearer edge, so that what is left
    /// and right of the middle keeps the same distances.
    /// </summary>
    static double Along(double at, double size, double room, IEnumerable<(double From, double To, bool Beside)> others)
    {
        List<double> near = [];
        foreach (var (from, to, beside) in others)
        {
            near.AddRange([from, to - size]);
            if (beside) near.AddRange([to + Gap, from - Gap - size]);
        }
        if (near.Count > 0 && near.MinBy(l => Math.Abs(l - at)) is var line && Math.Abs(line - at) <= Line) return line;
        double[] edges = [First, Edge, room - size - Edge, room - size - First];
        if (edges.MinBy(l => Math.Abs(l - at)) is var edge && Math.Abs(edge - at) <= Near) return edge;
        double start = at + size / 2 <= room / 2 ? First : room - size - First;
        return start + Math.Round((at - start) / Gap) * Gap;
    }

    /// <summary>Where something that was let go here comes to lie.</summary>
    public static (double X, double Y) Settle(double x, double y, SKSize s, IReadOnlyCollection<SKRect> others, double wide, double high)
    {
        double sx = Inside(Along(x, s.Width, wide, others.Select(o => ((double)o.Left, (double)o.Right, y < o.Bottom && y + s.Height > o.Top))), s.Width, wide);
        double sy = Inside(Along(y, s.Height, high, others.Select(o => ((double)o.Top, (double)o.Bottom, sx < o.Right && sx + s.Width > o.Left))), s.Height, high);
        if (!others.Any(o => Over(sx, sy, s, o))) return (sx, sy);
        // Taken, so it goes to the nearest place that is free.
        List<double> across = [First, Edge, wide - s.Width - Edge, wide - s.Width - First], down = [First, Edge, high - s.Height - Edge, high - s.Height - First];
        foreach (var o in others)
        {
            across.AddRange([o.Left, o.Right - s.Width, o.Right + Gap, o.Left - Gap - s.Width]);
            down.AddRange([o.Top, o.Bottom - s.Height, o.Bottom + Gap, o.Top - Gap - s.Height]);
        }
        for (double at = First; at <= wide - s.Width - First; at += Gap) across.Add(at);
        for (double at = First; at <= high - s.Height - First; at += Gap) down.Add(at);
        (double X, double Y, double Far) best = (sx, sy, double.MaxValue);
        foreach (double px in across)
        {
            if (px != Inside(px, s.Width, wide) || (px - x) * (px - x) >= best.Far) continue;
            foreach (double py in down)
            {
                double far = (px - x) * (px - x) + (py - y) * (py - y);
                if (far < best.Far && py == Inside(py, s.Height, high) && !others.Any(o => Over(px, py, s, o))) best = (px, py, far);
            }
        }
        return (best.X, best.Y);
    }

    /// <summary>A free place for a new one: from the upper right corner down, and then to the left, as Windows' icons are at the left.</summary>
    public static (double X, double Y) Free(SKSize s, IReadOnlyCollection<SKRect> taken, double wide, double high)
    {
        for (double x = wide - s.Width - Edge; x >= First; x -= Gap)
            for (double y = Edge; y <= high - s.Height - First; y += Gap)
                if (!taken.Any(o => Over(x, y, s, o))) return (x, y);
        return Settle(wide - s.Width - Edge, Edge, s, taken, wide, high);
    }

    /// <summary>
    /// Which screen each is on now, and where. One whose screen is gone is on the main one, beside what is there, until
    /// its own is back. What is written down about it stays as it is.
    /// </summary>
    public static List<(Widget Widget, int Screen, double X, double Y)> Lay(IReadOnlyList<Widget> all, IReadOnlyList<string> screens, IReadOnlyList<(double Wide, double High)> rooms)
    {
        var laid = new List<(Widget Widget, int Screen, double X, double Y)>();
        int On(Widget w) { for (int i = 0; i < screens.Count; i++) if (w.Screen == screens[i]) return i; return w.Screen == "" ? 0 : -1; }
        foreach (bool home in new[] { true, false })
            foreach (var w in all)
            {
                int on = On(w);
                if (on >= 0 != home) continue;
                on = Math.Max(0, on);
                var s = NotchView.SizeOf(w);
                var (wide, high) = rooms[on];
                double x = Inside(w.X, s.Width, wide), y = Inside(w.Y, s.Height, high);
                // On a screen that has become smaller they would end up on each other as well.
                if (!home || x != w.X || y != w.Y)
                {
                    var there = laid.Where(o => o.Screen == on).Select(o => At(o.X, o.Y, o.Widget)).ToList();
                    if (there.Any(o => Over(x, y, s, o))) (x, y) = Settle(x, y, s, there, wide, high);
                }
                laid.Add((w, on, x, y));
            }
        return laid;
    }

    public static SKRect At(double x, double y, int size) => At(x, y, new Widget("", "", size, 0, 0));
    public static SKRect At(double x, double y, Widget w) { var s = NotchView.SizeOf(w); return SKRect.Create((float)x, (float)y, s.Width, s.Height); }
}

/// <summary>The part "Widgets" of the Desktop page: a small picture of each, to click or to drag out.</summary>
public sealed partial class NotchView
{
    const float WidgetCardH = 84;
    /// <summary>Pictures of their own, for the widgets that show one, by the file.</summary>
    public Dictionary<string, SKImage> WidgetPhotos { get; } = [];
    double WidgetsHeight => StyleTop + CardH + 46;
    static double WidgetsRoom => WidgetKinds.Length * (FileW + Gap) - Gap - (R - L);

    int WidgetsLook
    {
        get
        {
            var h = new HashCode();
            foreach (var kind in WidgetKinds) h.Add(WidgetLooks(new Widget("", kind, 0, 0, 0), Clock));
            h.Add(Settings.WidgetsLocked);
            return h.ToHashCode();
        }
    }

    void WidgetsPart(SKCanvas g, double a)
    {
        WidgetIcons();
        float scroll = (float)_scroll[(int)Page.Desktop];
        int first = (int)(scroll / (FileW + Gap));
        g.Save();
        g.ClipRect(new SKRect(L - 4, StyleTop - 4, R + 4, StyleTop + CardH + 4));
        for (int n = 0; n < WidgetKinds.Length; n++)
        {
            int i = n;
            var at = SKRect.Create(L + i * (FileW + Gap) - scroll, StyleTop, FileW, WidgetCardH);
            if (at.Right <= L - 4 || at.Left >= R + 4) continue;
            Arrive(g, Page.Desktop, i - first, p =>
            {
                double k = a * p, there = Seen("widget " + i, Settings.Widgets.Any(w => w.Kind == WidgetKinds[i]));
                Push(g, at, Do.WidgetPick, i);
                Tile(g, at, 18, k, 0.09 + 0.05 * Hover(Do.WidgetPick, i));
                WidgetCard(g, WidgetKinds[i], at, k);
                if (there > 0.01) using (var edge = Line(White, k * there * 0.82, 1.5)) g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(at, -0.75f, -0.75f), 17.25f), edge);
                Text.Draw(g, WidgetNames[i], at.MidX - Text.Width(WidgetNames[i], 11.5f, SKFontStyleWeight.Normal) / 2, Base(at.Bottom + 5, 15, 11.5f), 11.5f, White, k * Lerp(0.72, 1, Math.Max(there, Hover(Do.WidgetPick, i))));
                g.Restore();
            });
            Spot(Seen(new SKRect(at.Left, at.Top, at.Right, at.Bottom + 20)), Do.WidgetPick, i);
        }
        g.Restore();
        // There are more at that side.
        More_(-1, scroll > 1);
        More_(1, scroll < WidgetsRoom - 1);

        double some = Seen("widgets there", Settings.Widgets.Count > 0), aside = Seen("widgets hint", Settings.Widgets.Count > 0 || Undoes(Page.Desktop));
        const string hint = "Drag one onto your desktop";
        float y = Base(StyleTop + CardH + 12, 15, 12), wide = Text.Width(hint, 12, SKFontStyleWeight.Normal);
        // It makes room by fading over, as sliding that far would only be restless.
        Text.Draw(g, hint, -wide / 2, y, 12, White, a * 0.62 * (1 - Ramp(aside, 0, 0.6)));
        Text.Draw(g, hint, L + 4, y, 12, White, a * 0.62 * Ramp(aside, 0.4, 1));
        UndoButton(g, Page.Desktop, SKRect.Create(L + wide + 16, y - 17, UndoW, 26), a);
        int kept = _hot.Count;
        string locks = Settings.WidgetsLocked ? "Unlock widgets" : "Lock widgets";
        Turn(g, "widgets lock", locks, a * some, new SKRect(20, y - 18, R + 8, y + 12), (words, k) => Quietly(g, words, R - 2, y, k, Do.WidgetLock, 0, 0.72));
        Morph(g, "widgets lock", Settings.WidgetsLocked ? "lock" : "unlock", R - 14 - (float)Ease("widgets lock wide", Text.Width(locks, 12, Semi), 18), y - 4.2f, 13, White, a * some * Lerp(0.72, 1, Hover(Do.WidgetLock)));
        if (Settings.Widgets.Count == 0) _hot.RemoveRange(kept, _hot.Count - kept);

        void More_(int side, bool on)
        {
            double k = a * Seen("widgets more " + side, on);
            if (k < 0.01) return;
            int which = side < 0 ? WidgetsBack : WidgetsOn;
            float x = side < 0 ? L + 1 : R - 1, mid = StyleTop + WidgetCardH / 2;
            PushSmall(g, x, mid, Do.WidgetPick, which);
            using (var back = Ink(Mix(new SKColor(64, 64, 70), new SKColor(96, 96, 102), Hover(Do.WidgetPick, which)), k * 0.96)) g.DrawCircle(x, mid, 12, back);
            using (var line = Line(White, k * 0.95, 1.8)) using (var p = SKPath.ParseSvgPathData(side < 0 ? "M1.6 -4 L-2.2 0 L1.6 4" : "M-1.6 -4 L2.2 0 L-1.6 4")!) { g.Translate(x, mid); g.DrawPath(p, line); }
            g.Restore();
            if (on) Spot(SKRect.Create(x - 15, mid - 15, 30, 30), Do.WidgetPick, which);
        }
    }

    /// <summary>The arrows beside the cards are buttons of the same kind, with these numbers.</summary>
    public const int WidgetsBack = 98, WidgetsOn = 99;
    public void MoreWidgets(bool on)
    {
        _scrollTo[(int)Page.Desktop] = Math.Clamp(_scrollTo[(int)Page.Desktop] + (on ? 1 : -1) * 3 * (FileW + Gap), 0, WidgetsRoom);
        _fading = true;
    }

    /// <summary>What stands for a widget on its card, with what it would show right now.</summary>
    void WidgetCard(SKCanvas g, string kind, SKRect at, double a)
    {
        float x = at.Left + 12, y = at.Top;
        void Middle(string text, float baseline, float size, double k, SKFontStyleWeight weight, SKColor? colour = null, int family = -1) => Text.Draw(g, text, at.MidX - Text.Width(text, size, weight, family) / 2, baseline, size, colour ?? White, a * k, weight, family: family);
        void Bar(float top, double part, SKColor colour, float wide)
        {
            using (var rail = Ink(White, a * 0.15)) g.DrawRoundRect(SKRect.Create(x, top, wide, 6), 3, 3, rail);
            using var ink = Ink(colour, a);
            if (part > 0.01) g.DrawRoundRect(SKRect.Create(x, top, Math.Max(6, wide * (float)Math.Min(1, part)), 6), 3, 3, ink);
        }
        switch (kind)
        {
            case "clock":
                var time = Times.Digits(Clock);
                float size = 27 * Math.Min(1, (at.Width - 16) / Text.Width(time, 27, ClockWeight(27), ClockFont));
                Middle(time, at.MidY + size * 0.3635f, size, 1, ClockWeight(27), null, ClockFont);
                break;
            case "weather":
                Text.Draw(g, Weather is { } w ? $"{w.Degrees:0}°" : "–°", x, Base(y + 12, 28, 24), 24, White, a, Semi);
                Icon(g, Weather?.Icon ?? "weather", x + 12, y + 57, 24, White, a);
                break;
            case "battery":
                var full = Charged is { Count: > 0 } all ? all[0].Percent : 80;
                using (var rail = Line(White, a * 0.16, 5.5)) g.DrawCircle(at.MidX, at.MidY, 20, rail);
                using (var arc = Line(Charge(full), a, 5.5)) if (full > 0) g.DrawArc(SKRect.Create(at.MidX - 20, at.MidY - 20, 40, 40), -90, 3.6f * Math.Min(full, 99.99f), false, arc);
                break;
            case "pc":
                var parts = PcParts;
                for (int i = 0; i < 3; i++) Bar(y + 16 + i * 15, Ease("widget bar " + i, parts[i].Part ?? new[] { 0.62, 0.38, 0.51 }[i], 8), parts[i].Colour, at.Width - 24);
                break;
            case "music":
                var cover = SKRect.Create(at.MidX - 25, at.MidY - 25, 50, 50);
                if (Music?.Art is { } art) Hung(g, art, cover, 11, a, 0);
                else { Tile(g, cover, 11, a, 0.12); Icon(g, "song", cover.MidX - 1, cover.MidY, 24, White, a * 0.85); }
                break;
            case "calendar":
                Middle(CultureInfo.CurrentCulture.TextInfo.ToTitleCase(Clock.ToString("ddd", CultureInfo.CurrentCulture)), Base(y + 14, 16, 12), 12, 1, Semi, Pink);
                Middle(Clock.Day.ToString(CultureInfo.CurrentCulture), Base(y + 31, 36, 33), 33, 1, Semi);
                break;
            case "todo":
                for (int i = 0; i < 3; i++)
                {
                    float cy = y + 21 + i * 21;
                    using (var ring = Line(i == 0 ? Yellow : White, a * (i == 0 ? 1 : 0.6), 1.5)) g.DrawCircle(x + 6, cy, 5.5f, ring);
                    using var line = Ink(White, a * 0.34);
                    g.DrawRoundRect(SKRect.Create(x + 19, cy - 2.5f, (at.Width - 43) * new[] { 1f, 0.7f, 0.86f }[i], 5), 2.5f, 2.5f, line);
                }
                break;
            case "note":
                var lines = NoteText.Text.Trim() == "" ? ["Anything", "to keep", "in sight"] : Text.Wrap(NoteText.Text, 11, at.Width - 22, 4);
                for (int i = 0; i < Math.Min(4, lines.Count); i++) Text.Draw(g, lines[i], x, Base(y + 11 + i * 15.5f, 15, 11), 11, i == 0 ? Yellow : White, a * (i == 0 ? 1 : 0.8), i == 0 ? Semi : SKFontStyleWeight.Normal, at.Width - 21);
                break;
            case "photo":
                var own = Settings.Widgets.Where(o => o.Kind == "photo").Select(o => WidgetPhotos.GetValueOrDefault(o.More)).FirstOrDefault(p => p != null);
                if (own != null) Hung(g, own, SKRect.Inflate(at, -6, -6), 12, a, 0); else Icon(g, "picture", at.MidX, at.MidY, 40, White, a * 0.9);
                break;
            case "timer":
                using (var rail = Line(White, a * 0.16, 4.5)) g.DrawCircle(at.MidX, at.MidY, 25, rail);
                using (var arc = Line(Low_, a, 4.5)) g.DrawArc(SKRect.Create(at.MidX - 25, at.MidY - 25, 50, 50), -90, 250, false, arc);
                Middle($"{Timer.Length.TotalMinutes:0}", at.MidY + 6.2f, 17, 1, Semi);
                break;
            default:
                // The widget itself, only smaller.
                var whole = WidgetSize(0);
                float small = Math.Min((at.Width - 6) / whole.Width, (at.Height - 4) / whole.Height);
                using (var seen = Ink(White, a)) g.SaveLayer(at, seen);
                g.Translate(at.MidX, at.MidY); g.Scale(small); g.Translate(-whole.Width / 2, -whole.Height / 2);
                DrawWidget(g, new Widget("", kind, 0, 0, 0), Clock);
                g.Restore();
                break;
        }
    }
}
