using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What is on each page of the settings window. Rows that nobody placed here still show up, at the end of the page of their group.</summary>
public sealed partial class NotchView
{
    /// <summary>The pages in their order, with their pictures. One without anything on it is left out.</summary>
    const string Feedback = "Suggestions and bugs";
    static (string Name, string Icon)[] AllPages => _allPages ??=
    [
        ("General", "grid"), ("Look", "palette"), ("Cursor", "pointer"), ("Notch", "notch"),
        ("Notifications", "bell"), ("Dock", "dock"), ("Widgets", "puzzle"), ("Wallpaper", "wallpaper"), ("Face unlock", "scan"), ("AI", "stars"), .. Strangers.Select(s => (s, "more")), ("About", "info")
    ];
    static (string, string)[]? _allPages; // not filled at the start, as that would need the settings before their time

    /// <summary>Where the rows go: the page, a title, and the rows below it. "Ctrl+" is every shortcut.</summary>
    static readonly (string Page, string Title, string[] Rows)[] Plan =
    [
        ("General", "", ["Open it by", "Place", "Screen", "Hide in full screen"]),
        ("General", "", ["Permissions"]),
        ("Cursor", "", ["Pointer color", "Your pointer color", "Pointer size"]),
        ("Cursor", "Clicks", ["Click effect"]),
        ("General", "Start and updates", ["Start with Windows", "Icon by the clock", "Look for new versions"]),
        ("General", "Shortcuts", ["Ctrl+"]),
        ("Look", "", ["Gradient", "First color", "Second color", "Tint", "Glass color", "Your glass color", "Background", "Any background color", "Corners", "Color", "Your own color", "Size", "Animations", "Buttons under the pointer"]),
        ("Look", "Fonts", ["Font"]),
        ("Look", "The clock", ["Hours", "Seconds", "Closed notch in your color", "Date when closed"]),
        ("Notch", "What it shows", ["When nothing goes on", "Left", "Middle", "Right", "Width", "Only a few things at once"]),
        ("Notch", "While music plays", ["Title of what is playing", "Time while music plays", "Line that follows the song", "Sound bars follow the real sound", "Cleaner while something plays"]),
        ("Notch", "Also there", ["Own bubble for a second thing", "Bluetooth device while connected", "Mic and camera in use", "Line for timers and downloads", "Slim strip over maximised windows"]),
        ("Notch", "", ["Opens on"]),
        ("Notch", "Music", ["Music", "Music page", "Lyrics while a song plays"]),
        ("Notch", "Home", ["Weather on the home page", "To-do and timers on Home"]),
        ("Notch", "Tools", ["Tools page"]),
        ("Notch", "Weather", ["Weather page", "Weather for", "Temperature"]),
        ("Notch", "Tray", ["Copy bar", "Copy bar pastes when you click", "File shelf", "Zip, shrink or convert what you drop", "Note", "Snippets"]),
        ("Notch", "Timer and search", ["Timer, stopwatch and reminders", "Focus: no pop-ups while it runs", "Search for apps and files"]),
        ("Notch", "Calendar", ["Calendar", "Google Calendar"]),
        ("Notch", "Controls", ["Quick controls", "Recordings have the PC's sound", "Picked colors are copied as"]),
        ("Notch", "Discord", ["Discord in the controls", "Discord call beside the notch"]),
        ("Notch", "Voice commands", ["Voice commands", "Shortcut to speak"]),
        ("Notifications", "From your apps", ["Notifications of other apps", "Only in the notch", "Show what notifications say", "Color of the app"]),
        ("Notifications", "Email", ["Email cards", "Your inbox"]),
        ("Notifications", "Reminders", ["Calendar, 30 minutes before", "Rain on its way", "Sunrise and sunset"]),
        ("Notifications", "From the notch", ["Finished downloads", "Bluetooth devices", "Volume", "Volume and brightness", "Name of a new song", "Caps Lock and Num Lock"]),
        ("Notifications", "Sound", ["Sound of notifications", "Volume of notifications"]),
        ("About", "Help", ["Walkthrough", "What's new"]),
        ("Widgets", "Desktop clock", ["Clock on the desktop", "Its place", "Its screen", "Its size"]),
        ("Widgets", "What the clock shows", ["Show the day", "Show the date", "Show the time", "Second city", "Weather with the clock", "Music with the clock"]),
        ("Widgets", "The clock's letters and colors", ["Its color", "Any other color", "Color of the date", "Size of the date"]),
        ("Widgets", "Behind and around the clock", ["Its shadow", "How solid it is", "Behind the clock"]),
        ("Wallpaper", "", ["Match everything to the wallpaper"]),
        ("Wallpaper", "Adjust", ["Dim the wallpaper", "Blur the wallpaper", "Color strength"]),
        ("Wallpaper", "Movement", ["How fast it moves", "Keep moving on battery"]),
        ("Dock", "", ["Dock instead of the taskbar", "Hides Windows' taskbar while it's on. Ctrl+Alt+D brings it back.", "Side", "Size of the dock", "Icons grow under the pointer", "Show the dock", "Screen of the dock"]),
        ("Face unlock", "In the notch", ["Face unlock animation"]),
        ("AI", "Ask Claude", ["Ask Claude in the search box", "Claude API key", "It answers with"]),
        ("AI", "Claude Code and Codex", ["Claude Code", "Answer its requests here", "Claude Code's limits", "Codex", "Sound when one is done", "Glow around its bubble"]),
    ];

    /// <summary>Another name than in the notch, where there is more room or a better word.</summary>
    static string Named(Settings.Row row) => row.Label switch
    {
        "Color" when row.Group == "Look" => "Accent", "Animations" => "Movement",
        "Focus: no pop-ups while it runs" => "Focus", "Volume" when row.Group == "Pop-ups" => "Volume when it changes", "It answers with" => "Claude answers with", var l => l
    };

    /// <summary>A second line, where the name alone leaves a question.</summary>
    static string MoreOf(Settings.Row row) => row.Label switch
    {
        "Click effect" => "A little ring or burst where you click", "Pointer size" => "On top of Windows' own size",
        "Tint" => "Darker is easier to read", "Hide in full screen" => "Out of the way of games and videos",
        "Look for new versions" => "You are always asked first", "Permissions" => "What the notch may use, and why", "Slim strip over maximised windows" => "So that nothing at the top is covered", "Only in the notch" => "Windows' own pop-ups stay quiet", "Email cards" => "Who wrote and the subject, never the rest", "Your inbox" => "Needs an app password, not a sign-in",
        "Cleaner while something plays" => "No weather or battery beside a song", "Own bubble for a second thing" => "A timer or call gets its own small bubble", "Focus: no pop-ups while it runs" => "No pop-ups while the timer runs",
        "Mic and camera in use" => "An orange dot while an app listens or looks", "Claude Code" => "See what it does, and answer it from the notch", "Claude Code's limits" => "Shows how much of your plan you've used",
        "Walkthrough" => "Two minutes through everything it can do",
        "Match everything to the wallpaper" => "Color, corners, font and material follow the picture",
        "Dim the wallpaper" => "Easier to read icons", "Blur the wallpaper" => "Calmer behind your windows", "Color strength" => "0 is black and white",
        "How fast it moves" => "Slower is calmer", "Keep moving on battery" => "Uses more power", "Behind the clock" => "A soft plate, for busy pictures",
        "Its shadow" => "So it reads on light pictures", "Second city" => "For the style with two cities", "Buttons under the pointer" => "What a button does when you point at it",
        "Shape" => "Grown from the edge, or floating", "Corners" => "From square to round", "Size" => "Of the whole notch", "Animations" => "How lively it moves",
        "Color" => "For switches, lines and highlights", "Background" => "The color of the notch itself", "Font" => "For the whole notch",
        "Open it by" => "How you open the notch", "Place" => "Where on the top edge it sits", "Screen" => "Which screens have it",
        "Hours" => "12 or 24", "Seconds" => "Where the time shows them", "Width" => "Of the closed notch", "Its size" => "Larger or smaller clock", "What's new" => "What the last update brought", "Desktop clock and wallpapers" => "Four styles of the clock, and 54 pictures",
        "Copy bar" => "Keeps what you copied", "File shelf" => "Drop files on the notch to keep them at hand", "Only a few things at once" => "Less important things wait until you open",
        "Its screen" => "Which screens the clock is on", "Voice commands" => "Heard on this PC, and only when you ask", "Shortcut to speak" => "Or the microphone in the open notch", "Codex" => "Shows what Codex is doing in the notch", "Start with Windows" => "There as soon as you sign in", "Closed notch in your color" => "Uses your Accent color. White until changed", "Date when closed" => "How the date looks in the closed notch", "When nothing goes on" => "What the closed notch shows when idle", "Left" => "Shows here while the notch is closed", "Middle" => "Shows here while the notch is closed", "Right" => "Shows here while the notch is closed", "Title of what is playing" => "The song's name, in the closed notch", "Time while music plays" => "Keeps the clock there during a song", "Line that follows the song" => "How far into the song you are", "Sound bars follow the real sound" => "The little bars move with what you hear", "Bluetooth device while connected" => "Its icon and battery stay in the notch", "Line for timers and downloads" => "Runs along the edge of the closed notch", "Opens on" => "The page you see when the notch opens", "Music" => "Shows what is playing, with controls", "Music page" => "A tab with player controls and past songs", "Lyrics while a song plays" => "Words in time with the song, from the web", "Tools page" => "Calculator, screenshot, mirror and more", "Quick controls" => "Buttons for Wi-Fi, Bluetooth, mute and more", "Snippets" => "Text you save to paste again", "Discord in the controls" => "Mute, deafen and see who is in your call", "Discord call beside the notch" => "A small bubble while you are in a call", "Picked colors are copied as" => "The code style for a color you pick", "Color of the app" => "Each pop-up is lit in that app's color", "Show what notifications say" => "Off hides the words of each message", "Volume and brightness" => "Where their level bar shows", "Bluetooth devices" => "When one connects, leaves or runs low", "Face unlock animation" => "Plays when your face unlocks the PC", "Show the dock" => "Always stays on top. On hover shows at the edge", "Claude API key" => "From Anthropic. Needed to ask Claude", "It answers with" => "Opus is smartest, Haiku is fastest", "Answer its requests here" => "Allow or deny Claude Code from the notch", "Sound when one is done" => "When Claude Code or Codex finishes", "Glow around its bubble" => "Lights up while it works or needs you", "Stock alerts" => "A note when a share moves 5% in a day", "How solid it is" => "Lower lets the picture show through",
        _ => ""
    };

