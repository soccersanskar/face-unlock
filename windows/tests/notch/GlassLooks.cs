using System.Diagnostics;
using System.Globalization;
using FaceUnlock.Notch;
using SkiaSharp;

/// Real pictures of both glasses on everything they are used for, and whether they look and move the way they should.
static class GlassLooks
{
    const float S = 2, W = 1000, H = 620;
    static readonly DateTime At = new(2026, 12, 26, 20, 41, 0, DateTimeKind.Local);
    static readonly string[] Names = ["", "", "Frosted", "Liquid glass"];

    static SKImage Wall(string id, string? large)
    {
        var file = large != null && File.Exists(Path.Combine(large, id + ".webp")) ? Path.Combine(large, id + ".webp") : Path.Combine(Wallpapers.Folder, id + ".webp");
        return Wallpapers.Read(file, (int)(W * S), (int)(H * S))!;
    }

    static NotchView Notch(int surface, SKImage art, Behind? behind)
    {
        var utc = At.ToUniversalTime();
        var v = new NotchView { Clock = At, Power = new(82, false, 9000), Volume = (0.72, false), Brightness = 0.6, Wifi = true, Network = "Home", BluetoothOn = true, CanTape = true, Weather = new(17, 2, true, "Springfield") { Hours = [.. Enumerable.Range(0, 12).Select(i => new WeatherHour(At.Date.AddHours(20 + i), 16 + 4 * Math.Sin(i / 2.0), i is 0 or 1 or 5 ? 2 : 0, i < 1, 10))] } };
        v.Track = new("Paper Boats", "Nora Lind", art, true, TimeSpan.FromSeconds(70), TimeSpan.FromMinutes(3), utc, true, true, true);
        v.Gadgets = [new("Buds", "headphones", 80)];
        v.Settings = new() { Surface = surface, Made = 7 };
        v.Settings.Reminders = [new("Finish the physics lab", utc.AddHours(3)), new("Call Anna", utc.AddHours(5))];
        v.Beneath = behind;
        return v;
    }
    static void Run(NotchView v, double seconds, SKCanvas? on = null)
    {
        using var scratch = SKSurface.Create(new SKImageInfo(60, 60));
        for (double t = 0; t < seconds; t += 1 / 60.0) { v.Clock = v.Clock.AddSeconds(1 / 60.0); v.Step(1 / 60.0); v.Stands(W / 2 * S, 0); v.Draw(on ?? scratch.Canvas); }
    }
    static SKSurface Paper(SKImage? wall) { var s = SKSurface.Create(new SKImageInfo((int)(W * S), (int)(H * S))); if (wall != null) s.Canvas.DrawImage(wall, 0, 0); s.Canvas.Scale(S); return s; }
    static void On(SKSurface s, NotchView v) { s.Canvas.Save(); s.Canvas.Translate(W / 2, 0); v.Stands(W / 2 * S, 0); v.Draw(s.Canvas); s.Canvas.Restore(); }

    static readonly (string Name, SKRect Part)[] Things = [("closed", SKRect.Create(330, 0, 340, 90)), ("popup", SKRect.Create(290, 0, 420, 170)), ("home", SKRect.Create(220, 0, 560, 310)), ("controls", SKRect.Create(220, 0, 560, 520)), ("widgets", SKRect.Create(20, 60, 400, 420)), ("dock", SKRect.Create(110, 480, 780, 140)), ("sidebar", SKRect.Create(30, 20, 520, 580))];

