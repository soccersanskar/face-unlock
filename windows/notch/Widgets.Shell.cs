using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// The widgets on the desktop. Each is a window of its own in the layer of the desktop clock, just as large as what can
/// be seen of it, so everything beside it still belongs to the desktop. Its shadow is a second window that clicks go through.
/// </summary>
sealed unsafe partial class Shell
{
    const string WidgetClass = ClassName + "Widget";
    const int WidgetShade = 26, ShadeDown = 8;

    sealed class WidgetWindow(nint hwnd, nint shade, Widget widget)
    {
        public readonly nint Hwnd = hwnd, Shade = shade;
        public Widget Is = widget;
        public nint Monitor;
        /// <summary>Dots for each point where it is.</summary>
        public double Scale = 1;
        /// <summary>Its upper left corner and its size on the desktop, in dots, and where they're going.</summary>
        public double X = double.NaN, Y, W, H, ToX, ToY, ToW, ToH;
        /// <summary>How fast all four of them are, and how far it is lifted.</summary>
        public double VX, VY, VW, VH, Lift;
        public double Seen, Mix = 1, Press, Glow;
        /// <summary>How far the × has come, whether the pointer is on the widget, and whether it pressed the ×.</summary>
        public double Cross;
        public bool Hovered, Crossing;
        public bool Goes, Lifted, Shown, Waits;
        public SKPicture? New, Old;
        public SKSize NewSize, OldSize;
        public (int Looks, int Plate, double Scale) Drawn;
        /// <summary>What on it blends over as a whole when it changes.</summary>
        public int Bones;
        /// <summary>The edge of the circle of light and dark was on it.</summary>
        public bool Lit;
        public double DrawnAt = -9, ShoneAt, ShoneFor;
        public bool Late;
        /// <summary>Painted with fewer dots, as it moved. Once it lies still it's painted again.</summary>
        public bool Rough;
        /// <summary>Liquid glass changes its shape while it's dragged.</summary>
        public Wobble Wobble = new();
        public (double Wide, double High) Shape => Wobble.Now;
        public readonly WidgetTouch Touch = new();
        public readonly List<(SKRect Area, Hot Hot)> Spots = [];
        public Hot Over, Held;
        public SKImage? Photo;
        public string? PhotoOf;
        /// <summary>For a photo with a folder.</summary>
        public Slideshow? Slides;
        public bool Reading, InView;
        public double SeenAt;
        /// <summary>What is behind it, for a surface that shows it, and which part of the desktop that is.</summary>
        public object? Behind;
        public SKRect BehindOf;
        public (nint, int, int, double) BehindKey;
        public (int, int, int, int, int, double) ShadeIs;

        /// <summary>How large it is, and the size it is drawn at before it is made larger or smaller.</summary>
        public SKSize Size => NotchView.SizeOf(Is);
        public SKSize Base => NotchView.WidgetSize(Is.Size);
        public double Zoom => NotchView.ZoomOf(Is);
        /// <summary>Dots for each point of what is drawn on it.</summary>
        public double Unit => Scale * Zoom;

        public void Dispose()
        {
            New?.Dispose();
            Old?.Dispose();
            (Behind as IDisposable)?.Dispose();
            DestroyWindow(Hwnd);
            DestroyWindow(Shade);
        }
    }

    [DllImport("user32.dll")] static extern nint WindowFromPoint(Pt p);

    readonly List<WidgetWindow> _widgets = [];
    WndProc? _widgetProc;
    double _widgetsLast, _widgetsAt, _widgetScreensAt, _widgetLoadAt, _widgetLoadLast = -99;
    int _widgetsLaid;
    bool _widgetsMove;
    /// <summary>In how many milliseconds a running timer on the desktop shows its next second.</summary>
    int _widgetWait = 500;
    WidgetWindow? _carried;
    Pt _carryFrom, _widgetDownAt;
    bool _carriedNew;

    /// <summary>Everything on the desktop: its clocks and its widgets. Cheap when there is nothing to do.</summary>
    void Desks(double now)
    {
        bool fresh = _deskFresh && !_locked;
        Clocks(now);
        Widgets(now, fresh);
        // The clock learns that the pointer is on it by looking, also between its letters.
        if (_desks.Count > 0) _widgetWait = Math.Min(_widgetWait, 250);
        if (fresh) _deskFresh = false;
        _deskMoves |= _widgetsMove;
        if (!_deskMoves && !MovingDesk) ClearEasel();
    }

    /// <summary>What is ours on the desktop, from the top down.</summary>
    IEnumerable<nint> OnDesktop => _widgets.Where(w => !w.Lifted).Select(w => w.Hwnd).Concat(_desks.Select(d => d.Hwnd)).Concat(_widgets.Select(w => w.Shade));