    /// <summary>Groups that came along without a page here get one of their own.</summary>
    static string[] Strangers => [.. Settings.Rows.Where(r => Home(r.Group) == null).Select(r => r.Group).Distinct()];
    static string? Home(string group) => group switch
    {
        "Look" => "Look", "Cursor" => "Cursor", "Fonts" => "Look", "Closed" or "Pages" or "" => "Notch", "AI" => "AI", "Pop-ups" => "Notifications", "General" or "Permissions" => "General",
        "Desktop" or "Widgets" => "Widgets", "Dock" => "Dock", "Wallpaper" or "Wallpapers" => "Wallpaper", "Looks" => "Look", "Controls" => "Notch", "Face unlock" => "Face unlock", "Voice" => "Notch", _ => null
    };

    static bool Fits(string rule, Settings.Row row) => rule == row.Label || rule == "Ctrl+" && row.Label.StartsWith(rule);
    static int PlannedAt(Settings.Row row) => Array.FindIndex(Plan, p => p.Rows.Any(r => Fits(r, row)));

    /// <summary>The page a setting is on.</summary>
    static string PageOf(int i)
    {
        var row = Settings.Rows[i];
        if (PlannedAt(row) is >= 0 and var at) return Plan[at].Page;
        if (row.Group is "Desktop" or "Look" && row.Label.Contains("wallpaper", StringComparison.OrdinalIgnoreCase)) return "Wallpaper";
        if (row.Group is "Desktop" or "Look" && row.Label.Contains("dock", StringComparison.OrdinalIgnoreCase)) return "Dock";
        return Home(row.Group) ?? row.Group;
    }

    int[] ShownPages => [.. Enumerable.Range(0, AllPages.Length).Where(p => AllPages[p].Name is "Look" or "About" or "General" || AllPages[p].Name == "Wallpaper" && Wallpapers.All.Length > 0 || AllPages[p].Name == "Face unlock" && Edition.Face || Placed_.Any(x => x.Page == AllPages[p].Name))];
    static (int Row, string Page)[] Placed_ => _placedRows ??= [.. Enumerable.Range(0, Settings.Rows.Length).Where(i => Settings.Find(Settings.Rows[i].Label) == i && Settings.Rows[i].Label != "Wallpapers that move").Select(i => (i, PageOf(i)))];
    static (int, string)[]? _placedRows;

    /// <summary>The Animated section of the wallpapers is the open one.</summary>
    bool _aliveTab;
    static bool Movement(Settings.Row row) => row.Label is "How much moves" or "How fast it moves";

    /// <summary>Everything about the clock on the desktop but its switch.</summary>
    static bool OfTheClock(Settings.Row row) => row.Label != "Clock on the desktop" && PlannedAt(row) is >= 0 and var at && Plan[at].Page == "Widgets";

    /// <summary>Rows that would do nothing right now stay away.</summary>
    bool Useful(Settings.Row row) => row.Label switch
    {
        "Your own color" => Settings.Accent == Look.Own, "Pointer color" or "Your pointer color" or "Pointer size" => row.If?.Invoke(Settings) ?? true, "Any other color" => Settings.DeskColour == Look.Own, "Gradient" => Settings.Surface == 4,
        "First color" or "Second color" => Settings.Surface == 4 && Settings.Gradient == Surfaces.OwnGradient, "Tint" => Settings.Surface == 2, "Glass color" => Settings.Surface is 2 or 3, "Your glass color" => Settings.Surface is 2 or 3 && Settings.GlassColor == Look.Own,
        "Background" => Settings.Surface is 0 or 2, "Any background color" => Settings.Surface is 0 or 2 && Settings.Back >= Look.Backs.Length, "Its screen" => ManyScreens,
        "Side" => !DockShape.Of(Settings.DockStyle).Left,
        "Show the day" => Settings.DeskStyle == 0, "Second city" => Settings.DeskStyle == 4,
        "Color of the date" or "Size of the date" => Settings.DeskDate,
        "Icons grow under the pointer" => DockShape.Of(Settings.DockStyle).Most > 0,
        _ => (!Movement(row) || _aliveTab) && (Settings.Desk || !OfTheClock(row))
    };

    // ---- a page, made of blocks ----

    /// <summary>One line of a card, or something larger that draws itself.</summary>
    sealed record Entry(string Key, string Name, string More, float Tall, Action<SKCanvas, SKRect, double> Draw) { public int Row = -1; public bool There = true; public string Words = ""; }
    sealed record Block(string Title, List<Entry> Entries, bool Card = true) { public string Goes = ""; }

    bool Has(Block b) => b.Entries.Any(e => e.There);

    Entry Of(int i)
    {
        var row = Settings.Rows[i];
        string name = Named(row), more = MoreOf(row);
        float tall = more != "" ? 54 : 48;
        if (row.Paste == Do.Key && !CanAsk && Awaited == Do.Key) (more, tall) = ("Copy your new key, and it's saved by itself", 54);
        if (row.Paste == Do.Agenda && AgendaMore is { Length: > 0 } state) (more, tall) = (state, 54);
        if (row.Label == "Sunrise and sunset") (more, tall) = (Settings.Spot == null ? "Needs your town first, under Notch, Weather" : "A card 30 minutes before", 54);
        if (row.Label == "Calendar, 30 minutes before") (more, tall) = (Settings.Agenda == "" ? "Needs Google Calendar, under Notch, Calendar" : "A card with a sound", 54);
        if (row.Paste == Do.Mail) (more, tall) = (MailMore ?? more, 54);
        if (row.Typed) (more, tall) = (TownTrouble != "" ? TownTrouble : "Find me can use your internet address", 54);
        bool held = row.Label == "Clock on the desktop" && Settings.WidgetsLocked && Settings.Desk;
        if (held) (more, tall) = ("Unlock to remove", 54);
        if (row.Choices is { } all && !Abreast(row, name)) tall = (more != "" ? 50 : 42) + Rowed(row, all).Count * 34 + 8;
        return new($"row {i}", name, more, tall, (g, at, a) => DrawRow(g, i, name, more, at, held ? a * 0.45 : a)) { Row = i, There = Useful(row) || _winFound == i || Seeking, Words = row.Label + " " + row.Group + " " + (row.Choices != null ? string.Join(' ', row.Choices) : "") };
    }

    /// <summary>What the inbox row says once there is something to say.</summary>
    string? MailMore => MailState != "" ? MailState : Awaited == Do.Mail ? "Make an app password and copy it. It's saved by itself"
        : Settings.MailAddress != "" ? "Only sender and subject are read" : null;

    string AgendaMore
    {
        get
        {
            bool has = Settings.Agenda != "";
            return !has && Awaited == Do.Agenda ? SigningIn ? "Finish in your browser" : "Copy its secret address, and it's saved by itself" : has ? AgendaState : "Shows your next meeting";
        }
    }

