using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// Tiles of the controls that grow into the page: the connections with all networks or devices, and the volume with every app.
/// The icon and the name travel along, the rest comes once there is room for it, and it goes back the same way. Also here:
/// where everything on that page is while it is put together.
/// </summary>
public sealed partial class NotchView
{
    public const double GrowSpeed = 20, GrowDamp = 0.9;
    const float GrownHead = 50, GrownLeast = 252;
    Spring _grown;
    bool _growsApps;
    SKRect _growFrom;
    int _partShown;

    /// <summary>The volume has grown, and shows each app.</summary>
    public bool AppsOpen { get; set { if (value) _growsApps = true; field = value; } }
    bool GrownOn => Listing > 0 || AppsOpen;
    double Growth => Math.Clamp(_grown.X, 0, 1);
    /// <summary>What is around it is gone early, and back late.</summary>
    double Around => 1 - Ramp(_grown.X, 0, 0.5);
    double GrownIn => Ramp(_grown.X, 0.5, 0.95);

    /// <summary>Lets the volume grow, if it is on the page that is open.</summary>
    public bool GrowApps()
    {
        if (!Open || Page != Page.Quick || Arranging || !Blocks.Contains("levels")) return false;
        ControlsPart = 0;
        ScrollToStart(Page.Quick);
        return AppsOpen = true;
    }

    SKRect GrownBox => new(L, PageTop, R, (float)PanelHeight - 20);
    int GrownRows(float tall) => Math.Max(1, (int)((GrownBox.Height - GrownHead - 6) / tall));

    void StepPanel(bool unseen, double dt)
    {
        if (Listing > 0) _growsApps = false;
        // Another part has other things on it. They are in their places at once, and the whole fades over.
        if (_partShown != ControlsPart) (_partShown, unseen) = (ControlsPart, true);
        double grown = GrownOn ? 1 : 0;
        if ((Calm || unseen) && _grown.X != grown) { if (!unseen) FadeAll(); _grown = new(grown); }
        _grown = Sprung(_grown, grown, dt, GrowSpeed, GrowDamp, 0.001);
        _fading |= !_grown.Still(grown);

        var blocks = new List<(object, object, double, double, double)>();
        float y = BlocksTop;
        foreach (var (names, tall) in Rows_)
        {
            blocks.Add((names[0], tall, L, y, R - L));
            y += tall + Gap;
        }
        bool key = Array.IndexOf(AllKeys, _drag) >= 0;
        _blockRail.Held = _drag != "" && !key ? _drag : null;
        _keyRail.Held = key ? _drag : null;
        _blockRail.Hand = (_dragX - _grabX, _dragY - _grabY);
        StepRail(_blockRail, blocks, unseen, dt);
        double top = _blockRail.All.TryGetValue("keys", out var under) ? under.Y.X : BlocksTop;
        _keyRail.Hand = (_dragX - _grabX, _dragY - _grabY - top);
        StepRail(_keyRail, Keys.Select((k, i) => { var at = KeyAt(i, 0); return ((object)k, (object)k, (double)at.Left, (double)at.Top, (double)at.Width); }), unseen, dt);
        StepRail(_spareRail, (Arranging ? SpareAt() : []).Select(s => ((object)s.Part, (object)s.Part, (double)s.X, s.Row * 36.0, (double)s.W)), unseen || Seen0(_spareRail), dt);

        // The first ones come along with the row they are in.
        bool Seen0(Rail rail) => !Arranging || rail.All.Count == 0;
    }

    void GrownTile(SKCanvas g, double a)
    {
        if (_grown.X < 0.002 || _growFrom.IsEmpty) return;
        double t = _grown.X;
        var to = GrownBox;
        var at = new SKRect(Lerp(_growFrom.Left, to.Left, t), Lerp(_growFrom.Top, to.Top, t), Lerp(_growFrom.Right, to.Right, t), Lerp(_growFrom.Bottom, to.Bottom, t));
        int from = _hot.Count;
        Tile(g, at, 22, a, 0.09);
        g.Save();
        g.ClipRoundRect(new SKRoundRect(at, 22), SKClipOperation.Intersect, true);
        if (_growsApps) AppsGrown(g, at, to, a); else LinksGrown(g, at, to, a);
        g.Restore();
        if (!GrownOn) _hot.RemoveRange(from, _hot.Count - from);
    }

    /// <summary>The way back, at the upper left of what has grown.</summary>
    void WayBack(SKCanvas g, SKRect at, Do what, double a)
    {
        float x = at.Left + 16, y = at.Top + 27;
        PushSmall(g, x + 3, y, what, 0);
        using (var line = Line(White, a * Lerp(0.66, 1, Hover(what, 0)), 1.8)) { g.DrawLine(x + 5, y - 4.5f, x, y, line); g.DrawLine(x, y, x + 5, y + 4.5f, line); }
        g.Restore();
        Spot(new SKRect(at.Left, at.Top, at.Left + 190, at.Top + GrownHead - 4), what, 0);
    }

