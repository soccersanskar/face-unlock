using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;
using Monitor = System.Threading.Monitor;

namespace FaceUnlock.Notch;

/// <summary>
/// Finds out what is behind a notch of glass: the wallpaper, and the windows that lie there. It looks at those windows
/// themselves and never at the screen, so the notch isn't in it, and doesn't have to be kept out of screenshots for that.
/// It works on a thread of its own, sleeps nearly all the time, and only tells when something is different.
/// </summary>
sealed unsafe class Backdrop : IDisposable
{
    /// <param name="Below">The notch's window. What is under that counts.</param>
    /// <param name="Strip">The part of the desktop that is wanted, in dots.</param>
    /// <param name="Saving">It runs from the battery.</param>
    public sealed record Ask(nint Below, Rc Screen, double Scale, Rc Strip, int Surface, bool Saving);

    readonly object _gate = new();
    readonly Action<Behind> _give;
    readonly Action<(SKColor, SKColor)> _colours;
    Ask? _ask;
    bool _woken, _over, _fresh, _out;

    /// <param name="give">Gets each new picture, on another thread. <see cref="Taken"/> has to be called before the next one is made.</param>
    /// <param name="colours">Gets the two strongest colours of the wallpaper.</param>
    public Backdrop(Action<Behind> give, Action<(SKColor, SKColor)> colours)
    {
        (_give, _colours) = (give, colours);
        var t = new Thread(Work) { IsBackground = true, Name = "Backdrop", Priority = ThreadPriority.BelowNormal };
        t.TrySetApartmentState(ApartmentState.MTA);
        t.Start();
    }

    /// <summary>What is needed from now on. With null it lets go of everything.</summary>
    public void Want(Ask? ask) { lock (_gate) { _ask = ask; Wake(); } }
    /// <summary>The wallpaper is another one.</summary>
    public void Refresh() { lock (_gate) { _fresh = true; Wake(); } }
    public void Taken() { lock (_gate) { _out = false; if (_ask != null) Monitor.PulseAll(_gate); } }
    public void Dispose() { lock (_gate) { _over = true; Wake(); } }
    void Wake() { _woken = true; Monitor.PulseAll(_gate); }

    static long Now => Environment.TickCount64;

    void Work()
    {
        long next = 0, lively = 0;
        try
        {
            while (true)
            {
                Ask? ask;
                lock (_gate)
                {
                    while (!_over && !_woken && (_out || _ask == null || Now < next))
                        if (_out || _ask == null) Monitor.Wait(_gate); else Monitor.Wait(_gate, (int)Math.Clamp(next - Now, 1, 60_000));
                    if (_over) return;
                    _woken = false;
                    ask = _ask;
                    if (_fresh) { _fresh = false; _wallAt = 0; }
                    if (_out && ask != null) { next = 0; continue; }
                }
                if (ask == null) { Let(); _handed = false; continue; }
                long begun = Stopwatch.GetTimestamp();
                bool changed = false, soon = false;
                try { changed = Look(ask, out soon); }
                catch (Exception) { Trouble(); }
                if (changed) lively = Now + 900;
                double cost = Stopwatch.GetElapsedTime(begun).TotalMilliseconds;
                // While something moves there it keeps up, but never takes much of a core for that.
                double pause = soon ? 15 : Now < lively ? Math.Max(ask.Strip.Bottom - ask.Strip.Top > 200 * ask.Scale ? 50 : 33, cost * 7)
                    : !Seeing ? 5000 : ask.Saving ? 600 : 250;
                next = Now + (long)pause;
            }
        }
        catch (Exception) { } // glass is graphite then
        finally { Let(); }
    }

    // ---- the windows ----

