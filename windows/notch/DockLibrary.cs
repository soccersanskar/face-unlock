using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The library of the dock's items, on the Dock page of the settings: a small dock to try them on, and a card for each with a
/// live preview. A click adds one, and it can be dragged to the place it should be in, on the small dock or on the real one.
/// </summary>
public sealed partial class NotchView
{
    // Do.Window, from here on: the search, the filters, the small dock, and for each kind its button, sizes, looks and card.
    public const int WinDockColour = 600, WinDockColourEnd = WinDockColour + 100, WinDock = 500, WinDockSeek = WinDock, WinDockFilter = WinDock + 1, WinDockTry = WinDock + 9, WinDockAdd = WinDock + 10, WinDockSize = WinDock + 20, WinDockStyle = WinDock + 40, WinDockCard = WinDock + 60, WinDockEnd = WinDock + 100;
    public static readonly string[] DockFilters = ["All", "System", "Network", "Time", "In the dock"];
    const float LibCard = 186, TryScale = 0.62f;

    public Editor DockSeek { get; } = new(false, 30);
    /// <summary>Something was added, taken out or moved, and has to be kept.</summary>
    public Action? DockChanged { get; set; }
    /// <summary>The apps that are in the real dock, while it's on.</summary>
    public IReadOnlyList<DockApp>? DockSeen { get; set; }

    int _libFilter;
    DockView? _libDock;
    (int, int, int, int, int, bool, int, int, int) _libLooks;
    SKRect _libAt;
    bool _libThere;
    readonly Dictionary<string, DockItem> _libChoice = [];
    (DockItem Item, bool FromDock)? _libHeld;
    (double X, double Y) _libFrom;
    bool _libFar;

    List<DockItem> InDock => [.. DockExtras.Known(Settings.DockItems)];
    DockItem ItemChoice(string kind) => InDock.Find(i => i.Kind == kind) ?? _libChoice.GetValueOrDefault(kind) ?? new(kind);
    DockReadings Shown_
    {
        get
        {
            var (r, e) = (DockReadings ?? new(), Notch.DockReadings.Example);
            return r with { Cpu = r.Cpu ?? e.Cpu, Memory = r.Memory ?? e.Memory, Down = r.Down ?? e.Down, Up = r.Up ?? e.Up, Downs = r.Downs ?? e.Downs, Free = r.Total > 0 ? r.Free : e.Free, Total = r.Total > 0 ? r.Total : e.Total };
        }
    }

    /// <summary>The kinds that the filter and the search leave.</summary>
    public IReadOnlyList<string> DockFound
    {
        get
        {
            var words = DockSeek.Text.ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return [.. DockExtras.Kinds.Where(k => _libFilter == 0 || (_libFilter == 4 ? InDock.Any(i => i.Kind == k.Key) : k.Group == DockFilters[_libFilter]))
                .Where(k => words.All($"{k.Name} {k.About} {k.Group} {k.Words} {string.Join(' ', k.Styles)}".ToLowerInvariant().Contains))
                .Select(k => k.Key)];
        }
    }

    void DockLibraryBlocks(List<Block> all)
    {
        var words = "dock items library add drag " + string.Join(' ', DockExtras.Kinds.Select(k => $"{k.Name} {k.Words}"));
        float tall = DockShape.Of(Settings.DockStyle).SideOf(Settings.DockSide) == 0 ? 168 : 380;
        all.Add(new("Items", [new("dock try", "Try it here", "", tall, DockTry) { Words = words }], false));
        all.Add(new("Library", [new("dock library", "Library of dock items", "", 44 + Math.Max(1, (DockFound.Count + 1) / 2) * (LibCard + 10), DockShelf) { Words = words }], false));
    }

    // ---- the small dock ----

