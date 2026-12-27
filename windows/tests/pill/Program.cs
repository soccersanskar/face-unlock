// Draws the sign of the sign-in screen through a whole unlock, 60 pictures a second.   dotnet run output-folder [--calm]
// "strip" puts its stages side by side in one picture, "tile" draws the picture of the sign-in option (provider/tile.bmp),
// and "wait" measures how long the unlock waits for the sign (on Windows).
using System.Diagnostics;
using FaceUnlock;
using SkiaSharp;

if (args.Contains("--pill")) { if (args.Contains("--pause")) Thread.Sleep(400); while (Console.ReadLine() != null) { } return 0; }
if (args.Contains("wait")) return Wait();
Directory.CreateDirectory(args[0]);
if (args.Contains("tile")) { Tile(Path.Combine(args[0], "tile.bmp")); return 0; }
Motion.Reduced = args.Contains("--calm");
(double At, string Line)[] story = [(0, "sleep"), (1, "rest"), (2, "look"), (4.5, "scan"), (8, "no\tNot recognized"), (9.6, "scan"), (10.4, "yes")];
if (args.Contains("strip")) { Strip(); return 0; }
var pill = new Pill();
using var surface = SKSurface.Create(new SKImageInfo(Pill.Width * 2, Pill.Height * 2, SKColorType.Bgra8888, SKAlphaType.Premul));
surface.Canvas.Scale(2);
int next = 0, n = 0;
bool shut = true;
var clock = Stopwatch.StartNew();
double drawing = 0;
for (double t = 0; t < 13 && !pill.Gone; t += 1 / 60.0, n++)
{
    if (next < story.Length && t >= story[next].At) pill.Say(story[next++].Line, t);
    if (t > 12) pill.Leave();
    double before = clock.Elapsed.TotalMilliseconds;
    pill.Step(t, 1 / 60.0);
    pill.Draw(surface.Canvas, t);
    // About a second after it knew you, the panel is up again.
    if (t is > 11.6 and < 12) shut &= pill.Closed;
    drawing += clock.Elapsed.TotalMilliseconds - before;
    if (n % 3 != 0) continue;
    using var image = surface.Snapshot();
    using var file = File.Create(Path.Combine(args[0], $"{n / 3:0000}.png"));
    image.Encode(SKEncodedImageFormat.Png, 90).SaveTo(file);
}
Console.WriteLine($"{n} pictures, {drawing / n:0.0} ms each, gone: {pill.Gone}");
if (!shut) Console.WriteLine("FAIL: the panel is still down more than a second after it knew you");
return pill.Gone && shut ? 0 : 1;

