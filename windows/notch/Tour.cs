using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The walkthrough, on the notch itself: it goes from page to page, and a caption below the page tells what is there.
/// After an update the same, with only what is new.
/// </summary>
public sealed partial class NotchView
{
    /// <param name="Since">The version that brought it. "See what's new" has everything newer than the version before.</param>
    /// <param name="Row">A setting to go to, and to light up.</param>
    /// <param name="If">When it's worth showing. A page that is switched off is always left out.</param>
    /// <param name="Part">Which part of a page that has a switch.</param>
    /// <param name="OnlyNew">Only worth telling to someone who knows how it was before.</param>
    public sealed record Stop(string Since, Page Page, string Title, string Text, string Row = "", Func<Settings, bool>? If = null, bool OnlyNew = false, int Part = 0);

    // A new feature is one more line here, at the place where it belongs. Each text has to fit on one line; a test checks that.
    public static readonly Stop[] Stops =
    [
        new("1.0", Page.Home, "This is your notch", "Point at the top of the screen to open it. Move away to close it."),
        new("2.2", Page.Home, "Everything moves now", "What changes fades, rolls or slides into place, on every page.", OnlyNew: true),
        new("1.0", Page.Home, "Everything has a tab", "Point at a picture above to see its name. Click it to go there."),
        new("3.2", Page.Home, "Your Discord call, right here", "In a call it's beside the notch, and here with mute and deafen.", If: s => s.Discord && s.DiscordCall),
        new("3.3", Page.Home, "Rain and the sun at a glance", "When rain comes, or when the sun rises or sets next.", If: s => s.Spot != null),
        new("1.0", Page.Quick, "Controls", "Volume, Wi-Fi and Bluetooth, tools like screenshots, and your PC."),
        new("3.0", Page.Quick, "Controls, tidied up", "Three small parts at the top: Main, Tools and PC.", OnlyNew: true),
        new("3.0", Page.Quick, "Discord", "Under Main: mute, deafen and see who is in your call.", If: s => s.Discord),
        new("3.4", Page.Quick, "Discord, easier to find", "It has a row under Main now, and opens from there too.", If: s => s.Discord, OnlyNew: true),
        new("1.0", Page.Find, "Search", "Type an app, a file or a sum. Ctrl+Alt+K opens it from anywhere."),
        .. Edition.Ai ? [new Stop("1.0", Page.Find, "Ask Claude", "Type a question in the same box. It needs an API key.", If: s => s.QuickAsk)] : Array.Empty<Stop>(),
        new("1.0", Page.Copy, "Tray: what you copied", "It's kept here. Click one to paste it."),
        new("1.0", Page.Shelf, "Tray: files", "Drop files on the notch to keep them at hand, then drag them out."),
        new("3.0", Page.Note, "One tab for three", "Copied things, files and your note share the Tray now.", OnlyNew: true),
        new("3.0", Page.Shelf, "Send to your phone", "Point at a file, click the phone, and scan the code."),
        new("1.0", Page.Note, "Tray: your note", "One note that's always here. It's saved as you type."),
        new("1.0", Page.Timer, "Timer and reminders", "Write \"call home at 5\" and it reminds you."),
        new("2.1", Page.Calendar, "Google Calendar", "Connect it here, and your next meeting shows here.", "Google Calendar"),
        new("2.3", Page.Calendar, "Sign in with Google", "Your calendar connects by itself now. Nothing to copy.", "Google Calendar", s => Google.Ours != null, OnlyNew: true),
        new("3.3", Page.Calendar, "Reminded in time", "30 minutes before an event, and when your calendar says so.", If: s => s.MeetingPopup),
        new("1.0", Page.Weather, "Weather", "The next hours and days for your town."),
        new("3.0", Page.Desktop, "A clock on your desktop", "Pick one of four, in any color and size, wherever you like."),
        new("3.1", Page.Desktop, "Clock on the screens you choose", "With two or more: the main one, another one, or all of them.", Row: "Its screen", If: _ => ManyScreens, Part: 1),
        new("3.0", Page.Desktop, "Wallpapers", "Calm, Anime, Space and Cars, or any picture of your own.", Part: 2),
        new("3.4", Page.Desktop, "New wallpapers", "Four kinds with nine pictures each. Open a card and pick one.", OnlyNew: true, Part: 2),
        .. Edition.Ai ? [new Stop("1.0", Page.Claude, "Claude Code and Codex", "See what they're doing, and answer their requests from here.", If: s => s.ClaudeCode || s.Codex || Edition.OffersAi)] : Array.Empty<Stop>(),
        new("3.3", Page.Settings, "Calmer while nothing goes on", "Only the time now. The date and the battery can come back here.", "When nothing goes on"),
        new("3.3", Page.Settings, "Only in the notch", "Windows' own pop-ups can stay away. Nothing gets lost.", "Only in the notch"),
        new("3.3", Page.Settings, "Before the sun sets", "A heads-up 30 minutes before. Dawn and dusk can be added.", "Sunset, 30 minutes before"),
        new("2.1", Page.Settings, "The orange dot", "It shows while an app uses your microphone or camera.", "Mic and camera in use"),
        new("1.0", Page.Settings, "Make it yours", "Colors, fonts, size and shape. You see each change right away.", "Color"),
        new("1.0", Page.Settings, "A slim strip", "The notch can shrink to a strip while a window fills the screen.", "Slim strip over maximised windows"),
        new("2.1", Page.Settings, "More than one screen", "Show it on the main screen, the second one, or all of them.", "Screen"),
        new("2.2", Page.Settings, "From screen to screen", "With Follow pointer, the notch slides over to where you are.", "Screen", OnlyNew: true),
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
        if (s.Page == Page.Desktop) DeskPart = s.Part;
        Go(s.Page);
        if (s.Page == Page.Settings && Settings.Find(s.Row) is >= 0 and var row)
        {
            GoGroup(Array.IndexOf(Settings.Groups, Settings.Rows[row].Group));
            // In the middle of the rows, if there are enough above it.
            _scrollTo[(int)Page.Settings] = Math.Clamp((GroupRows.IndexOf(row) - (Peek > 0 ? 1 : 2)) * RowH, 0, ScrollRoom(Page.Settings));
        }
        return true;
    }

