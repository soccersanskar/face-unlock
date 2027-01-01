using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The top of the page "Widgets" in Settings: the screen with what is on it, every widget to add, and the day the countdown waits for.</summary>
public sealed partial class NotchView
{
    /// <summary>What is typed for the countdown.</summary>
    public Editor CountDay { get; } = new(false, 60);
    bool _countWrong;

    /// <summary>What is looked for among the widgets to add.</summary>
    public Editor WidgetSeek { get; } = new(false, 30);
    /// <summary>Which group of them is shown. 0 is all.</summary>
    public int WidgetGroup { get; set; }
    public static readonly string[] WidgetGroups = ["All", "Time", "My day", "This PC", "Media"];
    static int GroupOf(string kind) => kind switch
    {
        "clock" or "timer" or "worldclock" or "sun" or "countdown" or "bigdate" or "focus" or "day" => 1,
        "battery" or "pc" or "performance" or "rings" or "network" or "disk" or "usage" => 3,
        "music" or "lyrics" or "record" or "photo" => 4,
        _ => 2
    };
    /// <summary>The widgets that fit the group and what was typed, by their number.</summary>
    public List<int> WidgetsFound => [.. Enumerable.Range(0, WidgetKinds.Length).Where(i => (WidgetGroup == 0 || GroupOf(WidgetKinds[i]) == WidgetGroup)
        && WidgetNames[i].Contains(WidgetSeek.Text.Trim(), StringComparison.OrdinalIgnoreCase))];

    const int GalleryAcross = 3;
    const float GalleryGap = 14, GalleryShown = 118, GalleryStep = GalleryShown + 36;
    int GalleryRows => Math.Max(1, (WidgetsFound.Count + GalleryAcross - 1) / GalleryAcross);

    void WidgetBlocks(List<Block> all)
    {
        all.Add(new("On your desktop", [new("widget screen", "On your desktop", "", 272, WidgetScreen) { Words = "widgets screen preview" },
            Link("remove widgets", "Remove all widgets", Settings.WidgetsLocked ? "Unlock to remove" : "", "Remove all", new(Do.Window, WinRemoveAll), Settings.Widgets.Count > 0, Settings.WidgetsLocked)], false));
        var under = new List<Entry>();
        int locked = Settings.Find("Lock widgets");
        if (locked >= 0) under.Add(Of(locked));
        under.Add(new("countdown day", "Countdown", "", 58, (g, at, a) =>
        {
            var has = Settings.Widgets.FirstOrDefault(w => w.Kind == "countdown");
            var (day, name) = CountdownOf(has?.More ?? "", Clock);
            var box = new SKRect(at.Right - WinIn - 268, at.MidY - 15, at.Right - WinIn, at.MidY + 15);
            var more = _countWrong ? "Write a day, such as June 12 or in 10 days" : (name == "" ? "Counts down to " : name + ", ") + day.ToString("d MMMM yyyy", CultureInfo.CurrentCulture);
            Titled_(g, "Countdown", more, at, a, box.Left - at.Left - WinIn - 12);
            Field(g, box, CountDay, CountDay.Text, "Trip, June 12", a, new(Do.Window, WinCount), 66);
            Knob(g, new SKRect(box.Right - 68, box.Top + 2, box.Right - 2, box.Bottom - 2), "Set", a, new(Do.Window, WinCountSet), CountDay.Text.Trim() != "");
        }) { Words = "countdown day date until" });
        all.Add(new("", under));
        if (Settings.Widgets.Any(o => o.Kind == "stocks")) all.Add(new("Stocks", StockRows()));
        if (StyledWidget is { } chosen) StyleBlocks(all, chosen);
        all.Add(new("Add widgets", [new("widget find", "Find a widget", "", 92, WidgetFilters) { Words = "widgets search filter find" },
            new("widget cards", "Add widgets", "Click one, or drag it onto your desktop", GalleryRows * GalleryStep, WidgetGallery) { Words = "widgets desktop add " + string.Join(' ', WidgetNames) }], false));
    }

