using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// Keeps the closed notch calm when much is going on. The time stays in the middle unless music plays, and a side never has more than two
/// small things. What matters less waits until the notch is opened.
/// </summary>
public sealed partial class NotchView
{
    bool Few => Settings.Few;

    /// <summary>Something at the left matters more than what is usually there, such as the date.</summary>
    bool LeftTaken => Few && (MainLight || Sensed);
    /// <summary>The time and a meeting that is about to begin always stay.</summary>
    static bool CanWait(Slot s) => s is not (Slot.Clock or Slot.Both or Slot.Meeting);

    /// <summary>A place at the right that is kept empty shows the battery once it's nearly empty, because that can't wait.</summary>
    Slot AtRight => Settings.Right == Slot.Nothing && !Has(Slot.Battery) && Power is { Percent: <= 20, PluggedIn: false } ? Slot.Battery : Settings.Right;

    /// <summary>With a device beside it the battery is only its picture, unless it's nearly empty.</summary>
    bool Bare => Few && Beside != null && Power is not { Percent: <= 20, PluggedIn: false };
    /// <summary>The device is a ring that shows its battery instead of a second number.</summary>
    bool AsRing => Few;
    const double RingRoom = 28;

    /// <summary>What plays and a timer's numbers have the right to themselves, unless the device is nearly empty.</summary>
    bool DeviceWaits => Few && (Aside != Ticks.None || MusicOn) && Beside?.Battery is not <= 15;

    const double TitleSeconds = 6;
    string _titleOf = "";
    double _titleUntil = -100, _titled, _waits, _bare;
    /// <summary>Beside the light a title only shows for a moment, when the song changes.</summary>
    bool Titled => !Few || !MainLight || _time < _titleUntil;

    /// <summary>The light of Claude has a bubble of its own. Only without bubbles is it in the notch itself.</summary>
    bool MainLight => Light != null && !Apart;
    /// <summary>The cover has the left while music plays, so the dot is at the far right then.</summary>
    bool SenseAtRight => Few && RestMusic && Sensed;
    bool _senseRight;

    /// <summary>What plays has the closed notch to itself, without the time. Like the battery, that waits a moment before it comes back.</summary>
    bool Timeless => !Settings.SongClock && MusicOn;
    bool MusicOn => RestMusic || _time < _cleanUntil;
    double _timeless;

    void StepFew(double dt)
    {
        // It leaves from where it was.
        if (Sensed) _senseRight = SenseAtRight;
        _timeless = Fade(_timeless, Timeless ? 1 : 0, dt, 12);
        var song = RestMusic ? Music!.Title + "\n" + Music.Artist : "";
        if (song != "" && song != _titleOf) _titleUntil = _time + TitleSeconds;
        if (song != "") _titleOf = song;
        _titled = Fade(_titled, Titled ? 1 : 0, dt, 9);
        _waits = Fade(_waits, LeftTaken ? 1 : 0, dt, 12);
        _bare = Fade(_bare, Bare ? 1 : 0, dt, 12);
    }

    double DotRoom => MainLight ? 14 : 12;

    /// <summary>One orange dot while an app uses the microphone or the camera. It is white while only a muted microphone is in use.</summary>
    void DrawSenseDot(SKCanvas g, float cx, double alpha)
    {
        double off = InUse.Camera == null ? _micOff : 0;
        using var ink = Ink(Mix(Orange, White, off), alpha * Lerp(1, 0.5, off));
        g.DrawCircle(cx, 16, 3, ink);
    }

    // ---- the cover's color ----

    SKColor _tint = White, _tintWas = White;
    /// <summary>What moves with the music has the color of its cover, unless they chose a color themselves.</summary>
    SKColor CoverTint
    {
        get
        {
            return Mix(Mix(_tintWas, _tint, _coverIn), Accent, _own);
        }
    }

    /// <summary>The color that stands out most on a picture, light enough for a black background. White for one without colors.</summary>
    static SKColor TintOf(SKImage? art)
    {
        if (art == null) return White;
        const int n = 24, kinds = 12;
        using var small = new SKBitmap(new SKImageInfo(n, n, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var g = new SKCanvas(small)) g.DrawImage(art, new SKRect(0, 0, n, n), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        var (weight, x, y, full) = (new double[kinds], new double[kinds], new double[kinds], new double[kinds]);
        foreach (var c in small.Pixels)
        {
            c.ToHsv(out float h, out float s, out float v);
            // Dark and grey parts hardly count.
            double w = s * s * v / 1e6;
            int k = (int)(h / 360 * kinds) % kinds;
            weight[k] += w; x[k] += w * Math.Cos(h * Math.PI / 180); y[k] += w * Math.Sin(h * Math.PI / 180); full[k] += w * s;
        }
        int most = Array.IndexOf(weight, weight.Max());
        if (weight[most] < 0.02 * n * n) return White;
        double hue = (Math.Atan2(y[most], x[most]) * 180 / Math.PI + 360) % 360;
        return SKColor.FromHsv((float)hue, (float)Math.Clamp(full[most] / weight[most], 30, 62), 100);
    }
}
