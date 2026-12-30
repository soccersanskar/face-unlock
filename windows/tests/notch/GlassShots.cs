using System.Diagnostics;
using System.Globalization;
using FaceUnlock.Notch;
using SkiaSharp;

/// Every surface on real wallpapers and on plain white, whether everything on it can be read, and what it costs.
/// dotnet NotchTest.dll output-folder glass [folder with large wallpapers]
static class GlassShots
{
    const float S = 2, Wide = 760, High = 430;
    static int _failed;
    static void Check(string what, bool ok) { Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {what}"); if (!ok) _failed++; }

    static SKImage Plain(params SKColor[] c)
    {
        using var s = SKSurface.Create(new SKImageInfo((int)(Wide * S), (int)(High * S)));
        s.Canvas.Clear(c[0]);
        if (c.Length > 1) for (int y = 0; y < High * S; y += 120) for (int x = 0; x < Wide * S; x += 120) { using var p = new SKPaint { Color = c[(x + y) / 120 % c.Length] }; s.Canvas.DrawRect(SKRect.Create(x, y, 120, 120), p); }
        return s.Snapshot();
    }
    static SKImage Wall(string id, string? large)
    {
        var file = large != null && File.Exists(Path.Combine(large, id + ".webp")) ? Path.Combine(large, id + ".webp") : Path.Combine(Wallpapers.Folder, id + ".webp");
        // As it is on a screen of 1600 x 1000, and of that the part around the notch.
        using var all = Wallpapers.Read(file, (int)(1600 * S), (int)(1000 * S))!;
        return all.Subset(SKRectI.Create((int)((1600 - Wide) / 2 * S), 0, (int)(Wide * S), (int)(High * S)))!;
    }
    /// A page full of writing, as in a browser: the hardest thing to have behind glass.
    static SKImage Writing()
    {
        using var s = SKSurface.Create(new SKImageInfo((int)(Wide * S), (int)(High * S)));
        s.Canvas.Clear(SKColors.White);
        s.Canvas.Scale(S);
        using (var bar = new SKPaint { Color = new(0x2B, 0x2C, 0x30) }) s.Canvas.DrawRect(0, 0, Wide, 64, bar);
        using var face = new SKFont(SKTypeface.FromFamilyName("DejaVu Sans"), 15);
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var black = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        for (int i = 0, y = 24; y < High; i++, y += 22) s.Canvas.DrawText("Users Documents reading.txt   Model  Script  File Edit View Insert  Tools Help 1 2 3 4 5 6", i % 3 * -40, y, SKTextAlign.Left, face, y < 64 ? white : black);
        return s.Snapshot();
    }
    static SKImage Cover()
    {
        using var s = SKSurface.Create(new SKImageInfo(300, 300));
        using (var p = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(300, 300), [new(0xFF, 0x8A, 0x4C), new(0xC2, 0x38, 0x6B), new(0x3C, 0x1D, 0x5E)], [0, 0.55f, 1], SKShaderTileMode.Clamp) }) s.Canvas.DrawPaint(p);
        using var q = new SKPaint { Color = new(0xFF, 0xE3, 0xB0), IsAntialias = true, MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 20) };
        s.Canvas.DrawCircle(200, 110, 50, q);
        return s.Snapshot();
    }

    static readonly SKImage Art = Cover();
    static NotchView View(int surface, SKImage wall, Action<NotchView>? more = null)
    {
        var at = new DateTime(2026, 12, 26, 20, 41, 0, DateTimeKind.Local);
        var v = new NotchView { Clock = at, Power = new(82, false, 9000), Volume = (0.72, false), Brightness = 0.6, Wifi = true, Network = "Home", BluetoothOn = true, CanTape = true, Weather = new(17, 2, true, "Springfield") };
        v.Track = new("Paper Boats", "Nora Lind", Art, true, TimeSpan.FromSeconds(70), TimeSpan.FromMinutes(3), at.ToUniversalTime(), true, true, true);
        v.Settings = new() { Surface = surface, Made = 7 };
        v.Beneath = new Behind(wall, S) { At = new(0, 0) };
        v.Stands(Wide / 2 * S, 0);
        more?.Invoke(v);
        Run(v, 1.5);
        return v;
    }
    static void Run(NotchView v, double seconds)
    {
        using var scratch = SKSurface.Create(new SKImageInfo(60, 60));
        for (double t = 0; t < seconds; t += 1 / 60.0) { v.Clock = v.Clock.AddSeconds(1 / 60.0); v.Step(1 / 60.0); v.Stands(Wide / 2 * S, 0); v.Draw(scratch.Canvas); }
    }
    static SKSurface Shot(NotchView v, SKImage wall)
    {
        var s = SKSurface.Create(new SKImageInfo((int)(Wide * S), (int)(High * S)));
        s.Canvas.DrawImage(wall, 0, 0);
        s.Canvas.Translate(Wide / 2 * S, 0);
        s.Canvas.Scale(S);
        v.Draw(s.Canvas);
        s.Flush();
        return s;
    }
    static void Save(SKSurface s, string file) { using var i = s.Snapshot(); using var d = i.Encode(SKEncodedImageFormat.Jpeg, 92); File.WriteAllBytes(file, d.ToArray()); }

    public static int All(string output, string? large)
    {
        CultureInfo.CurrentCulture = new("en-US");
        (string Name, SKImage Picture)[] walls = [("clouds", Wall("anime-dragon-rider", large)), ("snow", Wall("calm-bonsai", large)), ("temple", Wall("calm-evening-temple", large)), ("white", Plain(SKColors.White)), ("page", Writing())];
        (string Name, float High, Action<NotchView> Do)[] states =
        [
            ("closed", 70, v => { v.Settings.Split = true; v.Timer.Start(v.Clock.ToUniversalTime()); }),
            ("popup", 150, v => { v.Settings.AppColour = false; v.ShowAlert(new("Messages", "Anna", "Are you coming tonight? We start at seven.", "", null, "bell"), 60); }),
            ("home", 330, v => { v.Open = true; v.Go(Page.Home); }),
            ("controls", 430, v => { v.Open = true; v.Go(Page.Quick); }),
        ];
        foreach (var (state, high, make) in states)
        {
            // One sheet for each: the surfaces across, the wallpapers down.
            using var sheet = SKSurface.Create(new SKImageInfo((int)(6 * 600), (int)(walls.Length * high)));
            for (int w = 0; w < walls.Length; w++)
                for (int k = 0; k < 6; k++)
                {
                    using var v = Holds(View(k, walls[w].Picture, make));
                    using var one = Shot(v.View, walls[w].Picture);
                    if (walls[w].Name == "snow" || state == "home" && w == 0) Save(one, Path.Combine(output, $"{state}-{walls[w].Name}-{k}.jpg"));
                    using var i = one.Snapshot();
                    sheet.Canvas.DrawImage(i, SKRect.Create((Wide - 600) / 2 * S, 0, 600 * S, high * S), SKRect.Create(k * 600, w * high, 600, high), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                }
            Save(sheet, Path.Combine(output, $"sheet-{state}.jpg"));
        }
        GlassLooks.All(output, large, Art, Check);
        Presets(output, walls[2].Picture);
        Rows(output, walls[0].Picture);
        Changes(output, walls[1].Picture);
        Old();
        Readable([.. walls, ("green", Plain(new SKColor(0, 255, 0))), ("yellow", Plain(new SKColor(255, 255, 0))), ("checks", Plain(SKColors.White, SKColors.Black)), ("cyan", Plain(new SKColor(0, 255, 255)))]);
        Costs(walls[1].Picture);
        Console.WriteLine(_failed == 0 ? "all ok" : _failed + " failed");
        return _failed;
    }

    sealed class Held(NotchView view) : IDisposable { public NotchView View => view; public void Dispose() => view.Beneath?.Dispose(); }
    static Held Holds(NotchView v) => new(v);

    static void Presets(string output, SKImage wall)
    {
        using var sheet = SKSurface.Create(new SKImageInfo(3 * 600, 3 * 330));
        for (int k = 0; k < Surfaces.Gradients.Length; k++)
        {
            using var v = Holds(View(4, wall, x => { x.Settings.Gradient = k; (x.Settings.GradientA, x.Settings.GradientB) = (0x24C6A0, 0xF04E8A); x.Open = true; }));
            using var one = Shot(v.View, wall);
            using var i = one.Snapshot();
            sheet.Canvas.DrawImage(i, SKRect.Create((Wide - 600) / 2 * S, 0, 600 * S, 330 * S), SKRect.Create(k % 3 * 600, k / 3 * 330, 600, 330), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        Save(sheet, Path.Combine(output, "presets.jpg"));
    }

    /// The rows in the settings, with those that come and go.
    static void Rows(string output, SKImage wall)
    {
        foreach (int k in new[] { 0, 2, 3, 4 })
        {
            using var v = Holds(View(k, wall, x => { x.Settings.Gradient = Surfaces.OwnGradient; x.Open = true; x.Go(Page.Settings); x.GoGroup(0); }));
            v.View.Wheel(-2); Run(v.View, 1);
            using var one = Shot(v.View, wall);
            Save(one, Path.Combine(output, $"rows-{k}.jpg"));
        }
        using var w = Holds(View(0, wall, x => { x.Open = true; x.Go(Page.Settings); x.GoGroup(0); }));
        bool There(Do what, int which) { for (int y = 60; y < 400; y += 4) for (int x = -210; x < 212; x += 4) if (w.View.HitTest(x, y) == new Hot(what, which)) return true; return false; }
        int surface = Settings.Find("Surface"), tint = Settings.Find("Tint"), gradient = Settings.Find("Gradient");
        w.View.Wheel(-1.5); Run(w.View, 1);
        Check("six surfaces to choose from", Enumerable.Range(0, 6).All(c => There(Do.Setting, surface * 10 + c)));
        Check("no tint and no gradients for black", !There(Do.Slide, tint) && !There(Do.Setting, gradient * 10));
        Settings.Rows[surface].Set(w.View.Settings, 3); Run(w.View, 1.2);
        Check("glass has a tint", There(Do.Slide, tint)); Run(w.View, 2); Check("and it comes to rest", !w.View.Moving);
    }

    static void Changes(string output, SKImage wall)
    {
        using var v = Holds(View(0, wall, x => x.Open = true));
        using var strip = SKSurface.Create(new SKImageInfo(6 * 600, 330));
        v.View.Settings.Surface = 3;
        for (int i = 0; i < 6; i++)
        {
            Run(v.View, 0.05);
            using var one = Shot(v.View, wall); using var p = one.Snapshot();
            strip.Canvas.DrawImage(p, SKRect.Create((Wide - 600) / 2 * S, 0, 600 * S, 330 * S), SKRect.Create(i * 600, 0, 600, 330), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        Save(strip, Path.Combine(output, "from-black-to-glass.jpg"));
        Run(v.View, 2); Check("it comes to rest", !v.View.Moving);
        using var opens = SKSurface.Create(new SKImageInfo(6 * 600, 330));
        v.View.Open = false; Run(v.View, 1.5); v.View.Open = true;
        for (int i = 0; i < 6; i++)
        {
            Run(v.View, 0.04);
            using var one = Shot(v.View, wall); using var p = one.Snapshot();
            opens.Canvas.DrawImage(p, SKRect.Create((Wide - 600) / 2 * S, 0, 600 * S, 330 * S), SKRect.Create(i * 600, 0, 600, 330), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }
        Save(opens, Path.Combine(output, "opens.jpg"));
        Check("nothing behind: graphite", Surfaces.Real(3, null) == 1 && Surfaces.Real(2, null) == 1 && Surfaces.Real(3, v.View.Beneath) == 3 && Surfaces.Real(4, null) == 4);
        Surfaces.Plain = true; Check("Windows' transparency is off: graphite", Surfaces.Real(3, v.View.Beneath) == 1 && !v.View.Glassy); Surfaces.Plain = false;
    }

    static void Old()
    {
        var first = new Settings { Made = 7, Surface = 4, Gradient = 5 }; first.Looks.Add(ReadyLooks.Of(first, "Mine")); first.Renew();
        Check("their own gradient stays their own", first.Gradient == Surfaces.OwnGradient && first.Looks[0].Gradient == Surfaces.OwnGradient && Surfaces.Gradients[Surfaces.OwnGradient] == "Your own");
        Settings Was(int back, int through) { var s = new Settings { Made = 6, Back = back, Through = through }; s.Renew(); return s; }
        Check("what shone through is frosted now", Was(0, 60) is { Surface: 2, Tint: 0 } && Was(0, 30) is { Surface: 2, Tint: 50 } && Was(3, 15) is { Surface: 2, Tint: 75, Back: 3 });
        Check("a colour stays a colour, and black stays black", Was(2, 0) is { Surface: 0, Back: 2 } && Was(0, 0) is { Surface: 0, Back: 0, Tint: 0 });
        var now = Was(0, 60); now.Surface = 0; now.Renew(); Check("only once", now.Surface == 0);
    }

    // ---- can it be read ----

    static double One(double c) { c /= 255; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
    static double Light(double r, double g, double b) { return 0.2126 * One(r) + 0.7152 * One(g) + 0.0722 * One(b); }
    /// The contrast of white text at this strength, straight on a colour or on a card of 9% white.
    static double Ratio(SKColor on, double alpha, double card)
    {
        double Of(byte c) => c + (255 - c) * card; double Ink(double c) => c + (255 - c) * alpha;
        double r = Of(on.Red), g = Of(on.Green), b = Of(on.Blue), text = Light(Ink(r), Ink(g), Ink(b)), back = Light(r, g, b);
        return (text + 0.05) / (back + 0.05);
    }

    static void Readable((string Name, SKImage Picture)[] walls)
    {
        Console.WriteLine("lowest contrast of a second line (on the surface / on a card), and of the main text on a card:");
        for (int k = 0; k < 6; k++)
        {
            double worst = 99;
            var words = "";
            foreach (var (name, wall) in walls)
            {
                if (!Surfaces.IsGlass(k) && name != "white") continue;
                double low = 99; double card = 99; double main = 99;
                foreach (float high in new[] { 38f, 130, 262, 400 })
                {
                    float w = high < 100 ? 240 : high < 200 ? 360 : 468, r = high < 100 ? 17 : 46;
                    using var under = new Behind(wall, S);
                    using var s = SKSurface.Create(new SKImageInfo((int)(Wide * S), (int)(High * S)));
                    s.Canvas.DrawImage(wall, 0, 0); s.Canvas.Translate(Wide / 2 * S, 0); s.Canvas.Scale(S);
                    using var shape = new SKPath(); shape.AddRoundRect(new SKRoundRect(SKRect.Create(-w / 2, -60, w, high + 60), r)); using var cut = new SKPath(); cut.AddRect(SKRect.Create(-w / 2, 0, w, high)); using var body = shape.Op(cut, SKPathOp.Intersect);
                    foreach (int g in k == 4 ? new[] { 0, 1, 2, 3, 4, 6 } : [0]) // not oatmeal: exactly the colours asked for, light at the lower right
                    {
                        // Writing is sure to be readable on glass with its full tint. With less it is clearer, as was asked for.
                        var set = new Settings { Surface = k, Tint = Surfaces.IsGlass(k) ? 100 : 0, Gradient = g, GradientA = 0xFFFFFF, GradientB = 0xFFFF00 };
                        Surfaces.Fill(s.Canvas, body, new(k, set, SKRect.Create(Wide / 2 - w / 2, 0, w, high), r, r, true, 1, under, k == 0 ? default : SKColors.White, new(0xFF, 0xF0, 0x40)));
                        s.Flush();
                        using var map = new SKBitmap(new SKImageInfo((int)(Wide * S), (int)(High * S), SKColorType.Bgra8888)); using (var i = s.Snapshot()) i.ReadPixels(map.Info, map.GetPixels(), map.RowBytes, 0, 0);
                        // Where text can be: 12 points from the edge, or 9 in the closed notch. The average of 3 x 3 dots, without the noise.
                        float pad = high < 100 ? 9 : 14;
                        using var room = new SKPath(); room.AddRoundRect(new SKRoundRect(SKRect.Create(-w / 2 + pad, -60, w - 2 * pad, high + 60 - pad), Math.Max(0, r - pad)));
                        for (float y = pad; y < high - pad; y += 3) for (float x = -w / 2 + pad + 4; x < w / 2 - pad - 4; x += 5)
                        {
                            if (!room.Contains(x, y)) continue; // a round corner is as empty as the edge
                            int px = (int)((x + Wide / 2) * S), py = (int)(y * S); int R = 0, G = 0, B = 0;
                            for (int a = -1; a < 2; a++) for (int b = -1; b < 2; b++) { var c = map.GetPixel(px + a, py + b); R += c.Red; G += c.Green; B += c.Blue; }
                            var on = new SKColor((byte)(R / 9), (byte)(G / 9), (byte)(B / 9)); double second = Surfaces.SecondLine(k, g);
                            low = Math.Min(low, Ratio(on, second, 0)); card = Math.Min(card, Ratio(on, second, 0.09)); main = Math.Min(main, Ratio(on, 1, 0.09));
                        }
                    }
                }
                worst = Math.Min(worst, Math.Min(low, card));
                words += $"  {name} {low:0.0}/{card:0.0}/{main:0.0}";
            }
            Console.WriteLine($"  {Surfaces.Names[k],-13}{words}");
            Check($"{Surfaces.Names[k]}: at least 4.5 to 1 ({worst:0.00})", worst >= 4.5);
        }
    }

    // ---- what it costs ----

    static void Costs(SKImage wall)
    {
        double Cpu() => Process.GetCurrentProcess().TotalProcessorTime.TotalMilliseconds;
        (double Ms, double Cpu) Times(int n, Action<int> what) { for (int i = -40; i < 0; i++) what(i); var w = Stopwatch.StartNew(); double c = Cpu(); for (int i = 0; i < n; i++) what(i); return (w.Elapsed.TotalMilliseconds / n, (Cpu() - c) / n); }
        foreach (float s in new[] { 1f, 1.5f, 2 })
        {
            using var part = SKSurface.Create(new SKImageInfo((int)(536 * s), (int)(352 * s)));
            part.Canvas.DrawImage(wall, new SKRect(0, 0, 536 * 2, 352 * 2), new SKRect(0, 0, 536 * s, 352 * s), new SKSamplingOptions(SKFilterMode.Linear));
            using var picture = part.Snapshot();
            foreach (int k in new[] { 2, 3 }) { var t = Times(20, _ => new Behind(picture, s).Ready(k).Dispose()); Console.WriteLine($"{s}x  getting the picture behind ready for {Surfaces.Names[k],-12} 536 x 352: {t.Ms:0.0} ms, {t.Cpu:0.0} of a core"); }
            using var small = picture.Subset(SKRectI.Create((int)(300 * s), (int)(64 * s)))!;
            foreach (int k in new[] { 2, 3 }) { var t = Times(40, _ => new Behind(small, s).Ready(k).Dispose()); Console.WriteLine($"{s}x  the same for the closed notch, {Surfaces.Names[k],-12} 300 x 64: {t.Ms:0.00} ms, {t.Cpu:0.00} of a core"); }
            using var under = new Behind(picture, s).Ready(3).Ready(2);
            using var to = SKSurface.Create(new SKImageInfo((int)(536 * s), (int)(352 * s)));
            to.Canvas.Scale(s); to.Canvas.Translate(268, 0);
            foreach (var (name, w, h, r) in new[] { ("closed", 200f, 38f, 17f), ("open", 468f, 300f, 46f) })
            {
                using var all = new SKPath(); all.AddRoundRect(new SKRoundRect(SKRect.Create(-w / 2, 0, w, h), r));
                for (int k = 0; k < 6; k++)
                {
                    var set = new Settings();
                    void Draw(float move, bool moving) => Surfaces.Fill(to.Canvas, all, new(k, set, SKRect.Create(268 - w / 2 + move, 0, w + move / 100, h), r, r, true, 1, under, SKColors.Orange, SKColors.Purple, moving));
                    var kept = Times(100, _ => Draw(0, false)); var fresh = Times(30, i => Draw(0.01f + i * 0.1f, false)); var moves = Times(30, i => Draw(0.03f + i * 0.1f, true));
                    Console.WriteLine($"{s}x  {name,-6} {Surfaces.Names[k],-12} kept {kept.Ms:0.00} ms   new {fresh.Ms:0.0} ms ({fresh.Cpu:0.0} of a core)   while it moves {moves.Ms:0.0} ms ({moves.Cpu:0.0})");
                }
            }
        }
        using var view = Holds(View(0, wall, x => x.Open = true));
        foreach (int k in new[] { 0, 3 }) { view.View.Settings.Surface = k; Run(view.View, 1.5); using var s2 = Shot(view.View, wall); var t = Times(100, _ => view.View.Draw(s2.Canvas)); Console.WriteLine($"2x  the whole open notch, {Surfaces.Names[k]}, at rest: {t.Ms:0.0} ms, {t.Cpu:0.0} of a core"); }
    }
}
