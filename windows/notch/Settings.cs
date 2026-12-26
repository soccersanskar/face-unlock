using System.Text.Json;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Everything that can be changed on the notch's settings page, kept as a small file per person.</summary>
public sealed class Settings
{
    /// <summary>Which defaults these settings started from.</summary>
    public int Made { get; set; }
    /// <summary>They have just been brought up to today's defaults.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Renewed { get; private set; }
    const int Today = 5;

    /// <summary>Takes over better defaults, but only where someone still had the old ones.</summary>
    public void Renew()
    {
        if (Made >= Today) return;
        // Three sizes and three corners have become sliders.
        static int Grown(int v) => v switch { 0 => 86, 1 => 100, 2 => 120, _ => v };
        static int Rounded(int v) => v switch { 0 => 100, 1 => 68, 2 => 36, _ => v };
        if (Made < 3) (Size, Corners) = (Grown(Size), Rounded(Corners));
        if (Made < 2 && (Left, Middle, Right) is (Slot.Gone or Slot.Clock, Slot.Clock or Slot.Date or Slot.Nothing, Slot.Battery)) (Left, Middle, Right) = (Slot.Date, Slot.Clock, Slot.Battery);
        // Closed, it is calmer with only the time. Whoever arranged it in any other way keeps that.
        if (Rest == 2) Rest = 0;
        // What used to live there is gone. The weather takes its place, unless it's there already or has no town yet.
        bool none = !Here && string.IsNullOrEmpty(Town);
        Slot Now(Slot s) => s != Slot.Gone ? s : none || Left == Slot.Weather || Middle == Slot.Weather || Right == Slot.Weather ? Slot.Nothing : Slot.Weather;
        Left = Now(Left); Middle = Now(Middle); Right = Now(Right);
        // The time belongs in the closed notch. Whoever takes it out after this has it their way.
        if (Slot.Clock is var time && Middle != Slot.Both && Left != time && Middle != time && Right != time)
        {
            if (Left == Slot.Nothing) Left = Middle; else if (Right == Slot.Nothing) Right = Middle;
            Middle = time;
        }
        // It asks in yellow now instead of orange. Whoever changed any of these colours keeps their own.
        if ((GlowBusy, GlowDone, GlowAsk, GlowFail) == (5, 4, 2, 1)) GlowAsk = 3;
        if (Made >= 2) { Made = Today; return; }
        if ((GlowBusy, GlowDone, GlowAsk) == (0, 0, 1)) (GlowBusy, GlowDone, GlowAsk) = (5, 4, 3);
        Made = Today;
        Renewed = true;
    }

