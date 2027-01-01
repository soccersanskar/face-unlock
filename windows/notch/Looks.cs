using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Whole looks: what the notch is made of, the clock, the widgets, the dock and the wallpaper, all at once.</summary>
public static class ReadyLooks
{
    static Widget W(string id, string kind, int size, double x, double y) => new("look-" + id, kind, size, x, y);

    public static readonly Look_[] All =
    [
        new("Pure black", 0, 0, 0x5B3DF5, 0xFF5FA2, 0, false, 0, 0, 100, 1, [], false, "calm-fuji", false) { Accent = 0, Back = 0, Font = 0, ClockFont = 0, Corners = 80, Clock = new() },
        new("Lantern pagoda", 3, 0, 0x5B3DF5, 0xFF5FA2, 30, true, 1, 0, 100, 6, [W("weather", "weather", 0, 24, 40), W("music", "music", 1, 24, 232)], true, "calm-lantern-pagoda", true) { Accent = 2, Back = 0, Font = 1, ClockFont = 0, Corners = 100, Clock = new() },
        new("Above the clouds", 2, 0, 0x5B3DF5, 0xFF5FA2, 20, true, 0, 0, 110, 1, [], false, "anime-dragon-rider", false) { Accent = 7, Back = 0, Font = 8, ClockFont = 0, Corners = 100, Clock = new() },
        new("Night drive", 1, 0, 0x5B3DF5, 0xFF5FA2, 0, false, 1, 0, 100, 1, [W("music", "music", 1, 24, 40)], true, "cars-tunnel", false) { Accent = 5, Back = 0, Font = 5, ClockFont = 0, Corners = 36, Clock = new() },
        new("Northern lights", 4, 2, 0x5B3DF5, 0xFF5FA2, 0, true, 2, 0, 100, 5, [], true, "space-northern-lights", true) { Accent = 4, Back = 0, Font = 2, ClockFont = 0, Corners = 80, Clock = new() },
    ];

    /// <summary>What everything looks like now, under a name.</summary>
    public static Look_ Of(Settings s, string name) => new(name, s.Surface, s.Gradient, s.GradientA, s.GradientB, s.Tint, s.Desk, s.DeskStyle, s.DeskColour, s.DeskSize, s.DeskPlace, [.. s.Widgets], s.Dock, s.Wall, s.WallMoves) { Accent = s.Accent, Back = s.Back, Font = s.Font, ClockFont = s.ClockFont, Corners = s.Corners, Pointing = s.Pointing, DockStyle = s.DockStyle, Clock = s.DeskExtras, GlassColor = s.GlassColor };

    /// <summary>Everything but the wallpaper, which takes a moment and is hung by the window, and the dock: nobody expects a look to take the taskbar away. What was there is kept for the way back.</summary>
    public static void PutOn(Settings s, Look_ l)
    {
        s.LookBefore = Of(s, "The one before");
        (s.Surface, s.Gradient, s.GradientA, s.GradientB, s.Tint) = (l.Surface, l.Gradient, l.GradientA, l.GradientB, l.Tint);
        (s.Desk, s.DeskStyle, s.DeskColour, s.DeskSize, s.DeskPlace) = (l.Desk || s.WidgetsLocked && s.Desk, l.DeskStyle, l.DeskColour, l.DeskSize, l.DeskPlace);
        s.WallMoves = l.WallMoves;
        // A look can't take away what is locked. It may still add the clock.
        if (!s.WidgetsLocked) s.Widgets = [.. l.Widgets];
        if (l.Accent >= 0) s.Accent = l.Accent;
        if (l.GlassColor >= 0) s.GlassColor = l.GlassColor;
        if (l.Back >= 0) s.Back = l.Back;
        if (l.Font >= 0) s.Font = l.Font;
        if (l.Corners >= 0) s.Corners = l.Corners;
        if (l.Pointing >= 0) s.Pointing = l.Pointing;
        // Only its design: a look never switches the dock on or off.
        if (l.DockStyle >= 0) s.DockStyle = l.DockStyle;
        if (l.Clock != null) s.TakeExtras(l.Clock);
    }

