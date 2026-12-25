using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>A set of looks, pages and pop-ups for one part of the day.</summary>
public sealed class Profile
{
    /// <summary>The settings it had when it was left, by the words of their row. Empty until it has been used.</summary>
    public Dictionary<string, int> Values { get; set; } = [];
    public List<ProfileApp> Apps { get; set; } = [];

    public static readonly (string Icon, string Name)[] All = [("home", "Everyday"), ("case", "Work"), ("gamepad", "Gaming"), ("book", "School")];

    /// <summary>What a profile keeps for itself. Accounts, keys, the screen and the way back to the profiles are the same in all of them.</summary>
    public static bool Keeps(Settings.Row r) => r.Plain && r.Group is not ("AI" or "General") && r.Label is not ("Copy bar" or "Quick controls" or "Temperature");

    public static Dictionary<string, int> Take(Settings s) => Settings.Rows.Where(Keeps).ToDictionary(r => r.Label, r => r.Stored is { } own ? own[r.Get(s)] : r.Get(s));

    /// <summary>Changes only what is known here, so an older or newer file does no harm.</summary>
    public static void Put(Settings s, Dictionary<string, int> values)
    {
        foreach (var r in Settings.Rows)
        {
            if (!Keeps(r) || !values.TryGetValue(r.Label, out int v)) continue;
            if (r.Stored != null) v = Array.IndexOf(r.Stored, v);
            if (v >= 0 && v < r.Count) r.Set(s, v);
        }
    }

    /// <summary>What a profile starts with: the everyday one, with a few things changed.</summary>
    public static Dictionary<string, int> First(int which, Dictionary<string, int> everyday)
    {
        var v = new Dictionary<string, int>(everyday);
        void All(int to, params string[] rows) { foreach (var row in rows) v[row] = to; }
        if (which == 1)
        {
            All(1, "Calendar", "Note", "Timer, stopwatch and reminders", "Meetings, 10 minutes before");
            All(0, "Name of a new song", "Title of what is playing");
        }
        else if (which == 2)
        {
            (v["Left"], v["Middle"], v["Right"], v["Width"]) = ((int)Slot.Nothing, (int)Slot.Clock, (int)Slot.Battery, 0);
            All(1, "Volume");
            All(0, "Calendar", "Note", "File shelf", "Notifications of other apps", "Meetings, 10 minutes before", "Finished downloads", "Rain on its way", "Name of a new song", "Caps Lock and Num Lock");
        }
        else if (which == 3)
        {
            All(1, "Calendar", "Note", "Timer, stopwatch and reminders", "5 minute break after the timer", "Focus: no pop-ups while it runs", "Meetings, 10 minutes before");
            All(0, "Name of a new song", "Finished downloads");
        }
        return v;
    }
}

/// <param name="Exe">The program's file name, in small letters.</param>
public sealed record ProfileApp(string Exe, string Name);

/// <summary>Switches profiles along with the app in use, and back again. A choice by hand wins until another app comes in front.</summary>
public sealed class Pilot
{
    const double Settle = 1.2; // passing by an app shouldn't change anything
    string? _except;
    int _want = -1;
    double _since;

    public void ByHand(string? app) => (_except, _want) = (app, -1);

    /// <param name="app">The one in front, or null for the desktop and the like, where everything stays as it is.</param>
    /// <returns>The profile to change to, or null.</returns>
    public int? Look(Settings s, string? app, double now)
    {
        if (app == null) return null;
        if (app != _except) _except = null;
        int owner = _except != null ? -1 : s.Profiles.FindIndex(p => p.Apps.Any(a => a.Exe == app)), want = owner >= 0 ? owner : s.Chosen;
        if (want == s.Active) { _want = -1; return null; }
        if (want != _want) { (_want, _since) = (want, now); return null; }
        return now - _since >= Settle ? want : null;
    }
}

public enum Taping { No, Starting, On, Saving }

