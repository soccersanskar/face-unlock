// The side bar, the items that aren't apps, what is measured for them, and the library. Runs with: dock
using FaceUnlock.Notch;
using SkiaSharp;
using Page_ = FaceUnlock.Notch.Page;
using DockView = FaceUnlock.Notch.NotchView.DockView;

static class DockItemsTest
{
    static List<DockApp> Apps() =>
    [
        new(DockApp.Start, "Start", null, true, []), new("a", "Files", null, true, []), new("b", "Browser", null, true, [new(1, "Page")]),
        new("c", "Mail", null, true, []), new(DockApp.Bin, "Recycle Bin", null, true, []),
    ];
    static string Row(DockView v) => string.Join(' ', v.Places.Select(p => p.Id));

    public static void Run(string output, Action<string, bool> check, SKImage art)
    {
        float W = 1600, H = 900;
        DockView view = null!;
        void Fresh(Settings s, bool song = false)
        {
            view = new DockView { Settings = s, Screen = new(W, H), Clock = new(2026, 12, 26, 20, 41, 0), Power = new(82, false, 9000), Readings = DockReadings.Example };
            if (song) view.Track = new("Paper Boats", "Nora Lind", art, true, default, TimeSpan.FromMinutes(3), DateTime.UtcNow, true, true, true);
            view.Apps = Apps();
            view.Step(1 / 60.0);
        }
        void Go(double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) view.Step(1 / 60.0); }
        void Shot(string name, SKRect part)
        {
            const float k = 2;
            using var paper = SKSurface.Create(new SKImageInfo((int)(part.Width * k), (int)(part.Height * k)));
            var g = paper.Canvas;
            g.Clear(new SKColor(0x60, 0x68, 0x90));
            g.Scale(k);
            g.Translate(-part.Left, -part.Top);
            view.Draw(g);
            using var i = paper.Snapshot();
            using var d = i.Encode(SKEncodedImageFormat.Png, 90);
            File.WriteAllBytes(Path.Combine(output, "items-" + name + ".png"), d.ToArray());
        }
        List<DockItem> All(int size, int style) => [.. DockExtras.Kinds.Select(k => new DockItem(k.Key, size, style))];
        var low = new SKRect(300, H - 150, 1300, H);

        // ---- in the dock ----
        for (int style = 0; style < 3; style++)
            foreach (int size in new[] { 0, 1, 2 })
            {
                Fresh(new Settings { DockStyle = 1, DockItems = All(size, style) });
                Go(1);
                if (size == 1 || style == 0) Shot($"bottom-s{size}-style{style}", low);
                check($"items, size {size}, look {style}: before the bin, each found where it is", Row(view) == ":start a b c :cpu :memory :net :disk :clock :bin"
                    && view.Places.All(p => view.HitTest(view.Where(p.Id).X, view.Where(p.Id).Y).Id == p.Id)
                    && view.Places.Zip(view.Places.Skip(1)).All(p => p.Second.At - p.Second.Size / 2 >= p.First.At + p.First.Size / 2 - 0.1) && !view.Moving);
            }
        var places = view.Places.ToDictionary(p => p.Id, p => p.Size);
        var p0 = view.Where(":cpu"); view.Point(p0.X, p0.Y); Go(0.5);
        check("an item doesn't grow under the pointer, its neighbours do", Math.Abs(view.Places.First(p => p.Id == ":cpu").Size - places[":cpu"]) < 0.01 && view.Places.First(p => p.Id == "c").Size > places["c"] + 2);
        Shot("bottom-pointed", new(300, H - 220, 1300, H));

        for (int i = 0; i < DockShape.All.Length; i++)
        {
            foreach (int side in new[] { 0, 1 })
            {
                if (DockShape.All[i].Left && side == 0) continue;
                Fresh(new Settings { DockStyle = i, DockSide = side, DockItems = All(1, 0) }, song: true);
                Go(1.2);
                var shape = DockShape.All[i];
                check($"{shape.Name}, side {side}: the items fit and are found", view.Places.All(p => view.HitTest(view.Where(p.Id).X, view.Where(p.Id).Y).Id == p.Id && p.At > 0 && p.At < (side == 0 && !shape.Left ? W : H)));
                Shot($"d{i}-side{side}", side == 0 && !shape.Left ? new(0, H - 130, W, H) : new(0, 0, 130, H));
            }
        }
        for (int style = 1; style < 3; style++) { Fresh(new Settings { DockStyle = 7, DockItems = All(2, style) }, song: true); Go(1.2); Shot($"sidebar-style{style}", new(0, 0, 130, H)); }

