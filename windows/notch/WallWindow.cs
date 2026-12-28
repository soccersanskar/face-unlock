using SkiaSharp;

namespace FaceUnlock.Notch;

// The wallpapers in the window: the kinds side by side, and below them the nine pictures of one.
public sealed partial class NotchView
{
    Spring _rail;
    bool _railThere;

    /// <summary>All kinds at once were nine lists below each other. Now one is open at a time, first the one that hangs.
    /// The last section is everything that moves.</summary>
    void KindBlock(List<Block> all)
    {
        if (Wallpapers.All.Length == 0) return;
        // What moves is in the Animated section.
        int[] stills = [.. Enumerable.Range(0, Wallpapers.Kinds.Length).Where(k => !Wallpapers.Of(k).Any(i => Wallpapers.All[i].Video != null))];
        if (!stills.Contains(WallKind)) WallKind = Wallpapers.Find(Settings.Wall) is >= 0 and var hangs && stills.Contains(Wallpapers.All[hangs].Kind) ? Wallpapers.All[hangs].Kind : stills.FirstOrDefault();
        const int across = 3;
        const float tall = 118, gap = 14, top = 48;
        bool alive = _aliveTab && !Seeking;
        // As tall as the open section is, so that what follows never lies on its pictures.
        int rows = Math.Max(1, (Wallpapers.Of(WallKind).Length + across - 1) / across);
        all.Add(new("", [new("walls", "Wallpapers", "", alive ? 34 : top + rows * (tall + 28) - 6, (g, at, a) =>
        {
            StepKinds(_dt);
            var names = Wallpapers.Kinds;
            float each = (at.Width - 6) / (stills.Length + 1), cy = at.Top + 16;
            using (var rail = Ink(White, a * 0.08)) g.DrawRoundRect(new SKRect(at.Left, cy - 16, at.Right, cy + 16), 16, 16, rail);
            SKRect[] room = [.. Enumerable.Range(0, stills.Length + 1).Select(s => SKRect.Create(at.Left + 3 + s * each, cy - 13, each, 26))];
            double to = alive ? stills.Length : Math.Max(0, Array.IndexOf(stills, WallKind));
            if (Calm || !_railThere) (_rail, _railThere) = (new(to), true); else _rail.Step(to, _dt, 576, 43.2, 0.002);
            _fading |= !_rail.Still(to);
            Capsule(g, room, _rail, a, 0.19);
            for (int s = 0; s < stills.Length; s++)
            {
                int k = stills[s];
                PushSmall(g, room[s].MidX, cy, Do.WallKind, k);
                Write(g, names[k], room[s].MidX - Text.Width(names[k], 12.5f, Semi) / 2, cy + 4.4f, 12.5f, a * Lerp(0.69 + 0.2 * Hover(Do.WallKind, k), 1, Math.Max(0, 1 - Math.Abs(_rail.X - s))), Semi);
                g.Restore();
                Spot(room[s], Do.WallKind, k);
                Stopping("wall kind " + k, room[s], new(Do.WallKind, k), 13);
            }
            var last = room[stills.Length];
            PushSmall(g, last.MidX, cy, Do.Window, WinAlive);
            Write(g, "Animated", last.MidX - Text.Width("Animated", 12.5f, Semi) / 2, cy + 4.4f, 12.5f, a * Lerp(0.69 + 0.2 * Hover(Do.Window, WinAlive), 1, Math.Max(0, 1 - Math.Abs(_rail.X - stills.Length))), Semi);
            g.Restore();
            Spot(last, Do.Window, WinAlive);
            Stopping("wall alive", last, new(Do.Window, WinAlive), 13);
            if (alive) return;
            for (int kind = 0; kind < _kindIn.Length; kind++)
            {
                double seen = _kindIn[kind];
                if (seen < 0.01) continue;
                var pictures = Wallpapers.Of(kind);
                float wide = (at.Width - (across - 1) * gap) / across;
                g.Save();
                g.Translate((float)_kindX[kind].X, 0);
                for (int n = 0; n < pictures.Length; n++)
                {
                    int i = pictures[n];
                    var box = SKRect.Create(at.Left + n % across * (wide + gap), at.Top + top + n / across * (tall + 28), wide, tall);
                    double on = Seen("window wall " + i, Settings.Wall == Wallpapers.All[i].Id && !(Settings.WallMoves && CanMove(i)), 16), busy = Seen("window hangs " + i, Hanging == i), k = a * seen;
                    Push(g, box, Do.Wall, i);
                    Pasted(g, Small(i), box, 12, k, Hover(Do.Wall, i), Showing(i));
                    if (busy > 0.01) OnItsWay(g, box, k * busy);
                    Chosen_(g, box, 12, k * on);
                    g.Restore();
                    NameUnder(this, g, Wallpapers.All[i].Name, box, k, on);
                    if (kind != _kind) continue;
                    Spot(new SKRect(box.Left, box.Top, box.Right, box.Bottom + 20), Do.Wall, i);
                    Stopping("wall " + i, box, new(Do.Wall, i), 12);
                }
                g.Restore();
            }
        }) { Words = "wallpaper " + string.Join(' ', Wallpapers.Kinds) + " " + string.Join(' ', Wallpapers.All.Select(w => w.Name)) }], false));
    }
}
