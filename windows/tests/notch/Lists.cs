using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>What is taken out of a list and brought back, carried, swiped away, and what grows: whether it does what it says, moves without a jump and comes to rest.</summary>
static class ListTests
{
    const double Frame = 1 / 60.0;
    const float W = 470;
    static readonly DateTime Now = new(2026, 12, 26, 8, 41, 0, DateTimeKind.Local);
    static NotchView _v = null!;
    static string _to = "";
    static readonly SKSurface Desk = SKSurface.Create(new SKImageInfo((int)W, 420));
    static readonly List<(string Name, SKImage Picture)> Strips = [];

    static NotchView Fresh(SKImage art, Page page = Page.Home, bool open = true)
    {
        var utc = Now.ToUniversalTime();
        var v = new NotchView { Clock = Now, Power = new(82, false, 9000), Volume = (0.7, false), Brightness = 0.6, Load = (0.23, 0.48), More = (0.31, 0.64), Wifi = true, Network = "Home", BluetoothOn = true, CanTape = true };
        v.Settings.Left = Slot.Clock; v.Settings.Middle = Slot.Nothing; v.Settings.Few = false;
        v.Weather = new(17, 2, true, "Springfield");
        v.Gadgets = [new("Buds", "headphones", 80) { Address = "1" }, new("Mouse", "mouse", 40) { Address = "2" }];
        v.Networks = [new("Home", 4, true, true), new("Library", 3, true, true), new("Garden", 2, true, false), new("Cafe", 1, false, false)];
        v.Clips = [new(1, "The first words", null, true), new(2, "https://example.com/plan", null, false), new(3, "", art, false), new(4, "Some longer words that need two lines", null, false), new(5, "The last one", null, false)];
        v.Settings.Files = ["/a/plan.pdf", "/a/photo.png", "/a/song.mp3", "/a/notes.txt", "/a/last.zip"];
        Load(v, art);
        v.Settings.Reminders = [new("Call home", utc.AddMinutes(20)), new("Water the plants", utc.AddHours(3)), new("Pack for the trip", utc.AddHours(26))];
        v.NoteText.Text = "Milk, bread, apples";
        v.Apps = [new("a", "Music", 0.7, false, true), new("b", "Browser", 0.4, false, true), new("c", "Game", 0.9, true, false), new("d", "Calls", 0.5, false, false)];
        (v.Open, v.TimerMode) = (open, 2);
        v.Go(page);
        _v = v;
        Run(1.4);
        return v;
    }
    static void Load(NotchView v, SKImage art) => v.Files = [.. v.Settings.Files.Select(f => new ShelfFile(f, f.EndsWith("png") ? art : null) { More = "2 MB" })];

    static void Paint() { Desk.Canvas.ResetMatrix(); Desk.Canvas.Clear(new SKColor(120, 132, 156)); Desk.Canvas.Translate(W / 2, 0); _v.Draw(Desk.Canvas); }
    static void Tick() { _v.Clock = _v.Clock.AddSeconds(Frame); _v.Step(Frame); Paint(); }
    static void Run(double seconds) { for (int i = 0; i < (int)Math.Round(seconds / Frame); i++) Tick(); }
    /// <summary>How long it takes until nothing moves any more.</summary>
    static double Rest(double most = 4) { double t = 0; do { Tick(); t += Frame; } while (_v.Moving && t < most); return t; }
    static SKRect At(Do what, int which) => _v.SpotOf(what, which) ?? SKRect.Empty;
    static bool There(Do what, int which) => _v.SpotOf(what, which) is { } r && Reached(r, what, which);
    static bool Reached(SKRect r, Do what, int which) { for (float y = r.Top + 1; y < r.Bottom; y += 3) for (float x = r.Left + 1; x < r.Right; x += 3) if (_v.HitTest(x, y) == new Hot(what, which)) return true; return false; }

