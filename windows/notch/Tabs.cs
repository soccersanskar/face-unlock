using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The row of tabs. Pointing at one lets its name slide out beside its picture, and the ones after it make room.
/// </summary>
public sealed partial class NotchView
{
    const double TabEdge = OpenWidth / 2 - 190;
    double TabPitch => TabIcons.Count(t => t.Item1 != Page.Settings && Tabbed(t.Item1)) > 9 ? 24 : 26;

    /// <summary>Whether a page's tab is there. The desktop's page can also be opened without one.</summary>
    bool Tabbed(Page p) => p == Page.Desktop ? Settings.DeskTab : Has(p);

    /// <summary>Half the width of the capsule behind a tab, so that it stays off its neighbours.</summary>
    float Half => (float)Math.Min(15, TabPitch / 2 + 1);

    /// <summary>The tab that a page belongs to. Some are opened from Controls, and have none of their own.</summary>
    Page TabOf(Page p) => p is Page.Mirror or Page.Mixer or Page.Discord ? Page.Quick : p == Page.Desktop && !Settings.DeskTab ? Page.Settings : InTray.Contains(p) ? Page.Tray : p;

    /// <summary>Where a tab sits while no name is out.</summary>
    double TabX(Page p)
    {
        if (p == Page.Settings) return OpenWidth / 2 - TabEdge;
        p = TabOf(p);
        double x = TabEdge - OpenWidth / 2, pitch = TabPitch;
        foreach (var (page, _) in TabIcons) { if (page == p) return x; if (Tabbed(page)) x += pitch; }
        return TabEdge - OpenWidth / 2;
    }
    /// <summary>The microphone sits after the last tab.</summary>
    double MicX => Math.Max(47, TabIcons.Where(t => t.Item1 != Page.Settings && Tabbed(t.Item1)).Max(t => TabX(t.Item1)) + 25);
    /// <summary>Where the microphone is now, for the tests.</summary>
    public double MicAt => MicX;
    bool MicThere => Settings.Sensors && (InUse.Mic != null || MicMuted);

    string NameOf(Hot h) => h.What == Do.MuteMic ? "Microphone" : (Page)h.Which switch { Page.Quick => "Controls", Page.Find => "Search", Page.Claude => Settings.Codex && !Settings.ClaudeCode ? "Codex" : "Claude", var p => p.ToString() };
    double NameRoom(Hot h) => Text.Width(NameOf(h), 12, Semi) + 9;

    /// <summary>How far each name is out.</summary>
    readonly Dictionary<Hot, Spring> _spread = [];
    double Spread(Hot h) => _spread.TryGetValue(h, out var s) ? Math.Max(0, s.X) : 0;
    Hot _named;
    double _namedAt, _nameFor, _rowEnd;

    /// <summary>How far a place in the row is pushed aside by the names before it.</summary>
    double PushedTo(double x) => _spread.Keys.Where(h => h != GearTab && (h.What == Do.MuteMic ? MicX : TabX((Page)h.Which)) < x - 0.5).Sum(Spread);
    static readonly Hot GearTab = new(Do.Page, (int)Page.Settings);

    /// <summary>
    /// The tab under the pointer. One that has just been reached slides back towards its own place, so it's kept until
    /// the pointer itself moves on.
    /// </summary>
    Hot KeptTab(double x, double y) => _named.What != Do.None && y < 40 && Math.Abs(x - _namedAt) < 8 && Page != Page.Welcome ? _named : default;

