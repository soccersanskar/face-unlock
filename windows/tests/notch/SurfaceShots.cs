using FaceUnlock.Notch;
using SkiaSharp;

/// The surfaces of 4.1.1: a color for the glass, the wallpaper as a surface, the oatmeal gradient, and the ready-made look that lay over the notch.
static class SurfaceShots
{
    public static void All(string output, SKImage art, Action<string, bool> check)
    {
        SKImage Wall(string id) => Wallpapers.Read(Path.Combine(Wallpapers.Folder, id + ".webp"), 2000, 1240)!;
        string[] walls = ["anime-lantern-lake", "anime-above-the-clouds", "space-northern-lights"];
        (string Name, Settings How)[] columns = [("liquid", new() { Surface = 3 }), ("blue", new() { Surface = 3, GlassColor = 5 }), ("wallpaper", new() { Surface = 6 }), ("oatmeal", new() { Surface = 4, Gradient = 5 })];
        foreach (bool open in new[] { false, true })
        {
            int w = 1120, h = open ? 620 : 110;
            using var sheet = SKSurface.Create(new SKImageInfo(w * columns.Length, h * walls.Length));
            for (int j = 0; j < walls.Length; j++)
            {
                var wall = Wall(walls[j]);
                Surfaces.Hang(Wallpapers.Read(Path.Combine(Wallpapers.Folder, walls[j] + ".webp"), 480, 270));
                using var behind = new Behind(wall, 2).Ready(3);
                for (int i = 0; i < columns.Length; i++)
                {
                    var v = new NotchView { Clock = new(2026, 12, 26, 20, 41, 0), Power = new(82, false, 9000), Calm = true, Weather = new(17, 2, true, "Springfield") };
                    var (surface, how) = (columns[i].How.Surface, columns[i].How);
                    v.Settings = new() { Surface = surface, Gradient = how.Gradient, GlassColor = how.GlassColor, Made = 11 };
                    v.Track = new("Paper Boats", "Nora Lind", art, true, TimeSpan.FromSeconds(70), TimeSpan.FromMinutes(3), v.Clock.ToUniversalTime(), true, true, true);
                    v.Beneath = behind;
                    v.Open = open;
                    using var s = SKSurface.Create(new SKImageInfo(w, h));
                    s.Canvas.DrawImage(wall, -440, 0);
                    s.Canvas.Scale(2); s.Canvas.Translate(w / 4f, 0);
                    for (int t = 0; t < 90; t++) { v.Step(1 / 60.0); v.Stands(500 * 2, 0); using var x = SKSurface.Create(new SKImageInfo(8, 8)); v.Draw(x.Canvas); }
                    v.Draw(s.Canvas);
                    using var one = s.Snapshot();
                    sheet.Canvas.DrawImage(one, i * w, j * h);
                }
            }
            using var all = sheet.Snapshot();
            using var data = all.Encode(SKEncodedImageFormat.Jpeg, 90);
            using var file = File.Create(Path.Combine(output, open ? "open.jpg" : "closed.jpg"));
            data.SaveTo(file);
        }

        SKColor At(Settings s, int x, int y, int w = 400, int h = 200)
        {
            using var on = SKSurface.Create(new SKImageInfo(w, h));
            using var shape = new SKPath(); shape.AddRect(SKRect.Create(w, h));
            Surfaces.Fill(on.Canvas, shape, new(s.Surface, s, SKRect.Create(w, h), 0, 0, true));
            using var snap = on.Snapshot(); using var bits = SKBitmap.FromImage(snap);
            return bits.GetPixel(x, y);
        }
        SKImage Plain(SKColor c) { using var s = SKSurface.Create(new SKImageInfo(64, 36)); s.Canvas.Clear(c); return s.Snapshot(); }
        Surfaces.Hang(Plain(new(30, 90, 200))); var blue = At(new() { Surface = 6 }, 200, 100);
        Surfaces.Hang(Plain(new(30, 160, 70))); var green = At(new() { Surface = 6 }, 200, 100);
        check("your wallpaper follows the picture on the desktop", blue.Blue > blue.Green && green.Green > green.Blue);
        Surfaces.Hang(Plain(SKColors.White)); check("on a white wallpaper white text can still be read", At(new() { Surface = 6 }, 200, 100).Red < 135);
        var oat = new Settings { Surface = 4, Gradient = 5 };
        SKColor top = At(oat, 200, 4), body = At(oat, 200, 150), low = At(oat, 200, 197);
        Console.WriteLine($"  oatmeal: {top} {body} {low}");
        check("oatmeal is charcoal above, taupe below it and oatmeal at the bottom", top.Red < 75 && body.Red > top.Red + 25 && low.Red > 175 && low.Red > low.Blue + 15);
        check("and text on it stays readable", body.Red < 125);

        var look = ReadyLooks.All.First(l => l.Name == "Lantern lake");
        // The smallest screen that is common: 1280 points wide. The open notch is in the middle of it.
        float left = 640 - (float)NotchView.OpenWidth / 2;
        bool clear = look.Widgets.All(a => { var z = NotchView.WidgetSize(a.Size); return a.X + z.Width < left && look.Widgets.All(b => b == a || !SKRect.Create((float)a.X, (float)a.Y, z.Width, z.Height).IntersectsWith(SKRect.Create((float)b.X, (float)b.Y, NotchView.WidgetSize(b.Size).Width, NotchView.WidgetSize(b.Size).Height))); });
        check("the widgets of Lantern lake are beside the open notch, not under it", clear);
        var had = new Settings { Made = 10, Widgets = [new("look-weather", "weather", 0, 24, 40), new("look-music", "music", 1, 200, 40)] };
        had.Renew();
        check("and move there for who has that look on", had.Widgets[1] is { X: 24, Y: 232 });
    }
}
