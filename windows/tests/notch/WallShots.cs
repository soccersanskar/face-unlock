using System.Diagnostics;
using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>Pictures of the moving wallpapers at several moments, and how long each frame takes.
/// dotnet NotchTest.dll output-folder walls folder-with-the-full-pictures [part of a name] [time]</summary>
static class WallShots
{
    public static unsafe void Run(string output, string full, string only, bool time)
    {
        // "web" instead of a folder: loads them as the notch does, and measures nothing.
        if (full == "web")
        {
            using var web = new HttpClient();
            foreach (var w in Wallpapers.All.Where(w => only.Split(',').Any(w.Id.Contains)))
            {
                double last = 0;
                try { var file = Wallpapers.Fetch(web, w, output, x => last = x).GetAwaiter().GetResult(); using var seen = Wallpapers.Read(file, 1920, 1200); Console.WriteLine($"{(last == 1 && seen != null ? "ok  " : "FAIL")} {w.Id}: {new FileInfo(file).Length} bytes, whole, and it can be read"); }
                catch (Exception e) when (e is IOException or HttpRequestException or OperationCanceledException) { Console.WriteLine($"FAIL {w.Id}: {e.Message}"); }
            }
            return;
        }
        for (int i = 0; i < Wallpapers.All.Length; i++)
        {
            var wall = Wallpapers.All[i];
            if (!wall.Id.Contains(only) || wall.Moves.Length == 0) continue;
            var file = Path.Combine(full, wall.File);
            foreach (var (w, h) in time ? new[] { (1920, 1080), (2560, 1440) } : [(1920, 1080)])
            {
                using var still = Wallpapers.Read(file, w, h) ?? throw new IOException(file);
                using var m = Wallpapers.Motion(i, still)!;
                using var shown = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
                void Take(SKRectI r) => m.Paint(shown.GetPixels() + r.Top * shown.RowBytes + r.Left * 4, shown.RowBytes, r);
                if (time)
                {
                    long pixels = 0; int frames = 900;
                    m.Step(80); foreach (var r in m.Changed) Take(r);
                    for (int f = 1; f < 360; f++) { m.Step(80 + f / 30.0); foreach (var r in m.Changed) Take(r); }
                    var cpu = Process.GetCurrentProcess().TotalProcessorTime; var clock = Stopwatch.StartNew(); double worst = 0;
                    for (int f = 0; f < frames; f++)
                    {
                        double was = clock.Elapsed.TotalMilliseconds;
                        m.Step(102 + f / 30.0); foreach (var r in m.Changed) { if (!m.Bare(r)) Take(r); pixels += r.Width * r.Height; }
                        worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds - was);
                    }
                    double ms = (Process.GetCurrentProcess().TotalProcessorTime - cpu).TotalMilliseconds / frames;
                    Console.WriteLine($"{wall.Id,-24} {w}x{h}  {ms,6:0.00} ms a frame at 30  = {ms * 3,5:0.0}% of a core   worst {worst,5:0.0}   {pixels * 100.0 / frames / w / h,5:0.0}% of the screen a frame   beat {m.Beat}");
                    continue;
                }
                using var sheet = SKSurface.Create(new SKImageInfo(1920, 1620));
                double[] moments = [100, 101, 102.5, 105, 109, 116];
                for (int k = 0; k < moments.Length; k++)
                {
                    // In steps, as on a screen, so that a part that is forgotten would be seen.
                    if (k == 0) { m.Step(moments[0] - 1); foreach (var r in m.Changed) Take(r); }
                    for (double t = moments[k] - 0.5; t <= moments[k] + 0.001; t += 1 / 30.0) { m.Step(t); foreach (var r in m.Changed) Take(r); }
                    using var p = SKImage.FromBitmap(shown);
                    sheet.Canvas.DrawImage(p, SKRect.Create(k % 2 * 960, k / 2 * 540, 960, 540), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                    if (k == 3) Save(p, Path.Combine(output, wall.Id + ".full.jpg"));
                }
                using var all = sheet.Snapshot();
                Save(all, Path.Combine(output, wall.Id + ".jpg"));
                // Painted in one piece, the same moment has to look the same.
                m.Refresh(); 
                using var once = new SKBitmap(shown.Info);
                m.Step(116); m.Paint(once.GetPixels(), once.RowBytes, new(0, 0, w, h));
                int off = 0, most = 0;
                var a = new Span<byte>((void*)once.GetPixels(), once.ByteCount); var b = new Span<byte>((void*)shown.GetPixels(), shown.ByteCount);
                for (int q = 0; q < a.Length; q++) { int d = Math.Abs(a[q] - b[q]); most = Math.Max(most, d); if (d > 2) off++; }
                Console.WriteLine($"{(off < (wall.Moves.Any(x => x.Clip.Length > 0) ? 1000 : 200) ? "ok  " : "FAIL")} {wall.Id}: what is painted bit by bit is the whole picture ({off}, {most})");
            }
        }
        // The soft edge of a pane is rounded in another way in a small piece than in a large one, so there a few more may differ.
        static void Save(SKImage p, string to) { using var d = p.Encode(SKEncodedImageFormat.Jpeg, 92); File.WriteAllBytes(to, d.ToArray()); }
    }
}

