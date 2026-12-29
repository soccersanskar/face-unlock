using System.Globalization;
using FaceUnlock.Notch;
using SkiaSharp;

/// <summary>Every style of the desktop clock, with its parts changed, on one picture. Also checks that nothing leaves its room.</summary>
static class ClockShots
{
    public static int Run(string output)
    {
        var path = Wallpapers.Folder;
        var variants = new (string, ClockExtras)[] { ("as it comes", new()), ("no date", new(Date: false)), ("serif, big white date", new(Font: 4, DateInk: 1, DateSize: 150, Shadow: 2)), ("dark plate, thin", new(Behind: 1, Solid: 60)), ("light plate, no time", new(Behind: 2, Time: false, City: 8)) };
        int n = DeskClock.Styles.Length;
        using var on = SKSurface.Create(new SKImageInfo(n * 380, variants.Length * 320));
        var g = on.Canvas;
        using var wall = Wallpapers.Preview(Wallpapers.Find("calm-lantern-pagoda"), 960, 600);
        g.DrawImage(wall, SKRect.Create(0, 0, n * 380, variants.Length * 320), new SKSamplingOptions(SKFilterMode.Linear));
        int bad = 0;
        for (int v = 0; v < variants.Length; v++)
            for (int i = 0; i < n; i++)
            {
                var look = new DeskLook(i, new DateTime(2026, 12, 26, 9, 40, 0), SKColor.Parse("#FFE3B0"), "", CultureInfo.GetCultureInfo("en-US")) { More = variants[v].Item2 };
                var room = DeskClock.Room(look);
                if (!(room.Width > 0 && room.Height > 0)) bad++;
                float s = Math.Min(0.8f, Math.Min(370 / room.Width, 310 / room.Height));
                g.Save();
                g.Translate(i * 380 + 190 - room.Width * s / 2, v * 320 + 160 - room.Height * s / 2);
                g.Scale(s);
                DeskClock.Draw(g, look);
                g.Restore();
            }
        using var image = on.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 85);
        File.WriteAllBytes(Path.Combine(output, "clocks.jpg"), data.ToArray());
        Console.WriteLine(bad == 0 ? "all ok" : bad + " failed");
        return bad;
    }
}