void Strip()
{
    double[] at = Motion.Reduced
        ? [1.9, 2.04, 2.08, 2.14, 2.3, 6, 8.06, 8.16, 8.3, 8.6, 9.66, 9.72, 9.8, 10.3, 10.44, 10.48, 10.52, 10.56, 10.62, 11.4, 12.04, 12.1, 12.16, 12.2]
        : [1.9, 2.08, 2.16, 2.3, 2.6, 5, 5.4, 8.06, 8.1, 8.3, 8.8, 10.3, 10.45, 10.5, 10.58, 10.66, 10.74, 10.82, 10.9, 11.0, 11.22, 11.3, 11.4, 11.6];
    const int wide = 260, tall = 170, across = 8, k = 2;
    using var sheet = SKSurface.Create(new SKImageInfo(wide * across * k / 2, tall * 3 * k / 2));
    using var one = SKSurface.Create(new SKImageInfo(Pill.Width * k, Pill.Height * k, SKColorType.Bgra8888, SKAlphaType.Premul));
    one.Canvas.Scale(k);
    using (var back = new SKPaint { Shader = SKShader.CreateLinearGradient(new(0, 0), new(0, tall), [new(74, 96, 134), new(120, 116, 150)], SKShaderTileMode.Repeat) }) sheet.Canvas.DrawPaint(back);
    var p = new Pill(); int said = 0, i = 0;
    using var letters = new SKFont(SKTypeface.Default, 10); using var ink = new SKPaint { Color = SKColors.White.WithAlpha(190), IsAntialias = true };
    for (double t = 0; t < 13 && i < at.Length; t += 1 / 60.0)
    {
        if (said < story.Length && t >= story[said].At) p.Say(story[said++].Line, t);
        if (t > 12) p.Leave();
        p.Step(t, 1 / 60.0); p.Draw(one.Canvas, t);
        if (t < at[i]) continue;
        float x = i % across * wide, y = i / across * tall;
        using var shot = one.Snapshot();
        sheet.Canvas.DrawImage(shot, new SKRect((Pill.Width - wide) / 2f * k, 0, (Pill.Width + wide) / 2f * k, 160 * k), new SKRect(x, y, x + wide, y + 160), new SKSamplingOptions(SKCubicResampler.Mitchell));
        var (from, line) = story[said - 1];
        sheet.Canvas.DrawText(FormattableString.Invariant($"{(t > 12 ? "leaves" : line.Split('\t')[0])} {t - (t > 12 ? 12 : from):0.00} s"), x + 8, y + 164, letters, ink);
        i++;
    }
    using var all = sheet.Snapshot(); using var file = File.Create(Path.Combine(args[0], Motion.Reduced ? "strip-calm.jpg" : "strip.jpg"));
    all.Encode(SKEncodedImageFormat.Jpeg, 90).SaveTo(file);
}

/// The sign, white on black, as large as the picture allows. A bitmap file by hand, since SkiaSharp doesn't write those.
static void Tile(string path)
{
    const int size = 128;
    using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
    surface.Canvas.Clear(SKColors.Black);
    var sign = new Sign { State = SignState.Awake };
    for (int i = 0; i < 120; i++) sign.Step(1 / 60.0);
    sign.Draw(new SkiaInk(surface.Canvas), size / 2, size / 2 + 1, 1.2, 1);
    using var pixels = surface.PeekPixels();
    using var to = new BinaryWriter(File.Create(path));
    to.Write("BM"u8); to.Write(54 + size * size * 3); to.Write(0); to.Write(54);
    to.Write(40); to.Write(size); to.Write(size); to.Write((short)1); to.Write((short)24); to.Write(0); to.Write(size * size * 3); to.Write(3780); to.Write(3780); to.Write(0L);
    for (int y = size - 1; y >= 0; y--) for (int x = 0; x < size; x++) { var c = pixels.GetPixelColor(x, y); to.Write(c.Blue); to.Write(c.Green); to.Write(c.Red); }
}

/// From the moment it's you to the moment the program may end. In between stands in what the unlock does itself.
static int Wait()
{
    foreach (int work in new[] { 0, 2 })
    {
        var waits = new List<double>(); var starts = new List<double>();
        for (int i = 0; i < 12; i++)
        {
            long a = Stopwatch.GetTimestamp();
            using var link = new PillLink();
            starts.Add(Stopwatch.GetElapsedTime(a).TotalMilliseconds);
            Thread.Sleep(i % 4 == 0 ? 0 : 700); // now and then it's you before the sign is there
            long b = Stopwatch.GetTimestamp();
            link.Say("yes");
            double said = Stopwatch.GetElapsedTime(b).TotalMilliseconds;
            if (work > 0) Thread.Sleep(work);
            long c = Stopwatch.GetTimestamp();
            link.Flush();
            waits.Add(said + Stopwatch.GetElapsedTime(c).TotalMilliseconds);
        }
        Console.WriteLine($"{work} ms of other work: the unlock waits {waits.Average():0.000} ms, at most {waits.Max():0.000}; starting it takes {starts.Average():0.000} ms, at most {starts.Max():0.000}");
        if (waits.Max() > 5) return 1;
    }
    return 0;
}