    /// <summary>Frames below each other, with what is done before a frame.</summary>
    static void Strip(string name, int frames, int each, float top, float bottom, Action<int> before)
    {
        using var s = SKSurface.Create(new SKImageInfo((int)W, (int)((bottom - top + 3) * frames)));
        for (int f = 0; f < frames; f++)
        {
            before(f);
            if (f == 0) Paint();
            using (var one = Desk.Snapshot()) s.Canvas.DrawImage(one, new SKRect(0, top, W, bottom), SKRect.Create(0, f * (bottom - top + 3), W, bottom - top));
            for (int i = 0; i < each; i++) Tick();
        }
        var img = s.Snapshot();
        Strips.Add((name, img));
        using var data = img.Encode(SKEncodedImageFormat.Png, 90);
        File.WriteAllBytes(Path.Combine(_to, "lists-" + name + ".png"), data.ToArray());
    }

    /// <summary>All of them beside each other.</summary>
    static void Overview()
    {
        const int across = 7, tall = 1200;
        var rows = Strips.Select((s, i) => (s, i)).GroupBy(p => p.i / across).Select(r => r.Select(p => p.s).ToArray()).ToArray();
        const float wide = 330;
        using var s = SKSurface.Create(new SKImageInfo((int)(across * (wide + 8)), rows.Length * (tall + 30)));
        s.Canvas.Clear(new SKColor(24, 25, 29));
        using var ink = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var font = new SKFont { Size = 17 };
        for (int r = 0; r < rows.Length; r++)
            for (int c = 0; c < rows[r].Length; c++)
            {
                var (name, img) = rows[r][c];
                float k = Math.Min(wide / img.Width, (float)tall / img.Height), x = c * (wide + 8), y = r * (tall + 30);
                s.Canvas.DrawText(name, x + 4, y + 20, font, ink);
                s.Canvas.DrawImage(img, SKRect.Create(x, y + 28, img.Width * k, img.Height * k), new SKSamplingOptions(SKCubicResampler.Mitchell));
            }
        using var all = s.Snapshot(); using var data = all.Encode(SKEncodedImageFormat.Jpeg, 86);
        File.WriteAllBytes(Path.Combine(_to, "lists-overview.jpg"), data.ToArray());
    }

    /// <summary>The largest step in a frame, and the largest change of its speed: something that jumps has a large one.</summary>
    static (double Step, double Turn) Watch(double seconds, Func<double> where, Action<int>? each = null)
    {
        double last = where(), v = double.NaN, step = 0, turn = 0;
        for (int i = 0; i < (int)Math.Round(seconds / Frame); i++)
        {
            each?.Invoke(i);
            Tick();
            double now = where(), d = now - last;
            step = Math.Max(step, Math.Abs(d));
            if (!double.IsNaN(v)) turn = Math.Max(turn, Math.Abs(d - v));
            (last, v) = (now, d);
        }
        return (step, turn);
    }

    public static void Run(string output, Action<string, bool> check, SKImage art)
    {
        _to = output;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        Gone(check, art);
        Undo(check, art);
        Grows(check, art);
        Sorts(check, art);
        Toasts(check, art);
        Swipes(check, art);
        Fans(check, art);
        Overview();
        Console.WriteLine($"     {clock.Elapsed.TotalSeconds:0.0} s");
    }

    // ---- what is taken out ----

