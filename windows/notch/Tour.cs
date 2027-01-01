using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The walkthrough, on the notch itself: it goes from page to page, and a caption below the page tells what is there.
/// After an update the same, with only what is new.
/// </summary>
public sealed partial class NotchView
{
    /// <param name="Since">The version that brought it. "See what's new" has everything newer than the version before.</param>
    /// <param name="Page">Where it is in the notch. Settings for what is in the settings window.</param>
    /// <param name="Row">A setting to go to, and to light up.</param>
    /// <param name="If">When it's worth showing. A page that is switched off is always left out.</param>
    /// <param name="Part">Which part of a page that has a switch.</param>
    /// <param name="OnlyNew">Only worth telling to someone who knows how it was before.</param>
    /// <param name="Pane">The page of the settings window, where there is no row to go to.</param>
    /// <param name="At">What the ring goes around: everything that is pressed this way, or the one with the number N.</param>
    public sealed record Stop(string Since, Page Page, string Title, string Text, string Row = "", Func<Settings, bool>? If = null, bool OnlyNew = false, int Part = 0, string Pane = "", Do At = Do.None, int N = -1);

    // A new feature is one more line here, at the place where it belongs. Each text has to fit on one line; a test checks that.
    public static readonly Stop[] Stops =
    [
        new("1.0", Page.Home, "This is your notch", "Point at the top of the screen to open it. Move away to close it."),
        new("2.2", Page.Home, "Everything moves now", "What changes fades, rolls or slides into place, on every page.", OnlyNew: true),
        new("4.0", Page.Home, "Small movements", "Buttons give a little, numbers roll and signs turn into each other.", OnlyNew: true),
        new("1.0", Page.Home, "Everything has a tab", "Point at a picture above to see its name. Click it to go there.", At: Do.Page),
        new("4.0", Page.Home, "The rest is under More", "The three dots hold the other pages. Drag a picture to sort them.", At: Do.Page, N: (int)Page.More),
        new("3.2", Page.Home, "Your Discord call, right here", "In a call it's beside the notch, and here with mute and deafen.", If: s => s.Discord && s.DiscordCall, At: Do.Discord),
        new("3.3", Page.Home, "Rain and the sun at a glance", "When rain comes, or when the sun rises or sets next.", If: s => s.Spot != null, At: Do.Glance),
        new("4.0", Page.Music, "A page for your music", "Shuffle, repeat, the volume, and the songs you heard before."),
        new("1.0", Page.Quick, "Controls", "Volume, Wi-Fi and Bluetooth, tools like screenshots, and your PC."),
        new("4.0", Page.Quick, "Controls in three", "Main, Tools and System. This switch goes between them.", At: Do.Part),
        new("4.0", Page.Quick, "Tools", "Screenshot, record, copy text, pick a color and the mirror.", Part: 1),
        new("4.0", Page.Quick, "Power and performance", "Pick a power mode, or one switch for full performance.", Part: 2, At: Do.PowerMode),
        new("3.0", Page.Quick, "Discord", "Mute, deafen and see who is in your call.", If: s => s.Discord, At: Do.Discord),
        new("3.4", Page.Quick, "Discord, easier to find", "It has a row of its own here, and opens from there too.", If: s => s.Discord, OnlyNew: true, At: Do.Discord),
        new("1.0", Page.Find, "Search", "Type an app, a file or a sum. Ctrl+Alt+K opens it from anywhere."),
        .. Edition.Ai ? [new Stop("1.0", Page.Find, "Ask Claude", "Type a question in the same box. It needs an API key.", If: s => s.QuickAsk)] : Array.Empty<Stop>(),
        new("1.0", Page.Copy, "Tray: what you copied", "It's kept here. Click one to paste it."),
        new("1.0", Page.Shelf, "Tray: files", "Drop files on the notch to keep them at hand, then drag them out."),
        new("4.0", Page.Shelf, "Sweep it away, or sort it", "Sweep a file up to remove it, and undo that for five seconds."),
        new("3.0", Page.Note, "One tab for three", "Copied things, files and your note share the Tray now.", OnlyNew: true, At: Do.TrayPart),
        new("3.0", Page.Shelf, "Send to your phone", "Point at a file, click the phone, and scan the code."),
        new("1.0", Page.Note, "Tray: your note", "One note that's always here. It's saved as you type."),
        new("1.0", Page.Timer, "Timer and reminders", "Write \"call home at 5\" and it reminds you."),
        new("2.1", Page.Calendar, "Google Calendar", "Connect it here, and your next meeting shows here.", "Google Calendar"),
        new("2.3", Page.Calendar, "Sign in with Google", "Your calendar connects by itself now. Nothing to copy.", "Google Calendar", s => Google.Ours != null, OnlyNew: true),
        new("3.3", Page.Calendar, "Reminded in time", "30 minutes before an event, and when your calendar says so.", If: s => s.MeetingPopup),
        new("4.0", Page.Weather, "Weather is one click away", "Its tab is in the row now. The timer is under More.", OnlyNew: true),
        new("1.0", Page.Weather, "Weather", "The next hours and days for your town."),
        new("4.0", Page.Settings, "Settings have a window now", "Every page at the left, and a search that finds any of them.", Pane: "General"),
        new("4.1", Page.Home, "Our own search", "Start and Search on the dock open it now."),
        new("4.0", Page.Settings, "Widgets for your desktop", "Click one to add it, or drag it where you want it.", Pane: "Widgets"),
        new("3.0", Page.Settings, "A clock on your desktop", "Pick one of four, in any color and size, wherever you like.", "Clock on the desktop"),
        new("3.1", Page.Settings, "Clock on the screens you choose", "With two or more: the main one, another one, or all of them.", "Its screen", _ => ManyScreens),
        new("3.0", Page.Settings, "Wallpapers", "Six kinds of pictures, or any picture of your own.", If: _ => Wallpapers.All.Length > 0, Pane: "Wallpaper"),
        new("4.0", Page.Settings, "New wallpapers", "Sorted into sections. Click one to see it large.", If: _ => Wallpapers.All.Length > 0, OnlyNew: true, Pane: "Wallpaper"),
        new("4.0", Page.Settings, "Wallpapers that move", "They are under Animated. Or use your own video.", If: _ => Wallpapers.All.Length > 0, Row: "How fast it moves", Pane: "Wallpaper"),
        new("4.0", Page.Settings, "Colors from your wallpaper", "The notch can take its colors from the picture behind it.", "Match everything to the wallpaper"),
        .. Edition.Ai ? [new Stop("1.0", Page.Claude, "Claude Code and Codex", "See what they're doing, and answer their requests from here.", If: s => s.ClaudeCode || s.Codex || Edition.OffersAi)] : Array.Empty<Stop>(),
        new("3.3", Page.Settings, "Calmer while nothing goes on", "Only the time now. The date and the battery can come back here.", "When nothing goes on"),
        new("4.0", Page.Settings, "Whole looks", "One click changes the notch, clock, widgets and wallpaper.", Pane: "Looks"),
        new("4.0", Page.Settings, "A dock for your apps", "In place of the taskbar, in seven designs, at three sides.", "Dock instead of the taskbar"),
        new("4.0", Page.Settings, "Only in the notch", "Notifications show here, not at the side. Switch it off here.", "Only in the notch"),
        new("4.0", Page.Settings, "Notifications that light up", "Bigger, livelier, and in the color of the app they're from.", "Color of the app"),
        new("4.0", Page.Settings, "Glass, or a color you like", "Clear glass, frosted, a soft gradient, or black as ever.", "Surface"),
        new("4.0", Page.Settings, "What the notch may use", "Every permission in one place, with a button for what's missing.", "Permissions"),
        .. Edition.Face ? [new Stop("4.0", Page.Settings, "Face unlock on one page", "Add a face, try it and change your password, all on one page.", Pane: "Face unlock"),
            new Stop("4.1", Page.Settings, "A lock that springs open", "It turns into a check mark when face unlock knows you.", "Face unlock animation")] : Array.Empty<Stop>(),
        new("3.3", Page.Settings, "Before the sun sets", "A card with a sound 30 minutes before.", "Sunrise and sunset"),
        new("2.1", Page.Settings, "The orange dot", "It shows while an app uses your microphone or camera.", "Mic and camera in use"),
        new("1.0", Page.Settings, "Make it yours", "Colors, fonts, size and shape. You see each change right away.", "Color"),
        new("1.0", Page.Settings, "A slim strip", "The notch can shrink to a strip while a window fills the screen.", "Slim strip over maximised windows"),
        new("2.1", Page.Settings, "More than one screen", "Show it on the main screen, the second one, or all of them.", "Screen"),
        new("2.2", Page.Settings, "From screen to screen", "With Follow pointer, the notch slides over to where you are.", "Screen", OnlyNew: true),
        new("4.0", Page.Settings, "Tell us what you think", "Suggestions and bugs, at the bottom left of the settings.", Pane: Feedback),
        new("4.2", Page.Home, "Say what you want", "Click the microphone and say it, like “play my music”.", If: s => s.Commands, At: Do.Talk),
        new("4.2", Page.Settings, "Everything you can say", "The list, the shortcut, and names for Discord calls.", "Voice commands"),
        new("4.2.1", Page.Quick, "Your laptop's power mode", "On a Lenovo gaming laptop, these switch the laptop's own mode too.", Part: 2, At: Do.PowerMode, OnlyNew: true),
        new("4.2.1", Page.Settings, "End task from the dock", "Right-click an app in the dock to end it at once.", "Dock instead of the taskbar", OnlyNew: true),
        new("4.2.2", Page.Settings, "Delete for widgets", "Point at a widget or the clock and press Delete. Locked ones stay.", "Clock on the desktop", OnlyNew: true),
        new("4.2.4", Page.Settings, "Your apps, sorted", "The dock's search panel sorts them into sections and takes your glass.", "Dock instead of the taskbar", OnlyNew: true),
        new("4.3", Page.Settings, "Stocks on your desktop", "A new widget for the shares you pick, with your own free key.", Pane: "Widgets", OnlyNew: true),
        new("4.3", Page.Settings, "Any color you like", "The Color surface takes any color, and the dock and widgets follow.", "Surface", OnlyNew: true),
        new("4.3.1", Page.Settings, "Need wallpapers?", "A button under Wallpaper opens DesktopHut.", Pane: "Wallpaper", OnlyNew: true),
        new("4.3.1", Page.Settings, "Clear glass", "On liquid glass, the first dot under Glass color: no tint, no blur.", "Glass color", OnlyNew: true),
        new("4.4", Page.Settings, "Make the pointer yours", "Styles, colors, sizes, your own picture, and a ring when you click.", Pane: "Cursor"),
        new("2.1", Page.Settings, "See this again", "The walkthrough and what's new are always here.", "Walkthrough"),
    ];