    /// <summary>Takes what was typed for the countdown. Gives back what the widget keeps, or null if there is no day in it.</summary>
    public string? TakeCountDay()
    {
        _countWrong = !TryCountdown(CountDay.Text, Clock, out var more);
        _fading = true;
        if (_countWrong) return null;
        CountDay.Text = "";
        CountDay.Focused = false;
        for (int i = 0; i < Settings.Widgets.Count; i++) if (Settings.Widgets[i].Kind == "countdown") Settings.Widgets[i] = Settings.Widgets[i] with { More = more };
        return more;
    }

    void WidgetScreen(SKCanvas g, SKRect at, double a)
    {
        var box = SKRect.Create(at.MidX - 220, at.Top, 440, 248);
        LookPicture(g, box, ReadyLooks.Of(Settings, "now") with { Widgets = [] }, 18, a, 0);
        // The widgets themselves, where they are on a screen 1200 points wide.
        float s = box.Width / 1200;
        foreach (var w in Settings.Widgets)
        {
            var size = SizeOf(w);
            // One from a larger screen is shown at the edge of the small one.
            float wide_ = size.Width * s, high = size.Height * s;
            var there = SKRect.Create(box.Left + Math.Clamp((float)w.X * s, 0, Math.Max(0, box.Width - wide_)), box.Top + Math.Clamp((float)w.Y * s, 0, Math.Max(0, box.Height - high)), wide_, high);
            LiveWidget(g, w, there, a);
            int n = Settings.Widgets.IndexOf(w);
            if (w.Id == StyledWidget?.Id) Chosen_(g, there, 7, a * 0.9);
            if (n < 100) Spot(there, Do.WidgetStyle, Styling(StylePick, n));
        }
        var words = Settings.Widgets.Count == 0 ? "No widgets on it yet" : "Click one to change it. Drag them on the desktop to move them";
        Text.Draw(g, words, at.MidX - Text.Width(words, 12, SKFontStyleWeight.Normal) / 2, box.Bottom + 18, 12, White, a * 0.6);
    }

    /// <summary>Each widget as it would look on the desktop right now. The ones that are there have a ring and a tick.</summary>
    void WidgetGallery(SKCanvas g, SKRect at, double a)
    {
        float wide = (at.Width - (GalleryAcross - 1) * GalleryGap) / GalleryAcross;
        var found = WidgetsFound;
        if (found.Count == 0) Write(g, "Nothing by that name", at.Left + 4, at.Top + 24, 13, a * 0.6);
        for (int n = 0; n < found.Count; n++)
        {
            int i = found[n];
            var box = SKRect.Create(at.Left + n % GalleryAcross * (wide + GalleryGap), at.Top + n / GalleryAcross * GalleryStep, wide, GalleryShown);
            var kind = WidgetKinds[i];
            var placed = Settings.Widgets.FirstOrDefault(w => w.Kind == kind);
            double there = Seen("window widget " + i, placed != null, 16), hover = Hover(Do.WidgetPick, i);
            Push(g, box, Do.WidgetPick, i);
            Pasted(g, SpareWall.Value, box, 18, a, hover);
            LiveWidget(g, placed ?? new Widget("", kind, WidgetFirst(kind), 0, 0), SKRect.Inflate(box, -10, -9), a);
            Chosen_(g, box, 18, a * there);
            g.Restore();
            NameUnder(this, g, WidgetNames[i], box, a, there);
            Spot(new SKRect(box.Left, box.Top, box.Right, box.Bottom + 22), Do.WidgetPick, i);
        }
    }

