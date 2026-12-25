// Draws the face of the sign-in screen through a whole unlock, 60 pictures a second.   dotnet run output-folder
using FaceUnlock;
using SkiaSharp;

Directory.CreateDirectory(args[0]);
(double At, string Line)[] story = [(0, "sleep"), (1, "rest"), (2, "look"), (4.5, "scan"), (8, "no\tNot recognized"), (9.6, "scan"), (10.4, "yes")];
var pill = new Pill();
using var surface = SKSurface.Create(new SKImageInfo(Pill.Width * 2, Pill.Height * 2, SKColorType.Bgra8888, SKAlphaType.Premul));
surface.Canvas.Scale(2);
int next = 0, n = 0;
var clock = System.Diagnostics.Stopwatch.StartNew();
double drawing = 0;
for (double t = 0; t < 13 && !pill.Gone; t += 1 / 60.0, n++)
{
    if (next < story.Length && t >= story[next].At) pill.Say(story[next++].Line, t);
    if (t > 12) pill.Leave();
    double before = clock.Elapsed.TotalMilliseconds;
    pill.Step(t, 1 / 60.0);
    pill.Draw(surface.Canvas, t);
    drawing += clock.Elapsed.TotalMilliseconds - before;
    if (n % 3 != 0) continue;
    using var image = surface.Snapshot();
    using var file = File.Create(Path.Combine(args[0], $"{n / 3:0000}.png"));
    image.Encode(SKEncodedImageFormat.Png, 90).SaveTo(file);
}
Console.WriteLine($"{n} pictures, {drawing / n:0.0} ms each, gone: {pill.Gone}");
return pill.Gone ? 0 : 1;