    /// <summary>What to walk through: everything, or only what came after a version.</summary>
    public List<Stop> Route(string? after = null) =>
        [.. Stops.Where(s => (after == null ? !s.OnlyNew : Number(s.Since) > Number(after)) && Has(s.Page) && s.If?.Invoke(Settings) != false && (s.Row == "" || Settings.Find(s.Row) >= 0))];
    static Version Number(string v) => Version.TryParse(v, out var n) ? new(n.Major, n.Minor, Math.Max(0, n.Build)) : new(0, 0, 0);

    /// <summary>What is being walked through, or nothing.</summary>
    public IReadOnlyList<Stop> Tour { get; private set; } = [];
    public int TourAt { get; private set; }
    public bool Touring => Tour.Count > 0;
    Stop? _told;
    double _toldSince;
    /// <summary>A stop's button that opens the settings window: this plus the step.</summary>
    public const int TourShow = 1000;
    /// <summary>How long the ring stays at the tab before it goes on to the thing itself.</summary>
    const double AtTab = 1.5;

    /// <summary>Where a stop is, in a few words.</summary>
    public string Where(Stop s)
    {
        if (s.Page == Page.Settings)
            return s.Pane == Feedback ? "Settings, bottom left" : "Settings, " + (s.Row != "" && Settings.Find(s.Row) is >= 0 and var row ? PageOf(row) : s.Pane);
        if (s.Page == Page.Quick) return "Controls, " + ControlNames[s.Part];
        return s.Page switch { Page.Copy or Page.Shelf or Page.Note => "Tray", Page.Find => "Search", Page.Claude => "Claude", var p => p.ToString() };
    }

