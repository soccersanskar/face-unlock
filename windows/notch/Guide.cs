using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What can be connected from a page of steps: Google by signing in, a calendar by its secret address, or Claude by an API key.</summary>
public enum Connects { Google, Address, Key }

/// <summary>Before a browser opens: what to do there, step by step, the same way as for Discord.</summary>
public sealed partial class NotchView
{
    public Connects Connecting { get; set; }

    public static (string Title, string[] Steps, string Note, string Button) GuideFor(Connects what) => what switch
    {
        Connects.Google => ("Connect Google Calendar", ["Your browser opens Google. Pick your account.", "If it warns: Advanced, then Go to FaceNotch.", "Tick the calendar box, then Continue."], "It only reads your events", "Open Google"),
        Connects.Address => ("Connect with a secret address", ["Google Calendar's settings open. Pick your calendar.", "Choose Integrate calendar.", "Copy Secret address in iCal format."], "The notch takes it once it's copied", "Open Google"),
        _ => ("Get a Claude API key", ["The Claude Console opens. Sign in.", "Create a key. It's paid by use, apart from a Claude plan.", "Copy it. It's kept encrypted on this PC."], "The notch takes it once it's copied", "Open Claude")
    };

    void GuidePage(SKCanvas g, double a)
    {
        var (title, steps, note, button) = GuideFor(Connecting);
        Text.Draw(g, title, L + 2, VoiceTop, 15, White, a, Semi, R - L - 4);
        for (int i = 0; i < steps.Length; i++)
        {
            float y = VoiceTop + 27 + i * 25;
            using (var back = Ink(White, a * 0.14)) g.DrawCircle(L + 10, y - 4.5f, 9.5f, back);
            var number = (i + 1).ToString();
            Text.Draw(g, number, L + 10 - Text.Width(number, 11.5f, Semi) / 2, y - 0.4f, 11.5f, White, a, Semi);
            Text.Draw(g, steps[i], L + 28, y, 13, White, a * 0.9, room: R - L - 30);
        }
        Text.Draw(g, note, L + 2, 170, 12.5f, White, a * 0.6, room: 268);
        Pill(g, SKRect.Create(R - 118, 152, 118, 28), button, a, Do.Guide, 1, strong: true);
        Quietly(g, "Cancel", L + 2 + Text.Width("Cancel", 12, Semi), (float)(Older + 208) - 16, a, Do.Guide, 0, 0.45);
    }
}