    void Widgets(double now, bool fresh)
    {
        _widgetsMove = false;
        _widgetWait = 500;
        WidgetCards(now);
        WidgetExtras(now);
        if (settings.Widgets.Count == 0 && _widgets.Count == 0) return;
        double dt = Math.Clamp(now - _widgetsLast, 0.001, 0.05);
        _widgetsLast = now;
        if (_locked && !_quit) return;
        if (fresh) _wallsFresh = true;
        if (now >= _widgetsAt || fresh)
        {
            _widgetsAt = now + 0.25;
            LayWidgets(now, fresh);
            KeepBehind();
        }
        var time = DateTime.Now;
        bool calm = _view.Calm;
        for (int i = _widgets.Count - 1; i >= 0; i--)
        {
            var d = _widgets[i];
            if (_quit) d.Goes = true;
            if (d.Goes && d.Seen <= 0) { _widgets.RemoveAt(i); d.Dispose(); continue; }
            if (d.Waits) continue; // its picture is still being read
            double seen = Toward(d.Seen, d.Goes ? 0 : 1, calm ? dt / NotchView.CalmFade : dt * (_quit ? 5 : d.Goes ? 5 : 3.2)), mix = Toward(d.Mix, 1, calm ? dt / NotchView.CalmFade : dt * (d.Slides != null ? 1.1 : 4));
            double x = d == _carried ? d.ToX : Sprung(d.X, d.ToX, ref d.VX, NotchView.DropSpeed, NotchView.DropDamp), y = d == _carried ? d.ToY : Sprung(d.Y, d.ToY, ref d.VY, NotchView.DropSpeed, NotchView.DropDamp);
            double w = Sprung(d.W, d.ToW, ref d.VW, NotchView.GrowSpeed, NotchView.GrowDamp), h = Sprung(d.H, d.ToH, ref d.VH, NotchView.GrowSpeed, NotchView.GrowDamp);
            double lift = calm ? 0 : Toward(d.Lift, d == _carried ? 1 : 0, dt / 0.12);
            // Its speed is kept for when it is let go of.
            if (d == _carried) { double soft = Math.Exp(-dt * 26); (d.VX, d.VY) = ((x - d.X) / dt * (1 - soft) + d.VX * soft, (y - d.Y) / dt * (1 - soft) + d.VY * soft); }
            bool whole = d.Held != default && All(d, d.Held);
            double press = d.Touch.Whole(whole, dt, calm), glow = Fades.Near(d.Glow, d.Over != default && All(d, d.Over) ? 1 : 0, dt, 14, calm);
            double cross = Toward(d.Cross, d.Hovered && d != _carried && !d.Goes ? 1 : 0, calm ? 1 : dt * 7);
            bool moved = x != d.X || y != d.Y, drips = !calm && Surfaces.Flows(Surfaces.Real(_view.WidgetSurface(d.Is), d.Behind)) && NotchView.WidgetClear(d.Is.Kind), bends = false;
            if (!drips) { if (!d.Wobble.Still) (d.Wobble, bends) = (new(), true); }
            // It only bends in the hand and right after. Finding its place on another screen isn't being dragged.
            else if (d == _carried || !d.Wobble.Still) { d.Wobble.Step(d == _carried ? (x - d.X) / d.Scale : 0, d == _carried ? (y - d.Y) / d.Scale : 0, dt); bends = true; }
            (d.X, d.Y) = (x, y);
            bool painted = DrawnAgain(d, time, now, moved, bends, dt) | bends;
            if (d.Waits) continue;
            painted |= seen != d.Seen || mix != d.Mix || w != d.W || h != d.H || press != d.Press || lift != d.Lift || glow != d.Glow || cross != d.Cross || !d.Shown;
            painted |= Shines(d, dt, calm) | Wiped(d);
            if (d.Mix == 0 && d.Old != null) mix = Math.Min(mix, dt * 4); // it has only just begun to change
            (d.Seen, d.Mix, d.W, d.H, d.Press, d.Glow, d.Lift, d.Cross) = (seen, mix, w, h, press, glow, lift, cross);
            if (!painted && !moved) continue;
            _widgetsMove = true;
            if (mix >= 1 && d.Old != null) { d.Old.Dispose(); d.Old = null; }
            PaintWidget(d, painted);
        }
        WallsKept(now);

        double Toward(double a, double b, double step) => a < b ? Math.Min(b, a + step) : Math.Max(b, a - step);
        double Sprung(double a, double b, ref double v, double speed, double damp)
        {
            if (calm) { v = 0; return b; }
            var s = new Spring(a) { V = v };
            s.Step(b, dt, speed * speed, 2 * damp * speed, 0.4);
            v = s.V;
            return s.X;
        }
        double Near(double a, double b, double step, double close = 0.4) => calm || Math.Abs(a - b) < close ? b : b + (a - b) * Math.Exp(-step);
    }

    /// <summary>Whether that is the widget itself and not a button on it.</summary>
    static bool All(WidgetWindow d, Hot hot) => d.Spots.Any(s => s.Hot == hot && s.Area.Width >= d.Base.Width - 1);

    // ---- which ones, and where ----

    double WidgetScale(nint monitor) => GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;

    (double Wide, double High) RoomOf(nint monitor)
    {
        var r = WorkArea(monitor);
        double s = WidgetScale(monitor);
        return ((r.Right - r.Left) / s, (r.Bottom - r.Top) / s);
    }

    void LayWidgets(double now, bool fresh)
    {
        if (fresh || now >= _widgetScreensAt || _screens.Count == 0) { _widgetScreensAt = now + 3; ReadScreens(); }
        // Whoever puts a whole look on may have given two of them the same name.
        var names = new HashSet<string>();
        for (int i = 0; i < settings.Widgets.Count; i++) if (settings.Widgets[i].Id == "" || !names.Add(settings.Widgets[i].Id)) names.Add((settings.Widgets[i] = settings.Widgets[i] with { Id = NewName() }).Id);
        var rooms = _screens.Select(RoomOf).ToArray();
        var h = new HashCode();
        foreach (var w in settings.Widgets) h.Add(w);
        foreach (var m in _screens) { h.Add(m); h.Add(WorkArea(m)); h.Add(WidgetScale(m)); }
        int laid = h.ToHashCode();
        if (laid == _widgetsLaid || rooms.Any(r => r.Wide < 200 || r.High < 200)) return;
        _widgetsLaid = laid;
        foreach (var d in _widgets) if (d != _carried && settings.Widgets.All(w => w.Id != d.Is.Id)) d.Goes = true;
        int after = 0;
        foreach (var (w, on, x, y) in WidgetGrid.Lay(settings.Widgets, Settings.ScreensHere, rooms))
        {
            var d = _widgets.Find(o => o.Is.Id == w.Id && !o.Goes);
            if (d == null)
            {
                if (AddWidget(w) is not { } made) continue;
                d = made;
                d.Seen = _view.Calm ? 0 : -0.12 * after++; // one after the other
            }
            d.Is = w;
            if (d == _carried) continue;
            PutWidget(d, _screens[on], x, y);
        }
    }

    static string NewName() => Guid.NewGuid().ToString("N")[..8];

    void PutWidget(WidgetWindow d, nint monitor, double x, double y)
    {
        var room = WorkArea(monitor);
        (d.Monitor, d.Scale) = (monitor, WidgetScale(monitor));
        (d.ToX, d.ToY) = (Math.Round(room.Left + x * d.Scale), Math.Round(room.Top + y * d.Scale));
        (d.ToW, d.ToH) = (Math.Round(d.Size.Width * d.Scale), Math.Round(d.Size.Height * d.Scale));
        if (double.IsNaN(d.X)) (d.X, d.Y, d.W, d.H) = (d.ToX, d.ToY, d.ToW, d.ToH);
    }