    /// <summary>Where the ring is on its way to: first the tab, then the thing.</summary>
    SKRect TourTarget(Stop s)
    {
        SKRect Around(double x) => SKRect.Create((float)x - 16, TabY - TabTall / 2, 32, TabTall);
        var page = new SKRect(L - 8, PageTop - 6, R + 8, (float)_h.X - TourRoom - 5);
        if (s.Page == Page.Settings) return Around(TabAt(Page.Settings));
        SKRect tab = Around(TabAt(s.Page));
        tab.Right += (float)Spread(new(Do.Page, (int)TabOf(s.Page)));
        if (_time - _toldSince < AtTab) return tab;
        if (s.At == Do.None) return page;
        SKRect found = SKRect.Empty;
        foreach (var (area, hot) in _hot)
        {
            if (hot.What != s.At || s.N >= 0 && hot.Which != s.N || s.At == Do.Page && (Page)hot.Which == Page.Settings) continue;
            if (found.IsEmpty) found = area; else found.Union(area);
        }
        // The tabs reach higher and lower than what is seen of them.
        if (s.At == Do.Page && !found.IsEmpty) found = new(found.Left + 1, TabY - TabTall / 2, found.Right - 1, TabY + TabTall / 2);
        return found.IsEmpty ? page : found;
    }

