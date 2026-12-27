using System.Diagnostics;
using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>The settings window: shoots every page, and checks that every setting can be reached, pressed, found and set by keyboard.</summary>
static class SettingsWindow
{
    static int _failed;
    static void Check(string what, bool fine, string more = "") { if (fine) return; _failed++; Console.WriteLine("FAILED  " + what + (more != "" ? ": " + more : "")); }

    internal sealed class Bench : IDisposable
    {
        public readonly Settings S = new() { Made = 7 };
        public readonly NotchView V;
        public readonly float Scale;
        public readonly SKSurface On;
        public Bench(float scale = 1, float tall = 720)
        {
            Scale = scale;
            V = NotchView.ForSettings(S);
            V.WindowTall = tall;
            V.Clock = new DateTime(2026, 7, 14, 9, 41, 0);
            V.Power = new(80, false, 9000);
            V.Weather = new(24, 1, true, "Somewhere");
            V.SignsIn = true;
            V.Walls = _walls ??= [.. Enumerable.Range(0, Wallpapers.All.Length).Select(i => Wallpapers.Preview(i, 288, 180))];
            On = SKSurface.Create(new SKImageInfo((int)(1000 * scale), (int)(tall * scale), SKColorType.Bgra8888, SKAlphaType.Premul));
        }
        static SKImage?[]? _walls;
        public void Draw() { var g = On.Canvas; g.ResetMatrix(); g.Clear(new SKColor(20, 30, 60)); g.Scale(Scale); V.DrawWindow(g); g.Flush(); }
        public int Settle(double dt = 1 / 60.0) { int n = 0; do { V.StepWindow(dt); Draw(); } while (++n < 400 && (V.WindowMoving || n < 4)); return n; }
        /// <summary>Straight to how it ends, as without movement.</summary>
        public void Jump(int pictures = 3) { V.Calm = true; for (int i = 0; i < pictures; i++) { V.StepWindow(0.8); Draw(); } }
        public void Save(string file) { using var i = On.Snapshot(); using var d = i.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(file, d.ToArray()); }
        /// <summary>Presses what is there, like the window does. What isn't the view's own changes the setting.</summary>
        public Hot Press(double x, double y)
        {
            V.Pointer = (x, y);
            var hot = V.WindowDown(x, y);
            V.StepWindow(1 / 60.0);
            V.Pressed = default;
            V.MakerDrop();
            Do_(hot, x);
            V.Pointer = null;
            return hot;
        }
        public void Do_(Hot hot, double x = 0)
        {
            if (hot.What == Do.Slide && x > 0) V.WindowSlide(hot.Which, x);
            else if (hot.What == Do.Setting) Settings.Rows[hot.Which / 10].Set(S, hot.Which % 10);
            else if (hot.What != Do.None) V.WindowTake(hot);
        }
        public void Dispose() => On.Dispose();
    }

    /// <summary>So that every row there is has a reason to show.</summary>
    static void Everything(Settings s, int i)
    {
        var label = Settings.Rows[i].Label;
        if (label == "Your own color") s.Accent = Look.Own;
        if (label == "Any other color") s.DeskColour = Look.Own;
        s.Surface = label is "Gradient" or "First color" or "Second color" ? 4 : label == "Tint" ? 3 : 0;
        s.DeskStyle = label == "Second city" ? 4 : 0;
        if (label.StartsWith("Light at")) s.Gradient = Surfaces.OwnGradient;
    }

    public static int Run(string output)
    {
        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(NotchView).TypeHandle); // before the settings, like in the notch
        string[] pages = ["General", "Look", "Looks", "Clock and fonts", "Closed notch", "Pages", "Controls", "Notifications", "Dock", "Widgets", "Desktop clock", "Wallpaper", "Maker", .. Edition.Face ? ["Face unlock"] : Array.Empty<string>(), .. Edition.Ai ? ["AI"] : Array.Empty<string>(), "About"];
        Settings.ScreensHere = ["one", "two"];

        // The picture of the design, to lay beside it.
        using (var b = new Bench(2))
        {
            (b.S.Surface, b.S.Tint, b.S.Accent) = (3, 52, 7);
            b.V.Backdrop = Wallpapers.Read(Path.Combine(Wallpapers.Folder, "anime-lantern-lake.webp"), 480, 300);
            b.V.GoWindow("Look");
            b.Settle();
            b.Save(Path.Combine(output, "design-look.png"));
        }

