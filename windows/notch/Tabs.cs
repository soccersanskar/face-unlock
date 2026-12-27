using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The row of tabs: up to six that everyone picks for themselves, and one more place for the rest. A line lies under the open one.
/// Pointing at one lets its name slide out, and the ones after it make room.
/// </summary>
public sealed partial class NotchView
{
    const float TabPitch = 34, TabTall = 30;
    public const int MostTabs = 6;

    /// <summary>Whether a page can have a tab. The desktop's page can also be opened without one.</summary>
    bool Tabbed(Page p) => p is not (Page.Settings or Page.More) && Has(p);

    /// <summary>The pages with a place of their own.</summary>
    public List<Page> TabRow
    {
        get
        {
            var all = TabIcons.Select(t => t.Item1);
            var row = (Settings.Tabs is { Count: > 0 } own ? own.Where(all.Contains) : all).Where(Tabbed).Distinct().Where(p => p != Page.Home).Take(MostTabs - 1);
            List<Page> all_ = [Page.Home, .. row];
            // While an agent works or asks, its page is one click away.
            if (Tabbed(Page.Claude) && !all_.Contains(Page.Claude) && Sessions.Any(s => s.Doing is Doing.Working or Doing.Asking)) { if (all_.Count >= MostTabs) all_[^1] = Page.Claude; else all_.Add(Page.Claude); }
            return all_;
        }
    }
    /// <summary>Those behind the three dots.</summary>
    public List<Page> TabRest { get { var row = TabRow; return [.. TabIcons.Select(t => t.Item1).Where(p => Tabbed(p) && !row.Contains(p))]; } }
    /// <summary>The place after the row: the only page that is left, the one of the rest that is open, or the dots.</summary>
    Page? LastTab(List<Page> rest) => rest.Count == 0 ? null : rest.Count == 1 ? rest[0] : rest.Contains(TabOf(Page)) ? TabOf(Page) : Page.More;
    List<Page> _tabs = [Page.Home];
    void SetTabs() { _tabs = TabRow; if (LastTab(TabRest) is { } last) _tabs.Add(last); }

    /// <summary>What a click on a tab opens. The one in the last place leads back to all of the rest.</summary>
    public Page Behind(Page p) => p == TabOf(Page) && TabRest is { Count: > 1 } rest && rest.Contains(p) ? Page.More : p;

    /// <summary>The tab that a page belongs to. Some are opened from Controls, and have none of their own.</summary>
    Page TabOf(Page p) => p == Page.Guide ? (Connecting == Connects.Key ? Page.Find : Page.Calendar) : p is Page.Mirror or Page.Mixer or Page.Discord ? Page.Quick : p is Page.Calc or Page.Voice or Page.Computer or Page.Speed ? Page.Tools : InTray.Contains(p) ? Page.Tray : p;

    /// <summary>Where a tab sits while no name is out.</summary>
    double TabX(Page p)
    {
        if (p == Page.Settings) return R - 8.5;
        // It has the microphone at the right for its tab.
        if (p == Page.Talk) return TalkX;
        int at = _tabs.IndexOf(TabOf(p));
        return L + 16 + TabPitch * (at >= 0 ? at : p == Page.Welcome ? 0 : _tabs.Count - 1);
    }
    /// <summary>The microphone sits after the last tab.</summary>
    double MicX => L + 16 + TabPitch * _tabs.Count;
    /// <summary>Where the microphone and a tab are now, for the tests.</summary>
    public double MicAt => MicX + PushedTo(MicX);
    public double TabAt(Page p) => TabX(p) + (p is Page.Settings or Page.Talk ? 0 : PushedTo(TabX(p)));
    bool MicThere => Settings.Sensors && (InUse != default || MicMuted);

    string NameOf(Hot h) => h.What == Do.MuteMic ? InUse.Mic == null && InUse.Camera != null && !MicMuted ? "Camera" : "Microphone" : (Page)h.Which switch { Page.Quick => "Controls", Page.Find => "Search", Page.Claude => Settings.Codex && !Settings.ClaudeCode ? "Codex" : "Claude", var p => p.ToString() };
    double NameRoom(Hot h) => Text.Width(NameOf(h), 12.5f, Semi) + 15;

    /// <summary>How far each name is out.</summary>
    readonly Dictionary<Hot, Spring> _spread = [];
    double Spread(Hot h) => _spread.TryGetValue(h, out var s) ? Math.Max(0, s.X) : 0;
    Hot _named;
    double _namedAt, _nameFor, _rowEnd;
    Hot HereTab => new(Do.Page, (int)TabOf(Page));

    /// <summary>How far a place in the row is pushed aside by the names before it.</summary>
    double PushedTo(double x) => _spread.Keys.Where(h => h != GearTab && (h.What == Do.MuteMic ? MicX : TabX((Page)h.Which)) < x - 0.5).Sum(Spread);
    static readonly Hot GearTab = new(Do.Page, (int)Page.Settings);