    void LinksGrown(SKCanvas g, SKRect at, SKRect to, double a)
    {
        double t = Growth, rest = Around, seen = a * GrownIn;
        var (icon, name, _, on, hues) = KeyOf(Listed_);
        // The blue of the tile goes, and its icon and name travel up to be the head of the list.
        Lit(g, at, 22, hues, a * on * rest);
        float cx = Lerp(_growFrom.MidX, to.Left + 46, t), cy = Lerp(_growFrom.Top + 24, to.Top + 27, t);
        using (var back = Ink(White, a * 0.13 * t)) g.DrawCircle(cx, cy, 15, back);
        Lit(g, SKRect.Create(cx - 15, cy - 15, 30, 30), 15, hues, a * on * t);
        Morph(g, "key icon " + Listed_, icon, cx, cy, Lerp(21, 17, t), White, a);
        float wide = Text.Width(name, 13, Semi);
        float nx = Lerp(_growFrom.MidX - wide / 2, to.Left + 74, t), ny = Lerp(_growFrom.Top + 52, to.Top + 24, t);
        Text.Draw(g, name, nx, ny, Lerp(11.5f, 13, t), White, a, Semi);
        // What it's connected to goes along below the name.
        Text.Draw(g, LinkOf(Listed_)?.More ?? "", nx, ny + 16, 11.5f, White, seen * 0.62, room: to.Width - 190);
        WayBack(g, to, Do.Links, seen);
        Quietly(g, "Windows", at.Right - 16, to.Top + 31, seen, Do.Links, 3, 0.5);
        // The list comes last, when the head is out of its way.
        Listed(g, SKRect.Create(to.Left, to.Top + GrownHead, at.Width, to.Height - GrownHead), a * Ramp(_grown.X, 0.75, 1));
    }

    void AppsGrown(SKCanvas g, SKRect at, SKRect to, double a)
    {
        double t = Growth, rest = Around, seen = a * GrownIn;
        // The white of the level goes, and its icon travels up.
        LevelFill(g, at, _volume, a * rest);
        var icon = Volume.Muted || Volume.Level < 0.005 ? "muted" : "speaker";
        var ink = Mix(White, LevelInk, Ramp(_growFrom.Width * _volume, LevelIcon - 8, LevelIcon + 8) * rest);
        float x = Lerp(_growFrom.Left + LevelIcon, to.Left + 44, t), y = Lerp(_growFrom.MidY, to.Top + 27, Math.Min(1, t * 1.5));
        Icon(g, icon, x, y, Lerp(20, 19, t), ink, a);
        // What is in it comes along with its left side, so that no word is cut in half.
        g.Translate(at.Left - to.Left, 0);
        Text.Draw(g, "App sound", x + 18 - at.Left + to.Left, y + 4.5f, 13.5f, White, seen, Semi);
        WayBack(g, to, Do.Apps, seen);
        int from = _hot.Count;
        float top = to.Top + GrownHead, bottom = top + GrownRows(AppH) * AppH;
        if (Apps is not { Count: > 0 }) Text.Draw(g, Apps == null ? "Looking for apps with sound" : "No app has any sound right now", to.Left + 16, top + 18, 12.5f, White, seen * 0.62);
        else AppList(g, seen, top, bottom, (float)_scroll[(int)Page.Quick], 16);
        if (_grown.X < 0.9) _hot.RemoveRange(from, _hot.Count - from);
    }

    /// <summary>The apps below each other, those too that have just gone.</summary>
    void AppList(SKCanvas g, double a, float top, float bottom, float scroll, float inset)
    {
        g.Save();
        g.ClipRect(new SKRect(-OpenW / 2, top - 4, OpenW / 2, bottom + 2));
        int from = _hot.Count;
        foreach (var p in _appRail.Drawn)
        {
            float cy = top + (float)p.Y.X + AppH / 2 - scroll;
            if (cy < top - AppH / 2 || cy > bottom + AppH / 2) continue;
            // Rows fade at the edges instead of being cut off.
            double seen = Ramp(cy, top - 8, top + 14) * Ramp(-cy, -bottom - 8, -bottom + 14);
            Arrive(g, Page, p.Place - (int)(scroll / AppH), k => InPlace(g, p, SKRect.Create(L, cy - AppH / 2, R - L, AppH), 12, a * k * seen, x => AppRow(g, (AppVolume)p.Thing, p.Place, cy, x, inset)));
        }
        for (int i = _hot.Count - 1; i >= from; i--) if (_hot[i].Area.MidY < top || _hot[i].Area.MidY > bottom) _hot.RemoveAt(i);
        g.Restore();
    }
}