        Fresh(new Settings { DockStyle = 7, DockSide = 2 }); Go(1);
        check("the side bar is at the left whatever the side says", view.Area.Left == 0 && view.Where("a").X < 60);
        check("and its apps start at the top", view.Where(DockApp.Start).Y < 60 && view.Where("c").Y < H / 3);
        Shot("sidebar-apps", new(0, 0, 420, H));
        check("there are eight designs, the seven of before first", DockShape.Names is ["Notch", "Dock", "Bar", "Islands", "Classic", "Small", "Only icons", "Side bar"]);

        // ---- moving, taking out, offering ----
        var s2 = new Settings { DockStyle = 1, DockItems = [new("cpu"), new("clock")] };
        Fresh(s2); Go(1);
        var from = view.Where(":cpu"); var to = view.Where("a");
        view.Press(from.X, from.Y); view.Point(from.X - 30, from.Y); Go(0.3); view.Point(to.X + 4, from.Y); Go(0.4);
        Shot("moving", low);
        var done = view.Release(to.X + 4, from.Y);
        var moved = view.Items(done.Id);
        check("an item is dragged elsewhere: " + Row(view), done == new DockHit(DockDo.Order, ":cpu") && moved.Single(i => i.Kind == "cpu").After is DockApp.Start or "a");
        check("without becoming an app", !view.Order().Contains(":cpu") && !view.Order().Contains(":clock"));
        s2.DockItems = moved; var row = Row(view); Fresh(s2); Go(1);
        check("and it stays there: " + Row(view), Row(view) == row);
        from = view.Where(":clock"); view.Press(from.X, from.Y); view.Point(from.X, from.Y - 60); Go(0.1); view.Point(from.X, from.Y - 140); Go(0.3);
        done = view.Release(from.X, from.Y - 140);
        check("dragged out it goes", done == new DockHit(DockDo.Remove, ":clock") && view.Items(done.Id, true).All(i => i.Kind != "clock"));

        s2.DockItems = [new("cpu")]; Fresh(s2); Go(1);
        var at = view.Where("b");
        check("one held over the bar makes room", view.Offer(new("net", 2, 2), at.X - 20, at.Y) && view.Offering);
        Go(0.6); Shot("offered", low);
        check("where it would land: " + Row(view), Row(view).Contains("a :net b"));
        check("nothing is measured for it yet", !view.Sampled.Contains("net") && view.Sampled.Contains("cpu"));
        view.Offer(new("net", 2, 2), at.X, 100); Go(1);
        check("taken away, the row is as before: " + Row(view), !view.Offering && Row(view) == ":start a b c :cpu :bin" && !view.Moving);
        view.Offer(new("net", 2, 2), at.X - 20, at.Y); Go(0.3);
        var landed = view.Land()!;
        s2.DockItems = landed; Go(1);
        check("let go, it is kept there with its size and look: " + Row(view), landed.Single(i => i.Kind == "net") is { Size: 2, Style: 2, After: "a" } && Row(view).Contains("a :net b") && !view.Moving);
        s2.DockItems = [.. landed.Where(i => i.Kind != "net")]; view.Again(); Go(1);
        check("switched off in the settings, it leaves", !Row(view).Contains(":net"));
        s2.DockItems = [new("cpu", After: "gone"), new("disk", After: "#2"), new("memory", After: ""), new("nonsense"), new("cpu")]; view.Again(); Go(1);
        check("places that are gone, counted places and nonsense: " + Row(view), Row(view) == ":memory :start a :disk b c :cpu :bin");

        var runs = Apps(); runs.Insert(4, new("run", "Running", null, false, [new(9, "w")]));
        s2.DockItems = [new("cpu")]; Fresh(s2); view.Apps = runs; Go(1);
        var there = view.Where("run");
        view.Offer(new("disk"), there.X - 24, there.Y); Go(0.5);
        landed = view.Land()!; s2.DockItems = landed; Go(1);
        check("before an app that only runs, it stays before it: " + Row(view), Row(view).Contains("c :disk run"));

