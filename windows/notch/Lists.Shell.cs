using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// The window's part in lists: rows that are swiped or carried, several pop-ups, and undo.
sealed unsafe partial class Shell
{
    [StructLayout(LayoutKind.Sequential)] struct GestureConfig { public uint Id, Want, Block; }
    [DllImport("user32.dll")] static extern bool SetGestureConfig(nint hwnd, uint reserved, uint count, ref GestureConfig config, uint size);

    Alert? _toastHeld;
    bool _toastSecond;
    double _downX, _downY;

    /// <summary>Something is in the hand, so the notch stays open.</summary>
    bool RowHeld => _toastHeld != null || _view.Swiping || _view.Carrying || _view.TabInHand;

    /// <summary>A pop-up acts when it is let go of, as it may also be swiped away.</summary>
    void HoldToast(double x, double y)
    {
        (_toastHeld, _toastSecond) = (_view.Toast, _view.OnSecond);
        _view.HitAlert();
        _view.SwipeStart(x, y);
        SetCapture(_hwnd);
        _dirty = true;
    }

    void HoldRow(double x, double y)
    {
        (_downX, _downY) = (x, y);
        // Without a button below it, the mouse still has to stay here.
        if (_view.SwipeStart(x, y) && _down.What == Do.None) SetCapture(_hwnd);
    }

    /// <summary>Whether what moves now is a row, a file or a tab, and nothing else.</summary>
    bool MoveRow(double x, double y)
    {
        if (_view.SwipeMove(x, y))
        {
            _down = _view.Pressed = default;
            _view.HitAlert(false);
            return true;
        }
        if (_toastHeld != null) return true;
        if (_view.TabInHand) { _view.CarryTabTo(x); return true; }
        if (_view.Carrying)
        {
            if (_view.CarryInside(x, y)) { _view.CarryTo(x, y); return true; }
            var path = _carried_;
            _view.CarryEnd(true);
            LoadFiles();
            TakeOutside(path);
            return true;
        }
        if (Math.Max(Math.Abs(x - _downX), Math.Abs(y - _downY)) < 6) return false;
        if (_down.What == Do.File && _down.Which < _view.Files.Count)
        {
            int n = _down.Which;
            _carried_ = _view.Files[n].Path;
            _down = _view.Pressed = default;
            if (!_view.CarryFile(n, _downX, _downY)) TakeOutside(_carried_); else _view.CarryTo(x, y);
            return true;
        }
        if (_down.What == Do.Page && _downY < 46 && _view.CarryTab(_down.Which, _downX)) { (_tabsWas, _tabDown) = (settings.Tabs, _down); _down = _view.Pressed = default; _view.CarryTabTo(x); return true; }
        return false;
    }
    string _carried_ = "";
    List<Page>? _tabsWas;
    Hot _tabDown;

    /// <summary>Another app gets the file. Meanwhile Windows keeps the mouse, so the row settles in between.</summary>
    void TakeOutside(string path)
    {
        ReleaseCapture();
        _drop.Own = true;
        double last = Now;
        try { ShelfIcons.DragOut(_hwnd, path, () => { double now = Now; if (_view.Moving && now - last > 0.008) { Frame(Math.Min(0.05, now - last)); last = now; } }); } finally { _drop.Own = false; }
    }

