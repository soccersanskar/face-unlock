using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The first time: it introduces itself, a look and what's inside are picked on two pages, and then it asks for each permission that needs, one on a screen.</summary>
public sealed partial class NotchView
{
    /// <summary>The two pages. The screens for the permissions come after them.</summary>
    public const int LookStep = 1, InsideStep = 2;
    /// <summary>What Do.Welcome stands for when the whole setup isn't wanted.</summary>
    public const int NotNow = 99;
    /// <summary>The version of the introduction. When it goes up, everyone sees it once more.</summary>
    public const int SetupVersion = 3;
    public int WelcomeStep { get => _welcomeStep; set { _welcomeStep = value; SetupTrouble = ""; } }
    int _welcomeStep;
    double _welcomeAt, _step;
    /// <summary>The permissions that have a screen of their own, as they were when the second page was left. So none leaves once it's given.</summary>
    public IReadOnlyList<string> SetupAsks { get; set; } = [];
    public int LastStep => InsideStep + SetupAsks.Count;
    /// <summary>Something that didn't work, said in place of the explanation.</summary>
    public string SetupTrouble { get; set; } = "";

    /// <summary>What was chosen needs one of these, and it isn't given yet.</summary>
    public IReadOnlyList<string> ChosenAsks() => [.. Permits.Where(p => p.State != Grant.Given && p.Key switch
    {
        // Only the edition with face unlock has this row, and face unlock is why someone has that one.
        Permissions.Camera => true,
        Permissions.Notifications => Settings.Alerts,
        Permissions.Location => Settings.HomeWeather && Settings.Town.Trim() == "",
        Permissions.Calendar => Settings.Calendar && Settings.Agenda == "",
        _ => false
    }).Select(p => p.Key)];

    const float AskRow = 16;
    /// <summary>Signing in with Google, step by step.</summary>
    public static readonly string[] CalendarSteps = ["1.  Press Sign in. Your browser opens Google.", "2.  Pick your account. If it warns: Advanced, Go to FaceNotch.", "3.  Tick the calendar box, then Continue.", "It only reads your events. The sign-in stays on this PC. Optional."];
    static List<string> AskLines(Permission p) => p.Key == Permissions.Calendar ? [.. CalendarSteps] : p.Detail == "" ? [] : Text.Wrap(p.Detail, 12, R - L - 8, 6);
    /// <summary>How much lower a permission's screen ends for its explanation. The same for all of them, so the panel doesn't jump.</summary>
    float AskDown => SetupAsks.Count == 0 ? 0 : Permits.Where(p => SetupAsks.Contains(p.Key)).Select(p => AskLines(p).Count * AskRow + 6).DefaultIfEmpty(0).Max();

    static readonly (string Icon, string Name)[] Parts = [("music", "Music"), ("find", "Search"), ("calendar", "Meetings"), ("bell", "Alerts"), Edition.OffersAi ? ("spark", "AI") : ("timer", "Timer"), ("quick", "Controls")];

    // The row in the settings, and a short name for it.
    static readonly (string Row, string Name)[] Inside =
    [
        ("Music", "Music"), ("Lyrics while a song plays", "Lyrics"), ("Search for apps and files", "Search"), ("Copy bar", "Copy bar"), ("File shelf", "File shelf"), ("Timer, stopwatch and reminders", "Timer"), ("Focus: no pop-ups while it runs", "Focus mode"), ("Calendar", "Calendar"),
        ("Note", "Note"), ("Quick controls", "Quick controls"), ("Weather on the home page", "Weather"), ("Notifications of other apps", "Notifications"),
        .. Edition.OffersAi ? [("Claude Code", "Claude Code"), ("Codex", "Codex")] : Array.Empty<(string, string)>()
    ];

    /// <summary>Where the things on the second page go, in as many lines as they need.</summary>
    static IEnumerable<(string Row, string Name, SKRect At)> Chips()
    {
        float x = L, y = 84;
        foreach (var (row, name) in Inside)
        {
            float w = Text.Width(name, 13, Semi) + 26;
            if (x + w > R + 2) { x = L; y += 38; }
            yield return (row, name, SKRect.Create(x, y, w, 30));
            x += w + 7;
        }
    }

    /// <summary>How much lower the second page ends, when they take more than three lines.</summary>
    static float InsideMore => Math.Max(0, Chips().Last().At.Bottom - 190);

