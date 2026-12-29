using System.Diagnostics;
using System.Globalization;
using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>The widgets on the desktop: pictures of all of them, where they come to lie, their page in the notch, and what they cost.</summary>
static class WidgetTests
{
    static readonly DateTime Now = new(2026, 12, 26, 8, 41, 0, DateTimeKind.Local);

    static NotchView Full(SKImage art) 
    {
        var utc = Now.ToUniversalTime();
        var v = new NotchView { Clock = Now, Power = new(82, false, 9000), Load = (0.62, 0.38), More = (0.51, 0.12) };
        v.Weather = new(17, 2, true, "Home") { Offset = Now - utc, Days = [new(DateOnly.FromDateTime(Now), 2, 12, 21, 10)], Hours = [.. Enumerable.Range(0, 12).Select(i => new WeatherHour(Now.Date.AddHours(8 + i), 16 + 4 * Math.Sin(i / 2.0), i is 0 or 1 or 5 ? 2 : i > 8 ? 61 : 0, i < 10, 10))] };
        v.Track = new("Paper Boats", "The Made-Up Band", art, true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), utc, true, true, true);
        v.Gadgets = [new("Buds", "headphones", 80), new("Phone", "phone", 64), new("Keyboard", "keyboard", 18)];
        v.Meetings = [new("Physics review", utc.AddHours(1.4), utc.AddHours(2.4), ""), new("Lunch at the lake", utc.AddHours(4), utc.AddHours(5), ""), new("Football", utc.AddHours(9), utc.AddHours(10.5), "")];
        v.Settings.Agenda = "x"; v.Settings.Town = v.Settings.TownName = "Home"; (v.Settings.TownLat, v.Settings.TownLon) = (40, 12);
        v.Sung = [new(80, "Fold a little boat of paper"), new(90, "Let it carry what you know"), new(95, "Past the lights along the harbour"), new(101, ""), new(110, "Home is anywhere we go")];
        for (int i = 0; i < 40; i++) v.PcPast.Add(0.3 + 0.22 * Math.Sin(i * 0.5) + 0.1 * Math.Sin(i * 1.7), 0.5 + 0.3 * Math.Sin(i * 0.21), 0.38 + 0.02 * Math.Sin(i * 0.3));
        v.PcPast.Net = (2_430_000, 118_000);
        v.Settings.Reminders = [new("Finish the physics lab", utc.AddHours(3)), new("Call home", utc.AddMinutes(-2)), new("Water the plants", utc.AddHours(26)), new("Pack for the trip", utc.AddHours(50)), new("Return the book", utc.AddHours(60))];
        v.NoteText.Text = "Shopping\nMilk, bread, apples\nand something nice for Sunday evening";
        return v;
    }

    /// <summary>Long words, many of them, and letters from elsewhere.</summary>
    static NotchView Long(SKImage art)
    {
        var v = Full(art);
        var utc = Now.ToUniversalTime();
        v.Weather = v.Weather! with { Degrees = -108, Code = 2, Place = "Llanfairpwllgwyngyllgogerychwyrndrobwll" };
        v.Track = new("The Very Long and Winding Title of a Song That Never Ends", "An Orchestra With Far Too Many Members in It", null, false, default, default, utc, false, false, false);
        v.Sung = [new(0, "And everything we ever said was written on the water in the early morning light of the harbour"), new(5, "Donaudampfschifffahrtsgesellschaftskapitänsmütze again and again and again until the morning")];
        v.PcPast.Net = (118_000_000, 99_700_000);
        v.Gadgets = [new("Somebody's Wonderful Noise Cancelling Headphones", "headphones", 100), new("Kontroller für das Wohnzimmer", "gamepad", 7)];
        v.Meetings = [new("Preparation of the quarterly review of all of the reviews", utc.AddMinutes(-10), utc.AddHours(2.4), ""), new("Überraschungsfeier im Gemeindezentrum", utc.AddHours(30), utc.AddHours(31), ""), new("再见的晚会在河边举行", utc.AddHours(59), utc.AddHours(60), "")];
        v.Settings.Reminders = [.. Enumerable.Range(0, 14).Select(i => new Reminder("Remember to bring everything that was borrowed last summer " + i, utc.AddHours(24 * i - 1)))];
        v.NoteText.Text = string.Concat(Enumerable.Repeat("Donaudampfschifffahrtsgesellschaftskapitänsmütze and then some more ", 9));
        v.Settings.Hours = 2;
        v.Load = (1, 0.999); v.More = (null, 1);
        v.Timer.Length = TimeSpan.FromMinutes(180); v.Timer.Start(Now.ToUniversalTime().AddSeconds(-1));
        return v;
    }

    static NotchView Empty() { var v = new NotchView { Clock = Now, Power = new(null, true, 0) }; return v; }

    static void Save(SKSurface s, string file) { using var i = s.Snapshot(); using var d = i.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(file, d.ToArray()); }

    /// <summary>All kinds in one size on one wallpaper, in the way the desktop shows them.</summary>
    static void Sheet(NotchView v, SKImage wall, SKImage? photo, int size, string file, bool glass)
    {
        const float scale = 2;
        var one = NotchView.WidgetSize(size);
        int across = size == 0 ? 5 : 3, down = (NotchView.WidgetKinds.Length + across - 1) / across;
        float wide = across * (one.Width + 16) + 16, high = down * (one.Height + 16) + 16;
        using var s = SKSurface.Create(new SKImageInfo((int)(wide * scale), (int)(high * scale)));
        var g = s.Canvas;
        string More(string kind) => kind == "worldclock" && v.Load.Cpu == 1 ? "Los Angeles|Johannesburg|Auckland" : kind != "countdown" ? "" : v.Track == null ? "" : v.Load.Cpu == 1 ? "2031-06-12|The end of the longest exams that anyone ever had to sit" : "2027-06-12|Summer trip";
        float fit = Math.Max(wide * scale / wall.Width, high * scale / wall.Height);
        var all = new SKRect(0, 0, wall.Width * fit, wall.Height * fit);
        g.DrawImage(wall, all, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        g.Scale(scale);
        for (int i = 0; i < NotchView.WidgetKinds.Length; i++)
        {
            var w = new Widget("t", NotchView.WidgetKinds[i], size, 16 + i % across * (one.Width + 16), 16 + i / across * (one.Height + 16), "", glass ? 2 : 0, More(NotchView.WidgetKinds[i]));
            g.Save();
            g.Translate((float)w.X, (float)w.Y);
            v.DrawWidgetPlate(g, w, one, SKRect.Create((float)w.X, (float)w.Y, one.Width, one.Height), null);
            v.DrawWidget(g, w, Now, photo);
            g.Restore();
        }
        Save(s, file);
    }

    /// <summary>Nothing that belongs to a widget comes closer to its edge than this, and no two things that can be pressed share a place.</summary>
    static bool Inset(NotchView v, Widget w, float least)
    {
        const int scale = 2;
        var size = NotchView.WidgetSize(w.Size);
        using var b = new SKBitmap(new SKImageInfo((int)size.Width * scale, (int)size.Height * scale, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var g = new SKCanvas(b);
        g.Clear(SKColors.Black.WithAlpha(0)); g.Scale(scale);
        v.DrawWidget(g, w, Now);
        var px = b.Pixels;
        for (int y = 0; y < b.Height; y++) for (int x = 0; x < b.Width; x++)
            if (px[y * b.Width + x].Alpha > 120 && (x < least * scale || y < least * scale || x >= b.Width - least * scale || y >= b.Height - least * scale)) return false;
        return true;
    }

    public static void Run(string output, Action<string, bool> check, SKImage art, string[] args)
    {
        string Folder(string name) => Path.Combine(output, name + ".png");
        SKImage Wall(string id) => Wallpapers.Preview(Wallpapers.Find(id), 1600, 1000)!;
        var walls = new[] { "calm-lantern-pagoda", "calm-sakura", Wallpapers.All.FirstOrDefault(w => w.Id.Contains("snow"))?.Id ?? "calm-fuji" };
        if (args.Contains("draw") || !args.Contains("checks"))
        {
            for (int n = 0; n < 3; n++) for (int size = 0; size < 3; size++) { using var wall = Wall(walls[n]); Sheet(n == 1 ? Long(art) : Full(art), wall, art, size, Folder($"widgets-{n}-{NotchView.WidgetSizes[size]}"), n > 0); }
            for (int size = 0; size < 3; size++) { using var wall = Wall(walls[2]); Sheet(Empty(), wall, null, size, Folder($"widgets-empty-{NotchView.WidgetSizes[size]}"), false); }
            var t = Full(art); t.Timer.Start(Now.ToUniversalTime().AddMinutes(-9)); t.Gadgets = []; using (var wall = Wall(walls[0])) Sheet(t, wall, art, 0, Folder("widgets-timer-Small"), false);
            using (var wall = Wall(walls[0])) Sheet(t, wall, art, 1, Folder("widgets-timer-Wide"), false);
            // The desktop as in the design.
            var v = Full(art);
            using var desk = Wall(walls[0]);
            using var s = SKSurface.Create(new SKImageInfo(1000, 1420)); s.Canvas.Scale(2); s.Canvas.DrawImage(desk, SKRect.Create(1600, 1000), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            foreach (var w in new Widget[] { new("1", "weather", 1, 44, 44), new("2", "calendar", 0, 44, 220), new("3", "battery", 0, 220, 220), new("4", "todo", 2, 44, 412), new("5", "music", 2, 44, 556) })
            { s.Canvas.Save(); s.Canvas.Translate((float)w.X, (float)w.Y); v.DrawWidgetPlate(s.Canvas, w, NotchView.WidgetSize(w.Size), default, null); v.DrawWidget(s.Canvas, w, Now); s.Canvas.Restore(); }
            Save(s, Folder("widgets-desk"));
        }

        // ---- what is on them ----
        var bad = new List<string>();
        foreach (var (name, v) in new[] { ("full", Full(art)), ("long", Long(art)), ("empty", Empty()) })
            foreach (var culture in new[] { "en-US", "de-DE", "ja-JP", "ar-EG" })
            {
                CultureInfo.CurrentCulture = new(culture);
                foreach (var kind in NotchView.WidgetKinds) for (int size = 0; size < 3; size++)
                {
                    if (kind == "music" && name != "empty" && v.Track!.Art != null) continue; // its colour goes to the edge
                    if (!Inset(v, new("t", kind, size, 0, 0), 7)) bad.Add($"{name} {culture} {kind} {size}");
                }
            }
        CultureInfo.CurrentCulture = new("en-US");
        check("everything stays inside, with long words, no data and in four languages " + string.Join(", ", bad), bad.Count == 0);
        bad.Clear();
        for (int font = 0; font < Text.Families.Length; font++)
            foreach (var v in new[] { Full(art), Long(art) })
            {
                v.Settings.Font = font;
                foreach (var kind in NotchView.WidgetKinds.Skip(10)) for (int size = 0; size < 3; size++) if (!Inset(v, new("t", kind, size, 0, 0), 7)) bad.Add($"{Text.Families[font]} {kind} {size}");
                if (v.Load.Cpu < 1 && (args.Contains("draw") || !args.Contains("checks")) && font is 3 or 7) { using var wall = Wall(walls[1]); v.Settings.Accent = 0; Sheet(v, wall, art, font == 3 ? 0 : 1, Folder("widgets-font-" + font), true); }
            }
        check("the later kinds stay inside in every font " + string.Join(", ", bad), bad.Count == 0);
        for (int size = 0; size < 3; size++)
        {
            var spots = new List<(SKRect Area, Hot Hot)>();
            using var paper = SKSurface.Create(new SKImageInfo(400, 200));
            var v = Full(art); v.DrawWidget(paper.Canvas, new("t", "music", size, 0, 0), Now, spots: spots);
            Hot At(Do what) { var a = spots.Last(p => p.Hot.What == what).Area; return spots.Last(p => p.Area.Contains(a.MidX, a.MidY)).Hot; }
            check($"back, play and next can be pressed ({NotchView.WidgetSizes[size]})", At(Do.Previous).What == Do.Previous && At(Do.Play).What == Do.Play && At(Do.Next).What == Do.Next);
        }
        {
            var v = Full(art); bool same = true, other = true;
            foreach (var kind in NotchView.WidgetKinds)
            {
                var w = new Widget("t", kind, 1, 0, 0);
                if (kind is not "lyrics") same &= v.WidgetLooks(w, Now) == v.WidgetLooks(w, Now.AddSeconds(40));
                if (kind is "clock" or "worldclock") other &= v.WidgetLooks(w, Now) != v.WidgetLooks(w, Now.AddMinutes(1));
                if (kind is not ("clock" or "calendar" or "lyrics" or "worldclock")) same &= v.WidgetLooks(w, Now) == v.WidgetLooks(w, Now.AddMinutes(1)) || kind == "todo";
            }
            check("within a minute nothing has to be drawn again, and the clock once that is over", same && other);
            var pc = new Widget("t", "pc", 0, 0, 0); int before = v.WidgetLooks(pc, Now); v.Load = (0.621, 0.381); check("a load that reads the same isn't drawn again", v.WidgetLooks(pc, Now) == before); v.Load = (0.9, 0.38); check("another one is", v.WidgetLooks(pc, Now) != before);
            var clock = new Widget("t", "timer", 0, 0, 0); v.Timer.Start(Now.ToUniversalTime()); check("a running timer counts", v.WidgetLooks(clock, Now) != v.WidgetLooks(clock, Now.AddSeconds(2)));
            var utc0 = Now.ToUniversalTime(); var lap = new Widget("t", "focus", 0, 0, 0);
            v.LapStep(1, utc0); check("plus gives the focus timer five more minutes", v.FocusLap.Length.TotalMinutes == 30); v.LapStep(-1, utc0);
            v.FocusLap.Start(utc0); check("a running focus timer counts", v.WidgetLooks(lap, Now) != v.WidgetLooks(lap, Now.AddSeconds(2)));
            v.LapStep(1, utc0); check("also while it runs", v.FocusLap.Left(utc0).TotalMinutes == 30); v.LapStep(-1, utc0);
            check("after 25 minutes the break begins by itself", !v.LapOver(utc0.AddMinutes(24)) && v.LapOver(utc0.AddMinutes(25)) && v.Resting && v.FocusLap.Running && v.FocusLap.Length.TotalMinutes == 5);
            check("and after it the next one waits to be started", v.LapOver(utc0.AddMinutes(31)) && !v.Resting && !v.FocusLap.Active && v.FocusLap.Length.TotalMinutes == 25);
            for (int size = 0; size < 3; size++)
            {
                var spots = new List<(SKRect Area, Hot Hot)>(); using var made = SKSurface.Create(new SKImageInfo(336, 176));
                v.DrawWidget(made.Canvas, lap with { Size = size }, Now, null, null, spots);
                check($"minus, play and plus can be pressed ({NotchView.WidgetSizes[size]})", new[] { Do.LapLess, Do.LapGo, Do.LapMore }.All(what => spots.LastOrDefault(p => p.Hot.What == what) is { Area.Width: > 20 } a && spots.Last(p => p.Area.Contains(a.Area.MidX, a.Area.MidY)).Hot.What == what && a.Area.Left >= 0 && a.Area.Bottom <= NotchView.WidgetSize(size).Height + 1));
            }
        }
        More(check, art, Folder);
        Grid(check);
        Page(output, check, art);
        Extras(output, art);
        Cost(check, art);
    }

    /// <summary>What the later kinds know, and how they change.</summary>
    static void More(Action<string, bool> check, SKImage art, Func<string, string> folder)
    {
        // Countdowns.
        string Day(string typed) { using var _ = new InCulture("en-US"); return NotchView.TryCountdown(typed, Now, out var m) ? m : "none"; }
        foreach (var (typed, wanted) in new[]
        {
            ("Trip, June 12", "2027-06-12|Trip"), ("2027-06-12 Exams", "2027-06-12|Exams"), ("Exams 2027-06-12", "2027-06-12|Exams"), ("12 June 2027: The trip", "2027-06-12|The trip"), ("My birthday on March 3rd", "2027-03-03|My birthday"),
            ("Dec 31 party", "2026-12-31|party"), ("6/12 Trip", "2027-06-12|Trip"), ("6/12/2028", "2028-06-12|"), ("holidays in 10 days", "2027-01-05|holidays"), ("Dentist tomorrow", "2026-12-27|Dentist"), ("February 29 leap", "2028-02-29|leap"),
            ("Trip, June 12, 2028", "2028-06-12|Trip"), ("Abi 12.6.2027", "2027-06-12|Abi"), ("a|b 2027-01-02", "2027-01-02|a b"), ("Trip", "none"), ("", "none"), ("7", "none"), ("Trip 12", "none"), ("Trip 31 February", "none")
        }) { var got = Day(typed); check($"\"{typed}\" is {wanted}{(got == wanted ? "" : ", not " + got)}", got == wanted); }
        using (new InCulture("de-DE")) check("and in German, with the day first", NotchView.TryCountdown("Urlaub 12. Juni", Now, out _) | NotchView.TryCountdown("Urlaub 12/6", Now, out var de) && de == "2027-06-12|Urlaub");
        check("without a day it's the next New Year, also on the last day", NotchView.CountdownOf("", Now) == (new DateOnly(2027, 1, 1), "New Year") && NotchView.CountdownOf("nonsense", new(2027, 1, 1, 9, 0, 0)).Day.Year == 2027);

        // Towns.
        check("three towns to begin with", NotchView.TownsOf("").Select(t => t.Name).SequenceEqual(["New York", "London", "Tokyo"]) && NotchView.WorldTowns.Length is >= 24 and < 30 && NotchView.WorldTowns.Select(t => t.Name).Distinct().Count() == NotchView.WorldTowns.Length);
        int Of(string n) => Array.FindIndex(NotchView.WorldTowns, t => t.Name == n);
        var more = NotchView.TickTown("", Of("London")); check("one can be taken away", more == "New York|Tokyo"); more = NotchView.TickTown(NotchView.TickTown(more, Of("Paris")), Of("Dubai")); check("a fourth takes the place of the first", more == "Tokyo|Paris|Dubai");
        check("and the last one stays", NotchView.TickTown("Tokyo", Of("Tokyo")) == "Tokyo");
        check("this PC knows every zone", NotchView.WorldTowns.All(t => TimeZoneInfo.TryFindSystemTimeZoneById(t.Zone, out _)));

        // Lyrics and what the PC did.
        var v = Full(art); var words = new Widget("t", "lyrics", 1, 0, 0);
        check("the lyrics are drawn again with the next line only", v.WidgetLooks(words, Now) == v.WidgetLooks(words, Now.AddSeconds(3)) && v.WidgetLooks(words, Now) != v.WidgetLooks(words, Now.AddSeconds(4.1)) && v.NextLine(Now) is > 3.7 and < 3.9);
        v.Track = v.Track! with { Playing = false }; check("and stand still with the music", v.NextLine(Now) == null && v.WidgetLooks(words, Now) == v.WidgetLooks(words, Now.AddSeconds(60)));
        var past = new PcPast(); for (int i = 0; i < 55; i++) past.Add(i / 100.0, null, 1); check("the lines keep the last ones", past.Count == PcPast.Most && Math.Abs(past.At(0, 0) - 0.15) < 1e-6 && Math.Abs(past.At(0, 39) - 0.54) < 1e-6 && past.At(1, 5) < 0);

        // The date has nothing behind it.
        using (var b = new SKBitmap(new SKImageInfo(160, 176, SKColorType.Bgra8888, SKAlphaType.Premul))) using (var g = new SKCanvas(b))
        {
            g.Clear(); var w = new Widget("t", "bigdate", 0, 0, 0); v.DrawWidgetPlate(g, w, NotchView.WidgetSize(0), default, null); bool none = b.Pixels.All(p => p.Alpha == 0);
            v.DrawWidget(g, w, Now); check("the big date has no plate, but can be taken hold of anywhere", none && b.GetPixel(80, 4).Alpha is > 0 and < 3 && b.Pixels.Any(p => p.Alpha > 240));
        }

        // The arm goes over and rests again, and a running record costs nothing.
        v = Full(art); v.Track = v.Track! with { Playing = false }; var record = new Widget("t", "record", 0, 0, 0); var touch = new WidgetTouch();
        using var paper = SKSurface.Create(new SKImageInfo(1000, 176)); paper.Canvas.Clear(new SKColor(24, 24, 30));
        int Frames(int shot)
        {
            int n = 0;
            for (int i = 0; i < 400; i++)
            {
                bool again = touch.Step(default, default, 1 / 60.0, false);
                if (i > 1 && !again) break;
                n++;
                using var other = SKSurface.Create(new SKImageInfo(160, 176)); other.Canvas.Clear(new SKColor(24, 24, 30)); v.DrawWidget(other.Canvas, record, Now, touch: touch);
                if (i is 0 or 8 or 16 or 24 or 90 && shot < 6) { using var one = other.Snapshot(); paper.Canvas.DrawImage(one, shot++ * 165, 0); }
            }
            return n;
        }
        int still = Frames(9); v.Track = v.Track with { Playing = true }; int moves = Frames(0);
        check($"the arm comes down in {moves} pictures and then nothing moves ({still} before)", still <= 3 && moves is > 20 and < 150);
        Save(paper, folder("widgets-arm"));
        check("the wave of a record that plays isn't drawn again", v.WidgetLooks(record, Now) == v.WidgetLooks(record, Now.AddMinutes(1)));
    }
    sealed class InCulture : IDisposable { readonly CultureInfo _was = CultureInfo.CurrentCulture; public InCulture(string name) => CultureInfo.CurrentCulture = new(name); public void Dispose() => CultureInfo.CurrentCulture = _was; }

    static void Grid(Action<string, bool> check)
    {
        check("stocks: the change is against the day before, and one day's line is that day only", Quote.Read("A", [("2026-12-28 10:00:00", 110), ("2026-12-28 09:45:00", 105), ("2026-12-24 15:45:00", 100)], true) is { Price: 110, Line: [105, 110] } q && Math.Abs(q.Change - 10) < 0.001);
        check("stocks: nothing from no prices", Quote.Read("A", [], true) == null);
        check("stocks: what can't be a symbol", NotchView.Symbol(" brk.b ") == "BRK.B" && NotchView.Symbol("a b") == null && NotchView.Symbol("") == null);
        const double wide = 1600, high = 1000;
        SKSize S(int size) => NotchView.WidgetSize(size);
        SKRect R(double x, double y, int size) => WidgetGrid.At(x, y, size);
        check("let go near the corner it goes to 44 from it", WidgetGrid.Settle(49, 38, S(1), [], wide, high) == (44, 44));
        var one = R(44, 44, 1);
        check("below another one there are 16 between them, in line", WidgetGrid.Settle(50, 226, S(0), [one], wide, high) == (44, 220));
        check("and beside it", WidgetGrid.Settle(404, 40, S(0), [one], wide, high) == (396, 44));
        check("in line at the right too", WidgetGrid.Settle(228, 215, S(0), [one], wide, high) == (220, 220));
        check("the right edge has the same distance", WidgetGrid.Settle(1215, 300, S(1), [], wide, high).X == 1600 - 44 - 336);
        var taken = WidgetGrid.Settle(60, 60, S(1), [one], wide, high);
        check("on top of another one it goes beside it", !R(taken.X, taken.Y, 1).IntersectsWith(one) && Math.Min(Math.Abs(taken.X - 396), Math.Abs(taken.Y - 220)) < 1);
        check("it can't leave the screen", WidgetGrid.Settle(-500, 5000, S(1), [], wide, high) is (12, 1000 - 160 - 12) && WidgetGrid.Settle(9999, -50, S(1), [], wide, high) is (1600 - 336 - 12, 12));
        check("nor a screen that is smaller than it", WidgetGrid.Settle(50, 50, S(1), [], 300, 120) is { X: >= 0, Y: >= 0 });
        // Many of them, dropped anywhere.
        var random = new Random(5); bool free = true, grid = true; double slowest = 0;
        for (int round = 0; round < 30; round++)
        {
            var all = new List<SKRect>();
            for (int i = 0; i < 14; i++)
            {
                int size = random.Next(3); var clock = Stopwatch.StartNew();
                var (x, y) = WidgetGrid.Settle(random.Next(-100, 1600), random.Next(-100, 1000), S(size), all, wide, high);
                slowest = Math.Max(slowest, round == 0 ? 0 : clock.Elapsed.TotalMilliseconds);
                var at = R(x, y, size); var room = SKRect.Inflate(at, 15, 15);
                free &= !all.Any(o => o.IntersectsWith(room)); grid &= at.Left >= 0 && at.Top >= 0 && at.Right <= wide && at.Bottom <= high; all.Add(at);
            }
        }
        check($"dropped anywhere, 14 of them never touch and stay on the screen (the slowest took {slowest:0.0} ms)", free && grid);
        var some = new List<SKRect>(); for (int i = 0; i < 12; i++) { var (x, y) = WidgetGrid.Free(S(i % 3), some, wide, high); some.Add(R(x, y, i % 3)); }
        check("new ones come from the right, 16 apart", some[0].Right == wide - 44 && some[0].Top == 44 && some.All(a => some.Count(b => b.IntersectsWith(SKRect.Inflate(a, 15, 15))) == 1));

        // Screens.
        Widget[] widgets = [new("a", "clock", 0, 44, 44), new("b", "pc", 0, 44, 44, "two"), new("c", "note", 1, 900, 700, "two")];
        var both = WidgetGrid.Lay(widgets, ["one", "two"], [(wide, high), (1920, 1080)]);
        check("each is on its own screen", both.Single(w => w.Widget.Id == "a").Screen == 0 && both.Where(w => w.Screen == 1).Count() == 2 && both.All(w => (w.X, w.Y) == (w.Widget.X, w.Widget.Y)));
        var alone = WidgetGrid.Lay(widgets, ["one"], [(wide, high)]);
        check("without its screen it's on the main one, beside what is there", alone.Count == 3 && alone.All(w => w.Screen == 0) && (alone[0].X, alone[0].Y) == (44, 44) && alone.All(a => alone.Count(b => R(b.X, b.Y, b.Widget.Size).IntersectsWith(SKRect.Inflate(R(a.X, a.Y, a.Widget.Size), 15, 15))) == 1));
        check("and back at its old place later", WidgetGrid.Lay([.. alone.Select(w => w.Widget)], ["one", "two"], [(wide, high), (1920, 1080)]).Single(w => w.Widget.Id == "c") is { Screen: 1, X: 900, Y: 700 });
        var smaller = WidgetGrid.Lay([new("a", "clock", 1, 1220, 44), new("b", "pc", 1, 850, 44)], ["one"], [(1024, 700)]);
        check("on a screen that became smaller they still don't touch", !R(smaller[0].X, smaller[0].Y, 1).IntersectsWith(R(smaller[1].X, smaller[1].Y, 1)) && smaller.All(w => w.X + 336 <= 1024));
    }

    static void Page(string output, Action<string, bool> check, SKImage art)
    {
        var v = Full(art); v.Open = true; v.Go(FaceUnlock.Notch.Page.Desktop);
        check("the notch has no page about the desktop any more", v.Page != FaceUnlock.Notch.Page.Desktop && !v.TabRow.Contains(FaceUnlock.Notch.Page.Desktop) && !v.TabRest.Contains(FaceUnlock.Notch.Page.Desktop));

        using var bench = new SettingsWindow.Bench();
        var w = bench.V; w.GoWindow("Widgets"); bench.Settle();
        bool There(Do what, int which) => w.WindowHots.Any(h => h.Hot.What == what && h.Hot.Which == which);
        bool Reach(Do what, int which) { w.WindowWheel(100); bench.Settle(); for (int i = 0; i < 40; i++) { if (There(what, which)) return true; w.WindowWheel(-2); bench.Settle(); } return false; }
        bench.Save(Path.Combine(output, "widgets-page.png"));
        check("every kind can be added in Settings", Enumerable.Range(0, NotchView.WidgetKinds.Length).All(i => Reach(Do.WidgetPick, i)));
        bench.S.Widgets = [new("1", "clock", 0, 44, 44), new("2", "weather", 1, 700, 44), new("3", "countdown", 0, 44, 500)];
        w.WindowWheel(100); bench.Settle(); bench.Save(Path.Combine(output, "widgets-page-three.png"));
        check("the countdown's day can be typed there", Reach(Do.Window, NotchView.WinCount));
        w.CountDay.Text = "no day"; check("a text without a day is turned down", w.TakeCountDay() == null);
        w.CountDay.Text = "Trip, June 12"; check("and Set can be pressed once something is typed", Reach(Do.Window, NotchView.WinCountSet));
        check("a day with a name is taken by the countdown", w.TakeCountDay() is { } more && more.EndsWith("|Trip") && bench.S.Widgets[2].More == more && w.CountDay.Text == "");

        // Everything about one widget can be changed, and put back.
        w.Styled = "2";
        Widget? Change(int what, int value = 0) { var now = w.Restyled(NotchView.Styling(what, value)); if (now != null) bench.S.Widgets[1] = now; return now; }
        check("its shape, size, surface and colors can be changed", Change(NotchView.StyleShape, 2)?.Size == 2 && Change(NotchView.StyleZoom, 5)?.Zoom == 150 && Change(NotchView.StyleSurface, 2)?.Surface == 1
            && Change(NotchView.StyleCard, 11)?.Colour == 0x1D2B4F && Change(NotchView.StyleInk, 2)?.Ink == 0xE6D8C8 && NotchView.SizeOf(bench.S.Widgets[1]) == new SKSize(504, 192));
        var saved = System.Text.Json.JsonSerializer.Deserialize<Widget>(System.Text.Json.JsonSerializer.Serialize(bench.S.Widgets[1]));
        var old = System.Text.Json.JsonSerializer.Deserialize<Widget>("{\"Id\":\"a\",\"Kind\":\"clock\",\"Size\":0,\"X\":1,\"Y\":2}");
        check("they are kept, and one from before is as it was", saved == bench.S.Widgets[1] && old is { Zoom: 100, Colour: -1, Ink: -1 });
        bench.Settle(); w.WindowWheel(100); bench.Settle(); bench.Save(Path.Combine(output, "widgets-page-styled.png"));
        check("the choices are on the page", Reach(Do.WidgetStyle, NotchView.Styling(NotchView.StyleShape, 1)) && Reach(Do.WidgetStyle, NotchView.Styling(NotchView.StyleInk, 3)) && Reach(Do.WidgetStyle, NotchView.Styling(NotchView.StyleReset)));
        bench.Save(Path.Combine(output, "widgets-page-choices.png"));
        check("and it can go back to how it came", Change(NotchView.StyleReset) is { Zoom: 100, Colour: -1, Ink: -1, Surface: null, Size: 1 });
        w.WidgetGroup = 3; check("a group shows only its own", w.WidgetsFound.Select(i => NotchView.WidgetKinds[i]).SequenceEqual(["battery", "pc", "performance", "rings", "network", "disk", "usage"]));
        w.WidgetGroup = 0; w.WidgetSeek.Text = "clock"; check("and typing finds by name", w.WidgetsFound.Count == 2);
        w.WindowWheel(100); bench.Settle(); Reach(Do.WidgetPick, 0); bench.Save(Path.Combine(output, "widgets-page-found.png"));
        w.WidgetSeek.Text = "";
        bench.S.Widgets.Add(new("s", "stocks", 0, 44, 44)); bench.Settle();
        w.WindowWheel(100); bench.Settle();
        check("stocks: its choices are on the page once it is there", Reach(Do.StockKey, 0) && Reach(Do.StockPick, 0) && Reach(Do.StockDrop, 0));
        bench.Save(Path.Combine(output, "widgets-page-stocks.png"));
        check("pages of the notch can be pinned as widgets", NotchView.PinKind(FaceUnlock.Notch.Page.Music) == "music" && NotchView.PinKind(FaceUnlock.Notch.Page.Calendar) == "calendar" && NotchView.PinKind(FaceUnlock.Notch.Page.Mirror) == null);
    }

    static void Extras(string output, SKImage art)
    {
        var v = Full(art);
        v.Load = (0.37, 0.64); v.Space = (212_000_000_000, 512_000_000_000); v.PcPast.Net = (12_400_000, 830_000);
        (v.Settings.StockKey, v.Settings.Stocks) = ("kept", ["AAPL", "MSFT", "NVDA"]);
        v.Quotes[("AAPL", "1D")] = new("AAPL", 271.2, 1.25, [268f, 269f, 268.5f, 270f, 269.6f, 271.2f]);
        v.Quotes[("MSFT", "1D")] = new("MSFT", 486.4, -0.62, [490f, 489f, 488f, 489.5f, 487f, 486.4f]);
        v.Quotes[("NVDA", "1D")] = new("NVDA", 189.05, 5.4, [180f, 182f, 185f, 184f, 188f, 189.05f]);
        v.Limits = [new("Claude", 42, null, 18, null), new("Codex", 91, null, null, null)];
        string[] kinds = ["day", "next", "rings", "network", "disk", "stocks", "usage"];
        using var s = SKSurface.Create(new SKImageInfo(1180, 7 * 192 + 16));
        s.Canvas.Clear(new SKColor(58, 74, 104));
        for (int row = 0; row < kinds.Length; row++)
        {
            float x = 16;
            foreach (int size in new[] { 0, 1, 2 })
            {
                var w = new Widget("t", kinds[row], size, 0, 0);
                var box = NotchView.WidgetSize(size);
                s.Canvas.Save(); s.Canvas.Translate(x, 16 + row * 192);
                v.DrawWidgetPlate(s.Canvas, w, box, SKRect.Create(box), null);
                v.DrawWidget(s.Canvas, w, Now);
                s.Canvas.Restore();
                x += box.Width + 16;
            }
            var own = new Widget("t", kinds[row], 0, 0, 0, Colour: 0xE6D8C8, Ink: 0x3A3732);
            s.Canvas.Save(); s.Canvas.Translate(x, 16 + row * 192);
            v.DrawWidgetPlate(s.Canvas, own, new(160, 176), SKRect.Create(160, 176), null);
            v.DrawWidget(s.Canvas, own, Now);
            s.Canvas.Restore();
        }
        using var file = File.Create(Path.Combine(output, "widgets-new.png"));
        s.Snapshot().Encode(SKEncodedImageFormat.Png, 90).SaveTo(file);
    }

    static void Cost(Action<string, bool> check, SKImage art)
    {
        var v = Full(art);
        // Four phones held in four ways took the same picture: red above, blue below.
        bool upright = true; var file = Path.Combine(Path.GetTempPath(), "widgets-held.jpg");
        foreach (int held in new[] { 1, 3, 6, 8 })
        {
            using var lies = SKSurface.Create(new SKImageInfo(64, 64)); var c = lies.Canvas; c.Clear(SKColors.Blue); using var red = new SKPaint { Color = SKColors.Red };
            c.DrawRect(held switch { 1 => new SKRect(0, 0, 64, 32), 3 => new SKRect(0, 32, 64, 64), 6 => new SKRect(0, 0, 32, 64), _ => new SKRect(32, 0, 64, 64) }, red);
            var jpg = lies.Snapshot().Encode(SKEncodedImageFormat.Jpeg, 95).ToArray();
            byte[] note = [0xFF, 0xE1, 0, 34, .. "Exif\0\0"u8, .. "MM"u8, 0, 42, 0, 0, 0, 8, 0, 1, 1, 0x12, 0, 3, 0, 0, 0, 1, 0, (byte)held, 0, 0, 0, 0, 0, 0];
            File.WriteAllBytes(file, [.. jpg[..2], .. note, .. jpg[2..]]);
            using var read = NotchView.ReadPhoto(file, 60, 40)!; using var dots = SKBitmap.FromImage(read);
            upright &= read.Width == 60 && read.Height == 40 && dots.GetPixel(30, 5) is { Red: > 200, Blue: < 60 } && dots.GetPixel(30, 35) is { Red: < 60, Blue: > 200 };
        }
        File.Delete(file); check("a photo stands upright, however the phone was held", upright);
        using var s = SKSurface.Create(new SKImageInfo(680, 360)); s.Canvas.Scale(2);
        var all = NotchView.WidgetKinds.Select(k => new Widget("t", k, 1, 0, 0)).ToArray();
        foreach (var w in all) v.DrawWidget(s.Canvas, w, Now, art);
        foreach (var w in all)
        {
            var clock = Stopwatch.StartNew(); const int times = 60;
            for (int i = 0; i < times; i++) { v.DrawWidget(s.Canvas, w, Now, art); s.Canvas.Flush(); }
            Console.WriteLine($"     drawing {w.Kind} at 2x: {clock.Elapsed.TotalMilliseconds / times:0.00} ms");
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread(); var looks = Stopwatch.StartNew(); const int rounds = 4000; int sum = 0;
        for (int i = 0; i < rounds; i++) foreach (var w in all) sum += v.WidgetLooks(w, Now);
        double each = looks.Elapsed.TotalMilliseconds * 1000 / rounds;
        Console.WriteLine($"     at rest, looking whether one of all kinds has changed: {each:0.0} µs and {(GC.GetAllocatedBytesForCurrentThread() - bytes) / rounds} bytes ({sum & 1}), so {each * 4 / 10000:0.0000}% of a core four times a second");

        // ---- taking things off the desktop ----
        var there = new Settings { Desk = true, DeskStyle = 2, WallMoves = true, Wall = "own", WallBefore = "old\t10,0", WallOwn = "mine.jpg", WallDim = 20, Widgets = [new("a", "clock", 0, 0, 0)], WidgetsLocked = true };
        there.Looks.Add(ReadyLooks.Of(there, "Mine"));
        var off = new NotchView { Settings = there };
        off.TakeDesk();
        off.Step(0.5);
        bool gone = !there.Desk;
        off.Undo();
        check("the clock can be taken off, and undo brings it back", gone && there.Desk);
        there.ResetDesktop();
        check("reset desktop keeps locked widgets and clock, and stops the rest", there.Widgets.Count == 1 && there.Desk && there.WidgetsLocked && !there.WallMoves && there.Wall == "");
        ReadyLooks.PutOn(there, ReadyLooks.Of(there, "Empty") with { Widgets = [], Desk = false });
        check("a look can't take locked widgets or the clock away", there.Widgets.Count == 1 && there.Desk);
        (there.WidgetsLocked, there.Wall, there.WallMoves, there.WallDim) = (false, "own", true, 20);
        there.ResetDesktop();
        var back = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(there))!;
        check("reset desktop leaves no widget, clock or moving wallpaper, also after a restart", back.Widgets.Count == 0 && !back.Desk && !back.WallMoves && back.Wall == "" && back.WallDim == 0 && back.DeskStyle == 0 && !back.WidgetsLocked && back.LookBefore == null);
        check("reset desktop keeps saved looks, their own picture, and the old wallpaper until it's back", back.Looks.Count == 1 && back.WallOwn == "mine.jpg" && back.WallBefore != "");
        var ours = Path.Combine("data", "Wallpaper");
        check("only a wallpaper we hung is replaced", Settings.HungByUs([Path.Combine(ours, "a.jpg")], ours, "a", "") && Settings.HungByUs(["mine.jpg"], ours, "own", "mine.jpg")
            && !Settings.HungByUs(["theirs.jpg"], ours, "a", "mine.jpg") && !Settings.HungByUs(["mine.jpg"], ours, "", "mine.jpg"));
    }
}
