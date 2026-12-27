using System.Diagnostics;
using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>The page that asks for permissions: every state with 2, 3, 4 and 7 rows, its clicks and keys, and what each edition asks for.   dotnet NotchTest.dll folder permissions</summary>
static class PermissionTests
{
    static int _failed;
    static void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) _failed++; }

    static readonly Permission[] Four = Permissions.For(true, true), Three = Permissions.For(true, false), Two = Permissions.For(false, false);
    // As many as the page can have. The other names are only here.
    static readonly Permission[] Seven =
    [
        Four[0], new("a", "person", 0xB197FF, 0x6A48F0, "Accessibility", "To keep notifications in the notch"), new("b", "screen", 0xFFB76B, 0xF2702C, "Screen Recording", "For screenshots, clear glass and window previews"),
        Four[1], new("c", "bluetooth", 0x5EC8FF, 0x1A8CF0, "Bluetooth", "To show the battery of your headphones"), Four[2], Four[3]
    ];
    static Permission[] As(Permission[] all, params Grant[] states) => [.. all.Select((p, i) => i < states.Length ? p with { State = states[i], Said = p.Optional && states[i] == Grant.Asking ? "Finish in your browser" : "" } : p)];

    static readonly SKImage Wall = SKImage.FromBitmap(SKBitmap.Decode(Path.Combine(Wallpapers.Folder, Wallpapers.All[3].Id + ".webp")));
    static void Shoot(NotchView v, string file)
    {
        const float scale = 2;
        float w = 760, h = Math.Max(800, v.PermitHigh + 120);
        using var s = SKSurface.Create(new SKImageInfo((int)(w * scale), (int)(h * scale)));
        s.Canvas.Scale(scale);
        float wide = h * Wall.Width / Wall.Height;
        s.Canvas.DrawImage(Wall, SKRect.Create((w - wide) / 2, 0, wide, h), new SKSamplingOptions(SKCubicResampler.Mitchell));
        s.Canvas.Translate(100, MathF.Round((h - v.PermitHigh) / 2));
        v.DrawPermit(s.Canvas, scale);
        using var shot = s.Snapshot(); using var png = shot.Encode(SKEncodedImageFormat.Png, 90); using var to = File.Create(file); png.SaveTo(to);
    }

    static readonly SKSurface Scratch = SKSurface.Create(new SKImageInfo(560, 760));
    /// <summary>Plays it until it stands still. Returns how long that took, or a minute if it never does.</summary>
    static double Play(NotchView v, double most = 60)
    {
        double t = 0;
        while (t < most) { bool goes = v.StepPermit(1 / 60.0); Scratch.Canvas.Clear(); v.DrawPermit(Scratch.Canvas, 1); t += 1 / 60.0; if (!goes && !v.PermitMoves) return t; }
        return most;
    }
    static (double X, double Y)? Where(NotchView v, int which)
    {
        for (double y = 0; y < v.PermitHigh; y += 3) for (double x = 0; x < 560; x += 3) if (v.PermitHit(x, y) == new Hot(Do.Permit, which)) return (x + 4, y + 4);
        return null;
    }

    public static int Run(string output)
    {
        const Grant No = Grant.NotYet, Asks = Grant.Asking, Yes = Grant.Given, Off = Grant.Refused;
        var shots = new (string Name, Permission[] Rows)[]
        {
            ("p2-start", Two), ("p2-asking", As(Two, Asks)), ("p2-refused", As(Two, Off, No)), ("p2-given", As(Two, Yes, Yes)),
            ("p3-design", As(Three, Yes, No, No)),
            ("p4-start", Four), ("p4-asking", As(Four, Yes, Asks)), ("p4-mixed", As(Four, Off, Yes, No, No)), ("p4-signing-in", As(Four, Yes, Yes, Yes, Asks)), ("p4-given", As(Four, Yes, Yes, Yes, Yes)),
            ("p7-start", Seven), ("p7-mixed", As(Seven, Yes, Off, Asks, No, Yes, No, No)), ("p7-given", As(Seven, Yes, Yes, Yes, Yes, Yes, Yes, Yes)),
            ("p1-face", [Four[0]]),
        };
        foreach (var (name, rows) in shots)
        {
            var v = new NotchView { PermitRows = rows };
            double t = Play(v, 2);
            Shoot(v, Path.Combine(output, name + ".png"));
            bool asks = rows.Any(r => r.State == Asks);
            Check($"{name}: {(asks ? "turns while it's asked" : "stands still after " + t.ToString("0.0") + " s")}", asks ? t >= 2 : t < 1.6);
            Check($"  {rows.Length} rows and their explanations are all on the page", Math.Abs(v.PermitHigh - (133.5 + v.PermitsHigh + 24 + 37 + 26)) < 0.1 && v.PermitsHigh >= rows.Length * 66);
            Check("  Skip and Continue are always there", Where(v, NotchView.PermitSkip) != null && Where(v, NotchView.PermitDone) != null);
            for (int i = 0; i < rows.Length; i++)
            {
                bool may = rows[i].State == Asks ? rows[i].Optional : rows[i].State != Yes && !asks;
                if ((Where(v, i) != null) != may) Check($"  {rows[i].Name} {(may ? "can" : "can't")} be pressed", false);
            }
            Check("  the Tab key stops at each button once", v.PermitStops.All(h => Where(v, h.Which) != null) && v.PermitStops.Distinct().Count() == v.PermitStops.Count);
        }

        // From one state to the next, in small steps.
        var one = new NotchView { PermitRows = Three };
        for (int i = 0; i < 8; i++) { one.StepPermit(1 / 60.0); one.DrawPermit(Scratch.Canvas, 1); }
        Shoot(one, Path.Combine(output, "m0-coming.png"));
        Play(one);
        one.Pointer = Where(one, 0); Play(one); Shoot(one, Path.Combine(output, "m1-pointed.png"));
        one.Pressed = new(Do.Permit, 0); for (int i = 0; i < 6; i++) { one.StepPermit(1 / 60.0); one.DrawPermit(Scratch.Canvas, 1); }
        Shoot(one, Path.Combine(output, "m2-pressed.png")); one.Pressed = default; one.Pointer = null; Play(one);
        void Change(string name, Permission[] to)
        {
            one.PermitRows = to;
            using var film = SKSurface.Create(new SKImageInfo(6 * 560, 460)); film.Canvas.Clear(new SKColor(40, 40, 70));
            for (int n = 0; n < 6; n++) { for (int i = 0; i < 4; i++) { one.StepPermit(1 / 60.0); one.DrawPermit(Scratch.Canvas, 1); } film.Canvas.Save(); film.Canvas.Translate(n * 560, 10); film.Canvas.ClipRect(new(0, 0, 560, 450)); one.DrawPermit(film.Canvas, 1); film.Canvas.Restore(); }
            using var shot = film.Snapshot(); using var png = shot.Encode(SKEncodedImageFormat.Png, 90); using var file = File.Create(Path.Combine(output, name + ".png")); png.SaveTo(file);
        }
        Change("m3-asks", As(Three, Asks)); Change("m4-says-yes", As(Three, Yes)); Change("m5-says-no", As(Three, Yes, Off));
        Check("and it rests again", Play(one) < 1.5);
        one.PermitFocus = new(Do.Permit, 1); Play(one); Shoot(one, Path.Combine(output, "m6-keyboard.png"));
        one.PermitLeaves = true; Play(one); Check("it leaves", one.PermitGone); Check("and takes no more clicks", one.PermitHit(300, 200) == default);

        var calm = new NotchView { PermitRows = Three, Calm = true };
        calm.StepPermit(1 / 60.0); calm.DrawPermit(Scratch.Canvas, 1); calm.StepPermit(1 / 60.0); calm.DrawPermit(Scratch.Canvas, 1);
        Check("with reduced motion everything is there at once", Where(calm, 0) != null && Where(calm, NotchView.PermitDone) != null);

        // In the settings and where one is missing.
        using (var s = SKSurface.Create(new SKImageInfo(1000, 700)))
        {
            s.Canvas.Clear(new SKColor(0x14, 0x14, 0x18)); s.Canvas.Scale(2);
            var v = new NotchView { PermitRows = As(Four, Yes, Off, No, No) };
            v.PermissionsPage(s.Canvas, new(10, 10, 490, 290), 1);
            Check("the lines are there for what's missing", v.PermissionLine(s.Canvas, Permissions.Notifications, 20, 480, 300, 1) && v.PermissionLine(s.Canvas, Permissions.Location, 20, 480, 330, 1));
            Check("and not for what isn't", !v.PermissionLine(s.Canvas, Permissions.Camera, 20, 480, 300, 1) && !v.PermissionLine(s.Canvas, "nothing", 20, 480, 300, 1));
            using var shot = s.Snapshot(); using var png = shot.Encode(SKEncodedImageFormat.Png, 90); using var file = File.Create(Path.Combine(output, "s-settings.png")); png.SaveTo(file);
        }

        // Which edition asks for what.
        string Keys(Permission[] all) => string.Join(" ", all.Select(p => p.Key));
        Check("this edition starts with its own rows", Keys([.. Permissions.Rows]) == Keys(Permissions.For(Edition.Face, false)));
        Check("with face unlock: camera, notifications, location", Keys(Permissions.For(true, false)) == "camera notifications location");
        Check("only the notch: no camera", Keys(Permissions.For(false, false)) == "notifications location");
        Check("the calendar comes last, and doesn't count", Keys(Permissions.For(true, true)) == "camera notifications location calendar" && Four[3].Optional && Four[..3].All(p => !p.Optional));

        // Who is asked after an update.
        Func<string, Grant> all = _ => Yes, none = _ => No;
        Func<string, Grant> But(string key) => k => k == key ? Off : Yes;
        var used = new Settings { Alerts = true, HereSaid = true, Here = true };
        Check("nobody is asked when nothing is missing", !Permissions.Missing(used, all, true));
        Check("face unlock without a camera", Permissions.Missing(used, But(Permissions.Camera), true) && !Permissions.Missing(used, But(Permissions.Camera), false));
        Check("notifications that Windows took back", Permissions.Missing(used, But(Permissions.Notifications), false));
        Check("someone who switched them off isn't asked", !Permissions.Missing(new() { HereSaid = true, Here = true }, But(Permissions.Notifications), false));
        Check("a town of their own needs no location", !Permissions.Missing(new() { HereSaid = true, Town = "Springfield" }, none, false));
        Check("weather without a place does", Permissions.Missing(new() { HereSaid = true }, none, false));

        Setup(output);

        // What it costs.
        var watch = Stopwatch.StartNew(); var big = new NotchView { PermitRows = As(Four, Yes, Asks) };
        using var screen = SKSurface.Create(new SKImageInfo(1104, 996)); screen.Canvas.Translate(132, 75);
        big.StepPermit(0.016); big.DrawPermit(screen.Canvas, 1.5f); double first = watch.Elapsed.TotalMilliseconds;
        for (int i = 0; i < 60; i++) { big.StepPermit(0.016); screen.Canvas.Save(); screen.Canvas.Scale(1.5f); big.DrawPermit(screen.Canvas, 1.5f); screen.Canvas.Restore(); }
        watch.Restart(); for (int i = 0; i < 100; i++) { big.StepPermit(0.016); screen.Canvas.Save(); screen.Canvas.Scale(1.5f); big.DrawPermit(screen.Canvas, 1.5f); screen.Canvas.Restore(); }
        Console.WriteLine($"     the first picture at 150% takes {first:0} ms, each one while it turns {watch.Elapsed.TotalMilliseconds / 100:0.0} ms");
        foreach (var stop in NotchView.Stops.Where(x => x.Row == "Permissions"))
            Check("its line in the walkthrough fits, and its setting is there", Text.Width(stop.Text, 12.5f, SKFontStyleWeight.Normal) <= 396 && Settings.Rows.Any(r => r.Label == stop.Row));
        Console.WriteLine(_failed == 0 ? "all ok" : _failed + " failed");
        return _failed;
    }

    /// <summary>The setup in the notch: two pages, then a screen for each permission that what was chosen needs.</summary>
    static void Setup(string output)
    {
        const Grant Yes = Grant.Given, Off = Grant.Refused, Asks = Grant.Asking;


        NotchView Made(Permission[] rows) => new() { PermitRows = rows, SignsIn = true, Clock = new(2026, 12, 23, 20, 41, 0) };
        var v = Made(Four);
        v.Settings.Alerts = true;
        Check("everything chosen is asked, in order", Keys(v.ChosenAsks()) == "camera notifications location calendar");
        v.Settings.Alerts = v.Settings.HomeWeather = v.Settings.Calendar = false;
        Check("only what was chosen", Keys(v.ChosenAsks()) == "camera");
        v.Settings.HomeWeather = v.Settings.Calendar = true; v.Settings.Town = "Springfield"; v.Settings.Agenda = "x";
        Check("a town of their own or a connected calendar isn't asked for", Keys(v.ChosenAsks()) == "camera");
        Check("what's given isn't asked again", Made(As(Four, Yes, Yes, Yes, Yes)).ChosenAsks().Count == 0);
        Check("only the notch never asks for the camera", !Made(Permissions.For(false, false)).ChosenAsks().Contains(Permissions.Camera));

        using var s = SKSurface.Create(new SKImageInfo(1040, 800));
        void Run(NotchView view, double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) { view.Step(1 / 60.0); s.Canvas.ResetMatrix(); s.Canvas.Clear(new SKColor(90, 100, 140)); s.Canvas.Translate(520, 0); s.Canvas.Scale(2); view.Draw(s.Canvas); } }
        var shots = new List<(string Name, SKImage Picture)>();
        void Shot(string name) => shots.Add((name, s.Snapshot()));

        v = Made(Four);
        v.Settings.Alerts = true;
        v.Go(Page.Welcome); v.Open = true; Run(v, 3); Shot("0  hello");
        Check("hello leads on, or away", There(v, Do.Welcome, NotchView.LookStep) && There(v, Do.Welcome, NotchView.NotNow));
        v.WelcomeStep = NotchView.LookStep; Run(v, 1.5); Shot("1  pick a look");
        Check("two pages: the first goes on to the second, and back", v.LastStep == 2 && There(v, Do.Welcome, 2) && There(v, Do.Welcome, 0));
        v.WelcomeStep = NotchView.InsideStep; Run(v, 1.5); Shot("2  what's inside");
        Check("the second has the notifications, and no API key or town", There(v, Do.Setting, Settings.Find("Notifications of other apps") * 10) && !There(v, Do.Key, 1) && !There(v, Do.Town, 0));
        Check("and its buttons are below the last of the things", Enumerable.Range(0, 400).Where(y => Across(v, y, Do.Setting)).Max() < Enumerable.Range(0, 400).Where(y => Across(v, y, Do.Welcome)).Min());
        v.SetupAsks = v.ChosenAsks();
        for (int i = 0; i < v.SetupAsks.Count; i++)
        {
            int step = NotchView.InsideStep + 1 + i;
            v.WelcomeStep = step; Run(v, 1.5); Shot($"{step}  {v.SetupAsks[i]}");
            Check($"the screen for {v.SetupAsks[i]}: one button, Back and Not now", There(v, Do.Permit, i) && There(v, Do.Welcome, step - 1) && There(v, Do.Welcome, step + 1)
                && Enumerable.Range(0, 4).Count(n => There(v, Do.Permit, n)) == 1);
        }
        // Once it's given the screen stays, and the button goes on.
        v.PermitRows = As(Four, Yes, Yes, Yes, Yes); v.WelcomeStep = v.LastStep; Run(v, 1.5); Shot("given");
        Check("given: it goes on, and nothing is asked", v.SetupAsks.Count == 4 && There(v, Do.Welcome, v.LastStep + 1) && !There(v, Do.Permit, 3));
        v.PermitRows = As(Four, Yes, Off); v.WelcomeStep = 4; Run(v, 1.5); Shot("refused");
        v.PermitRows = As(Four, Yes, Yes, Yes, Asks); v.WelcomeStep = 6; Run(v, 1.5); Shot("signing in");

        // With reduced motion nothing slides, and the panel has its new size at once.
        var calm = Made(Four); calm.Calm = true; calm.Go(Page.Welcome); calm.Open = true; Run(calm, 1);
        calm.WelcomeStep = NotchView.LookStep; Run(calm, 1 / 60.0); var at = calm.Extent; Run(calm, 1);
        Check("with reduced motion the panel doesn't travel", at == calm.Extent);

        Sheet(Path.Combine(output, "notch-setup.png"), shots);
    }

    static void Sheet(string file, List<(string Name, SKImage Picture)> shots)
    {
        const int Across = 3, W = 1040, H = 800;
        using var sheet = SKSurface.Create(new SKImageInfo(Across * W, (shots.Count + Across - 1) / Across * H));
        sheet.Canvas.Clear(new SKColor(30, 32, 40));
        for (int i = 0; i < shots.Count; i++)
        {
            float x = i % Across * W, y = i / Across * H;
            sheet.Canvas.DrawImage(shots[i].Picture, x, y);
            using var ink = new SKPaint { Color = SKColors.White, IsAntialias = true };
            using var font = new SKFont(SKTypeface.Default, 36);
            sheet.Canvas.DrawText(shots[i].Name, x + 24, y + H - 30, SKTextAlign.Left, font, ink);
            shots[i].Picture.Dispose();
        }
        using var shot = sheet.Snapshot(); using var small = SKSurface.Create(new SKImageInfo(shot.Width / 2, shot.Height / 2));
        small.Canvas.DrawImage(shot, SKRect.Create(shot.Width / 2, shot.Height / 2), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var half = small.Snapshot(); using var png = half.Encode(SKEncodedImageFormat.Png, 90); using var to = File.Create(file); png.SaveTo(to);
    }

    static string Keys(IEnumerable<string> keys) => string.Join(" ", keys);
    static bool Across(NotchView v, int y, Do what) => Enumerable.Range(-240, 480).Any(x => v.HitTest(x, y).What == what);
    static bool There(NotchView v, Do what, int which)
    {
        for (int y = 4; y < 340; y += 4) for (int x = -240; x < 240; x += 4) if (v.HitTest(x, y) == new Hot(what, which)) return true;
        return false;
    }
}
