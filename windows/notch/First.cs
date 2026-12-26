using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The first picture after signing in. .NET takes a while then, because everything starts at once. So the closed notch is
/// kept as a small file that the starter (starter/start.c) can show at once: a picture for each of the next days,
/// without the time, and the numbers to write the time with.
/// </summary>
public sealed partial class NotchView
{
    /// <summary>Leaves out what the starter can't know.</summary>
    bool _forStarter;
    /// <summary>Where the time goes: its left end, its middle or its right end.</summary>
    (int Way, float X) _clockAt = (1, 0);

    const int Days = 8;

    /// <summary>Goes straight to where everything is heading, for taking over from the starter's picture.</summary>
    public void Settle() { for (int i = 0; i < 180; i++) Move(1 / 60.0); }

    /// <param name="middle">Where the middle of the notch is on the desktop, in dots.</param>
    public static byte[] ForStarter(Settings settings, Power power, DateTime now, (int Left, int Top, int Right, int Bottom) screen, double middle, double scale)
    {
        using var kept = new MemoryStream();
        using var w = new BinaryWriter(kept);
        w.Write(0x31464E46); // "FNF1"
        foreach (int n in new[] { screen.Left, screen.Top, screen.Right, screen.Bottom, (int)Math.Round(scale * 96) }) w.Write(n);

        var view = new NotchView { Settings = settings, Power = power, Clock = now, _forStarter = true };
        view.Settle();
        w.Write((Times.Short.StartsWith('H') ? 1 : 0) | (settings.Seconds == 2 ? 2 : 0));

        // Ten numbers and what stands between them, each in a cell of the same size.
        var weight = view.ClockWeight(13);
        string[] signs = [.. Enumerable.Range(0, 10).Select(i => i.ToString(CultureInfo.InvariantCulture)), CultureInfo.CurrentCulture.DateTimeFormat.TimeSeparator];
        var wide = signs.Select(s => (float)(Text.Width(s, 13, weight, view.ClockFont) * scale)).ToArray();
        int pad = (int)Math.Ceiling(3 * scale), cell = (int)Math.Ceiling(wide.Max()) + 2 * pad, top = (int)Math.Floor(6 * scale), high = (int)Math.Ceiling(20 * scale);
        foreach (int n in new[] { cell, high, pad, top }) w.Write(n);
        foreach (float x in wide) w.Write(x);
        foreach (var sign in signs)
            Dots(w, cell, high, g => { g.Translate(pad, -top); g.Scale((float)scale); Text.Draw(g, sign, 0, 20.6f, 13, view.ClockColour, 1, weight, family: view.ClockFont); });

        // The last one has no date, for whoever comes back after more than a week.
        w.Write(Days + 1);
        for (int i = 0; i <= Days; i++)
        {
            if (i < Days) { view.Clock = now.Date.AddDays(i).Add(now.TimeOfDay); view.Settle(); }
            var (vw, vh) = view.Extent;
            int half = (int)Math.Ceiling(vw * scale / 2), ph = Math.Max(1, (int)Math.Ceiling(vh * scale));
            using var ink = new MemoryStream(); using var p = new BinaryWriter(ink);
            Dots(p, half * 2, ph, g => { g.Translate(half, 0); g.Scale((float)scale); view.Draw(g); });
            var at = view.Clock;
            foreach (int n in new[] { i < Days ? at.Year * 10000 + at.Month * 100 + at.Day : 0, half * 2, ph, (int)Math.Floor(middle) - half, view._timeless > 0.5 || view.Placeless ? -1 : view._clockAt.Way }) w.Write(n);
            w.Write((float)(half + view._clockAt.X * scale));
            w.Write(ink.ToArray());
        }
        w.Flush();
        return kept.ToArray();

        static void Dots(BinaryWriter w, int wide, int high, Action<SKCanvas> draw)
        {
            using var map = new SKBitmap(new SKImageInfo(wide, high, SKColorType.Bgra8888, SKAlphaType.Premul));
            using (var g = new SKCanvas(map)) { g.Clear(SKColors.Transparent); draw(g); }
            w.Write(map.GetPixelSpan());
        }
    }

    /// <summary>They took the time out of the closed notch.</summary>
    bool Placeless => !Has(Slot.Clock) && !Has(Slot.Both);
}
