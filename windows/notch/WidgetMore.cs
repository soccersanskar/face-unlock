using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>A town of the world clock, with its name in the two lists of time zones that a PC may have.</summary>
public sealed record WorldTown(string Name, string Zone, string Windows);

/// <summary>How busy the PC was in the last two minutes, for the lines of a widget. It's only filled while somebody can see them.</summary>
public sealed class PcPast
{
    public const int Most = 40;
    readonly float[][] _all = [new float[Most], new float[Most], new float[Most]];
    int _next;
    public int Count { get; private set; }
    /// <summary>How many there have been altogether.</summary>
    public int Taken { get; private set; }
    /// <summary>Bytes in a second that come in and go out. Null while it isn't known.</summary>
    public (double Down, double Up)? Net { get; set; }

    /// <summary>From 0 to 1 each. What isn't known is less than 0.</summary>
    public void Add(double cpu, double? gpu, double memory)
    {
        (_all[0][_next], _all[1][_next], _all[2][_next]) = ((float)cpu, (float)(gpu ?? -1), (float)memory);
        _next = (_next + 1) % Most;
        Count = Math.Min(Most, Count + 1);
        Taken++;
    }
    public void Clear() => (Count, Net) = (0, null);
    /// <summary>One of them, 0 being the oldest.</summary>
    public float At(int which, int i) => _all[which][(_next - Count + i + 2 * Most) % Most];
}

/// <summary>The widgets that came with 4.0's second half: the week, other towns, the PC over time, the sun, a countdown, lyrics, a record player and the date.</summary>
public sealed partial class NotchView
{
    /// <summary>One that has nothing behind it, no plate, no glass and no shadow of a plate.</summary>
    public static bool WidgetBare(string kind) => kind == "bigdate";
    /// <summary>One that lets nothing of the wallpaper through, whatever it is made of.</summary>
    public static bool WidgetClear(string kind) => kind is not ("photo" or "bigdate");

    public PcPast PcPast { get; } = new();

    // ---- the towns ----

    public static readonly WorldTown[] WorldTowns =
    [
        new("Honolulu", "Pacific/Honolulu", "Hawaiian Standard Time"), new("Los Angeles", "America/Los_Angeles", "Pacific Standard Time"), new("Denver", "America/Denver", "Mountain Standard Time"),
        new("Chicago", "America/Chicago", "Central Standard Time"), new("Mexico City", "America/Mexico_City", "Central Standard Time (Mexico)"), new("New York", "America/New_York", "Eastern Standard Time"),
        new("Toronto", "America/Toronto", "Eastern Standard Time"), new("São Paulo", "America/Sao_Paulo", "E. South America Standard Time"), new("London", "Europe/London", "GMT Standard Time"),
        new("Lisbon", "Europe/Lisbon", "GMT Standard Time"), new("Paris", "Europe/Paris", "Romance Standard Time"), new("Berlin", "Europe/Berlin", "W. Europe Standard Time"),
        new("Lagos", "Africa/Lagos", "W. Central Africa Standard Time"), new("Cairo", "Africa/Cairo", "Egypt Standard Time"), new("Johannesburg", "Africa/Johannesburg", "South Africa Standard Time"),
        new("Istanbul", "Europe/Istanbul", "Turkey Standard Time"), new("Nairobi", "Africa/Nairobi", "E. Africa Standard Time"), new("Dubai", "Asia/Dubai", "Arabian Standard Time"),
        new("Mumbai", "Asia/Kolkata", "India Standard Time"), new("Bangkok", "Asia/Bangkok", "SE Asia Standard Time"), new("Singapore", "Asia/Singapore", "Singapore Standard Time"),
        new("Hong Kong", "Asia/Hong_Kong", "China Standard Time"), new("Seoul", "Asia/Seoul", "Korea Standard Time"), new("Tokyo", "Asia/Tokyo", "Tokyo Standard Time"),
        new("Sydney", "Australia/Sydney", "AUS Eastern Standard Time"), new("Auckland", "Pacific/Auckland", "New Zealand Standard Time")
    ];
    static readonly string[] UsualTowns = ["New York", "London", "Tokyo"];
    static readonly Dictionary<string, TimeZoneInfo?> _zones = [];

    static TimeZoneInfo? ZoneOf(WorldTown t)
    {
        if (_zones.TryGetValue(t.Name, out var known)) return known;
        return _zones[t.Name] = TimeZoneInfo.TryFindSystemTimeZoneById(t.Zone, out var a) ? a : TimeZoneInfo.TryFindSystemTimeZoneById(t.Windows, out var b) ? b : null;
    }

    /// <summary>The towns a world clock shows, at most three and never none.</summary>
    public static List<WorldTown> TownsOf(string more)
    {
        var all = more.Split('|').Select(n => WorldTowns.FirstOrDefault(t => t.Name == n)).OfType<WorldTown>().Distinct().Take(3).ToList();
        return all.Count > 0 ? all : [.. UsualTowns.Select(n => WorldTowns.First(t => t.Name == n))];
    }

    /// <summary>Ticks a town or takes its tick away. A fourth one takes the place of the first, and the last one stays.</summary>
    public static string TickTown(string more, int which)
    {
        var all = TownsOf(more);
        var town = WorldTowns[which];
        if (all.Contains(town)) { if (all.Count > 1) all.Remove(town); }
        else { if (all.Count == 3) all.RemoveAt(0); all.Add(town); }
        return string.Join('|', all.Select(t => t.Name));
    }

    /// <summary>What a town's clock shows: its time, how far it is from here, and whether it's light there.</summary>
    static (DateTime At, string Off, string Day, bool Light) TimeIn(WorldTown t, DateTime now)
    {
        var utc = now.ToUniversalTime();
        var off = ZoneOf(t)?.GetUtcOffset(utc) ?? TimeSpan.Zero;
        var at = DateTime.SpecifyKind(utc + off, DateTimeKind.Unspecified);
        var apart = at - now;
        int minutes = (int)Math.Round(apart.TotalMinutes), whole = Math.Abs(minutes) / 60, rest = Math.Abs(minutes) % 60;
        string far = minutes == 0 ? "Same time" : (minutes > 0 ? "+" : "\u2212") + whole + (rest == 0 ? "" : $":{rest:00}") + " h";
        return (at, far, at.Date > now.Date ? "Tomorrow" : at.Date < now.Date ? "Yesterday" : "", at.Hour is >= 6 and < 18);
    }

    // ---- the day it counts down to ----