    /// <summary>The first look around has been shown.</summary>
    public bool Welcomed { get; set; }
    public int Size { get; set; } = 100;        // in percent
    public int Accent { get; set; }             // one of Look.Colours, or Look.Own
    /// <summary>Their own colour, as 0xRRGGBB.</summary>
    public int Own { get; set; } = 0x57CFFF;
    public int Back { get; set; }               // one of Look.Backs
    public int Shape { get; set; }              // notch, floating island
    public int Corners { get; set; } = 100;     // how round, in percent
    public int Through { get; set; }            // how much of what is behind it shines through, in percent
    public int Font { get; set; }               // one of Text.Families
    public int ClockFont { get; set; }          // the same as everything, or one of Text.Families after that
    public int DateFont { get; set; }
    public int ClockWeight { get; set; } = 1;   // thin, normal, bold
    public int Hours { get; set; }              // like Windows, 12, 24
    public int Seconds { get; set; }            // never, on the home page, always
    public bool ClockColour { get; set; }
    public int DateAs { get; set; }             // one of NotchView.DateWays
    /// <summary>The weather and the battery step aside while something plays.</summary>
    public bool Clean { get; set; } = true;
    /// <summary>At most a few things at once in the closed notch.</summary>
    public bool Few { get; set; } = true;
    public bool HomeWeather { get; set; } = true;
    public bool WeatherPage { get; set; } = true;
    public bool DeskTab { get; set; } = true;
    public int Width { get; set; } = 1;         // narrow, normal, wide
    public int Place { get; set; }              // middle, left, right
    public int Motion { get; set; } = 1;        // calm, normal, lively
    public bool Glow { get; set; } = true;
    public int GlowBusy { get; set; } = 5;
    public int GlowDone { get; set; } = 4;
    public int GlowAsk { get; set; } = 3;
    public int GlowFail { get; set; } = 1;
    public Slot Left { get; set; } = Slot.Nothing;
    public Slot Middle { get; set; } = Slot.Clock;
    public Slot Right { get; set; } = Slot.Nothing;
    /// <summary>What the closed notch shows while nothing goes on: the time, the date with it, or the battery as well. -1 for a mix of their own.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int Rest
    {
        // Written out, because a list of them would be made together with the rows below, while a file is still being read.
        get => (Left, Middle, Right) switch { (Slot.Nothing, Slot.Clock, Slot.Nothing) => 0, (Slot.Nothing, Slot.Both, Slot.Nothing) => 1, (Slot.Date, Slot.Clock, Slot.Battery) => 2, _ => -1 };
        set
        {
            if (value == 0) (Left, Middle, Right) = (Slot.Nothing, Slot.Clock, Slot.Nothing);
            else if (value == 1) (Left, Middle, Right) = (Slot.Nothing, Slot.Both, Slot.Nothing);
            else if (value == 2) (Left, Middle, Right) = (Slot.Date, Slot.Clock, Slot.Battery);
        }
    }
    public bool SongLine { get; set; } = true;
    public bool SongTitle { get; set; } = true;
    public bool SongClock { get; set; }
    public bool RealBars { get; set; } = true;
    public bool Split { get; set; } = true;
    public List<Reminder> Reminders { get; set; } = [];
    public int OpensOn { get; set; }            // home, the last page, or one of the pages
    public bool Calendar { get; set; } = true;
    public bool Note { get; set; } = true;
    public string Town { get; set; } = "";
    /// <summary>Where that town turned out to be, so it's only looked up once.</summary>
    public string TownName { get; set; } = "";
    public double TownLat { get; set; }
    public double TownLon { get; set; }
    /// <summary>The version that ran last, for telling that an update worked.</summary>
    public string Ran { get; set; } = "";
    /// <summary>The version before the last update, and whether they looked at what is new since.</summary>
    public string Before { get; set; } = "";
    public bool NewsSeen { get; set; }
    public bool Fahrenheit { get; set; } = !System.Globalization.RegionInfo.CurrentRegion.IsMetric;
    public bool Codex { get; set; }
    public bool ClaudeLimits { get; set; }
    /// <summary>What was last heard, so that it's still there after a restart.</summary>
    public List<Limits> LastLimits { get; set; } = [];
    public int Tone { get; set; }               // one of Tones
    public int ToneVolume { get; set; } = 100;  // in percent
    public static readonly string[] Tones = ["Soft", "Glass", "Drop", "Windows", "None"];
    public const int WindowsTone = 3, NoTone = 4;
    public bool DoneSound { get; set; } = true;
    public bool PageKeys { get; set; }
    public bool Gadgets { get; set; } = true;
    public bool GadgetPopup { get; set; } = true;
    public bool LockKeys { get; set; } = true;
    public bool OpenOnHover { get; set; } = true;
    public bool Music { get; set; } = true;
    public bool SongNames { get; set; } = true;
    public bool CopyBar { get; set; } = true;
    public bool PasteOnClick { get; set; } = true;
    public bool CopyKeys { get; set; } = true;
    public bool Shelf { get; set; } = true;
    public bool Timer { get; set; } = true;
    public bool Quick { get; set; } = true;
    public bool ClaudeCode { get; set; }
    /// <summary>The offer to connect has been answered.</summary>
    public bool ClaudeAsked { get; set; }
    public bool ClaudeAnswers { get; set; } = true;
    public bool VolumePopup { get; set; } = true;
    public bool FaceAnimation { get; set; } = true;
    public bool SlimOverMaximised { get; set; }
    public bool HideFullScreen { get; set; } = true;
    public int Screen { get; set; }             // main, the one with the pointer, second, all
    public bool StartWithWindows { get; set; } = true;
    public List<string> Files { get; set; } = [];
    /// <summary>The version of the introduction that was gone through, so that it comes back once when there is much new.</summary>
    public int SetUp { get; set; }
    public bool Sensors { get; set; } = true;
    public bool Progress { get; set; } = true;
    /// <summary>The calendar's private address, encrypted for this Windows account.</summary>
    public string Agenda { get; set; } = "";
    public bool MeetingPopup { get; set; } = true;
    public bool Alerts { get; set; }
    /// <summary>Windows' own pop-ups stay away while the notch shows them.</summary>
    public bool OnlyHere { get; set; }
    public bool AlertText { get; set; } = true;
    public bool DownloadPopup { get; set; } = true;
    public bool RainPopup { get; set; } = true;
    public bool SunrisePopup { get; set; } = true;
    public bool SunsetPopup { get; set; } = true;
    // About half an hour from the other two, so all four would be a lot for one day.
    public bool DawnPopup { get; set; }
    public bool DuskPopup { get; set; }
    public bool Tells(SunTurn t) => t switch { SunTurn.Dawn => DawnPopup, SunTurn.Sunrise => SunrisePopup, SunTurn.Sunset => SunsetPopup, _ => DuskPopup };
    /// <summary>Where the weather is for, once that is known.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public (double Lat, double Lon)? Spot => Here ? (Lat, Lon) : Town.Trim() != "" && TownName != "" ? (TownLat, TownLon) : null;
    public bool Focus { get; set; }
    public bool MicKeys { get; set; }
    public bool WordKeys { get; set; } = true;
    /// <summary>The weather where this PC is, instead of in a town. Rounded to about ten kilometres.</summary>
    public bool Here { get; set; }
    /// <summary>The town there, when it was found by internet address.</summary>
    public string HereName { get; set; } = "";
    public double Lat { get; set; }
    public double Lon { get; set; }
    public bool Search { get; set; } = true;
    public bool QuickAsk { get; set; } = Edition.OffersAi;
    /// <summary>The person's own key for the Claude API, encrypted for this Windows account.</summary>
    public string Key { get; set; } = "";
    public int Model { get; set; }              // one of Answers.Models
    /// <summary>How often each app or file was opened from the search.</summary>
    public Dictionary<string, int> Used { get; set; } = [];
    public bool Lyrics { get; set; }
    public bool Discord { get; set; } = true;
    /// <summary>What Discord gave for reading the voice call, encrypted for this Windows account.</summary>
    public string DiscordKey { get; set; } = "";
    public bool DropTools { get; set; } = true;
    public bool Updates { get; set; } = true;
    public bool OpenKeys { get; set; } = true;
    public bool Tray { get; set; } = true;
    public bool OnlyClaude { get; set; }
    /// <summary>A call has a bubble of its own beside the closed notch, and a row on the home page.</summary>
    public bool DiscordCall { get; set; } = true;
    /// <summary>The clock on the desktop.</summary>
    public bool Desk { get; set; }
    public int DeskStyle { get; set; }          // one of DeskClock.Styles
    public int DeskSize { get; set; } = 100;    // in percent
    public int DeskColour { get; set; }         // one of Look.Colours, Look.Own, or black
    public int DeskPlace { get; set; } = 1;     // one of Places
    public bool DeskMore { get; set; }
    /// <summary>The clock's own colour. It can be any, as the clock isn't on black.</summary>
    public int DeskOwn { get; set; } = 0x57CFFF;
    [System.Text.Json.Serialization.JsonIgnore]
    public SKColor DeskOwnColour => new(0xFF000000 | (uint)(DeskOwn & 0xFFFFFF));
    /// <summary>Until 3.0 it was either every screen or the main one.</summary>
    public bool DeskAll { get; set; } = true;
    /// <summary>The screens it is on: "all", "main", "second", or Windows' name for one of three or more. Empty until it's chosen.</summary>
    public string DeskScreen { get; set; } = "";
    /// <summary>Windows' names for the screens that are there now, the main one first.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public static string[] ScreensHere { get; set; } = [""];
    /// <summary>Which of the screens the clock is on, or one more than there are for all of them. A chosen one that is gone is the main one until it's back.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int DeskOn
    {
        get => (DeskScreen != "" ? DeskScreen : DeskAll ? "all" : "main") switch
        {
            "all" => ScreensHere.Length,
            "main" => 0,
            "second" => Math.Min(1, ScreensHere.Length - 1),
            var name => Math.Max(0, Array.IndexOf(ScreensHere, name))
        };
        set
        {
            DeskScreen = value >= ScreensHere.Length ? "all" : value <= 0 ? "main" : ScreensHere.Length == 2 ? "second" : ScreensHere[value];
            DeskAll = DeskScreen == "all";
        }
    }
    static string[] ScreenWords => ScreensHere.Length <= 2 ? ["Main", "Second", "All"] : ["Main", .. Enumerable.Range(2, ScreensHere.Length - 1).Select(n => n.ToString()), "All"];
    [System.Text.Json.Serialization.JsonIgnore]
    public SKColor DeskInk => DeskColour > Look.Own ? SKColors.Black : DeskColour == Look.Own ? DeskOwnColour : Look.Colour(DeskColour);
    /// <summary>Where it was put by hand: its middle, as a part of the screen.</summary>
    public double DeskX { get; set; } = 0.5;
    public double DeskY { get; set; } = 0.36;
    /// <summary>The last place is the one it was moved to.</summary>
    public static readonly string[] Places = ["Middle", "Upper middle", "Lower middle", "Upper left", "Left", "Lower left", "Upper right", "Right", "Lower right", "Where I put it"];
    /// <summary>The wallpaper that was there before one of ours: its file, and how Windows laid it out.</summary>
    public string WallBefore { get; set; } = "";
    /// <summary>Which of ours is on now, by name, or "own".</summary>
    public string Wall { get; set; } = "";
    /// <summary>The last picture of their own.</summary>
    public string WallOwn { get; set; } = "";
    public bool TapeSound { get; set; } = true;
    public bool TapeKeys { get; set; } = true;
    public bool ColorKeys { get; set; } = true;
    public int ColorAs { get; set; }            // one of Loupe.Ways