    /// <summary>The ring of the walkthrough, with the rest of the notch half dark.</summary>
    void Ringed(SKCanvas g, double a)
    {
        double seen = a * Seen("tour", Touring, 14);
        if (seen < 0.01 || _told is not { } s) return;
        var to = TourTarget(s);
        float Side(string name, float v) => Calm ? v : (float)Ease("tour ring " + name, v, 12);
        var at = new SKRect(Side("l", to.Left), Side("t", to.Top), Side("r", to.Right), Side("b", to.Bottom));
        float round = Math.Min(16, at.Height / 2);
        g.Save();
        using (var hole = new SKRoundRect(at, round)) g.ClipRoundRect(hole, SKClipOperation.Difference, true);
        using (var dark = Ink(SKColors.Black, 0.5 * seen)) g.DrawRect(new SKRect(-OpenW, 0, OpenW, (float)_h.X - TourRoom * (float)Seen("tour", Touring, 14)), dark);
        g.Restore();
        // It breathes a few times at each place, and then holds still.
        double since = _time - _toldSince, pulse = 0;
        if (!Calm && Touring && since < 6) { pulse = (1 - Math.Cos(since * Math.PI * 2 / 1.5)) / 2; _fading = true; }
        var ring = SKRect.Inflate(at, 1.5f + 1.5f * (float)pulse, 1.5f + 1.5f * (float)pulse);
        using (var glow = Line(White, seen * (0.1 + 0.15 * pulse), 4)) g.DrawRoundRect(ring, round + 2, round + 2, glow);
        using (var line = Line(White, seen * (0.95 - 0.25 * pulse), 1.6f)) g.DrawRoundRect(ring, round + 1.5f, round + 1.5f, line);
    }
    int _toldAt, _toldOf = 1;
    const float TourRoom = 96;
    /// <summary>The setting that is being shown.</summary>
    int TourRow => Touring && Tour[TourAt].Row is { Length: > 0 } row ? Settings.Find(row) : -1;

    public void Walk(IReadOnlyList<Stop> route) { Tour = route; TourTo(0); }
    public void EndTour() { Tour = []; TourAt = 0; }

    /// <summary>Goes to a step. After the last one it's over, and it says so.</summary>
    public bool TourTo(int step)
    {
        if (step < 0 || step >= Tour.Count) { EndTour(); return false; }
        TourAt = step;
        var s = Tour[step];
        // What is in the settings window is only pointed to from here, at the gear. Show opens it.
        Go(s.Page == Page.Settings ? Page.Home : s.Page);
        if (s.Page == Page.Quick) ControlsPart = s.Part;
        _toldSince = _time;
        return true;
    }