    static readonly Lazy<IReadOnlyList<DockApp>> PretendApps = new(() =>
    {
        SKImage Square(SKColor colour, string sign)
        {
            using var s = SKSurface.Create(new SKImageInfo(128, 128, SKColorType.Bgra8888, SKAlphaType.Premul));
            s.Canvas.Clear(SKColors.Black.WithAlpha(0));
            using (var fill = Ink(colour, 1)) s.Canvas.DrawRoundRect(0, 0, 128, 128, 34, 34, fill);
            Icon(s.Canvas, sign, 64, 64, 70, SKColors.White, 1);
            return s.Snapshot();
        }
        return
        [
            new(DockApp.Start, "Start", null, true, []), new("sample:files", "Files", Square(new(0x2F, 0x93, 0xF5), "screen"), true, []),
            new("sample:web", "Browser", Square(new(0x1F, 0xAE, 0x8F), "globe"), true, []), new("sample:photos", "Photos", Square(new(0xF5, 0x72, 0x70), "photo"), true, []),
            new(DockApp.Bin, "Recycle Bin", null, true, []),
        ];
    });

    DockView LibraryDock()
    {
        var d = _libDock ??= new DockView { Stays = true };
        var tall = DockShape.Of(Settings.DockStyle).SideOf(Settings.DockSide) == 0 ? 168 : 380;
        // Set only when something is different, or it would never rest.
        if (d.Settings != Settings) d.Settings = Settings;
        var looks = (Settings.DockSide, Settings.DockStyle, Settings.Surface, Settings.Gradient, Settings.Tint, Settings.DockGrows, Settings.GlassColor, Settings.GlassOwn, Surfaces.WallpaperTurn);
        if (looks != _libLooks) { _libLooks = looks; d.Again(); }
        (d.Calm, d.Clock, d.Power) = (Calm, Clock, Power);
        d.Screen = new((WinR - WinL) / TryScale, tall / TryScale);
        d.Readings = Shown_;
        var apps = DockSeen ?? PretendApps.Value;
        if (!ReferenceEquals(d.Apps, apps)) d.Apps = apps;
        return d;
    }

    void StepLibrary(double dt)
    {
        if (!_libThere) return;
        var d = LibraryDock();
        d.Step(dt);
        if (d.Moving) _fading = true;
    }

    /// <summary>What of it has to be seen for another picture of the window.</summary>
    int LibraryLooks()
    {
        var h = new HashCode();
        foreach (var item in InDock) h.Add(item);
        h.Add(HashCode.Combine(DockReadings, DockSeen, DockSeek.Text, DockSeek.Caret, _libFilter, _libHeld, _libChoice.Count == 0 ? 0 : _libChoice.Values.Sum(i => i.GetHashCode())));
        return h.ToHashCode();
    }

    void DockTry(SKCanvas g, SKRect at, double a)
    {
        _libAt = at;
        if (a < 0.01) return;
        bool first = _libDock == null;
        var d = LibraryDock();
        _libThere = true;
        if (first) d.Step(1 / 60.0);
        g.Save();
        using (var round = new SKRoundRect(at, 18)) g.ClipRoundRect(round, SKClipOperation.Intersect, true);
        using (var sky = Ink(White, a)) { sky.Shader = SKShader.CreateLinearGradient(new(at.Left, at.Top), new(at.Right, at.Bottom), [new(58, 68, 118), new(128, 92, 150)], SKShaderTileMode.Clamp); g.DrawRect(at, sky); }
        if (Hanging_ is { } wall) Pasted(g, wall, at, 0, a, 0, rim: false);
        bool side = DockShape.Of(Settings.DockStyle).SideOf(Settings.DockSide) != 0;
        string tip = InDock.Count == 0 ? "Drag an item from the library onto this dock" : "Drag an item to move it, or off to take it out";
        Write(g, tip, at.MidX - Text.Width(tip, 12.5f, Semi) / 2, side ? at.Top + 30 : at.Top + 26, 12.5f, a * 0.85, Semi);
        if (a < 0.99) { using var fade = Ink(White, a); g.SaveLayer(fade); } else g.Save();
        g.Translate(at.Left, at.Top);
        g.Scale(TryScale);
        d.Draw(g);
        g.Restore();
        g.Restore();
        Spot(at, Do.Window, WinDockTry);
    }