    readonly record struct Pane(nint Hwnd, Rc At, Rc Whole, bool Sheer);
    List<Pane> _panes = [];
#if WINDOWS
    Sight.Card? _card;
    readonly Dictionary<nint, Sight> _sights = [];
    readonly HashSet<nint> _blind = []; // can't be looked at
    readonly Dictionary<nint, long> _failed = []; // when it last did
    int _troubles;
    long _troubleAt;
    bool Seeing => (_troubles < 4 || Now - _troubleAt > 30_000) && Sight.Able;
#else
    static bool Seeing => false;
#endif

    [DllImport("user32.dll")] static extern nint GetWindow(nint hwnd, uint which);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint hwnd, int what, void* value, int size);

    static bool Meet(Rc a, Rc b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

    /// <summary>The windows that lie in the strip, from the top one down to the first that fills it.</summary>
    static List<Pane> Under(nint notch, Rc screen, Rc strip)
    {
        var all = new List<Pane>();
        int n = 0;
        for (nint w = GetWindow(notch, 2); w != 0 && n++ < 1000 && all.Count < 6; w = GetWindow(w, 2))
        {
            // The quick questions first.
            if (!IsWindowVisible(w) || !GetWindowRect(w, out var whole) || !Meet(whole, strip) || IsIconic(w)) continue;
            int kind = GetWindowLongW(w, -20);
            bool layered = (kind & 0x80000) != 0;
            // Something that clicks go through is laid over everything by another app, and is mostly empty.
            if (layered && (kind & 0x20) != 0) continue;
            GetWindowThreadProcessId(w, out uint process);
            if (layered && process == (uint)Environment.ProcessId) continue; // the notch on another screen, or a widget
            // Nor one that covers the whole screen without ever being brought to the front, as a graphics card's overlay does.
            // It can't be seen, but looked at by itself it is black, and the glass turned black with it.
            if (layered && (kind & 0x08000080) != 0 && whole.Left <= screen.Left + 2 && whole.Top <= screen.Top + 2 && whole.Right >= screen.Right - 2 && whole.Bottom >= screen.Bottom - 2) continue;
            int cloaked = 0;
            if (DwmGetWindowAttribute(w, 14, &cloaked, 4) >= 0 && cloaked != 0) continue; // on another desktop
            // That is the wallpaper. After "show desktop" the other windows are below it and can't be seen, so it ends here.
            if (ClassOf(w) is "Progman" or "WorkerW")
            {
                if (whole.Left <= strip.Left && whole.Top <= strip.Top && whole.Right >= strip.Right && whole.Bottom >= strip.Bottom) break;
                continue;
            }
            var at = whole;
            if (DwmGetWindowAttribute(w, 9, &at, sizeof(Rc)) < 0) at = whole; // without its shadow
            if (!Meet(at, strip)) continue;
            all.Add(new(w, at, whole, layered));
            if (!layered && at.Left <= strip.Left && at.Top <= strip.Top && at.Right >= strip.Right && at.Bottom >= strip.Bottom) break;
        }
        return all;
    }

    // ---- all of it together ----

    Ask? _last;
    SKImage? _seen, _was;
    bool _owed, _owedWall; // something changed, but wasn't handed over yet
    long _mixed = -1; // since when it runs over from what was there before
    bool _handed; // somebody has a picture already
    const int Mix = 260;

    /// <summary>Looks once. True if it's different from last time.</summary>
    /// <param name="soon">Something was only just asked for.</param>
    bool Look(Ask ask, out bool soon)
    {
        soon = false;
        bool wall = _owedWall |= Wallpapered(ask), other, changed = _owed | wall || _last != ask && (_last == null || !_last.Strip.Equals(ask.Strip) || _last.Surface != ask.Surface || _last.Scale != ask.Scale);
        if (ask.Surface is not (2 or 3)) { _last = ask; return false; } // only the colours were wanted
        List<Pane> panes = Seeing ? Under(ask.Below, ask.Screen, ask.Strip) : [];
#if WINDOWS
        panes.RemoveAll(p => _blind.Contains(p.Hwnd));
        foreach (var gone in _sights.Keys.Where(k => !panes.Exists(p => p.Hwnd == k)).ToArray()) { _sights.Remove(gone, out var s); s!.Dispose(); }
        foreach (var p in panes)
        {
            if (!_sights.TryGetValue(p.Hwnd, out var s))
                try { _sights[p.Hwnd] = s = new((_card ??= new()), p.Hwnd); }
                catch (Exception) { if (_blind.Count > 200) _blind.Clear(); _blind.Add(p.Hwnd); continue; }
            try { changed |= s.Look(p.At, p.Whole, ask.Strip); }
            catch (Exception)
            {
                // Only this one starts over, and what was seen of it stays until then.
                _sights.Remove(p.Hwnd);
                s.Dispose();
                if (_failed.TryGetValue(p.Hwnd, out long at) && Now - at < 2000) { _failed.Clear(); throw; }
                _failed[p.Hwnd] = Now;
                _sights[p.Hwnd] = s = new((_card ??= new()), p.Hwnd);
                (_owed, soon) = (true, true);
            }
            soon |= s.Awaited;
        }
        panes.RemoveAll(p => !_sights.ContainsKey(p.Hwnd));
        _owed |= changed;
        if (soon && (_seen != null || _handed)) return false; // rather a moment later than without that window
#endif
        other = !panes.Select(p => p.Hwnd).SequenceEqual(_panes.Select(p => p.Hwnd));
        changed |= other || !panes.SequenceEqual(_panes, Same.One);
        _panes = panes;
        if ((other || wall) && _seen != null && _last != null && _last.Strip.Equals(ask.Strip))
        {
            _was?.Dispose();
            (_was, _seen, _mixed) = (_seen, null, Now);
        }
        bool mixing = _was != null;
        if (!changed && !mixing) return false;

        var strip = ask.Strip;
        using var made = SKSurface.Create(new SKImageInfo(strip.Right - strip.Left, strip.Bottom - strip.Top, SKColorType.Bgra8888, SKAlphaType.Opaque));
        var g = made.Canvas;
        g.Clear(SKColors.Black);
        if (_wall != null)
            g.DrawImage(_wall, SKRect.Create(ask.Screen.Left - strip.Left, ask.Screen.Top - strip.Top + (float)(_wallTop * ask.Scale), ask.Screen.Right - ask.Screen.Left, (float)(_wall.Height * (double)(ask.Screen.Right - ask.Screen.Left) / _wall.Width)), new SKSamplingOptions(SKFilterMode.Linear));
#if WINDOWS
        for (int i = panes.Count - 1; i >= 0; i--) _sights[panes[i].Hwnd].Draw(g, panes[i].At, panes[i].Whole, strip, panes[i].Sheer);
#endif
        if (_was != null)
        {
            // Another window or wallpaper fades in.
            double k = Math.Min(1, (Now - _mixed) / (double)Mix);
            if (k < 1 && _was.Width == strip.Right - strip.Left && _was.Height == strip.Bottom - strip.Top)
            {
                using var old = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * (1 - k * k * (3 - 2 * k)))) };
                g.DrawImage(_was, 0, 0, old);
            }
            else { _was.Dispose(); _was = null; }
        }
        _seen?.Dispose();
        _seen = made.Snapshot();
        _last = ask;
        _owed = _owedWall = false;
        var behind = new Behind(_seen, (float)ask.Scale) { At = new(strip.Left, strip.Top) }.Ready(ask.Surface);
        lock (_gate) _out = true;
        _handed = true;
        _give(behind);
        return true;
    }

    sealed class Same : IEqualityComparer<Pane>
    {
        public static readonly Same One = new();
        public bool Equals(Pane a, Pane b) => a.Hwnd == b.Hwnd && a.At.Equals(b.At);
        public int GetHashCode(Pane p) => p.Hwnd.GetHashCode();
    }

    /// <summary>The graphics card may be gone for a moment. After a few times in a row the wallpaper has to do.</summary>
    void Trouble()
    {
#if WINDOWS
        _troubles = Now - _troubleAt > 60_000 ? 1 : _troubles + 1;
        _troubleAt = Now;
#endif
        Let();
    }

    /// <summary>Lets go of everything.</summary>
    void Let()
    {
#if WINDOWS
        foreach (var s in _sights.Values) s.Dispose();
        _sights.Clear();
        _blind.Clear();
        _card?.Dispose();
        _card = null;
#endif
        _panes = [];
        _wall?.Dispose(); _seen?.Dispose(); _was?.Dispose();
        (_wall, _seen, _was, _last, _wallAt, _wallOf) = (null, null, null, null, 0, default);
        _owed = _owedWall = false;
    }

    // ---- the wallpaper ----

    SKImage? _wall; // the part of the screen it's needed for, one dot for each point
    int _wallTop; // how many points of the screen are left out above it
    long _wallAt;
    (Wall.Paper, DateTime, Rc, double, int, int) _wallOf;

    /// <summary>Reads the wallpaper if it's another one. It asks every now and then, as not every change is told.</summary>
    bool Wallpapered(Ask ask)
    {
        var (top, high) = Part(ask);
        bool moved = _last != null && (!_last.Screen.Equals(ask.Screen) || _last.Scale != ask.Scale) || _wall != null && (top, high) != (_wallOf.Item5, _wallOf.Item6);
        if (_wallAt > 0 && Now < _wallAt && !moved) return false;
        _wallAt = Now + 25_000;
        var paper = Wall.Of(ask.Screen);
        DateTime when = default;
        try { if (paper.File != "") when = File.GetLastWriteTimeUtc(paper.File); } catch (Exception) { }
        var of = (paper, when, ask.Screen, ask.Scale, top, high);
        if (_wall != null && of.Equals(_wallOf)) return false;
        var made = Spread(paper, ask.Screen, ask.Scale, top, high);
        _wall?.Dispose();
        (_wall, _wallOf, _wallTop) = (made, of, top);
        _colours(Surfaces.Strongest(made));
        return true;
    }

    /// <summary>Which part of the screen is kept, in points: the upper one for the notch, and in steps of its own for what lies further down.</summary>
    static (int Top, int High) Part(Ask ask)
    {
        double top = (ask.Strip.Top - ask.Screen.Top) / ask.Scale, low = (ask.Strip.Bottom - ask.Screen.Top) / ask.Scale, all = (ask.Screen.Bottom - ask.Screen.Top) / ask.Scale;
        if (low <= 640) return (0, (int)Math.Ceiling(Math.Min(all, 640)));
        int from = (int)(Math.Floor(Math.Max(0, top) / 64) * 64);
        return (from, (int)Math.Ceiling(Math.Min(all, Math.Ceiling(low / 64) * 64) - from));
    }

    /// <summary>Lays the picture out as Windows does. Only a part of the screen, from so many points below its top.</summary>
    internal static SKImage Spread(Wall.Paper paper, Rc screen, double scale, int top = 0, int tall = 640)
    {
        double wide = screen.Right - screen.Left, high = screen.Bottom - screen.Top;
        int w = Math.Max(1, (int)Math.Round(wide / scale)), h = Math.Max(1, (int)Math.Min(high / scale, tall));
        using var s = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque));
        var g = s.Canvas;
        g.Clear(paper.Colour);
        using var codec = paper.File == "" ? null : SKCodec.Create(paper.File);
        if (codec != null)
        {
            var (iw, ih) = codec.EncodedOrigin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom ? (codec.Info.Height, codec.Info.Width) : (codec.Info.Width, codec.Info.Height);
            var over = paper.How == 5 ? paper.Over : screen;
            double ow = over.Right - over.Left, oh = over.Bottom - over.Top, fit = Math.Min(ow / iw, oh / ih), fill = Math.Max(ow / iw, oh / ih);
            var (dw, dh) = paper.How switch { 0 or 1 => (iw, ih), 2 => (ow, oh), 3 => (iw * fit, ih * fit), _ => (iw * fill, ih * fill) };
            double x = over.Left - screen.Left + (ow - dw) / 2, y = over.Top - screen.Top + (oh - dh) / 2;
            if (paper.How == 1) (x, y) = (0, 0);
            // Read about as small as it is shown, which takes far less memory.
            var near = codec.GetScaledDimensions((float)Math.Clamp(1.2 * Math.Max(dw / iw, dh / ih) / scale, 0.05, 1));
            using var all = new SKBitmap(new SKImageInfo(near.Width, near.Height, SKColorType.Bgra8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
            if (codec.GetPixels(all.Info, all.GetPixels()) is SKCodecResult.Success or SKCodecResult.IncompleteInput)
            {
                all.SetImmutable();
                using var picture = SKImage.FromBitmap(all);
                g.Translate(0, -top);
                g.Scale((float)(1 / scale));
                for (double ty = y; ty < (top + h) * scale; ty += dh)
                {
                    for (double tx = x; tx < wide; tx += dw)
                    {
                        g.Save();
                        g.ClipRect(SKRect.Create((float)tx, (float)ty, (float)dw, (float)dh));
                        g.DrawImage(picture, SKRect.Create((float)tx, (float)ty, (float)dw, (float)dh), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
                        g.Restore();
                        if (paper.How != 1) break;
                    }
                    if (paper.How != 1) break;
                }
            }
        }
        return s.Snapshot();
    }
}

static unsafe partial class Wall
{
    /// <summary>The wallpaper of one screen.</summary>
    /// <param name="How">0 in the middle, 1 tiled, 2 stretched, 3 all of it, 4 filling the screen, 5 across all screens.</param>
    /// <param name="Over">The space of all screens.</param>
    public readonly record struct Paper(string File, int How, SKColor Colour, Rc Over);

    [DllImport("user32.dll")] static extern int GetSystemMetrics(int which);
    [DllImport("user32.dll")] static extern uint GetSysColor(int which);

    public static Paper Of(Rc screen)
    {
        string file = "";
        int how = Fill;
        uint colour = 0;
        var w = Ask4();
        try
        {
            if (w != null && w.GetMonitorDevicePathCount(out uint count) == 0)
            {
                w.GetPosition(out how);
                w.GetBackgroundColor(out colour);
                for (uint i = 0; i < count; i++)
                    if (w.GetMonitorDevicePathAt(i, out nint m) == 0 && Take(m) is { Length: > 0 } monitor && w.GetMonitorRECT(monitor, out var r) == 0
                        && r.Left <= screen.Left && r.Top <= screen.Top && r.Right > screen.Left && r.Bottom > screen.Top && w.GetWallpaper(monitor, out nint p) == 0) file = Take(p);
            }
            else
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
                file = key?.GetValue("WallPaper") as string ?? "";
                how = key?.GetValue("TileWallpaper") as string == "1" ? 1 : (key?.GetValue("WallpaperStyle") as string) switch { "0" => 0, "2" => 2, "6" => 3, "22" => 5, _ => Fill };
                colour = GetSysColor(1); // the desktop
            }
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException) { }
        finally { if (w != null) Marshal.ReleaseComObject(w); }
        // Windows' own copy, for a picture that was moved or deleted since.
        if (file != "" && !File.Exists(file))
        {
            file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
            if (!File.Exists(file)) file = "";
        }
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77);
        return new(file, how, new((byte)colour, (byte)(colour >> 8), (byte)(colour >> 16)), new() { Left = left, Top = top, Right = left + GetSystemMetrics(78), Bottom = top + GetSystemMetrics(79) });
    }
}