    /// <summary>
    /// The tab under the pointer. One that has just been reached slides back towards its own place, so it's kept until
    /// the pointer itself moves on.
    /// </summary>
    Hot KeptTab(double x, double y) => _named.What != Do.None && y < 46 && Math.Abs(x - _namedAt) < 8 && Page != Page.Welcome ? _named : default;

    void StepNames(Hot at, double dt)
    {
        SetTabs();
        var here = HereTab;
        bool on = Open && _open > 0.9 && Page != Page.Welcome && _tabHeld == null && Pointer is { Y: < 46 } && at.What is Do.Page or Do.MuteMic;
        _nameFor = on ? _nameFor + dt : 0;
        // The first one waits a moment, so that nothing moves when the pointer only passes by.
        bool now = on && (_nameFor > 0.12 || _spread.Any(s => s.Key != here && s.Value.X > 3));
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
        _rowEnd = L + 16 + TabPitch * (_tabs.Count - (MicThere ? 0 : 1)) + 16 + _spread.Where(s => s.Key != GearTab).Sum(s => Math.Max(0, s.Value.X));
    }

    /// <summary>What sits at the right of the row steps back while a name needs its place.</summary>
    double Clear(double left) => 1 - Ramp(_rowEnd, left, left + 8) * _open * (1 - _page[(int)Page.Welcome]);
    /// <summary>The name of the settings slides out to the left, and pushes the clock and the battery.</summary>
    double GearRoom => Spread(GearTab) * _open;

    (double At, double Own) _pillWas;
    double _pillOff, _pillMore;
    Hot _pillOf;

    /// <summary>On its way to another tab the pill leaves from where it was and as wide as it was, though that tab has no name out yet.</summary>
    void StepPill(double dt)
    {
        var here = HereTab;
        double own = Spread(here), at = _tab.X + (here == GearTab ? -own : Page == Page.Talk ? 0 : PushedTo(TabX(Page)));
        bool still = Calm || _open < 0.02;
        if (here != _pillOf && !still) (_pillOff, _pillMore) = (_pillWas.At - at, _pillWas.Own - own);
        _pillOf = here;
        (_pillOff, _pillMore) = still ? (0, 0) : (Fade(_pillOff, 0, dt, 16), Fade(_pillMore, 0, dt, 16));
        _pillWas = (at + _pillOff, own + _pillMore);
    }

    void DrawTabs(SKCanvas g, float wide, double a)
    {
        var here = HereTab;
        double Place(Page p) => Ease("tab at " + p, TabX(p), 14) + (p is Page.Settings or Page.Talk ? 0 : PushedTo(TabX(p)));
        // One that is dragged is where the hand is, and so is what lies below its icon.
        double carried = Place(_tabWas), off = TabOff(_tabWas, carried);
        bool along = _tabWas == TabOf(Page) && (_tabHeld != null || off != 0);
        float own = (float)(along ? Spread(here) : _pillWas.Own), at = (float)(along ? carried + off : _pillWas.At) * wide;
        // One in the hand is above the others.
        bool lifted = off != 0 || _tabLift > 0.01;
        void Pill() { using var ink = Ink(White, a * 0.92); var line = SKRect.Create(at - 8, TabY + TabTall / 2 - 1, 16 + own, 2.5f); g.DrawRoundRect(along ? line : Longer(line, _tab.V / TabPitch, L * wide, R * wide), 1.25f, 1.25f, ink); }
        if (!along) Pill();
        foreach (var (page, icon) in TabIcons.OrderBy(t => lifted && t.Item1 == _tabWas ? 1 : 0))
        {
            // One that comes into the row or leaves it grows or shrinks, and the others make room.
            double seen = Seen("tab " + page, page == Page.Settings || _tabs.Contains(page));
            if (seen <= 0.01) continue;
            float x = (float)(Place(page) + (page == _tabWas ? off : 0)) * wide, large = page == _tabWas ? 1 + 0.04f * (float)_tabLift : 1;
            g.Save();
            g.Scale(large, large, x, TabY);
            if (page == _tabWas)
            {
                if (_tabLift > 0.01) Lifted(g, SKRect.Create(x - 16, TabY - TabTall / 2, 32 + (float)Spread(new(Do.Page, (int)page)), TabTall), TabTall / 2, a, _tabLift);
                if (along) Pill();
            }
            Tab(g, page, icon, x, a * seen, seen);
            g.Restore();
        }
    }