    // ---- the cards ----

    void DockShelf(SKCanvas g, SKRect at, double a)
    {
        // The filters, and a search of its own at their right.
        float x = at.Left, y = at.Top;
        for (int i = 0; i < DockFilters.Length; i++)
        {
            float w = Text.Width(DockFilters[i], 12.5f, Semi) + 24;
            Choice(g, SKRect.Create(x, y + 2, w, 28), DockFilters[i], _libFilter == i, a, WinDockFilter + i, "libfilter ");
            x += w + 6;
        }
        Field(g, new SKRect(at.Right - 200, y + 1, at.Right, y + 31), DockSeek, DockSeek.Text, "Search items", a, new(Do.Window, WinDockSeek), 0);
        y += 44;
        var found = DockFound;
        if (found.Count == 0)
        {
            Write(g, _libFilter == 4 && InDock.Count == 0 ? "Nothing is in the dock yet" : "No item fits that", at.Left + 4, y + 30, 13, a * 0.7, room: at.Width - 8);
            return;
        }
        float wide = (at.Width - 10) / 2;
        for (int i = 0; i < found.Count; i++) Card_(g, SKRect.Create(at.Left + i % 2 * (wide + 10), y + i / 2 * (LibCard + 10), wide, LibCard), found[i], a);
    }

    void Card_(SKCanvas g, SKRect at, string kind, double a)
    {
        int k = DockExtras.Of(kind);
        var info = DockExtras.Kinds[k];
        var item = ItemChoice(kind);
        bool there = InDock.Any(i => i.Kind == kind);
        double on = Seen("libcard " + kind, there, 16);
        using (var back = Ink(CardInk, a)) g.DrawRoundRect(at, 18, 18, back);
        if (on > 0.01) using (var ring = Line(On, a * on * 0.8, 1.5)) g.DrawRoundRect(SKRect.Inflate(at, -0.75f, -0.75f), 17.25f, 17.25f, ring);
        // The whole card can be pressed or taken along. What is on it comes first.
        Spot(at, Do.Window, WinDockCard + k);

        var well = SKRect.Create(at.Left + 12, at.Top + 12, 112, 80);
        using (var dark = Ink(new SKColor(12, 12, 15), a)) g.DrawRoundRect(well, 14, 14, dark);
        float w = Math.Min(well.Width - 12, (float)(40 * DockExtras.Units(item, false))), h = Math.Min(well.Height - 12, (float)(40 * DockExtras.Scale(item.Size) * (item.Kind == "clock" && item.Style == 2 ? 1.2 : 1.1)));
        DockView.PaintExtra(g, item, SKRect.Create(well.MidX - w / 2, well.MidY - h / 2, w, h), Shown_, Clock, a);

        float left = well.Right + 12, room = at.Right - 12 - left;
        Write(g, info.Name, left, at.Top + 30, 14, a, Semi, room);
        Write(g, info.About, left, at.Top + 49, 11, a * 0.62, room: room);
        Knob(g, SKRect.Create(left, at.Top + 60, 86, 28), there ? "Remove" : "Add", a, new(Do.Window, WinDockAdd + k), !there);

        void Choices(string[] words, int chosen, int hot, float y)
        {
            float each = (at.Width - 24 - 2 * 6) / 3;
            for (int i = 0; i < words.Length; i++) Choice(g, SKRect.Create(at.Left + 12 + i * (each + 6), y, each, 26), words[i], chosen == i, a, hot + k * 3 + i, "libchoice ");
        }
        Choices(DockExtras.Sizes, Math.Clamp(item.Size, 0, 2), WinDockSize, at.Top + 99);
        Choices(info.Styles, Math.Clamp(item.Style, 0, 2), WinDockStyle, at.Top + 129);

        // Its color: its own ones first, and then the same spots as for widgets.
        float step = (at.Width - 24) / (Paints.Length + 1);
        for (int i = 0; i <= Paints.Length; i++)
        {
            float x = at.Left + 12 + (i + 0.5f) * step, y = at.Top + 170;
            int which = WinDockColour + k * (Paints.Length + 1) + i;
            var colour = i == 0 ? White : ColourFrom(Paints[i - 1].Rgb);
            using (var back = Ink(colour, a)) g.DrawCircle(x, y, Math.Min(8, step * 0.4f), back);
            using (var rim = Line(White, a * 0.3, 1)) g.DrawCircle(x, y, Math.Min(8, step * 0.4f), rim);
            if (item.Colour == (i == 0 ? -1 : Paints[i - 1].Rgb)) using (var ring = Line(White, a, 1.6)) g.DrawCircle(x, y, Math.Min(8, step * 0.4f) + 3, ring);
            var spot = SKRect.Create(x - step / 2, y - 11, step, 22);
            Spot(spot, Do.Window, which);
            Stopping("libcolour " + which, spot, new(Do.Window, which), 12);
        }
    }