// The page with the profiles, and what shows while the screen is being recorded.
public sealed partial class NotchView
{
    /// <summary>The app that was used last, for adding it to a profile.</summary>
    public ProfileApp? InFront { get; set; }
    const float ModesTop = 50, ModeH = 48;
    static double ModesHeight => ModesTop + ModeH * Profile.All.Length + 42;
    readonly double[] _chosen = new double[Profile.All.Length];

    void StepProfiles(double dt)
    {
        for (int i = 0; i < _chosen.Length; i++) _chosen[i] = _open < 0.02 ? i == Settings.Active ? 1 : 0 : Fade(_chosen[i], i == Settings.Active ? 1 : 0, dt, 14);
        _tape = Fade(_tape, Tape is Taping.On or Taping.Starting ? 1 : 0, dt, 14);
    }

    void ProfilesPage(SKCanvas g, double a)
    {
        for (int n = 0; n < Profile.All.Length; n++)
        {
            int i = n;
            var (icon, name) = Profile.All[i];
            var at = SKRect.Create(L, ModesTop + i * ModeH, R - L, ModeH - 6);
            var apps = Settings.Profiles.ElementAtOrDefault(i)?.Apps ?? [];
            bool has = InFront is { } f && apps.Any(p => p.Exe == f.Exe);
            var button = i == 0 || InFront == null ? "" : (has ? "Remove " : "Add ") + Cut(InFront.Name);
            float bw = button == "" ? 0 : Text.Width(button, 13, Semi) + 24;
            Arrive(g, Page.Profiles, i, p =>
            {
                double x = a * p, on = _chosen[i];
                Push(g, at, Do.Profile, i);
                Tile(g, at, 14, x, 0.1 + 0.05 * Hover(Do.Profile, i));
                if (on > 0) using (var edge = Line(Accent, x * on, 1.5)) g.DrawRoundRect(new SKRoundRect(SKRect.Inflate(at, -0.75f, -0.75f), 13.2f), edge);
                Icon(g, icon, at.Left + 23, at.MidY, 20, White, x);
                float left = at.Left + 46, room = at.Right - 12 - bw - left - 8, wide = Text.Width(name, 13.5f, Semi);
                Text.Draw(g, name, left, at.MidY - 2.2f, 13.5f, White, x, Semi);
                Disc(g, left + wide + 13, at.MidY - 6.8f, 6, 1, x * on);
                var more = i == 0 ? "When no other one fits" : apps.Count == 0 ? "By hand, or add the app you're using" : "With " + string.Join(", ", apps.Select(k => k.Name));
                Text.Draw(g, more, left, at.MidY + 12.8f, 11.5f, White, x * 0.55, room: room);
                g.Restore();
            });
            Spot(at, Do.Profile, i);
            if (bw > 0) Pill(g, SKRect.Create(at.Right - 8 - bw, at.MidY - 13, bw, 26), button, a, Do.ProfileApp, i);
        }
        float below = ModesTop + ModeH * Profile.All.Length + 19;
        Text.Draw(g, "Each one remembers its own look, pages and pop-ups.", L + 2, below, 12, White, a * 0.5);
        const string done = "Done";
        float dw = Text.Width(done, 12, Semi);
        Text.Draw(g, done, R - 2 - dw, below, 12, White, a * (0.6 + 0.4 * Hover(Do.Back)), Semi);
        Spot(new SKRect(R - dw - 12, below - 15, R + 6, below + 10), Do.Back);

        static string Cut(string s) => s.Length > 14 ? s[..13].TrimEnd() + "…" : s;
    }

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
        double breath = Calm || Tape != Taping.On ? 1 : 0.72 + 0.28 * Math.Cos(_time * 2.6);
        using var ink = Ink(Red, alpha * breath);
        g.DrawCircle(cx, cy, r, ink);
    }

    // ---- a picked color ----

    SKColor? _noteColor;
    /// <summary>The same as a tick, on the color itself.</summary>
    public void SayColor(string words, SKColor color) { Say(words, false, 3); if (_noteSign != Sign.None) _noteColor = color; }
}
