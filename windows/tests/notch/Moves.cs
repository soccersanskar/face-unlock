// Pictures and checks of the small movements:   dotnet bin/Release/net10.0/NotchTest.dll /tmp/move-shots moves
using System.Diagnostics;
using FaceUnlock.Notch;
using SkiaSharp;
using DockView = FaceUnlock.Notch.NotchView.DockView;

/// Every row is played as a film. What a film does between two pictures says whether it starts at once, jumps, or never ends.
static class MovesTest
{
    const double Dt = 1 / 60.0;
    static int _failed;
    static readonly List<(string Name, SKImage[] Shots)> _strips = [];
    static void Check(string what, bool ok, string more = "") { if (!ok) _failed++; if (!ok || more != "") Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what} {more}"); }

    /// <summary>One thing that can be drawn: its next picture, the part of it that matters, and whether it still moves.</summary>
    sealed record Stage(Action<double> Step, Action<SKCanvas> Draw, Func<bool> Moving, SKRect Part, Action<bool> Calm);

    sealed class Film : IDisposable
    {
        public readonly List<byte[]> Frames = [];
        public readonly List<SKImage> Shots = [];
        readonly Stage _s;
        readonly SKSurface _on;
        readonly float _k;
        public Film(Stage s, float k = 1)
        {
            (_s, _k) = (s, k);
            _on = SKSurface.Create(new SKImageInfo((int)(s.Part.Width * k), (int)(s.Part.Height * k), SKColorType.Bgra8888, SKAlphaType.Premul));
        }
        public void Next(double dt = Dt)
        {
            _s.Step(dt);
            var g = _on.Canvas;
            g.ResetMatrix();
            g.Clear(new SKColor(52, 66, 108));
            g.Scale(_k);
            g.Translate(-_s.Part.Left, -_s.Part.Top);
            _s.Draw(g);
            using var map = _on.PeekPixels();
            Frames.Add(map.GetPixelSpan().ToArray());
        }
        public void Keep() => Shots.Add(_on.Snapshot());
        public void Dispose() => _on.Dispose();
    }

    /// <summary>How different two pictures are: the sum over all dots, in thousands.</summary>
    static double Apart(byte[] a, byte[] b) { long all = 0; for (int i = 0; i < a.Length; i++) all += Math.Abs(a[i] - b[i]); return all / 1000.0; }

    /// <summary>What is left over when a picture is explained as a part of one and the rest of the other. A pure fade leaves nothing.</summary>
    static double NotAFade(byte[] from, byte[] at, byte[] to)
    {
        double up = 0, down = 0;
        for (int i = 0; i < at.Length; i++) { double d = to[i] - from[i]; up += d * (at[i] - from[i]); down += d * d; }
        double part = down == 0 ? 0 : up / down;
        double left = 0;
        for (int i = 0; i < at.Length; i++) { double off = Math.Abs(from[i] + part * (to[i] - from[i]) - at[i]); if (off > 3) left += off; }
        return left / 1000;
    }