        foreach (var page in pages)
        {
            using var b = new Bench();
            b.S.Looks.Add(ReadyLooks.Of(b.S, "My evening one") with { Wall = "space-nebula", Surface = 1 });
            b.S.LookBefore = ReadyLooks.All[1];
            b.S.WallBefore = "x";
            b.S.Desk = true;
            b.V.GoWindow(page);
            b.V.Texts = [];
            int frames = b.Settle();
            Check("page is there", b.V.WindowPage == page, page);
            Check("rests", !b.V.WindowMoving && frames < 200, page + " " + frames);
            b.Save(Path.Combine(output, $"page {page}.png"));
            b.V.WindowWheel(-100);
            b.Settle();
            b.Save(Path.Combine(output, $"page {page} end.png"));
            foreach (var (text, needs, room) in b.V.Texts.Distinct()) if (needs > room + 0.5) Check("fits", false, $"{page}: \"{text}\" needs {needs:0}, has {room:0}");
        }

        // What moves is a section of the wallpapers, with its settings right there.
        using (var b = new Bench())
        {
            b.S.WallMoves = true;
            b.V.GoWindow("Wallpaper");
            b.Settle();
            int Movement() => b.V.WindowHots.Count(h => h.Hot.What == Do.Slide || h.Hot.What == Do.Setting && Settings.Rows[h.Hot.Which / 10].Label is "How much moves" or "How fast it moves");
            int stills = Movement();
            Check("animated: nothing moving among the stills", b.V.WindowHots.All(h => h.Hot.What != Do.WallAlive));
            b.V.WindowTake(new(Do.Window, NotchView.WinAlive));
            b.Settle();
            Check("animated: the pictures that move", b.V.WindowHots.Any(h => h.Hot.What == Do.WallAlive) && b.V.WindowHots.All(h => h.Hot.What != Do.Wall));
            Check("animated: how much and how fast", Movement() > stills, stills + " " + Movement());
            b.Save(Path.Combine(output, "page Wallpaper animated.png"));
            b.V.WindowTake(new(Do.WallKind, Wallpapers.Find("space-nebula") is >= 0 and var n ? Wallpapers.All[n].Kind : 0));
            b.Settle();
            Check("animated: and back to the stills", b.V.WindowHots.Any(h => h.Hot.What == Do.Wall));
        }

        // Face unlock once it's set up: everything is on the page, and each button asks the app for one known thing.
        if (Edition.Face)
            foreach (var (name, state) in new (string, FaceState?)[] { ("new", null), ("on", new(true, true, false, 2, 3, 1, true)), ("off", new(true, false, true, 5, 0, 0, false)) })
            {
                using var b = new Bench(2);
                b.V.GoWindow("Face unlock");
                b.V.FaceNow = state;
                b.V.Texts = [];
                b.Settle();
                b.Save(Path.Combine(output, $"face {name}.png"));
                var asked = new HashSet<string>();
                for (int k = 0; k < 2; k++)
                {
                    foreach (var h in b.V.WindowHots)
                        if (h.Hot.What == Do.Window && h.Hot.Which is >= NotchView.WinFace and < NotchView.WinDrop) asked.Add(NotchView.FaceArgs(h.Hot.Which - NotchView.WinFace)!);
                    b.V.WindowWheel(-100);
                    b.Settle();
                }
                b.Save(Path.Combine(output, $"face {name} end.png"));
                var want = name switch
                {
                    "new" => new[] { "" },
                    "on" => ["--do off", "--do skipclock", "--step test", "--do try", "--step faces", "--step add", "--step password", "--do nokeep", "--step visitors", "--step log", "--step delete"],
                    _ => ["--do on", "--do showclock", "--step test", "--step faces", "--step password", "--do keep", "--step visitors", "--step log", "--step delete"]
                };
                Check("face page asks", asked.SetEquals(want), name + ": " + string.Join(", ", asked.Order()));
                foreach (var (text, needs, room) in b.V.Texts.Distinct()) if (needs > room + 0.5) Check("fits", false, $"face {name}: \"{text}\" needs {needs:0}, has {room:0}");
            }

