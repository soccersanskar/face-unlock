using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Pages with parts, so that none of them is ever crowded: a switch at the top, and one part at a time below it.</summary>
public sealed partial class NotchView
{
    /// <summary>One capsule that glides to the chosen part.</summary>
    /// <param name="at">Where it is on its way, counted in parts.</param>
    void Switcher(SKCanvas g, string[] names, double at, Func<int, double> lit, Do what, double a, int[]? which = null)
    {
        const float y = 50, tall = 28;
        float wide = (R - L) / names.Length;
        using (var rail = Ink(White, a * 0.1)) g.DrawRoundRect(new SKRect(L, y, R, y + tall), tall / 2, tall / 2, rail);
        using (var back = Ink(White, a * 0.2)) g.DrawRoundRect(SKRect.Create(L + (float)at * wide + 2, y + 2, wide - 4, tall - 4), tall / 2 - 2, tall / 2 - 2, back);
        for (int i = 0; i < names.Length; i++)
        {
            var box = SKRect.Create(L + i * wide, y, wide, tall);
            int n = which?[i] ?? i;
            PushSmall(g, box.MidX, box.MidY, what, n);
            Text.Draw(g, names[i], box.MidX - Text.Width(names[i], 12.5f, Semi) / 2, box.MidY + 4.4f, 12.5f, White, a * Lerp(0.6 + 0.3 * Hover(what, n), 1, lit(i)), Semi);
            g.Restore();
            Spot(box, what, n);
        }
    }

    /// <summary>How far each part of a page is on screen, and where the capsule is.</summary>
    sealed class Parted(int count)
    {
        public readonly double[] In = [1, .. new double[count - 1]];
        public double At;
        public void Step(int now, bool unseen, double dt, Func<double, double, double, double, double> fade)
        {
            for (int i = 0; i < In.Length; i++) In[i] = unseen ? i == now ? 1 : 0 : fade(In[i], i == now ? 1 : 0, dt, 14);
            At = unseen ? now : fade(At, now, dt, 16);
        }
    }

    /// <summary>Draws the part that shows, and the one that is leaving.</summary>
    void InParts(SKCanvas g, Parted parts, int now, double a, Action<int, double> draw)
    {
        var area = new SKRect(-OpenW / 2, 80, OpenW / 2, 500);
        for (int i = 0; i < parts.In.Length; i++)
        {
            int part = i, from = _hot.Count;
            double seen = part == now ? Ramp(parts.In[i], 0.2, 1) : Ramp(parts.In[i], 0.45, 1);
            Soft(g, seen, Math.Sign(part - now) * 22, 0, area, () => draw(part, a * seen));
            if (part != now) _hot.RemoveRange(from, _hot.Count - from);
        }
    }

    /// <summary>Draws something further down than it was made for. What can be clicked on it moves along.</summary>
    void Lowered(SKCanvas g, double by, Action draw)
    {
        int from = _hot.Count;
        g.Save();
        g.Translate(0, (float)by);
        draw();
        g.Restore();
        for (int i = from; i < _hot.Count; i++) _hot[i] = (new SKRect(_hot[i].Area.Left, _hot[i].Area.Top + (float)by, _hot[i].Area.Right, _hot[i].Area.Bottom + (float)by), _hot[i].Hot);
    }

    const double Below = 38; // the switch takes this much

    void StepParts(double dt)
    {
        _controls.Step(ControlsPart, _open < 0.02 || _page[(int)Page.Quick] < 0.02, dt, Fade);
        _desk.Step(DeskPart, _open < 0.02 || _page[(int)Page.Desktop] < 0.02, dt, Fade);
        StepWalls(_open < 0.02 || _page[(int)Page.Desktop] < 0.02 || _desk.In[2] < 0.02, dt);
        int part = Array.IndexOf(TrayParts, _tray);
        _trayAt = _open < 0.02 || InTray.All(p => _page[(int)p] < 0.02) ? part : Fade(_trayAt, part, dt, 16);
    }

    // ---- copies, files and the note ----

    /// <summary>These share one tab.</summary>
    public static readonly Page[] InTray = [Page.Copy, Page.Shelf, Page.Note];
    /// <summary>The part of it that was used last.</summary>
    Page _tray = Page.Copy;
    double _trayAt;
    Page[] TrayParts => [.. InTray.Where(Has)];
    /// <summary>With only one of them left there is nothing to switch.</summary>
    double TrayLow => TrayParts.Length > 1 ? Below : 0;

    void TraySwitch(SKCanvas g, double a)
    {
        a *= Math.Min(1, InTray.Sum(p => _page[(int)p]));
        if (a < 0.01 || TrayLow == 0) return;
        var parts = TrayParts;
        int from = _hot.Count;
        Switcher(g, [.. parts.Select(p => p switch { Page.Copy => "Copied", Page.Shelf => "Files", _ => "Note" })], _trayAt, i => _page[(int)parts[i]], Do.TrayPart, a, [.. parts.Select(p => Array.IndexOf(InTray, p))]);
        if (!InTray.Contains(Page)) _hot.RemoveRange(from, _hot.Count - from);
    }

    // ---- controls ----

    static readonly string[] ControlNames = ["Main", "Tools", "PC"];
    /// <summary>Which of the three Controls shows.</summary>
    public int ControlsPart { get; set; }
    readonly Parted _controls = new(3);
    const float MeterH = 30;

    List<(string Name, double Part, string Text, bool Low)> Meters
    {
        get
        {
            static string Whole(double part) => $"{part * 100:0}%";
            List<(string, double, string, bool)> all = [("Processor", _cpu, Whole(_cpu), false), ("Memory", _memory, Whole(_memory), false)];
            if (More.Gpu != null) all.Add(("Graphics", _gpu, Whole(_gpu), false));
            if (More.Disk != null) all.Add((Ssd ? "SSD" : "Disk", _disk, Whole(_disk), false));
            if (Power.Percent is { } p) all.Add(("Battery", p / 100.0, p + "%", !Power.PluggedIn));
            return all;
        }
    }

    /// <summary>How long the battery lasts, or that it's charging.</summary>
    string BatteryWords => Power.Percent == null ? "" : PowerWords.Trim();

    double ControlsHeight => Below + ControlsPart switch
    {
        0 => TilesTop + TilesHigh(ControlTiles.Count) + (DiscordRow ? DiscordRowH : 0) + 12 + Math.Min(Gadgets.Count, 3) * GadgetH + (InUse != default ? 28 : 0),
        1 => 52 + TilesHigh(ToolTiles.Count) + 12,
        _ => 72 + (Meters.Count - 1) * MeterH + 26 + (BatteryWords != "" ? 24 : 0)
    };

    void Controls(SKCanvas g, double a)
    {
        Switcher(g, ControlNames, _controls.At, i => _controls.In[i], Do.Part, a);
        InParts(g, _controls, ControlsPart, a, (part, x) => Lowered(g, Below, () =>
        {
            if (part == 0) MainControls(g, x);
            else if (part == 1) Tiles(g, ToolTiles, 54, x);
            else
            {
                var all = Meters;
                for (int i = 0; i < all.Count; i++)
                {
                    int row = i;
                    Arrive(g, Page.Quick, i, p => Meter(g, row, all[row].Name, all[row].Part, all[row].Text, x * p * Come("meters", all[row].Name), all[row].Low));
                }
                if (BatteryWords is { Length: > 0 } words) Text.Draw(g, "Battery: " + words, L + 2, 72 + all.Count * MeterH - 5, 12, White, x * 0.5);
            }
        }));
    }
}
