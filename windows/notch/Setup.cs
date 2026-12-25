using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The first time: it introduces itself, and then everything can be chosen in six short steps.</summary>
public sealed partial class NotchView
{
    public const int LastStep = 6;
    /// <summary>The version of the introduction. When it goes up, everyone sees it once more.</summary>
    public const int SetupVersion = 3;
    public int WelcomeStep { get => _welcomeStep; set { _welcomeStep = value; SetupTrouble = ""; } }
    int _welcomeStep;
    double _welcomeAt, _step;
    /// <summary>Something that didn't work, said in place of the explanation.</summary>
    public string SetupTrouble { get; set; } = "";

    static readonly (string Icon, string Name)[] Parts = [("home", "Music"), ("find", "Search"), ("calendar", "Meetings"), ("bell", "Alerts"), Edition.OffersAi ? ("spark", "AI") : ("timer", "Timer"), ("quick", "Controls")];

    // The row in the settings, and a short name for it.
    static readonly (string Row, string Name)[] Inside =
    [
        ("Music", "Music"), ("Lyrics while a song plays", "Lyrics"), ("Search for apps and files", "Search"), ("Copy bar", "Copy bar"), ("File shelf", "File shelf"), ("Timer, stopwatch and reminders", "Timer"), ("Focus: no pop-ups while it runs", "Focus mode"), ("Calendar", "Calendar"),
        ("Note", "Note"), ("Quick controls", "Quick controls"), ("Weather on the home page", "Weather"),
        .. Edition.OffersAi ? [("Claude Code", "Claude Code"), ("Codex", "Codex")] : Array.Empty<(string, string)>()
    ];
    static readonly (string Row, string Name)[] Told =
    [
        ("Volume", "Volume"), ("Name of a new song", "New song"), ("Bluetooth devices", "Bluetooth"), ("Mic and camera in use", "Mic and camera"), ("Notifications of other apps", "Notifications"),
        ("Meetings, 10 minutes before", "Meetings"), ("Finished downloads", "Downloads"), ("Rain on its way", "Rain"), ("Caps Lock and Num Lock", "Caps Lock"),
        .. Edition.Face ? [("Face unlock animation", "Face unlock")] : Array.Empty<(string, string)>()
    ];

