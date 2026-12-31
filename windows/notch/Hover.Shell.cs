using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// Pointing at the notch or the dock's edge works only while their window is the one under the pointer. Another program
/// can put a window of its own on top of everything, and it then stays there, unseen. So each time round it's looked at
/// what the pointer is really on.
/// </summary>
sealed partial class Shell
{
    void StayOnTop()
    {
        if (!GetCursorPos(out var p)) return;
        nint under = WindowFromPoint(p);
        uint whose = 0;
        if (under != 0) ThreadOf(under, out whose);
        bool ours = whose == Environment.ProcessId;
        // The word that the pointer left can get lost. The notch would then wait for it and never open again.
        if (_inside && under != _hwnd && _down.What == Do.None && !_menu)
        {
            (_inside, _overSince, _view.Pointer) = (false, -1, null);
            _dirty = true;
        }
        // Not over a menu, a drag, or a game or slide show that has the screen to itself.
        if (ours || _menu || (GetAsyncKeyState(1) & 0x8000) != 0 || Playing()) return;
        if (!_view.Hidden && !_view.Open)
        {
            var (x, y) = InView(p);
            if (Math.Abs(x) < _view.Goal.Width / 2 && y >= 0 && y < _view.Goal.Height) Raise(_hwnd);
        }
        foreach (var d in _docks)
        {
            if (d.View.Gone) continue;
            if (d.Rim != 0 && d.RimAt != null && On(d.Rim)) Raise(d.Rim);
            else if (d.View.Visible && !d.View.Yields && !settings.DockHides && On(d.Hwnd)) Raise(d.Hwnd);
        }

        bool On(nint w) => GetWindowRect(w, out var r) && p.X >= r.Left && p.X < r.Right && p.Y >= r.Top && p.Y < r.Bottom;
        // Above every other window, without moving it or taking the keyboard.
        static void Raise(nint w) => SetWindowPos(w, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10);
    }
}