    /// <summary>Brings a setting into view.</summary>
    public void ShowRow(string name)
    {
        RowAsked = name;
        if (Settings.Find(name) is >= 0 and var row)
        {
            GoGroup(Array.IndexOf(Settings.Groups, Settings.Rows[row].Group));
            // In the middle of the rows, if there are enough above it.
            _scrollTo[(int)Page.Settings] = Math.Clamp((GroupRows.IndexOf(row) - (Peek > 0 ? 1 : 2)) * RowH, 0, ScrollRoom(Page.Settings));
        }
    }

    void Caption(SKCanvas g, double a)
    {
        double seen = a * Seen("tour", Touring, 14);
        if (Touring) (_told, _toldAt, _toldOf) = (Tour[TourAt], TourAt, Tour.Count);
        if (seen < 0.01 || _told is not { } s) return;
        float top = (float)_h.X - TourRoom;
        var area = new SKRect(-OpenW / 2, top, OpenW / 2, top + 54);
        using (var line = Ink(White, seen * 0.12)) g.DrawRect(SKRect.Create(L, top + 1, R - L, 1), line);
        var where = Where(s);
        float wide = Text.Width(where, 11, Mid);
        Turn(g, "tour title", s.Title, seen, area, (words, x) => Text.Draw(g, words, L + 2, top + 24, 15, White, x, Semi, R - L - wide - 26));
        Turn(g, "tour where", where, seen, area, (words, x) =>
        {
            float w = Text.Width(words, 11, Mid);
            using (var back = Ink(White, x * 0.12)) g.DrawRoundRect(SKRect.Create(R - w - 16, top + 10, w + 14, 18), 9, 9, back);
            Text.Draw(g, words, R - w - 9, top + 23, 11, White, x * 0.75, Mid);
        });
        Turn(g, "tour text", s.Text, seen, area, (words, x) => Text.Draw(g, words, L + 2, top + 43, 12.5f, White, x * 0.65, room: R - L - 4));
        int from = _hot.Count;
        Quietly(g, "Skip", L + 2 + Text.Width("Skip", 12, Semi), top + 74, seen, Do.Tour, -1);
        double at = Ease("tour at", _toldAt, 14);
        double shows = Seen("tour show", s.Page == Page.Settings, 14), dots = seen * (1 - shows);
        float gap = 11;
        if (_toldOf <= 14)
            for (int i = 0; i < _toldOf && dots > 0.01; i++)
                using (var dot = Ink(White, dots * Lerp(0.22, 1, Math.Clamp(1 - Math.Abs(at - i), 0, 1)))) g.DrawCircle((i - (_toldOf - 1) / 2f) * gap, top + 70, 2.6f, dot);
        else if (dots > 0.01)
        {
            // Too many for dots: a line that fills.
            using (var rail = Ink(White, dots * 0.2)) g.DrawRoundRect(SKRect.Create(-60, top + 68, 120, 4), 2, 2, rail);
            using var full = Ink(White, dots * 0.9);
            g.DrawRoundRect(SKRect.Create(-60, top + 68, Math.Max(4, 120 * (float)((at + 1) / _toldOf)), 4), 2, 2, full);
        }
        // Where the dots are otherwise: what opens the place in the settings window.
        if (shows > 0.01)
        {
            int before = _hot.Count;
            Pill(g, SKRect.Create(-44, top + 55, 88, 30), "Show", seen * shows, Do.Tour, TourShow + _toldAt);
            if (s.Page != Page.Settings) _hot.RemoveRange(before, _hot.Count - before);
        }
        Pill(g, SKRect.Create(R - 92, top + 55, 92, 30), _toldAt == _toldOf - 1 ? "Done" : "Next", seen, Do.Tour, _toldAt + 1, strong: true);
        if (!Touring) _hot.RemoveRange(from, _hot.Count - from);
    }

    /// <summary>A soft light behind the setting that is being shown.</summary>
    void TourLight(SKCanvas g, int row, float cy, double seen)
    {
        double lit = Seen("tour row " + row, TourRow == row, 8);
        if (lit < 0.01) return;
        using var back = Ink(White, seen * lit * 0.13);
        g.DrawRoundRect(SKRect.Create(L - 6, cy - 17, R - L + 12, 34), 11, 11, back);
    }

    public static Alert UpdatedAlert(string version) => new("", $"Updated to FaceNotch {Said(version)} Beta", "There are new things to see", "news:", null, "home", Button: "See what's new", Second: "Not now");
}