    void Tab(SKCanvas g, Page page, string icon, float x, double a, double grown)
    {
        var me = new Hot(Do.Page, (int)page);
        bool left = page == Page.Settings, mine = left || _tabs.Contains(page);
        float own = mine ? (float)Spread(me) : 0;
        // It lights up as the line passes.
        double here = Upon(_tab.X / TabPitch, TabX(page) / TabPitch), hover = Hover(Do.Page, (int)page);
        if (!mine) here = 0;
        var all = SKRect.Create(x - 16 - (left ? own : 0), TabY - TabTall / 2, 32 + own, TabTall);
        using (var back = Ink(White, a * 0.08 * Math.Max(hover, Ramp(own, 0, 20)))) g.DrawRoundRect(all, TabTall / 2, TabTall / 2, back);
        double marked = left ? MarkShown(-1) : 0;
        if (marked > 0) DrawMark(g, x, a);
        // Beside its name it moves away from the round end.
        float shift = left ? 0 : 2.5f * (float)Ramp(own, 0, 20);
        Icon(g, icon, x + shift, TabY, 17 * Lerp(0.5, 1, grown) * (Calm ? 1 : Given(0.08 * hover, Press(me.What, me.Which))), White, a * (1 - marked) * Lerp(0.66 + 0.34 * hover, 1, here));
        if (mine) DrawName(g, me, x, a, left);
        if (Page != Page.Welcome && mine) Spot(new SKRect(x - 17 - (left ? own : 0), 4, x + 17 + (left ? 0 : own), 48), Do.Page, (int)page);
    }

    void DrawName(SKCanvas g, Hot of, float x, double a, bool left = false)
    {
        double own = Spread(of), room = NameRoom(of), part = Math.Min(1, own / room);
        if (part < 0.05) return;
        g.Save();
        g.ClipRect(left ? new SKRect(x - 14 - (float)own, TabY - 14, x - 11, TabY + 14) : new SKRect(x + 12, TabY - 14, x + 14 + (float)own, TabY + 14));
        float from = left ? x - (float)room : x + 17;
        Text.Draw(g, NameOf(of), from + (left ? 8 : -8) * (float)(1 - part), TabY + 4.5f, 12.5f, White, a * Ramp(part, 0.2, 0.9), Semi);
        g.Restore();
    }

    // ---- the pages without a tab ----

    const float RestTall = 88;
    static int Across(int count) => count <= 5 ? count : (count + 1) / 2;

    /// <summary>What there is to tell about a page before it is opened.</summary>
    string Hint(Page p) => p switch
    {
        Page.Weather => Weather is { } w ? $"{w.Degrees:0}°" : "",
        Page.Timer => Timer.Active ? Minutes(Math.Ceiling(Timer.Left(Clock.ToUniversalTime()).TotalSeconds)) : Coming.Count > 0 ? Coming.Count == 1 ? "1 reminder" : Coming.Count + " reminders" : "",
        Page.Claude => Sessions.Count(s => s.Doing == Doing.Working) is > 0 and var n ? n + " working" : "",
        Page.Calendar => Clock.ToString("M", System.Globalization.CultureInfo.CurrentCulture),
        Page.Tray => Files.Count > 0 ? Files.Count == 1 ? "1 file" : Files.Count + " files" : "",
        _ => ""
    };

    void Others(SKCanvas g, double a)
    {
        var rest = TabRest;
        int across = Math.Max(1, Across(rest.Count));
        float wide = (R - L - Gap * (across - 1)) / across;
        for (int n = 0; n < rest.Count; n++)
        {
            int i = n;
            var page = rest[i];
            var icon = TabIcons.First(t => t.Item1 == page).Item2;
            var at = SKRect.Create(L + i % across * (wide + Gap), PageTop + i / across * (RestTall + Gap), wide, RestTall);
            Arrive(g, Page.More, i, p =>
            {
                double k = a * p;
                Push(g, at, Do.Page, (int)page);
                Tile(g, at, 22, k, 0.09 + 0.05 * Hover(Do.Page, (int)page));
                var hint = Hint(page);
                float up = (float)Ease("hint " + page, hint == "" ? 0 : 7);
                Icon(g, icon, at.MidX, at.Top + 34 - up + Hop(Do.Page, (int)page), 24, White, k);
                var name = NameOf(new(Do.Page, (int)page));
                Text.Draw(g, name, at.MidX - Text.Width(name, 12.5f, Semi) / 2, at.Top + 66 - up, 12.5f, White, k, Semi);
                Word(g, "hint " + page, hint, k, at, words => at.MidX - Math.Min(Text.Width(words, 11.5f, SKFontStyleWeight.Normal), wide - 10) / 2, at.Top + 75, 11.5f, White, 0.62, room: wide - 9);
                g.Restore();
            });
            Spot(at, Do.Page, (int)page);
        }
    }
    double OthersHeight => PageTop + (TabRest.Count > 5 ? 2 : 1) * (RestTall + Gap) - Gap + 22;
}