    /// <summary>Whether a look is what's on now. What can't be seen doesn't count, like the size of a clock that is off.</summary>
    public static bool On(Settings s, Look_ l)
    {
        bool gradient = l.Surface != 4 || (s.Gradient, l.Gradient) is (Surfaces.OwnGradient, Surfaces.OwnGradient) ? l.Surface != 4 || (s.GradientA, s.GradientB) == (l.GradientA, l.GradientB) : s.Gradient == l.Gradient;
        bool clock = s.Desk == l.Desk && (!l.Desk || (s.DeskStyle, s.DeskColour, s.DeskSize, s.DeskPlace) == (l.DeskStyle, l.DeskColour, l.DeskSize, l.DeskPlace));
        bool more = (l.Font < 0 || s.Font == l.Font) && (l.Corners < 0 || s.Corners == l.Corners) && (l.Pointing < 0 || s.Pointing == l.Pointing)
            && (l.DockStyle < 0 || s.DockStyle == l.DockStyle) && (l.Clock == null || !l.Desk || s.DeskExtras == l.Clock);
        return more && s.Surface == l.Surface && gradient && (l.Surface is not (2 or 3) || (l.Surface == 3 || s.Tint == l.Tint) && (l.GlassColor < 0 || s.GlassColor == l.GlassColor)) && clock && (l.Accent < 0 || s.Accent == l.Accent) && (l.Back < 0 || s.Back == l.Back) && s.Wall == l.Wall && s.WallMoves == l.WallMoves && s.Widgets.SequenceEqual(l.Widgets);
    }

    /// <summary>A name nobody has used yet.</summary>
    public static string NameFor(Settings s, string wanted)
    {
        wanted = wanted.Trim();
        bool Taken(string n) => s.Looks.Any(l => l.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase)) || All.Any(l => l.Name.Equals(n, StringComparison.CurrentCultureIgnoreCase));
        if (wanted != "" && !Taken(wanted)) return wanted;
        var stem = wanted == "" ? "My look" : wanted;
        for (int n = wanted == "" ? 1 : 2; ; n++) if (!Taken($"{stem} {n}")) return $"{stem} {n}";
    }

    public const int Most = 24;
}

public sealed partial class NotchView
{
    /// <summary>The ready-made ones first, then their own.</summary>
    public Look_? LookAt(int i) => i < 0 ? null : i < ReadyLooks.All.Length ? ReadyLooks.All[i] : i - ReadyLooks.All.Length < Settings.Looks.Count ? Settings.Looks[i - ReadyLooks.All.Length] : null;

    readonly Dictionary<Look_, Settings> _lookSettings = [];
    /// <summary>Settings that are only good for painting this look.</summary>
    Settings PaintOf(Look_ l)
    {
        if (_lookSettings.TryGetValue(l, out var s)) { (s.GlassOwn, s.WallTones, s.GlassColor) = (Settings.GlassOwn, Settings.WallTones, l.GlassColor < 0 ? Settings.GlassColor : l.GlassColor); return s; }
        if (_lookSettings.Count > 60) _lookSettings.Clear();
        return _lookSettings[l] = new() { Surface = l.Surface, Gradient = l.Gradient, GradientA = l.GradientA, GradientB = l.GradientB, Tint = l.Tint, Back = Math.Max(0, l.Back), GlassOwn = Settings.GlassOwn, WallTones = Settings.WallTones, GlassColor = l.GlassColor < 0 ? Settings.GlassColor : l.GlassColor };
    }