    static void Gone(Action<string, bool> check, SKImage art)
    {
        var v = Fresh(art, Page.Copy);
        check("a list at rest doesn't move", !v.Moving);
        double was = At(Do.Clip, 3).Left, to = At(Do.Clip, 2).Left, begins = -1, there = -1;
        v.Clips = [.. v.Clips.Where(c => c.Id != 2)];
        Tick();
        check("what is on its way out can't be pressed", v.SpotOf(Do.Clip, 2) == null);
        double t = Frame;
        while (t < 1 && there < 0) { Tick(); t += Frame; double x = At(Do.Clip, 3).Left; if (begins < 0 && x < was - 0.5) begins = t; if (Math.Abs(x - to) < 0.5) there = t; }
        Rest();
        check($"the gap closes after it has gone (from {begins:0.00} to {there:0.00} s)", begins is > 0.09 and < 0.15 && there < 0.42 && Math.Abs(At(Do.Clip, 3).Left - to) < 0.01 && !v.Moving);

        v = Fresh(art, Page.Shelf);
        double Where() => At(Do.File, v.Files.ToList().FindIndex(f => f.Path == "/a/notes.txt")).Left;
        double before = Where();
        var (step, turn) = Watch(0.9, Where, i => { if (i is 0 or 9) { v.TakeFiles(0); Load(v, art); } });
        check($"a second one taken out halfway: no jump ({step:0.0} points a frame at most, {turn:0.0} from one to the next)", step < 26 && turn < 11 && before - Where() > 190 && !v.Moving);

        Fresh(art, Page.Copy);
        Strip("delete", 12, 2, 40, 210, f => { if (f == 1) _v.Clips = [.. _v.Clips.Where(c => c.Id != 2)]; });
        v = Fresh(art, Page.Timer);
        Strip("delete reminder", 12, 2, 150, 330, f => { if (f == 1) v.TakeReminder(0); });

        v = Fresh(art, Page.Copy);
        v.Calm = true; Run(0.5);
        v.Clips = [.. v.Clips.Where(c => c.Id != 2)];
        Tick();
        bool once = Math.Abs(At(Do.Clip, 3).Left - to) < 0.01;
        double rest = Rest();
        check($"without animations it is in its place at once and only fades ({rest:0.00} s)", once && rest is > 0.08 and < 0.18);
        v = Fresh(art, Page.Copy);
        v.Clips = [new(9, "New words", null, false), .. v.Clips];
        Tick(); check("what comes in waits until there is room", v.SpotOf(Do.Clip, 9) == null); Rest(); check("and has the first place", Math.Abs(At(Do.Clip, 9).Left - was + 2 * (was - to)) < 1);
    }

    // ---- undo ----

    static bool Press(Do what, int which) => _v.SpotOf(what, which) is { } r && _v.HitTest(r.MidX, r.MidY) == new Hot(what, which);

    static void Undo(Action<string, bool> check, SKImage art)
    {
        var v = Fresh(art, Page.Shelf);
        var all = v.Settings.Files.ToArray();
        v.TakeFiles(1); Load(v, art); Run(0.4);
        check("a file taken out of the tray can be brought back", v.Undoes(Page.Shelf) && Press(Do.Undo, (int)Page.Shelf) && v.Settings.Files.Count == 4);
        var spot = At(Do.Undo, (int)Page.Shelf);
        v.TakeFiles(0); Load(v, art); Run(0.4);
        check("the button stays in its place", At(Do.Undo, (int)Page.Shelf) == spot);
        v.Undo(); Load(v, art); Run(0.1); v.Undo(); Load(v, art); Rest();
        check("two come back where they were, the last one first", v.Settings.Files.SequenceEqual(all) && !v.Undoes(Page.Shelf));
        check("and then the button is gone", v.SpotOf(Do.Undo, (int)Page.Shelf) == null && !v.Moving);
        v.TakeFiles(null); Load(v, art);
        check("a second click right after doesn't undo", !v.Undo() && v.Files.Count == 0);
        Run(0.5);
        check("clearing the tray is undone as well", Press(Do.Undo, (int)Page.Shelf) && v.Undo() && v.Settings.Files.SequenceEqual(all));
        Load(v, art); Run(0.5); v.TakeFiles(2); Load(v, art);
        Run(4.8); bool still = v.Undoes(Page.Shelf); Run(0.5);
        check("it stays for 5 seconds", still && !v.Undoes(Page.Shelf) && !v.Undo() && v.Settings.Files.Count == 4);
        Rest(); check("and nothing moves afterwards", !v.Moving && v.Until > 0.3);

        v = Fresh(art, Page.Timer);
        var three = v.Settings.Reminders.ToArray();
        v.TakeReminder(1); Run(0.5);
        check("a reminder", Press(Do.Undo, (int)Page.Timer) && v.Settings.Reminders.Count == 2 && v.Undo() && v.Settings.Reminders.SequenceEqual(three));
        Run(0.5); for (int i = 0; i < 3; i++) v.TakeReminder(0); Run(0.6);
        check("also when it was the last one", Press(Do.Undo, (int)Page.Timer) && v.Undo() && v.Settings.Reminders.Single() == three[2]);
        v = Fresh(art, Page.Note);
        v.TakeNote(); Run(0.5); bool empty = v.NoteText.Text == ""; v.NoteText.Text = "New";
        check("a note, and what was written since stays below it", empty && Press(Do.Undo, (int)Page.Note) && v.Undo() && v.NoteText.Text == "Milk, bread, apples\nNew");
        v = Fresh(art, Page.Desktop);
        v.DeskPart = 0; v.Settings.Widgets = [new("a", "clock", 0, 10, 20), new("b", "todo", 1, 200, 20)]; Run(0.6);
        v.TakeWidget("a"); Run(0.5);
        check("a widget", v.Settings.Widgets.Count == 1 && v.Undo() && v.Settings.Widgets[0] is { Id: "a", X: 10 });
        v = Fresh(art, Page.Quick);
        v.Arranging = true; Run(0.6);
        var keys = v.Keys.ToArray(); var blocks = v.Blocks.ToArray();
        v.Take(0); Run(0.5);
        check("a tile that was removed", v.Keys.Count == keys.Length - 1 && Press(Do.Undo, (int)Page.Quick) && v.Undo() && v.Keys.SequenceEqual(keys) && v.Blocks.SequenceEqual(blocks));

        v = Fresh(art, Page.Shelf);
        Strip("undo", 14, 3, 40, 230, f => { if (f == 1) { v.TakeFiles(1); Load(v, art); } if (f == 8) { v.Undo(); Load(v, art); } });
    }