        // Every setting: it's shown when asked for, its place can be pressed, and that sets it.
        for (int i = 0; i < Settings.Rows.Length; i++)
        {
            var row = Settings.Rows[i];
            // It has a page of its own instead of a switch.
            if (row.Label == "Wallpapers that move") continue;
            if (Settings.Find(row.Label) != i) { Console.WriteLine("twice: " + row.Label); continue; }
            using var b = new Bench();
            Everything(b.S, i);
            b.V.Texts = [];
            b.V.ShowInWindow(i);
            b.V.Drawn = [];
            b.Jump();
            Check("is drawn", b.V.Drawn.Contains(i), row.Label);
            if (row.Words)
            {
                // Only words: nothing there may look or act like a switch, and the search still finds them.
                Check("words can't be pressed", b.V.WindowHots.All(h => h.Hot.What != Do.Setting || h.Hot.Which / 10 != i), row.Label);
                using var w = new Bench();
                foreach (char c in row.Label[..20]) w.V.WindowLetter(c);
                w.V.Drawn = []; w.Jump();
                Check("search finds", w.V.Drawn.Contains(i), row.Label);
                continue;
            }
            var hots = b.V.WindowHots.Where(h => row.Slide != null ? h.Hot == new Hot(Do.Slide, i) : row.Typed ? h.Hot.What is Do.Town or Do.Locate : row.Paste != Do.None ? h.Hot.What == row.Paste : h.Hot.What == Do.Setting && h.Hot.Which / 10 == i).ToList();
            Check("can be pressed", hots.Count >= (row.Choices?.Length ?? row.Swatches?.Length ?? 1), $"{row.Label} has {hots.Count}");
            foreach (var (area, hot) in hots)
            {
                Check("is where it says", b.V.WindowHit(area.MidX, area.MidY) == hot || row.Typed, row.Label);
                Check("is in the window", area.Left >= 228 && area.Right <= 1000 && area.Top >= 60 && area.MidY < 720, $"{row.Label} {area}");
            }
            if (row.Choices != null || row.Swatches != null || row is { Paste: Do.None, Typed: false, Slide: null })
                foreach (var hot in hots.Select(h => h.Hot).Distinct())
                {
                    Everything(b.S, i);
                    var at = b.V.WindowHots.First(h => h.Hot == hot).Area;
                    b.Press(at.MidX, at.MidY);
                    Check("sets", row.Get(b.S) == hot.Which % 10, $"{row.Label} to {hot.Which % 10}, is {row.Get(b.S)}");
                }
            else if (row.Slide is { } slide)
            {
                var at = hots[0].Area;
                b.Press(at.Left + 14, at.MidY);
                int low = row.Get(b.S);
                b.Press(at.Right - 14, at.MidY);
                Check("slides", row.Get(b.S) != low && (row.Rainbow || low == slide.From && row.Get(b.S) == slide.To), $"{row.Label} {low} to {row.Get(b.S)}");
            }
            foreach (var (text, needs, room) in b.V.Texts.Distinct()) if (needs > room + 0.5) Check("fits", false, $"{row.Label}: \"{text}\" needs {needs:0}, has {room:0}");

            // The search finds it by its name, and by keyboard it can be changed.
            using var f = new Bench();
            foreach (char c in row.Label) f.V.WindowLetter(c);
            f.V.Drawn = [];
            f.Jump();
            Check("search finds", f.V.Drawn.Contains(i), row.Label);

            using var k = new Bench();
            Everything(k.S, i);
            k.V.ShowInWindow(i);
            k.Jump();
            string key = row.Label == "Surface" || row.Paste == Do.None && !row.Typed ? "row " + i : "";
            if (key == "") continue;
            bool there = false;
            for (int n = 0; n < 200 && !there; n++) { k.Do_(k.V.WindowKey(9, false, false)); k.Jump(1); there = k.V.WindowHalt == key; }
            Check("Tab gets there", there, row.Label);
            Check("Tab brings it into view", !there || k.V.WindowHaltArea is { Top: >= 60, Bottom: <= 722 }, $"{row.Label} {k.V.WindowHaltArea}");
            int before = row.Get(k.S);
            k.Do_(k.V.WindowKey(0x27, false, false));
            if (row.Get(k.S) == before) k.Do_(k.V.WindowKey(0x25, false, false));
            Check("arrows change it", row.Get(k.S) != before || row is { Label: "Volume of notifications" }, row.Label);
        }

        // Every page can be reached with the mouse and with the arrows.
        using (var b = new Bench())
        {
            b.V.GoWindow("General");
            b.Settle();
            foreach (var (area, hot) in b.V.WindowHots.Where(h => h.Hot is { What: Do.Window, Which: >= 100 } && h.Area.Right < 228).ToList()) { b.Press(area.MidX, area.MidY); b.Settle(); Check("a click goes there", b.V.WindowPage != "", hot.ToString()); }
            Check("the last one is About", b.V.WindowPage == "About", b.V.WindowPage);
            b.V.GoWindow("General");
            b.Settle();
            while (b.V.WindowHalt != "pages") { b.V.WindowKey(9, false, false); b.Settle(); }
            foreach (var page in pages.Skip(1)) { b.V.WindowKey(0x28, false, false); b.Settle(); Check("down goes on", b.V.WindowPage == page, page + " but " + b.V.WindowPage); }
        }