    /// <summary>The normal edition had connected itself to Claude Code. That still has to be undone.</summary>
    public bool LeaveAi { get; set; }
    /// <summary>In the edition without AI, everything of it stays off, whatever the normal one had left on.</summary>
    public void Plainly()
    {
        if (!Edition.OffersAi) ClaudeAsked = true;
        if (Edition.Ai) { LeaveAi = false; return; }
        LeaveAi |= ClaudeCode || ClaudeLimits;
        ClaudeCode = ClaudeLimits = Codex = QuickAsk = OnlyClaude = false;
        LastLimits = [];
        if (Left == Slot.Limit) Left = Slot.Nothing;
        if (Middle == Slot.Limit) Middle = Slot.Nothing;
        if (Right == Slot.Limit) Right = Slot.Nothing;
    }

    public static int Find(string label) => Array.FindIndex(Rows, r => r.Label == label);

    public double Scale => Math.Clamp(Size, 75, 150) / 100.0;
    /// <summary>Their own colour, but never so dark that it can't be seen on the notch.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public SKColor OwnColour
    {
        get
        {
            new SKColor(0xFF000000 | (uint)(Own & 0xFFFFFF)).ToHsv(out float h, out float s, out float v);
            return SKColor.FromHsv(h, s, Math.Max(v, 62));
        }
    }

