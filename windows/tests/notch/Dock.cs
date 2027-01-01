// Pictures and checks of the dock:   dotnet bin/Release/net10.0/NotchTest.dll /tmp/dock-shots dock
using System.Diagnostics;
using System.Globalization;
using FaceUnlock.Notch;
using SkiaSharp;
using Page_ = FaceUnlock.Notch.Page;
using DockView = FaceUnlock.Notch.NotchView.DockView;

static class DockTest
{
    static SKImage Icon(uint top, uint low, string svg)
    {
        using var s = SKSurface.Create(new SKImageInfo(256, 256, SKColorType.Bgra8888, SKAlphaType.Premul));
        var g = s.Canvas;
        g.Clear(SKColors.Black.WithAlpha(0));
        using var fill = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new(0, 0), new(0, 256), [new(top), new(low)], SKShaderTileMode.Clamp) };
        g.DrawRoundRect(0, 0, 256, 256, 66, 66, fill);
        using var line = new SKPaint { IsAntialias = true, Color = SKColors.White, Style = SKPaintStyle.Stroke, StrokeWidth = 1.9f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
        g.Translate(59, 59); g.Scale(5.76f);
        using var p = SKPath.ParseSvgPathData(svg)!;
        g.DrawPath(p, line);
        return s.Snapshot();
    }
    static readonly SKImage Folder = Icon(0xFF6ECBFF, 0xFF1C84F0, "M4 7 A2 2 0 0 1 6 5 L9.5 5 L11.5 7.5 L18 7.5 A2 2 0 0 1 20 9.5 L20 17 A2 2 0 0 1 18 19 L6 19 A2 2 0 0 1 4 17 Z"),
        Globe = Icon(0xFF5EE0C0, 0xFF119A86, "M12 2.5 A9.5 9.5 0 1 1 11.99 2.5 Z M2.5 12 L21.5 12 M12 2.5 C6 8 6 16 12 21.5 C18 16 18 8 12 2.5"),
        Photo = Icon(0xFFFFB26B, 0xFFF0567A, "M4 4 L20 4 L20 20 L4 20 Z M9 7.2 A1.8 1.8 0 1 1 8.99 7.2 Z M20 15 L15.5 10.5 L6 20"),
        Mail = Icon(0xFF8FB4FF, 0xFF3A62EA, "M3 5 L21 5 L21 19 L3 19 Z M3 7 L12 13 L21 7"),
        Chat = Icon(0xFF7BE88A, 0xFF23A94C, "M12 3 A9 9 0 1 1 7.5 19.8 L3 21 L4.2 16.5 A9 9 0 0 1 12 3 Z"),
        Shell = Icon(0xFF55565F, 0xFF1E1F25, "M4 17 L10 11 L4 5 M12 19 L20 19"),
        Game = Icon(0xFFC98BFF, 0xFF7A35E0, "M7 7 L17 7 A5 5 0 0 1 21 12 L20.5 17 L17.5 17 L15.5 14.5 L8.5 14.5 L6.5 17 L3.5 17 L3 12 A5 5 0 0 1 7 7 Z M8.5 9.3 L8.5 12.3 M7 10.8 L10 10.8");

    static DockWindow Win(nint id, string title, double aspect = 1.6, SKImage? picture = null) => new(id, title, Aspect: aspect, Picture: picture);
    static SKImage Page(uint c, double aspect)
    {
        int w = 800, h = (int)(w / aspect);
        using var s = SKSurface.Create(new SKImageInfo(w, h));
        s.Canvas.Clear(new SKColor(0xFFF4F5F8));
        using var p = new SKPaint { Color = new(c) };
        s.Canvas.DrawRect(0, 0, w, 60, p);
        p.Color = new(0xFFC6CAD4);
        for (int y = 100; y < h - 40; y += 44) s.Canvas.DrawRect(50, y, 300 + y * 7 % 380, 18, p);
        return s.Snapshot();
    }

    static List<DockApp> Few(string open = "folder,web,photos,chat") => [.. new (string, string, SKImage?, DockWindow[])[]
    {
        (DockApp.Start, "Start", null, []), ("folder", "File Explorer", Folder, [Win(11, "Downloads", 1.7, Page(0xFF6ECBFF, 1.7))]), ("web", "Browser", Globe, [Win(21, "Physics lab: how to measure g with a pendulum and a phone", 1.6, Page(0xFF119A86, 1.6)), Win(22, "Paper Boats", 1.6, Page(0xFF3A62EA, 1.6)), Win(23, "", 0.6, Page(0xFFF0567A, 0.6))]),
        ("photos", "Photos", Photo, [Win(31, "Lantern lake.jpg", 1.33, Page(0xFFF0567A, 1.33))]), ("mail", "Mail", Mail, []), ("chat", "Messages", Chat, [Win(51, "Messages")]), ("terminal", "Terminal", Shell, []), ("games", "Games", Game, [])
    }.Select(a => new DockApp(a.Item1, a.Item2, a.Item3, true, open.Split(',').Contains(a.Item1) ? a.Item4 : [], Active: a.Item1 == "photos"))];

    static List<DockApp> Many(int n) => [Few()[0], .. Enumerable.Range(1, n - 1).Select(i => new DockApp("app" + i, "App number " + i, new[] { Folder, Globe, Photo, Mail, Chat, Shell, Game }[i % 7], i < n / 2, i % 3 == 0 ? [Win(100 + i, "Window")] : []))];

    public static int Run(string output, Action<string, bool> check, SKImage art)
    {
        SKImage? wall = null;
        foreach (var f in new[] { "calm-lantern-pagoda.webp" }) if (File.Exists(Path.Combine(Wallpapers.Folder, f))) wall = SKImage.FromEncodedData(Path.Combine(Wallpapers.Folder, f));
        float W = 1600, H = 1000;
        DockView view = null!;
        DockView Fresh(List<DockApp>? apps = null, int side = 0, int size = 100, bool hides = false, bool song = true, float w = 1600, float h = 1000)
        {
            (W, H) = (w / (size / 100f), h / (size / 100f));
            var v = new DockView { Settings = new Settings { DockStyle = 1, DockSide = side, DockSize = size, DockHides = hides }, Screen = new(W, H), Clock = new(2026, 12, 26, 8, 41, 0), Power = new(82, false, 9000), HasOwn = true };
            if (song) v.Track = new("Paper Boats", "Nora Lind", art, true, default, TimeSpan.FromMinutes(3), DateTime.UtcNow, true, true, true);
            v.Apps = apps ?? Few();
            v.Step(1 / 60.0);
            return v;
        }
        void Go(double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) view.Step(1 / 60.0); }
        using var paper = SKSurface.Create(new SKImageInfo(3200, 2000, SKColorType.Bgra8888, SKAlphaType.Premul));
        void Shot(string name, SKRect? part = null)
        {
            float k = 3200 / W;
            var g = paper.Canvas;
            g.ResetMatrix();
            g.Clear(new SKColor(0x60, 0x68, 0x90));
            if (wall != null) g.DrawImage(wall, new SKRect(0, 0, 3200, 2000), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            g.Save();
            g.Scale(k);
            g.ClipRect(view.Area); // what lies outside would be cut off by its window
            view.Draw(g);
            g.Restore();
            var cut = part is { } p ? new SKRectI((int)(p.Left * k), (int)(p.Top * k), (int)(p.Right * k), (int)(p.Bottom * k)) : new SKRectI(0, 0, 3200, 2000);
            using var picture = paper.Snapshot(cut);
            using var data = picture.Encode(SKEncodedImageFormat.Png, 90);
            using var file = File.Create(Path.Combine(output, "dock-" + name + ".png"));
            data.SaveTo(file);
        }
        SKRect Low() => new(300 * W / 1600, H - 330, 1300 * W / 1600, H);
        void Over(string id) { var p = view.Where(id); view.Point(p.X, p.Y); }

        // ---- as in the picture ----
        view = Fresh(); Go(0.5); Shot("0-rest", new(350, 800, 1250, 1000));
        var sizes = view.Places.ToArray();
        check("icons are 50 and 10 apart", sizes.All(s => Math.Abs(s.Size - 50) < 0.01) && Math.Abs(sizes[1].At - sizes[0].At - 60) < 0.01);
        Over("photos"); Go(0.3);
        var big = view.Places.ToDictionary(p => p.Id, p => p.Size);
        check("1.75, 1.27 and 1.0 under the pointer", Math.Abs(big["photos"] - 87.5) < 0.9 && Math.Abs(big["web"] - 63.6) < 1.2 && Math.Abs(big["mail"] - 63.6) < 1.2 && Math.Abs(big["folder"] - 50) < 0.3);
        Shot("1-photos", new(350, 800, 1250, 1000));
        view.Settings.Surface = 0;
        view.Step(0.2); Go(0.4); Shot("2-window", Low());
        check("its window shows after a moment", view.PanelFor == "photos" && view.CardOf(31) is { } c0 && Math.Abs(c0.Width - 220) < 0.01 && Math.Abs(c0.Height - 150) < 0.01);

        // What is under the pointer stays under it, and nothing jumps from one place to the next.
        view = Fresh(); Go(0.2);
        float most = 0, last = float.NaN; bool on = true, inside = true;
        var (from, to) = view.Ends;
        view.Point(from + 20, H - 50); Go(0.6);
        for (float x = from + 20; x < to - 10; x += 1)
        {
            view.Point(x, H - 50); view.Step(1 / 120.0);
            var at = view.Places.ToDictionary(p => p.Id, p => p.At);
            if (!float.IsNaN(last)) most = Math.Max(most, Math.Abs(at["chat"] - last));
            last = at["chat"];
            inside &= view.Ends.From >= 6 && view.Ends.To <= W - 6;
            // The rest place under the pointer is the same app.
            float rest = x - from - 14; int i = (int)(rest / 60);
            if (i < 8 && rest % 60 is > 2 and < 48) on &= view.HitTest(x, H - 50).Id == view.Places.ElementAt(i).Id;
        }
        check("what is under the pointer stays under it", on);
        check($"following it is smooth (at most {most:0.00} for each point)", most < 1.2);

        // ---- the card slides ----
        view = Fresh(); Go(0.2); Over("folder"); Go(0.6);
        float a0 = view.CardOf(11)!.Value.MidX;
        view.Point(view.Where("web").X, H - 50); view.Step(1 / 60.0);
        float a1 = view.CardOf(21)!.Value.MidX;
        for (int i = 0; i < 4; i++) { Shot("3-slide-" + i, Low()); Go(0.05); }
        Go(0.5);
        float a2 = view.CardOf(21)!.Value.MidX;
        check($"the card slides from app to app ({a0:0}, {a1:0}, {a2:0})", Math.Abs(a1 - a0) < 60 && Math.Abs(a2 - a1) > 20);
        var second = view.CardOf(22)!.Value;
        view.Point(second.MidX, second.MidY); Go(0.4); Shot("4-second", Low());
        check("the pointer can go up to a window", view.HitTest(second.MidX, second.MidY) == new DockHit(DockDo.Window, "web", 22));
        check("and to its cross", view.HitTest(second.Right - 15, second.Top + 15) == new DockHit(DockDo.CloseWindow, "web", 22));
        view.Leave(); Go(1); check("they go when the pointer does", view.PanelFor == "" && !view.Moving);

        // ---- every design ----
        for (int i = 0; i < DockShape.All.Length; i++)
        {
            var shape = DockShape.All[i];
            view = Fresh([.. Few(), new DockApp(DockApp.Bin, "Recycle Bin", null, true, [])]); view.Settings.DockStyle = i; view.Again(); Go(1.2); Shot($"d{i}-rest", shape.Left ? new(0, 0, 420, 1000) : new(0, 800, 1600, 1000));
            check($"{shape.Name}: at rest", !view.Moving && view.Visible && view.Area.Height > 0);
            check($"{shape.Name}: each icon is found where it is", view.Places.All(p => { var at = view.Where(p.Id); return view.HitTest(at.X, at.Y).Id == p.Id; }));
            Over("photos"); Go(0.3); Shot($"d{i}-point", new(0, 800, 1600, 1000)); Go(0.6); Shot($"d{i}-window", shape.Left ? new(0, 0, 520, 1000) : Low());
            check($"{shape.Name}: its window shows", view.PanelFor == "photos" && view.CardOf(31) is { } c1 && (shape.Left ? c1.Left > shape.Keeps && c1.Bottom < H : c1.Bottom < H - shape.Keeps && c1.Left > 0));
            view.Leave(); Go(1.2);
            foreach (int n in new[] { 14, 30 })
            {
                view = Fresh([Few()[0], new DockApp(DockApp.Search, "Search", null, true, []), .. Many(n).Skip(1)], w: 1366, h: 768); view.Settings.DockStyle = i; view.Again(); Go(1.2);
                bool fits = true;
                foreach (int k in new[] { 1, n / 2, n - 1 }) { Over("app" + k); Go(0.25); var all = view.Places.ToArray(); fits &= all.All(p => p.At - p.Size / 2 > 0 && p.At + p.Size / 2 < (shape.Left ? H : W)) && all.Zip(all.Skip(1)).All(p => p.Second.At - p.Second.Size / 2 >= p.First.At + p.First.Size / 2 - 0.1); }
                Shot($"d{i}-many-{n}", new(0, H - 160, W, H));
                check($"{shape.Name}: {n} apps fit and none lies on another", fits);
            }
            foreach (int side in new[] { 1, 2 })
            {
                view = Fresh(side: side); view.Settings.DockStyle = i; view.Again(); Go(1.2); Over("chat"); Go(0.3); if (side == 1) Shot($"d{i}-left", new(0, 0, 420, 1000));
                check($"{shape.Name}: at side {side}", view.Places.All(p => { var at = view.Where(p.Id); return view.HitTest(at.X, at.Y).Id == p.Id && at.X > 0 && at.X < W && at.Y > 0 && at.Y < H; }));
            }
        }
        for (int f = 0; f < 6; f++) { view = Fresh(); view.Settings.DockStyle = 0; view.Settings.Surface = f; view.Again(); Go(1.2); Over("photos"); Go(0.4); Shot($"notch-surface-{f}", new(350, 840, 1250, 1000)); }
        view = Fresh(); view.Settings.DockStyle = 0; view.Yields = true; Go(1.5); check("behind a large window it goes away", !view.Visible && !view.Moving); view.Wake(); Go(0.3); check("and comes back at the edge", view.Visible); view.Yields = false; Go(1.5); check("and stays once the window is gone", view.Visible && !view.Moving);
        view = Fresh(); Go(1); view.Settings.DockStyle = 2; view.Again(); Go(0.1); Shot("d-swap-0", Low()); Go(0.12); Shot("d-swap-1", Low()); Go(0.06); Shot("d-swap-2", Low()); Go(1);
        check("another design comes in the place of the one before", view.Ends == (0, W) && !view.Moving);
        view = Fresh(); view.Settings.DockStyle = 2; view.Again(); Go(1); var note = view.HitTest(30, H - 24); check("in the bar the song is at the left: " + note.What, note.What == DockDo.Play && view.HitTest(W - 20, H - 24).What == DockDo.Bell && view.HitTest(W - 60, H - 24).What == DockDo.Time && view.HitTest(400, H - 24).What == DockDo.None);
        view = Fresh(); view.Settings.DockStyle = 3; view.Again(); Go(1); check("between two islands is nothing", !view.Contains(330, H - 40) && view.Contains(40, H - 40));

        // ---- the song's card ----
        view = Fresh(); Go(1);
        var words = view.Ends; float sx = 0;
        for (float x = words.From; x < words.To && sx == 0; x += 1) if (view.HitTest(x, H - 50).What == DockDo.Song) sx = x + 6;
        view.Press(sx, H - 50); var did = view.Release(sx, H - 50); Go(0.4);
        check("a click on the song brings its card", did.What == DockDo.None && view.SongOut);
        Shot("song-card", new(300, 700, 1600, 1000));
        var found = new HashSet<DockDo>();
        for (float y = H - 260; y < H - 90; y += 4) for (float x = 0; x < W; x += 4) { var hit = view.HitTest(x, y); if (hit.What is DockDo.Previous or DockDo.Play or DockDo.Next or DockDo.MusicPage && found.Add(hit.What)) view.Point(x, y); }
        check("it has its three buttons and leads to the music: " + string.Join(",", found) + $" at {view.Ends} {view.SongOut}", found.Count == 4);
        view.Leave(); Go(1.2); check("and goes when the pointer does", !view.SongOut && !view.Moving);

        // ---- the ends of an island ----
        foreach (var style in new[] { 0, 1, 3 })
        {
            view = Fresh([.. Few(), new DockApp(DockApp.Bin, "Recycle Bin", null, true, [])], song: false); view.Settings.DockStyle = style; view.Settings.Surface = 0; view.Again(); Go(1.2);
            foreach (var (id, name) in new[] { (DockApp.Start, "first"), (DockApp.Bin, "last") }) { Over(id); Go(0.6); Shot($"end-{style}-{name}", new(0, 800, 1600, 1000)); }
        }

        // ---- the sides ----
        foreach (var (side, name) in new[] { (1, "left"), (2, "right") })
        {
            view = Fresh(side: side); Go(0.4); Over("photos"); Go(0.25);
            Shot("5-" + name + "-name", side == 1 ? new(0, 100, 500, 900) : new(1100, 100, 1600, 900));
            Go(0.5); Shot("5-" + name + "-window", side == 1 ? new(0, 100, 500, 900) : new(1100, 100, 1600, 900));
            check(name + ": the window is beside it", view.CardOf(31) is { } b && (side == 1 ? b.Left > 90 : b.Right < W - 90));
            view = Fresh(Many(24), side, h: 800, w: 1280); Go(0.6); Over("app12"); Go(0.3); Shot("5-" + name + "-many");
            check(name + ": 24 apps fit", view.Ends.From >= 0 && view.Ends.To <= H);
        }

        // ---- many, long, large, small ----
        foreach (int n in new[] { 14, 20, 32, 60 })
        {
            view = Fresh(Many(n), w: 1366, h: 768); Go(0.6);
            bool fits = view.Ends.From >= 0 && view.Ends.To <= W;
            foreach (int k in new[] { 1, n / 2, n - 1 }) { Over("app" + k); Go(0.4); fits &= view.Ends.From >= 0 && view.Ends.To <= W && view.Places.All(p => p.At - p.Size / 2 > 0 && p.At + p.Size / 2 < W); }
            Over("app" + n / 2); Go(0.4); Shot("6-many-" + n, new(0, H - 260, W, H));
            check($"{n} apps never leave the screen (icons {view.IconSize:0.0})", fits);
        }
        foreach (int size in new[] { 70, 140 }) { view = Fresh(size: size); Go(0.3); Over("chat"); Go(0.3); Shot("7-size-" + size, new(0, H - 260, W, H)); }
        var longs = Few(); longs[5] = longs[5] with { Name = "A program with a name that is so long that nobody would read it all", Windows = [] };
        view = Fresh(longs); view.Track = new("The song that never ends and goes on and on", "An orchestra with a very long name", null, false, default, default, DateTime.UtcNow, false, false, false); view.Power = new(null, true, 0); Go(1); Over("chat"); Go(0.3); Shot("8-long", Low());

        // ---- attention, moving, taking out ----
        view = Fresh(); Go(0.3); var wants = Few(); wants[5] = wants[5] with { Wants = true }; view.Apps = wants; view.Step(1 / 60.0);
        for (int i = 0; i < 5; i++) { Go(0.11); Shot("9-hop-" + i, Low()); }
        Go(3); check("it hops and then only glows, at rest", !view.Moving); Shot("9-glow", Low());
        view.Calm = true; view.Apps = Few(); Go(0.1); view.Apps = wants; Go(0.2); check("without movement it doesn't hop", !view.Moving); Over("mail"); Go(0.05); Shot("9-calm", Low());

        view = Fresh(); Go(0.3); var start = view.Where("chat"); view.Press(start.X, start.Y); view.Point(start.X - 40, start.Y - 10); Go(0.1); view.Point(start.X - 130, start.Y - 14); Go(0.1); Shot("10-drag", Low()); Go(0.4);
        var put = view.Release(start.X - 130, start.Y - 14);
        check("dragging puts it elsewhere", put == new DockHit(DockDo.Order, "chat") && view.Order("chat").IndexOf("chat") is 3 or 4);
        Go(1); check("and it comes to rest", !view.Moving);
        view = Fresh(); Go(0.3); start = view.Where("mail"); view.Press(start.X, start.Y); view.Point(start.X, start.Y - 60); Go(0.1); view.Point(start.X + 20, start.Y - 130); Go(0.4); Shot("10-out", Low());
        put = view.Release(start.X + 20, start.Y - 130); check("dragging it out takes it away", put == new DockHit(DockDo.Remove, "mail") && !view.Order("mail", true).Contains("mail"));
        view = Fresh(); start = view.Where(DockApp.Start); view.Press(start.X, start.Y); view.Point(start.X + 200, start.Y); Go(0.3); view.Release(start.X + 200, start.Y); check("the start button stays first", view.Order(DockApp.Start)[0] == DockApp.Start);
        view = Fresh(); start = view.Where("mail"); check("a click is a click", view.Press(start.X, start.Y).Id == "mail" && view.Release(start.X + 2, start.Y) == new DockHit(DockDo.App, "mail"));
        var running = Few(); running.Add(new("new", "New one", Shell, false, [Win(91, "It")])); view = Fresh(running);
        check("what only runs isn't kept", !view.Order().Contains("new"));
        start = view.Where("new"); view.Press(start.X, start.Y); view.Point(start.X - 100, start.Y); Go(0.4); view.Point(start.X - 170, start.Y); Go(0.4); view.Release(start.X - 170, start.Y); check("until it's put between the others", view.Order("new").Contains("new"));
        view = Fresh(); view.Dropping = true; Over("photos"); Go(0.4); Shot("11-drop", Low());

        // ---- new ones come, others go ----
        view = Fresh(); Go(0.3); float wide = view.Ends.To - view.Ends.From; view.Apps = running; view.Step(1 / 60.0); Go(1); check("a new one grows in", view.Ends.To - view.Ends.From > wide + 40);
        view.Apps = Few(); view.Step(1 / 60.0); Go(1); check("and leaves again", view.Places.Count() == 8 && Math.Abs(view.Ends.To - view.Ends.From - wide) < 8);

        // ---- hiding ----
        view = Fresh(hides: true); check("one that hides starts out of sight", !view.Visible);
        view.Wake(); Go(0.1); Shot("12-comes", Low()); Go(0.3); check("it comes to the pointer", view.Visible); view.Point(800, H - 50); Go(2); check("and stays while it's there", view.Visible && view.Area.Height > 0);
        view.Leave(); Go(0.4); check("not gone at once", view.Visible); Go(1); check("then it goes", !view.Visible && !view.Moving);
        view = Fresh(); Go(0.2); view.Gone = true; Go(0.5); check("a film or a game has the screen to itself", !view.Visible); view.Wake(); Go(0.3); check("also at the edge", !view.Visible); view.Gone = false; Go(0.5); check("afterwards it's back", view.Visible);

        // ---- nothing at rest, and how long a frame takes ----
        view = Fresh(); Go(1.5); check("nothing moves at rest", !view.Moving);
        view.Clock = view.Clock.AddSeconds(30); view.Step(1 / 60.0); check("the seconds don't draw it", !view.Moving);
        view.Clock = view.Clock.AddMinutes(1); view.Step(1 / 60.0); check("the minutes do, once", view.Moving); view.Step(1 / 60.0); check("and only once", !view.Moving);
        foreach (var (name, k, apps) in new[] { ("8 apps at 100%", 1f, Few()), ("8 apps at 200%", 2f, Few()), ("20 apps at 200%", 2f, Many(20)) })
        {
            view = Fresh([.. apps.Select(a => a with { Windows = [.. a.Windows.Select(w => w with { Picture = null, Live = true })] })]); Go(0.3);
            var times = new List<double>();
            using var s = SKSurface.Create(new SKImageInfo((int)(1600 * k), (int)(400 * k), SKColorType.Bgra8888, SKAlphaType.Premul));
            for (int i = 0; i < 300; i++)
            {
                view.Point(view.Ends.From + 40 + i, H - 50);
                long began = Stopwatch.GetTimestamp();
                view.Step(1 / 60.0);
                var area = view.Area;
                s.Canvas.Save(); s.Canvas.ClipRect(new(0, 0, area.Width * k, area.Height * k)); s.Canvas.Clear(SKColors.Black.WithAlpha(0)); s.Canvas.Scale(k); s.Canvas.Translate(-area.Left, -area.Top); view.Draw(s.Canvas); s.Canvas.Restore(); s.Canvas.Flush();
                times.Add(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            }
            times.Sort();
            Console.WriteLine($"     {name}: {times[150]:0.00} ms a frame, the slowest of a hundred {times[297]:0.00} ms");
                check($"{name}: quick enough for 60 frames", times[150] < 8);
        }

        // ---- the rest ----
        check("the day as each country writes it", DockView.Day(new(2026, 12, 26), new CultureInfo("en-US")) == "12/26" && DockView.Day(new(2026, 12, 26), new CultureInfo("en-GB")) == "26/12" && DockView.Day(new(2026, 12, 26), new CultureInfo("de-DE")) == "26.12." && DockView.Day(new(2026, 12, 26), new CultureInfo("ja-JP")) == "12/26");
        byte[] raw = [0, 0x3A, 0x01, .. System.Text.Encoding.Unicode.GetBytes("\0Browser.lnk\0"), 7, .. System.Text.Encoding.Unicode.GetBytes("\u0001Microsoft.WindowsStore_8wekyb3d8bbwe!App\0"), 1, 2, .. System.Text.Encoding.Unicode.GetBytes("\u0002File Explorer.lnk\0\0Browser.lnk\0")];
        var kept = DockApps.Kept(raw);
        check("the taskbar's order: " + string.Join(", ", kept), kept.SequenceEqual(["Browser.lnk", "Microsoft.WindowsStore_8wekyb3d8bbwe!App", "File Explorer.lnk"]));
        check("with what it doesn't know at the end", DockApps.InOrder([@"C:\p\File Explorer.lnk", @"C:\p\Zoo.lnk", @"C:\p\Browser.lnk"], kept).SequenceEqual([@"C:\p\Browser.lnk", "Microsoft.WindowsStore_8wekyb3d8bbwe!App", @"C:\p\File Explorer.lnk", @"C:\p\Zoo.lnk"]));
        // ---- between a rest and the next frame much time can have passed ----
        view = Fresh(hides: true); Go(1); check("hidden at rest", !view.Visible);
        view.Wake(); view.Step(1 / 60.0, 30); for (int i = 0; i < 20; i++) view.Step(1 / 60.0); check("after half a minute the edge still brings it", view.Visible && view.Until < 1);
        view = Fresh(); Go(1); view.Started("mail"); view.Step(1 / 60.0, 30); for (int i = 0; i < 8; i++) view.Step(1 / 60.0); check("and a hop isn't missed", view.Moving);
        view = Fresh(); Go(1); Over("web"); Go(0.05); view.ShowWindows("web"); Go(0.15); check("a click on an app with several windows shows them at once", view.PanelFor == "web");
        view = Fresh([.. Few(), new DockApp("ran", "Ran", Game, false, [Win(90, "Ran")]), new DockApp(DockApp.Bin, "Recycle Bin", null, true, [])]); Go(1);
        var ran = view.Where("ran"); view.Press(ran.X, ran.Y); view.Point(ran.X + 20, ran.Y); Go(0.2); view.Release(ran.X + 20, ran.Y); check("what runs beside the bin isn't kept for that", !view.Order("ran").Contains("ran"));

        // ---- bars with hardly anything in them, as when the first app is only coming ----
        foreach (int style in new[] { 3, 5, 6, 0 })
        {
            string broke = "";
            foreach (var alone in new[] { new List<DockApp> { Few()[0] }, [] })
                try
                {
                    view = Fresh([.. alone], song: false); view.Settings.DockStyle = style; view.Again(); Go(1);
                    view.Apps = [.. alone, Few()[1]];
                    for (int i = 0; i < 60; i++) { view.Step(1 / 60.0); view.Point(view.Ends.From + 2, H - 30); view.Step(1 / 60.0); view.Draw(paper.Canvas); }
                    view.Apps = [.. alone];
                    for (int i = 0; i < 60; i++) { view.Step(1 / 60.0); view.Draw(paper.Canvas); }
                }
                catch (Exception e) { broke = e.GetType().Name; }
            check($"{DockShape.All[style].Name}: the first app can come and go {broke}", broke == "");
        }

        DockItemsTest.Run(output, check, art);

        // ---- its settings ----
        var page = new NotchView { Clock = new(2026, 12, 26, 9, 41, 0), Power = new(82, false, 9000), Open = true };
        page.Settings.Dock = true;
        page.Go(Page_.Settings); page.GoGroup(Array.IndexOf(Settings.Groups, "Dock"));
        using (var none = SKSurface.Create(new SKImageInfo(8, 8))) for (int i = 0; i < 90; i++) { page.Step(1 / 60.0); page.Draw(none.Canvas); }
        using (var sheet = SKSurface.Create(new SKImageInfo(1200, 660))) { var g = sheet.Canvas; g.Clear(new SKColor(0xFF5A6A80)); g.Scale(2); g.Translate(300, 0); page.Draw(g); using var shot = sheet.Snapshot(); File.WriteAllBytes(Path.Combine(output, "9-settings.png"), shot.Encode().ToArray()); }
        foreach (var row in Settings.Rows.Where(r => r.Group == "Dock")) check("fits: " + row.Label, Text.Width(row.Label, row.Words ? 12 : 13.5f, SKFontStyleWeight.Normal) < (row.Words ? 450 : 300));
        var s2 = new Settings(); check("off by default, and then on every screen", !s2.Dock && s2.DockScreen == "all");
        s2.DockOn = 1; check("with one screen, the last choice is all of them", s2.DockScreen == "all" && s2.DockOn == 1);

        var junk = System.Text.Encoding.Unicode.GetBytes("ab\u4e16Zoo.lnk\0\u00e9xVisual Studio Code.lnk\0\u4e16Code.lnk");
        check("names with bytes before them that read as letters are found", DockApps.InOrder([@"C:\p\Code.lnk", @"C:\p\Visual Studio Code.lnk", @"C:\p\Zoo.lnk"], DockApps.Kept(junk, ["Code.lnk", "Visual Studio Code.lnk", "Zoo.lnk"])).SequenceEqual([@"C:\p\Zoo.lnk", @"C:\p\Visual Studio Code.lnk", @"C:\p\Code.lnk"]));
        check("nonsense does no harm", DockApps.Kept([1, 2, 3]).Count == 0 && DockApps.Kept([]).Count == 0);
        using (var small = SKSurface.Create(new SKImageInfo(256, 256))) { small.Canvas.Clear(SKColors.Black.WithAlpha(0)); using var p = new SKPaint { Color = SKColors.Red }; small.Canvas.DrawRect(104, 104, 48, 48, p); using var icon = small.Snapshot(); check("a small icon is cut out", DockApps.Trimmed(icon).Width is > 48 and < 60 && DockApps.Trimmed(Folder).Width == 256); }
        using (var framed = SKSurface.Create(new SKImageInfo(256, 256))) { framed.Canvas.Clear(SKColors.Black.WithAlpha(0)); using var p = new SKPaint { Color = SKColors.Red }; framed.Canvas.DrawRect(104, 104, 48, 48, p); p.Style = SKPaintStyle.Stroke; p.StrokeWidth = 2; framed.Canvas.DrawRect(1, 1, 254, 254, p); using var icon = framed.Snapshot(); check("also out of a thin frame", DockApps.Trimmed(icon).Width is > 48 and < 60); }
        // What Windows handed over for Fishstrap, Bambu Studio and Cloudflare WARP: a faint frame 5 wide, and the icon in the middle.
        using (var card = SKSurface.Create(new SKImageInfo(256, 256))) { card.Canvas.Clear(SKColors.Black.WithAlpha(0)); using var p = new SKPaint { Color = SKColors.Black.WithAlpha(38), Style = SKPaintStyle.Stroke, StrokeWidth = 5, IsAntialias = true }; card.Canvas.DrawRoundRect(SKRect.Create(2.5f, 2.5f, 251, 251), 6, 6, p); p.Style = SKPaintStyle.Fill; p.Color = SKColors.Red; card.Canvas.DrawRect(104, 104, 48, 48, p); using var icon = card.Snapshot(); check("and out of the frame Windows draws", DockApps.Trimmed(icon).Width is >= 48 and < 60); }
        // The same frame at the smaller sizes Windows is also asked for, where the icon fills half of it: this stayed framed in 4.2.4.
        foreach (var (whole, inner) in new[] { (96, 48), (128, 64), (96, 32), (256, 128) })
            foreach (byte faint in new byte[] { 38, 255 })
            {
                using var card = SKSurface.Create(new SKImageInfo(whole, whole));
                card.Canvas.Clear(SKColors.Black.WithAlpha(0));
                using var p = new SKPaint { Color = SKColors.White.WithAlpha(faint), Style = SKPaintStyle.Stroke, StrokeWidth = 2 };
                card.Canvas.DrawRect(1, 1, whole - 2, whole - 2, p);
                p.Style = SKPaintStyle.Fill; p.Color = SKColors.Red;
                card.Canvas.DrawRect((whole - inner) / 2, (whole - inner) / 2, inner, inner, p);
                using var icon = card.Snapshot();
                int got = DockApps.Trimmed(icon).Width;
                check($"a frame of {whole} with {inner} inside is cut off ({got}, {faint})", got >= inner && got <= inner * 1.2);
            }
        // The frame as Windows 11 really draws it at 96 for Fishstrap and Cloudflare: dark, then a faint light line inside it.
        using (var real = SKSurface.Create(new SKImageInfo(96, 96)))
        {
            real.Canvas.Clear(SKColors.Black.WithAlpha(0));
            using var p = new SKPaint { Color = new SKColor(100, 100, 100, 48), Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
            real.Canvas.DrawRect(0.5f, 0.5f, 95, 95, p);
            p.Color = SKColors.White.WithAlpha(36); real.Canvas.DrawRect(1.5f, 1.5f, 93, 93, p);
            p.Style = SKPaintStyle.Fill; p.Color = SKColors.Orange; real.Canvas.DrawRect(24, 37, 48, 22, p);
            using var icon = real.Snapshot();
            check("the frame Windows really draws is cut off", DockApps.Trimmed(icon).Width is >= 48 and < 58);
        }
        using (var ring = SKSurface.Create(new SKImageInfo(256, 256))) { ring.Canvas.Clear(SKColors.Black.WithAlpha(0)); using var p = new SKPaint { Color = SKColors.Red, Style = SKPaintStyle.Stroke, StrokeWidth = 8, IsAntialias = true }; ring.Canvas.DrawCircle(128, 128, 122, p); p.Style = SKPaintStyle.Fill; ring.Canvas.DrawCircle(128, 128, 50, p); using var icon = ring.Snapshot(); check("an icon that is a ring with a dot stays whole", DockApps.Trimmed(icon).Width == 256); }
        return 0;
    }
}