    // ---- what grows ----

    static void Grows(Action<string, bool> check, SKImage art)
    {
        var v = Fresh(art, Page.Quick);
        v.Listing = 1; double took = 0; bool quick = false;
        Tick();
        check("a tile that grows lets nothing around it be pressed", v.SpotOf(Do.Volume, 0) == null && v.SpotOf(Do.Lock, 0) == null);
        took = Frame + Rest();
        check($"all networks are there ({took:0.00} s)", took < 0.75 && Press(Do.Links, 0) && There(Do.Network, 1) && !v.Moving);
        double high = v.Goal.Height; v.Listing = 0; Run(0.06); v.Listing = 1;
        for (int i = 0; i < 60 && !quick; i++) { Tick(); quick = !v.Moving; }
        check("turned back halfway it goes on from there", quick && Press(Do.Links, 0));
        v.Listing = 0; Rest();
        check("and goes back", !v.Moving && Press(Do.Links, 1) && v.SpotOf(Do.Links, 0) == null && Press(Do.Volume, 0));
        check("the volume grows into each app", v.GrowApps()); Run(0.8);
        check("with their own levels and a way back", There(Do.AppMute, 0) && There(Do.AppVolume, 3) && Press(Do.Apps, 0) && !v.Moving);
        var level = At(Do.AppVolume, 0);
        check("which are where they are set from", NotchView.AppVolumeAt(level.Left + 4) < 0.1 && NotchView.AppVolumeAt(level.Right - 4) > 0.9);
        v.Apps = [.. v.Apps!.Where(a => a.Id != "b")]; Run(0.6);
        check("an app that has quit leaves", There(Do.AppVolume, 2) && v.SpotOf(Do.AppVolume, 3) == null && !v.Moving);
        v.AppsOpen = false; Rest(); check("and it goes back into the volume", Press(Do.Volume, 0) && v.SpotOf(Do.Apps, 0) == null);
        v.AppsOpen = true; Run(0.3); v.Go(Page.Home); Run(0.8); v.Go(Page.Quick); Run(0.8); check("leaving the page puts it back", !v.AppsOpen && Press(Do.Volume, 0));
        v.ControlsPart = 0; Rest(); double low = v.Goal.Height; v.ControlsPart = 1; Rest(); check("the other parts come in their own height", v.Goal.Height < low - 60 && !v.Moving && Press(Do.Screenshot, 0));
        v = Fresh(art, Page.Quick); v.Calm = true; Run(0.4); v.Listing = 1; Tick(); bool at = Press(Do.Links, 0); double calm = Rest(); check($"without animations it only fades ({calm:0.00} s)", at && calm < 0.18);

        v = Fresh(art, Page.Quick); Run(0.6);
        Strip("grow", 7, 2, 0, 390, f => { if (f == 1) v.Listing = 1; });
        Run(0.5); Strip("grow back", 7, 2, 0, 390, f => { if (f == 1) v.Listing = 0; });
        Run(0.5); Strip("grow volume", 7, 2, 0, 390, f => { if (f == 1) v.GrowApps(); });
        v.AppsOpen = false; Run(0.6); Strip("to System", 7, 2, 0, 420, f => { if (f == 1) v.ControlsPart = 2; });
    }