    void WidgetFilters(SKCanvas g, SKRect at, double a)
    {
        var box = new SKRect(at.Left, at.Top + 8, at.Right, at.Top + 40);
        Field(g, box, WidgetSeek, WidgetSeek.Text, "Search widgets", a, new(Do.Window, WinWidgetSeek), 6);
        float x = at.Left;
        for (int i = 0; i < WidgetGroups.Length; i++)
        {
            float wide = Text.Width(WidgetGroups[i], 13, Semi) + 28;
            Knob(g, SKRect.Create(x, at.Top + 52, wide, 28), WidgetGroups[i], a, new(Do.WidgetFilter, i), WidgetGroup == i);
            x += wide + 8;
        }
    }

    /// <summary>The choices of the one that is picked on the small screen.</summary>
    void StyleBlocks(List<Block> all, Widget w)
    {
        int kind = Math.Max(0, Array.IndexOf(WidgetKinds, w.Kind));
        var rows = new List<Entry>
        {
            StyleRow("widget shape", "Shape", [.. WidgetSizes], w.Size, i => Styling(StyleShape, i)),
            StyleRow("widget zoom", "Size", [.. Zooms.Select(z => z + "%")], Array.IndexOf(Zooms, w.Zoom), i => Styling(StyleZoom, i))
        };
        if (w.Kind == "stocks") rows.Add(StyleRow("widget chart", "Chart", ["1 day", "1 month"], RangeOf(w.More) == "1M" ? 1 : 0, i => Styling(StyleBase, i)));
        if (WidgetClear(w.Kind)) rows.Add(StyleRow("widget surface", "Surface", ["As all", .. Surfaces.Names], w.Surface is { } s ? s + 1 : 0, i => Styling(StyleSurface, i)));
        if (!WidgetBare(w.Kind) && w.Kind != "photo") rows.Add(Swatches("widget card", "Card color", "No color of its own", w.Colour, StyleCard));
        if (w.Kind != "photo") rows.Add(Swatches("widget ink", "Text color", "White", w.Ink, StyleInk));
        rows.Add(new("widget undo", "Start over", "", 50, (g, at, a) =>
        {
            float right = at.Right - WinIn;
            Titled_(g, "This widget", "", at, a, 200);
            Knob(g, SKRect.Create(right - 84, at.MidY - 15, 84, 30), "Remove", a, new(Do.WidgetStyle, Styling(StyleRemove)));
            Knob(g, SKRect.Create(right - 84 - 8 - 150, at.MidY - 15, 150, 30), "Back to how it came", a, new(Do.WidgetStyle, Styling(StyleReset)));
        }) { Words = "widgets reset remove" });
        all.Add(new(WidgetNames[kind], rows));
    }

    /// <summary>A row of buttons side by side, below its name. More than five go on two rows, so that their names fit.</summary>
    Entry StyleRow(string key, string name, List<string> names, int chosen, Func<int, int> which)
    {
        int across = names.Count > 5 ? (names.Count + 1) / 2 : names.Count;
        return new(key, name, "", names.Count > across ? 110 : 76, (g, at, a) =>
        {
            Write(g, name, at.Left + WinIn, at.Top + 22, 14, a, Mid);
            float room = at.Width - 2 * WinIn, each = (room - (across - 1) * 6) / across;
            for (int i = 0; i < names.Count; i++)
                Knob(g, SKRect.Create(at.Left + WinIn + i % across * (each + 6), at.Top + 36 + i / across * 34, each, 28), names[i], a, new(Do.WidgetStyle, which(i)), i == chosen);
        }) { Words = "widgets " + name };
    }

    static bool Own(int colour) => colour >= 0 && !Paints.Any(p => p.Rgb == colour);