    /// <param name="make">A stage at rest, and what changes it there and back.</param>
    /// <param name="most">How long it may take, in seconds.</param>
    static void Play(string name, Func<(Stage S, Action There, Action? Back)> make, double most = 0.4, double half = 0.07, float strip = 1.6f, bool still = true, int frames = 60)
    {
        // There, to the end.
        var (s, there, _) = make();
        double worst = 0, first = 0, all = 0;
        int last = 0;
        using (var film = new Film(s, strip))
        {
            for (int i = 0; i < 40; i++) film.Next();
            double rest = Apart(film.Frames[^1], film.Frames[^2]);
            if (still) Check(name + ": nothing moves before", rest == 0 && !s.Moving(), rest > 0 ? $"{rest:0.0}" : "");
            film.Keep();
            int from = film.Frames.Count - 1;
            there();
            for (int i = 1; i <= frames; i++)
            {
                film.Next();
                if (i <= 21 && i % 3 == 1 || i == frames) film.Keep();
                double d = Apart(film.Frames[^1], film.Frames[^2]);
                if (i == 1) first = d;
                worst = Math.Max(worst, d);
                if (d > 0) last = i;
            }
            all = Apart(film.Frames[from], film.Frames[^1]);
            // The last hundredth of a spring can't be seen any more.
            int seen = 0;
            for (int i = 1; i <= frames; i++) if (Apart(film.Frames[from + i], film.Frames[^1]) > Math.Max(worst, all) * 0.03) seen = i + 1;
            Check(name + ": starts at once", first > 0);
            Check(name + ": is there in time", seen * Dt <= most, $"{seen * Dt:0.00} s, still after {last * Dt:0.00} s");
            if (still) Check(name + ": is still in the end", !s.Moving() && Apart(film.Frames[^1], film.Frames[^2]) == 0);
            _strips.Add((name, [.. film.Shots]));
        }

        // Turned back halfway: no picture may be further from the one before than on an ordinary way there or back.
        (s, there, var back) = make();
        if (back != null)
        {
            using var film = new Film(s);
            for (int i = 0; i < 40; i++) film.Next();
            double usual = 0;
            void Way(Action a) { a(); for (int i = 0; i < frames; i++) { film.Next(); usual = Math.Max(usual, Apart(film.Frames[^1], film.Frames[^2])); } }
            Way(there); Way(back);
            there();
            for (double t = 0; t < half; t += Dt) film.Next();
            back();
            double jump = 0;
            for (int i = 0; i < 60; i++) { film.Next(); jump = Math.Max(jump, Apart(film.Frames[^1], film.Frames[^2])); }
            Check(name + ": turned back halfway it doesn't jump", jump <= usual * 1.25 + 1, $"{jump:0} of {usual:0}");
            if (still) Check(name + ": and rests again", !s.Moving());
        }

        // With reduced motion.
        (s, there, _) = make();
        s.Calm(true);
        using (var film = new Film(s))
        {
            for (int i = 0; i < 12; i++) film.Next();
            int from = film.Frames.Count - 1;
            there();
            for (int i = 0; i < 24; i++) film.Next();
            int end = 0;
            double odd = 0, whole = Math.Max(1, Apart(film.Frames[from], film.Frames[^1]));
            for (int i = 1; i <= 24; i++)
            {
                if (Apart(film.Frames[from + i], film.Frames[from + i - 1]) > 0.5) end = i;
                odd = Math.Max(odd, NotAFade(film.Frames[from], film.Frames[from + i], film.Frames[^1]));
            }
            Check(name + ": calm, a fade of 0.12 s", end * Dt <= 0.12 + 2.5 * Dt && odd < whole * 0.06 + 1, end * Dt > 0.12 + 2.5 * Dt || odd >= whole * 0.06 + 1 ? $"{end * Dt:0.00} s, {odd / whole:0%} isn't fading" : "");
        }
    }

    static readonly DateTime At = new(2026, 12, 26, 9, 59, 30, DateTimeKind.Local);

    static NotchView View(bool open, Page page = Page.Home, Action<NotchView>? set = null)
    {
        var v = new NotchView { Clock = At, Power = new(82, false, 9000), Volume = (0.49, false), Brightness = 0.6, Wifi = true, Network = "Home", BluetoothOn = true, CanTape = true };
        var utc = At.ToUniversalTime();
        v.Weather = new(17, 2, true, "Somewhere") { Hours = [.. Enumerable.Range(0, 24).Select(i => new WeatherHour(At.AddHours(i), 17 + i % 6, i % 4, true, 10))], Days = [.. Enumerable.Range(0, 7).Select(i => new WeatherDay(DateOnly.FromDateTime(At).AddDays(i), i % 4, 9 + i, 20 + i, 10))] };
        v.Settings = new() { Made = 7 };
        set?.Invoke(v);
        v.Go(page);
        v.Open = open;
        using var scratch = SKSurface.Create(new SKImageInfo(40, 40));
        for (int i = 0; i < 150; i++) { v.Step(Dt); v.Draw(scratch.Canvas); }
        return v;
    }
    static Stage On(NotchView v, SKRect part) => new(dt => v.Step(dt), v.Draw, () => v.Moving, part, c => v.Calm = c);

    static SKRect Where(NotchView v, Do what, int which = -1)
    {
        float l = 999, t = 999, r = -999, b = -999;
        for (float y = 2; y < 330; y += 3) for (float x = -236; x < 236; x += 3)
            if (v.HitTest(x, y) is var h && h.What == what && (which < 0 || h.Which == which)) (l, t, r, b) = (Math.Min(l, x), Math.Min(t, y), Math.Max(r, x), Math.Max(b, y));
        if (r < l) { Check($"{what} {which} can be found", false); return SKRect.Create(0, 40, 100, 60); }
        return SKRect.Inflate(new(l, t, r, b), 9, 9);
    }