    /// <summary>The day and its name. Without any, the next New Year.</summary>
    public static (DateOnly Day, string Name) CountdownOf(string more, DateTime now)
    {
        int bar = more.IndexOf('|');
        if (bar > 0 && DateOnly.TryParseExact(more[..bar], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return (day, more[(bar + 1)..]);
        return (new(now.Month == 1 && now.Day == 1 ? now.Year : Math.Min(9999, now.Year + 1), 1, 1), "New Year");
    }

    static readonly string[] _dayWays = ["yyyy-M-d", "yyyy/M/d", "yyyy.M.d", "d.M.yyyy", "d.M.yy"];
    static readonly string[] _wordWays = ["MMMM d yyyy", "MMM d yyyy", "d MMMM yyyy", "d MMM yyyy"], _wordWaysOpen = ["MMMM d", "MMM d", "d MMMM", "d MMM"];

    /// <summary>
    /// Understands a day and a name in any order, such as "Trip, June 12", "2027-06-12 Exams" or "holidays in 10 days". A day without a year is the
    /// next one of that kind.
    /// </summary>
    /// <param name="more">What the widget keeps.</param>
    public static bool TryCountdown(string typed, DateTime now, out string more)
    {
        more = "";
        var words = typed.Replace('|', ' ').ReplaceLineEndings(" ").Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        // The longest run of words that is a day. Everything else is its name.
        for (int n = Math.Min(4, words.Count); n >= 1; n--)
            for (int i = words.Count - n; i >= 0; i--)
            {
                if (DayOf(string.Join(' ', words.GetRange(i, n)), now) is not { } day) continue;
                var name = string.Join(' ', words.Take(i)).TrimEnd(' ', ',', ';', ':', '-', '\u2013', '\u2014');
                foreach (var little in new[] { " on", " is", " at", " am" }) if (name.EndsWith(little, StringComparison.OrdinalIgnoreCase)) name = name[..^little.Length];
                var after = string.Join(' ', words.Skip(i + n)).TrimStart(' ', ',', ';', ':', '-', '\u2013', '\u2014');
                name = (name + " " + after).Trim();
                if (name.Length > 40) name = name[..40].Trim();
                more = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "|" + name;
                return true;
            }
        return false;
    }

    static DateOnly? DayOf(string text, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        text = text.Trim(' ', ',', ';', ':', '(', ')').ToLowerInvariant();
        if (text == "tomorrow") return today.AddDays(1);
        if (text == "today") return today;
        var words = text.Split(' ');
        if (words is ["in", var many, var what] && int.TryParse(many, NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count <= 9999)
            return what.TrimEnd('s') switch { "day" => today.AddDays(count), "week" => count < 2000 ? today.AddDays(7 * count) : null, "month" => count < 1200 ? today.AddMonths(count) : null, "year" => count < 500 ? today.AddYears(count) : null, _ => null };
        // "12th" is 12, and a comma in a date says nothing.
        text = string.Join(' ', words.Select(w => w.Trim(',')).Select(w => w.Length > 2 && char.IsAsciiDigit(w[0]) && w[^2..] is "st" or "nd" or "rd" or "th" ? w[..^2] : w).Where(w => w is not ("of" or "the")));
        foreach (var how in new[] { CultureInfo.CurrentCulture, CultureInfo.GetCultureInfo("en-US") })
        {
            bool dayFirst = how.DateTimeFormat.ShortDatePattern is var p && p.IndexOf('d') < p.IndexOf('M');
            string[] full = [.. _dayWays, .. _wordWays, .. dayFirst ? ["d/M/yyyy", "d/M/yy", "d-M-yyyy"] : new[] { "M/d/yyyy", "M/d/yy", "M-d-yyyy" }], open = [.. _wordWaysOpen, dayFirst ? "d/M" : "M/d", "d.M.", "d.M"];
            if (DateOnly.TryParseExact(text, full, how, DateTimeStyles.None, out var day) && day.Year is > 1900 and < 9000) return day;
            // A leap year first, so that the 29th of February is one too.
            if (DateOnly.TryParseExact(text + " 2000", [.. open.Select(o => o + " yyyy")], how, DateTimeStyles.None, out var some))
                for (int year = today.Year; year < today.Year + 9; year++)
                    if (some.Day <= DateTime.DaysInMonth(year, some.Month) && new DateOnly(year, some.Month, some.Day) is var next && next >= today) return next;
        }
        return null;
    }

    // ---- the sun ----

    /// <summary>When the sun comes and goes today, by the clock of that place. Null without a place, and no times where it doesn't happen today.</summary>
    (DateTime? Up, DateTime? Down, DateTime Now, bool Light)? SunNow(DateTime now)
    {
        if (Settings.Spot is not { } at) return null;
        var utc = now.ToUniversalTime();
        var off = Weather?.Offset ?? now - utc;
        var there = utc + off;
        DateTime? up = null, down = null;
        foreach (var (turn, when) in FaceUnlock.Notch.Sun.Times(at.Lat, at.Lon, DateOnly.FromDateTime(there))) if (turn == SunTurn.Sunrise) up = when + off; else if (turn == SunTurn.Sunset) down = when + off;
        // Without a sunset it is up or down for all of the day. Which of them, the season says.
        bool light = up is { } u && down is { } d ? there >= u && there < d : at.Lat > 0 == there.Month is > 3 and < 10;
        return (up, down, there, light);
    }

    // ---- lyrics ----

    /// <summary>Which line is sung at that moment, and -1 before the first.</summary>
    int SungAt(DateTime now)
    {
        if (Sung is not { Count: > 0 } all || Music is not { } t) return -1;
        double at = t.Seconds(now.ToUniversalTime()) + 0.2;
        int i = -1;
        while (i + 1 < all.Count && all[i + 1].At <= at) i++;
        return i;
    }

    /// <summary>In how many seconds the next line begins. Null while nothing plays or it was the last one.</summary>
    public double? NextLine(DateTime now) => Music is { Playing: true } t && Sung is { Count: > 0 } all && SungAt(now) + 1 is var i && i < all.Count ? Math.Max(0, all[i].At - 0.2 - t.Seconds(now.ToUniversalTime())) : null;

    // ---- when they have to be drawn again ----

    static int WeekOf(DateTime day)
    {
        var c = CultureInfo.CurrentCulture;
        return c.DateTimeFormat.FirstDayOfWeek == DayOfWeek.Monday ? ISOWeek.GetWeekOfYear(day) : c.Calendar.GetWeekOfYear(day, c.DateTimeFormat.CalendarWeekRule, c.DateTimeFormat.FirstDayOfWeek);
    }

    static string Speed(double bytes) => bytes < 1000 ? "0 KB/s" : bytes < 999_500 ? $"{bytes / 1000:0} KB/s" : bytes < 99_950_000 ? $"{bytes / 1_000_000:0.0} MB/s" : $"{bytes / 1_000_000:0} MB/s";

    int? WidgetLooksMore(Widget w, DateTime now)
    {
        switch (w.Kind)
        {
            case "week": { var m = WidgetDays(now).FirstOrDefault(); return HashCode.Combine(now.Date, Settings.Agenda == "", AgendaState, m?.Title, m?.Start, m == null ? "" : EventTime(m, now)); }
            case "worldclock": return HashCode.Combine(now.Date, now.Hour, now.Minute);
            case "performance": return HashCode.Combine(PcPast.Taken, PcPast.Count, PcPast.Net is { } net ? Speed(net.Down) + Speed(net.Up) : "", Load.Memory > 0 && PcPast.Count == 0 ? (int)Math.Round(Load.Cpu * 100) : 0);
            case "sun": return HashCode.Combine(Settings.Spot, Weather?.Offset, now.Date, (int)now.TimeOfDay.TotalMinutes / 4, SunNow(now)?.Light);
            case "countdown": return HashCode.Combine(now.Date);
            case "lyrics": return HashCode.Combine(Music?.Title, Music?.Artist, Music?.Art, Sung, SungAt(now), TownSet);
            case "record": return HashCode.Combine(Music?.Title, Music?.Artist, Music?.Art, Music?.Playing, Music?.CanNext, Music?.CanPrevious);
            case "bigdate": return HashCode.Combine(now.Date, Settings.DateFont);
            case "focus": return HashCode.Combine(Resting, FocusLap.Running, FocusLap.Paused, FocusLap.Length, FocusLap.Active ? Math.Ceiling(FocusLap.Left(now.ToUniversalTime()).TotalSeconds) : 0, Settings.Accent);
            default: return null;
        }
    }

    int? WidgetBonesMore(Widget w, DateTime now)
    {
        switch (w.Kind)
        {
            case "worldclock": { var h = new HashCode(); h.Add(w); foreach (var t in TownsOf(w.More)) { var (_, off, day, light) = TimeIn(t, now); h.Add(off); h.Add(day); h.Add(light); } return h.ToHashCode(); }
            case "performance": return HashCode.Combine(w, PcPast.Count > 1, More.Gpu == null);
            case "countdown": return HashCode.Combine(w, CountdownOf(w.More, now), Math.Sign(CountdownOf(w.More, now).Day.DayNumber - DateOnly.FromDateTime(now).DayNumber));
            case "lyrics": return HashCode.Combine(w, Music?.Title, Music?.Artist, Music?.Art, Sung?.Count);
            case "record": return HashCode.Combine(w, Music?.Title, Music?.Artist, Music?.Art, Music?.CanNext, Music?.CanPrevious);
            case "focus": return HashCode.Combine(w, Resting, FocusLap.Paused, FocusLap.Active);
            default: return null;
        }
    }

    // ---- the focus timer ----

    /// <summary>Work and rest take turns: 25 minutes, then 5.</summary>
    public Countdown FocusLap { get; } = new() { Length = TimeSpan.FromMinutes(WorkFor) };
    public bool Resting { get; private set; }
    const int WorkFor = 25, RestFor = 5;
    int _work = WorkFor, _rest_ = RestFor;

    public void LapStep(int way, DateTime utc) => FocusLap.Add(way * (Resting ? 1 : 5), utc);

    /// <summary>True once, when one of the two has run out. The other one is then set: a break begins by itself, work waits to be started.</summary>
    public bool LapOver(DateTime utc)
    {
        var length = FocusLap.Length;
        if (!FocusLap.Finish(utc)) return false;
        if (Resting) _rest_ = (int)Math.Round(length.TotalMinutes); else _work = (int)Math.Round(length.TotalMinutes);
        Resting = !Resting;
        FocusLap.Length = TimeSpan.FromMinutes(Resting ? _rest_ : _work);
        if (Resting) FocusLap.Start(utc);
        return true;
    }

    sealed partial class WidgetPen
    {
        void Focus()
        {
            var t = v.FocusLap;
            var left = t.Left(now.ToUniversalTime());
            double part = t.Active ? left / t.Length : 1;
            var tone = v.Resting ? Green : v.Settings.Accent == 0 ? Low_ : v.Picked;
            float r = Small ? 42 : Flat ? 42 : 52, cx = Small ? W / 2 : 20 + r + 2, cy = Small ? 60 : H / 2;
            using (var rail = Line(White, 0.16, 6)) g.DrawCircle(cx, cy, r, rail);
            using (var arc = Line(tone, t.Paused ? 0.5 : 1, 6)) if (part > 0.0005) g.DrawArc(SKRect.Create(cx - r, cy - r, 2 * r, 2 * r), -90, 360 * (float)Math.Min(part, 0.99999), false, arc);
            var time = $"{(int)Math.Ceiling(left.TotalSeconds) / 60}:{(int)Math.Ceiling(left.TotalSeconds) % 60:00}";
            float size = Fit(time, Small ? 22 : Flat ? 22 : 26, 2 * r - 18, Semi);
            MiddleNumber("lap", time, cx, cy + size * 0.3635f, size);
            var name = v.Resting ? "Break" : "Focus";
            float mid = Small ? W / 2 : (cx + r + W) / 2, y = Small ? H - 36 : Flat ? H - 46 : H - 50;
            if (!Small)
            {
                float x = cx + r + 18, room = W - x - 14;
                Words(name, mid - Math.Min(v_Width(name, 15), room) / 2, Base(Flat ? 24 : 34, 19, 15), 15, 1, Semi, room);
                var more = t.Running ? v.Resting ? "Rest your eyes" : "Counting down" : t.Paused ? "Paused" : v.Resting ? "5 minutes off" : "25 on, then 5 off";
                Words(more, mid - Math.Min(Text.Width(more, 12, Plain), room) / 2, Base(Flat ? 44 : 56, 16, 12), 12, _dim, Plain, room);
            }
            float gap = Small ? 46 : 52;
            Round(mid - gap, y, 16, Do.LapLess, "minus", false);
            Round(mid, y, Small ? 19 : 21, Do.LapGo, "go", true);
            Round(mid + gap, y, 16, Do.LapMore, "plus", false);

            static float v_Width(string text, float at) => Text.Width(text, at, Semi);
            void Round(float x, float at, float wide, Do what, string sign, bool main)
            {
                g.Save();
                g.Scale(Grown(what), Grown(what), x, at);
                using (var back = Ink(main ? tone : White, main ? 0.95 : 0.14 + 0.1 * Hover(what))) g.DrawCircle(x, at, wide, back);
                var ink = main ? new SKColor(28, 30, 36) : White;
                if (sign is "minus" or "plus")
                {
                    using var line = Line(ink, 1, 2);
                    g.DrawLine(x - 5.5f, at, x + 5.5f, at, line);
                    if (sign == "plus") g.DrawLine(x, at - 5.5f, x, at + 5.5f, line);
                }
                else
                {
                    g.Translate(x, at);
                    g.Scale(wide / 30);
                    PlayOrPause(g, touch?.Hand.Spring("lap plays", t.Running ? 1 : 0, Signs).X ?? (t.Running ? 1 : 0), ink, 1);
                }
                g.Restore();
                Can(SKRect.Create(x - wide - 3, at - wide - 3, 2 * wide + 6, 2 * wide + 6), what);
            }
        }
    }

    /// <summary>The tone arm takes its time.</summary>
    static readonly (double K, double C) Arm = (46, 12.4);
    /// <summary>One line of a song makes way for the next.</summary>
    static readonly (double K, double C) Verse = (150, 24);

    sealed partial class WidgetPen
    {
        static readonly SKColor Blue = new(109, 179, 255), Violet = new(177, 151, 255), Leaf = new(111, 227, 154), Dawn_ = new(255, 196, 92), Dusk_ = new(255, 132, 92);

        static string Title(string text) => Culture.TextInfo.ToTitleCase(text);

        // ---- this week ----

        void Strip(float x, float top, float wide, float high)
        {
            int start = (int)Culture.DateTimeFormat.FirstDayOfWeek, today = ((int)now.DayOfWeek - start + 7) % 7;
            float column = wide / 7;
            for (int i = 0; i < 7; i++)
            {
                var day = now.Date.AddDays(i - today);
                var name = Culture.DateTimeFormat.ShortestDayNames[(int)day.DayOfWeek];
                if (name.Length > 2 || Culture.TwoLetterISOLanguageName == "en") name = name[..1];
                float cx = x + column * (i + 0.5f), half = Math.Min(column - 1, 30) / 2;
                bool here = i == today, off = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
                if (here) v.Lit(g, new SKRect(cx - half, top, cx + half, top + high), Math.Min(half, 13), PinkLit, 1);
                Middle(name, cx, Base(top + high * 0.1f, high * 0.36f, 10.5f), 10.5f, here ? 0.92 : _dim, here ? Semi : Plain);
                Middle(day.Day.ToString(Culture), cx, Base(top + high * 0.5f, high * 0.38f, 13), 13, here ? 1 : off ? _dim : 0.94, Semi);
            }
        }

        void Week()
        {
            All(Do.Page, (int)Page.Calendar);
            string day = Title(now.ToString("dddd", Culture)), number = now.Day.ToString(Culture), month = Title(now.ToString("MMMM", Culture)), week = "Week " + WeekOf(now);
            if (Small)
            {
                Words(day, Side, Base(17, 17, 13), 13, 1, Semi, W - 2 * Side + 4, Pink);
                Words(number, Side - 2, Base(38, 54, 50), 50, 1, Semi);
                float beside = Side + Text.Width(number, 50, Semi) + 8;
                if (Text.Width(month, 12.5f, Semi) > W - 14 - beside) month = Title(now.ToString("MMM", Culture));
                Words(month, beside, Base(48, 17, 12.5f), 12.5f, 1, Semi, W - 14 - beside);
                Words(week, beside, Base(65, 15, 11.5f), 11.5f, _dim, Plain, W - 14 - beside);
                Strip(11, 110, W - 22, 48);
                return;
            }
            var next = v.WidgetDays(now).FirstOrDefault();
            bool has = v.Settings.Agenda != "" && v.AgendaState != SignedOut;
            string title = next?.Title ?? (has ? "Nothing coming up" : "Your events"), when = next != null ? EventTime(next, now) : has ? "" : "Click to connect";
            if (Flat)
            {
                Words(day, Side, Base(17, 17, 13), 13, 1, Semi, 92, Pink);
                Words(number, Side - 2, Base(35, 50, 46), 46, 1, Semi);
                Words(week, Side, Base(93, 15, 11.5f), 11.5f, _dim, Plain, 92);
                Strip(118, 16, W - 118 - 13, 46);
                Event(124, 78, W - Side - 124);
                return;
            }
            Words(number, Side - 2, Base(12, 50, 46), 46, 1, Semi);
            float right = Side + Text.Width(number, 46, Semi) + 10;
            Words(day, right, Base(20, 17, 14), 14, 1, Semi, 200, Pink);
            Words(month, right, Base(38, 16, 12), 12, _dim, Plain, 150);
            Right(week, W - Side, Base(20, 17, 12.5f), 12.5f, _dim, Semi);
            Strip(13, 66, W - 26, 46);
            Event(Side, 121, W - 2 * Side, true);

            void Event(float x, float y, float room, bool line = false)
            {
                using (var bar = Ink(DayHues[0], next != null ? 1 : 0.4)) g.DrawRoundRect(SKRect.Create(x, y + 1, 4, line ? 18 : 32), 2, 2, bar);
                x += 13; room -= 13;
                if (!line) { Words(title, x, Base(y, 17, 13), 13, 1, Semi, room); Words(when, x, Base(y + 18, 15, 11.5f), 11.5f, _dim, Plain, room); return; }
                float end = Math.Min(room * 0.6f, Text.Width(when, 11.5f, Plain));
                Right(when, x + room, Base(y + 1, 18, 11.5f), 11.5f, _dim, Plain, end);
                Words(title, x, Base(y + 1, 18, 13), 13, 1, Semi, room - end - (when == "" ? 0 : 12));
            }
        }

        // ---- other towns ----

        void Towns()
        {
            var all = TownsOf(w.More);
            int n = all.Count;
            if (Small)
            {
                float pitch = n == 3 ? 47 : 56, top = (H - n * pitch) / 2 + 3;
                for (int i = 0; i < n; i++)
                {
                    var (at, off, day, light) = TimeIn(all[i], now);
                    float y = top + i * pitch;
                    var time = Times.Digits(at);
                    float size = n == 3 ? 20 : 23, wide = Text.Width(time, size, Semi);
                    Words(all[i].Name, Side - 2, Base(y, 17, 12.5f), 12.5f, 1, Semi, W - 2 * Side - wide);
                    Words(off, Side - 2, Base(y + 18, 15, 11), 11, _dim, Plain, 74);
                    RightNumber("town " + i, time, W - Side + 2, Base(y - 2, 24, size), size);
                    NotchView.Icon(g, light ? "sun" : "moon", W - Side - 5, y + 27, 12, light ? Yellow : Violet, 1);
                    if (i > 0) using (var line = Ink(White, 0.1)) g.DrawRect(SKRect.Create(Side - 2, y - pitch * 0.14f, W - 2 * Side + 4, 0.75f), line);
                }
                return;
            }
            float column = (W - 24) / n;
            for (int i = 0; i < n; i++)
            {
                var (at, off, day, light) = TimeIn(all[i], now);
                float x = 12 + column * (i + 0.5f), room = column - 12;
                var time = Times.Digits(at);
                string under = day == "" ? off : n < 3 || Text.Width(off + ", " + day, 11, Plain) < room ? off + ", " + char.ToLower(day[0], Culture) + day[1..] : off;
                if (Flat)
                {
                    float size = Fit(time, 28, room - 4, Semi);
                    NotchView.Icon(g, light ? "sun" : "moon", x, 28, 15, light ? Yellow : Violet, 1);
                    MiddleNumber("town " + i, time, x, 48 + size * 0.86f - 4, size);
                    Middle(all[i].Name, x, Base(77, 17, 12.5f), 12.5f, 1, Semi, room);
                    Middle(under, x, Base(94, 15, 11), 11, _dim, Plain, room);
                    if (i > 0) using (var line = Ink(White, 0.12)) g.DrawRect(SKRect.Create(12 + column * i, 28, 0.75f, H - 56), line);
                    continue;
                }
                Face_(x, 48, 30, at, light, i);
                Middle(all[i].Name, x, Base(86, 17, 13), 13, 1, Semi, room);
                MiddleNumber_("town " + i, time, x, Base(104, 16, 12.5f), 12.5f);
                Middle(under, x, Base(122, 15, 11), 11, _dim, Plain, room);
            }
        }
        void MiddleNumber_(string key, string text, float x, float baseline, float size) => Number(key, text, x - Text.Width(text, size, Plain) / 2, baseline, size, 0.94, Plain);

        /// <summary>A small clock: white where it's day, and dark where it's night.</summary>
        void Face_(float x, float y, float r, DateTime at, bool light, int which)
        {
            var (face, ink) = light ? (new SKColor(248, 248, 250), new SKColor(24, 24, 28)) : (new SKColor(36, 36, 44), White);
            using (var back = Ink(face, light ? 0.97 : 0.92)) g.DrawCircle(x, y, r, back);
            using (var rim = Line(White, light ? 0 : 0.26, 1)) if (!light) g.DrawCircle(x, y, r - 0.5f, rim);
            for (int i = 0; i < 12; i++)
            {
                double turn = i * Math.PI / 6;
                float outer = r - 3.6f, inner = outer - (i % 3 == 0 ? 4.4f : 2.4f), sin = (float)Math.Sin(turn), cos = (float)Math.Cos(turn);
                using var tick = Line(ink, i % 3 == 0 ? 0.85 : 0.38, i % 3 == 0 ? 1.6 : 1.1);
                g.DrawLine(x + inner * sin, y - inner * cos, x + outer * sin, y - outer * cos, tick);
            }
            double minutes = at.Hour * 60 + at.Minute, seen = touch == null ? minutes : touch.Hand.Spring("hands " + which, minutes, Signs, 0.02).X;
            Hand_(seen / 720 * 360, r * 0.5f, 2.9f, ink);
            Hand_(seen / 60 * 360, r * 0.74f, 2, ink);
            using var hub = Ink(Low_, 1);
            g.DrawCircle(x, y, 2.3f, hub);

            void Hand_(double degrees, float length, float thick, SKColor colour)
            {
                double turn = degrees * Math.PI / 180;
                using var line = Line(colour, 1, thick);
                g.DrawLine(x, y, x + length * (float)Math.Sin(turn), y - length * (float)Math.Cos(turn), line);
            }
        }

        // ---- the PC over time ----

        /// <summary>What it was like, as a line with its colour fading away below it.</summary>
        void Trace(int which, SKRect at, SKColor colour)
        {
            var past = v.PcPast;
            using (var floor = Ink(White, 0.12)) g.DrawRect(SKRect.Create(at.Left, at.Bottom - 0.5f, at.Width, 0.75f), floor);
            int n = past.Count;
            // In a preview nothing has been read yet. It shows what kind of thing it is, only paler.
            bool made = n < 2 && touch == null;
            if (n < 2 && !made) return;
            if (made) n = 28;
            float step = at.Width / (PcPast.Most - 1);
            if (made) step = at.Width / (n - 1);
            // The newest one is at the right. As one comes, all of them glide along by its width.
            float slid = made || touch == null ? 0 : (float)Math.Clamp(past.Taken - touch.Hand.Spring("slides", past.Taken, Signs, 0.01).X, 0, 1.2) * step;
            float Y(int i) => at.Bottom - 1.5f - (at.Height - 3) * (made ? (float)(0.42 + 0.2 * Math.Sin(i * (0.5 + 0.14 * which) + which * 2) + 0.12 * Math.Sin(i * 1.3 + which)) : Math.Clamp(past.At(which, i), 0, 1));
            float X(int i) => at.Right - (n - 1 - i) * step + slid;
            if (!made && past.At(which, n - 1) < 0) return;
            using var line = new SKPath();
            int first = 0;
            while (!made && first < n - 1 && past.At(which, first) < 0) first++;
            line.MoveTo(X(first), Y(first));
            for (int i = first; i < n - 1; i++) { float half = (X(i) + X(i + 1)) / 2; line.CubicTo(half, Y(i), half, Y(i + 1), X(i + 1), Y(i + 1)); }
            g.Save();
            g.ClipRect(new SKRect(at.Left - 1, at.Top - 2, at.Right + 1, at.Bottom + 1));
            using (var under = new SKPath(line))
            {
                under.LineTo(X(n - 1), at.Bottom); under.LineTo(X(first), at.Bottom); under.Close();
                using var fill = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new(0, at.Top), new(0, at.Bottom), [colour.WithAlpha((byte)(made ? 44 : 92)), colour.WithAlpha(0)], SKShaderTileMode.Clamp) };
                g.DrawPath(under, fill);
            }
            using (var ink = Line(colour, made ? 0.6 : 1, 1.8)) g.DrawPath(line, ink);
            g.Restore();
        }

        void Busy()
        {
            All(Do.Page, (int)Page.Quick);
            bool read = v.Load.Memory > 0;
            (string Name, double? Part, SKColor Colour)[] all = [("Processor", read ? v.Load.Cpu : null, Blue), ("Graphics", v.More.Gpu, Leaf), ("Memory", read ? v.Load.Memory : null, Violet)];
            static string Of(double? part) => part is { } x ? $"{Math.Round(x * 100):0}%" : "–";
            if (Small)
            {
                for (int i = 0; i < 3; i++)
                {
                    float y = 16 + i * 49;
                    Words(all[i].Name, Side - 2, Base(y, 16, 12), 12, _dim + 0.1, Plain, 80);
                    RightNumber("busy " + i, Of(all[i].Part), W - Side + 2, Base(y, 16, 12.5f), 12.5f);
                    Trace(i, SKRect.Create(Side - 2, y + 18, W - 2 * Side + 4, 23), all[i].Colour);
                }
                return;
            }
            float wide = (W - 2 * Side - 2 * 18) / 3;
            for (int i = 0; i < 3; i++)
            {
                float x = Side + i * (wide + 18), y = Flat ? 17 : 18;
                Words(all[i].Name, x, Base(y, 15, 11.5f), 11.5f, _dim + 0.04, Plain, wide);
                Number("busy " + i, Of(all[i].Part), x - 1, Base(y + 16, 27, 22), 22);
                Trace(i, SKRect.Create(x, y + 50, wide, Flat ? 42 : 44), all[i].Colour);
            }
            if (Flat) return;
            var net = v.PcPast.Net;
            float at = 124;
            Way(Side, "M0 -4 L0 4 M-3.2 1 L0 4.2 L3.2 1", net is { } a ? Speed(a.Down) : "–", "down");
            Way(Side + 104, "M0 4 L0 -4 M-3.2 -1 L0 -4.2 L3.2 -1", net is { } b ? Speed(b.Up) : "–", "up");
            Right("Network", W - Side, Base(at, 16, 11.5f), 11.5f, _dim, Plain, 80);

            void Way(float x, string sign, string text, string key)
            {
                g.Save();
                g.Translate(x + 5, at + 8);
                using (var p = SKPath.ParseSvgPathData(sign)!) using (var line = Line(White, 0.8, 1.6)) g.DrawPath(p, line);
                g.Restore();
                Words(text, x + 16, Base(at, 16, 12), 12, 1, Semi, 86);
            }
        }

        // ---- the sun ----

        void SunToday()
        {
            if (v.SunNow(now) is not { } s) { All(Do.Weather, 1); Nothing("sunrise", "Sunrise and sunset", "Click to set your town"); return; }
            All(Do.Weather);
            bool turns = s.Up != null && s.Down != null, before = s.Up is { } early && s.Now < early;
            string next = !turns ? s.Light ? "Sun all day" : "No sun today" : s.Light ? "Sunset" : "Sunrise", when = !turns ? "" : Times.Digits(s.Light ? s.Down!.Value : s.Up!.Value);
            string other = !turns ? "" : s.Light ? "Sunrise " + Times.Digits(s.Up!.Value) : before ? "Sunset " + Times.Digits(s.Down!.Value) : "Set at " + Times.Digits(s.Down!.Value);
            var light = turns ? s.Down!.Value - s.Up!.Value : TimeSpan.Zero;
            string hours = turns ? $"{(int)light.TotalHours} h {light.Minutes} min" : "";
            if (Small)
            {
                Words(next, Side, Base(17, 17, 13), 13, 1, Semi, W - 2 * Side + 4, s.Light ? Dawn_ : Violet);
                Words(when, Side - 1, Base(35, 32, 29), 29, 1, Semi);
                Path_(new SKRect(12, 74, W - 12, 140), s.Now, s.Up, s.Down, s.Light);
                Words(other, Side, Base(145, 15, 11.5f), 11.5f, _dim, Plain, W - 2 * Side + 4);
                return;
            }
            if (Flat)
            {
                Words(next, Side, Base(20, 17, 13), 13, 1, Semi, 104, s.Light ? Dawn_ : Violet);
                Words(when, Side - 1, Base(38, 34, 31), 31, 1, Semi);
                Words(other, Side, Base(76, 15, 11.5f), 11.5f, _dim + 0.06, Plain, 104);
                Words(hours == "" ? "" : hours + " of light", Side, Base(92, 15, 11.5f), 11.5f, _dim, Plain, 108);
                Path_(new SKRect(136, 20, W - 16, H - 20), s.Now, s.Up, s.Down, s.Light);
                return;
            }
            Words(next, Side, Base(17, 17, 13), 13, 1, Semi, 130, s.Light ? Dawn_ : Violet);
            Words(when, Side - 1, Base(33, 30, 27), 27, 1, Semi);
            Right(hours, W - Side, Base(17, 17, 13), 13, 1, Semi);
            if (hours != "") Right("of daylight", W - Side, Base(34, 15, 11.5f), 11.5f, _dim);
            float level = Path_(new SKRect(14, 42, W - 14, H - 14), s.Now, s.Up, s.Down, s.Light);
            // Below the line, where the way of the sun leaves room between its two ends.
            if (!turns || light.TotalHours < 5.5) return;
            foreach (var (at, right) in new[] { (s.Up!.Value, false), (s.Down!.Value, true) })
            {
                float x = 14 + (W - 28) * (float)(at.TimeOfDay.TotalDays);
                var text = Times.Digits(at);
                float half = Text.Width(text, 11, Plain) / 2;
                Middle(text, Math.Clamp(x + (right ? -half - 5 : half + 5), Side + half, W - Side - half), Math.Min(level + 14, H - 9), 11, _dim + 0.06);
            }
        }

        /// <summary>The way of the sun from midnight to midnight, high by day and below the line at night, and where it is now. Says where the line is.</summary>
        float Path_(SKRect at, DateTime there, DateTime? up, DateTime? down, bool light)
        {
            double a = up?.TimeOfDay.TotalDays ?? (light ? 0 : 0.5), b = down?.TimeOfDay.TotalDays ?? (light ? 1 : 0.5), t = there.TimeOfDay.TotalDays;
            if (b < a) b = 1;
            // One smooth wave with its top at noon. Where the line lies on it says how long the day is.
            double noon = (a + b) / 2, level = b - a >= 1 ? -1 : b <= a ? 1 : Math.Cos(Math.PI * (b - a));
            float top = at.Top + 6, tall = at.Height - 11, line = top + tall * (float)(1 - level) / 2, high = line - top;
            float X(double when) => at.Left + at.Width * (float)when;
            float Y(double when) => top + tall * (float)(1 - Math.Cos(2 * Math.PI * (when - noon))) / 2;
            SKPath From(double from, double to)
            {
                var p = new SKPath();
                int n = Math.Max(2, (int)((to - from) * 90));
                for (int i = 0; i <= n; i++) { double when = from + (to - from) * i / n; if (i == 0) p.MoveTo(X(when), Y(when)); else p.LineTo(X(when), Y(when)); }
                return p;
            }
            using (var floor = Ink(White, 0.2)) g.DrawRect(SKRect.Create(at.Left, line - 0.4f, at.Width, 0.8f), floor);
            using (var whole = From(0, 1)) using (var rail = Line(White, 0.2, 2.4)) g.DrawPath(whole, rail);
            float x = X(t), y = Y(t);
            if (b > a && t > a)
            {
                double end = Math.Min(t, b);
                using var gone = From(a, end);
                using (var fill = new SKPath(gone))
                {
                    fill.LineTo(X(end), line); fill.LineTo(X(a), line); fill.Close();
                    using var glow = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new(0, line - high), new(0, line), [Dawn_.WithAlpha((byte)(light ? 74 : 34)), Dawn_.WithAlpha(4)], SKShaderTileMode.Clamp) };
                    g.DrawPath(fill, glow);
                }
                using var warm = Line(Dawn_, light ? 1 : 0.5, 2.6);
                if (light) warm.Shader = SKShader.CreateLinearGradient(new(X(a), 0), new(Math.Max(X(a) + 1, x), 0), [Dusk_, Dawn_], SKShaderTileMode.Clamp);
                g.DrawPath(gone, warm);
            }
            if (light)
            {
                using (var halo = new SKPaint { IsAntialias = true, Shader = SKShader.CreateRadialGradient(new(x, y), 17, [Dawn_.WithAlpha(150), Dawn_.WithAlpha(0)], SKShaderTileMode.Clamp) }) g.DrawCircle(x, y, 17, halo);
                using var sun = Ink(new SKColor(255, 224, 150), 1);
                g.DrawCircle(x, y, 6.6f, sun);
            }
            else
            {
                using var back = Ink(new SKColor(58, 54, 84), 1);
                using var rim = Line(Violet, 1, 2);
                g.DrawCircle(x, y, 5.2f, back);
                g.DrawCircle(x, y, 5.2f, rim);
            }
            return line;
        }