    WidgetWindow? AddWidget(Widget w)
    {
        if (_widgetProc == null)
        {
            _widgetProc = WidgetSaid;
            var c = new WindowClass { Size = Marshal.SizeOf<WindowClass>(), Proc = _widgetProc, Instance = GetModuleHandleW(null), Cursor = _arrow, Name = WidgetClass };
            RegisterClassExW(ref c);
            HearFront();
        }
        // Layered, not in the taskbar or Alt+Tab, never active.
        nint made = CreateWindowExW(0x80000 | 0x80 | 0x8000000, WidgetClass, "FaceNotch widget", 0x80000000, 0, 0, 1, 1, 0, 0, GetModuleHandleW(null), 0);
        nint shade = made == 0 ? 0 : CreateWindowExW(0x80000 | Through | 0x80 | 0x8000000, WidgetClass, "FaceNotch shadow", 0x80000000, 0, 0, 1, 1, 0, 0, GetModuleHandleW(null), 0);
        if (shade == 0) { if (made != 0) DestroyWindow(made); return null; }
        var d = new WidgetWindow(made, shade, w);
        foreach (nint one in new[] { made, shade }) SetWindowPos(one, 1, 0, 0, 0, 0, KeepPlace);
        _widgets.Add(d);
        _reorder = true;
        return d;
    }

    /// <summary>What is already taken on a screen, in its points: the other widgets, and the clock when a free place is looked for.</summary>
    List<SKRect> TakenOn(nint monitor, WidgetWindow? but, bool clock)
    {
        var room = WorkArea(monitor);
        double s = WidgetScale(monitor);
        SKRect Of(double x, double y, double w, double h) => SKRect.Create((float)((x - room.Left) / s), (float)((y - room.Top) / s), (float)(w / s), (float)(h / s));
        var all = _widgets.Where(o => o != but && !o.Goes && !o.Lifted && o.Monitor == monitor).Select(o => Of(o.ToX, o.ToY, o.ToW, o.ToH)).ToList();
        if (clock && _desks.Find(o => o.Monitor == monitor && !o.Goes) is { New.Image: { } c } desk) all.Add(Of(desk.ToX - c.Width / 2.0, desk.ToY - c.Height / 2.0, c.Width, c.Height));
        return all;
    }

    string ScreenName(nint monitor) => _screens.IndexOf(monitor) is var i and > 0 && i < Settings.ScreensHere.Length ? Settings.ScreensHere[i] : "";

    void AddFree(string kind)
    {
        if (_screens.Count == 0) ReadScreens();
        nint on = _screens.Contains(_monitor) ? _monitor : _screens[0];
        var (wide, high) = RoomOf(on);
        int size = NotchView.WidgetFirst(kind);
        var (x, y) = WidgetGrid.Free(NotchView.WidgetSize(size), TakenOn(on, null, true), wide, high);
        settings.Widgets.Add(new(NewName(), kind, size, x, y, ScreenName(on)));
        Changed();
    }

    void Changed()
    {
        settings.Save();
        _widgetsAt = 0;
        _dirty = true;
    }

    void Replace(Widget was, Widget now)
    {
        int i = settings.Widgets.FindIndex(w => w.Id == was.Id);
        if (i >= 0) settings.Widgets[i] = now;
        Changed();
    }

    // ---- drawing ----

    /// <summary>Draws it again if anything on it is another one. Says whether it did.</summary>
    bool DrawnAgain(WidgetWindow d, DateTime time, double now, bool moved, bool bends, double dt)
    {
        bool touched = d.Touch.Step(d.Over, d.Held, dt, _view.Calm);
        LoadPhoto(d);
        if (d.Waits) return false;
        bool moves = moved || bends || d == _carried, shines = LookBehind(d, now, moved) | bends | d.Rough && !moves;
        int looks = _view.WidgetLooks(d.Is, time), surface = _view.WidgetSurface(d.Is);
        var h = new HashCode();
        h.Add((surface, settings.Gradient, settings.GradientA, settings.GradientB, settings.Tint, settings.Back));
        h.Add(d.Photo);
        h.Add((d.Is.Colour, d.Is.Zoom));
        if (surface == 5) { h.Add(_view.WidgetMusic); h.Add(_wallColour); }
        var drawn = (looks, h.ToHashCode(), d.Scale);
        if ((d.Is.Kind == "timer" ? _view.Timer : d.Is.Kind == "focus" ? _view.FocusLap : null) is { Running: true } counting)
        {
            _widgetWait = Math.Min(_widgetWait, (int)(counting.Left(DateTime.UtcNow).TotalMilliseconds % 1000) + 8);
            if (d.New != null && looks != d.Drawn.Looks && !InSight(d)) return false;
        }
        if (d.Is.Kind == "lyrics" && _view.NextLine(time) is { } next)
        {
            _widgetWait = Math.Min(_widgetWait, (int)(next * 1000) + 15);
            // Behind other windows it isn't drawn for every line, but it is as soon as it can be seen again.
            if (d.New != null && looks != d.Drawn.Looks && _view.WidgetBones(d.Is, time) == d.Bones && !InSight(d)) return false;
        }
        if (d.New != null && drawn == d.Drawn && !touched)
        {
            // Glass that moves shows another part of the wallpaper each time. On a slow PC that's done less often.
            d.Late |= shines;
            if (!d.Late || now - d.ShoneAt < 2 * d.ShoneFor) { _widgetsMove |= d.Late; return false; }
        }
        d.Late = false;
        double begun = Now;
        bool other = d.New != null && drawn != d.Drawn;
        // Letters that are typed, seconds that pass and a slider that is held show at once. Everything else blends over.
        int bones = _view.WidgetBones(d.Is, time);
        bool blends = other && now - d.DrawnAt > 1.3 && drawn.Item3 == d.Drawn.Scale && (bones != d.Bones || drawn.Item2 != d.Drawn.Plate);
        d.Bones = bones;
        if (other) d.DrawnAt = now;
        if (other) { d.Old?.Dispose(); (d.Old, d.OldSize, d.Mix) = blends ? (d.New, d.NewSize, 0) : (null, default, 1); }
        if (!blends) d.New?.Dispose();
        // The glass gets longer and thinner, and what is on it stays as it is, in the middle.
        var (size, (wide, high)) = (d.Base, d.Shape);
        var plate = new SKSize((float)(size.Width * wide), (float)(size.Height * high));
        var (dx, dy) = ((plate.Width - size.Width) / 2, (plate.Height - size.Height) / 2);
        var dots = new SKSize((float)(plate.Width * d.Unit), (float)(plate.Height * d.Unit));
        using var pen = new SKPictureRecorder();
        var g = pen.BeginRecording(new SKRect(0, 0, dots.Width, dots.Height));
        g.Scale((float)d.Unit);
        var box = SKRect.Create((float)((d.X - d.BehindOf.Left) / d.Unit) - dx, (float)((d.Y - d.BehindOf.Top) / d.Unit) - dy, plate.Width, plate.Height);
        _view.DrawWidgetPlate(g, d.Is, plate, box, d.Behind, _wallColour, bends ? d.Wobble.Turned : 0, moves);
        d.Rough = moves && surface is 2 or 3 && d.Behind != null;
        g.Translate(dx, dy);
        d.Spots.Clear();
        _view.DrawWidget(g, d.Is, time, d.Photo, d.Touch, d.Spots);
        (d.New, d.NewSize, d.Drawn, d.ShoneAt, d.ShoneFor) = (pen.EndRecording(), dots, drawn, now, Now - begun);
        return true;
    }