    List<Block> BlocksOf(string page)
    {
        var all = new List<Block>();
        if (page == "Look") all.Add(new("Surface", [new("surfaces", "Surface", "", 182, SurfacePictures) { Row = Settings.Find("Surface"), Words = "Surface glass material " + string.Join(' ', Surfaces.Names) + " Black" }], false));
        if (page == "Cursor") CursorBlocks(all);
        if (page == "Dock") all.Add(new("Design", [new("bars", "Design", "", 196, BarPictures) { Row = Settings.Find("Design"), Words = "Design taskbar dock bar " + string.Join(' ', DockShape.Names) }], false));
        if (page == "Wallpaper") WallBlocks(all);
        if (page == "Look") all.Add(new("Shape", [new("shapes", "Shape", "", 90, ShapePictures) { Row = Settings.Find("Shape"), Words = "Shape notch island" }], false));
        if (page == "Face unlock" && Edition.Face) FaceBlocks(all);
        if (page == "Widgets") WidgetBlocks(all);
        if (page == SayPage) TalkBlocks(all);
        if (page == "About") AboutBlocks(all);
        if (page == Feedback) all.Add(new("", [
            Link("idea form", "Google Form", "No sign-in needed", "Open", new(Do.Window, WinIdea)),
            Link("idea issue", "GitHub", "Public, and needs a GitHub account", "Open", new(Do.Window, WinIssue))]));
        for (int p = 0; p < Plan.Length; p++)
        {
            if (Plan[p].Page != page) continue;
            var rows = Plan[p].Rows.SelectMany(rule => Placed_.Where(x => Fits(rule, Settings.Rows[x.Row]))).Select(x => Of(x.Row)).ToList();
            if (Plan[p].Title == "Desktop clock") rows.Add(Link("desk move", "Put it anywhere", "Drag the clock where you want it", "Move it", new(Do.DeskMove), Settings.Desk));
            if (page == "Notch" && Plan[p].Title == "Controls") rows.Add(Link("arrange", "Arrange the controls", "Take buttons out, or move them", "Arrange", new(Do.Window, WinArrange), Settings.Quick));
            if (Plan[p].Title == "Start and updates" && Updates.Page != "") rows.Add(Link("look now", Newer != "" ? "Version " + Newer + " is here" : "Look now", "", Newer != "" ? "Update" : "Look", Newer != "" ? new(Do.Update) : new(Do.Window, WinLook)));
            if (page == "Notch" && Plan[p].Title == "Voice commands") rows.Add(Link("voice more", "People and things to say", "Names for Discord calls, and every command", "Open", new(Do.Window, WinVoice)));
            if (rows.Count > 0) all.Add(new(Plan[p].Title, rows));
        }
        if (page == "Dock") DockLibraryBlocks(all);
        if (page == "Cursor") CursorOwnBlock(all);
        if (page == "About") AboutEnd(all);
        if (page == "Look")
        {
            // Saving a look and putting one on, between the notch and the letters.
            var looks = new List<Block>();
            LookBlocks(looks);
            int fonts = all.FindIndex(b => b.Title == "Fonts");
            all.InsertRange(fonts < 0 ? all.Count : fonts, looks);
        }
        if (page == "Widgets")
        {
            // The clock's styles come with its switch, and the long row of widgets to add goes last.
            int clock = all.FindIndex(b => b.Title == "Desktop clock");
            if (clock >= 0 && (Settings.Desk || Seeking)) ClockBlocks(all, clock + 1);
            if (all.Find(b => b.Title == "Add widgets") is { } add) { all.Remove(add); all.Add(add); }
        }
        var rest = Placed_.Where(x => x.Page == page && PlannedAt(Settings.Rows[x.Row]) < 0 && !(page == "Look" && Settings.Rows[x.Row].Label is "Surface" or "Shape" || Settings.Rows[x.Row].Label is "Design" or TonesRow or "Lock widgets" or "Desktop clock and wallpapers" or "Pointer")).Select(x => Of(x.Row)).ToList();
        if (rest.Count > 0) all.Add(new(all.Count > 0 ? "More" : "", rest));
        // Matching everything belongs on top, above the pictures.
        if (page == "Wallpaper" && all.FindIndex(b => b.Entries.Any(e => e.Row >= 0 && Settings.Rows[e.Row].Label == "Match everything to the wallpaper")) is > 0 and var match)
        {
            var block = all[match];
            all.RemoveAt(match);
            all.Insert(0, block);
        }
        // What moves them comes right below the sections, not after all the pictures.
        if (page == "Wallpaper" && _aliveTab && all.FindIndex(b => b.Title == "Movement") is >= 0 and var moving)
        {
            var block = all[moving];
            all.RemoveAt(moving);
            all.Insert(all.FindIndex(b => b.Entries.Any(e => e.Key == "walls")) + 1, block);
        }
        // A moving wallpaper that stands still says why, on top of its page.
        if (page == "Wallpaper" && Settings.WallMoves && WallResting != "") all.Insert(0, new("", [Plain("Your wallpaper is still for now", WallResting)]));
        if (page is "Widgets" or "Wallpaper") all.Add(new("Start over", [Link("reset desktop", "Reset desktop", "Removes widgets, the clock and moving wallpaper", "Reset", new(Do.Window, WinResetDesk))]));
        return all;
    }

    /// <summary>A line with a button.</summary>
    Entry Link(string key, string name, string more, string button, Hot hot, bool there = true, bool dim = false) => new(key, name, more, more != "" ? 54 : 48, (g, at, a) =>
    {
        if (dim) a *= 0.45;
        float w = Math.Max(82, Text.Width(button, 13, Semi) + 32);
        Titled_(g, name, more, at, a, at.Width - 2 * WinIn - w - 16);
        Knob(g, SKRect.Create(at.Right - WinIn - w, at.MidY - 14, w, 28), button, a, hot);
    }) { There = there, Words = button };

    /// <summary>What the search finds, page by page.</summary>
    List<Block> FoundBlocks()
    {
        string[] words = Seek.Text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var all = new List<Block>();
        foreach (int p in ShownPages)
        {
            var page = AllPages[p].Name;
            var hits = new List<Entry>();
            var pictures = new List<Entry>();
            foreach (var b in BlocksOf(page))
                foreach (var e in b.Entries)
                {
                    var text = $"{e.Name} {e.More} {b.Title} {e.Words}".ToLowerInvariant();
                    if (words.All(text.Contains)) (b.Card ? hits : pictures).Add(e);
                }
            bool named = words.All(page.ToLowerInvariant().Contains);
            if (hits.Count + pictures.Count == 0 && !named) continue;
            foreach (var e in pictures) all.Add(new(e == pictures[0] ? page : e.Name, [e], false) { Goes = page });
            if (hits.Count > 0 || pictures.Count == 0) all.Add(new(pictures.Count > 0 ? "" : page, hits) { Goes = page });
        }
        return all;
    }

    /// <param name="off">How far below its place it is, while it comes.</param>
    /// <param name="still">The small desktop above was there already.</param>
    void Content(SKCanvas g, float h, double came, double off, bool still = false, bool below = false)
    {
        _winFrom = WinTop;
        bool shows = Shows(_winPage) && !Seeking;
        if (shows)
        {
            float tall = Lerp(160, 262, Ease("show tall", _winMode == 1 ? 1 : 0, 12));
            if (!below) Showcase(g, SKRect.Create(WinL, WinTop + (still ? 0 : (float)off), WinR - WinL, tall), still ? 1 : came);
            _winFrom = WinTop + tall;
        }
        g.Save();
        g.ClipRect(new SKRect(SideW, _winFrom, WindowWide, h));
        int from = _hot.Count, halts = _halts.Count;
        float y = _winFrom + (shows ? 0 : 2) - (float)_winScroll + (float)off;
        if (_winPage == "Permissions" && !Seeking)
        {
            g.Translate(0, (float)off);
            PermissionsPage(g, new SKRect(WinL, WinTop, WinR, h - 20), came);
            _winRoom = 0;
            g.Restore();
            return;
        }
        var blocks = Seeking ? FoundBlocks() : BlocksOf(_winPage);
        bool first = !shows;
        foreach (var b in blocks)
        {
            if (!Has(b) && !(Seeking && b.Entries.Count == 0) && b.Entries.All(e => !_eased.TryGetValue("there " + e.Key, out var was) || was.X == 0)) continue;
            double a = came;
            g.Save();
            if (b.Title != "")
            {
                float line = y + (first ? 18 : 33);
                if (b.Goes != "")
                {
                    int to = Array.FindIndex(AllPages, p => p.Name == b.Goes);
                    float w = Text.Width(b.Title, 14, Semi);
                    var head = SKRect.Create(WinL - 6, line - 17, w + 34, 26);
                    Push(g, head, Do.Window, WinPages + to);
                    Write(g, b.Title, WinL, line, 14, a, Semi, WinR - WinL - 40);
                    Glyph(g, "on", WinL + w + 13, line - 4.6f, 14, White, a * Lerp(0.5, 1, Hover(Do.Window, WinPages + to)));
                    g.Restore();
                    Spot(head, Do.Window, WinPages + to);
                    Stopping("head " + b.Title, head, new(Do.Window, WinPages + to));
                }
                else Write(g, b.Title, WinL, line, 14, a, Semi, WinR - WinL);
                y += first ? 35 : 50;
            }
            else y += first ? 6 : 19;
            first = false;
            float top = y;
            var heights = b.Entries.Select(e => (Seen_: Calm ? e.There ? 1 : 0 : Seen("there " + e.Key, e.There, 13), Tall: (float)Ease("tall " + e.Key, e.Tall, 14))).ToArray();
            float all = heights.Sum(x => x.Tall * (float)x.Seen_);
            var card = new SKRect(WinL, y, WinR, y + all);
            if (b.Card && all > 1)
            {
                using (var back = Ink(CardInk, a)) g.DrawRoundRect(card, 18, 18, back);
                g.Save();
                using var round = new SKRoundRect(card, 18);
                g.ClipRoundRect(round, SKClipOperation.Intersect, true);
            }
            bool one = true;
            for (int i = 0; i < b.Entries.Count; i++)
            {
                var e = b.Entries[i];
                double seen = heights[i].Seen_;
                if (seen < 0.01) continue;
                var at = SKRect.Create(WinL, y, WinR - WinL, heights[i].Tall);
                if (_winBring && e.Row == _winFound && e.Row >= 0 || e.Key == _bringKey)
                {
                    (_winBring, _bringKey) = (false, "");
                    _winTo = Math.Max(0, at.MidY - off + _winScroll - _winFrom - (h - _winFrom) / 2);
                    _winScroll = _winTo;
                    _fading = true;
                }
                if (b.Card && !one) using (var line = Ink(White, 0.09 * a * seen)) g.DrawRect(SKRect.Create(WinL + WinIn, y - 0.25f, WinR - WinL - 2 * WinIn, 0.5f), line);
                one = false;
                if (e.Row >= 0) Drawn?.Add(e.Row);
                double found = e.Row == _winFound && e.Row >= 0 ? 1 - Ramp(_time - _winFoundAt, 1.2, 1.9) : 0;
                if (found > 0.01) using (var light = Ink(White, 0.1 * a * found)) g.DrawRoundRect(b.Card ? at : SKRect.Inflate(at, 8, 8), b.Card ? 0 : 16, b.Card ? 0 : 16, light);
                int hots = _hot.Count, stops = _halts.Count;
                if (seen < 1)
                {
                    g.Save();
                    g.ClipRect(SKRect.Create(at.Left - 8, at.Top, at.Width + 16, at.Height * (float)seen));
                    e.Draw(g, at, a * Ramp(seen, 0.3, 1));
                    g.Restore();
                }
                // What is out of sight still counts for the keyboard, but isn't drawn.
                else if (at.Bottom < _winFrom - 20 || at.Top > h + 20) e.Draw(Nowhere, at, a);
                else e.Draw(g, at, a);
                if (e.Row >= 0 && _winStop is { Row.Length: > 0 } told && !Seeking && Settings.Find(told.Row) == e.Row)
                    StopRing(g, SKRect.Inflate(at, b.Card ? -4 : 6, b.Card ? -4 : 6), 13, a * seen);
                if (!e.There) { _hot.RemoveRange(hots, _hot.Count - hots); _halts.RemoveRange(stops, _halts.Count - stops); }
                y += heights[i].Tall * (float)seen;
            }
            if (b.Card && all > 1) g.Restore();
            y = top + all;
            g.Restore();
        }
        if (Seeking && blocks.Count == 0)
        {
            var none = $"Nothing found for \"{Seek.Text.Trim()}\"";
            float mid = (WinL + WinR) / 2;
            Icon(g, "find", mid, 250, 30, White, 0.35);
            Write(g, none, mid - Math.Min(320, Text.Width(none, 15, Semi) / 2), 292, 15, 0.9, Semi, 640);
            const string tip = "Try another word, like color, sound or weather.";
            Write(g, tip, mid - Text.Width(tip, 12.5f, SKFontStyleWeight.Normal) / 2, 314, 12.5f, 0.6);
        }
        _winRoom = Math.Max(0, y - off + _winScroll - h + 24 + (_winStop != null ? 84 : 0));
        _winTo = Math.Min(_winTo, _winRoom);
        // Below the bottom edge there is more.
        if (_winRoom - _winScroll > 1)
            using (var shade = new SKPaint { Shader = Strand.Along(new(0, h - 26), new(0, h), [WinPaper.WithAlpha(0), WinPaper.WithAlpha(230)]) }) g.DrawRect(SideW, h - 26, WindowWide - SideW, 26, shade);
        if (_winRoom > 1)
        {
            float room = h - _winFrom - 24, part = room * (float)(room / (room + _winRoom));
            using var bar = Ink(White, 0.16);
            g.DrawRoundRect(SKRect.Create(WindowWide - 9, _winFrom + 12 + (room - part) * (float)(_winScroll / _winRoom), 3.5f, part), 1.75f, 1.75f, bar);
        }
        g.Restore();
        // What has slid out of view can't be pressed.
        for (int i = _hot.Count - 1; i >= from; i--)
        {
            var area = _hot[i].Area;
            if (area.Bottom <= _winFrom || area.Top >= h) _hot.RemoveAt(i);
            else if (area.Top < _winFrom) _hot[i] = (new SKRect(area.Left, _winFrom, area.Right, area.Bottom), _hot[i].Hot);
        }
    }