        // Typing, Esc, and nothing found.
        using (var b = new Bench())
        {
            b.V.GoWindow("Look");
            foreach (char c in "color") b.V.WindowLetter(c);
            b.Settle();
            b.Save(Path.Combine(output, "search.png"));
            b.V.WindowKey(0x1B, false, false);
            Check("Esc clears", b.V.Seek.Text == "");
            foreach (char c in "qwx") b.V.WindowLetter(c);
            b.Settle();
            b.Save(Path.Combine(output, "search nothing.png"));
            b.V.WindowKey(0x1B, false, false);
            b.V.WindowKey(0x1B, false, false);
            Check("Esc closes in the end", b.V.WindowKey(0x1B, false, false) == new Hot(Do.Window, NotchView.WinClose));
            // The town.
            b.V.ShowInWindow(Settings.Find("Weather for"));
            b.Settle();
            var town = b.V.WindowHots.First(h => h.Hot.What == Do.Town).Area;
            b.V.WindowDown(town.Left + 20, town.MidY);
            foreach (char c in "Paris") b.V.WindowLetter(c);
            b.Settle();
            b.Save(Path.Combine(output, "town.png"));
            b.V.WindowKey(0x0D, false, false);
            Check("the town is taken", b.V.TownTyped == "Paris", b.V.TownTyped ?? "none");
        }

        // The preview, its states, and the surfaces.
        using (var b = new Bench())
        {
            b.V.GoWindow("Look");
            for (int m = 1; m < 3; m++) { b.V.WindowTake(new(Do.Window, NotchView.WinShow + m)); int n = b.Settle(); Check("the preview rests", n < 200, m + " " + n); b.Save(Path.Combine(output, $"preview {m}.png")); }
            b.V.WindowTake(new(Do.Window, NotchView.WinShow));
            for (int s = 0; s < Surfaces.Names.Length; s++) { (b.S.Surface, b.S.Gradient) = (s, Surfaces.OwnGradient); b.Settle(); b.Save(Path.Combine(output, $"surface {s}.png")); }
            b.V.WindowStop(NotchView.Stops[^1], 3, 9);
            b.V.WindowSay("Windows didn't take the wallpaper", true);
            b.V.StepWindow(0.02); b.Draw();
            for (int i = 0; i < 40; i++) { b.V.StepWindow(1 / 60.0); b.Draw(); }
            b.Save(Path.Combine(output, "tour.png"));
        }
        using (var b = new Bench(1, NotchView.WindowLeast)) { b.V.GoWindow("General"); b.Settle(); b.Save(Path.Combine(output, "low.png")); }

