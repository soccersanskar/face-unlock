using System.Runtime.InteropServices;
using Microsoft.Win32;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// The window's part in the glass: when it's needed, and which part of the desktop.
sealed unsafe partial class Shell
{
    sealed class Outlook(Backdrop from)
    {
        public readonly Backdrop From = from;
        public Backdrop.Ask? Asked;
        public double Off = -1;
        public Action<Behind?>? Give;
    }
    readonly Dictionary<NotchView, Outlook> _outlooks = [];

    [StructLayout(LayoutKind.Sequential)] struct HighContrast { public int Size, Flags; public nint Name; }
    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")] static extern bool AskContrast(uint what, uint n, ref HighContrast value, uint flags);

    /// <summary>What Windows' settings say about seeing through things. Also called when they change.</summary>
    void ReadSheer()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) Surfaces.Plain = k?.GetValue("EnableTransparency") is 0;
        var high = new HighContrast { Size = sizeof(HighContrast) };
        Surfaces.Contrast = AskContrast(0x42, (uint)high.Size, ref high, 0) && (high.Flags & 1) != 0;
        _dirty = true;
    }

    /// <summary>Asks for the picture behind each notch, only while it's made of something that needs one.</summary>
    void Behold()
    {
        if (settings.Surface is not (2 or 3 or 5) && _outlooks.Count == 0 && _around.Count == 0) return; // black costs nothing
        BeholdOthers();
        One(_view, _hwnd, _screen, _scaleTo, Middle);
        foreach (var t in _twins) One(t.View, t.Hwnd, t.Screen, t.Scale, Side(-1, t.Screen, t.Scale) + (Side(1, t.Screen, t.Scale) - Side(-1, t.Screen, t.Scale)) * t.View.At);
        if (_outlooks.Count > 1)
            foreach (var gone in _outlooks.Keys.Where(v => v != _view && _twins.All(t => t.View != v)).ToArray()) Leave(gone);
    }

    void One(NotchView view, nint hwnd, Rc screen, double scale, double middle)
    {
        bool needed = view.Glassy || settings.Surface == 5;
        _outlooks.TryGetValue(view, out var o);
        if (!needed)
        {
            if (o == null) return;
            // It's still on its way to something else.
            if (o.Off < 0) o.Off = Now;
            if (Now - o.Off > 1) Leave(view);
            return;
        }
        if (o == null)
        {
            Backdrop from = null!;
            from = new(b => Later(() => Shown(view, from, b)), c => Later(() => { foreach (var v in _twins.Select(t => t.View).Append(_view)) v.WallColours = c; }));
            _outlooks[view] = o = new(from);
        }
        o.Off = -1;
        if (_locked || view.Hidden && !view.Visible)
        {
            if (o.Asked != null) o.From.Want(o.Asked = null);
            return;
        }

        // Large enough for where it is going, and once the pointer is there for all of the open notch.
        var (gw, gh) = view.Goal;
        var (ew, eh) = view.Extent;
        double w = Math.Max(gw + 48, ew), h = Math.Max(gh, eh) + 24;
        if (view.Pointer != null || view.Open) (w, h) = (Math.Max(w, NotchView.OpenWidth + 72), Math.Max(h, 280));
        int pw = (int)(Math.Ceiling(w / 64) * 64 * scale), ph = (int)(Math.Ceiling(h / 64) * 64 * scale), left = (int)(Math.Round(middle / 32) * 32) - pw / 2;
        var strip = new Rc { Left = Math.Max(screen.Left, left), Top = screen.Top, Right = Math.Min(screen.Right, left + pw), Bottom = Math.Min(screen.Bottom, screen.Top + ph) };
        if (strip.Right - strip.Left < 8 || strip.Bottom - strip.Top < 8) return;
        bool saving = !view.Power.PluggedIn;
        if (o.Asked is { } a)
        {
            // While it moves it only grows, so that not every frame asks for another one.
            bool same = a.Screen.Equals(screen) && a.Scale == scale && a.Below == hwnd;
            if (same && view.Moving && a.Strip.Left <= strip.Left && a.Strip.Right >= strip.Right && a.Strip.Bottom >= strip.Bottom) strip = a.Strip;
            if (same && a.Strip.Equals(strip) && a.Surface == settings.Surface && a.Saving == saving) return;
        }
        o.From.Want(o.Asked = new(hwnd, screen, scale, strip, settings.Surface, saving));
    }

    void Shown(NotchView view, Backdrop from, Behind b)
    {
        bool still = _outlooks.TryGetValue(view, out var o) && o.From == from && o.Asked is { } a && b.At.X >= a.Screen.Left && b.At.X < a.Screen.Right && b.At.Y == a.Screen.Top;
        if (still) { var old = view.Beneath; view.Beneath = b; old?.Dispose(); }
        else b.Dispose();
        from.Taken();
    }

    void Leave(NotchView view)
    {
        if (_outlooks.Remove(view, out var o)) o.From.Dispose();
        view.Beneath?.Dispose();
        view.Beneath = null;
    }

    void NewWallpaper() { foreach (var o in _outlooks.Values) o.From.Refresh(); foreach (var o in _around.Values) o.From.Refresh(); }

    // ---- the docks and the settings ----

    readonly Dictionary<object, Outlook> _around = [];

    /// <summary>The same for each dock and for the side of the settings' window. The colours are those the notch has.</summary>
    void BeholdOthers()
    {
        bool glass = Surfaces.IsGlass(settings.Surface) && !Surfaces.Plain;
        var tones = _view.SurfaceColours;
        foreach (var d in _docks)
        {
            var v = d.View;
            v.Lights = tones;
            if (!glass || d.Goes || _locked || d.Room.Right <= d.Room.Left) { Drop(d); continue; }
            if (!v.Visible) { Pause(d); continue; }
            // Its bar, and above it as much as the cards of the windows need while they are there.
            var plate = v.Resting(d.View.PanelFor != "");
            var strip = Around(plate, 64);
            strip = new() { Left = Math.Max(d.Screen.Left, d.Room.Left + strip.Left), Top = Math.Max(d.Screen.Top, d.Room.Top + strip.Top), Right = Math.Min(d.Screen.Right, d.Room.Left + strip.Right), Bottom = Math.Min(d.Screen.Bottom, d.Room.Top + strip.Bottom) };
            var room = d.Room;
            Look(d, new(d.Hwnd, d.Screen, d.Scale, strip, settings.Surface, !_view.Power.PluggedIn), v.Moving, b =>
            {
                var old = v.Behind as Behind;
                (v.Behind, v.BehindAt) = (b, b == null ? default : new((float)((b.At.X - room.Left) / d.Scale), (float)((b.At.Y - room.Top) / d.Scale)));
                old?.Dispose();
            });

            Rc Around(SKRect at, float step) => new()
            {
                Left = (int)(Math.Floor((at.Left - 24) / step) * step * d.Scale), Right = (int)(Math.Ceiling((at.Right + 24) / step) * step * d.Scale),
                Top = (int)(Math.Floor((at.Top - 24) / step) * step * d.Scale), Bottom = (int)(Math.Ceiling((at.Bottom + 24) / step) * step * d.Scale)
            };
        }
        if (_win is { } w)
        {
            w.SideTones = tones;
            if (!glass || _locked) Drop(w);
            // In the hand the window keeps what it had. What is behind it then fades in.
            else if (_winDrag == null && !IsIconic(_winHwnd))
            {
                var screen = MonitorRect(_winMonitor);
                int more = (int)(16 * _winScale), wide = (int)((NotchView.SideWide + 30) * _winScale);
                var strip = new Rc { Left = Math.Max(screen.Left, _winX - more), Top = Math.Max(screen.Top, _winY - more), Right = Math.Min(screen.Right, _winX + wide + more), Bottom = Math.Min(screen.Bottom, _winY + WinHigh + more) };
                if (strip.Right - strip.Left > 16 && strip.Bottom - strip.Top > 16)
                    Look(w, new(_winHwnd, screen, _winScale, strip, settings.Surface, !_view.Power.PluggedIn), false, b =>
                    {
                        var old = w.SideBehind as Behind;
                        (w.SideBehind, w.SideAt) = (b, b == null ? default : new((float)((_winX - b.At.X) / _winScale), (float)((_winY - b.At.Y) / _winScale)));
                        old?.Dispose();
                    });
            }
        }
        if (_find is { } panel)
        {
            if (!glass || _locked || _findGoes) Pause(panel); // as it goes, it keeps what it had
            else
            {
                var screen = _findScreen;
                int room = (int)(FindRoom * _findScale);
                var strip = new Rc { Left = Math.Max(screen.Left, _findX + room), Top = Math.Max(screen.Top, _findY + room), Right = Math.Min(screen.Right, _findX + FindWide - room), Bottom = Math.Min(screen.Bottom, _findY + FindHigh - room) };
                Look(panel, new(_findHwnd, screen, _findScale, strip, settings.Surface, !_view.Power.PluggedIn), false, b =>
                {
                    _findBehind?.Dispose();
                    (_findBehind, _findBehindAt) = (b, b == null ? default : new((float)((b.At.X - _findX) / _findScale - FindRoom), (float)((b.At.Y - _findY) / _findScale - FindRoom)));
                    _findDirty = true;
                });
            }
        }
        foreach (var gone in _around.Keys.Where(k => k != _win && k != _find && !_docks.Contains(k)).ToArray()) Drop(gone);

        void Look(object who, Backdrop.Ask ask, bool moves, Action<Behind?> give)
        {
            if (!_around.TryGetValue(who, out var o))
            {
                Backdrop from = null!;
                from = new(b => Quietly(() => Came(who, from, b)), _ => { });
                _around[who] = o = new(from) { Give = give };
            }
            if (o.Asked is { } a)
            {
                if (moves && a.Screen.Equals(ask.Screen) && a.Scale == ask.Scale && a.Strip.Left <= ask.Strip.Left && a.Strip.Top <= ask.Strip.Top && a.Strip.Right >= ask.Strip.Right && a.Strip.Bottom >= ask.Strip.Bottom) ask = ask with { Strip = a.Strip };
                if (a == ask) return;
            }
            o.Give = give;
            o.From.Want(o.Asked = ask);
        }
        void Pause(object who) { if (_around.TryGetValue(who, out var o) && o.Asked != null) o.From.Want(o.Asked = null); }
        void Drop(object who) { if (_around.Remove(who, out var o)) { o.From.Dispose(); o.Give?.Invoke(null); } }
    }

    void Came(object who, Backdrop from, Behind b)
    {
        // One that was asked for somewhere else, or by something that is gone, is of no use any more.
        if (_around.TryGetValue(who, out var o) && o.From == from && o.Asked is { } a && b.At.X == a.Strip.Left && b.At.Y == a.Strip.Top) { o.Give!(b); if (who == _win) _winDirty = true; }
        else b.Dispose();
        from.Taken();
    }
}