    static SKCanvas Nowhere => _nowhere ??= new SKNoDrawCanvas((int)WindowWide, (int)WindowHigh);
    static SKCanvas? _nowhere;

    // ---- rows ----

    void Titled_(SKCanvas g, string name, string more, SKRect at, double a, float room, double red = 0)
    {
        if (more == "") { Write(g, name, at.Left + WinIn, at.MidY + 5, 14, a, Mid, room); return; }
        Write(g, name, at.Left + WinIn, at.MidY - 2.5f, 14, a, Mid, room);
        Write(g, more, at.Left + WinIn, at.MidY + 14, 11.5f, a * Lerp(0.62, 1, red), room: room, ink: red > 0 ? Red : null);
    }

    /// <summary>Whether all choices fit beside the name.</summary>
    static bool Abreast(Settings.Row row, string name) => row.Fonts == null && row.Choices is { } all && 6 + all.Sum(ChoiceWide) <= WinR - WinL - 2 * WinIn - 24 - Text.Width(name, 14, Mid);
    static float ChoiceWide(string text) => Text.Width(text, 12.5f, Semi) + 30;

    static int FontOf(Settings.Row row, int choice) => row.Fonts is { } first && choice >= first ? choice - first : -1;
    /// <summary>Choices that don't fit beside the name, in as many lines as they take.</summary>
    static List<List<(int Choice, float X, float Wide)>> Rowed(Settings.Row row, string[] all)
    {
        var lines = new List<List<(int, float, float)>> { new() };
        float x = 0, room = WinR - WinL - 2 * WinIn;
        for (int place = 0; place < all.Length; place++)
        {
            int c = row.At(place);
            float w = Text.Width(all[c], 12.5f, Semi, Math.Max(0, FontOf(row, c))) + 22;
            if (x + w > room) { lines.Add([]); x = 0; }
            lines[^1].Add((c, x, w));
            x += w + 6;
        }
        return lines;
    }

    void DrawRow(SKCanvas g, int i, string name, string more, SKRect at, double a)
    {
        var row = Settings.Rows[i];
        float right = at.Right - WinIn, cy = at.MidY, inner = at.Width - 2 * WinIn;
        int now = row.Get(Settings);
        bool idle = row.Label == "Volume of notifications" && !Settings.OwnTone(Settings.Tone);
        a *= Lerp(0.35, 1, Seen("idle " + i, !idle));
        void Tick(float room)
        {
            double seen = a * MarkShown(i);
            if (seen > 0.01) Disc(g, at.Left + WinIn + Math.Min(room, Text.Width(name, 14, Mid)) + 15, more == "" ? at.MidY : at.MidY - 7, 7.5f, _time - _markAt, seen);
        }
        void Say(float taken, double red = 0) { Titled_(g, name, more, at, a, inner - taken - 34, red); Tick(inner - taken - 34); }

        if (row.Choices is { } all)
        {
            if (Abreast(row, name)) { Say(6 + all.Sum(ChoiceWide) - 20); Segments(g, i, all, now, right, cy, a); return; }
            var head = new SKRect(at.Left, at.Top, at.Right, at.Top + (more != "" ? 50 : 42));
            Titled_(g, name, more, head, a, inner);
            double tick = a * MarkShown(i);
            if (tick > 0.01) Disc(g, at.Left + WinIn + Text.Width(name, 14, Mid) + 15, head.MidY, 7.5f, _time - _markAt, tick);
            float y = head.Bottom;
            foreach (var line in Rowed(row, all))
            {
                foreach (var (c, x, w) in line)
                {
                    var chip = SKRect.Create(at.Left + WinIn + x, y, w, 27);
                    double on = Seen($"chip {i} {c}", now == c, 16), hover = Hover(Do.Setting, i * 10 + c);
                    Push(g, chip, Do.Setting, i * 10 + c);
                    using (var back = Ink(White, a * Lerp(0.06 + 0.05 * hover, 0.25, on))) g.DrawRoundRect(chip, 13.5f, 13.5f, back);
                    Write(g, all[c], chip.Left + 11, chip.MidY + 4.4f, 12.5f, a * Lerp(0.75 + 0.25 * hover, 1, on), Semi, w - 20, White, Math.Max(0, FontOf(row, c)));
                    g.Restore();
                    Spot(chip, Do.Setting, i * 10 + c);
                }
                y += 34;
            }
            Stopping("row " + i, new SKRect(at.Left + 9, at.Top + 5, at.Right - 9, at.Bottom - 4), default, 12, i);
            return;
        }
        if (row.Slide is { } slide) { Say(300); Slidden(g, i, row, slide, right, cy, a, idle); return; }
        if (row.Swatches is { } colours) { Say(colours.Length * 35); Spots_(g, i, row, colours, now, right, cy, a); return; }
        if (row.Typed) { Say(320, TownTrouble != "" ? 1 : 0); TownField(g, right, cy, a); return; }
        if (row.Paste == Do.Mail) { Say(320, MailState != "" ? 1 : 0); MailField(g, right, cy, a); return; }
        if (row.Paste != Do.None) { Say(230, more == SignedOut || more == "Can't read it" ? 1 : 0); PasteButton(g, row, now, right, cy, a); return; }

        if (row.Words) { Write(g, name, at.Left + WinIn, cy + 4.6f, 12.5f, a * 0.62, room: inner); return; }
        Say(60);
        // A press anywhere on the row switches it.
        var hot = new Hot(Do.Setting, i * 10 + 1 - now);
        double sits = Spring("switch " + i, now, Pilled).X, over = Hover(Do.Setting, i * 10), held = Press(Do.Setting, i * 10);
        var track = SKRect.Create(right - 42, cy - 12.5f, 42, 25);
        using (var back = Ink(Mix(new SKColor(255, 255, 255, 46), On, sits), 1)) { var c = Mix(new SKColor(255, 255, 255), On, sits); back.Color = c.WithAlpha((byte)(255 * a * Lerp(0.18 + 0.06 * over, 1, sits))); g.DrawRoundRect(track, 12.5f, 12.5f, back); }
        // The knob stretches while it's held and while it travels.
        float reach = 10.5f + 2.5f * (float)Math.Max(Calm ? 0 : Math.Sin(Math.PI * sits), held), mid = Lerp(track.Left + 2 + reach, track.Right - 2 - reach, sits);
        using (var shade = Ink(SKColors.Black, a * 0.25)) g.DrawRoundRect(new SKRect(mid - reach, cy - 9.7f, mid + reach, cy + 11.3f), 10.5f, 10.5f, shade);
        using (var knob = Ink(White, a)) g.DrawRoundRect(new SKRect(mid - reach, cy - 10.5f, mid + reach, cy + 10.5f), 10.5f, 10.5f, knob);
        Spot(at, hot.What, hot.Which);
        Stopping("row " + i, track, hot, 12.5f, i);
    }