    void Greet(SKCanvas g, double a)
    {
        double t = Calm ? 9 : _time - _welcomeAt;
        var area = new SKRect(-OpenW / 2 - 10, 0, OpenW / 2 + 10, 270 + PeekRoom);
        for (int i = 0; i <= LastStep; i++)
        {
            double away = _step - i, seen = Ramp(1 - Math.Abs(away), 0.45, 1);
            if (seen < 0.01) continue;
            int step = i, first = _hot.Count;
            // A short blur and slide. With reduced motion one only fades into the other.
            if (Calm) Step(step, a * seen); else Soft(g, seen, away > 0 ? -30 : 30, 0, area, () => Step(step, a * seen));
            if (i != WelcomeStep) _hot.RemoveRange(first, _hot.Count - first);
        }

        void Step(int step, double b)
        {
            if (step == 0) { Hello(b); return; }
            if (step > InsideStep) { Ask(step, b); return; }
            var (title, more) = step == LookStep ? ("Pick a look", "This is how it will look. There is more in Settings.") : ("Pick what you want inside", "Tap what you'd like to have.");
            Text.Draw(g, title, L + 3, 45, 20, White, b, Semi);
            Turn(g, "setup " + step, SetupTrouble != "" ? SetupTrouble : more, b, new SKRect(L, 50, R + 20, 76), (words, x) => Text.Draw(g, words, L + 4, 66, 12.5f, words == SetupTrouble ? Red : White, x * (words == SetupTrouble ? 1 : 0.55), room: R - L));
            // The first shows right away what changes. The second is as long as its things need.
            float down = step == LookStep ? PeekRoom : InsideMore;
            if (step == LookStep)
            {
                DrawPeek(g, 76, b);
                string[] labels = ["Font", "Color", "Shape"];
                for (int i = 0; i < labels.Length; i++) Option(g, Settings.Find(labels[i]), 98 + down + i * RowH, b);
            }
            else
            {
                // So it's known by the last of these whether anything is to be asked.
                Permissions.Want();
                foreach (var (row, name, at) in Chips()) { int i = Settings.Find(row); Chip(at, i, Settings.Rows[i].Get(Settings), name); }
            }
            Pill(g, SKRect.Create(L, 206 + down, 92, 34), "Back", b, Do.Welcome, step - 1);
            Pill(g, SKRect.Create(R - 128, 206 + down, 128, 34), step == InsideStep && ChosenAsks().Count == 0 ? "Start using it" : "Next", b, Do.Welcome, step + 1, strong: true);
            Dots(0, InsideStep, 223 + down, b);

            void Chip(SKRect at, int i, int now, string name)
            {
                double on = Spring("switch " + i, now, Pilled).X;
                var hot = new Hot(Do.Setting, i * 10 + 1 - now);
                Push(g, at, hot.What, hot.Which);
                Tile(g, at, 15, b, 0.1 + 0.08 * Hover(hot.What, hot.Which));
                using (var back = Ink(White, b * on)) g.DrawRoundRect(at, 15, 15, back);
                byte shade = (byte)(255 * (1 - on));
                Text.Draw(g, name, at.MidX - Text.Width(name, 13, Semi) / 2, at.MidY + 4.6f, 13, new SKColor(shade, shade, shade), b * Lerp(0.75 + 0.25 * Hover(hot.What, hot.Which), 1, on), Semi);
                g.Restore();
                Spot(at, hot.What, hot.Which);
            }
        }

        // One permission: what it is, one line, one button, and Back beside it.
        void Ask(int step, double b)
        {
            Permissions.Want();
            string key = SetupAsks[step - InsideStep - 1];
            int i = 0;
            while (i < Permits.Count && Permits[i].Key != key) i++;
            if (i == Permits.Count) return;
            var p = Permits[i];
            float down = AskDown;
            var box = SKRect.Create(-24, 58, 48, 48);
            using (var tile = new SKPaint { IsAntialias = true, Shader = Slant(box, new(0xFF000000 | p.From), new(0xFF000000 | p.To), b) }) g.DrawRoundRect(box, 14, 14, tile);
            // The camera is for face unlock, which has the lock as its picture.
            Icon(g, p.Key == Permissions.Camera ? "lock" : p.Icon, box.MidX, box.MidY, 25, White, b);
            Text.Draw(g, p.Name, -Text.Width(p.Name, 20, Semi) / 2, 135, 20, White, b, Semi);
            bool given = p.State == Grant.Given, off = p.State == Grant.Refused, asks = p.State == Grant.Asking;
            var line = SetupTrouble != "" ? SetupTrouble : off ? p.Said != "" ? p.Said : Permissions.SwitchedOff : asks ? p.Said != "" ? p.Said : "Windows is asking" : given ? p.Done : p.For;
            Turn(g, "setup " + step, line, b, new SKRect(L, 142, R, 168), (words, x) =>
                Text.Draw(g, words, -Math.Min(Text.Width(words, 12.5f, SKFontStyleWeight.Normal), R - L) / 2, 158, 12.5f, words == SetupTrouble ? Red : White, x * (words == SetupTrouble ? 1 : 0.6), room: R - L));
            // What stays, what can be left out and what will pop up, or for the calendar how to connect it.
            var more = AskLines(p);
            for (int n = 0; n < more.Count; n++) Text.Draw(g, more[n], L + 4, 182 + n * AskRow, 12, White, b * (p.Key == Permissions.Calendar ? 0.85 : 0.55), room: R - L);
            Pill(g, SKRect.Create(-134, 180 + down, 128, 36), "Back", b, Do.Welcome, step - 1);
            var main = SKRect.Create(6, 180 + down, 128, 36);
            if (given) Pill(g, main, step == LastStep ? "Start using it" : "Next", b, Do.Welcome, step + 1, strong: true);
            else
            {
                Pill(g, main, asks ? p.Optional ? "Cancel" : "Waiting" : off ? p.Again : p.Button, b, Do.Permit, i, strong: !asks);
                // Nobody is held here by a no.
                Quietly(g, "Not now", R - 2, 45, b, Do.Welcome, step + 1);
            }
            if (SetupAsks.Count > 1) Dots(InsideStep, SetupAsks.Count, 236 + down, b);
        }

        // One for each of the pages, or for each of the screens. The one that's there is bright.
        void Dots(int before, int many, float y, double b)
        {
            double now = _step - before;
            for (int i = 1; i <= many; i++) using (var dot = Ink(White, b * Lerp(0.25, 1, Math.Clamp(1 - Math.Abs(now - i), 0, 1)))) g.DrawCircle((i - (many + 1) / 2f) * 13, y, 3, dot);
        }

        void Hello(double b)
        {
            // The parts pop in one after the other.
            for (int i = 0; i < Parts.Length; i++)
            {
                double at = (t - 0.35 - i * 0.075) * 9;
                if (at <= 0) continue;
                float pop = (float)(1 - Math.Exp(-at * 0.9) * Math.Cos(at * 1.15)), x = -165 + i * 66;
                double seen = b * Ramp(at, 0, 1.6);
                g.Save();
                g.Scale(pop, pop, x, 52);
                using (var back = Ink(White, seen * 0.13)) g.DrawRoundRect(SKRect.Create(x - 23, 29, 46, 46), 15, 15, back);
                Icon(g, Parts[i].Icon, x, 52, 23, White, seen);
                g.Restore();
                Text.Draw(g, Parts[i].Name, x - Text.Width(Parts[i].Name, 11.5f, SKFontStyleWeight.Normal) / 2, 92, 11.5f, White, b * 0.55 * Ramp(at, 2, 5));
            }
            var title = Settings.Welcomed ? "Your notch can do more now" : "Meet your notch";
            Rise(1.0, 14, () => Text.Draw(g, title, -Text.Width(title, 25, Semi) / 2, 135, 25, White, b, Semi));
            const string more = "Choose what you want from it. It takes a minute.";
            Rise(1.15, 10, () => Text.Draw(g, more, -Text.Width(more, 13.5f, SKFontStyleWeight.Normal) / 2, 158, 13.5f, White, b * 0.6));
            Rise(1.35, 8, () =>
            {
                Pill(g, SKRect.Create(-134, 181, 128, 36), "Set it up", b, Do.Welcome, 1, strong: true);
                Pill(g, SKRect.Create(6, 181, 128, 36), "Not now", b, Do.Welcome, NotNow);
            });
        }

        void Rise(double from, float by, Action draw)
        {
            double p = 1 - Math.Pow(1 - Ramp(t, from, from + 0.55), 3);
            Soft(g, p, 0, by, area, draw);
        }
    }
}