        // ---- days to go ----

        void Until()
        {
            var (day, name) = CountdownOf(w.More, now);
            int left = day.DayNumber - DateOnly.FromDateTime(now).DayNumber, far = Math.Abs(left);
            string date = day.ToString(day.Year == now.Year || left is > 0 and < 300 ? "ddd, " + Culture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM") : "d MMM yyyy", Culture), number = far.ToString("N0", Culture);
            if (Culture.TwoLetterISOLanguageName == "en" && date.Contains("MMM")) date = day.ToString("MMM d", Culture);
            string words = left == 0 ? "" : (far == 1 ? "day" : "days") + (left < 0 ? " ago" : " to go");
            if (name == "") (name, date) = (Title(date), Title(day.ToString("dddd", Culture)));
            if (Small)
            {
                Words(name, Side, Base(17, 17, 13), 13, 1, Semi, W - 2 * Side + 4, Low_);
                if (left == 0) Words("Today", Side - 1, H / 2 + 14, Fit("Today", 40, W - 2 * Side, Semi), 1, Semi);
                else
                {
                    float size = Fit(number, 62, W - 2 * Side, Semi);
                    Number("days", number, Side - 3, 67 + size * 0.42f, size);
                    Words(words, Side, Base(106, 18, 13.5f), 13.5f, 1, Semi, W - 2 * Side + 4);
                }
                Words(date, Side, Base(H - 34, 15, 11.5f), 11.5f, _dim, Plain, W - 2 * Side + 4);
                return;
            }
            float most = Flat ? 74 : 92, wide = 138;
            if (left == 0)
            {
                float size = Fit("Today", most, 150, Semi);
                Words("Today", Side - 2, H / 2 + size * 0.36f, size, 1, Semi);
                wide = Text.Width("Today", size, Semi);
            }
            else
            {
                float size = Fit(number, most, wide, Semi);
                Number("days", number, Side - 4, H / 2 + size * 0.3635f, size);
                wide = Text.Width(number, size, Semi);
            }
            float x = Side + wide + 18, room = W - Side - x;
            var lines = Text.Wrap(name, 17, room, 2, Semi);
            float tall = (words == "" ? 0 : 18) + lines.Count * 21 + 18, y = (H - tall) / 2;
            if (words != "") { Words(words, x, Base(y, 16, 12.5f), 12.5f, 1, Semi, room, Low_); y += 18; }
            foreach (var line in lines) { Words(line, x, Base(y, 21, 17), 17, 1, Semi, room); y += 21; }
            Words(date, x, Base(y + 2, 16, 12), 12, _dim, Plain, room);
        }

        // ---- the words of the song ----

        void Sings()
        {
            if (v.Music is not { } t) { Nothing("song", "Nothing playing", "The next song's words come here"); return; }
            All(Do.Page, (int)Page.Home);
            float cover = Small ? 22 : 24, x = Side - 2, room = W - 2 * Side + 4;
            Cover(t.Art, SKRect.Create(x, 15, cover, cover), 6.5f);
            var title = t.Title == "" ? "Playing" : t.Title;
            float beside = x + cover + 8, across = W - Side - beside, first = Small || t.Artist == "" ? across : Math.Min(Text.Width(title, 11.5f, Semi), across * 0.62f);
            Words(title, beside, Base(15, cover, 11.5f), 11.5f, 0.94, Semi, first + 1);
            if (!Small && t.Artist != "") Words(t.Artist, beside + first + 7, Base(15, cover, 11.5f), 11.5f, _dim, Plain, across - first - 7);
            float top = Small ? 48 : Flat ? 47 : 50, size = Small ? 16 : Flat ? 18 : 20, tall = size * 1.22f, after = Small ? 12 : 13;
            int most = Small ? 3 : 2;
            if (v.Sung is not { Count: > 0 } all)
            {
                var none = Text.Wrap(v.Sung == null ? "Looking for the lyrics" : "No lyrics for this one", size, room, 2, Semi);
                for (int i = 0; i < none.Count; i++) Words(none[i], x, Base(top + 4 + i * tall, tall, size), size, _dim, Semi, room);
                return;
            }
            int now_ = v.SungAt(now);
            double at = touch == null ? now_ : touch.Hand.Spring("verse", now_, Verse, 0.004).X;
            // After a jump through the song it doesn't run past everything between.
            if (Math.Abs(at - now_) > 1.5) at = now_ + Math.Sign(at - now_) * Math.Min(1, Math.Abs(at - now_) - (int)Math.Abs(at - now_));
            g.Save();
            g.ClipRect(new SKRect(0, top - 6, W, H - 8));
            for (int i = (int)Math.Floor(at); i <= (int)Math.Ceiling(at); i++)
            {
                double off = i - at, seen = Math.Clamp(1 - Math.Abs(off) * 1.25, 0, 1);
                if (seen <= 0.01) continue;
                Verse_(i, (float)off * 30, seen * seen * (3 - 2 * seen));
            }
            g.Restore();

            void Verse_(int i, float down, double seen)
            {
                string Of(int n) => n < 0 || n >= all.Count ? "" : all[n].Words == "" ? "♪" : all[n].Words;
                // Before the first one is sung it already stands there, only quieter.
                var line = Of(Math.Max(0, i));
                var lines = Text.Wrap(line, size, room, most, Semi);
                float y = top + down;
                foreach (var part in lines) { Words(part, x, Base(y, tall, size), size, seen * (i < 0 ? _dim : 1), Semi, room); y += tall; }
                var next = i < 0 ? Of(1) : Of(i + 1);
                y += 6;
                int free = Math.Min(2, (int)((H - 14 - y + down) / (after * 1.3f)));
                if (next == "" || free < 1) return;
                foreach (var part in Text.Wrap(next, after, room, free)) { Words(part, x, Base(y, after * 1.3f, after), after, seen * (_dim - 0.06), Plain, room); y += after * 1.3f; }
            }
        }

        // ---- the record player ----

        void Player()
        {
            var t = v.Music;
            if (t != null) All(Do.Page, (int)Page.Home);
            float r = Small ? 57 : Flat ? 48 : 62, cx = Small ? 18 + r : 20 + r, cy = Small ? 15 + r : H / 2;
            // It isn't turning: that would cost something all of the time. It only gives way a little as the arm comes down.
            double on = t is { Playing: true } ? 1 : 0, arm = touch == null ? on : touch.Hand.Spring("arm", on, Arm, 0.002).X;
            Disc(cx, cy, r, t?.Art, arm);
            ToneArm(cx, cy, r, arm);
            if (Small)
            {
                if (t != null) Buttons(t, W / 2, 151, 42, 0.74f); else Middle("Nothing playing", W / 2, Base(143, 16, 12), 12, _dim, Semi, W - 24);
                return;
            }
            float x = cx + r * 1.12f + 26, room = W - Side - x;
            if (t == null)
            {
                Words("Nothing playing", x, H / 2 - 3, 14, 1, Semi, room);
                Words("Put a song on", x, H / 2 + 15, 12, _dim, Plain, room);
                return;
            }
            Words(t.Title == "" ? "Playing" : t.Title, x, Base(Flat ? 22 : 32, 19, 15), 15, 1, Semi, room);
            Words(t.Artist, x, Base(Flat ? 42 : 53, 16, 12.5f), 12.5f, _dim + 0.08, Plain, room);
            Buttons(t, x + room / 2, Flat ? 88 : 111, Math.Min(50, room / 3), 0.86f);
        }

        /// <summary>The record without its label is drawn once for each size, as its many fine lines take long.</summary>
        static (int Dots, SKImage Image)? _vinyl;

        void Disc(float cx, float cy, float r, SKImage? art, double turned)
        {
            float label = r * 0.42f, all = r + 8;
            int dots = (int)Math.Ceiling(2 * all * g.TotalMatrix.ScaleX);
            if (_vinyl?.Dots != dots && SKSurface.Create(new SKImageInfo(dots, dots, SKColorType.Bgra8888, SKAlphaType.Premul)) is { } s)
            {
                s.Canvas.Clear(SKColors.Transparent);
                s.Canvas.Scale(dots / (2 * all));
                Vinyl(s.Canvas, all, all, r, label);
                _vinyl?.Image.Dispose();
                _vinyl = (dots, s.Snapshot());
                s.Dispose();
            }
            if (_vinyl is { } made) g.DrawImage(made.Image, SKRect.Create(cx - all, cy - all, 2 * all, 2 * all), new SKSamplingOptions(SKFilterMode.Linear));
            Label(cx, cy, label, art, turned);
        }

        static void Vinyl(SKCanvas g, float cx, float cy, float r, float label)
        {
            using (var shade = new SKPaint { IsAntialias = true, Color = SKColors.Black.WithAlpha(110), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 4) }) g.DrawCircle(cx, cy + 2, r - 1, shade);
            using (var black = new SKPaint { IsAntialias = true, Shader = SKShader.CreateRadialGradient(new(cx, cy), r, [new(30, 30, 33), new(13, 13, 15), new(20, 20, 23)], [0.4f, 0.9f, 1], SKShaderTileMode.Clamp) }) g.DrawCircle(cx, cy, r, black);
            // The grooves, with a wider gap between two songs here and there.
            using (var groove = Line(White, 0.075, 0.6))
                for (float at = label + 3.5f; at < r - 2.5f; at += 2.1f) if (Math.Abs(at - r * 0.62f) > 1.2f && Math.Abs(at - r * 0.81f) > 1.2f) g.DrawCircle(cx, cy, at, groove);
            // Light lies on it in two narrow fans, and doesn't turn with it.
            using (var sheen = new SKPaint { IsAntialias = true, Shader = SKShader.CreateSweepGradient(new(cx, cy), [White.WithAlpha(0), White.WithAlpha(0), White.WithAlpha(58), White.WithAlpha(0), White.WithAlpha(0), White.WithAlpha(58), White.WithAlpha(0), White.WithAlpha(0)], [0, 0.04f, 0.115f, 0.19f, 0.54f, 0.615f, 0.69f, 1]) }) g.DrawCircle(cx, cy, r - 1, sheen);
            using (var rim = Line(White, 0.2, 1)) g.DrawCircle(cx, cy, r - 0.5f, rim);
        }

