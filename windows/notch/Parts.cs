using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Pages with parts, so that none of them is ever crowded: a switch at the top, and one part at a time below it.</summary>
public sealed partial class NotchView
{
    /// <summary>One capsule that glides to the chosen part.</summary>
    /// <param name="pill">Where it is on its way, counted in parts. A name lights up as it passes.</param>
    void Switcher(SKCanvas g, string[] names, Spring pill, Do what, double a, int[]? which = null)
    {
        const float y = PageTop - Low, tall = 32;
        float wide = (R - L) / names.Length;
        using (var rail = Ink(White, a * 0.08)) g.DrawRoundRect(new SKRect(L, y, R, y + tall), tall / 2, tall / 2, rail);
        using (var back = Ink(White, a * 0.2)) g.DrawRoundRect(Longer(SKRect.Create(L + (float)pill.X * wide + 3, y + 3, wide - 6, tall - 6), pill.V, L + 3, R - 3), tall / 2 - 3, tall / 2 - 3, back);
        for (int i = 0; i < names.Length; i++)
        {
            var box = SKRect.Create(L + i * wide, y, wide, tall);
            int n = which?[i] ?? i;
            PushSmall(g, box.MidX, box.MidY, what, n);
            Text.Draw(g, names[i], box.MidX - Text.Width(names[i], 12.5f, Semi) / 2, box.MidY + 4.4f, 12.5f, White, a * Lerp(0.6 + 0.3 * Hover(what, n), 1, Upon(pill.X, i)), Semi);
            g.Restore();
            Spot(box, what, n);
        }
    }

    /// <summary>Draws the part that shows, and the one that is leaving.</summary>
    void InParts(SKCanvas g, Parted parts, int now, double a, Action<SKCanvas, int, double> draw)
    {
        for (int i = 0; i < parts.In.Length; i++)
        {
            if (parts.In[i] <= 0) continue;
            int part = i, from = _hot.Count;
            double seen = Smooth(parts.In[i]);
            g.Save();
            g.Translate((float)parts.X[i].X, 0);
            draw(g, part, a * seen);
            g.Restore();
            if (part != now) _hot.RemoveRange(from, _hot.Count - from);
        }
    }

    /// <summary>Draws something further down than it was made for. What can be clicked on it moves along.</summary>
    void Lowered(SKCanvas g, double by, Action draw)
    {
        int from = _hot.Count, rows = _swipes.Count;
        g.Save();
        g.Translate(0, (float)by);
        draw();
        g.Restore();
        for (int i = from; i < _hot.Count; i++) _hot[i] = (new SKRect(_hot[i].Area.Left, _hot[i].Area.Top + (float)by, _hot[i].Area.Right, _hot[i].Area.Bottom + (float)by), _hot[i].Hot);
        for (int i = rows; i < _swipes.Count; i++) _swipes[i] = _swipes[i] with { Area = SKRect.Create(_swipes[i].Area.Left, _swipes[i].Area.Top + (float)by, _swipes[i].Area.Width, _swipes[i].Area.Height) };
    }

    const double Below = 42; // the switch takes this much

    void StepParts(double dt)
    {
        StepParted(_desk, DeskPart, _open < 0.02 || _page[(int)Page.Desktop] < 0.02, dt);
        StepWalls(_open < 0.02 || _page[(int)Page.Desktop] < 0.02 || _desk.In[2] < 0.02, dt);
        int part = Array.IndexOf(TrayParts, _tray);
        if (Calm || _open < 0.02 || InTray.All(p => _page[(int)p] < 0.02)) _trayAt = new(part); else { _trayAt.Step(part, dt, Pilled.K, Pilled.C, 0.002); _fading |= !_trayAt.Still(part); }
    }

    // ---- copies, files and the note ----

    /// <summary>These share one tab.</summary>
    public static readonly Page[] InTray = [Page.Shelf, Page.Copy, Page.Note, Page.Snippets];
    /// <summary>The part of it that was used last.</summary>
    Page _tray = Page.Shelf;
    Spring _trayAt;
    Page[] TrayParts => [.. InTray.Where(Has)];
    /// <summary>With only one of them left there is nothing to switch.</summary>
    double TrayLow => TrayParts.Length > 1 ? Below : 0;

    double TrayHeight => TrayLow + (Page switch { Page.Note => 226, Page.Snippets when SnipEditing => 226, Page.Shelf when Files.Count > 0 && !Dropping && !Phoning => 234, _ => 206 });

    void TraySwitch(SKCanvas g, double a)
    {
        a *= Math.Min(1, InTray.Sum(p => _page[(int)p]));
        if (a < 0.01 || TrayLow == 0) return;
        var parts = TrayParts;
        int from = _hot.Count;
        Switcher(g, [.. parts.Select(p => p switch { Page.Copy => "Copied", Page.Shelf => "Files", Page.Note => "Note", _ => "Snippets" })], _trayAt, Do.TrayPart, a, [.. parts.Select(p => Array.IndexOf(InTray, p))]);
        if (!InTray.Contains(Page)) _hot.RemoveRange(from, _hot.Count - from);
    }
}