        // ---- measured only when wanted ----
        s2 = new Settings { DockStyle = 1 }; Fresh(s2); Go(1);
        check("without items nothing is wanted", !view.Sampled.Any());
        s2.DockItems = [new("cpu"), new("net")]; view.Again(); Go(1);
        check("only what is there", view.Sampled.Order().SequenceEqual(["cpu", "net"]));
        view.Gone = true; Go(1);
        check("nothing while the dock is away", !view.Sampled.Any());
        view.Gone = false; view.Settings.DockHides = true; view.Again(); Go(3);
        check("nor while it hides", !view.Visible && !view.Sampled.Any());

        int cpus = 0, mems = 0, nets = 0, disks = 0;
        long idle = 0, all = 0, down = 0;
        var sampler = new DockSampler(() => { cpus++; return (idle += 25, all += 100); }, () => { mems++; return 0.5; }, () => { nets++; return (down += 2048, 100); }, () => { disks++; return (10L << 30, 100L << 30); });
        var one = sampler.Read(100, new HashSet<string> { "cpu" });
        var two = sampler.Read(101, new HashSet<string> { "cpu" });
        check("only the processor is asked for", cpus == 2 && mems + nets + disks == 0 && one.Cpu == null && two.Cpu == 0.75);
        check("not before the next second", !sampler.Due(101.5) && sampler.Due(102));
        one = sampler.Read(102, new HashSet<string> { "net", "disk", "memory" });
        two = sampler.Read(103, new HashSet<string> { "net", "disk", "memory" });
        check("the speed is the difference", one.Down == null && two.Down == 2048 && two.Up == 0 && two.Memory == 0.5 && disks == 1 && two.Free == 10L << 30);
        check("after a rest it starts anew", sampler.Read(500, new HashSet<string> { "net" }).Down == null);
        check("speeds and sizes as they're read", DockExtras.Speed(2048) == ("2", "KB/s") && DockExtras.Speed(1_572_864) == ("1.5", "MB/s") && DockExtras.Space(212L << 30) == ("212", "GB") && DockExtras.Space(0).Number == "–");

        // ---- quick enough ----
        s2 = new Settings { DockStyle = 1, DockItems = All(2, 2) }; Fresh(s2); Go(1);
        using (var surface = SKSurface.Create(new SKImageInfo(3200, 400)))
        {
            var times = new List<double>();
            for (int i = 0; i < 120; i++)
            {
                long began = System.Diagnostics.Stopwatch.GetTimestamp();
                view.Readings = DockReadings.Example with { Cpu = i % 100 / 100.0 };
                view.Step(1 / 60.0);
                surface.Canvas.Save(); surface.Canvas.Scale(2); surface.Canvas.Translate(0, 200 - H); view.Draw(surface.Canvas); surface.Canvas.Restore(); surface.Canvas.Flush();
                times.Add(System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            }
            times.Sort();
            check($"with every item a frame takes {times[60]:0.00} ms", times[60] < 8);
        }

        Library(output, check);
    }