    void Greet(SKCanvas g, double a)
    {
        double t = Calm ? 9 : _time - _welcomeAt;
        var area = new SKRect(-OpenW / 2 - 10, 0, OpenW / 2 + 10, 270 + PeekRoom);
        for (int i = 0; i <= LastStep; i++)
        {
            double away = _step - i, seen = Ramp(1 - Math.Abs(away), 0.45, 1);
            if (seen < 0.01) continue;
            int step = i, first = _hot.Count;
            Soft(g, seen, away > 0 ? -30 : 30, 0, area, () => Step(step, a * seen));
            if (i != WelcomeStep) _hot.RemoveRange(first, _hot.Count - first);
        }

        void Step(int step, double b)
        {
            if (step == 0) { Hello(b); return; }
            var (title, more) = step switch
            {
                1 => ("Make it yours", "This is how it will look. There is more in its settings."),
                2 => ("When it's closed", "What you see at a glance, from left to right."),
                3 => ("What's inside", "Tap what you'd like to have."),
                4 => ("What it tells you", Settings.Alerts ? "To hide Windows' own pop-ups, turn on Do not disturb." : "Small pop-ups that leave by themselves."),
                5 => ("Weather and meetings", "Optional, and online. Find me can use your internet address."),
                _ when !Edition.OffersAi => ("Always there, up to date", "It looks for new versions, and asks before it installs one."),
                _ => ("Ask Claude, stay up to date", "Asking is optional. It's paid per question, apart from a Claude plan.")
            };
            Text.Draw(g, title, L + 3, 45, 20, White, b, Semi);
            Turn(g, "setup " + step, SetupTrouble != "" ? SetupTrouble : more, b, new SKRect(L, 50, R + 20, 76), (words, x) => Text.Draw(g, words, L + 4, 66, 12.5f, words == SetupTrouble ? Red : White, x * (words == SetupTrouble ? 1 : 0.55), room: R - L));
            // The first two show right away what changes.
            float down = step <= 2 ? PeekRoom : 0;
            if (step <= 2) DrawPeek(g, 76, b);
            if (step == 1) Rows("Font", "Color", "Shape");
            else if (step == 2) Rows("Left", "Middle", "Right");
            else if (step == 3) Chips(Inside);
            else if (step == 4)
            {
                Chips(Told);
                if (Settings.Alerts) Little("Open Windows settings", 66 - 21, Do.Help, 1);
            }
            else if (step == 5)
            {
                Rows("Weather for", "Google Calendar");
                Text.Draw(g, "In Google Calendar: Settings, your calendar, Integrate calendar.", L + 4, 170, 12, White, b * 0.55);
                Text.Draw(g, "There, copy the \"Secret address in iCal format\".", L + 4, 187, 12, White, b * 0.55);
                Little("Open it", 187, Do.Help, 0);
            }
            else if (!Edition.OffersAi) Rows("Look for new versions", "Start with Windows", "Icon by the clock");
            else
            {
                Rows("Claude API key", "Look for new versions");
                Text.Draw(g, "Make a key on the Claude Console, copy it, and paste it here.", L + 4, 170, 12, White, b * 0.55);
                Text.Draw(g, "It stays on this PC, encrypted.", L + 4, 187, 12, White, b * 0.55);
                Little("Open it", 187, Do.Help, 2);
            }
            Pill(g, SKRect.Create(L, 206 + down, 92, 34), "Back", b, Do.Welcome, step - 1);
            Pill(g, SKRect.Create(R - 128, 206 + down, 128, 34), step == LastStep ? "Start using it" : "Next", b, Do.Welcome, step + 1, strong: true);
            for (int i = 1; i <= LastStep; i++) using (var dot = Ink(White, b * Lerp(0.25, 1, Math.Clamp(1 - Math.Abs(_step - i), 0, 1)))) g.DrawCircle(-18 + (i - 3.5f) * 13, 223 + down, 3, dot);

            void Rows(params string[] labels) { for (int i = 0; i < labels.Length; i++) Option(g, Settings.Find(labels[i]), 98 + down + i * RowH, b); }
            void Little(string text, float baseline, Do what, int which)
            {
                float w = Text.Width(text, 12, Semi);
                Text.Draw(g, text, R - 2 - w, baseline, 12, White, b * (0.7 + 0.3 * Hover(what, which)), Semi);
                Spot(new SKRect(R - w - 10, baseline - 16, R + 6, baseline + 9), what, which);
            }
            void Chips((string Row, string Name)[] all)
            {
                float x = L, y = 84;
                foreach (var (row, name) in all)
                {
                    int i = Settings.Find(row), now = Settings.Rows[i].Get(Settings);
                    float w = Text.Width(name, 13, Semi) + 26;
                    if (x + w > R + 2) { x = L; y += 38; }
                    Chip(SKRect.Create(x, y, w, 30), i, now, name);
                    x += w + 7;
                }
            }
            void Chip(SKRect at, int i, int now, string name)
            {
                double on = _switch[i] = Fade(_switch.GetValueOrDefault(i, now), now, _dt, 16);
                var hot = new Hot(Do.Setting, i * 10 + 1 - now);
                Push(g, at, hot.What, hot.Which);
                Tile(g, at, 15, b, 0.1 + 0.08 * Hover(hot.What, hot.Which));
                using (var back = Ink(White, b * on)) g.DrawRoundRect(at, 15, 15, back);
                byte shade = (byte)(255 * (1 - on));
                Text.Draw(g, name, at.MidX - Text.Width(name, 13, Semi) / 2, at.MidY + 4.6f, 13, new SKColor(shade, shade, shade), b * (now == 1 ? 1 : 0.75), Semi);
                g.Restore();
                Spot(at, hot.What, hot.Which);
            }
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
                Pill(g, SKRect.Create(6, 181, 128, 36), "Not now", b, Do.Welcome, LastStep + 1);
            });
        }

        void Rise(double from, float by, Action draw)
        {
            double p = 1 - Math.Pow(1 - Ramp(t, from, from + 0.55), 3);
            Soft(g, p, 0, by, area, draw);
        }
    }
}