    /// <param name="Swatches">The choices as colours instead of words.</param>
    public sealed record Row(string Group, string Label, string[]? Choices, Func<Settings, int> Get, Action<Settings, int> Set, SKColor[]? Swatches = null)
    {
        readonly string[]? _choices = Choices;
        public string[]? Choices { get => Changing?.Invoke() ?? _choices; init => _choices = value; }
        /// <summary>Choices that depend on the PC, as on how many screens it has.</summary>
        public Func<string[]>? Changing { get; init; }
        /// <summary>A row to type in instead.</summary>
        public bool Typed { get; init; }
        /// <summary>A button that opens the page with it, and takes what is copied there, or one that starts the walkthrough: the calendar's address, or the API key.</summary>
        public Do Paste { get; init; }
        /// <summary>A slider, from the first to the second.</summary>
        public (int From, int To)? Slide { get; init; }
        /// <summary>The slider is a rainbow, and what it sets is a colour.</summary>
        public bool Rainbow { get; init; }
        /// <summary>The choices are fonts, and each is written in itself. The number is the place of the first.</summary>
        public int? Fonts { get; init; }
        public int Count => Rainbow ? 1 << 24 : Slide is { } s ? s.To + 1 : Swatches?.Length ?? Choices?.Length ?? 2;
    }
    static Row Switch(string group, string label, Func<Settings, bool> get, Action<Settings, bool> set) => new(group, label, null, s => get(s) ? 1 : 0, (s, v) => set(s, v != 0));
    static Row Colour(string group, string label, Func<Settings, int> get, Action<Settings, int> set) => new(group, label, null, get, set, Look.Colours);
    static Row Slider(string label, int from, int to, Func<Settings, int> get, Action<Settings, int> set) => new("Look", label, null, get, set) { Slide = (from, to) };
    static readonly (Slot Slot, string Name)[] Spots = [.. new[]
    {
        (Slot.Nothing, "Nothing"), (Slot.Clock, "Clock"), (Slot.Date, "Date"), (Slot.Both, "Date and time"), (Slot.Battery, "Battery"), (Slot.Weather, "Weather"), (Slot.Limit, "Claude limit"), (Slot.Meeting, "Next meeting")
    }.Where(s => Edition.Ai || s.Item1 != Slot.Limit)];
    static readonly int[] Screens = [0, 2, 3, 1];
    static Row Shows(string label, Func<Settings, Slot> get, Action<Settings, Slot> set) => new("Closed", label, [.. Spots.Select(x => x.Name)], s => Math.Max(0, Array.FindIndex(Spots, x => x.Slot == get(s))), (s, v) => set(s, Spots[v].Slot));