    void Caption(SKCanvas g, double a)
    {
        double seen = a * Seen("tour", Touring, 14);
        if (Touring) (_told, _toldAt, _toldOf) = (Tour[TourAt], TourAt, Tour.Count);
        if (seen < 0.01 || _told is not { } s) return;
        float top = (float)_h.X - TourRoom;
        var area = new SKRect(-OpenW / 2, top, OpenW / 2, top + 54);
        using (var line = Ink(White, seen * 0.12)) g.DrawRect(SKRect.Create(L, top + 1, R - L, 1), line);
        Turn(g, "tour title", s.Title, seen, area, (words, x) => Text.Draw(g, words, L + 2, top + 24, 15, White, x, Semi));
        Turn(g, "tour text", s.Text, seen, area, (words, x) => Text.Draw(g, words, L + 2, top + 43, 12.5f, White, x * 0.65, room: R - L - 4));
        int from = _hot.Count;
        Quietly(g, "Skip", L + 2 + Text.Width("Skip", 12, Semi), top + 74, seen, Do.Tour, -1);
        double at = Ease("tour at", _toldAt, 14);
        float gap = Math.Min(11, 170f / _toldOf);
        for (int i = 0; i < _toldOf; i++)
            using (var dot = Ink(White, seen * Lerp(0.22, 1, Math.Clamp(1 - Math.Abs(at - i), 0, 1)))) g.DrawCircle((i - (_toldOf - 1) / 2f) * gap, top + 70, 2.6f, dot);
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

    public static Alert UpdatedAlert(string version) => new("", $"Updated to FaceNotch {Said(version)}", "There are new things to see", "news:", null, "home", Button: "See what's new", Second: "Not now");
}