        // Looks: on, back, and saved under a name nobody has.
        {
            var s = new Settings { Made = 7, Wall = "calm-sakura", Surface = 1 };
            for (int i = 0; i < ReadyLooks.All.Length; i++)
            {
                var was = ReadyLooks.Of(s, "");
                ReadyLooks.PutOn(s, ReadyLooks.All[i]);
                var wall = s.Wall;
                s.Wall = ReadyLooks.All[i].Wall;
                Check("a look is on", ReadyLooks.On(s, ReadyLooks.All[i]) && ReadyLooks.All.Count(l => ReadyLooks.On(s, l)) == 1, ReadyLooks.All[i].Name);
                Check("its wallpaper is there", Wallpapers.Find(ReadyLooks.All[i].Wall) >= 0, ReadyLooks.All[i].Wall);
                var back = s.LookBefore!;
                Check("the one before is kept", ReadyLooks.On(new Settings { Surface = was.Surface, Gradient = was.Gradient, GradientA = was.GradientA, GradientB = was.GradientB, Tint = was.Tint, Desk = was.Desk, DeskStyle = was.DeskStyle, DeskColour = was.DeskColour, DeskSize = was.DeskSize, DeskPlace = was.DeskPlace, Widgets = was.Widgets, Dock = was.Dock, Wall = was.Wall, WallMoves = was.WallMoves, Accent = was.Accent, Back = was.Back, Font = was.Font, ClockFont = was.ClockFont, Corners = was.Corners, Pointing = was.Pointing, DockStyle = was.DockStyle }, back));
            }
            (s.Accent, s.Back) = (1, 3);
            ReadyLooks.PutOn(s, ReadyLooks.All[0]);
            Check("pure black is pure black, with nothing red on it", s.Accent == 0 && s.Back == 0 && s.Surface == 0);
            Check("every ready-made look brings its own color", ReadyLooks.All.All(l => l.Accent is >= 0 and not 1 && l.Back == 0));
            (s.Surface, s.Gradient, s.WallTones) = (2, 0, [0x5A2A10, 0x103A5A, 0x2A5A30]);
            var colored = Settings.Rows[Settings.Find("Notch in the colors of the wallpaper")];
            colored.Set(s, 1);
            Check("the notch takes the wallpaper's colors", s.Surface == 4 && s.Gradient == Surfaces.WallGradient && colored.Get(s) == 1);
            colored.Set(s, 0);
            Check("and goes back to what it was", s.Surface == 2 && s.Gradient == 0 && colored.Get(s) == 0);
            var sounds = Settings.Rows[Settings.Find("Sound of notifications")];
            Check("the sounds keep their numbers, the new one stands with ours", Settings.Tones[3] == "Windows" && Settings.Tones[4] == "None" && sounds.At(3) == Settings.ChimeTone && sounds.PlaceOf(Settings.WindowsTone) == 4 && Settings.OwnTone(Settings.ChimeTone) && !Settings.OwnTone(Settings.NoTone));
            using (var halves = SKSurface.Create(new SKImageInfo(96, 54)))
            {
                using var ink = new SKPaint { Color = new(20, 40, 240) };
                halves.Canvas.DrawRect(0, 0, 40, 54, ink);
                ink.Color = new(255, 230, 40); halves.Canvas.DrawRect(40, 0, 56, 54, ink);
                using var picture = halves.Snapshot();
                var tones = WallTones.Of(picture);
                SKColor Of(int c) => new(0xFF000000 | (uint)c);
                Check("three colors, the left one from the left, none too bright", tones.Length == 3 && Of(tones[0]).Blue > Of(tones[0]).Red && Of(tones[1]).Red > Of(tones[1]).Blue && tones.All(c => 0.3 * Of(c).Red + 0.59 * Of(c).Green + 0.11 * Of(c).Blue <= 0.55 * 255 + 1), string.Join(' ', tones.Select(c => c.ToString("X6"))));
                using var grey = SKSurface.Create(new SKImageInfo(48, 27)); grey.Canvas.Clear(new(90, 90, 90)); using var flat = grey.Snapshot();
                Check("a gray picture gives grays", WallTones.Of(flat).All(c => (c >> 16) == (c & 255) && (c >> 8 & 255) == (c & 255)));
            }
            s.Looks.Add(ReadyLooks.Of(s, ReadyLooks.NameFor(s, "")));
            Check("names", s.Looks[0].Name == "My look 1" && ReadyLooks.NameFor(s, "") == "My look 2" && ReadyLooks.NameFor(s, "Night drive") == "Night drive 2");
        }