    bool LeaveRow(double x, double y)
    {
        bool swiped = _view.Swiping, carried = _view.Carrying, tab = _view.TabInHand;
        var (toast, second) = (_toastHeld, _toastSecond);
        var does = _view.SwipeEnd();
        _toastHeld = null;
        if (!swiped && !carried && !tab && toast == null) { if (_down.What == Do.None) ReleaseCapture(); return false; }
        _view.HitAlert(false);
        if (carried) { _view.CarryEnd(); settings.Save(); }
        if (tab)
        {
            _view.CarryTabEnd();
            // A click with an unsteady hand is still a click.
            if (settings.Tabs == _tabsWas) Act(_tabDown, x); else settings.Save();
        }
        ReleaseCapture();
        if (swiped) { if (does.What != Do.None) Act(does, 0); return true; }
        if (toast == null || _view.Alert == null) return true;
        if (_view.OnClearAll) { _view.DropToast(NotchView.ClearToasts); return true; }
        // Let go of somewhere else, nothing happens.
        if (_view.Toast != toast || _view.OnSecond != second || y < 0 || Math.Abs(x) > _view.Goal.Width / 2 || y > _view.Goal.Height) return true;
        if (!second) _view.HitAlert();
        _view.DropToast(_view.ToastNow);
        if (!second) Answer(toast);
        return true;
    }

    /// <summary>Something else took the mouse, so everything stays where it is.</summary>
    void LoseRow()
    {
        _toastHeld = null;
        _view.HitAlert(false);
        _view.SwipeEnd(true);
        _view.CarryEnd();
        _view.CarryTabEnd();
    }

    /// <summary>What two fingers on a touchpad swiped far enough.</summary>
    void SwipedByWheel() { if (_view.SwipeDone is { What: not Do.None } does) { Act(does, 0); _dirty = true; } }

    /// <summary>
    /// A finger on a row that can be swiped counts as the mouse there. Everywhere else Windows goes on scrolling with it.
    /// </summary>
    void Touched(nint about)
    {
        // What it starts with: its size, two numbers and the window, and then where the finger is.
        var at = (short*)(about + 8 + IntPtr.Size);
        var (x, y) = InView(new Pt { X = at[0], Y = at[1] });
        var kind = _view.SwipeAt(x, y);
        const uint pan = 4, all = 1, upright = 2, sideways = 4, stops = 8, glides = 16;
        var config = kind switch
        {
            1 => new GestureConfig { Id = pan, Block = all },
            2 => new GestureConfig { Id = pan, Want = all | sideways | stops | glides, Block = upright },
            _ => new GestureConfig { Id = pan, Want = all | upright | sideways | stops | glides }
        };
        SetGestureConfig(_hwnd, 0, 1, ref config, (uint)sizeof(GestureConfig));
    }

    void Undone()
    {
        bool note = _view.Undoes(Page.Note), widgets = _view.Undoes(Page.Desktop);
        if (!_view.Undo()) return;
        settings.Save();
        if (note) SaveNote();
        if (widgets) Changed();
        LoadFiles();
        _view.Clips = _copies.Clips;
        _dirty = true;
    }

    void DropWidget(string id, string kind)
    {
        if (settings.WidgetsLocked) { Did("Widgets are locked", Row("Lock widgets")); return; }
        _view.TakeWidget(id);
        Changed();
        // On its page there is a button for it. Without that, it comes by itself.
        int n = Array.IndexOf(NotchView.WidgetKinds, kind);
        if (!_view.Open && n >= 0) Show(new("", NotchView.WidgetNames[n] + " removed", "It was on your desktop", "undo:", null, "undo", Button: "Undo"), NotchView.UndoFor);
    }

    /// <summary>The pictures of files that are being dragged over the notch.</summary>
    void ShowArriving(string[] paths)
    {
        var few = paths.Take(3).ToArray();
        void Show() { _view.Arriving = [.. few.Select(f => new ShelfFile(f, _icons.GetValueOrDefault(f)))]; _dirty = true; }
        Show();
        var missing = few.Where(f => !_icons.ContainsKey(f)).ToArray();
        if (missing.Length == 0) return;
        Task.Run(() =>
        {
            foreach (var f in missing)
            {
                var icon = ShelfIcons.Load(f);
                if (icon != null) Later(() => { if (!few.SequenceEqual(_view.Arriving.Select(a => a.Path))) { icon.Dispose(); return; } _view.Arriving = [.. _view.Arriving.Select(a => a.Path == f ? a with { Icon = icon } : a)]; _dirty = true; });
            }
        });
    }
}