    void Choice(SKCanvas g, SKRect at, string words, bool chosen, double a, int which, string key)
    {
        double on = Seen(key + which, chosen, 16), over = Hover(Do.Window, which);
        Push(g, at, Do.Window, which);
        using (var back = Ink(White, a * Lerp(0.07 + 0.05 * over, 0.25, on))) g.DrawRoundRect(at, at.Height / 2, at.Height / 2, back);
        float wide = Text.Width(words, 12.5f, Semi);
        Write(g, words, at.MidX - wide / 2, at.MidY + 4.4f, 12.5f, a * Lerp(0.75 + 0.25 * over, 1, on), Semi, at.Width - 8);
        g.Restore();
        Spot(at, Do.Window, which);
        Stopping(key + which, at, new(Do.Window, which), at.Height / 2);
    }

    // ---- what is done ----

    void Keep(List<DockItem> items)
    {
        Settings.DockItems = items;
        _fading = true;
        DockChanged?.Invoke();
    }

    /// <summary>A click in the library. The dock stays off or on, as it was.</summary>
    bool LibraryTake(int which)
    {
        var all = InDock;
        _fading = true;
        if (which >= WinDockColour && which < WinDockColourEnd)
        {
            int n = which - WinDockColour, per = Paints.Length + 1;
            if (n / per >= DockExtras.Kinds.Length) return true;
            var key = DockExtras.Kinds[n / per].Key;
            var picked = ItemChoice(key) with { Colour = n % per == 0 ? -1 : Paints[n % per - 1].Rgb };
            int i = all.FindIndex(x => x.Kind == key);
            if (i < 0) _libChoice[key] = picked;
            else { all[i] = picked; Keep(all); }
            return true;
        }
        if (which >= WinDockFilter && which < WinDockFilter + DockFilters.Length) _libFilter = which - WinDockFilter;
        else if (which >= WinDockAdd && which < WinDockAdd + DockExtras.Kinds.Length)
        {
            var kind = DockExtras.Kinds[which - WinDockAdd].Key;
            if (all.RemoveAll(i => i.Kind == kind) == 0) all.Add(ItemChoice(kind) with { After = null });
            else _libChoice.Remove(kind);
            Keep(all);
        }
        else if (which >= WinDockCard && which < WinDockCard + DockExtras.Kinds.Length)
        {
            // The card itself only adds, so that nothing is lost by a stray click.
            var kind = DockExtras.Kinds[which - WinDockCard].Key;
            if (all.All(i => i.Kind != kind)) { all.Add(ItemChoice(kind) with { After = null }); Keep(all); }
        }
        else if (which >= WinDockSize && which < WinDockCard)
        {
            bool size = which < WinDockStyle;
            int n = which - (size ? WinDockSize : WinDockStyle);
            if (n / 3 >= DockExtras.Kinds.Length) return true;
            var kind = DockExtras.Kinds[n / 3].Key;
            var item = ItemChoice(kind);
            item = size ? item with { Size = n % 3 } : item with { Style = n % 3 };
            int at = all.FindIndex(i => i.Kind == kind);
            if (at < 0) _libChoice[kind] = item;
            else { all[at] = item; Keep(all); }
        }
        return true;
    }