    public static int All(string output)
    {
        var clock = Stopwatch.StartNew();
        Directory.CreateDirectory(output);
        _output = output;
        Springs();

        Play("press, a tile", () => { var v = View(true, Page.Quick); return (On(v, Where(v, Do.Dark)), () => v.Pressed = new(Do.Dark), () => v.Pressed = default); }, half: 0.1);
        Play("press, let go", () => { var v = View(true, Page.Quick); v.Pressed = new(Do.Dark); for (int i = 0; i < 40; i++) v.Step(Dt); return (On(v, Where(v, Do.Dark)), () => v.Pressed = default, () => v.Pressed = new(Do.Dark)); });
        var tabs = new SKRect(-234, 0, 234, 50);
        Play("tab indicator", () => { var v = View(true); return (On(v, tabs), () => v.Go(Page.Calendar), () => v.Go(Page.Home)); }, strip: 1);
        Play("page slides", () => { var v = View(true); return (On(v, new(-236, 0, 236, 330)), () => v.Go(Page.Calendar), () => v.Go(Page.Home)); }, 0.45, strip: 0.8f);
        Play("page, from the left", () => { var v = View(true, Page.Calendar); return (On(v, new(-236, 0, 236, 330)), () => v.Go(Page.Quick), () => v.Go(Page.Calendar)); }, 0.45, strip: 0.8f);
        Play("months", () => { var v = View(true, Page.Calendar); return (On(v, new(-236, 44, 236, 330)), () => v.TurnMonth(1), () => v.TurnMonth(-1)); }, strip: 0.8f);
        Play("clock, 9:59 to 10:00", () => { var v = View(false); return (On(v, new(-110, 0, 110, 44)), () => v.Clock = At.AddSeconds(31), null); }, strip: 2);
        Play("volume, 49 to 50", () =>
        {
            var v = View(false);
            void To(double level) { v.Volume = (level, false); v.NoteVolume(); }
            To(0.49);
            for (int i = 0; i < 50; i++) { v.Step(Dt); using var x = SKSurface.Create(new SKImageInfo(4, 4)); v.Draw(x.Canvas); }
            return (On(v, new(-170, 0, 170, 60)), () => To(0.5), () => To(0.49));
        }, still: false, frames: 30);
        Play("mute", () =>
        {
            var v = View(false);
            void To(bool off) { v.Volume = (0.49, off); v.NoteVolume(); }
            To(false);
            for (int i = 0; i < 50; i++) { v.Step(Dt); using var x = SKSurface.Create(new SKImageInfo(4, 4)); v.Draw(x.Canvas); }
            return (On(v, new(-170, 0, -70, 44)), () => To(true), () => To(false));
        }, still: false, frames: 30, strip: 2);
        Play("play and pause", () =>
        {
            var song = new Track("Paper Boats", "Nora Lind", null, false, TimeSpan.FromSeconds(70), TimeSpan.FromMinutes(3), At.ToUniversalTime(), true, true, true);
            var v = View(true, Page.Music, set: v => v.Track = song);
            // Only the button: the bars beside the song dance for as long as it plays.
            return (On(v, Where(v, Do.Play)), () => v.Track = song with { Playing = true }, () => v.Track = song);
        }, strip: 2, still: false);
        Play("dark mode", () => { var v = View(true, Page.Quick); return (On(v, new(-236, 0, 236, 330)), () => v.Dark = !v.Dark, () => v.Dark = !v.Dark); }, 0.65, 0.12, 0.8f);
        Play("done", () => { var v = View(false); return (On(v, new(-150, 0, 150, 130)), () => v.NoteDone("Timer done", 5), null); }, 1.1, still: false); // its glow goes on for a while
        Lamp();
        Widgets_();
        Dock();
        Window();
        Overview();
        Console.WriteLine($"{clock.Elapsed.TotalSeconds:0.0} s, {_failed} failed");
        return _failed;
    }

