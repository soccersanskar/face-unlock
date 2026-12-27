using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using SkiaSharp;
using WinRT;
using static FaceUnlock.Notch.Native;
using Guid = System.Guid;

namespace FaceUnlock.Notch;

/// <summary>What one window under the notch shows. Only of that window, so the notch is never in it and stays in everybody's screenshots.</summary>
sealed unsafe class Sight : IDisposable
{
    /// <summary>The graphics card, for all that one notch looks at.</summary>
    public sealed class Card : IDisposable
    {
        internal nint Device, Context;
        internal readonly IDirect3DDevice Direct;

        public Card()
        {
            if (Recorder.D3D11CreateDevice(0, 1, 0, 0x20, 0, 0, 7, out Device, 0, out Context) < 0)
                Recorder.Check(Recorder.D3D11CreateDevice(0, 5, 0, 0x20, 0, 0, 7, out Device, 0, out Context));
            nint multi = Recorder.Query(Device, new("9B7E4E00-342C-4106-A19F-4F2704F689F0")); // ID3D11Multithread
            ((delegate* unmanaged[Stdcall]<nint, int, int>)Recorder.Slots(multi)[5])(multi, 1); // SetMultithreadProtected
            Marshal.Release(multi);
            nint dxgi = Recorder.Query(Device, new("54EC77FA-1377-44E6-8C32-88FD5F44C84C")), made = 0; // IDXGIDevice
            try { Recorder.Check(Recorder.CreateDirect3D11DeviceFromDXGIDevice(dxgi, out made)); Direct = MarshalInterface<IDirect3DDevice>.FromAbi(Recorder.Direct(made, out nint d)); Marshal.Release(d); }
            finally { Marshal.Release(dxgi); if (made != 0) Marshal.Release(made); }
        }

        public void Dispose()
        {
            try { Direct.Dispose(); } catch (Exception) { }
            if (Context != 0) Marshal.Release(Context);
            if (Device != 0) Marshal.Release(Device);
            Context = Device = 0;
        }
    }

    static bool _refused;
    /// <summary>Only where Windows leaves out the yellow border around what is looked at, which is Windows 11.</summary>
    public static bool Able => !_refused && Environment.OSVersion.Version.Build >= 22000 && Recorder.Able;

    readonly Card _card;
    readonly GraphicsCaptureItem _item;
    readonly long _born = Environment.TickCount64;
    Direct3D11CaptureFramePool? _pool;
    GraphicsCaptureSession? _session;
    Direct3D11CaptureFrame? _held;
    SizeInt32 _size;
    nint _copy; // where the processor can read
    int _copyWide, _copyHigh;
    byte[] _dots = [], _next = [];
    SKRectI _part;

    // Windows leaves out pictures while there's no room for them. So the last one that came may not be the newest.
    long _doubt, _again, _pause = 3000;
    bool _renewed;

    public Sight(Card card, nint hwnd)
    {
        _card = card;
        nint factory = Recorder.Factory("Windows.Graphics.Capture.GraphicsCaptureItem", new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")), made = 0; // IGraphicsCaptureItemInterop
        try
        {
            Guid iid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760"); // IGraphicsCaptureItem
            Recorder.Check(((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)Recorder.Slots(factory)[3])(factory, hwnd, &iid, &made)); // CreateForWindow
            _item = GraphicsCaptureItem.FromAbi(made);
        }
        finally { if (made != 0) Marshal.Release(made); Marshal.Release(factory); }
        _size = _item.Size;
        if (_size.Width < 2 || _size.Height < 2) throw new InvalidOperationException();
        try { Begin(); } catch (Exception) { Dispose(); throw; }
    }

    void Begin()
    {
        _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_card.Direct, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, _size);
        _session = _pool.CreateCaptureSession(_item);
        // Rather nothing of the window than a yellow frame around it all the time.
        if (!Recorder.NoBorder(_session)) { _refused = true; throw new NotSupportedException(); }
        _session.IsCursorCaptureEnabled = false;
        _session.StartCapture();
    }

    void End()
    {
        try { _held?.Dispose(); } catch (Exception) { }
        try { _session?.Dispose(); } catch (Exception) { }
        try { _pool?.Dispose(); } catch (Exception) { }
        (_held, _session, _pool) = (null, null, null);
    }

    /// <summary>Whether there is a picture of it.</summary>
    public bool Has => !_part.IsEmpty;
    /// <summary>It should come any moment.</summary>
    public bool Awaited => !Has && Environment.TickCount64 - _born < 400 || _renewed;