    /// <summary>A small desktop in this look: its wallpaper, the notch, and where the clock, the widgets and the dock are.</summary>
    void LookPicture(SKCanvas g, SKRect box, Look_ l, float round, double a, double light)
    {
        var wall = l.Wall switch { "own" => OwnWall, "" => null, var id => Small(Wallpapers.Find(id)) };
        Pasted(g, wall ?? SpareWall.Value, box, round, a, light);
        g.Save();
        using (var clip = new SKRoundRect(box, round)) g.ClipRoundRect(clip, SKClipOperation.Intersect, true);
        // Measured on a screen of 1200 points.
        float s = box.Width / 1200;
        LittleNotch(g, box, box.Width * 0.27f, box.Height * 0.14f, box.Height * 0.065f, l.Surface, PaintOf(l), a, wall ?? SpareWall.Value);
        if (l.Desk)
        {
            float w = box.Width * 0.3f * l.DeskSize / 100, h = box.Height * 0.3f * l.DeskSize / 100;
            var (x, y) = l.DeskPlace < PlaceAt.Length ? PlaceAt[l.DeskPlace] : (0.5f, 0.4f);
            y = l.DeskPlace == 1 ? 0.36f : 0.5f + (y - 0.5f) * 0.82f; // the notch is larger here than it would be
            Clocked(g, SKRect.Create(box.Left + x * box.Width - w / 2, box.Top + y * box.Height - h / 2, w, h), l.DeskStyle, l.DeskColour > Look.Own ? SKColors.Black : l.DeskColour == Look.Own ? Settings.DeskOwnColour : Look.Colour(l.DeskColour), 1, a);
        }
        foreach (var one in l.Widgets)
        {
            var (w, h) = one.Size switch { 1 => (336, 160), 2 => (336, 128), _ => (160, 176) };
            var at = SKRect.Create(box.Left + (float)one.X * s, box.Top + (float)one.Y * s, w * s, h * s);
            Plate(at, 26 * s, one.Surface ?? l.Surface, a * 0.9);
        }
        if (Settings.Dock)
        {
            var at = SKRect.Create(box.MidX - box.Width * 0.2f, box.Bottom - box.Height * 0.12f, box.Width * 0.4f, box.Height * 0.09f);
            Plate(at, at.Height * 0.35f, l.Surface, a);
            for (int i = 0; i < 6; i++) using (var dot = Ink(Look.Colours[i + 1], a * 0.9)) g.DrawRoundRect(SKRect.Create(at.Left + at.Width * (0.07f + i * 0.148f), at.MidY - at.Height * 0.27f, at.Height * 0.54f, at.Height * 0.54f), at.Height * 0.15f, at.Height * 0.15f, dot);
        }
        g.Restore();

        void Plate(SKRect at, float round, int surface, double seen)
        {
            const float k = Closer;
            using var shape = new SKPath();
            shape.AddRoundRect(SKRect.Create(at.Left * k, at.Top * k, at.Width * k, at.Height * k), round * k, round * k);
            g.Save();
            g.Scale(1 / k);
            Surfaces.Fill(g, shape, new(surface, PaintOf(l), SKRect.Create((at.Left - box.Left) * k, (at.Top - box.Top) * k, at.Width * k, at.Height * k), round * k, round * k, false, seen, BehindSmall(surface, wall ?? SpareWall.Value, box), SideTones.First, SideTones.Second));
            g.Restore();
        }
    }

    // ---- in the notch ----