    // ---- taking one along ----

    public bool LibraryHeld => _libHeld != null;
    /// <summary>The one that is being dragged, once it has left its place.</summary>
    public DockItem? LibraryCarried => _libFar ? _libHeld?.Item : null;

    void LibraryDown(Hot hot, double x, double y)
    {
        _libHeld = null;
        _libFar = false;
        _libFrom = (x, y);
        if (hot.What != Do.Window) return;
        int n = hot.Which - WinDockCard;
        if (n >= 0 && n < DockExtras.Kinds.Length) _libHeld = (ItemChoice(DockExtras.Kinds[n].Key), false);
        else if (hot.Which == WinDockTry && _libDock is { } d && d.HitTest((x - _libAt.Left) / TryScale, (y - _libAt.Top) / TryScale) is { What: DockDo.App } hit && DockExtras.Is(hit.Id) && InDock.Find(i => DockExtras.Id(i.Kind) == hit.Id) is { } item)
            _libHeld = (item, true);
    }

    public void LibraryMove(double x, double y)
    {
        if (_libHeld is not { } held || _libDock is not { } d) return;
        _libFar |= Math.Abs(x - _libFrom.X) + Math.Abs(y - _libFrom.Y) > 6;
        if (!_libFar) return;
        if (_libAt.Contains((float)x, (float)y)) d.Offer(held.Item, (x - _libAt.Left) / TryScale, (y - _libAt.Top) / TryScale);
        else d.Unoffer();
        _fading = true;
    }

    /// <summary>It was let go of. False when it was only a click, which does what a click does.</summary>
    public bool LibraryRelease(double x, double y)
    {
        if (_libHeld is not { } held) return false;
        LibraryMove(x, y);
        bool far = _libFar;
        var landed = far ? _libDock?.Land() : null;
        _libHeld = null;
        _libFar = false;
        _fading = true;
        if (!far) return false;
        if (landed != null) Keep(Anchored(landed));
        else if (held.FromDock) Keep([.. InDock.Where(i => i.Kind != held.Item.Kind)]);
        return true;
    }

    public void LibraryCancel()
    {
        _libDock?.Unoffer();
        _libHeld = null;
        _libFar = false;
        _fading = true;
    }

    /// <summary>The made-up apps of the small dock are told by how many apps are before the place.</summary>
    List<DockItem> Anchored(List<DockItem> items)
    {
        var apps = (DockSeen ?? PretendApps.Value).Select(x => x.Id).ToList();
        return [.. items.Select(i => i.After is { } a && a.StartsWith("sample:") ? i with { After = "#" + (apps.IndexOf(a) + 1) } : i)];
    }

    /// <summary>What is being dragged, under the pointer.</summary>
    void LibraryHand(SKCanvas g)
    {
        if (LibraryCarried is not { } item || Pointer is not { } p || _libDock is { Offering: true }) return;
        float w = (float)(40 * DockExtras.Units(item, false)), h = (float)(44 * DockExtras.Scale(item.Size));
        var at = SKRect.Create((float)p.X - w / 2, (float)p.Y - h / 2, w, h);
        using (var shade = Ink(SKColors.Black, 0.45)) { shade.ImageFilter = SKImageFilter.CreateBlur(8, 8); g.DrawRoundRect(SKRect.Inflate(at, 6, 6), 14, 14, shade); }
        using (var back = Ink(new SKColor(18, 18, 22), 0.95)) g.DrawRoundRect(SKRect.Inflate(at, 6, 6), 14, 14, back);
        DockView.PaintExtra(g, item, at, Shown_, Clock, 1);
    }
}