    /// <summary>Round spots of color, the first one for none.</summary>
    Entry Swatches(string key, string name, string none, int chosen, int what) => new(key, name, "", Own(chosen) ? 100 : 70, (g, at, a) =>
    {
        Write(g, name, at.Left + WinIn, at.Top + 22, 14, a, Mid);
        float room = at.Width - 2 * WinIn, step = Math.Min(34, room / (Paints.Length + 2));
        for (int i = 0; i <= Paints.Length; i++)
        {
            float x = at.Left + WinIn + 12 + i * step, y = at.Top + 48;
            var hot = new Hot(Do.WidgetStyle, Styling(what, i));
            PushSmall(g, x, y, hot.What, hot.Which);
            using (var back = Ink(i == 0 ? (what == StyleInk ? White : new SKColor(70, 70, 76)) : ColourFrom(Paints[i - 1].Rgb), a)) g.DrawCircle(x, y, 11, back);
            using (var rim = Line(White, a * 0.25, 1)) g.DrawCircle(x, y, 11, rim);
            if (i == 0 && what == StyleCard) using (var line = Line(White, a * 0.8, 1.5)) g.DrawLine(x - 6, y + 6, x + 6, y - 6, line);
            if (chosen == (i == 0 ? -1 : Paints[i - 1].Rgb)) using (var ring = Line(White, a, 2)) g.DrawCircle(x, y, 14.5f, ring);
            g.Restore();
            var spot = SKRect.Create(x - step / 2, y - 14, step, 28);
            Spot(spot, hot.What, hot.Which);
            Stopping($"{hot.What} {hot.Which}", spot, hot, 14);
        }
        // The last one is any colour: a ring of all of them, and a rainbow to pick from below.
        {
            float x = at.Left + WinIn + 12 + (Paints.Length + 1) * step, y = at.Top + 48;
            var hot = new Hot(Do.WidgetStyle, Styling(what, Paints.Length + 1 + Shades / 2));
            PushSmall(g, x, y, hot.What, hot.Which);
            using (var all = Ink(White, a)) { all.Shader = SKShader.CreateSweepGradient(new(x, y), Hues); g.DrawCircle(x, y, 11, all); }
            if (Own(chosen)) { using var mine = Ink(ColourFrom(chosen), a); g.DrawCircle(x, y, 7, mine); using var ring = Line(White, a, 2); g.DrawCircle(x, y, 14.5f, ring); }
            g.Restore();
            var spot = SKRect.Create(x - step / 2, y - 14, step, 28);
            Spot(spot, hot.What, hot.Which);
            Stopping($"{hot.What} {hot.Which}", spot, hot, 14);
        }
        if (!Own(chosen)) return;
        var bar = SKRect.Create(at.Left + WinIn, at.Top + 76, room, 7);
        using (var all = Ink(White, a)) { all.Shader = SKShader.CreateLinearGradient(new(bar.Left, 0), new(bar.Right, 0), Hues, SKShaderTileMode.Clamp); g.DrawRoundRect(bar, 3.5f, 3.5f, all); }
        ColourFrom(chosen).ToHsv(out float hue, out _, out _);
        using (var knob = Ink(White, a)) g.DrawCircle(bar.Left + bar.Width * hue / 360, bar.MidY, 8, knob);
        using (var dot = Ink(ColourFrom(chosen), a)) g.DrawCircle(bar.Left + bar.Width * hue / 360, bar.MidY, 5, dot);
        for (int i = 0; i < Shades; i++) Spot(SKRect.Create(bar.Left + i * bar.Width / Shades, bar.MidY - 11, bar.Width / Shades, 22), Do.WidgetStyle, Styling(what, Paints.Length + 1 + i));
    }) { Words = "widgets " + name + " " + none };

    void LiveWidget(SKCanvas g, Widget w, SKRect room, double a)
    {
        var size = WidgetSize(w.Size);
        float s = Math.Min(room.Width / size.Width, room.Height / size.Height);
        using var seen = Ink(White, a);
        g.SaveLayer(SKRect.Inflate(room, 4, 4), seen);
        g.Translate(room.MidX - size.Width * s / 2, room.MidY - size.Height * s / 2);
        g.Scale(s);
        // The plate has no wallpaper behind it here, so glass is shown as what it falls back to.
        DrawWidgetPlate(g, w, size, SKRect.Create(size), null);
        DrawWidget(g, w, Clock, w.Kind == "photo" ? WidgetPhotos.GetValueOrDefault(w.More) : null);
        g.Restore();
        Text.Family = 0;
    }
}