    /// <summary>The numbers of the table themselves, without any picture.</summary>
    static void Springs()
    {
        double Down(double to, double from, (double K, double C) how, out double over)
        {
            var s = new WidgetTouch();
            s.Hand.Spring("x", from, how); over = 0;
            double t = 0;
            for (int i = 0; i < 100; i++) { s.Hand.Frame++; s.Hand.Time += Dt; s.Hand.Moving = false; double x = s.Hand.Spring("x", to, how).X; if (Math.Abs(x - to) > 0.1) t = (i + 1) * Dt; over = Math.Max(over, (x - to) / (to - from)); }
            return t;
        }
        Check("a button is down in 0.08 s", Down(1, 0, NotchView.Down, out _) <= 0.085);
        double back = Down(0, 1, NotchView.Back, out double over);
        Check("and comes back with a little life", back < 0.2 && over is > 0.01 and < 0.06, $"{back:0.00} s, {over:0.0%} past it");
        foreach (var (name, how, most) in new[] { ("the pill", NotchView.Pilled, 0.2), ("a digit", NotchView.Rolling, 0.24), ("a sign", NotchView.Signs, 0.18), ("a page", NotchView.Paging, 0.2) })
        {
            double t = Down(1, 0, how, out over);
            Check($"{name} is there in {most} s", t <= most && over < 0.01, $"{t:0.00} s");
        }

        // The speed stays when it turns back.
        var hand = new WidgetTouch().Hand;
        double X(double to) { hand.Frame++; hand.Time += Dt; return hand.Spring("y", to, NotchView.Pilled).X; }
        hand.Spring("y", 0, NotchView.Pilled);
        double a = X(1), b = X(1); b = X(1); double c = X(1), d = X(0);
        Check("turned back, it first goes on a little", d - c > (c - b) * -0.6 && Math.Abs(d - c) < Math.Abs(c - b) * 1.6);
    }

    /// <summary>Only liquid glass has the light, it follows the pointer at once, and it goes away.</summary>
    static void Lamp()
    {
        var part = new SKRect(-236, 44, 236, 330);
        using var wall = SKSurface.Create(new SKImageInfo(1000, 620));
        wall.Canvas.Clear(new SKColor(52, 66, 108));
        using var picture = wall.Snapshot();
        foreach (int surface in new[] { 3, 0, 2 })
        {
            using var behind = surface > 0 ? new Behind(picture, 1).Ready(surface) : null;
            var v = View(true, Page.Quick, v => { v.Settings.Surface = surface; v.Beneath = behind; });
            using var film = new Film(On(v, part));
            film.Next(); film.Next();
            var tile = Where(v, Do.Dark);
            var empty = film.Frames[^1];
            v.Pointer = (tile.Left + 14, tile.Bottom - 12);
            for (int i = 0; i < 40; i++) film.Next();
            var one = film.Frames[^1];
            v.Pointer = (tile.Left + 16, tile.Bottom - 12);
            film.Next();
            var two = film.Frames[^1];
            bool follows = Apart(one, two) > 0;
            if (surface == 3)
            {
                // The brightest it ever gets is 8% of white.
                using var dark = SKSurface.Create(new SKImageInfo(200, 200, SKColorType.Bgra8888, SKAlphaType.Premul));
                using var plate = new SKPath();
                plate.AddRect(SKRect.Create(200, 200));
                NotchView.Glint(dark.Canvas, new(100, 100), plate, 1);
                using var lit = dark.PeekPixels();
                int most = lit.GetPixelColor(100, 100).Alpha;
                follows &= lit.GetPixelColor(38, 100).Alpha == 0 && most >= 15;
                Check("the light follows the pointer", follows && most <= 21, $"at most {most} of 255");
                using var strip = new Film(On(v, part), 0.8f);
                for (int i = 0; i < 6; i++) { v.Pointer = (-200 + i * 80, 120 + i * 10); for (int n = 0; n < 12; n++) strip.Next(); strip.Keep(); }
                _strips.Add(("light, liquid glass", [.. strip.Shots]));
                v.Pointer = null;
                for (int i = 0; i < 60; i++) film.Next();
                Check("the light goes with it, and rests", !v.Moving && Apart(film.Frames[^1], empty) < 1);
            }
            else Check($"surface {surface} has no light", !follows, "");
        }
    }

    static int Most(byte[] a, byte[] b) { int most = 0; for (int i = 0; i < a.Length; i++) most = Math.Max(most, a[i] - b[i]); return most; }

