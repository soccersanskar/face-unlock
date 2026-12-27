using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The three places of the closed notch: dotnet run -c Release -- output-folder places</summary>
static class Places
{
    const int S = 2, Wide = 560;
    static int _failed;
    static void Check(string what, bool ok) { Console.WriteLine((ok ? "ok   " : "FAIL ") + what); if (!ok) _failed++; }
    static readonly DateTime Now = new(2026, 12, 26, 8, 46, 0);

    static void Run(NotchView v, double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) { v.Step(1 / 60.0); } }
    static NotchView View(Slot left, Slot middle, Slot right, Action<NotchView>? more = null)
    {
        var v = new NotchView { Clock = Now, Power = new(98, true, 0), Weather = new(57, 2, true, "Springfield") };
        (v.Settings.Left, v.Settings.Middle, v.Settings.Right, v.Settings.DateAs) = (left, middle, right, 1);
        more?.Invoke(v);
        Draw(v).Dispose();
        for (int i = 0; i < 200; i++) { v.Step(1 / 60.0); if (i % 4 == 0) Draw(v).Dispose(); }
        return v;
    }
    static SKBitmap Draw(NotchView v)
    {
        var b = new SKBitmap(new SKImageInfo(Wide * S, 40 * S));
        using var g = new SKCanvas(b);
        g.Clear(SKColors.Black); g.Scale(S); g.Translate(Wide / 2f, 0);
        v.Draw(g);
        return b;
    }
    /// <summary>How far the first and the last thing are from the ends of the notch, and the groups between them.</summary>
    static (double Left, double Right, List<(double From, double To)> Things) Seen(NotchView v)
    {
        using var b = Draw(v);
        double half = v.Goal.Width / 2;
        var things = new List<(double From, double To)>();
        for (int x = 0; x < b.Width; x++)
        {
            double at = (x + 0.5) / S - Wide / 2.0;
            if (Math.Abs(at) > half - 4) continue;
            bool lit = false;
            for (int y = 7 * S; y < 26 * S && !lit; y++) { var c = b.GetPixel(x, y); lit = Math.Max(c.Red, Math.Max(c.Green, c.Blue)) > 70; }
            if (!lit) continue;
            if (things.Count > 0 && at - things[^1].To < 13) things[^1] = (things[^1].From, at); else things.Add((at, at));
        }
        return things.Count == 0 ? (0, 0, things) : (things[0].From + half, half - things[^1].To, things);
    }
    static Track Song(string title, SKImage art) => new(title, "The Made-Up Band", art, true, TimeSpan.FromSeconds(91), TimeSpan.FromSeconds(243), Now.ToUniversalTime(), true, true, true);

    public static int All(string output)
    {
        using var paint = SKSurface.Create(new SKImageInfo(64, 64)); paint.Canvas.Clear(new SKColor(240, 120, 90)); using var art = paint.Snapshot();
        void Mic(NotchView v) => v.InUse = ("Zoom", null);
        const string longOne = "He Let His Rocket Fly Over The Mountains";
        var cases = new (string Name, NotchView View, int Things)[]
        {
            ("time", View(Slot.Nothing, Slot.Clock, Slot.Nothing), 1),
            ("time, mic", View(Slot.Nothing, Slot.Clock, Slot.Nothing, Mic), 1),
            ("battery at the right", View(Slot.Nothing, Slot.Nothing, Slot.Battery), 1),
            ("battery, mic", View(Slot.Nothing, Slot.Battery, Slot.Nothing, Mic), 1),
            ("only mic", View(Slot.Nothing, Slot.Nothing, Slot.Nothing, Mic), 1),
            ("date battery battery", View(Slot.Date, Slot.Battery, Slot.Battery), 2),
            ("time date date, mic", View(Slot.Clock, Slot.Date, Slot.Date, Mic), 2),
            ("date time battery", View(Slot.Date, Slot.Clock, Slot.Battery), 3),
            ("date time battery, mic", View(Slot.Date, Slot.Clock, Slot.Battery, Mic), 3),
            ("date and time twice", View(Slot.Date, Slot.Both, Slot.Clock), 1),
            ("song", View(Slot.Nothing, Slot.Clock, Slot.Nothing, v => v.Track = Song(longOne, art)), 0),
            ("song, wide", View(Slot.Date, Slot.Clock, Slot.Battery, v => { v.Track = Song(longOne, art); v.Settings.Width = 2; }), 0),
            ("short song", View(Slot.Date, Slot.Clock, Slot.Battery, v => v.Track = Song("Paper Boats", art)), 0),
            ("song, mic", View(Slot.Nothing, Slot.Clock, Slot.Nothing, v => { v.Track = Song(longOne, art); Mic(v); }), 0),
            ("song, date in the middle", View(Slot.Nothing, Slot.Date, Slot.Nothing, v => v.Track = Song(longOne, art)), 0),
            ("song, with the time", View(Slot.Nothing, Slot.Clock, Slot.Nothing, v => { v.Track = Song(longOne, art); v.Settings.SongClock = true; }), 0),
            ("starts with a song", First(art), 0),
        };
        using var sheet = SKSurface.Create(new SKImageInfo(Wide * S, cases.Length * 52 * S));
        sheet.Canvas.Clear(new SKColor(70, 74, 84));
        for (int i = 0; i < cases.Length; i++)
        {
            var (name, v, many) = cases[i];
            var (left, right, things) = Seen(v);
            sheet.Canvas.Save(); sheet.Canvas.Scale(S); sheet.Canvas.Translate(Wide / 2f, i * 52); v.Draw(sheet.Canvas); sheet.Canvas.Restore();
            Text.Draw(sheet.Canvas, name, 6, (i * 52 + 46) * S, 20, SKColors.White, 0.8);
            string how = $"{name}: {v.Goal.Width:0} wide, {left:0.0} and {right:0.0} from the ends, {string.Join(" ", things.Select(t => $"{t.From:0}..{t.To:0}"))}";
            // A letter can begin a little further in than its room.
            Check(how, things.Count > 0 && Math.Abs(left - right) <= (many == 3 ? 27 : 2.6) && left >= 13 && (many == 0 || things.Count == many));
            if (many == 3) Check("  the same gaps beside the middle", Math.Abs(things[1].From - things[0].To - (things[2].From - things[1].To)) < 3);
            if (many == 0 && !name.Contains("time") && !name.Contains("short") && !name.Contains("date")) Check("  the title goes up to the bars", things[^1].To - things[^1].From > 150 || things.Count > 1 && things[^1].From - things[^2].To < 24);
        }
        using (var i = sheet.Snapshot()) using (var d = i.Encode(SKEncodedImageFormat.Png, 90)) File.WriteAllBytes(Path.Combine(output, "places.png"), d.ToArray());

        // Choosing what is elsewhere already.
        var s = new Settings(); int lf = Settings.Find("Left"), mid = Settings.Find("Middle"), rt = Settings.Find("Right"); s.Rest = 2;
        var rows = Settings.Rows; int Of(string n) => Array.IndexOf(rows[lf].Choices!, n);
        rows[mid].Set(s, Of("Battery")); Check("choosing what is elsewhere swaps the two", (s.Left, s.Middle, s.Right) == (Slot.Date, Slot.Battery, Slot.Clock));
        rows[lf].Set(s, Of("Date and time")); Check("the date and time leaves neither beside it", (s.Left, s.Middle, s.Right) == (Slot.Both, Slot.Battery, Slot.Date) || (s.Left, s.Middle, s.Right) == (Slot.Both, Slot.Battery, Slot.Nothing));
        s.Rest = 0; int now = rows[lf].Get(s); var seen = new List<string>(); do { now = rows[lf].Beyond(s, now, 1); seen.Add(rows[lf].Choices![now]); } while (now != rows[lf].Get(s) && seen.Count < 20);
        Check("the arrows pass over it: " + string.Join(", ", seen), !seen.Contains("Clock") && !seen.Contains("Date and time") && seen.Contains("Battery") && seen[^1] == "Nothing");

        // The wave.
        var p = View(Slot.Nothing, Slot.Clock, Slot.Nothing, v => { v.Track = Song(longOne, art); v.Open = true; v.Go(Page.Music); });
        Check("the song has the music page", p.Dancing);
        using var wave = SKSurface.Create(new SKImageInfo(Wide * S, 3 * 250 * S)); wave.Canvas.Clear(new SKColor(70, 74, 84));
        for (int k = 0; k < 3; k++)
        {
            if (k == 1) Run(p, 0.8);
            if (k == 2) { p.Track = p.Track! with { Playing = false }; for (int i = 0; i < 60; i++) { p.Step(1 / 60.0); Tall(p).Dispose(); } }
            wave.Canvas.Save(); wave.Canvas.Scale(S); wave.Canvas.Translate(Wide / 2f, k * 250); p.Draw(wave.Canvas); wave.Canvas.Restore();
        }
        using (var i = wave.Snapshot()) using (var d = i.Encode(SKEncodedImageFormat.Png, 90)) File.WriteAllBytes(Path.Combine(output, "wave.png"), d.ToArray());
        Run(p, 6); Check("a pause lies still", !p.Dancing);
        Console.WriteLine(_failed == 0 ? "all ok" : _failed + " failed");
        return _failed;

        static SKBitmap Tall(NotchView v) { var b = new SKBitmap(new SKImageInfo(Wide, 250)); using var g = new SKCanvas(b); g.Translate(Wide / 2f, 0); v.Draw(g); return b; }
        // The app starts while something plays already.
        static NotchView First(SKImage art) => View(Slot.Nothing, Slot.Clock, Slot.Nothing, v => v.Track = Song(longOne, art));
    }
}