    /// <summary>Choices side by side, with a capsule that glides to the chosen one.</summary>
    void Segments(SKCanvas g, int i, string[] all, int now, float right, float cy, double a)
    {
        var at = new SKRect[all.Length];
        float x = right - 3;
        for (int c = all.Length - 1; c >= 0; c--) { float w = ChoiceWide(all[c]); x -= w; at[c] = SKRect.Create(x, cy - 13, w, 26); }
        var rail = new SKRect(x - 3, cy - 16, right, cy + 16);
        using (var back = Ink(White, a * 0.08)) g.DrawRoundRect(rail, 16, 16, back);
        var pill = Spring("choice " + i, now, Pilled);
        double place = pill.X;
        // Nothing is chosen in a mix of their own, as for what shows while nothing goes on.
        if (now >= 0) Capsule(g, at, pill, a, 0.19);
        for (int c = 0; c < all.Length; c++)
        {
            int which = i * 10 + c;
            PushSmall(g, at[c].MidX, cy, Do.Setting, which);
            Write(g, all[c], at[c].Left + 15, cy + 4.4f, 12.5f, a * Lerp(0.69 + 0.2 * Hover(Do.Setting, which), 1, Upon(place, c)), Semi);
            g.Restore();
            Spot(at[c], Do.Setting, which);
        }
        Stopping("row " + i, rail, default, 16, i);
    }

    void Capsule(SKCanvas g, SKRect[] at, Spring pill, double a, double light)
    {
        double place = Math.Clamp(pill.X, 0, at.Length - 1);
        int low = (int)Math.Floor(place), high = Math.Min(low + 1, at.Length - 1);
        var sits = new SKRect(Lerp(at[low].Left, at[high].Left, place - low), at[low].Top, Lerp(at[low].Right, at[high].Right, place - low), at[low].Bottom);
        sits = Longer(sits, pill.V, at[0].Left, at[^1].Right);
        using (var shade = Ink(SKColors.Black, a * 0.22)) g.DrawRoundRect(SKRect.Create(sits.Left - 0.5f, sits.Top + 1, sits.Width + 1, sits.Height + 0.6f), 13.5f, 13.5f, shade);
        using var back = Ink(Mix(CardInk, White, light + 0.06), a);
        g.DrawRoundRect(sits, 13, 13, back);
    }

    void Slidden(SKCanvas g, int i, Settings.Row row, (int From, int To) slide, float right, float cy, double a, bool idle)
    {
        int now = row.Rainbow ? HueOf(row.Get(Settings)) : row.Get(Settings);
        double part = Ramp(now, slide.From, slide.To), grow = Hover(Do.Slide, i) + 0.7 * Press(Do.Slide, i);
        double at = _switch[i] = Fade(_switch.GetValueOrDefault(i, part), part, _dt, 26);
        var bar = SKRect.Create(right - 56 - 230, cy - 2.5f, 230, 5);
        _winSlides[i] = bar;
        float x = Lerp(bar.Left, bar.Right, at);
        if (row.Rainbow)
        {
            using (var all = Ink(White, a)) { all.Shader = SKShader.CreateLinearGradient(new(bar.Left, 0), new(bar.Right, 0), Hues, SKShaderTileMode.Clamp); g.DrawRoundRect(SKRect.Inflate(bar, 0, 1), 3.5f, 3.5f, all); }
            // 0 is the notch, 1 the clock on the desktop. The others are told by their row.
            int whose = row.Label == "Your own color" ? 0 : row.Group == "Desktop" ? 1 : 10 + i;
            PushSmall(g, right - 15, cy, Do.Pipette, whose);
            using (var back = Ink(White, a * (0.12 + 0.1 * Hover(Do.Pipette, whose)))) g.DrawCircle(right - 15, cy, 15, back);
            Icon(g, "drop", right - 15, cy, 16, White, a);
            g.Restore();
            Spot(SKRect.Create(right - 32, cy - 17, 34, 34), Do.Pipette, whose);
        }
        else
        {
            using (var rail = Ink(White, a * 0.15)) g.DrawRoundRect(bar, 2.5f, 2.5f, rail);
            using (var full = Ink(White, a)) if (at > 0.002) g.DrawRoundRect(new SKRect(bar.Left, bar.Top, Math.Max(x, bar.Left + 5), bar.Bottom), 2.5f, 2.5f, full);
            var text = now + "%";
            Roll(g, "slide " + i, text, right - Text.Width(text, 12.5f, Semi), cy + 4.4f, 12.5f, White, a * 0.62, Semi, direct: Pressed.What == Do.Slide);
        }
        float r = Lerp(10.5, 11.3, grow);
        using (var shade = Ink(SKColors.Black, a * 0.35)) g.DrawCircle(x, cy + 1, r + 0.4f, shade);
        using (var knob = Ink(White, a)) g.DrawCircle(x, cy, r, knob);
        if (row.Rainbow) using (var dot = Ink(OwnOf(row), a)) g.DrawCircle(x, cy, r - 3, dot);
        if (!idle) Spot(new SKRect(bar.Left - 13, cy - 17, bar.Right + 13, cy + 17), Do.Slide, i);
        Stopping("row " + i, new SKRect(bar.Left - 12, cy - 14, bar.Right + 12, cy + 14), default, 14, i);
        if (row.Rainbow) Stopping("pipette " + i, SKRect.Create(right - 30, cy - 15, 30, 30), new(Do.Pipette, row.Label == "Your own color" ? 0 : row.Group == "Desktop" ? 1 : 10 + i), 15);
    }

    void Spots_(SKCanvas g, int i, Settings.Row row, SKColor[] colours, int now, float right, float cy, double a)
    {
        const float pitch = 35;
        // Clear is only for liquid glass.
        int skip = row.Label == "Glass color" && Settings.Surface != 3 ? 1 : 0;
        // With Clear beside it, a dot for "no color" made no sense on liquid glass. Frosted keeps it, as its way back.
        int gone = row.Label == "Glass color" && Settings.Surface == 3 ? 1 : -1;
        int Place(int c) => c - skip - (gone >= 0 && c > gone ? 1 : 0);
        float first = right - 12 - Place(colours.Length - 1) * pitch;
        double sits = Spring("switch " + i, now, Pilled).X;
        double sat = sits - skip - (gone >= 0 ? Math.Clamp(sits - gone, 0, 1) : 0);
        if (now != gone) using (var ring = Line(White, a, 2)) g.DrawCircle(first + (float)sat * pitch, cy, 15.5f, ring);
        for (int c = skip; c < colours.Length; c++)
        {
            if (c == gone) continue;
            float cx = first + Place(c) * pitch, r = Lerp(12, 12.8, Hover(Do.Setting, i * 10 + c)) * Given(0, Calm ? 0 : Press(Do.Setting, i * 10 + c));
            using var dot = Ink(White, a);
            if (c == colours.Length - 1)
            {
                dot.Shader = SKShader.CreateSweepGradient(new(cx, cy), Hues);
                g.DrawCircle(cx, cy, r, dot);
                double own = Seen("own spot " + i, now == c);
                if (own > 0.01) using (var mine = Ink(colours == Look.BackSwatches ? Settings.Backing : OwnOf(row), a * own)) g.DrawCircle(cx, cy, r - 4, mine);
            }
            else if (c == 0 && row.Label == "Glass color") ClearDot(g, cx, cy, r, a);
            else
            {
                // Lit from above, like everything here.
                dot.Shader = Strand.Along(new(cx - 4, cy - r), new(cx + 4, cy + r), [Mix(colours[c], White, 0.16), Mix(colours[c], SKColors.Black, 0.14)]);
                g.DrawCircle(cx, cy, r, dot);
                if (colours[c].Red + colours[c].Green + colours[c].Blue < 200) using (var edge = Line(White, a * 0.3, 1)) g.DrawCircle(cx, cy, r, edge);
                // No color of its own: struck through, as for the widgets.
                if (c == 1 && row.Label == "Glass color") using (var line = Line(White, a * 0.85, 2)) g.DrawLine(cx - r * 0.55f, cy + r * 0.55f, cx + r * 0.55f, cy - r * 0.55f, line);
            }
            Spot(SKRect.Create(cx - pitch / 2, cy - 17, pitch, 34), Do.Setting, i * 10 + c);
        }
        Stopping("row " + i, new SKRect(first - 19, cy - 19, right + 7, cy + 19), default, 19, i);
    }

    /// <summary>The dot for Clear: hardly there, with a bright rim and a glint, like a drop of glass.</summary>
    void ClearDot(SKCanvas g, float cx, float cy, float r, double a)
    {
        using (var body = Ink(White, a * 0.12)) g.DrawCircle(cx, cy, r, body);
        using (var rim = Line(White, a * 0.8, 1.2f)) g.DrawCircle(cx, cy, r - 0.6f, rim);
        using var glint = Line(White, a * 0.95, 1.8f);
        g.DrawArc(SKRect.Create(cx - r * 0.6f, cy - r * 0.6f, r * 1.2f, r * 1.2f), 190, 70, false, glint);
    }

