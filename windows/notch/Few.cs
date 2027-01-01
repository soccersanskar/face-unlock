using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// Keeps the closed notch calm when much is going on. The time stays in the middle unless music plays, and a side never has more than two
/// small things. What matters less waits until the notch is opened.
/// </summary>
public sealed partial class NotchView
{
    bool Few => Settings.Few;

    /// <summary>The light at the left matters more than what is usually there, such as the date.</summary>
    bool LeftTaken => Few && MainLight;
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
    /// <summary>The cover has the left while music plays, so the dot is at the right then.</summary>
    bool SenseAtRight => Few && RestMusic && Sensed;
    bool _senseRight;

    /// <summary>
    /// What the three places really show. Nothing is there twice, and what is there is spread evenly: one thing sits in the middle,
    /// two at the ends. Only while something else stands at an end does everything keep the place that was chosen for it.
    /// </summary>
    (Slot Left, Slot Middle, Slot Right) Arranged
    {
        get
        {
            Slot a = Placed(Settings.Left), b = Placed(Settings.Middle), c = Placed(AtRight);
            bool both = a == Slot.Both || b == Slot.Both || c == Slot.Both;
            Slot Once(Slot s, bool before) => before || both && (s is Slot.Clock or Slot.Date) ? Slot.Nothing : s;
            (a, b, c) = (Once(a, false), Once(b, b == a), Once(c, c == a || c == b));
            if (MusicOn)
            {
                // The title has all the room up to what is left beside the bars.
                if (!Hides(b) && Hides(c)) (b, c) = (Slot.Nothing, b);
                else if (a is Slot.Clock or Slot.Both && !Hides(a) && Hides(b) && Hides(c)) (a, c) = (Slot.Nothing, a);
                return (a, b, c);
            }
            if (MainLight || Aside != Ticks.None) return (a, b, c);
            // A device beside it holds the right end. Whatever is there goes to the left end, so that no half stays empty.
            if (BesideWide > 0) return a != Slot.Nothing ? (a, b, c) : c != Slot.Nothing ? (c, b, Slot.Nothing) : (b, Slot.Nothing, Slot.Nothing);
            return (a, b, c) switch
            {
                (_, Slot.Nothing, Slot.Nothing) => (Slot.Nothing, a, Slot.Nothing),
                (Slot.Nothing, Slot.Nothing, _) => (Slot.Nothing, c, Slot.Nothing),
                (_, not Slot.Nothing, Slot.Nothing) when a != Slot.Nothing => (a, Slot.Nothing, b),
                (Slot.Nothing, not Slot.Nothing, not Slot.Nothing) => (b, Slot.Nothing, c),
                var as_ => as_
            };
        }
    }
    bool Hides(Slot s) => s == Slot.Nothing || Clean && (s is Slot.Battery or Slot.Weather) || Timeless && (s is Slot.Clock or Slot.Both);
    Slot Seen(Slot s) => Hides(s) ? Slot.Nothing : s;
    Slot ShownLeft => LeftTaken && CanWait(Arranged.Left) ? Slot.Nothing : Seen(Arranged.Left);
    Slot ShownMiddle => Seen(Arranged.Middle);
    Slot ShownRight => Seen(Arranged.Right);

    /// <summary>The dot stands right before the first thing, so with nothing at the left it goes along to the middle.</summary>
    bool SenseInMiddle => Sensed && !SenseAtRight && !MainLight && !RestMusic && ShownLeft == Slot.Nothing && (ShownMiddle != Slot.Nothing || OnlyDot);
    /// <summary>Nothing else is in the closed notch.</summary>
    bool OnlyDot => Sensed && !MusicOn && !MainLight && Aside == Ticks.None && BesideWide == 0 && Arranged is (Slot.Nothing, Slot.Nothing, Slot.Nothing);
    double _senseMiddle;

    /// <summary>What plays has the closed notch to itself, without the time. Like the battery, that waits a moment before it comes back.</summary>
    bool Timeless => !Settings.SongClock && MusicOn;
    bool MusicOn => RestMusic || _time < _cleanUntil;
    double _timeless;

    void StepFew(double dt)
    {
        // It leaves from where it was.
        if (Sensed) _senseRight = SenseAtRight;
        // It only wanders while it can be seen, and otherwise begins where it belongs.
        if (Sensed) _senseMiddle = _sense < 0.5 ? SenseInMiddle ? 1 : 0 : Fade(_senseMiddle, SenseInMiddle ? 1 : 0, dt, 12);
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
    static SKColor TintOf(SKImage? art, double strongest = 62)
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
        return SKColor.FromHsv((float)hue, (float)Math.Clamp(full[most] / weight[most], 30, strongest), 100);
    }
}
