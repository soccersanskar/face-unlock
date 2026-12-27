using FaceUnlock.Notch;
using SkiaSharp;
using Line = FaceUnlock.Notch.NotchView.MenuLine;

/// <summary>The right-click menu: pictures of it, and how it behaves.   dotnet run output-folder menu</summary>
static class MenuShots
{
    public static int Run(string output)
    {
        int failed = 0;
        void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) failed++; }
        var dot = SKSurface.Create(new SKImageInfo(32, 32)); dot.Canvas.Clear(new SKColor(88, 101, 242)); var icon = dot.Snapshot();
        var tray = new NotchView.MenuPlate([new(100, "Discord", Picture: icon), new(101, "Steam", Picture: icon), new(0, ""), new(1, "Wi-Fi, sound and more"), new(2, "Show Windows' taskbar")]);
        var app = new NotchView.MenuPlate([new(100, "NotchFAce — Claude", true), new(0, ""), new(1, "New window"), new(2, "Take out of the dock")]);
        var long_ = new NotchView.MenuPlate([new(1, "FaceNotch 4.1.1 Beta", Off: true), new(0, ""), new(2, "Open the notch\tCtrl+Alt+N"), new(3, "Copy text from the screen\tCtrl+Alt+T"), new(4, "Start with Windows", true), new(0, "Looks", Inside: [new(100, "Pure black")]), new(0, ""), new(5, "Quit")]);
        Check("a line between groups can't be chosen", app.At(40, app.Top(1) + 5) == -1 && app.At(40, app.Top(2) + 5) == 2);
        app.Step(1); app.Step(1); Check("the arrows skip it", app.Over == 2);
        app.Over = -1; app.Step(-1); Check("up from nowhere is the last one", app.Over == 3);
        var many = new NotchView.MenuPlate([.. Enumerable.Range(1, 40).Select(i => new Line(i, "Town " + i))]);
        many.Fit(300); for (int i = 0; i < 40; i++) many.Step(1);
        Check("a long list scrolls to what is chosen", many.High == 300 && many.Over == 39 && many.Top(39) + NotchView.MenuPlate.RowH <= 300);

        using var s = SKSurface.Create(new SKImageInfo(1200, 800));
        var g = s.Canvas;
        using (var back = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(1200, 800), [new(40, 60, 110), new(120, 60, 90)], SKShaderTileMode.Clamp) }) g.DrawRect(0, 0, 1200, 800, back);
        g.Scale(2);
        foreach (var (p, x, y) in new[] { (app, 30f, 30f), (long_, 300f, 30f), (tray, 30f, 200f) })
        {
            p.Over = 2;
            g.Save(); g.Translate(x, y);
            using var shape = new SKPath();
            var box = SKRect.Create(p.Wide, p.High);
            shape.AddRoundRect(box, NotchView.MenuPlate.Round, NotchView.MenuPlate.Round);
            Surfaces.Fill(g, shape, new(1, new Settings(), box, NotchView.MenuPlate.Round, NotchView.MenuPlate.Round, false, 1, null, default, default, false));
            p.Draw(g);
            g.Restore();
        }
        using var image = s.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 90);
        File.WriteAllBytes(Path.Combine(output, "menu.png"), data.ToArray());
        Console.WriteLine(failed == 0 ? "all ok" : failed + " failed");
        return failed;
    }
}