    public static readonly string[] Groups = ["Look", "Fonts", "Closed", "Pages", .. Edition.Ai ? ["AI"] : Array.Empty<string>(), "Pop-ups", "General"];

    static Row[] OfAi =>
    [
        Switch("AI", "Ask Claude in the search box", s => s.QuickAsk, (s, v) => s.QuickAsk = v),
        new("AI", "Claude API key", null, _ => 0, (_, _) => { }) { Paste = Do.Key },
        new("AI", "It answers with", ["Opus", "Sonnet", "Haiku"], s => s.Model, (s, v) => s.Model = v),
        Switch("AI", "Claude Code", s => s.ClaudeCode, (s, v) => s.ClaudeCode = v),
        Switch("AI", "Answer its requests here", s => s.ClaudeAnswers, (s, v) => s.ClaudeAnswers = v),
        Switch("AI", "Claude Code's limits", s => s.ClaudeLimits, (s, v) => s.ClaudeLimits = v),
        Switch("AI", "Codex", s => s.Codex, (s, v) => s.Codex = v),
        Switch("AI", "Sound when one is done", s => s.DoneSound, (s, v) => s.DoneSound = v),
        Switch("AI", "Glow around its bubble", s => s.Glow, (s, v) => s.Glow = v),
        Colour("AI", "Color while it works", s => s.GlowBusy, (s, v) => s.GlowBusy = v),
        Colour("AI", "Color when it is done", s => s.GlowDone, (s, v) => s.GlowDone = v),
        Colour("AI", "Color when it needs you", s => s.GlowAsk, (s, v) => s.GlowAsk = v),
        Colour("AI", "Color when it fails", s => s.GlowFail, (s, v) => s.GlowFail = v),
    ];