    static void Widgets_()
    {
        (Stage, WidgetTouch, Action<DateTime>, NotchView) Make(string kind, int size, Hot hot = default, Func<bool>? held = null)
        {
            var v = View(false);
            var touch = new WidgetTouch();
            var w = new Widget("a", kind, size, 0, 0);
            var now = At;
            bool calm = false, moves = false;
            using var x = SKSurface.Create(new SKImageInfo(4, 4));
            var box = NotchView.WidgetSize(size);
            touch.Step(default, default, Dt, false);
            v.DrawWidget(x.Canvas, w, now, null, touch);
            return (new(dt => moves = touch.Step(default, held?.Invoke() == true ? hot : default, dt, calm), g => v.DrawWidget(g, w, now, null, touch), () => moves, SKRect.Create(box.Width, box.Height), c => calm = c), touch, t => now = t, v);
        }
        var song = new Track("Paper Boats", "Nora Lind", null, false, TimeSpan.FromSeconds(70), TimeSpan.FromMinutes(3), At.ToUniversalTime(), true, true, true);
        foreach (var kind in new[] { "clock", "battery", "music" })
        {
            bool calmly = kind == "music";
            Play("widget, " + kind, () =>
            {
                var (s, _, time, v) = Make(kind, kind == "music" ? 1 : 0);
                v.Track = song;
                if (kind == "music") return (s, () => v.Track = song with { Playing = true }, () => v.Track = song);
                if (kind == "battery") return (s, () => v.Power = new(83, false, 9000), () => v.Power = new(82, false, 9000));
                return (s, () => time(At.AddSeconds(31)), null);
            }, strip: 1, half: 0.05);
        }
    }

    static void Dock()
    {
        var apps = new[] { "One", "Two", "Three" }.Select(n => new DockApp(n, n, null, true, [])).ToArray();
        (Stage, DockView) Make()
        {
            var v = new DockView { Settings = new() { DockSide = 0 }, Screen = new(1000, 600), Clock = At, Power = new(82, false, 9000), Volume = (0.5, false), Apps = apps };
            using var x = SKSurface.Create(new SKImageInfo(4, 4));
            for (int i = 0; i < 90; i++) { v.Step(Dt); v.Draw(x.Canvas); }
            return (new(dt => v.Step(dt), v.Draw, () => v.Moving, v.Area, c => v.Calm = c), v);
        }
        Play("dock, clock", () => { var (s, v) = Make(); return (s, () => v.Clock = At.AddSeconds(31), null); }, strip: 1);
        Play("dock, mute", () => { var (s, v) = Make(); return (s, () => v.Volume = (0.5, true), () => v.Volume = (0.5, false)); }, strip: 1);
    }

    static void Window()
    {
        (Stage, SettingsWindow.Bench) Make(string page, SKRect part)
        {
            var b = new SettingsWindow.Bench(0.5f);
            b.V.GoWindow(page);
            b.Settle();
            return (new(dt => b.V.StepWindow(dt), b.V.DrawWindow, () => b.V.WindowMoving, part, c => b.V.Calm = c), b);
        }
        var whole = new SKRect(0, 0, 1000, 720);
        Play("settings, next page", () => { var (s, b) = Make("Pages", whole); return (s, () => b.V.GoWindow("Controls"), () => b.V.GoWindow("Pages")); }, strip: 0.45f);
        Play("settings, first page", () => { var (s, b) = Make("Notifications", whole); return (s, () => b.V.GoWindow("General"), () => b.V.GoWindow("Notifications")); }, strip: 0.45f);
        int row = Array.FindIndex(Settings.Rows, r => r.Label == "Place");
        Play("settings, a choice", () => { var (s, b) = Make("General", new(230, 60, 1000, 330)); return (s, () => Settings.Rows[row].Set(b.S, 1), () => Settings.Rows[row].Set(b.S, 0)); }, strip: 0.7f);
    }

    static void Overview()
    {
        const int wide = 1900, label = 18;
        float tall = 0;
        float Fit((string Name, SKImage[] Shots) r) => Math.Min(1, (wide - 8 * r.Shots.Length) / (float)(r.Shots.Length * r.Shots[0].Width));
        foreach (var r in _strips) tall += r.Shots[0].Height * Fit(r) + label + 10;
        using var on = SKSurface.Create(new SKImageInfo(wide, (int)tall));
        var g = on.Canvas;
        g.Clear(new SKColor(24, 24, 28));
        float y = 0;
        foreach (var r in _strips)
        {
            float k = Fit(r), x = 4;
            Text.Draw(g, r.Name, 6, y + 14, 12, SKColors.White, 1, SKFontStyleWeight.SemiBold);
            foreach (var shot in r.Shots) { g.DrawImage(shot, SKRect.Create(x, y + label, shot.Width * k, shot.Height * k), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear)); x += shot.Width * k + 8; }
            y += r.Shots[0].Height * k + label + 10;
        }
        using var image = on.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 88);
        File.WriteAllBytes(Path.Combine(_output, "moves.jpg"), data.ToArray());
    }
    static string _output = "";
}
