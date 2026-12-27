using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Where a spoken command stands.</summary>
public enum Talking { Listening, Done, Failed }

/// <summary>What the notch shows about a spoken command.</summary>
/// <param name="Heard">The words as the recognizer has them so far.</param>
/// <param name="Title">What was done, or why it couldn't be.</param>
/// <param name="Lines">More to read, such as the next meetings.</param>
/// <param name="Button">A way on from here, and where it leads.</param>
public sealed record TalkNow(Talking State, string Heard = "", string Title = "", string Button = "", string Opens = "")
{
    public IReadOnlyList<string> Lines { get; init; } = [];
    /// <summary>Listening is about to start: the microphone isn't open yet.</summary>
    public bool Waking { get; init; }
}

/// <summary>The page while a voice command is heard and answered, and the microphone beside the settings that starts one.</summary>
public sealed partial class NotchView
{
    /// <summary>What the microphone button does.</summary>
    public const int TalkToggle = 0, TalkOpens = 1;
    public TalkNow Talk { get; set; } = new(Talking.Listening);
    /// <summary>How loud it is at the microphone, from 0 to 1.</summary>
    public double TalkLevel { get; set; }
    double _talkLevel;

    /// <summary>The words for the shortcut, or nothing while it's off.</summary>
    string TalkHint => Settings.TalkKey is >= 0 and < 3 ? Settings.TalkKeys[Settings.TalkKey] : "";

    /// <summary>Whether that page is there, as the settings have it.</summary>
    public bool HasPage(Page p) => Has(p);

    const float TalkButtonWide = 30;
    double TalkX => R - 39.5 - GearRoom;
    /// <summary>Where the microphone is, for the tests.</summary>
    public double TalkAt => TalkX;

    public bool Listening => Open && Page == Page.Talk && Talk.State == Talking.Listening;
    void StepTalk(double dt)
    {
        _talkLevel = Listening ? Fade(_talkLevel, Math.Clamp(TalkLevel, 0, 1), dt, TalkLevel > _talkLevel ? 22 : 8) : 0;
    }

    void TalkButton(SKCanvas g, double a)
    {
        a *= Seen("talk there", Settings.Commands) * Clear(TalkX - 14);
        if (a < 0.01) return;
        float x = (float)Ease("talk at", TalkX, 14), y = TabY;
        double hover = Hover(Do.Talk, TalkToggle), here = Seen("talk here", Page == Page.Talk);
        PushSmall(g, x, y, Do.Talk, TalkToggle);
        using (var back = Ink(White, a * Math.Max(0.09 * hover, 0.14 * here))) g.DrawCircle(x, y, 14, back);
        Icon(g, "mic", x, y, 17, White, a * Lerp(0.66 + 0.34 * hover, 1, here));
        g.Restore();
        if (Page != Page.Welcome && Settings.Commands) Spot(SKRect.Create(x - 15, 4, 30, 44), Do.Talk, TalkToggle);
    }

    const float TalkWords = L + 76, LineApart = 21;
    List<string> TalkTitle => Talk.State == Talking.Listening ? [Talk.Waking ? "One moment…" : "Listening…"] : Text.Wrap(Talk.Title, 16, R - TalkWords - 6, 3);
    double TalkHeight => PageTop + 34 + TalkTitle.Count * 22 + 22 + (Talk.Lines.Count > 0 ? 10 + Math.Min(Talk.Lines.Count, 5) * LineApart : 0) + 46;

    void TalkPage(SKCanvas g, double a)
    {
        var now = Talk;
        const float cx = L + 32, cy = PageTop + 34;
        bool listens = now.State == Talking.Listening, bad = now.State == Talking.Failed;
        if (listens)
        {
            // Rings that grow with the voice, and breathe a little while it's quiet.
            float loud = (float)_talkLevel, breathe = Calm ? 0.5f : (float)(0.5 + 0.5 * Math.Sin(_time * 3));
            using (var far = Ink(Accent, a * (0.10 + 0.10 * loud))) g.DrawCircle(cx, cy, 27 + 13 * loud + 2 * breathe, far);
            using (var near = Ink(Accent, a * (0.22 + 0.2 * loud))) g.DrawCircle(cx, cy, 25 + 6 * loud, near);
            using (var disc = Ink(Accent, a)) g.DrawCircle(cx, cy, 23, disc);
            Icon(g, "mic", cx, cy, 25, Accent.Red * 0.3 + Accent.Green * 0.59 + Accent.Blue * 0.11 > 150 ? SKColors.Black : White, a);
        }
        else
        {
            using (var disc = Ink(bad ? Red : White, a * (bad ? 0.2 : 0.14))) g.DrawCircle(cx, cy, 23, disc);
            Icon(g, bad ? "x" : "tick", cx, cy, 24, bad ? Red : White, a);
        }

        float y = PageTop + 29;
        var title = TalkTitle;
        for (int i = 0; i < title.Count; i++)
            Turn(g, "talk title " + i, title[i], a, new SKRect(TalkWords - 4, y + i * 22 - 18, R, y + i * 22 + 8), (words, k) => Text.Draw(g, words, TalkWords, y + i * 22, 16, White, k, Semi, R - TalkWords));
        y += title.Count * 22;
        // What was heard, or how to start.
        var under = listens ? now.Heard == "" ? "Say a command, like “play my music”" : "“" + now.Heard + "”" : now.Heard == "" ? "" : "You said “" + now.Heard + "”";
        Turn(g, "talk heard", under, a, new SKRect(TalkWords - 4, y - 14, R, y + 8), (words, k) => Text.Draw(g, words, TalkWords, y + 1, 13, White, k * (listens && now.Heard != "" ? 0.95 : 0.55), room: R - TalkWords));
        y += 22;
        if (now.Lines.Count > 0)
        {
            y += 10;
            int many = Math.Min(now.Lines.Count, 5);
            var card = SKRect.Create(TalkWords - 10, y - 17, R - TalkWords + 10, many * LineApart + 8);
            Tile(g, card, 12, a, 0.08);
            for (int i = 0; i < many; i++) Text.Draw(g, now.Lines[i], TalkWords, y + i * LineApart + 1, 13, White, a * 0.92, room: R - TalkWords - 10);
        }

        float below = (float)TalkHeight - 42;
        var word = listens ? "Cancel" : "Say another";
        float wide = Text.Width(word, 13, Semi) + 32;
        Pill(g, SKRect.Create(R - wide, below, wide, 30), word, a, Do.Talk, TalkToggle, strong: !listens && now.Button == "");
        if (!listens && now.Button != "")
        {
            float w = Text.Width(now.Button, 13, Semi) + 32;
            Pill(g, SKRect.Create(R - wide - 8 - w, below, w, 30), now.Button, a, Do.Talk, TalkOpens, strong: true);
        }
        if (TalkHint != "") Text.Draw(g, listens ? "Esc stops" : TalkHint, L + 2, below + 20, 11.5f, White, a * 0.4);
    }
}