    public static readonly Row[] Rows =
    [
        Slider("Size", 75, 150, s => s.Size, (s, v) => s.Size = v),
        new("Look", "Color", null, s => s.Accent, (s, v) => s.Accent = v, [.. Look.Colours, default]),
        new("Look", "Your own color", null, s => s.Own, (s, v) => s.Own = v) { Slide = (0, 359), Rainbow = true },
        new("Look", "Shape", ["Notch", "Island"], s => s.Shape, (s, v) => s.Shape = v),
        new("Look", "Background", null, s => s.Back, (s, v) => s.Back = v, Look.Backs),
        Slider("See-through", 0, 60, s => s.Through, (s, v) => s.Through = v),
        Slider("Corners", 0, 100, s => s.Corners, (s, v) => s.Corners = v),
        new("Look", "Animations", ["Calm", "Normal", "Lively"], s => s.Motion, (s, v) => s.Motion = v),
        new("Look", "Desktop clock and wallpapers", null, _ => 0, (_, _) => { }) { Paste = Do.Desktop },

        // These are on the page of the desktop, and not in the settings.
        Switch("Desktop", "Clock on the desktop", s => s.Desk, (s, v) => s.Desk = v),
        new("Desktop", "Its color", null, s => s.DeskColour, (s, v) => s.DeskColour = v, [.. Look.Colours, default, SKColors.Black]),
        new("Desktop", "Any other color", null, s => s.DeskOwn, (s, v) => s.DeskOwn = v) { Slide = (0, 359), Rainbow = true },
        new("Desktop", "Its size", null, s => s.DeskSize, (s, v) => s.DeskSize = v) { Slide = (50, 200) },
        new("Desktop", "Its place", Places, s => s.DeskPlace, (s, v) => s.DeskPlace = v),
        Switch("Desktop", "Weather and music below it", s => s.DeskMore, (s, v) => s.DeskMore = v),
        new("Desktop", "Its screen", null, s => s.DeskOn, (s, v) => s.DeskOn = v) { Changing = () => ScreenWords },

        new("Fonts", "Font", Text.Families, s => s.Font, (s, v) => s.Font = v) { Fonts = 0 },
        new("Fonts", "Font of the clock", ["Same", .. Text.Families], s => s.ClockFont, (s, v) => s.ClockFont = v) { Fonts = 1 },
        new("Fonts", "Font of the date", ["Same", .. Text.Families], s => s.DateFont, (s, v) => s.DateFont = v) { Fonts = 1 },
        new("Fonts", "Clock", ["Thin", "Normal", "Bold"], s => s.ClockWeight, (s, v) => s.ClockWeight = v),
        new("Fonts", "Hours", ["Like Windows", "12", "24"], s => s.Hours, (s, v) => s.Hours = v),
        new("Fonts", "Seconds", ["Off", "Home page", "Always"], s => s.Seconds, (s, v) => s.Seconds = v),
        Switch("Fonts", "Clock in your color", s => s.ClockColour, (s, v) => s.ClockColour = v),
        new("Fonts", "Date when closed", NotchView.DateWays, s => s.DateAs, (s, v) => s.DateAs = v),

        new("Closed", "When nothing goes on", ["Time", "Date and time", "All three"], s => s.Rest, (s, v) => s.Rest = v),
        Shows("Left", s => s.Left, (s, v) => s.Left = v),
        Shows("Middle", s => s.Middle, (s, v) => s.Middle = v),
        Shows("Right", s => s.Right, (s, v) => s.Right = v),
        new("Closed", "Width", ["Narrow", "Normal", "Wide"], s => s.Width, (s, v) => s.Width = v),
        Switch("Closed", "Only a few things at once", s => s.Few, (s, v) => s.Few = v),
        Switch("Closed", "Bluetooth device while connected", s => s.Gadgets, (s, v) => s.Gadgets = v),
        Switch("Closed", "Mic and camera in use", s => s.Sensors, (s, v) => s.Sensors = v),
        Switch("Closed", "Line for timers and downloads", s => s.Progress, (s, v) => s.Progress = v),
        Switch("Closed", "Cleaner while something plays", s => s.Clean, (s, v) => s.Clean = v),
        Switch("Closed", "Time while music plays", s => s.SongClock, (s, v) => s.SongClock = v),
        Switch("Closed", "Title of what is playing", s => s.SongTitle, (s, v) => s.SongTitle = v),
        Switch("Closed", "Sound bars follow the real sound", s => s.RealBars, (s, v) => s.RealBars = v),
        Switch("Closed", "Own bubble for a second thing", s => s.Split, (s, v) => s.Split = v),
        Switch("Closed", "Line that follows the song", s => s.SongLine, (s, v) => s.SongLine = v),
        Switch("Closed", "Slim strip over maximised windows", s => s.SlimOverMaximised, (s, v) => s.SlimOverMaximised = v),

        new("Pages", "Opens on", ["Home", "Last page", "Copy bar", "Shelf", "Timer", "Calendar", "Note", "Search", "Weather"], s => s.OpensOn, (s, v) => s.OpensOn = v),
        Switch("Pages", "Music", s => s.Music, (s, v) => s.Music = v),
        Switch("Pages", "Lyrics while a song plays", s => s.Lyrics, (s, v) => s.Lyrics = v),
        Switch("Pages", "Search for apps and files", s => s.Search, (s, v) => s.Search = v),
        Switch("Pages", "Weather on the home page", s => s.HomeWeather, (s, v) => s.HomeWeather = v),
        Switch("Pages", "Weather page", s => s.WeatherPage, (s, v) => s.WeatherPage = v),
        Switch("Pages", "Desktop page", s => s.DeskTab, (s, v) => s.DeskTab = v),
        new("Pages", "Weather for", null, _ => 0, (_, _) => { }) { Typed = true },
        new("Pages", "Temperature", ["°C", "°F"], s => s.Fahrenheit ? 1 : 0, (s, v) => s.Fahrenheit = v == 1),
        new("", "Google Calendar", null, _ => 0, (_, _) => { }) { Paste = Do.Agenda },
        Switch("Pages", "Copy bar", s => s.CopyBar, (s, v) => s.CopyBar = v),
        Switch("Pages", "Copy bar pastes when you click", s => s.PasteOnClick, (s, v) => s.PasteOnClick = v),
        Switch("Pages", "File shelf", s => s.Shelf, (s, v) => s.Shelf = v),
        Switch("Pages", "Zip, shrink or convert what you drop", s => s.DropTools, (s, v) => s.DropTools = v),
        Switch("Pages", "Timer, stopwatch and reminders", s => s.Timer, (s, v) => s.Timer = v),
        Switch("Pages", "Focus: no pop-ups while it runs", s => s.Focus, (s, v) => s.Focus = v),
        Switch("Pages", "Calendar", s => s.Calendar, (s, v) => s.Calendar = v),
        Switch("Pages", "Note", s => s.Note, (s, v) => s.Note = v),
        Switch("Pages", "Quick controls", s => s.Quick, (s, v) => s.Quick = v),
        Switch("Pages", "Discord in the controls while it runs", s => s.Discord, (s, v) => s.Discord = v),
        Switch("Pages", "Discord call beside the notch", s => s.DiscordCall, (s, v) => s.DiscordCall = v),

        .. Edition.Ai ? OfAi : [],

        .. Edition.Face ? [Switch("Pop-ups", "Face unlock animation", s => s.FaceAnimation, (s, v) => s.FaceAnimation = v)] : Array.Empty<Row>(),
        new("Pop-ups", "Sound of notifications", Tones, s => s.Tone, (s, v) => s.Tone = v),
        new("Pop-ups", "Volume of notifications", null, s => s.ToneVolume, (s, v) => s.ToneVolume = v) { Slide = (0, 100) },
        Switch("Pop-ups", "Volume", s => s.VolumePopup, (s, v) => s.VolumePopup = v),
        Switch("Pop-ups", "Bluetooth devices", s => s.GadgetPopup, (s, v) => s.GadgetPopup = v),
        Switch("Pop-ups", "Notifications of other apps", s => s.Alerts, (s, v) => s.Alerts = v),
        Switch("Pop-ups", "Only in the notch", s => s.OnlyHere, (s, v) => (s.OnlyHere, s.OnlyClaude) = (v, s.OnlyClaude && !v)),
        .. Edition.Ai ? [Switch("Pop-ups", "Only those from Claude", s => s.OnlyClaude, (s, v) => (s.OnlyClaude, s.OnlyHere) = (v, s.OnlyHere && !v))] : Array.Empty<Row>(),
        Switch("Pop-ups", "Show what notifications say", s => s.AlertText, (s, v) => s.AlertText = v),
        Switch("Pop-ups", "Calendar, 30 minutes before", s => s.MeetingPopup, (s, v) => s.MeetingPopup = v),
        Switch("Pop-ups", "Finished downloads", s => s.DownloadPopup, (s, v) => s.DownloadPopup = v),
        Switch("Pop-ups", "Rain on its way", s => s.RainPopup, (s, v) => s.RainPopup = v),
        Switch("Pop-ups", "Sunrise, 30 minutes before", s => s.SunrisePopup, (s, v) => s.SunrisePopup = v),
        Switch("Pop-ups", "Sunset, 30 minutes before", s => s.SunsetPopup, (s, v) => s.SunsetPopup = v),
        Switch("Pop-ups", "Dawn, 30 minutes before", s => s.DawnPopup, (s, v) => s.DawnPopup = v),
        Switch("Pop-ups", "Dusk, 30 minutes before", s => s.DuskPopup, (s, v) => s.DuskPopup = v),
        Switch("Pop-ups", "Name of a new song", s => s.SongNames, (s, v) => s.SongNames = v),
        Switch("Pop-ups", "Caps Lock and Num Lock", s => s.LockKeys, (s, v) => s.LockKeys = v),

        new("General", "Open it by", ["Pointing", "Clicking"], s => s.OpenOnHover ? 0 : 1, (s, v) => s.OpenOnHover = v == 0),
        new("General", "Place", ["Middle", "Left", "Right"], s => s.Place, (s, v) => s.Place = v),
        new("General", "Screen", ["Main", "Second", "All", "Follow pointer"], s => Math.Max(0, Array.IndexOf(Screens, s.Screen)), (s, v) => s.Screen = Screens[v]),
        Switch("General", "Start with Windows", s => s.StartWithWindows, (s, v) => s.StartWithWindows = v),
        Switch("General", "Icon by the clock", s => s.Tray, (s, v) => s.Tray = v),
        Switch("General", "Look for new versions", s => s.Updates, (s, v) => s.Updates = v),
        new("General", "Walkthrough", null, _ => 0, (_, _) => { }) { Paste = Do.Tour },
        new("General", "What's new", null, _ => 1, (_, _) => { }) { Paste = Do.Tour },
        Switch("General", "Hide in full screen", s => s.HideFullScreen, (s, v) => s.HideFullScreen = v),
        Switch("General", "Ctrl+Alt+N opens, H hides, K searches", s => s.OpenKeys, (s, v) => s.OpenKeys = v),
        Switch("General", "Ctrl+Alt+V opens the copy bar", s => s.CopyKeys, (s, v) => s.CopyKeys = v),
        Switch("General", $"Ctrl+Alt+1 to {NotchView.Keyed.Length % 10} open a page", s => s.PageKeys, (s, v) => s.PageKeys = v),
        Switch("General", "Ctrl+Alt+M mutes the microphone", s => s.MicKeys, (s, v) => s.MicKeys = v),
        Switch("General", "Ctrl+Alt+T copies text off the screen", s => s.WordKeys, (s, v) => s.WordKeys = v),
        Switch("General", "Ctrl+Alt+R records the screen", s => s.TapeKeys, (s, v) => s.TapeKeys = v),
        Switch("General", "Ctrl+Alt+C picks a color", s => s.ColorKeys, (s, v) => s.ColorKeys = v),
        Switch("General", "Recordings have the PC's sound", s => s.TapeSound, (s, v) => s.TapeSound = v),
        new("General", "Picked colors are copied as", Loupe.Ways, s => s.ColorAs, (s, v) => s.ColorAs = v),
    ];

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FaceUnlock");
    static string FileName => Path.Combine(Folder, "notch.json");

    public static Settings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName)) ?? new();
            s.Files ??= [];
            s.HereName ??= "";
            s.Used ??= [];
            s.LastLimits ??= [];
            s.Reminders ??= [];
            s.Renew();
            s.Plainly();
            return s;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { var s = new Settings { Made = Today }; return s; }
    }

    /// <summary>How often they were saved since it started.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public int Saves { get; private set; }

    public void Save()
    {
        Saves++;
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FileName + ".new", JsonSerializer.Serialize(this));
            File.Move(FileName + ".new", FileName, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