    static SKSurface Shot(string thing, int surface, SKImage wall, Behind behind, SKImage art)
    {
        var s = Paper(wall);
        var g = s.Canvas;
        switch (thing)
        {
            case "widgets":
            {
                var v = Notch(surface, art, behind);
                foreach (var w in new[] { new Widget("a", "weather", 1, 44, 90), new Widget("b", "calendar", 0, 44, 266), new Widget("c", "battery", 0, 220, 266) })
                {
                    var size = NotchView.WidgetSize(w.Size);
                    g.Save(); g.Translate((float)w.X, (float)w.Y);
                    using (var shape = NotchView.WidgetShape(size.Width, size.Height)) Surfaces.Shade(g, shape, surface);
                    v.DrawWidgetPlate(g, w, size, SKRect.Create((float)w.X, (float)w.Y, size.Width, size.Height), behind);
                    v.DrawWidget(g, w, At);
                    g.Restore();
                }
                break;
            }
            case "dock":
            {
                var d = new NotchView.DockView { Settings = new() { Surface = surface }, Screen = new(W, H), Clock = At, Power = new(82, false, 9000), Behind = behind, Track = new("Paper Boats", "Nora Lind", art, true, default, TimeSpan.FromMinutes(3), At, true, true, true) };
                d.Apps = [new(DockApp.Start, "Start", null, true, []), new(DockApp.Search, "Search", null, true, []), new("photos", "Photos", art, true, [new(1, "Photos")], true), new(DockApp.Bin, "Bin", null, true, [])];
                for (int i = 0; i < 60; i++) { d.Step(1 / 60.0); using var x = Paper(null); d.Draw(x.Canvas); }
                d.Draw(g);
                break;
            }
            case "sidebar":
            {
                var v = NotchView.ForSettings(new() { Surface = surface, Made = 7, Wall = "calm-lantern-pagoda" });
                (v.WindowTall, v.Clock, v.SideBehind, v.SideAt, v.Calm) = (680, At, behind, new(60, 40), true);
                v.Walls = _walls ??= [.. Enumerable.Range(0, Wallpapers.All.Length).Select(i => Wallpapers.Preview(i, 288, 180))];
                g.Translate(60, 40);
                for (int i = 0; i < 8; i++) { v.StepWindow(0.2); if (i < 7) { using var x = Paper(null); v.DrawWindow(x.Canvas); } else v.DrawWindow(g); }
                v.FreeWindow();
                break;
            }
            default:
            {
                var v = Notch(surface, art, behind);
                if (thing == "closed") { v.Settings.Split = true; v.Timer.Start(v.Clock.ToUniversalTime()); }
                if (thing == "popup") { v.Settings.AppColour = false; v.ShowAlert(new("Messages", "Anna", "Are you coming tonight? We start at seven.", "", null, "bell"), 60); }
                if (thing is "home" or "controls") { v.Open = true; v.Go(thing == "home" ? Page.Home : Page.Quick); }
                Run(v, 2.2);
                On(s, v);
                break;
            }
        }
        g.Flush();
        return s;
    }
    static SKImage?[]? _walls;

    public static void All(string output, string? large, SKImage art, Action<string, bool> check)
    {
        CultureInfo.CurrentCulture = new("en-US");
        var walls = new[] { ("clouds", "anime-dragon-rider"), ("snow", "calm-bonsai"), ("temple", "calm-evening-temple"), ("lake", "calm-lantern-pagoda") }.Select(w => (w.Item1, Wall(w.Item2, large))).ToArray();
        foreach (var (thing, part) in Things)
        {
            // Frosted at the left, liquid beside it, the wallpapers down.
            using var sheet = SKSurface.Create(new SKImageInfo((int)(2 * part.Width * S + 8), (int)(walls.Length * (part.Height * S + 8) - 8)));
            for (int w = 0; w < walls.Length; w++)
                foreach (int k in new[] { 2, 3 })
                {
                    using var behind = new Behind(walls[w].Item2, S).Ready(k);
                    using var one = Shot(thing, k, walls[w].Item2, behind, art);
                    using var i = one.Snapshot();
                    var from = SKRect.Create(part.Left * S, part.Top * S, part.Width * S, part.Height * S);
                    sheet.Canvas.DrawImage(i, from, SKRect.Create((k - 2) * (part.Width * S + 8), w * (part.Height * S + 8), from.Width, from.Height));
                }
            using var all = sheet.Snapshot(); using var d = all.Encode(SKEncodedImageFormat.Jpeg, 90);
            File.WriteAllBytes(Path.Combine(output, $"glass-{thing}.jpg"), d.ToArray());
        }
        Differ(walls, check);
        Moves(output, walls[3].Item2, art, check);
    }

    // ---- can they be mixed up ----

