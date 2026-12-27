using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>How the clock on the desktop is put together, apart from its style and color.</summary>
public sealed record ClockExtras(bool Name = true, bool Date = true, bool Time = true, int Font = 0, int DateInk = 0, int DateSize = 100, int Shadow = 1, int Solid = 100, int Behind = 0, int City = 1);

// Everything on the desktop that can be changed beyond what there was: the clock, the wallpaper, and following it.
public sealed partial class Settings
{
    public bool DeskName { get; set; } = true;
    public bool DeskDate { get; set; } = true;
    public bool DeskTime { get; set; } = true;
    /// <summary>0 its own, or one of Text.Families after that.</summary>
    public int DeskFont { get; set; }
    public int DeskDateInk { get; set; }        // like the clock, white, black, the accent
    public int DeskDateSize { get; set; } = 100; // in percent
    public int DeskShadow { get; set; } = 1;    // off, soft, strong
    public int DeskSolid { get; set; } = 100;   // in percent
    public int DeskBehind { get; set; }         // nothing, dark, light
    public int DeskCity { get; set; } = 1;      // one of DeskClock.Places
    [System.Text.Json.Serialization.JsonIgnore]
    public ClockExtras DeskExtras => new(DeskName, DeskDate, DeskTime, DeskFont, DeskDateInk, DeskDateSize, DeskShadow, DeskSolid, DeskBehind, DeskCity);
    public void TakeExtras(ClockExtras x) => (DeskName, DeskDate, DeskTime, DeskFont, DeskDateInk, DeskDateSize, DeskShadow, DeskSolid, DeskBehind, DeskCity) = (x.Name, x.Date, x.Time, x.Font, x.DateInk, x.DateSize, x.Shadow, x.Solid, x.Behind, x.City);

    // ---- the wallpaper ----

    public int WallDim { get; set; }            // in percent
    public int WallBlur { get; set; }
    public int WallVivid { get; set; } = 100;   // how strong its colors are, in percent
    /// <summary>What the picture that hangs was made with, so that it's made anew when that changes.</summary>
    public string WallMade { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore]
    public string WallAdjusted => (WallDim, WallBlur, WallVivid) == (0, 0, 100) ? "" : $"{WallDim}-{WallBlur}-{WallVivid}";
    public int MoveStrength { get; set; } = 100; // in percent
    public int MoveSpeed { get; set; } = 100;

    /// <summary>What a button does under the pointer: only lights up, grows, grows more.</summary>
    public int Pointing { get; set; } = 1;

    // ---- following the wallpaper ----

    public bool Matches { get; set; }
    /// <summary>What it looked like before it followed, to go back to.</summary>
    public int[] MatchBefore { get; set; } = [];
    public string MatchedTo { get; set; } = "";

    public void Match(bool on)
    {
        if (on == Matches) return;
        Matches = on;
        if (on) { MatchBefore = [Surface, Gradient, Corners, Font, Pointing, Accent, Own]; MatchedTo = ""; FollowMatch(); }
        else if (MatchBefore is [var surface, var gradient, var corners, var font, var pointing, var accent, var own])
            (Surface, Gradient, Corners, Font, Pointing, Accent, Own, MatchBefore) = (surface, gradient, corners, font, pointing, accent, own, []);
    }

    /// <summary>Takes its surface, corners, font, hover and color from the wallpaper. True when something changed.</summary>
    public bool FollowMatch()
    {
        if (!Matches) return false;
        var to = Wall + " " + string.Join(',', WallTones);
        if (to == MatchedTo) return false;
        MatchedTo = to;
        string kind = Wallpapers.Find(Wall) is >= 0 and var i ? Wallpapers.Kinds[Wallpapers.All[i].Kind] : "";
        if (kind == "Live") kind = Wall.Split('-')[0] switch { "calm" => "Calm", "space" => "Space", "cars" => "Cars", _ => "Anime" };
        (Surface, Corners, Font, Pointing) = kind switch
        {
            "Anime" => (3, 100, 1, 2),
            "Calm" => (2, 80, 3, 0),
            "Space" => (4, 80, 2, 1),
            "Cars" => (1, 36, 5, 1),
            "Gradients" => (4, 80, 0, 1),
            _ => (4, Corners, Font, Pointing)
        };
        if (Surface == 4) Gradient = Surfaces.WallGradient;
        if (Accented(WallTones) is { } color) (Accent, Own) = (Look.Own, color);
        return true;
    }

    /// <summary>The strongest of the picture's colors, made light enough to be read on black. Null for a grey picture.</summary>
    static int? Accented(int[] tones)
    {
        var best = tones.Select(t => { new SKColor(0xFF000000 | (uint)t).ToHsv(out var h, out var s, out var v); return (h, s, v); }).OrderByDescending(t => t.s * (0.35f + t.v / 100)).FirstOrDefault();
        if (best.s < 12) return null;
        var made = SKColor.FromHsv(best.h, Math.Clamp(best.s, 45, 85), Math.Max(best.v, 92));
        return made.Red << 16 | made.Green << 8 | made.Blue;
    }

    static Row Range(string group, string label, int from, int to, Func<Settings, int> get, Action<Settings, int> set) => new(group, label, null, get, set) { Slide = (from, to) };

    static IEnumerable<Row> CustomRows =>
    [
        Switch("Desktop", "Show the day", s => s.DeskName, (s, v) => s.DeskName = v),
        Switch("Desktop", "Show the date", s => s.DeskDate, (s, v) => s.DeskDate = v),
        Switch("Desktop", "Show the time", s => s.DeskTime, (s, v) => s.DeskTime = v),
        new("Desktop", "Second city", [.. DeskClock.Places.Select(p => p.Name)], s => s.DeskCity, (s, v) => s.DeskCity = v),
        new("Desktop", "Color of the date", ["Like the clock", "White", "Black", "Accent"], s => s.DeskDateInk, (s, v) => s.DeskDateInk = v),
        Range("Desktop", "Size of the date", 60, 160, s => s.DeskDateSize, (s, v) => s.DeskDateSize = v),
        new("Desktop", "Its shadow", ["Off", "Soft", "Strong"], s => s.DeskShadow, (s, v) => s.DeskShadow = v),
        Range("Desktop", "How solid it is", 30, 100, s => s.DeskSolid, (s, v) => s.DeskSolid = v),
        new("Desktop", "Behind the clock", ["Nothing", "Dark", "Light"], s => s.DeskBehind, (s, v) => s.DeskBehind = v),
        Switch("Wallpaper", "Match everything to the wallpaper", s => s.Matches, (s, v) => s.Match(v)),
        Range("Wallpaper", "Dim the wallpaper", 0, 60, s => s.WallDim, (s, v) => s.WallDim = v),
        Range("Wallpaper", "Blur the wallpaper", 0, 40, s => s.WallBlur, (s, v) => s.WallBlur = v),
        Range("Wallpaper", "Color strength", 0, 150, s => s.WallVivid, (s, v) => s.WallVivid = v),
        Range("Wallpaper", "How much moves", 40, 160, s => s.MoveStrength, (s, v) => s.MoveStrength = v),
        Range("Wallpaper", "How fast it moves", 40, 160, s => s.MoveSpeed, (s, v) => s.MoveSpeed = v),
        new("Look", "Buttons under the pointer", ["Light up", "Grow", "Grow more"], s => s.Pointing, (s, v) => s.Pointing = v),
    ];
}