    // ---- carried to another place ----

    static void Sorts(Action<string, bool> check, SKImage art)
    {
        var v = Fresh(art, Page.Quick);
        v.Arranging = true; Run(0.6);
        var keys = v.Keys.ToArray();
        var from = At(Do.Held, 0); var goal = At(Do.Held, 3);
        void Drag(double t) => v.DragTo(from.MidX - 20 + (goal.MidX - from.MidX) * t, from.MidY + 6 + (goal.MidY - from.MidY) * t);
        v.DragStart(0, from.MidX - 20, from.MidY + 6); Tick();
        check("taken by the hand it doesn't jump", Math.Abs(At(Do.Held, 0).MidX - from.MidX) < 3);
        for (int i = 1; i <= 20; i++) { Drag(i / 20.0); Tick(); }
        double held = At(Do.Held, 0).MidX;
        check("it stays where it was taken", Math.Abs(held - goal.MidX) < 4);
        v.DragEnd();
        var (step, _) = Watch(0.6, () => At(Do.Held, 0).MidX);
        check($"let go of it settles in its place ({step:0.0} points a frame at most)", !v.Keys.SequenceEqual(keys) && Math.Abs(At(Do.Held, 0).MidX - goal.MidX) < 0.1 && step < 12 && !v.Moving);
        check("and can be put back", v.Undoes(Page.Quick) && v.Undo() && v.Keys.SequenceEqual(keys)); Rest();
        from = At(Do.Held, 0); goal = At(Do.Held, 3);
        Strip("sort tiles", 9, 3, 200, 420, f => { if (f == 0) return; if (f == 1) v.DragStart(0, from.MidX, from.MidY); if (f < 6) v.DragTo(from.MidX + (goal.MidX - from.MidX) * f / 5, from.MidY + 10 + (goal.MidY - from.MidY) * f / 5); else if (f == 6) v.DragEnd(); });

        v = Fresh(art, Page.Shelf);
        var files = v.Settings.Files.ToArray();
        from = At(Do.File, 0); goal = At(Do.File, 2);
        check("a file can be taken", v.CarryFile(0, from.MidX, from.MidY));
        for (int i = 1; i <= 16; i++) { v.CarryTo(from.MidX + (goal.MidX - from.MidX) * i / 16, from.MidY - 4); Tick(); }
        check("the gap opens while it's still in the hand", v.Files[2].Path == files[0] && v.Files[0].Path == files[1]);
        v.CarryEnd(); Run(0.7);
        check("and it's there afterwards", v.Settings.Files[2] == files[0] && Math.Abs(At(Do.File, 2).Left - goal.Left) < 0.1 && !v.Moving);
        v.Undo(); Load(v, art); check("or back", v.Settings.Files.SequenceEqual(files)); Rest();
        v.CarryFile(1, At(Do.File, 1).MidX, 100); v.CarryTo(At(Do.File, 0).MidX, 100); Run(0.2); v.CarryEnd(true); Load(v, art); Rest();
        check("one that goes to another app keeps its place", v.Settings.Files.SequenceEqual(files) && !v.Undoes(Page.Shelf));
        check("inside and outside of the row", v.CarryInside(0, 120) && !v.CarryInside(0, 260) && !v.CarryInside(0, 20));
        from = At(Do.File, 0); goal = At(Do.File, 2);
        Strip("sort files", 10, 3, 40, 210, f => { if (f == 0) return; if (f == 1) v.CarryFile(0, from.MidX, from.MidY); if (f < 7) v.CarryTo(from.MidX + (goal.MidX - from.MidX) * f / 6, from.MidY - 6); else if (f == 7) v.CarryEnd(); });

        v = Fresh(art, Page.Quick); v.Settings.Tabs = [Page.Quick, Page.Tray, Page.Calendar, Page.Weather]; Run(0.8);
        double first = v.TabAt(Page.Quick), third = v.TabAt(Page.Calendar);
        check("home can't be moved, another tab can", !v.CarryTab((int)Page.Home, 0) && v.CarryTab((int)Page.Calendar, third));
        for (int i = 1; i <= 16; i++) { v.CarryTabTo(third + (first - third) * i / 16); Tick(); }
        v.CarryTabEnd(); Run(0.7);
        check("and has its new place", v.Settings.Tabs![0] == Page.Calendar && v.Settings.Tabs.Count >= 4 && !v.Moving && v.HitTest(v.TabAt(Page.Calendar), 26) == new Hot(Do.Page, (int)Page.Calendar));
        double tab = v.TabAt(Page.Quick), end = v.TabAt(Page.Weather);
        Strip("sort tabs", 12, 3, 0, 52, f => { if (f == 0) return; if (f == 1) v.CarryTab((int)Page.Quick, tab); if (f < 8) v.CarryTabTo(tab + (end - tab) * f / 7); else if (f == 8) v.CarryTabEnd(); });
        v = Fresh(art, Page.Shelf); v.Calm = true; Run(0.4); v.CarryFile(0, At(Do.File, 0).MidX, 110); v.CarryTo(At(Do.File, 1).MidX, 110); Tick(); v.CarryEnd(); Tick(); check($"without animations a file is there at once", v.Settings.Files[1] == files[0] && Rest() < 0.18);
    }

