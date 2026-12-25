using System.Text.RegularExpressions;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>An app that can make sound, with its own share of the PC's volume.</summary>
/// <param name="Id">The program's path, so that all windows of one app count as one.</param>
public sealed record AppVolume(string Id, string Name, double Level, bool Muted, bool Playing, SKImage? Icon = null)
{
    /// <summary>
    /// The newest state in the order they're already shown in, so that nothing moves away under the pointer.
    /// On the first look, those that play right now come first.
    /// </summary>
    /// <param name="held">The one being changed at this moment. What Windows says about it is a step behind.</param>
    public static List<AppVolume> Merge(IReadOnlyList<AppVolume>? shown, IReadOnlyList<AppVolume> now, string? held)
    {
        if (shown == null) return [.. now.OrderByDescending(a => a.Playing).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
        var all = new List<AppVolume>();
        foreach (var was in shown)
            if (now.FirstOrDefault(a => a.Id == was.Id) is { } a) all.Add(a.Id == held ? a with { Level = was.Level, Muted = was.Muted } : a);
        all.AddRange(now.Where(a => shown.All(s => s.Id != a.Id)));
        return all;
    }
}

/// <summary>Text that was read from a picture, made ready to paste.</summary>
public static partial class Scan
{
    /// <summary>Chinese and Japanese are read with a space after every character, which nobody writes.</summary>
    [GeneratedRegex(@"(?<=[\u3001-\u30ff\u3400-\u9fff\uf900-\ufaff\uff00-\uffef]) (?=[\u3001-\u30ff\u3400-\u9fff\uf900-\ufaff\uff00-\uffef])")]
    private static partial Regex Loose();

    public static string Tidy(IEnumerable<string> lines) => string.Join("\n", lines.Select(l => Loose().Replace(l.Trim(), "")).Where(l => l != ""));

    /// <summary>How much a picture is enlarged before reading. Screen letters are smaller than what the reader does best.</summary>
    public static double Scale(int w, int h, int most) => Math.Min(Math.Max(w, h) < 1600 ? 2 : 1, (most - 2.0 * Edge) / Math.Max(1, Math.Max(w, h)));
    /// <summary>Room around the letters. It helps the reader, and it refuses pictures that are very small.</summary>
    public const int Edge = 24;
}

// The page with a slider for each app.
public sealed partial class NotchView
{
    /// <summary>Null until it has been read.</summary>
    public IReadOnlyList<AppVolume>? Apps { get; set; }
    const float AppH = 42, AppsTop = 50;
    const int AppRows = 5;
    static readonly SKRect AppBar = new(-22, 0, 152, 5);
    readonly Dictionary<string, double> _apps = [];

    public static double AppVolumeAt(double x) => Math.Clamp((x - AppBar.Left) / AppBar.Width, 0, 1);
    double MixerHeight => AppsTop + AppH * Math.Clamp(Apps?.Count ?? 0, 2, AppRows) + 38;

    void StepMixer(double dt)
    {
        if (Apps is not { } apps) { _apps.Clear(); return; }
        foreach (var a in apps)
        {
            double to = a.Muted ? 0 : a.Level;
            _apps[a.Id] = _page[(int)Page.Mixer] < 0.02 ? to : Fade(_apps.GetValueOrDefault(a.Id, to), to, dt, 22);
        }
        foreach (var gone in _apps.Keys.Where(k => apps.All(a => a.Id != k)).ToArray()) _apps.Remove(gone);
    }

    void Mixer(SKCanvas g, double a)
    {
        float bottom = AppsTop + AppH * Math.Clamp(Apps?.Count ?? 0, 2, AppRows), scroll = (float)_scroll[(int)Page.Mixer];
        if (Apps is not { Count: > 0 } apps)
        {
            var words = Apps == null ? "Looking for apps with sound" : "No app has any sound right now";
            Icon(g, "speaker", 0, 78, 26, White, a * 0.6);
            Turn(g, "mixer", words, a, new SKRect(L, 94, R, 122), (text, k) => Text.Draw(g, text, -Text.Width(text, 13, Semi) / 2, 112, 13, White, k * 0.75, Semi));
        }
        else
        {
            g.Save();
            g.ClipRect(new SKRect(-OpenW / 2, AppsTop - 4, OpenW / 2, bottom + 2));
            int from = _hot.Count;
            for (int n = 0; n < apps.Count; n++)
            {
                float cy = (float)Ease("app at " + apps[n].Id, AppsTop + n * AppH + AppH / 2) - scroll;
                if (cy < AppsTop - AppH / 2 || cy > bottom + AppH / 2) continue;
                int row = n;
                // Rows fade at the edges instead of being cut off.
                double seen = Ramp(cy, AppsTop - 8, AppsTop + 14) * Ramp(-cy, -bottom - 8, -bottom + 14);
                Arrive(g, Page.Mixer, n - (int)(scroll / AppH), p => AppRow(g, apps[row], row, cy, a * p * seen * Come("apps", apps[row].Id)));
            }
            for (int i = _hot.Count - 1; i >= from; i--) if (_hot[i].Area.MidY < AppsTop || _hot[i].Area.MidY > bottom) _hot.RemoveAt(i);
            g.Restore();
            Text.Draw(g, "Click a picture to mute that app.", L + 2, bottom + 21, 12, White, a * 0.5);
        }
        Quietly(g, "Done", R - 2, bottom + 21, a, Do.Back);
    }

    void AppRow(SKCanvas g, AppVolume app, int n, float cy, double a)
    {
        var icon = SKRect.Create(L, cy - 14, 28, 28);
        Push(g, icon, Do.AppMute, n);
        using (var back = Ink(White, a * 0.12 * Hover(Do.AppMute, n))) g.DrawRoundRect(SKRect.Create(icon.Left - 3, icon.Top - 3, 34, 34), 10, 10, back);
        double muted = Seen("app muted " + app.Id, app.Muted), on = a * Lerp(1, 0.35, muted);
        if (app.Icon is { } picture)
        {
            using var paint = Ink(White, on);
            g.DrawImage(picture, icon, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
        }
        else Icon(g, app.Id == "" ? "bell" : "app", icon.MidX, icon.MidY, 20, White, on * 0.85);
        if (muted > 0.01) SmallMute(g, icon.Right - 3, icon.Bottom - 3, a * muted);
        g.Restore();
        Spot(SKRect.Create(L - 4, cy - 19, 38, 38), Do.AppMute, n);

        Text.Draw(g, app.Name, L + 40, cy + 4.6f, 13, White, a * Lerp(0.6, 1, Seen("app plays " + app.Id, app.Playing && !app.Muted)), Semi, AppBar.Left - L - 52);
        var bar = SKRect.Create(AppBar.Left, cy - AppBar.Height / 2, AppBar.Width, AppBar.Height);
        Slider(g, bar, _apps.GetValueOrDefault(app.Id, app.Muted ? 0 : app.Level), a, Hover(Do.AppVolume, n) + 0.7 * Press(Do.AppVolume, n));
        Spot(new SKRect(bar.Left - 4, cy - 14, bar.Right + 4, cy + 14), Do.AppVolume, n);
        var level = app.Muted ? "Off" : $"{app.Level * 100:0}";
        Text.Draw(g, level, R - 2 - Text.Width(level, 13, Semi), cy + 4.6f, 13, White, a, Semi);
    }

    static void SmallMute(SKCanvas g, float cx, float cy, double a)
    {
        using (var back = Ink(new SKColor(60, 60, 60), a)) g.DrawCircle(cx, cy, 8, back);
        Icon(g, "muted", cx, cy, 11, White, a);
    }
}