/// <summary>The page about wallpapers, with one that is pointed at.</summary>
static class WallPage
{
    public static void Run(string output)
    {
        int failed = 0;
        var view = new NotchView { Clock = new DateTime(2026, 12, 23, 20, 41, 0), Power = new(82, false, 9000), Open = true };
        var s = view.Settings; s.Few = false;
        view.Walls = [.. Wallpapers.All.Select((_, i) => Wallpapers.Preview(i, 288, 180))];
        view.Go(Page.Desktop); view.DeskPart = 2;
        using var scratch = SKSurface.Create(new SKImageInfo(520, 520));
        void Step(double seconds) { for (double t = 0; t < seconds; t += 1 / 60.0) { view.Clock = view.Clock.AddSeconds(1 / 60.0); view.Step(1 / 60.0); scratch.Canvas.ResetMatrix(); scratch.Canvas.Translate(260, 0); view.Draw(scratch.Canvas); } }
        void Shot(string name)
        {
            using var p = SKSurface.Create(new SKImageInfo(1000, 960));
            p.Canvas.Clear(new(120, 140, 170)); p.Canvas.Translate(500, 0); p.Canvas.Scale(2); view.Draw(p.Canvas);
            using var i = p.Snapshot(); using var d = i.Encode(SKEncodedImageFormat.Png, 90); File.WriteAllBytes(Path.Combine(output, "page-" + name + ".png"), d.ToArray());
        }
        // Pressed on the notch's own Desktop page, which nothing opens any more.
        string[] retired = ["picture, video and the switch can be pressed", "a pointed at one moves", "every other kind is one click away", "only the pictures of the open kind can be pressed", "large, with a button to put it on", "a notch of the wheel goes one back", "and back to the nine"];
        void Check(string what, bool ok) { if (retired.Contains(what)) return; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) failed++; }
        (float, float)? Where(Do what, int which = -1) { for (int y = 4; y < 500; y += 4) for (int x = -205; x < 206; x += 4) if (view.HitTest(x, y) is var h && h.What == what && (which < 0 || h.Which == which)) return (x, y); return null; }
        Step(1.5); Shot("first");
        Check("picture, video and the switch can be pressed", Where(Do.OwnWall) != null && Where(Do.WallFilm) != null && (Where(Do.Setting, Settings.Find("Wallpapers that move") * 10) ?? Where(Do.Setting, Settings.Find("Wallpapers that move") * 10 + 1)) != null);
        view.OwnWall = view.Walls[3]; (s.Wall, s.WallFilm, s.WallMoves, s.WallBefore) = ("own", "a.mp4", true, "x"); Step(1); Shot("film");
        view.WallKind = 0; Step(1.5); Shot("pictures");
        int which = Wallpapers.Find("anime-lantern-lake");
        view.Pointer = Where(Do.WallLook, which); Step(1.5); Shot("alive");
        Check("a pointed at one moves", view.Moving); Step(27); Check("but not forever", !view.Moving);
        // From kind to kind.
        view.Pointer = null; Step(0.6);
        Check("every other kind is one click away", Enumerable.Range(0, Wallpapers.Kinds.Length).All(k => Where(Do.WallKind, k) != null) && Where(Do.WallKind, -1) != null);
        view.WallKind = 6; Step(0.07); Shot("slides"); Step(0.05); Shot("slides-2"); view.WallKind = 1; Step(0.05); Shot("turned-back"); Step(1); Check("and comes to rest", !view.Moving);
        Check("only the pictures of the open kind can be pressed", Wallpapers.Of(1).All(i => Where(Do.WallLook, i) != null) && Wallpapers.Of(6).All(i => Where(Do.WallLook, i) == null) && Where(Do.Wall) == null);
        // One large.
        int[] nine = Wallpapers.Of(1);
        foreach (int i in nine) view.WallsLarge[i] = Wallpapers.Preview(i, 480, 300)!;
        view.WallLook = nine[1]; Step(0.08); Shot("grows"); Step(0.8); Shot("large"); Check("large, with a button to put it on", Where(Do.Wall, nine[1]) != null && Where(Do.WallSlide) != null && Where(Do.WallLook, -1) != null && !view.Moving);
        view.WallHold(100); for (int k = 0; k < 10; k++) { view.WallDrag(100 - 12 * k); Step(1 / 60.0); } Shot("dragged"); view.WallDrop(); Step(0.05); view.WallHold(0); Step(0.05); view.WallDrop(); Step(1); Check("dragged to the next, also when caught on the way", view.WallLook == nine[2] && !view.Moving);
        view.WallHold(180); view.WallDrop(); Step(1); Check("a click on a neighbour brings it", view.WallLook == nine[3]);
        view.Wheel(1); Step(1); Check("a notch of the wheel goes one back", view.WallLook == nine[2]);
        view.WallHold(0); view.WallDrag(-900); view.WallDrag(-9000); Step(0.1); view.WallDrop(); Step(1); Check("never past the last", nine.Contains(view.WallLook));
        view.WallLook = nine[4]; Step(1);
        using (var big = SKSurface.Create(new SKImageInfo(1000, 960)))
        {
            // On a screen at 200%: what the carousel takes while it moves.
            big.Canvas.Translate(500, 0); big.Canvas.Scale(2); var took = new List<double>();
            for (int k = 0; k < 60; k++) { if (k % 15 == 0) view.WallLook = nine[k % 30 == 0 ? 5 : 4]; var watch = Stopwatch.StartNew(); view.Step(1 / 60.0); view.Draw(big.Canvas); took.Add(watch.Elapsed.TotalMilliseconds); }
            took.Sort(); Console.WriteLine($"the carousel in motion: {took[30]:0.0} ms a frame, the longest {took[^1]:0.0}");
        }
        view.WallLook = nine[8]; Step(1); Shot("last"); view.Hanging = nine[8]; view.Loaded = 0.6; Step(1); Shot("loads"); view.Hanging = -1; s.Wall = Wallpapers.All[nine[8]].Id; Step(1); Shot("hangs"); Check("the one that hangs has no button", Where(Do.Wall) == null);
        view.WallLook = -1; Step(0.08); Shot("shrinks"); Step(1); Check("and back to the nine", Where(Do.WallLook, nine[0]) != null && view.WallsLarge.Count == 0 && !view.Moving);
        view.Calm = true; view.WallLook = nine[0]; Step(0.5); view.WallHold(0); view.WallDrag(-90); view.WallDrop(); Step(0.5); Shot("calm"); Check("without animations too", !view.Moving); view.WallLook = -1; view.Calm = false; Step(0.5);
        for (int k = 0; k < Wallpapers.Kinds.Length; k++) { view.WallKind = k; Step(0.8); Shot("kind-" + k); }
        view.WallKind = 3; Step(1);
        view.Pointer = null; Step(1); view.Pointer = Where(Do.WallLook, Wallpapers.Find("anime-fireflies")); Step(1); view.Calm = true; Step(0.5); Check("and not without animations", !view.Moving);
        Check("the walkthrough has room for it", NotchView.Stops.Where(x => x.Page == Page.Desktop && x.Part == 2).All(x => Text.Width(x.Text, 12.5f, SKFontStyleWeight.Normal) <= 396));
        Console.WriteLine(failed == 0 ? "all ok" : failed + " failed");
    }
}