    /// <summary>Looks at the part of the window that lies under the strip. True if that isn't what it was.</summary>
    /// <param name="at">Where the window is as one sees it, and with the edge that Windows keeps around it.</param>
    public bool Look(Rc at, Rc whole, Rc strip)
    {
        long now = Environment.TickCount64;
        bool came = false;
        while (_pool!.TryGetNextFrame() is { } f)
        {
            _held?.Dispose();
            (_held, came) = (f, true);
        }
        if (came)
        {
            double age = (Stopwatch.GetElapsedTime(0) - _held!.SystemRelativeTime).TotalMilliseconds;
            _doubt = age > 60 && !_renewed ? now : 0;
            var size = _held.ContentSize;
            if ((size.Width, size.Height) != (_size.Width, _size.Height) && size.Width > 1 && size.Height > 1)
            {
                // What didn't fit isn't in this one. The next one has it all.
                _size = size;
                _pool.Recreate(_card.Direct, DirectXPixelFormat.B8G8R8A8UIntNormalized, 2, size);
            }
        }
        else if (_doubt > 0 && now - _doubt > 700 && now - _again > _pause)
        {
            // A new look always begins with how it is right now.
            (_doubt, _again, _renewed) = (0, now, true);
            var old = _held;
            _held = null;
            End();
            old?.Dispose();
            Begin();
            return false;
        }
        if (_held == null) { if (_renewed && now - _again > 1000) _renewed = false; return false; }

        // Some have the invisible edge in their picture too.
        if (_size.Width == whole.Right - whole.Left && _size.Height == whole.Bottom - whole.Top) at = whole;
        // It belongs to the frame. Closed here, the same frame couldn't be read a second time, as when the strip gets larger over a window that stands still.
        var frame = _held.Surface;
        var full = frame.Description;
        var part = new SKRectI(Math.Max(0, strip.Left - at.Left), Math.Max(0, strip.Top - at.Top), Math.Min(Math.Min(full.Width, _held.ContentSize.Width), strip.Right - at.Left), Math.Min(Math.Min(full.Height, _held.ContentSize.Height), strip.Bottom - at.Top));
        if (part.Width < 1 || part.Height < 1) { bool had = Has; _part = default; return had; }
        if (!came && part == _part) return false;
        Read(frame, part);
        bool changed = part != _part || !_next.AsSpan(0, part.Width * part.Height * 4).SequenceEqual(_dots.AsSpan(0, Math.Min(_dots.Length, part.Width * part.Height * 4)));
        (_dots, _next, _part) = (_next, _dots, part);
        if (_renewed) { _renewed = false; _pause = changed ? 3000 : Math.Min(60_000, _pause * 2); }
        return changed;
    }

    void Read(IDirect3DSurface frame, SKRectI part)
    {
        int row = part.Width * 4;
        if (_next.Length < row * part.Height) _next = new byte[row * part.Height];
        if (part.Width > _copyWide || part.Height > _copyHigh)
        {
            if (_copy != 0) { Marshal.Release(_copy); _copy = 0; }
            (_copyWide, _copyHigh) = (Math.Max(part.Width, _copyWide), Math.Max(part.Height, _copyHigh));
            // Width, height, mips, array, BGRA with 8 bits, samples and quality, for copies only, not drawable, read by the processor, not shared.
            var form = stackalloc uint[] { (uint)_copyWide, (uint)_copyHigh, 1, 1, 87, 1, 0, 3, 0, 0x20000, 0 };
            nint made = 0;
            Recorder.Check(((delegate* unmanaged[Stdcall]<nint, uint*, nint, nint*, int>)Recorder.Slots(_card.Device)[5])(_card.Device, form, 0, &made)); // CreateTexture2D
            _copy = made;
        }
        nint surface = MarshalInterface<IDirect3DSurface>.FromManaged(frame), access = 0, from = 0;
        try
        {
            access = Recorder.Query(surface, new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1")); // IDirect3DDxgiInterfaceAccess
            Guid texture = Recorder.Texture2D;
            Recorder.Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Recorder.Slots(access)[3])(access, &texture, &from)); // GetInterface
            var box = stackalloc uint[] { (uint)part.Left, (uint)part.Top, 0, (uint)part.Right, (uint)part.Bottom, 1 };
            ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, uint, nint, uint, uint*, void>)Recorder.Slots(_card.Context)[46])(_card.Context, _copy, 0, 0, 0, 0, from, 0, box); // CopySubresourceRegion
        }
        finally
        {
            if (from != 0) Marshal.Release(from);
            if (access != 0) Marshal.Release(access);
            if (surface != 0) Marshal.Release(surface);
        }
        var mapped = stackalloc nint[2]; // where it is, then how long a row is
        Recorder.Check(((delegate* unmanaged[Stdcall]<nint, nint, uint, int, uint, nint*, int>)Recorder.Slots(_card.Context)[14])(_card.Context, _copy, 0, 1, 0, mapped)); // Map, to read
        try
        {
            int pitch = *(int*)(mapped + 1);
            for (int y = 0; y < part.Height; y++) new ReadOnlySpan<byte>((byte*)mapped[0] + (long)y * pitch, row).CopyTo(_next.AsSpan(y * row));
        }
        finally { ((delegate* unmanaged[Stdcall]<nint, nint, uint, void>)Recorder.Slots(_card.Context)[15])(_card.Context, _copy, 0); } // Unmap
    }

    /// <summary>Draws what it saw last, on a canvas whose (0, 0) is the strip's corner.</summary>
    public void Draw(SKCanvas g, Rc at, Rc whole, Rc strip, bool sheer)
    {
        if (!Has) return;
        if (_size.Width == whole.Right - whole.Left && _size.Height == whole.Bottom - whole.Top) at = whole;
        fixed (byte* p = _dots)
        {
            // Copied, as Skia may be done with it only later.
            using var picture = SKImage.FromPixelCopy(new SKImageInfo(_part.Width, _part.Height, SKColorType.Bgra8888, sheer ? SKAlphaType.Premul : SKAlphaType.Opaque), (nint)p, _part.Width * 4);
            g.DrawImage(picture, at.Left + _part.Left - strip.Left, at.Top + _part.Top - strip.Top);
        }
    }

    public void Dispose()
    {
        End();
        if (_copy != 0) Marshal.Release(_copy);
        _copy = 0;
    }
}