    // ---- several pop-ups ----

    static Alert Mail(string title, string body, SKColor c, string button = "")
    {
        using var s = SKSurface.Create(new SKImageInfo(64, 64)); using var p = new SKPaint { Color = c, IsAntialias = true };
        s.Canvas.DrawRoundRect(0, 0, 64, 64, 14, 14, p);
        return new("Mail", title, body, title, s.Snapshot(), "bell", Button: button);
    }

    static void Toasts(Action<string, bool> check, SKImage art)
    {
        var (one, two, three, four) = (Mail("Anna", "Are you coming tonight?", new(37, 211, 102)), Mail("Study group", "The room moved to the second floor, next to the library. Bring your notes, something to drink and the book from last week, and tell the others.", new(98, 60, 214)), Mail("Your order", "It should arrive tomorrow", new(20, 110, 230)), Mail("Backup", "Everything is saved", new(120, 120, 120)));
        void Three() { Fresh(art, open: false); _v.ShowAlert(one, 6); Run(0.5); _v.ShowAlert(two, 6); Run(0.5); _v.ShowAlert(three, 6); Run(0.6); }
        Three(); var v = _v;
        var small = v.Goal;
        check($"three lie on each other, the newest in front ({small.Width:0} x {small.Height:0})", v.Toasts.SequenceEqual([three, two, one]) && v.Alert == three && small.Height == 72);
        v.Pointer = (0, 30); Run(0.7);
        check($"pointed at they spread out ({v.Goal.Height:0} high)", v.Goal.Height > 3 * 72 + 30 && v.ToastNow == 0 && !v.Moving);
        v.Pointer = (0, 110); Run(0.6);
        double open = v.Goal.Height;
        check("each can be pointed at, and a long one opens up", v.Toast == two && open > 3 * 72 + 50);
        v.DropToast(v.ToastNow); Run(0.7);
        check("one of them goes, the others stay", v.Toasts.SequenceEqual([three, one]) && v.Goal.Height < open - 60 && !v.Moving);
        v.ShowAlert(four, 6); Run(0.5); check("a new one comes to the front", v.Alert == four && v.Toasts.Length == 3);
        v.Pointer = (v.Goal.Width / 2 - 40, v.Goal.Height - 22); Run(0.3); check("clear all is at the end", v.OnClearAll && v.RowMenu(0, 30).Any(m => m.Words == "Clear all"));
        v.DropToast(NotchView.ClearToasts); Run(0.1); bool folds = v.Alert != null; v.Pointer = null; Run(1); check("they fold together and leave", folds && v.Alert == null && v.Toasts.Length == 0 && !v.Moving && v.Goal.Height < 40);
        Three(); v = _v; v.DropToast(0); Run(0.4); check("the next one comes to the front", v.Alert == two); Run(12); check("and all leave by themselves", v.Alert == null && v.Toasts.Length == 0 && !v.Moving);
        Three(); v = _v; v.ShowAlert(three, 6); check("the same one twice counts once", v.Toasts.Length == 3);
        v.Calm = true; v.Pointer = (0, 30); Tick(); check("without animations they are spread out at once", v.Goal.Height > 240 && Rest() < 0.18);

        Fresh(art, open: false); v = _v; v.ShowAlert(one, 9); Run(0.6);
        Strip("pop-ups pile up", 9, 4, 0, 120, f => { if (f == 1) v.ShowAlert(two, 9); if (f == 5) v.ShowAlert(three, 9); });
        Run(0.5); Strip("pop-ups spread", 8, 2, 0, 320, f => { if (f == 1) v.Pointer = (0, 30); });
        Run(0.6); Strip("pop-ups clear", 9, 3, 0, 320, f => { if (f == 1) v.DropToast(NotchView.ClearToasts); });
    }