    /// <summary>The part "Looks" of the Desktop page.</summary>
    void LooksPart(SKCanvas g, double a)
    {
        const float top = 98, tall = 52, gap = 9;
        // Their own come first, as those are the ones they'll look for.
        int ready = ReadyLooks.All.Length, own = Settings.Looks.Count;
        int[] all = [.. Enumerable.Range(0, own).Select(i => ready + own - 1 - i).Take(5)];
        float wide = (R - L - 4 * gap) / 5;
        for (int n = 0; n < all.Length; n++)
        {
            int i = all[n];
            var look = LookAt(i)!;
            var box = SKRect.Create(L + n * (wide + gap), top, wide, tall);
            Arrive(g, Page.Desktop, n, p =>
            {
                double on = Seen("look " + i, ReadyLooks.On(Settings, look));
                Push(g, box, Do.LookPick, i);
                LookPicture(g, box, look, 9, a * p, Hover(Do.LookPick, i));
                if (on > 0.01) using (var edge = Line(White, a * p * on, 2)) g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(box, -1, -1), 8), edge);
                g.Restore();
                // A name that is just too long is a little smaller instead of cut off.
                float size = Math.Clamp(11 * (wide + 4) / Text.Width(look.Name, 11, SKFontStyleWeight.Normal), 9.5f, 11);
                float w = Math.Min(Text.Width(look.Name, size, SKFontStyleWeight.Normal), wide + 6);
                Text.Draw(g, look.Name, box.MidX - w / 2, box.Bottom + 15, size, White, a * p * Lerp(0.6, 1, on), room: wide + 7);
            });
            Spot(new SKRect(box.Left, box.Top, box.Right, box.Bottom + 20), Do.LookPick, i);
        }
        Arrive(g, Page.Desktop, 5, p =>
        {
            Pill(g, SKRect.Create(L, top + 88, 126, 30), "Save this look", a * p, Do.LookSave);
            double back = Seen("look back", Settings.LookBefore != null);
            int from = _hot.Count;
            Pill(g, SKRect.Create(L + 134, top + 88, 128, 30), "The one before", a * p * back, Do.LookBack);
            if (Settings.LookBefore == null) _hot.RemoveRange(from, _hot.Count - from);
            Quietly(g, own > 0 ? $"All {ready + own}" : "More", R - 2, top + 107, a * p, Do.Window, WinMore);
        });
    }

    // ---- in the window ----

    void LookBlocks(List<Block> all)
    {
        all.Add(new("Looks", [
            new("look save", "Save this look", "", 58, (g, at, a) =>
            {
                Titled_(g, "Save this look", "The notch and the desktop as they are now", at, a, 330);
                var box = new SKRect(at.Right - WinIn - 268, at.MidY - 15, at.Right - WinIn, at.MidY + 15);
                Field(g, box, LookName, LookName.Text, "A name", a, new(Do.Window, WinName), 66);
                Knob(g, new SKRect(box.Right - 68, box.Top + 2, box.Right - 2, box.Bottom - 2), "Save", a, new(Do.LookSave), LookName.Text.Trim() != "");
            }) { Words = "name keep own theme" },
            Link("look back", "The one before", "Back to how it was", "Go back", new(Do.LookBack), Settings.LookBefore != null)
        ]));
        // Their own only. The ready-made ones are gone, as on the Mac.
        if (Settings.Looks.Count > 0) all.Add(new("", [Lookers("looks", [.. Enumerable.Range(ReadyLooks.All.Length, Settings.Looks.Count)])], false));
    }

    Entry Lookers(string key, int[] which)
    {
        const int across = 5;
        const float gap = 12, tall = 74;
        return new(key, "Looks", "", (which.Length + across - 1) / across * (tall + 34) - 8, (g, at, a) =>
        {
            float wide = (at.Width - (across - 1) * gap) / across;
            for (int n = 0; n < which.Length; n++)
            {
                int i = which[n];
                if (LookAt(i) is not { } look) continue;
                var box = SKRect.Create(at.Left + n % across * (wide + gap), at.Top + n / across * (tall + 34), wide, tall);
                double on = Seen("window look " + i, ReadyLooks.On(Settings, look), 16), busy = Seen("look hangs " + i, Hanging >= 0 && look.Wall != "" && Hanging == Wallpapers.Find(look.Wall));
                Push(g, box, Do.LookPick, i);
                LookPicture(g, box, look, 10, a, Hover(Do.LookPick, i));
                if (busy > 0.01) OnItsWay(g, box, a * busy);
                Chosen_(g, box, 10, a * on);
                g.Restore();
                NameUnder(this, g, look.Name, box, a, on, 19);
                Spot(new SKRect(box.Left, box.Top, box.Right, box.Bottom + 24), Do.LookPick, i);
                Stopping("look " + i, box, new(Do.LookPick, i), 10);
                if (i < ReadyLooks.All.Length) continue;
                // One of their own can go again.
                int drop = WinDrop + i - ReadyLooks.All.Length;
                double near = Math.Max(Math.Max(Hover(Do.LookPick, i), Hover(Do.Window, drop)), _halt == $"{Do.Window} {drop}" && _byKeys ? 1 : 0);
                float x = box.Right - 18, y = box.Top + 18;
                PushSmall(g, x, y, Do.Window, drop);
                using (var back = Ink(new SKColor(20, 20, 24), a * near * 0.8)) g.DrawCircle(x, y, 12, back);
                Glyph(g, "trash", x, y, 14, White, a * near);
                g.Restore();
                Spot(SKRect.Create(x - 13, y - 13, 26, 26), Do.Window, drop);
                Stopping($"{Do.Window} {drop}", SKRect.Create(x - 12, y - 12, 24, 24), new(Do.Window, drop), 12);
            }
        }) { Words = "theme style " + string.Join(' ', which.Select(i => LookAt(i)?.Name)) };
    }
}