    void StepNames(Hot at, double dt)
    {
        bool on = Open && _open > 0.9 && Page != Page.Welcome && Pointer is { Y: < 40 } && at.What is Do.Page or Do.MuteMic;
        _nameFor = on ? _nameFor + dt : 0;
        // The first one waits a moment, so that nothing moves when the pointer only passes by.
        bool now = on && (_nameFor > 0.12 || _spread.Values.Any(s => s.X > 3));
        if (on && !now) _fading = true;
        if (now && at != _named) (_named, _namedAt) = (at, Pointer!.Value.X);
        if (!now) _named = default;
        if (now && !_spread.ContainsKey(at)) _spread[at] = new(0);
        foreach (var key in _spread.Keys.ToArray())
        {
            double to = key == _named ? NameRoom(key) : 0;
            var s = _spread[key];
            if (Calm || _open < 0.02) s = new(to); else s.Step(to, dt, 400, 34);
            if (to == 0 && s.Still(0)) { _spread.Remove(key); continue; }
            _spread[key] = s;
            _fading |= !s.Still(to);
        }
        double last = MicThere ? MicX : TabIcons.Where(t => t.Item1 != Page.Settings && Tabbed(t.Item1)).Max(t => TabX(t.Item1));
        _rowEnd = last + 13 + _spread.Where(s => s.Key != GearTab).Sum(s => Math.Max(0, s.Value.X));
    }

    /// <summary>What sits at the right of the row steps back while a name needs its place.</summary>
    double Clear(double left) => 1 - Ramp(_rowEnd, left, left + 8) * _open * (1 - _page[(int)Page.Welcome]);
    /// <summary>The name of the settings slides out to the left, and pushes the clock and the battery.</summary>
    double GearRoom => Spread(GearTab) * _open;

    void DrawTabs(SKCanvas g, float wide, double a)
    {
        var here = new Hot(Do.Page, (int)TabOf(Page));
        float own = (float)Spread(here), at = (float)(_tab.X + (Page == Page.Settings ? -own : PushedTo(TabX(Page)))) * wide;
        using (var back = Ink(White, a * 0.17)) g.DrawRoundRect(SKRect.Create(at - Half, 9, 2 * Half + own, 24), 12, 12, back);
        foreach (var (page, icon) in TabIcons)
        {
            // One that is switched on or off in the settings grows or shrinks, and the others make room.
            double seen = Seen("tab " + page, Tabbed(page)), place = Ease("tab at " + page, TabX(page), 14);
            if (seen > 0.01) Tab(g, page, icon, (float)(place + (page == Page.Settings ? 0 : PushedTo(TabX(page)))) * wide, a * seen, seen);
        }
    }

    void Tab(SKCanvas g, Page page, string icon, float x, double a, double grown)
    {
        var me = new Hot(Do.Page, (int)page);
        bool left = page == Page.Settings;
        float own = (float)Spread(me);
        double here = Math.Max(_page[(int)page], _page.Where((_, i) => TabOf((Page)i) == page).DefaultIfEmpty().Max()), hover = Hover(Do.Page, (int)page);
        var all = SKRect.Create(x - Half - (left ? own : 0), 9, 2 * Half + own, 24);
        using (var back = Ink(White, a * 0.1 * Math.Max(hover, Ramp(own, 0, 20)) * (1 - here))) g.DrawRoundRect(all, 12, 12, back);
        double marked = left ? MarkShown(-1) : 0;
        if (marked > 0) DrawMark(g, x, a);
        Icon(g, icon, x, 21, 17 * Lerp(0.5, 1, grown) * (Calm ? 1 : Lerp(1, 1.08, hover) * Lerp(1, 0.86, Press(me.What, me.Which))), White, a * (1 - marked) * Lerp(0.55 + 0.45 * hover, 1, here));
        DrawName(g, me, x, a, left);
        if (Page != Page.Welcome && Tabbed(page)) Spot(new SKRect(x - 13 - (left ? own : 0), 4, x + 13 + (left ? 0 : own), 38), Do.Page, (int)page);
    }

    void DrawName(SKCanvas g, Hot of, float x, double a, bool left = false)
    {
        double own = Spread(of), room = NameRoom(of), part = Math.Min(1, own / room);
        if (part < 0.05) return;
        g.Save();
        g.ClipRect(left ? new SKRect(x - 12 - (float)own, 8, x - 10, 34) : new SKRect(x + 10, 8, x + 12 + (float)own, 34));
        float from = left ? x - 5 - (float)room : x + 13;
        Text.Draw(g, NameOf(of), from + (left ? 8 : -8) * (float)(1 - part), 25.3f, 12, White, a * Ramp(part, 0.2, 0.9), Semi);
        g.Restore();
    }
}