    static SKBitmap Plate(int surface, Behind behind, SKRect at, float dots, bool moving = false, int tint = 0)
    {
        var b = new SKBitmap(new SKImageInfo((int)(at.Width * S), (int)(at.Height * S), SKColorType.Bgra8888, SKAlphaType.Premul));
        using var g = new SKCanvas(b);
        g.Clear(SKColors.Black.WithAlpha(0)); g.Scale(S);
        using var shape = NotchView.WidgetShape(at.Width, at.Height);
        Surfaces.Fill(g, shape, new(surface, new() { Surface = surface, Tint = tint }, at, 28, 28, false, 1, behind, Moving: moving));
        return b;
    }
    static double Light(SKColor c) => 0.2126 * c.Red + 0.7152 * c.Green + 0.0722 * c.Blue;
    /// How much a picture changes from one point to the next: what can still be seen of what is behind.
    static double Detail(SKBitmap b, SKRect part)
    {
        double sum = 0; int n = 0;
        for (int y = (int)(part.Top * S); y < part.Bottom * S; y += 3) for (int x = (int)(part.Left * S); x < part.Right * S - 8; x += 3) { sum += Math.Abs(Around(x + 8, y) - Around(x, y)); n++; }
        return sum / n;
        // Of some dots together, as the grain of frosted glass isn't something behind it.
        double Around(int x, int y) { double all = 0; for (int j = 0; j < 6; j++) for (int i = 0; i < 6; i++) all += Light(b.GetPixel(x + i, y + j)); return all / 36; }
    }

    static void Differ((string Name, SKImage Picture)[] walls, Action<string, bool> check)
    {
        foreach (var (name, wall) in walls)
        {
            using var behind = new Behind(wall, S).Ready(3);
            var at = SKRect.Create(300, 200, 336, 160);
            using var frosted = Plate(2, behind, at, S); using var liquid = Plate(3, behind, at, S);
            // The edge is measured with the tint, where the glass is darkened: clear glass is as bright inside as what is behind.
            using var tinted = Plate(3, behind, at, S, tint: 100);
            double apart = 0, rimF = 0, rimL = 0; int n = 0;
            for (int y = 20; y < at.Height * S - 20; y += 5) for (int x = 20; x < at.Width * S - 20; x += 5) { var (p, q) = (frosted.GetPixel(x, y), liquid.GetPixel(x, y)); apart += (Math.Abs(p.Red - q.Red) + Math.Abs(p.Green - q.Green) + Math.Abs(p.Blue - q.Blue)) / 3.0; n++; }
            // The line on the edge beside what is just inside it, at the upper left.
            for (int i = 0; i < 40; i++) { int x = 80 + i * 4; rimF += Light(frosted.GetPixel(x, 0)) - Light(frosted.GetPixel(x, 8)); rimL += Light(tinted.GetPixel(x, 0)) - Light(tinted.GetPixel(x, 8)); }
            var middle = SKRect.Create(24, 24, at.Width - 48, at.Height - 48);
            double df = Detail(frosted, middle), dl = Detail(liquid, middle);
            Console.WriteLine($"  {name,-7} apart {apart / n:0.0} of 255   detail seen through: frosted {df:0.00}, liquid {dl:0.00} ({dl / Math.Max(df, 0.01):0.0} times)   edge: frosted {rimF / 40:0}, liquid {rimL / 40:0}");
            check($"{name}: liquid is clear and frosted is not", dl > 2 * df && rimL > 1.7 * rimF); // the colours may be alike over a sky, what tells them apart is what can be seen through and the edge
            check($"{name}: only liquid has a bright edge", rimL > rimF * 1.4);
            // While it moves it has a quarter of the dots. Nobody may see when it gets all of them.
            using var rough = Plate(3, behind, at, S, true); double most = 0, mean = 0; n = 0;
            for (int y = 4; y < at.Height * S - 4; y++) for (int x = 60; x < at.Width * S - 60; x++) { double d = Math.Abs(Light(rough.GetPixel(x, y)) - Light(liquid.GetPixel(x, y))); most = Math.Max(most, d); mean += d; n++; }
            Console.WriteLine($"          from moving to resting: {mean / n:0.00} of 255 on average, {most:0} at most");
            check($"{name}: no jump when it comes to rest", mean / n < 1.5);
        }
        // The lens: a line that is 40 points further inside shows at the very edge, and in the middle nothing is bent.
        using var s = Paper(null); s.Canvas.Clear(SKColors.Black); using (var white = new SKPaint { Color = SKColors.White }) { s.Canvas.DrawRect(0, 200 + 160 - 30, W, 4, white); s.Canvas.DrawRect(0, 280, W, 4, white); }
        using var lines = s.Snapshot(); using var under = new Behind(lines, S).Ready(3); using var bent = Plate(3, under, SKRect.Create(300, 200, 336, 160), S);
        double Row(double y) => Light(bent.GetPixel(336, (int)(y * S)));
        double first = Enumerable.Range(0, 40).Select(i => 141 + i * 0.45).MaxBy(Row), depth = 160 - first;
        Console.WriteLine($"  a line 28 points inside shows {depth:0.0} points from the edge as well");
        check("the edge bends like Apple's (28 points inside shows at about 3)", depth is > 1.5 and < 4.5);
        // Out of focus, the line is soft, but it is still brightest where it really is.
        double brightest = Enumerable.Range(60, 41).Select(i => (double)i).MaxBy(Row);
        check("the middle isn't bent", brightest is >= 79 and <= 85);
    }

