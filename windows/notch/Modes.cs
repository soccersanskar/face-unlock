using SkiaSharp;

namespace FaceUnlock.Notch;

public enum Taping { No, Starting, On, Saving }

// What shows while the screen is being recorded.
public sealed partial class NotchView
{
    void StepTape(double dt) => _tape = Fade(_tape, Tape is Taping.On or Taping.Starting ? 1 : 0, dt, 14);

    // ---- recording ----

    public bool CanTape { get; set; }
    public Taping Tape { get; set; }
    /// <summary>When the first picture was taken.</summary>
    public DateTime TapeSince { get; set; }
    double _tape;
    double TapeSeconds => Tape == Taping.On ? Math.Max(0, Math.Floor((Clock.ToUniversalTime() - TapeSince).TotalSeconds)) : 0;
    string TapeName => Tape switch { Taping.On => "Stop " + Minutes(TapeSeconds), Taping.Starting => "Starting", Taping.Saving => "Saving", _ => "Record" };

    /// <summary>The red dot. It breathes, slowly enough not to nag.</summary>
    void TapeDot(SKCanvas g, float cx, float cy, float r, double alpha)
    {
        double breath = Calm || Tape != Taping.On && !Voicing ? 1 : 0.72 + 0.28 * Math.Cos(_time * 2.6);
        using var ink = Ink(Red, alpha * breath);
        g.DrawCircle(cx, cy, r, ink);
    }

    // ---- a picked color ----

    SKColor? _noteColor;
    /// <summary>The same as a tick, on the color itself.</summary>
    public void SayColor(string words, SKColor color) { Say(words, false, 3); if (_noteSign != Sign.None) _noteColor = color; }
}
