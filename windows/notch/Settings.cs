using System.Text.Json;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Everything that can be changed on the notch's settings page, kept as a small file per person.</summary>
public sealed partial class Settings
{
    /// <summary>The power mode from before performance mode, to go back to, also after a crash. Empty while it's off.</summary>
    /// <summary>The laptop's own mode from before performance mode, 1 to 3, or 0.</summary>
    public int BoostLaptop { get; set; }
    public string BoostWas { get; set; } = "";
    /// <summary>Which defaults these settings started from.</summary>
    public int Made { get; set; }
    /// <summary>They have just been brought up to today's defaults.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool Renewed { get; private set; }
    const int Today = 14;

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
        if (Made < 5 && Rest == 2) Rest = 0;
        // The corners have grown, so the same look is a smaller number now.
        if (Made < 7 && Corners == 100) Corners = 80;
        // What shone through is frosted glass now, about as strong as it was. A background colour stays in it.
        if (Made < 7 && Through > 0) (Surface, Tint, Through) = (2, (60 - Math.Clamp(Through, 0, 60)) * 100 / 60, 0);
        // "Your own" was the sixth gradient in the first test version of 4.0, and is the seventh now.
        if (Made == 7)
        {
            static Look_ Moved(Look_ l) => l.Gradient == 5 ? l with { Gradient = Surfaces.OwnGradient } : l;
            if (Gradient == 5) Gradient = Surfaces.OwnGradient;
            Looks = [.. Looks.Select(Moved)];
            if (LookBefore != null) LookBefore = Moved(LookBefore);
        }
        // The home page belongs to the music while it plays. Whoever wants it small again keeps that.
        // The page of the music comes right after home, also for those who sorted their tabs. The last one moves on to the rest.
        if (Made < 9 && Tabs is { Count: > 0 } && !Tabs.Contains(Page.Music)) Tabs = [Page.Music, .. Tabs];
        // Weather has the place the timer had, and the timer is with the rest.
        if (Made < 9 && Tabs != null && Tabs.Contains(Page.Timer) && !Tabs.Contains(Page.Weather)) Tabs = [.. Tabs.Select(p => p == Page.Timer ? Page.Weather : p)];
        // The calendar has a place of its own in the row, before the weather.
        if (Made < 10 && Tabs != null && Tabs.Contains(Page.Weather) && !Tabs.Contains(Page.Calendar)) Tabs = [.. Tabs.SelectMany(p => p == Page.Weather ? new[] { Page.Calendar, p } : [p])];
        // Lantern lake had its music where the open notch comes down. It's below the weather now.
        if (Made < 11)
        {
            static List<Widget> Clear(List<Widget> all) => [.. all.Select(w => w is { Id: "look-music", X: 200, Y: 40 } && all.Any(o => o is { Id: "look-weather", X: 24, Y: 40 }) ? w with { X = 24, Y = 232 } : w)];
            Widgets = Clear(Widgets);
            Looks = [.. Looks.Select(l => l with { Widgets = Clear(l.Widgets) })];
            if (LookBefore != null) LookBefore = LookBefore with { Widgets = Clear(LookBefore.Widgets) };
        }
        // The weather and the music used to be one line below the clock, with one switch.
        // 4.1: Wi-Fi, Bluetooth and Focus are tiles like the other buttons, not a block of their own.
        if (Made < 10 && (Keys != null || Blocks != null))
        {
            bool linked = Blocks?.Contains("links") ?? true;
            var keys = Keys ?? ["mic", "dark", "shot", "tape", "awake", "lock", "words", "color", "mirror"];
            Keys = linked ? ["wifi", "bluetooth", "focus", .. keys] : [.. keys];
            if (Blocks != null)
            {
                Blocks = [.. Blocks.Where(b => b != "links")];
                if (linked && !Blocks.Contains("keys")) Blocks = [.. Blocks, "keys"];
            }
        }
        // 4.1.1: smart hiding for everyone who has not chosen to hide it until pointed at.
        if (Made < 11 && !DockHides) DockYields = true;
        // 4.3.7: on every screen, like Windows' own taskbar. A second screen had neither.
        if (Made < 14 && DockScreen == "main") DockScreen = "all";
        // 4.3.1: it stays. Hiding behind large windows, with no taskbar left, looked as if it was gone.
        if (Made < 13 && !DockHides) DockYields = false;
        // 4.3.7: "Smart", which hid it under windows, is gone. Whoever had it gets "On hover".
        if (Made < 14 && DockYields) (DockHides, DockYields) = (true, false);
        if (Made < 9 && DeskMore) (DeskWeather, DeskMusic, DeskMore) = (2, 2, false);
        // Only once: whoever switches it off after this keeps it off.
        if (Made < 6 && !OnlyClaude) OnlyHere = true;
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
        // 4.1.2: "Only those from Claude" is gone, and one switch is for both sunrise and sunset.
        if (Made < 12) (OnlyClaude, SunrisePopup, SunsetPopup) = (false, SunrisePopup || SunsetPopup, SunrisePopup || SunsetPopup);
        // 4.1: one font for everything, one thickness, and the clock written in words is gone.
        if (Made < 11)
        {
            if (Font == 0 && ClockFont > 0) Font = ClockFont - 1;
            (ClockFont, DateFont, ClockWeight, DeskFont) = (0, 0, 1, 0);
            static int Style(int s) => s switch { 4 => 1, 5 => 4, _ => s };
            static Look_ Moved(Look_ l) => l with { DeskStyle = Style(l.DeskStyle), ClockFont = 0 };
            DeskStyle = Style(DeskStyle);
            Looks = [.. Looks.Select(Moved)];
            if (LookBefore != null) LookBefore = Moved(LookBefore);
        }
        if (Made >= 2) { Made = Today; return; }
        Made = Today;
        Renewed = true;
    }

    /// <summary>The first look around has been shown.</summary>
    public bool Welcomed { get; set; }
    public int Size { get; set; } = 100;        // in percent
    public int Accent { get; set; }             // one of Look.Colours, or Look.Own
    /// <summary>Their own colour, as 0xRRGGBB.</summary>
    public int Own { get; set; } = 0x57CFFF;
    public int Back { get; set; }               // one of Look.Backs, or behind them their own color
    /// <summary>The shares on the stocks widget, and the key their prices are asked with, closed for this account.</summary>
    public List<string> Stocks { get; set; } = ["AAPL", "MSFT", "NVDA"];
    public string StockKey { get; set; } = "";
    public bool StockAlerts { get; set; }
    /// <summary>Moving wallpapers normally stand still while a laptop runs on its battery.</summary>
    public bool WallOnBattery { get; set; }
    public int BackOwn { get; set; } = 0xB46636; // that color
    /// <summary>The color of the "Color" surface. Their own is kept dark enough for white text.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public SKColor Backing
    {
        get
        {
            if (Back < Look.Backs.Length) return Look.Back(Back);
            new SKColor(0xFF000000 | (uint)(BackOwn & 0xFFFFFF)).ToHsv(out float h, out float s, out float v);
            return SKColor.FromHsv(h, s, Math.Min(v, 66));
        }
    }
    public int Shape { get; set; }              // notch, floating island
    public int Corners { get; set; } = 80;      // how round, in percent
    public int Through { get; set; }            // until 3.4: how much of what is behind it shone through, in percent
    // ---- 4.0: what the notch, the widgets, the dock and the side of the settings are made of ----
    /// <summary>0 black, 1 graphite, 2 frosted, 3 liquid glass, 4 gradient, 5 the colours of the music, 6 their wallpaper.</summary>
    public int Surface { get; set; }
    /// <summary>0 dusk, 1 dawn, 2 ocean, 3 forest, 4 mono, 5 two of their own.</summary>
    public int Gradient { get; set; }
    public int GradientA { get; set; } = 0x5B3DF5;
    public int GradientB { get; set; } = 0xFF5FA2;
    /// <summary>The three colours of the picture on the desktop, from left to right with the third in the middle. Empty until they were read.</summary>
    public int[] WallTones { get; set; } = [];
    /// <summary>What the notch was made of before it took the wallpaper's colours.</summary>
    public int[] BeforeWall { get; set; } = [];
    void FromWall(bool on)
    {
        bool is_ = Surface == 4 && Gradient == Surfaces.WallGradient;
        if (on == is_) return;
        if (on) (BeforeWall, Surface, Gradient) = ([Surface, Gradient], 4, Surfaces.WallGradient);
        else
        {
            (Surface, Gradient) = BeforeWall is [var s, var g] && !(s == 4 && g == Surfaces.WallGradient) ? (s, g) : (0, 0);
            BeforeWall = [];
        }
    }
    /// <summary>How much darker the glass is than it has to be, in percent.</summary>
    public int Tint { get; set; }
    /// <summary>The color of the glass: 0 for clear, or one of Look.Colours.</summary>
    public int GlassColor { get; set; }
    public int GlassOwn { get; set; } = 0x2DC8C8;
    // ---- 4.0: widgets ----
    public List<Widget> Widgets { get; set; } = [];
    public bool WidgetsLocked { get; set; }
    // ---- 4.0: the dock ----
    public bool Dock { get; set; }
    /// <summary>0 below, 1 left, 2 right.</summary>
    public int DockStyle { get; set; }  // DockShape.All
    public bool DockGrows { get; set; } = true;
    public int DockSide { get; set; }
    public bool DockHides { get; set; }
    public bool DockYields { get; set; }         // "Smart" until 4.3.6, read only to move it
    public int DockSize { get; set; } = 100;    // in percent
    public string DockScreen { get; set; } = "all"; // like DeskScreen
    /// <summary>Which of the screens it is on, or one more than there are for all of them, like DeskOn.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int DockOn
    {
        get => DockScreen switch { "all" => ScreensHere.Length, "main" => 0, "second" => Math.Min(1, ScreensHere.Length - 1), var name => Math.Max(0, Array.IndexOf(ScreensHere, name)) };
        set => DockScreen = value >= ScreensHere.Length ? "all" : value <= 0 ? "main" : ScreensHere.Length == 2 ? "second" : ScreensHere[value];
    }
    /// <summary>The apps that stay in it, by their shortcut or their name for Windows. Null: those from the taskbar.</summary>
    public List<string>? DockApps { get; set; }
    /// <summary>What is in it besides apps, in their order.</summary>
    public List<DockItem> DockItems { get; set; } = [];
    // ---- 4.0: moving wallpapers ----
    public bool WallMoves { get; set; }
    public string WallFilm { get; set; } = "";  // their own video
    // ---- 4.0: looks ----
    public List<Look_> Looks { get; set; } = [];
    public Look_? LookBefore { get; set; }
    // ---- the wallpaper maker ----
    public MakerState Maker { get; set => field = value ?? new(); } = new();
    /// <summary>Where the middle of the settings window was, in dots of the desktop.</summary>
    public int[]? WindowAt { get; set; }
    public bool PermissionsSeen { get; set; }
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
    // What everyone put together for themselves. Without it they have the usual.
    public List<Page>? Tabs { get; set; }
    public List<string>? Blocks { get; set; }
    public List<string>? Keys { get; set; }
    public bool WeatherPage { get; set; } = true;
    public bool MusicPage { get; set; } = true;
    public bool DeskTab { get; set; } = true;
    public int Width { get; set; } = 1;         // narrow, normal, wide
    public int Place { get; set; }              // middle, left, right
    public int Motion { get; set; } = 1;        // calm, normal, lively, off
    public bool Glow { get; set; } = true;
    [System.Text.Json.Serialization.JsonIgnore] public int GlowBusy => 5;
    [System.Text.Json.Serialization.JsonIgnore] public int GlowDone => 4;
    [System.Text.Json.Serialization.JsonIgnore] public int GlowAsk => 3;
    [System.Text.Json.Serialization.JsonIgnore] public int GlowFail => 1;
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
    public static readonly string[] Tones = ["Soft", "Glass", "Drop", "Windows", "None", "Chime"];
    public const int WindowsTone = 3, NoTone = 4, ChimeTone = 5;
    /// <summary>One of the sounds that come with the notch.</summary>
    public static bool OwnTone(int tone) => tone is >= 0 and < WindowsTone or ChimeTone;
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
    public bool Snippets { get; set; } = true;
    public int LevelBar { get; set; }           // volume and brightness: in the notch, left edge, right edge
    public bool Shelf { get; set; } = true;
    public bool Timer { get; set; } = true;
    /// <summary>The grid of tools and the pages behind it.</summary>
    public bool ToolsPage { get; set; } = true;
    public bool HomeQuick { get; set; }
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
    public bool MailCards { get; set; } = true;
    public string MailAddress { get; set; } = "";
    /// <summary>The app password, sealed for this Windows account.</summary>
    public string MailSecret { get; set; } = "";
    /// <summary>The address, and how far its inbox has been read.</summary>
    public string MailRead { get; set; } = "";
    public bool Alerts { get; set; }
    /// <summary>Windows' own pop-ups stay away while the notch shows them.</summary>
    public bool OnlyHere { get; set; } = true;
    /// <summary>The app has said that notifications show only in the notch now, and how to change that.</summary>
    public bool HereSaid { get; set; }
    /// <summary>A pop-up is lit in the colour of the app it comes from.</summary>
    public bool AppColour { get; set; } = true;
    public bool AlertText { get; set; } = true;
    public bool DownloadPopup { get; set; } = true;
    public bool RainPopup { get; set; } = true;
    public bool SunrisePopup { get; set; } = true;
    public bool SunsetPopup { get; set; } = true;
    public bool Tells(SunTurn t) => t == SunTurn.Sunrise && SunrisePopup || t == SunTurn.Sunset && SunsetPopup;
    /// <summary>Where the weather is for, once that is known.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public (double Lat, double Lon)? Spot => Here ? (Lat, Lon) : Town.Trim() != "" && TownName != "" ? (TownLat, TownLon) : null;
    public bool Focus { get; set; }
    /// <summary>The Focus button switched it on for one timer, so it goes off again with that timer.</summary>
    public bool FocusLent { get; set; }
    public void FocusBack() => (Focus, FocusLent) = (Focus && !FocusLent, false);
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
    // ---- voice commands ----
    public bool Commands { get; set; } = true;
    public int TalkKey { get; set; }            // one of TalkKeys
    public static string[] TalkKeys => ["Ctrl+Alt+/", "Ctrl+Alt+J", "Ctrl+Alt+Shift+V", "Off"];
    /// <summary>Names for calls and messages, to hear them better.</summary>
    public List<string> People { get; set; } = [];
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
    /// <summary>Until 4.0 one switch for both of the next two. It's only read now.</summary>
    public bool DeskMore { get; set; }
    /// <summary>Whether the weather and what plays stand with the clock: 0 not, 1 above it, 2 below it.</summary>
    public int DeskWeather { get; set; }
    public int DeskMusic { get; set; }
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
        /// <summary>Only words, about the row above it.</summary>
        public bool Words { get; init; }
        /// <summary>A slider, from the first to the second.</summary>
        public (int From, int To)? Slide { get; init; }
        /// <summary>The slider is a rainbow, and what it sets is a colour.</summary>
        public bool Rainbow { get; init; }
        /// <summary>That colour belongs to nothing else, so there is no dropper for it.</summary>
        public bool Apart { get; init; }
        /// <summary>The choices in the order they are shown in, where that is another one than their numbers.</summary>
        public int[]? Order { get; init; }
        /// <summary>The choice that is shown at this place, and the place a choice is shown at.</summary>
        public int At(int place) => Order is { } o && (uint)place < (uint)o.Length ? o[place] : place;
        public int PlaceOf(int choice) => Order is { } o && Array.IndexOf(o, choice) is >= 0 and var p ? p : choice;
        /// <summary>The choices are small pictures instead of words.</summary>
        public bool Pictured { get; init; }
        /// <summary>A choice the arrows pass over, because another row has it already.</summary>
        public Func<Settings, int, bool>? Skips { get; init; }
        /// <summary>The next choice from here that can be had.</summary>
        public int Beyond(Settings s, int now, int side)
        {
            int many = Count, to = now;
            do to = At((PlaceOf(to) + side + many) % many); while (to != now && Skips?.Invoke(s, to) == true);
            return to;
        }
        /// <summary>When it makes sense at all.</summary>
        public Func<Settings, bool>? If { get; init; }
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
    /// <summary>Whether two places would show the same.</summary>
    static bool Same(Slot a, Slot b) => a != Slot.Nothing && a == b || a == Slot.Both && (b is Slot.Clock or Slot.Date) || b == Slot.Both && (a is Slot.Clock or Slot.Date);
    /// <summary>Whoever chooses what is already in another place swaps the two.</summary>
    void Apart(string chosen, Slot was)
    {
        var now = chosen == "Left" ? Left : chosen == "Middle" ? Middle : Right;
        Slot Other(string label, Slot has) { if (label == chosen || !Same(has, now)) return has; var gets = was; was = Slot.Nothing; return gets; }
        (Left, Middle, Right) = (Other("Left", Left), Other("Middle", Middle), Other("Right", Right));
    }
    static readonly int[] Screens = [0, 2, 3, 1];
    static Row Shows(string label, Func<Settings, Slot> get, Action<Settings, Slot> set) => new("Closed", label, [.. Spots.Select(x => x.Name)], s => Math.Max(0, Array.FindIndex(Spots, x => x.Slot == get(s))), (s, v) => { var was = get(s); set(s, Spots[v].Slot); s.Apart(label, was); })
    {
        Skips = (s, v) => new[] { ("Left", s.Left), ("Middle", s.Middle), ("Right", s.Right) }.Any(o => o.Item1 != label && Same(o.Item2, Spots[v].Slot))
    };

    public static readonly string[] Groups = ["Look", "Fonts", "Closed", "Pages", "Dock", .. Edition.Ai ? ["AI"] : Array.Empty<string>(), "Pop-ups", "Voice", "General"];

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
    ];

    public static readonly Row[] Rows =
    [
        Slider("Size", 75, 150, s => s.Size, (s, v) => s.Size = v),
        new("Look", "Color", null, s => s.Accent, (s, v) => s.Accent = v, [.. Look.Colours, default]),
        new("Look", "Your own color", null, s => s.Own, (s, v) => s.Own = v) { Slide = (0, 359), Rainbow = true },
        new("Look", "Shape", ["Notch", "Island"], s => s.Shape, (s, v) => s.Shape = v),
        // One past the names is "Black": the Color surface with black behind it, so that it can be found at once.
        new("Look", "Surface", Surfaces.Names, s => s.Surface, (s, v) =>
        {
            if (v == Surfaces.Names.Length) (s.Surface, s.Back) = (0, 0);
            else
            {
                if (v == 0 && s.Surface == 0 && s.Back == 0) s.Back = 2;
                s.Surface = v;
            }
        }) { Pictured = true },
        new("Look", "Background", null, s => s.Back, (s, v) => s.Back = v, Look.BackSwatches) { If = s => s.Surface is 0 or 2 },
        new("Look", "Any background color", null, s => s.BackOwn, (s, v) => (s.BackOwn, s.Back) = (v, Look.Backs.Length)) { Slide = (0, 359), Rainbow = true, Apart = true, If = s => s.Surface is 0 or 2 },
        new("Look", "Gradient", Surfaces.Gradients, s => s.Gradient, (s, v) => s.Gradient = v) { Pictured = true, If = s => s.Surface == 4, Order = [Surfaces.WallGradient, 0, 1, 2, 3, 4, 5, Surfaces.OwnGradient] },
        new("Look", "First color", null, s => s.GradientA, (s, v) => s.GradientA = v) { Slide = (0, 359), Rainbow = true, Apart = true, If = s => s.Surface == 4 && s.Gradient == Surfaces.OwnGradient },
        new("Look", "Second color", null, s => s.GradientB, (s, v) => s.GradientB = v) { Slide = (0, 359), Rainbow = true, Apart = true, If = s => s.Surface == 4 && s.Gradient == Surfaces.OwnGradient },
        new("Look", "Tint", null, s => s.Tint, (s, v) => s.Tint = v) { Slide = (0, 100), If = s => s.Surface == 2 },
        // The first dot is Clear, liquid glass with no tint and no color, and only liquid glass has it. The others are one
        // more than the color they stand for.
        new("Look", "Glass color", null, s => s is { Surface: 3, GlassColor: 0 } ? 0 : s.GlassColor + 1, (s, v) =>
        {
            if (v == 0) (s.Surface, s.GlassColor) = (3, 0);
            else s.GlassColor = Math.Max(0, v - 1);
        }, [new(150, 190, 220), new(60, 62, 68), .. Look.Colours[1..], default]) { If = s => Surfaces.IsGlass(s.Surface) },
        new("Look", "Your glass color", null, s => s.GlassOwn, (s, v) => (s.GlassOwn, s.GlassColor) = (v, Look.Own)) { Slide = (0, 359), Rainbow = true, Apart = true, If = s => Surfaces.IsGlass(s.Surface) && s.GlassColor == Look.Own },
        Slider("Corners", 0, 100, s => s.Corners, (s, v) => s.Corners = v),
        new("Look", "Animations", ["Calm", "Normal", "Lively", "Off"], s => s.Motion, (s, v) => s.Motion = v),
        new("Look", "Desktop clock and wallpapers", null, _ => 0, (_, _) => { }) { Paste = Do.Desktop },

        new("Cursor", "Pointer", Pointers.Styles, s => s.Cursor, (s, v) => s.Cursor = v) { Pictured = true },
        new("Cursor", "Pointer color", null, s => s.CursorColor, (s, v) => s.CursorColor = v, [.. Look.Colours, default]) { If = s => s.Cursor is 3 or 6 or 7 || s.CursorClicks > 0 },
        new("Cursor", "Your pointer color", null, s => s.CursorOwn, (s, v) => (s.CursorOwn, s.CursorColor) = (v, Look.Own)) { Slide = (0, 359), Rainbow = true, Apart = true, If = s => s.CursorColor == Look.Own && (s.Cursor is 3 or 6 or 7 || s.CursorClicks > 0) },
        new("Cursor", "Pointer size", ["Small", "Normal", "Large", "Huge"], s => s.CursorSize, (s, v) => s.CursorSize = v) { If = s => s.CursorChanged },
        new("Cursor", "Click effect", ["Off", "Ripple", "Burst"], s => s.CursorClicks, (s, v) => s.CursorClicks = v),

        // These are on the page of the desktop, and not in the settings.
        .. CustomRows,

        Switch("Desktop", "Stock alerts", s => s.StockAlerts, (s, v) => s.StockAlerts = v),
        Switch("Desktop", "Lock widgets", s => s.WidgetsLocked, (s, v) => s.WidgetsLocked = v),
        Switch("Desktop", "Clock on the desktop", s => s.Desk, (s, v) => s.Desk = v),
        new("Desktop", "Its color", null, s => s.DeskColour, (s, v) => s.DeskColour = v, [.. Look.Colours, default, SKColors.Black]),
        new("Desktop", "Any other color", null, s => s.DeskOwn, (s, v) => s.DeskOwn = v) { Slide = (0, 359), Rainbow = true },
        new("Desktop", "Its size", null, s => s.DeskSize, (s, v) => s.DeskSize = v) { Slide = (50, 200) },
        new("Desktop", "Its place", Places, s => s.DeskPlace, (s, v) => s.DeskPlace = v),
        new("Desktop", "Weather with the clock", ["Off", "Above", "Below"], s => s.DeskWeather, (s, v) => s.DeskWeather = v),
        new("Desktop", "Music with the clock", ["Off", "Above", "Below"], s => s.DeskMusic, (s, v) => s.DeskMusic = v),
        Switch("Desktop", "Wallpapers that move", s => s.WallMoves, (s, v) => s.WallMoves = v),
        new("Desktop", "Its screen", null, s => s.DeskOn, (s, v) => s.DeskOn = v) { Changing = () => ScreenWords },

        new("Fonts", "Font", Text.Families, s => s.Font, (s, v) => s.Font = v) { Fonts = 0 },
        new("Fonts", "Hours", ["Like Windows", "12", "24"], s => s.Hours, (s, v) => s.Hours = v),
        new("Fonts", "Seconds", ["Off", "Home page", "Always"], s => s.Seconds, (s, v) => s.Seconds = v),
        Switch("Fonts", "Closed notch in your color", s => s.ClockColour, (s, v) => s.ClockColour = v),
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

        new("Pages", "Opens on", ["Home", "Last page", "Copy bar", "Shelf", "Timer", "Calendar", "Note", "Search", "Weather", "Music"], s => s.OpensOn, (s, v) => s.OpensOn = v),
        Switch("Pages", "Music", s => s.Music, (s, v) => s.Music = v),
        Switch("Pages", "Lyrics while a song plays", s => s.Lyrics, (s, v) => s.Lyrics = v),
        Switch("Pages", "Search for apps and files", s => s.Search, (s, v) => s.Search = v),
        Switch("Pages", "Weather on the home page", s => s.HomeWeather, (s, v) => s.HomeWeather = v),
        Switch("Pages", "Music page", s => s.MusicPage, (s, v) => s.MusicPage = v),
        Switch("Pages", "Weather page", s => s.WeatherPage, (s, v) => s.WeatherPage = v),
        new("Pages", "Weather for", null, _ => 0, (_, _) => { }) { Typed = true },
        new("Pages", "Temperature", ["°C", "°F"], s => s.Fahrenheit ? 1 : 0, (s, v) => s.Fahrenheit = v == 1),
        Switch("Pop-ups", "Email cards", s => s.MailCards, (s, v) => s.MailCards = v),
        new("Pop-ups", "Your inbox", null, _ => 0, (_, _) => { }) { Paste = Do.Mail },
        new("", "Google Calendar", null, _ => 0, (_, _) => { }) { Paste = Do.Agenda },
        Switch("Pages", "Copy bar", s => s.CopyBar, (s, v) => s.CopyBar = v),
        Switch("Pages", "Copy bar pastes when you click", s => s.PasteOnClick, (s, v) => s.PasteOnClick = v),
        Switch("Pages", "File shelf", s => s.Shelf, (s, v) => s.Shelf = v),
        Switch("Pages", "Zip, shrink or convert what you drop", s => s.DropTools, (s, v) => s.DropTools = v),
        Switch("Pages", "Timer, stopwatch and reminders", s => s.Timer, (s, v) => s.Timer = v),
        Switch("Pages", "Focus: no pop-ups while it runs", s => s.Focus, (s, v) => (s.Focus, s.FocusLent) = (v, false)),
        Switch("Pages", "Calendar", s => s.Calendar, (s, v) => s.Calendar = v),
        Switch("Pages", "Note", s => s.Note, (s, v) => s.Note = v),
        Switch("Pages", "Snippets", s => s.Snippets, (s, v) => s.Snippets = v),
        Switch("Pages", "Quick controls", s => s.Quick, (s, v) => s.Quick = v),
        Switch("Pages", "Discord in the controls", s => s.Discord, (s, v) => s.Discord = v),
        Switch("Pages", "Discord call beside the notch", s => s.DiscordCall, (s, v) => s.DiscordCall = v),
        Switch("Pages", "Tools page", s => s.ToolsPage, (s, v) => s.ToolsPage = v),
        Switch("Pages", "To-do and timers on Home", s => s.HomeQuick, (s, v) => s.HomeQuick = v),

        // Said right here what it does with Windows' own, and how to get that back.
        Switch("Dock", "Dock instead of the taskbar", s => s.Dock, (s, v) => s.Dock = v),
        new("Dock", "Hides Windows' taskbar while it's on. Ctrl+Alt+D brings it back.", null, _ => 0, (_, _) => { }) { Words = true },
        new("Dock", "Design", DockShape.Names, s => s.DockStyle, (s, v) => (s.DockStyle, s.Dock) = (v, true)) { Pictured = true },
        new("Dock", "Side", ["Bottom", "Left", "Right"], s => s.DockSide, (s, v) => s.DockSide = v),
        new("Dock", "Size of the dock", null, s => s.DockSize, (s, v) => s.DockSize = v) { Slide = (60, 160) },
        new("Dock", "Show the dock", ["Always", "On hover"], s => s.DockHides ? 1 : 0, (s, v) => s.DockHides = v == 1),

        Switch("Dock", "Icons grow under the pointer", s => s.DockGrows, (s, v) => s.DockGrows = v),
        new("Dock", "Screen of the dock", null, s => s.DockOn, (s, v) => s.DockOn = v) { Changing = () => ScreenWords },

        .. Edition.Ai ? OfAi : [],

        Switch("Voice", "Voice commands", s => s.Commands, (s, v) => s.Commands = v),
        new("Voice", "Shortcut to speak", TalkKeys, s => s.TalkKey, (s, v) => s.TalkKey = v),

        .. Edition.Face ? [Switch("Pop-ups", "Face unlock animation", s => s.FaceAnimation, (s, v) => s.FaceAnimation = v)] : Array.Empty<Row>(),
        new("Pop-ups", "Sound of notifications", Tones, s => s.Tone, (s, v) => s.Tone = v) { Order = [0, 1, 2, ChimeTone, WindowsTone, NoTone] },
        new("Pop-ups", "Volume of notifications", null, s => s.ToneVolume, (s, v) => s.ToneVolume = v) { Slide = (0, 100) },
        Switch("Pop-ups", "Volume", s => s.VolumePopup, (s, v) => s.VolumePopup = v),
        new("Pop-ups", "Volume and brightness", ["In the notch", "Left edge", "Right edge"], s => s.LevelBar, (s, v) => s.LevelBar = v),
        Switch("Pop-ups", "Bluetooth devices", s => s.GadgetPopup, (s, v) => s.GadgetPopup = v),
        Switch("Pop-ups", "Notifications of other apps", s => s.Alerts, (s, v) => s.Alerts = v),
        Switch("Pop-ups", "Only in the notch", s => s.Alerts && s.OnlyHere, (s, v) => (s.OnlyHere, s.OnlyClaude, s.Alerts) = (v, s.OnlyClaude && !v, s.Alerts || v)),
        Switch("Pop-ups", "Color of the app", s => s.AppColour, (s, v) => s.AppColour = v),
        Switch("Pop-ups", "Show what notifications say", s => s.AlertText, (s, v) => s.AlertText = v),
        Switch("Pop-ups", "Calendar, 30 minutes before", s => s.MeetingPopup, (s, v) => s.MeetingPopup = v),
        Switch("Pop-ups", "Finished downloads", s => s.DownloadPopup, (s, v) => s.DownloadPopup = v),
        Switch("Pop-ups", "Rain on its way", s => s.RainPopup, (s, v) => s.RainPopup = v),
        Switch("Pop-ups", "Sunrise and sunset", s => s.SunrisePopup || s.SunsetPopup, (s, v) => (s.SunrisePopup, s.SunsetPopup) = (v, v)),
        Switch("Pop-ups", "Name of a new song", s => s.SongNames, (s, v) => s.SongNames = v),
        Switch("Pop-ups", "Caps Lock and Num Lock", s => s.LockKeys, (s, v) => s.LockKeys = v),

        new("General", "Open it by", ["Pointing", "Clicking"], s => s.OpenOnHover ? 0 : 1, (s, v) => s.OpenOnHover = v == 0),
        new("General", "Place", ["Middle", "Left", "Right"], s => s.Place, (s, v) => s.Place = v),
        new("General", "Screen", ["Main", "Second", "All", "Follow pointer"], s => Math.Max(0, Array.IndexOf(Screens, s.Screen)), (s, v) => s.Screen = Screens[v]),
        Switch("General", "Start with Windows", s => s.StartWithWindows, (s, v) => s.StartWithWindows = v),
        Switch("General", "Icon by the clock", s => s.Tray, (s, v) => s.Tray = v),
        Switch("General", "Look for new versions", s => s.Updates, (s, v) => s.Updates = v),
        new("General", "Permissions", null, _ => 0, (_, _) => { }) { Paste = Do.Permit },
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
            s.DockItems ??= [];
            s.HereName ??= "";
            s.Used ??= [];
            s.LastLimits ??= [];
            s.Reminders ??= [];
            s.Renew();
            s.Plainly();
            s.FocusBack(); // no timer outlives a restart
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