    // ---- swiped ----

    static void Swipes(Action<string, bool> check, SKImage art)
    {
        var v = Fresh(art, Page.Timer);
        var row = At(Do.TickOff, 1); float y = row.MidY;
        Hot Pull(double x, double y_, double dx, double dy, int frames = 10) { if (!v.SwipeStart(x, y_)) return new(Do.Help, 99); for (int i = 1; i <= frames; i++) { v.SwipeMove(x + dx * i / frames, y_ + dy * i / frames); Tick(); } return v.SwipeEnd(); }
        check("a short swipe comes back", Pull(0, y, 120, 0) == default && v.PullOf(Do.TickOff, 1) > 90); Rest(); check("to where it was", v.PullOf(Do.TickOff, 1) == 0 && !v.Moving);
        check("past 40% letting go does it", Pull(0, y, 200, 0) == new Hot(Do.TickOff, 1) && v.TakeReminder(1)); Rest(); check("and it's done", v.Settings.Reminders.Count == 2);
        v.Undo(); Tick(); Run(0.2); check("undone it comes back from that side", v.PullOf(Do.TickOff, 1) > 5); Rest();
        v.SwipeStart(0, y); check("up and down isn't a swipe", !v.SwipeMove(0, y + 20) && !v.Swiping); v.SwipeEnd(true);
        v.SwipeStart(0, y); for (int i = 1; i <= 8; i++) { v.SwipeMove(-i * 12, y); Tick(); } v.SwipeEnd();
        Run(0.04); double had = v.PullOf(Do.TickOff, 1); v.SwipeStart(0, y); v.SwipeMove(-8, y); Tick(); double last = Math.Abs(v.PullOf(Do.TickOff, 1) - had);
        check($"let go of, it was on its way back ({had:0} points off)", had is < -10 and > -96);
        check($"taken again on its way back it doesn't jump ({last:0.0} points)", last < 14); v.SwipeEnd(true); Rest();
        v.Pointer = (0, y); for (int i = 0; i < 8; i++) { v.SwipeWheel(-0.45); Tick(); } bool pulled = v.Swiping; Hot done = default; for (int i = 0; i < 20 && done == default; i++) { Tick(); done = v.SwipeDone; }
        check("two fingers on a touchpad do it as well", pulled && done == new Hot(Do.TickOff, 1)); v.TakeReminder(1); Rest();
        v.SwipeWheel(-0.4); Run(0.4); check("and a little of it doesn't", v.SwipeDone == default && v.Settings.Reminders.Count == 2); Rest();
        check("the menu offers the same", v.RowMenu(0, y).Any(m => m.Does.What == Do.TickOff)); v.Pointer = null;

        v = Fresh(art, Page.Copy);
        var clip = At(Do.Clip, 2);
        check("a copy is swept out upwards", Pull(clip.MidX, clip.MidY, 4, -60) == new Hot(Do.Forget, 2)); check("sideways it's for scrolling", !v.SwipeStart(clip.MidX, clip.MidY) || !v.SwipeMove(clip.MidX + 30, clip.MidY)); v.SwipeEnd(true);
        check("its menu", v.RowMenu(clip.MidX, clip.MidY) is { Count: 4 } menu && menu[2].Does == new Hot(Do.SnipFromClip, 2) && menu[3].Does == new Hot(Do.Forget, 2));
        v = Fresh(art, Page.Shelf); var file = At(Do.File, 1); check("and a file out of the tray", Pull(file.MidX, file.MidY, 0, -70) == new Hot(Do.Unshelve, 1)); v.TakeFiles(1); Load(v, art); Rest(); check("which stays in its folder", v.Settings.Files.Count == 4 && v.Undoes(Page.Shelf));
        Fresh(art, open: false); v = _v; v.ShowAlert(Mail("Anna", "Are you coming?", SKColors.Teal), 9); Run(0.6); double wide = v.Goal.Width;
        check("a pop-up", Pull(0, 36, wide * 0.5, 0) == new Hot(Do.Toast, 0)); v.DropToast(0); Run(1); check("leaves", v.Alert == null && !v.Moving);

        v = Fresh(art, Page.Timer);
        Strip("swipe", 13, 3, 150, 300, f => { if (f == 1) v.SwipeStart(0, y); if (f is > 0 and < 8) v.SwipeMove(f * 36, y); if (f == 8) { var d = v.SwipeEnd(); if (d.What == Do.TickOff) v.TakeReminder(d.Which); } });
        v = Fresh(art, Page.Shelf);
        Strip("swipe a file", 12, 3, 40, 210, f => { if (f == 1) v.SwipeStart(file.MidX, file.MidY); if (f is > 0 and < 7) v.SwipeMove(file.MidX, file.MidY - f * 11); if (f == 7) { var d = v.SwipeEnd(); if (d.What == Do.Unshelve) { v.TakeFiles(d.Which); Load(v, art); } } });
        Fresh(art, open: false); v = _v; v.ShowAlert(Mail("Anna", "Are you coming tonight?", SKColors.Teal), 9); Run(0.3); v.ShowAlert(Mail("Study group", "The room moved to the second floor.", SKColors.Purple), 9); Run(0.6);
        Strip("swipe a pop-up", 12, 3, 0, 110, f => { if (f == 1) v.SwipeStart(0, 36); if (f is > 0 and < 8) v.SwipeMove(f * 36, 36); if (f == 8) { var d = v.SwipeEnd(); if (d.What == Do.Toast) v.DropToast(d.Which); } });
    }

    // ---- several files on each other ----

    static void Fans(Action<string, bool> check, SKImage art)
    {
        var v = Fresh(art, Page.Shelf);
        void Over(int at) { v.Dropping = true; v.Choices = [new(DropDo.Keep, "shelf", "Keep here"), new(DropDo.Zip, "zip", "Zip")]; v.DropOver = at; v.Arriving = [new("/a/1.png", art), new("/a/2.pdf", null), new("/a/3.txt", null)]; }
        Over(1); Run(0.6); Strip("fan out", 8, 2, 40, 210, f => { if (f == 1) v.DropOver = 0; });
        Rest(); check("files over the notch come to rest", !v.Moving);
        v.Dropping = false; v.Arriving = []; Rest();
        v = Fresh(art); Run(0.4); int n = -1; for (int i = 0; i < 4; i++) if (v.SpotOf(Do.Glance, i) != null) n = i;
        check("the tray on the first page", n >= 0);
        for (int i = 0; i <= n; i++) { var r = At(Do.Glance, i); v.Pointer = (r.MidX, r.MidY); Run(0.4); }
        Paint(); using var img = Desk.Snapshot(); using var data = img.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(Path.Combine(_to, "lists-glance.png"), data.ToArray());
    }
}