        Maker(output);
        NotchPart(output);
        Speed();
        // Following the wallpaper, and back again.
        {
            var s2 = new Settings { Made = 9, Wall = "calm-fuji", WallTones = [0x204060, 0x3060A0, 0x102030], Corners = 55, Font = 7 };
            s2.Match(true);
            Check("matches a calm picture", s2.Font == 3 && s2.Surface == 2 && s2.Accent == Look.Own);
            s2.Wall = "cars-tunnel";
            Check("follows the next one", s2.FollowMatch() && s2.Font == 5 && s2.Corners == 36 && !s2.FollowMatch());
            s2.Match(false);
            Check("and goes back", s2.Font == 7 && s2.Corners == 55 && s2.Surface == 0 && s2.Accent == 0);
        }
        // Undo and reset.
        using (var u = new Bench())
        {
            u.V.GoWindow("Desktop clock"); u.Jump();
            Check("nothing to reset or take back at first", u.V.PageReset().Count == 0 && u.V.TakeBack().Count == 0);
            u.S.DeskShadow = 2; u.S.DeskSize = 150; u.Jump();
            Check("reset knows what changed", u.V.PageReset().Count == 2);
            var back2 = u.V.TakeBack();
            foreach (var (row, value) in back2) Settings.Rows[row].Set(u.S, value);
            Check("taken back", u.S.DeskShadow == 1 && u.S.DeskSize == 100, $"{u.S.DeskShadow} {u.S.DeskSize}");
        }
        // Darker, grey.
        using (var white = SKSurface.Create(new SKImageInfo(8, 8)))
        {
            white.Canvas.Clear(new SKColor(200, 100, 50));
            using var w8 = white.Snapshot();
            using var made = Wallpapers.Adjusted(w8, 50, 0, 0);
            using var bits = Wallpapers.Pixels(made);
            var c = bits.GetPixel(4, 4);
            Check("dimmed and grey", Math.Abs(c.Red - c.Green) < 2 && Math.Abs(c.Green - c.Blue) < 2 && c.Red is > 40 and < 80, c.ToString());
        }
        Console.WriteLine(_failed == 0 ? "all ok" : _failed + " failed");
        return _failed;
    }

    /// <summary>The wallpaper maker: add, move, size, turn, type, undo, and everything by keyboard.</summary>
    static void Maker(string output)
    {
        using var b = new Bench();
        var v = b.V;
        v.Texts = [];
        v.GoWindow("Maker");
        b.Settle();
        NotchView.Make Of(Hot h) => (NotchView.Make)(h.Which / 100);
        SKRect Spot(Hot hot) => v.WindowHots.LastOrDefault(h => h.Hot == hot).Area;
        /* Into view and pressed, like somebody would. */
        void Click(Hot hot)
        {
            for (int i = 0; i < 30 && Spot(hot) is var r && (r.IsEmpty || r.Height < 12); i++) { v.WindowWheel(-1); b.Settle(); }
            var at = Spot(hot);
            Check("maker: can be pressed", !at.IsEmpty, Of(hot) + " " + hot.Which % 100);
            if (at.IsEmpty) return;
            b.Press(at.MidX, at.MidY);
            b.Settle();
        }
        void Top() { v.WindowWheel(100); b.Settle(); }
        void Drag(SKPoint from, SKPoint to)
        {
            v.Pointer = (from.X, from.Y);
            v.WindowDown(from.X, from.Y);
            for (int i = 1; i <= 8; i++) { v.MakerDrag(from.X + (to.X - from.X) * i / 8, from.Y + (to.Y - from.Y) * i / 8); v.StepWindow(1 / 60.0); b.Draw(); }
            v.MakerDrop();
            v.Pressed = default;
            v.Pointer = null;
            b.Settle();
        }
        SKPoint Middle(MakerLayer l) => new(v.MakerStage.Left + (float)l.X * v.MakerStage.Width, v.MakerStage.Top + (float)l.Y * v.MakerStage.Height);

        Check("maker: starts with time and date", v.Made_.Layers.Select(l => l.Kind).SequenceEqual(["time", "date"]));
        Click(NotchView.Maker(NotchView.Make.Add, 2));
        Check("maker: words are added and chosen", v.Made_.Layers.Count == 3 && v.MakerAt == 2);
        Click(NotchView.Maker(NotchView.Make.Words));
        Check("maker: the words field takes the keyboard", v.WindowTyping == v.MakerWords);
        v.MakerWords.Text = "";
        foreach (char c in "Good morning") v.WindowLetter(c);
        b.Settle();
        Check("maker: typing shows", v.Made_.Layers[2].Words == "Good morning", v.Made_.Layers[2].Words);
        v.WindowKey(0x0D, false, false);
        Top();
        Click(NotchView.Maker(NotchView.Make.Add, 4));
        Check("maker: rays go behind what is written", v.Made_.Layers[0].Kind == "rays" && v.MakerAt == 0);
        string photo = Path.Combine(Wallpapers.Folder, "anime-lantern-lake.webp");
        v.MakerPicked(photo, false);
        b.Settle();
        Check("maker: a picture is added", v.Made_.Layers[^1] is { Kind: "picture" } && v.MakerAt == v.Made_.Layers.Count - 1);
        Top();
        var was = v.Made_.Layers[v.MakerAt];
        var from = Middle(was);
        Drag(from, new(from.X + 120, from.Y - 60));
        var now = v.Made_.Layers[v.MakerAt];
        Check("maker: dragging moves", Math.Abs(now.X - was.X - 120 / v.MakerStage.Width) < 0.01 && now.Y < was.Y, $"{now.X} {now.Y}");
        var corner = Spot(NotchView.Maker(NotchView.Make.Resize));
        Drag(new(corner.MidX, corner.MidY), new(corner.MidX + 40, corner.MidY + 25));
        Check("maker: the corner resizes", v.Made_.Layers[v.MakerAt].Size > now.Size * 1.1, v.Made_.Layers[v.MakerAt].Size.ToString());
        var spin = Spot(NotchView.Maker(NotchView.Make.Spin));
        Drag(new(spin.MidX, spin.MidY), new(spin.MidX + 45, spin.MidY + 20));
        Check("maker: the handle turns", Math.Abs(v.Made_.Layers[v.MakerAt].Turn) > 8, v.Made_.Layers[v.MakerAt].Turn.ToString());
        b.Save(Path.Combine(output, "maker picture.png"));
        double turned = v.Made_.Layers[v.MakerAt].Turn;
        v.WindowKey('Z', false, true);
        b.Settle();
        Check("maker: undo takes back one drag", v.Made_.Layers[v.MakerAt].Turn == 0 && turned != 0);
        Click(NotchView.Maker(NotchView.Make.Undo));
        Check("maker: and the one before", Math.Abs(v.Made_.Layers[v.MakerAt].Size - now.Size) < 1e-9);
        Check("maker: unsaved is told", v.MakerUnsaved);

        int count = v.Made_.Layers.Count;
        Click(NotchView.Maker(NotchView.Make.Down, count - 1));
        Check("maker: reorders", v.Made_.Layers[count - 2].Kind == "picture");
        Click(NotchView.Maker(NotchView.Make.Remove, count - 2));
        Check("maker: removes", v.Made_.Layers.Count == count - 1 && v.Made_.Layers.All(l => l.Kind != "picture"));
        Click(NotchView.Maker(NotchView.Make.Pick, v.Made_.Layers.FindIndex(l => l.Kind == "words")));
        Click(NotchView.Maker(NotchView.Make.Font, 3));
        Click(NotchView.Maker(NotchView.Make.Color, 5));
        Click(NotchView.Maker(NotchView.Make.SizeBar));
        var words = v.Made_.Layers[v.MakerAt];
        Check("maker: font and color", words is { Font: 3, Color: 0xFFD24A, Words: "Good morning" }, words.ToString());
        b.Save(Path.Combine(output, "maker words.png"));
        v.WindowWheel(-3.2); b.Settle(); b.Save(Path.Combine(output, "maker controls.png"));
        v.WindowWheel(-4); b.Settle(); b.Save(Path.Combine(output, "maker layers.png"));
        v.WindowWheel(-100); b.Settle(); b.Save(Path.Combine(output, "maker walls.png"));
        Click(NotchView.Maker(NotchView.Make.Back, 2));
        Check("maker: two colors", v.Made_.Back == "gradient");
        Click(NotchView.Maker(NotchView.Make.ColorB, 7));
        v.WindowWheel(-100); b.Settle(); b.Save(Path.Combine(output, "maker gradient.png"));
        Top(); b.Save(Path.Combine(output, "maker gradient top.png"));
        foreach (var (text, needs, room) in (v.Texts ?? []).Distinct()) if (needs > room + 0.5) Check("fits", false, $"maker: \"{text}\" needs {needs:0}, has {room:0}");

        int selected = v.MakerAt;
        foreach (int key in new[] { 0x08, 0x2E })
        {
            v.Choose(0);
            int had = v.Made_.Layers.Count;
            v.WindowKey(key, false, false); v.StepWindow(0.1); b.Draw();
            b.Save(Path.Combine(output, "maker removing.png"));
            Check("maker: Backspace and Delete remove", v.Made_.Layers.Count == had - 1, key.ToString());
            b.Settle();
            v.MakerUndo();
            Check("maker: and undo brings it back", v.Made_.Layers.Count == had);
        }
        v.Choose(selected);

        // Windows' part is left to the window.
        Check("maker: setting it is for Windows", !v.WindowTake(NotchView.Maker(NotchView.Make.Set)) && !v.WindowTake(NotchView.Maker(NotchView.Make.Add, 3)));

        // By keyboard: every stop is reached, and arrows move and size.
        Top();
        var seen = new HashSet<string>();
        for (int i = 0; i < 300; i++) { v.WindowKey(9, false, false); b.Jump(1); seen.Add(v.WindowHalt); }
        foreach (var key in new[] { "maker stage", "maker bar 400", "maker bar 500", "maker font 0", "maker row 0" }) Check("maker: Tab gets there", seen.Contains(key), key);
        v.Calm = false;
        v.Choose(1);
        b.Settle();
        void To(string key) { for (int i = 0; i < 300 && v.WindowHalt != key; i++) { v.WindowKey(9, false, false); b.Jump(1); } }
        To("maker stage");
        var before = v.Made_.Layers[v.MakerAt];
        v.WindowKey(0x27, false, false); v.WindowKey(0x28, true, false); b.Jump(1);
        var moved = v.Made_.Layers[v.MakerAt];
        Check("maker: arrows move", moved.X > before.X && moved.Y > before.Y);
        To("maker bar 500");
        v.WindowKey(0x27, false, false); b.Jump(1);
        Check("maker: arrows turn", v.Made_.Layers[v.MakerAt].Turn > moved.Turn);

        // Kept and read again as it was.
        var kept = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(b.S))!;
        Check("maker: saved", kept.Maker.Design.Written() == v.Made_.Written());

        // Painted large, as for the screen.
        var design = new MakerDesign { Back = "wall", Layers = [MakerLayer.New("rays"), MakerLayer.New("time"), MakerLayer.New("date"), MakerLayer.New("words") with { Words = "Stay a while", Font = 3, Turn = -6 }, MakerLayer.New("picture", photo) with { X = 0.82, Y = 0.72, Size = 0.28, Turn = 8 }] };
        using var large = SKSurface.Create(new SKImageInfo(2560, 1440));
        // The pictures are read away from the window's thread. Painting is on it, so that is what counts.
        using var behind = Wallpapers.Preview(Wallpapers.Find(design.Wall), 2560, 1440);
        using var own = MakerArt.Load(photo, 2560);
        var timer = Stopwatch.StartNew();
        MakerArt.Draw(large.Canvas, design, 2560, 1440, new DateTime(2026, 7, 14, 9, 41, 0), behind, _ => own);
        Console.WriteLine($"maker at 2560x1440: {timer.Elapsed.TotalMilliseconds:0} ms");
        using var shot = large.Snapshot();
        using var data = shot.Encode(SKEncodedImageFormat.Png, 90);
        File.WriteAllBytes(Path.Combine(output, "maker large.png"), data.ToArray());
    }

    /// <summary>The same looks in the notch, by themselves: whether they keep to the place the Desktop page has for them.</summary>
    static void NotchPart(string output)
    {
        var s = new Settings { Made = 7, LookBefore = ReadyLooks.All[1] };
        s.Looks.Add(ReadyLooks.Of(s, "My evening one") with { Wall = "space-nebula" });
        var v = new NotchView { Settings = s, Clock = new DateTime(2026, 7, 14, 9, 41, 0), Calm = true, Walls = [.. Enumerable.Range(0, Wallpapers.All.Length).Select(i => Wallpapers.Preview(i, 288, 180))] };
        using var on = SKSurface.Create(new SKImageInfo(1000, 520));
        var g = on.Canvas;
        var part = typeof(NotchView).GetMethod("LooksPart", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        for (int i = 0; i < 3; i++)
        {
            v.Step(0.8);
            g.ResetMatrix(); g.Clear(SKColors.Black); g.Scale(2); g.Translate(250, 0);
            part.Invoke(v, [g, 1.0]);
        }
        g.Flush();
        using var shot = on.Snapshot();
        using var pixels = SKBitmap.FromImage(shot);
        int left = 1000, right = 0, top = 520, low = 0;
        for (int y = 0; y < 520; y++) for (int x = 0; x < 1000; x++) if (pixels.GetPixel(x, y) is { Red: > 40 } or { Green: > 40 } or { Blue: > 40 }) (left, right, top, low) = (Math.Min(left, x), Math.Max(right, x), Math.Min(top, y), Math.Max(low, y));
        Check("the looks in the notch keep to their place", left >= 2 * (250 - 218) && right <= 2 * (250 + 218) && top >= 2 * 96 && low <= 2 * 230, $"{left / 2 - 250} {right / 2 - 250} {top / 2} {low / 2}");
        using var d = shot.Encode(SKEncodedImageFormat.Png, 90);
        File.WriteAllBytes(Path.Combine(output, "notch-looks.png"), d.ToArray());
    }

    static void Speed()
    {
        foreach (float scale in new[] { 1f, 1.5f, 2f })
            foreach (var page in new[] { "Look", "General", "Wallpaper" })
            {
                using var b = new Bench(scale);
                b.V.GoWindow(page);
                b.Settle();
                var t = Stopwatch.StartNew();
                for (int i = 0; i < 40; i++) { b.V.StepWindow(1 / 60.0); b.Draw(); }
                Console.WriteLine($"{page} at {scale}x: {t.Elapsed.TotalMilliseconds / 40:0.0} ms a picture");
            }
    }
}