    /// <summary>A place to type in, with a button at its end.</summary>
    void Field(SKCanvas g, SKRect box, Editor t, string shown, string hint, double a, Hot hot, float end)
    {
        double lit = Seen($"field {hot}", t.Focused);
        using (var back = Ink(White, a * (0.09 + 0.05 * lit + 0.03 * Hover(hot.What, hot.Which)))) g.DrawRoundRect(box, box.Height / 2, box.Height / 2, back);
        float room = box.Width - end - 28;
        if (shown == "" && !t.Focused) Write(g, hint, box.Left + 14, box.MidY + 4.6f, 13, a * 0.5, room: room);
        else Write(g, shown, box.Left + 14, box.MidY + 4.6f, 13, a, room: room);
        if (t.Focused) Caret(g, box.Left + 14 + Math.Min(t.Where(13, 1000).X, room), box.MidY + 4.8f, a);
        Spot(box, hot.What, hot.Which);
        Stopping($"field {hot}", box, hot, box.Height / 2);
    }

    void TownField(SKCanvas g, float right, float cy, double a)
    {
        var box = new SKRect(right - 316, cy - 15, right, cy + 15);
        var town = Settings.Here && !Town.Focused ? Settings.HereName != "" ? Settings.HereName : "Where this PC is" : !Town.Focused && Settings.TownName != "" && Town.Text.Trim() == Settings.Town ? Settings.TownName : Town.Text;
        var (word, which) = TownButton;
        float w = Math.Max(66, Text.Width(word, 13, Semi) + 24);
        Field(g, box, Town, town, "Your town", a, new(Do.Town), w);
        Knob(g, new SKRect(box.Right - w - 2, cy - 13, box.Right - 2, cy + 13), word, a, new(Do.Locate, which), word is "Set" or "Find me");
    }

    void MailField(SKCanvas g, float right, float cy, double a)
    {
        var box = new SKRect(right - 316, cy - 15, right, cy + 15);
        bool has = Settings.MailAddress != "";
        var word = has ? "Remove" : Awaited == Do.Mail ? "Open again" : "Get password";
        float w = Math.Max(82, Text.Width(word, 13, Semi) + 24);
        Field(g, box, MailName, has && !MailName.Focused ? Settings.MailAddress : MailName.Text, "Your address", a, new(Do.MailField), w);
        Knob(g, new SKRect(box.Right - w - 2, cy - 13, box.Right - 2, cy + 13), word, a, new(Do.Mail, has ? 0 : 1), !has);
    }

    void PasteButton(SKCanvas g, Settings.Row row, int now, float right, float cy, double a)
    {
        var hot = new Hot(row.Paste, 0);
        var word = "Open";
        bool strong = false;
        if (row.Paste == Do.Tour) (hot, word) = (new(Do.Tour, 100 + now), now == 0 ? "Start" : "Show");
        // The page of the window, not the first permission on it.
        else if (row.Paste == Do.Permit) hot = new(Do.Permit, PermitPage);
        else if (row.Paste == Do.Key) (hot, word, strong) = (new(Do.Key, CanAsk ? 0 : 1), CanAsk ? "Remove" : Awaited == Do.Key ? "Open again" : "Get key", !CanAsk);
        else if (row.Paste == Do.Agenda)
        {
            bool has = Settings.Agenda != "", gone = AgendaState == SignedOut, waits = !has && Awaited == Do.Agenda;
            (hot, word, strong) = (new(Do.Agenda, has && !gone ? 0 : waits && !SigningIn && SignsIn ? 2 : 1), gone ? "Sign in again" : has ? "Disconnect" : waits ? "Open again" : SignsIn ? "Sign in" : "Connect", !has || gone);
            if (!has && SignsIn && !waits)
            {
                Quietly(g, "Use an address", right - 122, cy + 4.4f, a, Do.Agenda, 2);
                Stopping("address", SKRect.Create(right - 216, cy - 12, 102, 24), new(Do.Agenda, 2));
            }
        }
        float w = Math.Max(82, Text.Width(word, 13, Semi) + 32);
        Knob(g, SKRect.Create(right - w, cy - 14, w, 28), word, a, hot, strong);
    }

    // ---- pictures ----

    static readonly Lazy<SKImage?> SpareWall = new(() => { try { return Wallpapers.Find("calm-lantern-pagoda") is >= 0 and var i ? Wallpapers.Preview(i, 480, 300) : null; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; } });
    SKImage? Hanging_ => Backdrop ?? (Settings.Wall == "own" ? OwnWall : Settings.Wall != "" ? Small(Wallpapers.Find(Settings.Wall)) ?? OldLook : null) ?? SpareWall.Value;

    readonly Dictionary<(SKImage, int, int, float, bool), (SKImage Made, int Frame)> _pasted = [];