    static void Library(string output, Action<string, bool> check)
    {
        var s = new Settings();
        var v = NotchView.ForSettings(s);
        v.WindowTall = 720;
        v.Clock = new(2026, 12, 26, 20, 41, 0);
        v.Power = new(82, false, 9000);
        int kept = 0;
        v.DockChanged = () => kept++;
        v.Texts = [];
        using var on = SKSurface.Create(new SKImageInfo(1500, 1080));
        void Settle() { for (int n = 0; n < 90; n++) { v.StepWindow(1 / 60.0); on.Canvas.ResetMatrix(); on.Canvas.Clear(new SKColor(20, 30, 60)); on.Canvas.Scale(1.5f); v.Texts!.Clear(); v.DrawWindow(on.Canvas); } }
        void Save(string name) { using var i = on.Snapshot(); File.WriteAllBytes(Path.Combine(output, "library-" + name + ".png"), i.Encode().ToArray()); }
        SKRect Where(int which) => v.WindowHots.LastOrDefault(h => h.Hot == new Hot(Do.Window, which)).Area;
        // A card is pressed on its picture, everything else in the middle.
        void Click(int which) { var a = Where(which); float x = which >= NotchView.WinDockCard ? a.Left + 60 : a.MidX, y = which >= NotchView.WinDockCard ? a.Top + 40 : a.MidY; v.Pointer = (x, y); var hot = v.WindowDown(x, y); v.Pressed = default; if (!v.LibraryRelease(x, y)) v.WindowTake(hot); v.Pointer = null; Settle(); }
        void Wheel(double n) { v.WindowWheel(n); Settle(); }
        v.GoWindow("Dock");
        Settle(); Save("0-top");
        Wheel(-4.6); Save("1-try");
        int card = NotchView.WinDockCard;
        Wheel(-3); Save("2-cards");
        int kinds = DockExtras.Kinds.Length;
        check("every kind has a card", Enumerable.Range(0, kinds - 2).All(k => !Where(card + k).IsEmpty));
        Click(NotchView.WinDockAdd);
        check("a click adds, and it's kept", s.DockItems is [{ Kind: "cpu" }] && kept == 1);
        Click(NotchView.WinDockSize + 2);
        Click(NotchView.WinDockStyle + 1);
        check("size and look are its own", s.DockItems[0] is { Size: 2, Style: 1 } && s.DockItems.Count == 1);
        Click(NotchView.WinDockSize + 3);
        check("chosen before it's added, without adding it", s.DockItems.Count == 1);
        Click(card + 1);
        check("a click on the card adds with that", s.DockItems is [_, { Kind: "memory", Size: 0 }]);
        Click(card + 1);
        check("and never takes away", s.DockItems.Count == 2);
        check("the dock stays off", !s.Dock);
        Save("3-added");
        Wheel(-12); Save("4-end");
        Wheel(30);
        Wheel(-6);
        Click(NotchView.WinDockFilter + 3);
        check("filtered by time", v.DockFound is ["clock"]);
        Click(NotchView.WinDockFilter + 4);
        check("those in the dock", v.DockFound is ["cpu", "memory"]);
        Save("5-filter");
        Click(NotchView.WinDockFilter);
        var field = Where(NotchView.WinDockSeek);
        v.WindowDown(field.MidX, field.MidY);
        foreach (char c in "ram") v.WindowLetter(c);
        Settle(); Save("6-search");
        check("searched: " + string.Join(',', v.DockFound), v.DockFound is ["memory"] && v.WindowTyping == v.DockSeek);
        foreach (char c in "\b\b\b") v.WindowLetter(c);
        v.LeaveField(); Settle();
        check("and all again", v.DockFound.Count == kinds);
        foreach (var (words, need, room) in v.Texts!) if (need > room + 0.5) check($"'{words}' fits ({need:0} in {room:0})", false);

        // Dragged from a card onto the small dock.
        Wheel(30); Wheel(-6);
        var shelf = Where(card + 2);
        var tried = Where(NotchView.WinDockTry);
        check($"the small dock and a card are on one page ({tried.Top:0}, {shelf.Top:0})", !shelf.IsEmpty && !tried.IsEmpty);
        float y = tried.Bottom - 22;
        v.Pointer = (shelf.Left + 60, shelf.Top + 20);
        v.WindowDown(shelf.Left + 60, shelf.Top + 10);
        v.Pointer = (tried.MidX - 40, y);
        v.LibraryMove(tried.MidX - 40, y);
        Settle(); Save("7-dragging");
        check("it lands where it's let go", v.LibraryRelease(tried.MidX - 40, y) && s.DockItems is [{ Kind: "net" }, { Kind: "cpu" }, { Kind: "memory" }]);
        v.Pressed = default; v.Pointer = null;
        Settle(); Save("8-landed");
        // And off it again.
        shelf = Where(card + 2);
        v.WindowDown(shelf.Left + 60, shelf.Top + 20);
        v.LibraryMove(10, 10);
        v.Pointer = (10, 10); Settle();
        check("let go beside the dock, nothing changes", v.LibraryRelease(10, 10) && s.DockItems.Count == 3);
        v.Pressed = default;

        // A dock at the side has a taller small one, and the search of all settings finds the library.
        s.DockStyle = 7; Wheel(30); Wheel(-6); Save("9-sidebar");
        v.GoWindow("Look"); foreach (char c in "library") v.WindowLetter(c);
        Settle(); Save("10-found");
        v.FreeWindow();

        var reloaded = System.Text.Json.JsonSerializer.Deserialize<Settings>(System.Text.Json.JsonSerializer.Serialize(s))!;
        check("the items are saved with the settings", reloaded.DockItems.SequenceEqual(s.DockItems) && !reloaded.Dock);
    }
}
