using System.Runtime.InteropServices;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// A short ring or burst where a click lands. Its own thread and its own window, which lets every click through and never
/// takes the focus. The mouse is only watched while an effect is chosen.
/// </summary>
static unsafe class Clicks
{
    const int Long = 300;
    static Thread? _thread;
    static uint _id;
    static volatile int _kind;
    static SKColor _color;
    static nint _window, _hook;
    static int _x, _y, _side;
    static long _since;
    static WndProc? _proc;
    static HookProc? _watch;

    public static void Set(int kind, SKColor color)
    {
        (_kind, _color) = (kind, color);
        if (kind > 0 && _thread == null)
        {
            var ready = new ManualResetEventSlim();
            _thread = new Thread(() => Run(ready)) { IsBackground = true, Name = "clicks" };
            _thread.Start();
            ready.Wait(2000);
        }
        else if (kind == 0 && _thread is { } old)
        {
            PostThreadMessageW(_id, 0x12, 0, 0);
            old.Join(1000);
            _thread = null;
        }
    }

    static void Run(ManualResetEventSlim ready)
    {
        _id = GetCurrentThreadId();
        SetThreadDpiAwarenessContext(-4);
        _proc = Proc;
        var name = "FaceNotchClicks";
        fixed (char* n = name)
        {
            var c = new WindowClass { Proc = Marshal.GetFunctionPointerForDelegate(_proc), Name = (nint)n };
            RegisterClassW(ref c);
        }
        // Layered, transparent to the mouse, on top, never active, and not in the task bar.
        _window = CreateWindowExW(0x80000 | 0x20 | 0x8 | 0x8000000 | 0x80, name, "", 0x80000000, 0, 0, 1, 1, 0, 0, 0, 0);
        _watch = Watch;
        _hook = SetWindowsHookExW(14, Marshal.GetFunctionPointerForDelegate(_watch), GetModuleHandleW(0), 0);
        ready.Set();
        while (GetMessageW(out var m, 0, 0, 0) > 0) DispatchMessageW(ref m);
        UnhookWindowsHookEx(_hook);
        DestroyWindow(_window);
    }

    static nint Watch(int code, nint message, nint data)
    {
        // A press of either button. It only notes where, and draws later, so that the mouse is never held up.
        if (code >= 0 && message is 0x201 or 0x204)
        {
            (_x, _y) = (((int*)data)[0], ((int*)data)[1]);
            PostMessageW(_window, 0x400, 0, 0);
        }
        return CallNextHookEx(_hook, code, message, data);
    }

    static nint Proc(nint window, uint message, nint w, nint l)
    {
        try
        {
            if (message == 0x400)
            {
                _since = Environment.TickCount64;
                var at = new Point { X = _x, Y = _y };
                _side = GetDpiForMonitor(MonitorFromPoint(at, 2), 0, out uint dpi, out _) == 0 ? (int)(64 * dpi / 96) : 64;
                Frame(0);
                ShowWindow(window, 8);
                SetTimer(window, 1, 15, 0);
            }
            if (message == 0x113)
            {
                double t = (Environment.TickCount64 - _since) / (double)Long;
                if (t >= 1) { KillTimer(window, 1); ShowWindow(window, 0); }
                else Frame(t);
            }
        }
        catch (Exception e) { Crash.Note(e); }
        return DefWindowProcW(window, message, w, l);
    }

    /// <summary>One moment of the effect, from 0 to 1.</summary>
    public static void Draw(SKCanvas g, int kind, SKColor color, float side, double t)
    {
        float c = side / 2, out_ = (float)(1 - Math.Pow(1 - t, 3));
        byte fade = (byte)(255 * Math.Clamp(1 - t * t, 0, 1));
        using var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
        // A dark line under the color, so that it shows on any background.
        foreach (var (ink, extra) in new[] { (new SKColor(0, 0, 0, (byte)(fade / 3)), side * 0.025f), (color.WithAlpha(fade), 0f) })
        {
            paint.Color = ink;
            if (kind == 1)
            {
                paint.StrokeWidth = side * 0.06f * (1 - 0.6f * out_) + extra;
                g.DrawCircle(c, c, side * (0.08f + 0.36f * out_), paint);
                continue;
            }
            paint.StrokeWidth = side * 0.055f * (1 - 0.5f * out_) + extra;
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4;
                float from = side * (0.12f + 0.26f * out_), to = from + side * 0.13f * (1 - out_) + 1;
                g.DrawLine(c + from * (float)Math.Cos(a), c + from * (float)Math.Sin(a), c + to * (float)Math.Cos(a), c + to * (float)Math.Sin(a), paint);
            }
        }
    }

    static void Frame(double t)
    {
        var head = new BitmapHead { Size = 40, Width = _side, Height = -_side, Planes = 1, Bits = 32 };
        nint screen = GetDC(0), dc = CreateCompatibleDC(screen), bitmap = CreateDIBSection(screen, ref head, 0, out nint bits, 0, 0);
        if (bitmap != 0)
        {
            nint was = SelectObject(dc, bitmap);
            using (var surface = SKSurface.Create(new SKImageInfo(_side, _side, SKColorType.Bgra8888, SKAlphaType.Premul), bits, _side * 4))
            {
                surface.Canvas.Clear(SKColors.Transparent);
                Draw(surface.Canvas, _kind, _color, _side, t);
            }
            var at = new Point { X = _x - _side / 2, Y = _y - _side / 2 };
            var size = new Point { X = _side, Y = _side };
            var from = new Point();
            uint blend = 0x01FF0000; // solid as a whole, with the picture's own see-through parts
            UpdateLayeredWindow(_window, screen, ref at, ref size, dc, ref from, 0, ref blend, 2);
            SelectObject(dc, was);
            DeleteObject(bitmap);
        }
        DeleteDC(dc);
        ReleaseDC(0, screen);
    }

    delegate nint WndProc(nint window, uint message, nint w, nint l);
    delegate nint HookProc(int code, nint message, nint data);
    [StructLayout(LayoutKind.Sequential)] struct WindowClass { public uint Style; public nint Proc; public int ClassExtra, WindowExtra; public nint Instance, Icon, Cursor, Background, Menu, Name; }
    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Message { public nint Window; public uint Id; public nint W, L; public uint Time; public Point At; }
    [StructLayout(LayoutKind.Sequential)] struct BitmapHead { public int Size, Width, Height; public short Planes, Bits; public int Compression, Image, PerX, PerY, Used, Important; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClassW(ref WindowClass c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint CreateWindowExW(uint ex, string name, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] static extern nint DefWindowProcW(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] static extern int GetMessageW(out Message m, nint window, uint from, uint to);
    [DllImport("user32.dll")] static extern nint DispatchMessageW(ref Message m);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll")] static extern bool PostThreadMessageW(uint thread, uint message, nint w, nint l);
    [DllImport("user32.dll")] static extern nint SetWindowsHookExW(int id, nint proc, nint module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint hook, int code, nint w, nint l);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint window, int how);
    [DllImport("user32.dll")] static extern nint SetTimer(nint window, nint id, uint ms, nint proc);
    [DllImport("user32.dll")] static extern bool KillTimer(nint window, nint id);
    [DllImport("user32.dll")] static extern nint SetThreadDpiAwarenessContext(nint context);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(Point at, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern nint GetDC(nint window);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(nint window, nint screen, ref Point at, ref Point size, nint source, ref Point from, uint key, ref uint blend, uint flags);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, ref BitmapHead head, uint usage, out nint bits, nint section, uint offset);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint thing);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint thing);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("kernel32.dll")] static extern nint GetModuleHandleW(nint name);
}