    /// <summary>A picture that fills its place, with round corners. It's cut and scaled once, as doing that for every picture on a page takes long.</summary>
    void Pasted(SKCanvas g, SKImage? small, SKRect at, float round, double a, double light, double read = 1, bool rim = true)
    {
        if (a < 0.01) return;
        using (var empty = Ink(White, a * 0.08 * (1 - read * (small != null ? 1 : 0)))) g.DrawRoundRect(at, round, round, empty);
        if (small == null || g.QuickReject(at)) return;
        // The size of the screen's dots, without what a press or a movement adds to it for a moment.
        float s = Math.Max(1, MathF.Round(g.TotalMatrix.ScaleX * Surfaces.Recorded * 8) / 8);
        var key = (small, (int)Math.Ceiling(at.Width * s), (int)Math.Ceiling(at.Height * s), round, rim);
        if (!_pasted.TryGetValue(key, out var kept))
        {
            foreach (var old in _pasted.Where(p => p.Value.Frame < _frame - 120).Select(p => p.Key).ToArray()) { _pasted[old].Made.Dispose(); _pasted.Remove(old); }
            using var on = SKSurface.Create(new SKImageInfo(key.Item2, key.Item3, SKColorType.Bgra8888, SKAlphaType.Premul));
            var c = on.Canvas;
            c.Scale(key.Item2 / at.Width, key.Item3 / at.Height);
            c.Translate(-at.Left, -at.Top);
            using (var shape = new SKRoundRect(at, round)) if (round > 0) c.ClipRoundRect(shape, SKClipOperation.Intersect, true);
            float fill = Math.Max(at.Width / small.Width, at.Height / small.Height), w = at.Width / fill, h = at.Height / fill;
            c.DrawImage(small, SKRect.Create((small.Width - w) / 2, (small.Height - h) * (round > 0 ? 0.5f : 0.3f), w, h), at, fill * s > 1.01f ? new SKSamplingOptions(SKCubicResampler.Mitchell) : new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            // A dark picture would run into what is around it.
            if (rim) using (var edge = Line(White, 0.13, 1)) c.DrawRoundRect(new SKRoundRect(SKRect.Inflate(at, -0.5f, -0.5f), round - 0.5f), edge);
            kept.Made = on.Snapshot();
        }
        _pasted[key] = (kept.Made, _frame);
        using var paint = Ink(White, a * read);
        g.DrawImage(kept.Made, at, new SKSamplingOptions(SKFilterMode.Linear), paint);
        if (light > 0.01) using (var shine = Ink(White, a * 0.1 * light)) g.DrawRoundRect(at, round, round, shine);
    }

    /// <summary>A small desktop with a real notch on it.</summary>
    void Showcase(SKCanvas g, SKRect at, double a)
    {
        g.Save();
        using (var round = new SKRoundRect(at, 20)) g.ClipRoundRect(round, SKClipOperation.Intersect, true);
        if (Hanging_ is { } wall)
        {
            // From a little below its top, where a notch would hang.
            var whole = SKRect.Create(at.Left, at.Top - (262 - at.Height) * 0.3f, at.Width, 262);
            Pasted(g, wall, whole, 0, a, 0, rim: false);
        }
        else using (var sky = Ink(White, a)) { sky.Shader = SKShader.CreateLinearGradient(new(at.Left, at.Top), new(at.Right, at.Bottom), [new(70, 78, 130), new(150, 110, 170)], SKShaderTileMode.Clamp); g.DrawRect(at, sky); }
        if (_sample is { } sample)
        {
            using var fade = Ink(White, a);
            if (a < 0.99) g.SaveLayer(fade); else g.Save();
            g.Translate(at.MidX, at.Top);
            // As large as it would be, as far as there is room.
            double fits = Math.Min((at.Height - (_winMode == 1 ? 50 : 56)) / Math.Max(38, sample.Goal.Height), (at.Width - 60) / Math.Max(100, sample.Goal.Width));
            g.Scale((float)Ease("show size", Math.Clamp(Math.Min(Settings.Scale * 1.1, fits), 0.3, 1.6), 12));
            sample.Draw(g);
            g.Restore();
            (Text.Family, Times.Way) = (0, Settings.Hours);
        }
        string[] names = ["Closed", "Open", "Notification"];
        var spots = new SKRect[3];
        float x = at.MidX - names.Sum(ChoiceWide) / 2, cy = at.Bottom - 28;
        for (int i = 0; i < 3; i++) { float w = ChoiceWide(names[i]); spots[i] = SKRect.Create(x, cy - 13, w, 26); x += w; }
        var rail = new SKRect(spots[0].Left - 3, cy - 16, spots[2].Right + 3, cy + 16);
        using (var back = Ink(new SKColor(40, 36, 58), a * 0.62)) g.DrawRoundRect(rail, 16, 16, back);
        using (var rim = Line(White, a * 0.35, 0.75)) g.DrawRoundRect(SKRect.Inflate(rail, -0.4f, -0.4f), 15.6f, 15.6f, rim);
        double place = Ease("show at", _winMode, 16);
        int low = (int)place, high = Math.Min(2, low + 1);
        using (var back = Ink(White, a * 0.26)) g.DrawRoundRect(new SKRect(Lerp(spots[low].Left, spots[high].Left, place - low), cy - 13, Lerp(spots[low].Right, spots[high].Right, place - low), cy + 13), 13, 13, back);
        for (int i = 0; i < 3; i++)
        {
            PushSmall(g, spots[i].MidX, cy, Do.Window, WinShow + i);
            Write(g, names[i], spots[i].Left + 15, cy + 4.4f, 12.5f, a * Lerp(0.75 + 0.2 * Hover(Do.Window, WinShow + i), 1, Math.Max(0, 1 - Math.Abs(place - i))), Semi);
            g.Restore();
            Spot(spots[i], Do.Window, WinShow + i);
            Stopping("fixed show " + i, spots[i], new(Do.Window, WinShow + i), 13);
        }
        g.Restore();
    }

    /// <summary>A white line around what is chosen, a little away from it.</summary>
    void Chosen_(SKCanvas g, SKRect at, float round, double a) { if (a > 0.01) using (var ring = Line(White, a, 2)) g.DrawRoundRect(SKRect.Inflate(at, 3.5f, 3.5f), round + 3.5f, round + 3.5f, ring); }

    static void NameUnder(NotchView v, SKCanvas g, string name, SKRect at, double a, double on, float down = 17)
    {
        var weight = on > 0.5 ? Semi : SKFontStyleWeight.Normal;
        float w = Math.Min(Text.Width(name, 11.5f, weight), at.Width);
        v.Write(g, name, at.MidX - w / 2, at.Bottom + down, 11.5f, a * Lerp(0.69, 1, on), weight, at.Width + 2);
    }

    static readonly Settings BlackLook = new() { Surface = 0, Back = 0 }, ColorLook = new() { Surface = 0, Back = 2 };

    void SurfacePictures(SKCanvas g, SKRect at, double a)
    {
        int row = Settings.Find("Surface"), n = Surfaces.Names.Length, now = Settings.Rows[row].Get(Settings);
        bool black = now == 0 && Settings.Back == 0;
        // Black isn't a surface of its own, but one of them set one way, with a tile so that it's found.
        int[] order = [n, 0, 1, 2, 3, 4, 5, 6];
        const int across = 4;
        float wide = (at.Width - (across - 1) * 8) / across;
        for (int k = 0; k < order.Length; k++)
        {
            int i = order[k];
            var box = SKRect.Create(at.Left + k % across * (wide + 8), at.Top + k / across * 96, wide, 64);
            int which = row * 10 + i;
            bool chosen = i == n ? black : now == i && !(i == 0 && black);
            double on = Seen("surface " + i, chosen, 16);
            Push(g, box, Do.Setting, which);
            Pasted(g, Hanging_, box, 14, a, Hover(Do.Setting, which));
            var look = i == n ? BlackLook : i == 0 && black ? ColorLook : Settings;
            LittleNotch(g, box, Math.Min(70, wide - 16), 34, 11, i == n ? 0 : i, look, a, Hanging_);
            Chosen_(g, box, 14, a * on);
            g.Restore();
            NameUnder(this, g, i == n ? "Black" : Surfaces.Names[i], box, a, on);
            Spot(SKRect.Create(box.Left - 4, box.Top - 5, wide + 8, 92), Do.Setting, which);
        }
        Stopping("row " + row, SKRect.Inflate(SKRect.Create(at.Left, at.Top, at.Width, 160), 6, 6), default, 18, row);
    }

    /// <summary>A small desktop with each taskbar.</summary>
    void BarPictures(SKCanvas g, SKRect at, double a)
    {
        int row = Settings.Find("Design"), n = DockShape.All.Length;
        const float gap = 14, high = 72;
        float wide = (at.Width - 3 * gap) / 4;
        for (int i = 0; i < n; i++)
        {
            var box = SKRect.Create(at.Left + i % 4 * (wide + gap), at.Top + i / 4 * (high + 28), wide, high);
            int which = row * 10 + i;
            double on = Seen("bar " + i, Settings.Dock && Settings.DockStyle == i, 16);
            Push(g, box, Do.Setting, which);
            Pasted(g, Hanging_, box, 14, a, Hover(Do.Setting, which));
            SmallBar(g, box, i, 0.38f, a, 14);
            Chosen_(g, box, 14, a * on);
            g.Restore();
            NameUnder(this, g, DockShape.Names[i], box, a, on);
            Spot(new SKRect(box.Left, box.Top, box.Right, box.Bottom + 22), Do.Setting, which);
        }
        Stopping("row " + row, SKRect.Inflate(SKRect.Create(at.Left, at.Top, at.Width, 2 * high + 28), 6, 6), default, 18, row);
    }

    static readonly SKColor[] BarColours = [new(0x5B, 0x66, 0xEE), new(0x3A, 0xA0, 0xF5), new(0x2E, 0xBF, 0xA0), new(0xF5, 0x7E, 0x72), new(0x55, 0xCE, 0x6E), new(0xA0, 0x62, 0xEC)];

    /// <summary>A taskbar as a drawing: its bars, icons without a sign, and lines for words.</summary>
    /// <param name="k">How large, against the real one.</param>
    static void SmallBar(SKCanvas g, SKRect box, int which, float k, double a, float corner)
    {
        var s = DockShape.Of(which);
        float icon = s.Large * k * 0.8f, gap = Math.Max(1.5f, s.Near * k * 0.8f), pad = s.Pad * k * 0.7f, tall = s.Tall(s.Large) * k * 0.8f, low = box.Bottom - s.Edge * k * 0.6f, mid = low - tall / 2, time = 30 * k;
        int icons = s.Named ? 4 : 5;
        g.Save();
        using (var clip = new SKRoundRect(box, corner)) g.ClipRoundRect(clip, SKClipOperation.Intersect, true);
        using var plate = Ink(new SKColor(14, 14, 17), a * 0.94);
        void Bar(float x0, float x1)
        {
            if (s.Bare) return; float r = Math.Min(s.Round * k * 0.8f, tall / 2);
            if (s.Fused)
            {
                // Round at the top, and with feet where it grows out of the edge.
                float f = 12 * k;
                using var p = new SKPath();
                p.MoveTo(x0 - f, low + 1);
                p.LineTo(x0 - f, low);
                p.QuadTo(x0, low, x0, low - f);
                p.LineTo(x0, low - tall + r);
                p.QuadTo(x0, low - tall, x0 + r, low - tall);
                p.LineTo(x1 - r, low - tall);
                p.QuadTo(x1, low - tall, x1, low - tall + r);
                p.LineTo(x1, low - f);
                p.QuadTo(x1, low, x1 + f, low);
                p.LineTo(x1 + f, low + 1);
                p.Close();
                g.DrawPath(p, plate);
                return;
            }
            g.DrawRoundRect(new SKRect(x0, low - tall, x1, low), r, r, plate); }
        void Icon_(float x, int i) { using var p = Ink(BarColours[i % BarColours.Length], a); g.DrawRoundRect(SKRect.Create(x, mid - icon / 2, icon, icon), icon * 0.27f, icon * 0.27f, p); }
        void Line_(float x0, float x1, double strong = 0.75) { float h = Math.Max(1.4f, 5 * k); using var p = Ink(White, a * strong); g.DrawRoundRect(new SKRect(x0, mid - h / 2, x1, mid + h / 2), h / 2, h / 2, p); }
        float all = icons * icon + (icons - 1) * gap;
        if (s.Left)
        {
            // Down the left side, the apps from the top and the time at the end.
            float wide = tall, x = box.Left + (wide - icon) / 2;
            g.DrawRect(new SKRect(box.Left - 1, box.Top - 1, box.Left + wide, box.Bottom + 1), plate);
            for (int i = 0; i < 4; i++) { using var p = Ink(BarColours[i], a); g.DrawRoundRect(SKRect.Create(x, box.Top + 4 + i * (icon + gap), icon, icon), icon * 0.27f, icon * 0.27f, p); }
            using var line = Ink(White, a * 0.75);
            g.DrawRoundRect(SKRect.Create(x, box.Bottom - 9, icon, 2.4f), 1.2f, 1.2f, line);
        }
        else if (s.Whole)
        {
            Bar(box.Left - 1, box.Right + 1);
            float x = s.Named ? box.Left + pad : box.MidX - all / 2;
            for (int i = 0; i < icons; i++)
            {
                Icon_(x, i);
                x += icon + gap;
                if (s.Named && (i is 1 or 2)) { Line_(x, x + 40 * k); x += 40 * k + gap; }
            }
            Line_(box.Right - pad - time, box.Right - pad);
        }
        else if (s.Split)
        {
            float side = box.Left + s.Edge * k * 0.6f, right = box.Right - s.Edge * k * 0.6f, some = all - icon - gap;
            Bar(side, side + icon + 2 * pad); Icon_(side + pad, 0);
            Bar(box.MidX - some / 2 - pad, box.MidX + some / 2 + pad);
            for (int i = 1; i < icons; i++) Icon_(box.MidX - some / 2 + (i - 1) * (icon + gap), i);
            Bar(right - time - 2 * pad, right); Line_(right - pad - time, right - pad);
        }
        else
        {
            float end = s.Status ? time + 2 * pad : 0, x = box.MidX - (all + end) / 2;
            Bar(x - pad, x + all + end + pad);
            for (int i = 0; i < icons; i++) Icon_(x + i * (icon + gap), i);
            if (s.Status) Line_(x + all + 2 * pad, x + all + end);
        }
        g.Restore();
    }

    /// <summary>The same, no larger than a button.</summary>
    static void LittleBar(SKCanvas g, SKRect at, int which, double a)
    {
        using (var back = Ink(new SKColor(0x5D, 0x6C, 0x90), a)) g.DrawRect(at, back);
        SmallBar(g, at, which, 0.14f, a, 6);
    }

    const float Closer = 2.5f;
    readonly Dictionary<(SKImage, int, int), Behind> _smalls = [];
    /// <summary>The picture of a small desktop, as it was pasted there, ready to be behind glass.</summary>
    Behind? BehindSmall(int surface, SKImage? wall, SKRect box)
    {
        if (wall == null || !Surfaces.IsGlass(surface)) return null;
        var key = (wall, (int)MathF.Round(box.Width), (int)MathF.Round(box.Height));
        if (_smalls.TryGetValue(key, out var there)) return there;
        if (_smalls.Count > 24) { foreach (var old in _smalls.Values) old.Dispose(); _smalls.Clear(); }
        int w = (int)(box.Width * Closer), h = (int)(box.Height * Closer);
        using var s = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        float fill = Math.Max((float)w / wall.Width, (float)h / wall.Height), pw = w / fill, ph = h / fill;
        s.Canvas.DrawImage(wall, SKRect.Create((wall.Width - pw) / 2, (wall.Height - ph) / 2, pw, ph), new SKRect(0, 0, w, h), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var made = s.Snapshot();
        return _smalls[key] = new(made, 1);
    }

    /// <summary>A small notch at the top of a small desktop, on any surface.</summary>
    void LittleNotch(SKCanvas g, SKRect box, float w, float h, float r, int surface, Settings of, double a, SKImage? wall)
    {
        // Glass is shown as if from further away, so that its edge isn't all there is of it.
        const float k = Closer;
        using var shape = Shape(w * k, h * k, r * k, 4 * k);
        g.Save();
        g.Translate(box.MidX, box.Top);
        g.Scale(1 / k);
        Surfaces.Fill(g, shape, new(surface, of, SKRect.Create((box.Width / 2 - w / 2) * k, 0, w * k, h * k), 0, r * k, true, a, BehindSmall(surface, wall, box), SideTones.First, SideTones.Second));
        g.Restore();
    }

    void DeskPictures(SKCanvas g, SKRect at, double a)
    {
        int n = DeskClock.Styles.Length;
        float wide = (at.Width - (n - 1) * 16) / n;
        for (int i = 0; i < n; i++)
        {
            var box = SKRect.Create(at.Left + i * (wide + 16), at.Top, wide, 74);
            double on = Seen("window desk " + i, Settings.Desk && Settings.DeskStyle == i, 16);
            Push(g, box, Do.DeskStyle, i);
            Pasted(g, Hanging_, box, 14, a, Hover(Do.DeskStyle, i));
            Clocked(g, box, i, Settings.DeskInk, 0.82f, a, true);
            Chosen_(g, box, 14, a * on);
            g.Restore();
            NameUnder(this, g, DeskClock.Styles[i], box, a, on);
            Spot(new SKRect(box.Left, box.Top, box.Right, box.Bottom + 20), Do.DeskStyle, i);
            Stopping("desk style " + i, box, new(Do.DeskStyle, i), 14);
        }
    }

    /// <summary>The clock of the desktop, as large as fits.</summary>
    void Clocked(SKCanvas g, SKRect box, int style, SKColor ink, float full, double a, bool lines = false)
    {
        // With its lines, so it can be seen where they go. A look that somebody saved has none.
        var look = new DeskLook(Math.Clamp(style, 0, DeskClock.Styles.Length - 1), Clock, ink, lines ? ClockLines(2) : "", CultureInfo.CurrentCulture) { Above = lines ? ClockLines(1) : "", Family = Settings.Font, Hours = Settings.Hours, More = Settings.DeskExtras, Accent = Settings.Accent == Look.Own ? Settings.OwnColour : Look.Colour(Settings.Accent) };
        var room = DeskClock.Room(look);
        float s = Math.Min(box.Width * full / (room.Width - 2 * DeskClock.Edge), box.Height * full / (room.Height - 2 * DeskClock.Edge));
        using var seen = Ink(White, a);
        g.SaveLayer(SKRect.Inflate(box, 4, 4), seen);
        g.Translate(box.MidX, box.MidY);
        g.Scale(s);
        g.Translate(-room.Width / 2, -room.Height / 2);
        DeskClock.Draw(g, look, false);
        g.Restore();
        Text.Family = 0;
    }

    // ---- wallpapers ----

    const string TonesRow = "Notch in the colors of the wallpaper";

    void WallBlocks(List<Block> all)
    {
        var own = new List<Entry> { new("own wall", "Your own picture", OwnWall != null ? "Pick another one, or put it on again" : "Any picture from this PC", 58, (g, at, a) =>
        {
            float end = at.Right - WinIn;
            var small = SKRect.Create(at.Left + WinIn, at.MidY - 18, 58, 36);
            if (OwnWall != null) Pasted(g, OwnWall, small, 8, a, 0);
            var line = new SKRect(at.Left + (OwnWall != null ? 72 : 0), at.Top, at.Right, at.Bottom);
            Titled_(g, "Your own picture", OwnWall != null ? "Pick another one, or put it on again" : "Any picture from this PC", line, a, 380);
            Knob(g, SKRect.Create(end - 82, at.MidY - 14, 82, 28), "Pick", a, new(Do.OwnWall));
        }) { Words = "wallpaper background" } };
        own.Add(Link("old wall", "Your old wallpaper", "The one from before the notch changed it", "Put back", new(Do.OldWall), Settings.WallBefore != ""));
        own.Add(Link("more walls", "Need wallpapers?", "Opens DesktopHut. Save one, then add it here as your own", "Open", new(Do.Window, WinWalls)));
        all.Add(new("", own));
        KindBlock(all);
        if (_aliveTab || Seeking) AliveBlocks(all);
    }

    // ---- about ----

    void AboutBlocks(List<Block> all)
    {
        all.Add(new("", [new("about", "FaceNotch", "", 168, (g, at, a) =>
        {
            AppPicture(g, at.MidX, at.Top + 48, 76, a);
            var name = "FaceNotch " + Said(Updates.Mine);
            float w = Text.Width(name, 20, SKFontStyleWeight.Bold), all = w + 10 + 44;
            Write(g, name, at.MidX - all / 2, at.Top + 118, 20, a, SKFontStyleWeight.Bold);
            var beta = SKRect.Create(at.MidX - all / 2 + w + 10, at.Top + 101, 46, 20);
            using (var back = Ink(White, a * 0.11)) g.DrawRoundRect(beta, 10, 10, back);
            Write(g, "BETA", beta.MidX - Text.Width("BETA", 11, SKFontStyleWeight.Bold) / 2, beta.MidY + 4, 11, a, SKFontStyleWeight.Bold);
            const string line = "Made with care, for the top of your screen.";
            Write(g, line, at.MidX - Text.Width(line, 12.5f, SKFontStyleWeight.Normal) / 2, at.Top + 142, 12.5f, a * 0.62);
        }) { Words = "version beta" }], false));
        var rows = new List<Entry>();
        if (Updates.Page != "") rows.Add(Link("about look", Newer != "" ? "Version " + Newer + " is here" : "Updates", Newer != "" ? "It takes a minute, and then the notch is back" : "Look for a new version now", Newer != "" ? "Update" : "Look", Newer != "" ? new(Do.Update) : new(Do.Window, WinLook)));
        if (rows.Count > 0) all.Add(new("", rows));
    }

    void AboutEnd(List<Block> all)
    {
        all.Add(new("", [
            Link("about ideas", "Suggestions and bugs", "Tell us what to change", "Send", new(Do.Window, WinFeedback)),
            Link("about remove", "Uninstall FaceNotch", "Removes the app from this PC", "Uninstall", new(Do.Window, WinUninstall))]));
        all.Add(new("Thanks to", [Plain("Fonts", "Inter, Nunito and the others are free, under the SIL Open Font License"), Plain("Weather", "Open-Meteo.com, under CC BY 4.0")]));
    }

    Entry Plain(string name, string more) => new("plain " + name, name, more, 54, (g, at, a) => Titled_(g, name, more, at, a, at.Width - 2 * WinIn));

    /// <summary>The logo of the app.</summary>
    static readonly Lazy<SKImage?> Logo = new(() =>
    {
        using var from = typeof(NotchView).Assembly.GetManifestResourceStream("logo.png");
        return from == null ? null : SKImage.FromEncodedData(from);
    });

    static void AppPicture(SKCanvas g, float cx, float cy, float size, double a)
    {
        if (Logo.Value is not { } logo) return;
        using var seen = Ink(White, a);
        g.DrawImage(logo, SKRect.Create(cx - size / 2, cy - size / 2, size, size), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), seen);
    }
}