    // ---- how it moves ----

    static void Moves(string output, SKImage wall, SKImage art, Action<string, bool> check)
    {
        (double Most, double End, double Took) Opens(int surface, bool calm = false)
        {
            using var b = new Behind(wall, S).Ready(3);
            var v = Notch(surface, art, b); v.Settings.Surface = surface; if (calm) v.Settings.Motion = 3;
            Run(v, 1.5); v.Open = true; double most = 0, t = 0; int n = 0;
            do { Run(v, 1 / 60.0); most = Math.Max(most, v.Extent.Height); n++; t += 1 / 60.0; } while (v.Moving && n < 240);
            return (most, v.Extent.Height, t);
        }
        var (liquid, frosted, black, still) = (Opens(3), Opens(2), Opens(0), Opens(3, true));
        Console.WriteLine($"  opening goes past its height by: liquid {liquid.Most - liquid.End:0.0} ({liquid.Took:0.00} s), frosted {frosted.Most - frosted.End:0.0} ({frosted.Took:0.00} s), black {black.Most - black.End:0.0}, liquid without movement {still.Most - still.End:0.0}");
        check("liquid opens like a drop", liquid.Most - liquid.End is > 3 and < 14);
        check("nothing else bounces", frosted.Most - frosted.End < 0.6 && black.Most - black.End < 0.6 && still.Most - still.End < 0.6);

        var w = new Wobble(); double longest = 0, thin = 1, back = 1; int swings = 0; double was = 1;
        for (int i = 0; i < 40; i++) { w.Step(20, 0, 1 / 60.0); longest = Math.Max(longest, w.Now.Wide); thin = Math.Min(thin, w.Now.High); }
        double held = w.Now.Wide; w.Land();
        for (int i = 0; i < 120 && !w.Still; i++) { w.Step(0, 0, 1 / 60.0); back = Math.Min(back, w.Now.Wide); if (Math.Sign(w.Now.Wide - 1) != Math.Sign(was - 1)) swings++; was = w.Now.Wide; }
        Console.WriteLine($"  a dragged widget: {held:0.000} long and {thin:0.000} high at most ({longest:0.000} on the way), then {back:0.000}, still {w.Still}");
        check("a dragged widget gets longer and thinner", Math.Abs(held - 1.16) < 0.01 && Math.Abs(thin - 0.91) < 0.035);
        check("and settles with a small wobble", back is > 0.9 and < 0.985 && w.Still);

        // The bubble lets go like a drop: first they hang together, then there is a gap.
        using var under = new Behind(wall, S).Ready(3);
        var n1 = Notch(3, art, under); n1.Settings.Split = true; Run(n1, 1.5); n1.Timer.Start(n1.Clock.ToUniversalTime());
        using var strip = SKSurface.Create(new SKImageInfo((int)(6 * 360 * S), (int)(60 * S)));
        bool hung = false, apart = false;
        for (int i = 0, k = 0; i < 60; i++)
        {
            Run(n1, 1 / 60.0);
            using var one = Paper(null); One(one); using var p = one.Snapshot(); using var bits = SKBitmap.FromImage(p);
            // Along the middle of the notch, from the left end of the glass to the right one.
            var solid = Enumerable.Range((int)(W / 2 * S), 400).Select(x => bits.GetPixel(x, 40).Alpha > 200).ToArray();
            int last = Array.FindLastIndex(solid, x => x), gap = solid.Take(last + 1).Count(x => !x);
            hung |= i > 1 && gap == 0; apart = gap > 6;
            if (i is 1 or 4 or 7 or 10 or 14 or 40) { using var seen = Paper(wall); One(seen); using var q = seen.Snapshot(); strip.Canvas.DrawImage(q, SKRect.Create((W / 2 - 180) * S, 0, 360 * S, 60 * S), SKRect.Create(k++ * 360 * S, 0, 360 * S, 60 * S)); }
        }
        void One(SKSurface s) => On(s, n1);
        using (var i = strip.Snapshot()) using (var d = i.Encode(SKEncodedImageFormat.Jpeg, 90)) File.WriteAllBytes(Path.Combine(output, "drop.jpg"), d.ToArray());
        check("the bubble hangs on, and then lets go", hung && apart);

        // At rest nothing is made again, also when something on it is drawn.
        int made = Surfaces.Renders; for (int i = 0; i < 30; i++) { using var again = Paper(null); On(again, n1); }
        using var first = Paper(null); On(first, n1); int before = Surfaces.Renders; On(first, n1); On(first, n1);
        check($"at rest it's painted from what was kept ({Surfaces.Renders - made} new in 33 pictures)", Surfaces.Renders - made <= 1 && Surfaces.Renders == before);
        using (var other = new Behind(wall, S).Ready(3)) { n1.Beneath = other; On(first, n1); check("another picture behind it is painted once", Surfaces.Renders == before + 1); n1.Beneath = under; }

        // The dock: it comes to rest, is kept then, and is quick while the pointer goes over it.
        foreach (int k in new[] { 2, 3 })
        {
            using var b = new Behind(wall, S).Ready(k); using var on = Paper(null);
            var d = new NotchView.DockView { Settings = new() { Surface = k }, Screen = new(W, H), Clock = At, Power = new(82, false, 9000), Behind = b };
            d.Apps = [new(DockApp.Start, "Start", null, true, []), new(DockApp.Search, "Search", null, true, []), new("photos", "Photos", art, true, [new(1, "Photos")], true), new(DockApp.Bin, "Bin", null, true, [])];
            List<double> times = [];
            for (int i = 0; i < 200; i++) { d.Point(d.Ends.From + 20 + i, H - 50); var t = Stopwatch.StartNew(); d.Step(1 / 60.0); on.Canvas.Clear(SKColors.Transparent); d.Draw(on.Canvas); on.Flush(); times.Add(t.Elapsed.TotalMilliseconds); }
            d.Leave(); int frames = 0;
            while (frames < 400) { d.Step(1 / 60.0); if (!d.Moving) break; d.Draw(on.Canvas); frames++; }
            int was2 = Surfaces.Renders; d.Draw(on.Canvas); d.Draw(on.Canvas); times.Sort();
            Console.WriteLine($"  2x dock on {Names[k],-12} {times[100]:0.0} ms a picture while icons grow, {times[190]:0.0} for the slowest ones; at rest after {frames} pictures");
            check($"the dock on {Names[k]} comes to rest and is kept", frames < 400 && Surfaces.Renders == was2);
        }

        // What opening costs, for each picture on the way.
        foreach (int k in new[] { 0, 2, 3 })
        {
            using var b = new Behind(wall, S).Ready(3); var v = Notch(k, art, b); using var on = Paper(null); on.Canvas.Translate(W / 2, 0);
            List<double> opening = [], all = [];
            for (int turn = 0; turn < 8; turn++)
            {
                v.Open = turn % 2 == 0;
                for (int i = 0; i < 70; i++) { v.Clock = v.Clock.AddSeconds(1 / 60.0); var t = Stopwatch.StartNew(); double cpu = Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds; v.Step(1 / 60.0); v.Stands(W / 2 * S, 0); v.Draw(on.Canvas); on.Flush(); cpu = Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds - cpu; if (turn > 1 && v.Open && i < 40) opening.Add(t.Elapsed.TotalMilliseconds); if (turn > 1) all.Add(cpu); if (!v.Moving) break; }
            }
            opening.Sort();
            Console.WriteLine($"  2x opening on {(k == 0 ? "Black" : Names[k]),-12} {opening[opening.Count / 2]:0.0} ms a picture in the middle, {opening[(int)(opening.Count * 0.95)]:0.0} for the slowest ones; everything in it included");
        }
    }
}