        void Label(float cx, float cy, float label, SKImage? art, double turned)
        {
            g.Save();
            g.RotateDegrees((float)(turned * 26 - 26), cx, cy);
            var place = SKRect.Create(cx - label, cy - label, 2 * label, 2 * label);
            using (var round = new SKRoundRect(place, label))
            {
                if (art != null) Filled(art, place, round);
                else
                {
                    using var paper = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new(place.Left, place.Top), new(place.Right, place.Bottom), [PinkLit[0], Violet], SKShaderTileMode.Clamp) };
                    g.DrawRoundRect(round, paper);
                    NotchView.Icon(g, "song", cx - 0.5f, cy - label * 0.42f, label * 0.6f, White, 0.95);
                }
            }
            g.Restore();
            using (var edge = Line(SKColors.Black, 0.5, 1)) g.DrawCircle(cx, cy, label, edge);
            using (var hole = Ink(new SKColor(12, 12, 14), 1)) g.DrawCircle(cx, cy, 2.6f, hole);
            using (var pin = Ink(new SKColor(214, 214, 220), 1)) g.DrawCircle(cx, cy, 1.4f, pin);
        }

        /// <param name="on">0 beside the record, 1 on it.</param>
        void ToneArm(float cx, float cy, float r, double on)
        {
            float px = cx + r * 1.1f, py = cy - r * 0.76f, size = r / 57;
            g.Save();
            g.Translate(px, py);
            g.Scale(size);
            // Straight down is beside the record. Its needle is as far from the pivot as the inner third of the grooves.
            g.RotateDegrees((float)(-2 + 25 * on));
            using var metal = Line(new SKColor(226, 227, 233), 1, 2.6);
            metal.StrokeJoin = SKStrokeJoin.Round;
            using var arm = SKPath.ParseSvgPathData("M0 -9 L0 44 L-5 58")!;
            using (var shade = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 3.4f, StrokeCap = SKStrokeCap.Round, Color = SKColors.Black.WithAlpha(120), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 1.6f) })
            { g.Save(); g.Translate(1.4f + (float)(1 - on), 2); g.DrawPath(arm, shade); g.Restore(); }
            g.DrawPath(arm, metal);
            using (var weight = Ink(new SKColor(150, 151, 160), 1)) g.DrawRoundRect(SKRect.Create(-3.6f, -14, 7.2f, 8), 2, 2, weight);
            g.Translate(-5, 58);
            g.RotateDegrees(19.6f);
            using (var head = Ink(new SKColor(246, 246, 249), 1)) g.DrawRoundRect(SKRect.Create(-3, -1.5f, 6, 11), 1.8f, 1.8f, head);
            g.Restore();
            using (var foot = Ink(new SKColor(58, 58, 64), 1)) g.DrawCircle(px, py, 7 * size, foot);
            using (var rim = Line(White, 0.34, 1)) g.DrawCircle(px, py, 7 * size, rim);
            using (var top = Ink(new SKColor(226, 227, 233), 1)) g.DrawCircle(px, py, 3.2f * size, top);
        }

        // ---- the date on the wallpaper ----

        void BigDate()
        {
            // Too faint to be seen, but it makes the whole of it something the pointer can take hold of.
            using (var hold = new SKPaint { Color = SKColors.Black.WithAlpha(1) }) g.DrawRect(SKRect.Create(W, H), hold);
            using (var soft = new SKPaint { ImageFilter = SKImageFilter.CreateDropShadowOnly(0, 2, 6, 6, SKColors.Black.WithAlpha(120)) })
            {
                g.SaveLayer(soft);
                Letters();
                g.Restore();
            }
            Letters();

            void Letters()
            {
                int family = v.DateFont;
                string number = now.Day.ToString(Culture), day = Title(now.ToString("dddd", Culture)), month = Title(now.ToString("MMMM", Culture));
                if (Small)
                {
                    float size = Fit(number, 122, W - 28, Semi, family), wide = Text.Width(number, size, Semi, family), room = W - 24;
                    float over = Fit(day, 19, room, Semi, family), under = Fit(month, 19, room, Semi, family);
                    Words(day, (W - Text.Width(day, over, Semi, family)) / 2, 31, over, 1, Semi, 0, null, family);
                    Words(number, (W - wide) / 2, H / 2 + size * 0.3635f, size, 1, Semi, 0, null, family);
                    Words(month, (W - Text.Width(month, under, Semi, family)) / 2, H - 16, under, 0.86, Semi, 0, null, family);
                    return;
                }
                float large = Fit(number, Flat ? 128 : 156, 176, Semi, family), left = 16, x = left + Text.Width(number, large, Semi, family) + 16, most = W - 14 - x;
                Words(number, left - 4, H / 2 + large * 0.3635f, large, 1, Semi, 0, null, family);
                float a = Fit(day, Flat ? 26 : 30, most, Semi, family), b = Fit(month, Flat ? 20 : 23, most, Plain, family);
                float half = large * 0.3635f;
                // The first line begins where the number does, and the last one ends with it.
                Words(day, x, H / 2 - half + a * 0.727f, a, 1, Semi, 0, null, family);
                Words(month, x, H / 2 - half + a * 0.727f + b * 1.45f, b, 0.94, Plain, 0, null, family);
                Words("Week " + WeekOf(now), x, H / 2 + half, 15, 0.8, Plain, most, null, family);
            }
        }
    }
}