    void PaintWidget(WidgetWindow d, bool all)
    {
        if (d.New == null) return;
        var (wide, high) = d.Shape;
        // In the hand it is a little larger.
        double large = 1 + 0.04 * d.Lift * d.Lift * (3 - 2 * d.Lift);
        (wide, high) = (wide * large, high * large);
        int w = Math.Max(1, (int)Math.Round(d.W * wide)), h = Math.Max(1, (int)Math.Round(d.H * high)), x = (int)Math.Round(d.X - d.W * (wide - 1) / 2), y = (int)Math.Round(d.Y - d.H * (high - 1) / 2);
        double k = Math.Clamp(d.Seen, 0, 1);
        k = k * k * (3 - 2 * k);
        if (all)
        {
            if (!Easel(w, h)) return;
            _onEasel = null;
            var g = _easel.Surface!.Canvas;
            g.Save();
            g.ClipRect(new SKRect(0, 0, w, h));
            g.Clear(SKColors.Black.WithAlpha(0));
            float grown = _view.Calm ? 1 : (float)((0.94 + 0.06 * k) * (1 - 0.02 * d.Press));
            g.Scale(grown, grown, w / 2f, h / 2f);
            // The old one stays whole below the new one, so nothing shines through while they change.
            if (d.Old != null && d.Mix < 1)
            {
                // With nothing behind it the old one would stay in sight between the new letters, so it goes as the new one comes.
                if (NotchView.WidgetBare(d.Is.Kind))
                {
                    using var less = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * (1 - d.Mix * d.Mix * (3 - 2 * d.Mix)))) };
                    g.SaveLayer(less);
                    Put(d.Old, d.OldSize);
                    g.Restore();
                }
                else Put(d.Old, d.OldSize);
                using var p = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * d.Mix * d.Mix * (3 - 2 * d.Mix))) };
                g.SaveLayer(p);
                Put(d.New, d.NewSize);
                g.Restore();
            }
            else Put(d.New, d.NewSize);
            if (d.Touch.Light > 0.004)
            {
                using var shape = NotchView.WidgetShape((float)(w / d.Unit), (float)(h / d.Unit));
                g.Scale((float)d.Unit);
                NotchView.Glint(g, d.Touch.At, shape, d.Touch.Light);
            }
            else if (d.Glow > 0.004 && !NotchView.WidgetBare(d.Is.Kind))
            {
                using var shape = NotchView.WidgetShape((float)(w / d.Unit), (float)(h / d.Unit));
                using var light = new SKPaint { Color = SKColors.White.WithAlpha((byte)(14 * d.Glow)), IsAntialias = true };
                g.Scale((float)d.Unit);
                g.DrawPath(shape, light);
            }
            g.Restore();
            if (d.Lit)
            {
                g.Save();
                g.Scale((float)d.Unit);
                NotchView.WipeEdge(g, new((float)((_wipeAt.X - x) / d.Unit), (float)((_wipeAt.Y - y) / d.Unit)), (float)(WipeEdge / d.Unit), _view.WipePart, SKRect.Create((float)(w / d.Unit), (float)(h / d.Unit)), SKBlendMode.SrcATop);
                g.Restore();
            }
            if (d.Cross > 0) NotchView.DrawCross(g, NotchView.CrossAt(w, (float)d.Scale), (float)d.Scale, d.Cross);
            g.Flush();
            var at = new Pt { X = x, Y = y };
            var size = new Sz { W = w, H = h };
            var from = new Pt();
            var blend = new Blend { Alpha = (byte)Math.Round(255 * k), Format = 1 };
            UpdateLayeredWindow(d.Hwnd, 0, ref at, ref size, _easel.Dc, ref from, 0, ref blend, 2);

            void Put(SKPicture picture, SKSize drawn)
            {
                g.Save();
                g.Scale(w / drawn.Width, h / drawn.Height);
                g.DrawPicture(picture);
                g.Restore();
            }
        }
        else SetWindowPos(d.Hwnd, 0, x, y, 0, 0, 0x1 | 0x4 | 0x10);
        PaintShade(d, x, y, w, h, (int)Math.Round(255 * k));
        if (!d.Shown) { foreach (nint one in new[] { d.Hwnd, d.Shade }) SetWindowPos(one, 0, 0, 0, 0, 0, KeepPlace | 0x4 | 0x40); d.Shown = true; }
    }

    void PaintShade(WidgetWindow d, int x, int y, int w, int h, int alpha)
    {
        if (NotchView.WidgetBare(d.Is.Kind)) return; // its letters have their own
        int of = Surfaces.Real(_view.WidgetSurface(d.Is), d.Behind);
        bool drop = Surfaces.Flows(of);
        int room = (int)Math.Round((drop ? 40 : WidgetShade) * d.Scale), down = (int)Math.Round(((drop ? Surfaces.DropDown : ShadeDown) + 8 * d.Lift) * d.Scale);
        var at = new Pt { X = x - room, Y = y - room + down };
        var size = new Sz { W = w + 2 * room, H = h + 2 * room };
        var now = (w, h, alpha, room, of, d.Lift);
        if (now == d.ShadeIs) { SetWindowPos(d.Shade, 0, at.X, at.Y, 0, 0, 0x1 | 0x4 | 0x10); return; }
        if (!Easel(size.W, size.H)) return;
        d.ShadeIs = now;
        _onEasel = null;
        var g = _easel.Surface!.Canvas;
        g.Save();
        g.ClipRect(new SKRect(0, 0, size.W, size.H));
        g.Clear(SKColors.Black.WithAlpha(0));
        g.Translate(room, room);
        g.Scale((float)d.Unit);
        using (var shape = NotchView.WidgetShape((float)(w / d.Unit), (float)(h / d.Unit)))
        {
            // Not below the widget itself, or it would be darker while that fades in.
            g.Translate(0, drop ? -Surfaces.DropDown : -ShadeDown);
            Surfaces.Shade(g, shape, of, drop ? 1 : 0.64 + 0.3 * d.Lift);
        }
        g.Restore();
        g.Flush();
        var from = new Pt();
        var blend = new Blend { Alpha = (byte)alpha, Format = 1 };
        UpdateLayeredWindow(d.Shade, 0, ref at, ref size, _easel.Dc, ref from, 0, ref blend, 2);
    }

    // ---- numbers ----

    /// <summary>Whether any of it can be seen, or whether windows are in front of all of it.</summary>
    static bool InSight(WidgetWindow d)
    {
        if (!d.Shown) return false;
        for (int i = 0; i < 9; i++)
            if (WindowFromPoint(new Pt { X = (int)(d.X + d.W * (0.12 + 0.38 * (i % 3))), Y = (int)(d.Y + d.H * (0.12 + 0.38 * (i / 3))) }) == d.Hwnd) return true;
        return false;
    }

    /// <summary>How busy the PC is: a few times a minute for the desktop, and more often while its card is looked at.</summary>
    void WidgetCards(double now)
    {
        if (now < _widgetLoadAt || _locked || _quit) return;
        // The cards in Settings show how busy it is, too.
        bool card = _winShown && _win?.OnWidgetsPage == true;
        _widgetLoadAt = now + (card ? 1.5 : 1);
        // One was put there while a song was already playing.
        if (_view.Sung == null && !settings.Lyrics && settings.Widgets.Any(w => w.Kind == "lyrics")) ReadLyrics();
        bool lines = _widgets.Any(d => d.Is.Kind is "performance" or "network" && !d.Goes && InSight(d));
        if (!card)
        {
            if (!lines && !_widgets.Any(d => d.Is.Kind is "pc" or "rings" && !d.Goes && InSight(d))) return;
            // How busy it is comes from two looks. After a while without any, the first one says nothing yet.
            bool cold = now - _widgetLoadLast > 40;
            _widgetLoadAt = now + (cold ? 1.5 : lines ? 3 : 15);
        }
        double since = now - _widgetLoadLast;
        _widgetLoadLast = now;
        ReadLoad();
        if (lines) ReadPast(since);
    }

    /// <summary>One more point for the lines of the performance widget. After a while in which nobody saw them they begin again.</summary>
    void ReadPast(double since)
    {
        var past = _view.PcPast;
        if (since > 12) { past.Clear(); _netWas = default; }
        if (since > 40) return; // this reading is of all the time since the last one
        past.Add(_view.Load.Cpu, _view.More.Gpu, _view.Load.Memory);
        if (_netBusy || !_widgets.Any(d => (d.Is is { Kind: "performance", Size: 1 } || d.Is.Kind == "network") && !d.Goes)) return;
        _netBusy = true;
        Task.Run(() =>
        {
            (long Down, long Up) now = default;
            try
            {
                // Only what leads somewhere, or a virtual one would count everything twice.
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
                    if (n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) && n.GetIPProperties().GatewayAddresses.Count > 0)
                    { var s = n.GetIPStatistics(); now = (now.Down + s.BytesReceived, now.Up + s.BytesSent); }
            }
            catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException) { }
            Later(() =>
            {
                _netBusy = false;
                double at = Now, for_ = at - _netWas.At;
                if (_netWas.At > 0 && for_ is > 0.5 and < 20 && now.Down >= _netWas.Down && now.Up >= _netWas.Up) past.Net = ((now.Down - _netWas.Down) / for_, (now.Up - _netWas.Up) / for_);
                _netWas = (at, now.Down, now.Up);
            });
        });
    }
    (double At, long Down, long Up) _netWas;
    bool _netBusy;

    // ---- pictures ----

    void LoadPhoto(WidgetWindow d)
    {
        if (d.Is.Kind != "photo") return;
        if (Slideshow.Read(d.Is.More) is (var folder, > 0 and var seconds)) { LoadSlide(d, folder, seconds); return; }
        d.Slides = null;
        int w = (int)Math.Round(d.Size.Width * d.Scale), h = (int)Math.Round(d.Size.Height * d.Scale);
        var (file, of) = (d.Is.More, $"{d.Is.More}|{w}|{h}");
        if (of == d.PhotoOf) return;
        d.PhotoOf = of;
        if (file == "") { d.Photo = null; return; }
        d.Waits = d.Photo == null && d.New == null;
        Task.Run(() =>
        {
            SKImage? read = null;
            try { read = NotchView.ReadPhoto(file, w, h); } catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
            Later(() =>
            {
                d.Waits = false;
                if (d.PhotoOf != of) return;
                d.Photo = read;
                if (read != null) _view.WidgetPhotos[file] = read;
                foreach (var old in _view.WidgetPhotos.Keys.Where(k => settings.Widgets.All(o => o.More != k)).ToArray()) _view.WidgetPhotos.Remove(old);
            });
        });
    }

    void ChoosePhoto(Widget w)
    {
        Close();
        var t = new Thread(() =>
        {
            string? file = null;
            try { file = Wall.Ask("Choose a picture"); } catch (Exception e) when (e is COMException or IOException) { }
            if (file != null) Later(() => { if (settings.Widgets.Find(o => o.Id == w.Id) is { } now) Replace(now, now with { More = file }); });
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    // ---- the wallpaper behind them ----

    /// <summary>The wallpaper of each screen, at that screen's size. Only kept while something needs it.</summary>
    Dictionary<nint, SKImage> _wallNow = [];
    double _wallNeeded = -99;
    int _wallTurn;
    /// <summary>There is no picture on the desktop, just a colour, or it can't be read.</summary>
    bool _wallLess;
    bool _wallsFresh = true, _wallReads;
    SKColor _wallColour;

    /// <summary>
    /// Makes what a surface needs to let the wallpaper shine through, from the part of it around the widget.
    /// Null says that there is no glass.
    /// </summary>
    static object? Prepare(SKImage part, double scale, int surface) => new Behind(part, (float)scale).Ready(surface);

    /// <summary>Follows what is behind the widget. Says whether that is another one now.</summary>
    bool LookBehind(WidgetWindow d, double now, bool moved)
    {
        int surface = _view.WidgetSurface(d.Is);
        bool glass = surface is 2 or 3 && NotchView.WidgetClear(d.Is.Kind);
        if (!glass)
        {
            if (surface == 5 && !NotchView.WidgetBare(d.Is.Kind) && _view.WidgetMusic == null && (_wallTurn == 0 || _wallsFresh)) ReadWalls(now);
            if (d.Behind == null) return false;
            (d.Behind as IDisposable)?.Dispose();
            (d.Behind, d.BehindKey) = (null, default);
            return false;
        }
        var on = MonitorRect(d.Monitor);
        var here = SKRect.Create((float)d.X, (float)d.Y, (float)d.W, (float)d.H);
        var needed = SKRect.Inflate(here, (float)(30 * d.Scale), (float)(30 * d.Scale));
        needed.Intersect(new SKRect(on.Left, on.Top, on.Right, on.Bottom));
        var key = (d.Monitor, _wallTurn, surface, d.Unit);
        bool moves = d == _carried || d.X != d.ToX || d.Y != d.ToY;
        if (!_wallsFresh && d.BehindKey == key && d.BehindOf.Contains(needed)) { if (moves) _wallNeeded = now; return moved; }
        if (_wallsFresh || !_wallNow.TryGetValue(d.Monitor, out var wall))
        {
            if (_wallsFresh || !_wallLess) ReadWalls(now);
            return moved && d.Behind != null;
        }
        _wallNeeded = now;
        // While it's carried it's taken larger, so that it lasts for a while.
        float more = (float)((moves ? 180 : 48) * d.Scale);
        var part = SKRect.Inflate(here, more, more);
        part.Intersect(new SKRect(on.Left, on.Top, on.Right, on.Bottom));
        if (part.Width < 8 || part.Height < 8) return false;
        var cut = SKRectI.Round(part);
        using var piece = wall.Subset(SKRectI.Create(cut.Left - on.Left, cut.Top - on.Top, Math.Min(cut.Width, on.Right - cut.Left), Math.Min(cut.Height, on.Bottom - cut.Top)));
        if (piece == null) return false;
        (d.Behind as IDisposable)?.Dispose();
        (d.Behind, d.BehindOf, d.BehindKey) = (Prepare(piece, d.Unit, surface), cut, key);
        return true;
    }

    void ReadWalls(double now)
    {
        _wallNeeded = now;
        if (_wallReads) return;
        (_wallReads, _wallsFresh) = (true, false);
        var screens = Monitors().Select(m => (Monitor: m, Room: MonitorRect(m))).ToArray();
        var t = new Thread(() =>
        {
            var made = new Dictionary<nint, SKImage>();
            try
            {
                var files = Wall.Each();
                foreach (var (monitor, r) in screens)
                {
                    var file = files.FirstOrDefault(f => f.Screen.Equals(r)).File ?? files.FirstOrDefault().File;
                    if (file is { Length: > 0 } && File.Exists(file) && Wallpapers.Read(file, r.Right - r.Left, r.Bottom - r.Top) is { } picture) made[monitor] = picture;
                    // A desktop of just a color has glass too, like the notch.
                    else if (string.IsNullOrEmpty(file))
                    {
                        using var plain = SKSurface.Create(new SKImageInfo(r.Right - r.Left, r.Bottom - r.Top));
                        plain.Canvas.Clear(Wall.Of(r).Colour);
                        made[monitor] = plain.Snapshot();
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or ArgumentException) { }
            var colour = NotchView.ColourOf(made.Values.FirstOrDefault());
            Later(() =>
            {
                foreach (var old in _wallNow.Values) old.Dispose();
                (_wallNow, _wallColour, _wallReads, _wallNeeded) = (made, colour, false, Now);
                _wallLess = made.Count < screens.Length;
                _wallTurn++;
            });
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    /// <summary>A whole screen takes 8 MB and more, so it goes again soon after.</summary>
    void WallsKept(double now)
    {
        if (_wallNow.Count == 0 || now - _wallNeeded < 6) return;
        foreach (var old in _wallNow.Values) old.Dispose();
        _wallNow = [];
    }

    // ---- pointer ----

    Hot WidgetHit(WidgetWindow d, Pt p)
    {
        float x = (float)((p.X - d.X) / d.Unit), y = (float)((p.Y - d.Y) / d.Unit);
        for (int i = d.Spots.Count - 1; i >= 0; i--) if (d.Spots[i].Area.Contains(x, y)) return d.Spots[i].Hot;
        return default;
    }

    nint WidgetSaid(nint hwnd, uint msg, nint w, nint l)
    {
        if (msg == 0x21) return 3; // clicking never activates it, and the click counts
        if (msg == 0x10) return 0;
        if (_widgets.Find(o => o.Hwnd == hwnd) is not { } d) return DefWindowProcW(hwnd, msg, w, l);
        GetCursorPos(out var p);
        switch (msg)
        {
            case 0x20: SetCursor(d.Over != default || OnCross(d, p) ? _hand : _arrow); return 1;
            case 0x201: case 0x203:
                if (d.Goes) return 0;
                if (OnCross(d, p)) { d.Crossing = true; SetCapture(hwnd); return 0; }
                d.Held = d.Over = WidgetHit(d, p);
                (_widgetDownAt, _carryFrom) = (p, new Pt { X = p.X - (int)d.X, Y = p.Y - (int)d.Y });
                SetCapture(hwnd);
                _widgetPressed = d;
                return 0;
            case 0x200:
                d.Hovered = true;
                if (d.Crossing) return 0;
                if (_carried == d) { Carry(d, p); return 0; }
                if (_widgetPressed == d)
                {
                    if (!settings.WidgetsLocked && Math.Abs(p.X - _widgetDownAt.X) + Math.Abs(p.Y - _widgetDownAt.Y) > 6 * d.Scale) { d.Held = d.Over = default; Lift(d, false); Carry(d, p); return 0; }
                    // Like any button, it lets go while the pointer is somewhere else.
                    var on = WidgetHit(d, p);
                    if (on != d.Over) d.Over = on;
                    return 0;
                }
                d.Over = WidgetHit(d, p);
                d.Touch.At = new((float)((p.X - d.X) / d.Unit), (float)((p.Y - d.Y) / d.Unit));
                var t = new Native.Track { Size = sizeof(Native.Track), Flags = 2, Hwnd = hwnd };
                TrackMouseEvent(ref t);
                return 0;
            case 0x2A3: (d.Over, d.Hovered) = (default, false); return 0;
            case 0x202:
                if (d.Crossing)
                {
                    d.Crossing = false;
                    ReleaseCapture();
                    if (OnCross(d, p) && !d.Goes) DropWidget(d.Is.Id, d.Is.Kind);
                    return 0;
                }
                if (_carried == d) { ReleaseCapture(); Drop(d, p); return 0; }
                if (_widgetPressed != d) return 0;
                var hot = d.Held;
                (_widgetPressed, d.Held) = (null, default);
                ReleaseCapture();
                if (hot != default && WidgetHit(d, p) == hot) Do_(d, hot);
                return 0;
            case 0x215:
                if (l == hwnd) return 0;
                d.Crossing = false;
                (d.Held, _widgetPressed) = (default, null);
                if (_carried == d) Drop(d, p); // something else took the mouse, so it stays where it is
                return 0;
            case 0x205: if (_carried == null) WidgetMenu(d); return 0;
        }
        return DefWindowProcW(hwnd, msg, w, l);
    }
    WidgetWindow? _widgetPressed;

    /// <summary>The × takes the click only once it can be seen.</summary>
    static bool OnCross(WidgetWindow d, Pt p) => d.Cross > 0.3 && NotchView.OnCross((float)(p.X - d.X), (float)(p.Y - d.Y), (float)d.W, (float)d.Scale);

    void Do_(WidgetWindow d, Hot hot)
    {
        if (hot.What == Do.OwnWall) { ChoosePhoto(d.Is); return; }
        if (hot.What is not (Do.Page or Do.Weather)) { Act(hot, 0); _dirty = true; return; }
        Tuck(false);
        Act(hot, 0);
        // The numbers of this PC are on the third part of the controls.
        if (hot is { What: Do.Page, Which: (int)Page.Quick }) _view.ControlsPart = d.Is.Kind is "pc" or "performance" or "rings" ? 2 : 0;
        if (d.Is.Kind is "todo" or "timer") _view.TimerMode = d.Is.Kind == "todo" ? 2 : 0;
        Open(null, 4);
        _dirty = true;
    }

    // ---- carrying ----

    void Lift(WidgetWindow d, bool isNew)
    {
        (_carried, _widgetPressed, _carriedNew, d.Lifted) = (d, null, isNew, true);
        // In front of everything while it's in the hand, so it can come out of the notch.
        SetWindowPos(d.Hwnd, -1, 0, 0, 0, 0, KeepPlace);
    }

    void Carry(WidgetWindow d, Pt p) => (d.ToX, d.ToY, d.Monitor) = (p.X - _carryFrom.X, p.Y - _carryFrom.Y, MonitorFromPoint(p, 2));

    void Drop(WidgetWindow d, Pt p)
    {
        if (_carried != d) return; // giving the mouse back tells the window once more
        (_carried, d.Lifted) = (null, false);
        if (!_view.Calm && Surfaces.Flows(Surfaces.Real(_view.WidgetSurface(d.Is), d.Behind))) d.Wobble.Land();
        SetWindowPos(d.Hwnd, -2, 0, 0, 0, 0, KeepPlace);
        if (!_desktopUp) SetWindowPos(d.Hwnd, 1, 0, 0, 0, 0, KeepPlace);
        _reorder = true;
        KeepBehind();
        var (vx, vy) = InView(p);
        var (w, h) = _view.Goal;
        if (_carriedNew && _view.Open && Math.Abs(vx) < w / 2 && vy < h) { d.Goes = true; return; } // let go where it came from
        nint on = MonitorFromPoint(p, 2);
        if (!_screens.Contains(on)) ReadScreens();
        if (!_screens.Contains(on)) on = _screens[0];
        var room = WorkArea(on);
        double s = WidgetScale(on);
        // The pointer holds the same spot of it on a screen with another scale.
        double x = (p.X - room.Left) / s - _carryFrom.X / d.Scale, y = (p.Y - room.Top) / s - _carryFrom.Y / d.Scale;
        var (wide, high) = RoomOf(on);
        (x, y) = WidgetGrid.Settle(x, y, d.Size, TakenOn(on, d, false), wide, high);
        var now = d.Is with { X = x, Y = y, Screen = ScreenName(on) };
        d.Is = now;
        PutWidget(d, on, x, y);
        if (_carriedNew) { settings.Widgets.Add(now); Changed(); } else Replace(now, now);
    }

    /// <summary>One comes out of the notch and hangs on the pointer.</summary>
    void TakeOut(int kind, Pt p)
    {
        _down = _view.Pressed = default;
        ReleaseCapture();
        var name = NotchView.WidgetKinds[kind];
        if (AddWidget(new(NewName(), name, NotchView.WidgetFirst(name), 0, 0)) is not { } d) return;
        nint on = MonitorFromPoint(p, 2);
        double s = WidgetScale(on);
        (d.Monitor, d.Scale) = (on, s);
        (d.W, d.H) = (d.ToW, d.ToH) = (Math.Round(d.Size.Width * s), Math.Round(d.Size.Height * s));
        _carryFrom = new Pt { X = (int)(d.W / 2), Y = (int)(d.H / 2) };
        (d.X, d.Y) = (d.ToX, d.ToY) = (p.X - _carryFrom.X, p.Y - _carryFrom.Y);
        Lift(d, true);
        SetCapture(d.Hwnd);
    }

    /// <summary>A click on a card: one of them comes, or the one that is there goes.</summary>
    void PickWidget(int n)
    {
        if (n is NotchView.WidgetsBack or NotchView.WidgetsOn) { _view.MoreWidgets(n == NotchView.WidgetsOn); return; }
        if ((uint)n >= (uint)NotchView.WidgetKinds.Length) return;
        var kind = NotchView.WidgetKinds[n];
        int there = settings.Widgets.FindLastIndex(w => w.Kind == kind);
        if (there < 0) { AddFree(kind); return; }
        DropWidget(settings.Widgets[there].Id, kind);
    }

    void LockWidgets()
    {
        settings.WidgetsLocked = !settings.WidgetsLocked;
        settings.Save();
        Did(settings.WidgetsLocked ? "Widgets are locked" : "Widgets can be moved", Row("Lock widgets"));
    }

    // ---- right-click ----

    void WidgetMenu(WidgetWindow d)
    {
        var w = d.Is;
        nint menu = CreatePopupMenu(), sizes = CreatePopupMenu(), surfaces = CreatePopupMenu(), towns = CreatePopupMenu();
        bool photo = w.Kind == "photo", bare = NotchView.WidgetBare(w.Kind), world = w.Kind == "worldclock";
        void Item(nint to, int id, string text, bool ticked = false) => AppendMenuW(to, ticked ? 8u : 0, id, text);
        for (int i = 0; i < NotchView.WidgetSizes.Length; i++) Item(sizes, 10 + i, NotchView.WidgetSizes[i], w.Size == i);
        Item(surfaces, 20, "Same as everything", w.Surface == null);
        AppendMenuW(surfaces, 0x800, 0, null);
        for (int i = 0; i < Surfaces.Names.Length; i++) Item(surfaces, 21 + i, Surfaces.Names[i], w.Surface == i);
        AppendMenuW(menu, 0x10, sizes, "Size");
        if (world)
        {
            var on = NotchView.TownsOf(w.More);
            for (int i = 0; i < NotchView.WorldTowns.Length; i++) Item(towns, 100 + i, NotchView.WorldTowns[i].Name, on.Contains(NotchView.WorldTowns[i]));
            AppendMenuW(menu, 0x10, towns, "Cities (up to three)");
        }
        var (_, every) = photo ? Slideshow.Read(w.More) : default;
        nint often = every > 0 ? CreatePopupMenu() : 0;
        for (int i = 0; often != 0 && i < Slideshow.Every.Length; i++) Item(often, 90 + i, Slideshow.Every[i].Name, Slideshow.Every[i].Seconds == every);
        nint zooms = CreatePopupMenu(), cards = CreatePopupMenu(), inks = CreatePopupMenu();
        for (int i = 0; i < NotchView.Zooms.Length; i++) Item(zooms, 40 + i, NotchView.Zooms[i] + "%", w.Zoom == NotchView.Zooms[i]);
        Item(cards, 50, "None", w.Colour < 0);
        Item(inks, 70, "White", w.Ink < 0);
        for (int i = 0; i < NotchView.Paints.Length; i++) { Item(cards, 51 + i, NotchView.Paints[i].Name, w.Colour == NotchView.Paints[i].Rgb); Item(inks, 71 + i, NotchView.Paints[i].Name, w.Ink == NotchView.Paints[i].Rgb); }
        AppendMenuW(menu, 0x10, zooms, "Scale");
        if (!bare && !photo) AppendMenuW(menu, 0x10, cards, "Card color");
        if (!photo) AppendMenuW(menu, 0x10, inks, "Text color");
        Item(menu, 5, "Back to how it came");
        Item(menu, 6, "Customize...");
        if (photo) { Item(menu, 3, "Choose a picture..."); Item(menu, 7, "Choose a folder...", every > 0); if (often != 0) AppendMenuW(menu, 0x10, often, "Change every"); } else if (!bare) AppendMenuW(menu, 0x10, surfaces, "Surface");
        AppendMenuW(menu, 0x800, 0, null);
        Item(menu, 1, "Lock widgets", settings.WidgetsLocked);
        Item(menu, 4, "More widgets...");
        AppendMenuW(menu, 0x800, 0, null);
        Item(menu, 2, "Remove");
        GetCursorPos(out var p);
        SetForegroundWindow(_hwnd); // or the menu wouldn't close when clicking elsewhere
        _menu = true;
        int chosen = TrackPopupMenu(menu, 0x100 | 0x2, p.X, p.Y, 0, _hwnd, 0);
        _menu = false;
        PostMessageW(_hwnd, 0, 0, 0);
        DestroyMenu(menu);
        // One that isn't part of the menu doesn't go with it.
        if (photo || bare) DestroyMenu(surfaces);
        if (!world) DestroyMenu(towns);
        if (bare || photo) DestroyMenu(cards);
        if (photo) DestroyMenu(inks);
        d.Over = default;
        // It may have changed while the menu was open.
        if (settings.Widgets.Find(o => o.Id == w.Id) is not { } now) return;
        switch (chosen)
        {
            case 1: LockWidgets(); break;
            case 2: DropWidget(w.Id, w.Kind); break;
            case 3: ChoosePhoto(now); break;
            case 4: ShowDesktop(); break;
            case >= 10 and < 13: Restyle(now, now with { Size = chosen - 10 }); break;
            case >= 40 and < 40 + 8: Restyle(now, now with { Zoom = NotchView.Zooms[chosen - 40] }); break;
            case >= 50 and < 70: Restyle(now, now with { Colour = chosen == 50 ? -1 : NotchView.Paints[chosen - 51].Rgb }); break;
            case >= 70 and < 90: Restyle(now, now with { Ink = chosen == 70 ? -1 : NotchView.Paints[chosen - 71].Rgb }); break;
            case 5: Restyle(now, NotchView.Plain_(now)); break;
            case 6:
                _view.Styled = now.Id;
                ShowDesktop();
                // The window keeps its own choice of which widget it shows.
                if (_win != null) (_win.Styled, _winDirty) = (now.Id, true);
                break;
            case 7: ChooseFolder(now); break;
            case >= 90 and < 94: Replace(now, now with { More = Slideshow.Keep(Slideshow.Read(now.More).Path, Slideshow.Every[chosen - 90].Seconds) }); break;
            case 20: Replace(now, now with { Surface = null }); break;
            case > 20 and < 30: Replace(now, now with { Surface = chosen - 21 }); break;
            case >= 100 when chosen - 100 < NotchView.WorldTowns.Length: Replace(now, now with { More = NotchView.TickTown(now.More, chosen - 100) }); break;
        }
    }

    /// <summary>In another size it may not fit any more where it is, so it finds the nearest place that does.</summary>
    void Restyle(Widget was, Widget now)
    {
        if (NotchView.SizeOf(was) != NotchView.SizeOf(now) && _widgets.Find(o => o.Is.Id == was.Id && !o.Goes) is { } d && _screens.Count > 0)
        {
            var (wide, high) = RoomOf(d.Monitor);
            var room = WorkArea(d.Monitor);
            var (x, y) = WidgetGrid.Settle((d.ToX - room.Left) / d.Scale, (d.ToY - room.Top) / d.Scale, NotchView.SizeOf(now), TakenOn(d.Monitor, d, false), wide, high);
            now = now with { X = x, Y = y, Screen = ScreenName(d.Monitor) };
        }
        Replace(was, now);
    }
}

static unsafe partial class Wall
{
    /// <summary>The picture on each screen. The old way knows only one for all of them, under an empty screen.</summary>
    public static List<(Rc Screen, string File)> Each()
    {
        var all = new List<(Rc, string)>();
        if (Ask4() is { } w && w.GetMonitorDevicePathCount(out uint count) == 0)
            for (uint i = 0; i < count; i++)
                if (w.GetMonitorDevicePathAt(i, out nint m) == 0 && Take(m) is { Length: > 0 } monitor && w.GetWallpaper(monitor, out nint p) == 0 && Take(p) is { Length: > 0 } file && w.GetMonitorRECT(monitor, out var r) == 0) all.Add((r, file));
        if (all.Count > 0) return all;
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        return key?.GetValue("WallPaper") is string { Length: > 0 } one ? [(default, one)] : [];
    }
}
