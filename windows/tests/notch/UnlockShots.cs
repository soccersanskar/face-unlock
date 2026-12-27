using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>The lock in the notch: every stage of it, straight after the sign-in screen, without motion, and on glass.</summary>
static class UnlockShots
{
    public static int All(string output)
    {
        int failed = 0;
        void Check(string what, bool right) { if (!right) { failed++; Console.WriteLine("FAIL " + what); } }
        const int wide = 240, tall = 170;
        (string Name, bool Matched, bool Calm, bool Glass, double[] At)[] rows =
        [
            ("all of it", false, false, false, [0.1, 0.3, 0.6, 0.9, 0.98, 1.06, 1.14, 1.25, 1.4, 1.6, 2.4, 2.58]),
            ("after the sign-in screen", true, false, false, [0.03, 0.08, 0.13, 0.2, 0.3, 0.4, 0.6, 1.0, 1.5, 1.6, 1.65, 1.9]),
            ("without motion", false, true, false, [0.02, 0.1, 0.5, 0.86, 0.9, 0.94, 0.98, 1.02, 1.06, 1.1, 1.3, 2.4]),
            ("on glass", false, false, true, [0.1, 0.3, 0.6, 0.9, 0.98, 1.06, 1.14, 1.25, 1.4, 1.6, 2.4, 2.58])
        ];
        using var sheet = SKSurface.Create(new SKImageInfo(wide * 12, tall * rows.Length));
        sheet.Canvas.Clear(new SKColor(96, 120, 150));
        for (int r = 0; r < rows.Length; r++)
        {
            var (name, matched, calm, glass, at) = rows[r];
            var view = new NotchView { Clock = new(2026, 1, 5, 9, 41, 0), Power = new(82, false, 9000), Calm = calm };
            if (glass) view.Settings.Surface = 1;
            using var one = SKSurface.Create(new SKImageInfo(wide, tall));
            void Go(double seconds, Action? each = null)
            {
                for (double t = 0; t < seconds - 1e-9; t += 1 / 60.0) { view.Step(1 / 60.0); one.Canvas.Clear(); one.Canvas.Save(); one.Canvas.Translate(wide / 2f, 0); view.Draw(one.Canvas); one.Canvas.Restore(); each?.Invoke(); }
            }
            Go(1);
            view.PlayFace(0, matched);
            double now = 0; int n = 0;
            Go(3.2, () =>
            {
                now += 1 / 60.0;
                if (n >= at.Length || now < at[n]) return;
                using var shot = one.Snapshot();
                sheet.Canvas.DrawImage(shot, wide * n++, tall * r);
            });
            Check(name + ": small and still again", !view.Moving && view.Goal.Height < 60);
        }
        // What a picture of it costs.
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var busy = new NotchView(); using (var g = SKSurface.Create(new SKImageInfo(wide, tall)))
        {
            for (int i = 0; i < 60; i++) busy.Step(1 / 60.0);
            busy.PlayFace(0, true); clock.Restart();
            double worst = 0;
            for (int i = 0; i < 90; i++) { double from = clock.Elapsed.TotalMilliseconds; busy.Step(1 / 60.0); busy.Draw(g.Canvas); worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds - from); }
            Console.WriteLine($"{clock.Elapsed.TotalMilliseconds / 90:0.00} ms a picture, slowest {worst:0.0} ms");
        }
        using var picture = sheet.Snapshot(); using var png = picture.Encode(SKEncodedImageFormat.Png, 90);
        using (var file = File.Create(Path.Combine(output, "unlock.png"))) png.SaveTo(file);
        Console.WriteLine(failed == 0 ? "all ok" : failed + " failed");
        return failed;
    }
}
