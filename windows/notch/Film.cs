using System.Runtime.InteropServices;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// Plays a video without its sound, over and over, on the windows it's given. Windows reads and decodes it, on the graphics card where that can,
/// and there it also stays until it's on the screen. Three frames are always ready ahead of time, so going back to the start isn't seen.
/// At most thirty of its frames are shown a second.
/// </summary>
sealed unsafe class Film : IDisposable
{
    const uint Video = 0xFFFFFFFC, Every = 0xFFFFFFFE;

    // ---- the parts of Windows it needs, by the place of each function in its table ----

    [DllImport("mfplat.dll")] static extern int MFStartup(uint version, uint flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfplat.dll")] static extern int MFCreateAttributes(out nint made, uint size);
    [DllImport("mfplat.dll")] static extern int MFCreateMediaType(out nint made);
    [DllImport("mfplat.dll")] static extern int MFCreateDXGIDeviceManager(out uint token, out nint made);
    [DllImport("mfreadwrite.dll", CharSet = CharSet.Unicode)] static extern int MFCreateSourceReaderFromURL(string file, nint attributes, out nint made);
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(nint adapter, int driver, nint software, uint flags, nint levels, uint count, uint sdk, out nint device, out int level, out nint context);
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(in Guid what, out nint made);
    [DllImport("kernel32.dll")] static extern nint CreateWaitableTimerExW(nint security, nint name, uint flags, uint access);
    [DllImport("kernel32.dll")] static extern bool SetWaitableTimer(nint timer, in long due, int period, nint done, nint arg, bool resume);
    [DllImport("kernel32.dll")] static extern uint WaitForMultipleObjects(uint n, nint* handles, bool all, uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);

    static readonly Guid
        Major = new("48eba18e-f8c9-4687-bf11-0a74c9f96a8f"), Sub = new("f7e34c9a-42e8-4714-b74b-cb29d72c35e5"), FrameSize = new("1652c33d-d6b2-4012-b834-72030849a37d"), FrameRate = new("c459a2e8-3d2c-4e44-b132-fee5156c7bb0"),
        Stride = new("644b4e48-1e02-4516-b0eb-c01ca9d49ac6"), Turned = new("c380465d-2271-428c-9b83-ecea3b4a85c1"), Matrix = new("3e23d450-2c75-4d25-a00e-b91670d12327"), RangeOf = new("c21b8ee5-b956-4071-8daf-325edf5cab11"),
        Pictures = new("73646976-0000-0010-8000-00aa00389b71"), Nv12 = new("3231564e-0000-0010-8000-00aa00389b71"), P010 = new("30313050-0000-0010-8000-00aa00389b71"), Rgb32 = new("00000016-0000-0010-8000-00aa00389b71"),
        Hardware = new("a634a91c-822b-41b9-a494-4de4643612b0"), Manager = new("ec822da2-e1e9-4b29-a0d8-563c719f5269"), Converts = new("fb394f3d-ccf1-42ee-bbb3-f9b845d5681d"), ConvertsWell = new("0f81da2c-b537-4672-a8b2-a681b17307a3"),
        DxgiBuffer = new("e7174cfa-1c9e-48b1-8866-626226bfc258"), Texture = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c"), VideoDevice = new("10ec4d5b-975a-4689-b9e4-d0aac30fe333"), VideoContext = new("61f21c45-3c0e-4a74-9cea-67100d9ad5e4"),
        Factory2 = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0"), Threads = new("9b7e4e00-342c-4106-a19f-4f2704f689f0");

    [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort Kind; ushort _a, _b, _c; public long Value; long _d; }
    [StructLayout(LayoutKind.Sequential)] struct SwapDesc { public uint W, H, Format; public int Stereo; public uint Count, Quality, Usage, Buffers, Scaling, Effect, Alpha, Flags; }
    [StructLayout(LayoutKind.Sequential)] struct ContentDesc { public uint Format, RateA, RateB, W, H, OutA, OutB, OutW, OutH, Usage; }
    [StructLayout(LayoutKind.Sequential)] struct InputDesc { public uint FourCC, Dimension, Mip, Slice; }
    [StructLayout(LayoutKind.Sequential)] struct OutputDesc { public uint Dimension, Mip, First, Size; }
    [StructLayout(LayoutKind.Sequential)] struct Stream { public int Enable; public uint Output, Frame, Past, Future; public nint PastAll, Input, FutureAll, PastRight, InputRight, FutureRight; }
    [StructLayout(LayoutKind.Sequential)] struct TextureDesc { public uint W, H, Mips, Array, Format, Count, Quality, Usage, Bind, Cpu, Misc; }

    static void* At(nint o, int slot) => ((void**)*(nint*)o)[slot];
    static void Free(ref nint o) { if (o != 0) ((delegate* unmanaged<nint, uint>)At(o, 2))(o); o = 0; }
    static nint As(nint o, in Guid what) { nint p = 0; fixed (Guid* g = &what) return ((delegate* unmanaged<nint, Guid*, nint*, int>)At(o, 0))(o, g, &p) >= 0 ? p : 0; }
    static void Must(int result) { if (result < 0) throw new COMException("The video can't be played", result); }

    static int Number(nint a, in Guid key, int without) { uint v = 0; fixed (Guid* g = &key) return ((delegate* unmanaged<nint, Guid*, uint*, int>)At(a, 7))(a, g, &v) >= 0 ? (int)v : without; }
    static ulong Long(nint a, in Guid key) { ulong v = 0; fixed (Guid* g = &key) return ((delegate* unmanaged<nint, Guid*, ulong*, int>)At(a, 8))(a, g, &v) >= 0 ? v : 0; }
    static void Put(nint a, in Guid key, uint v) { fixed (Guid* g = &key) Must(((delegate* unmanaged<nint, Guid*, uint, int>)At(a, 21))(a, g, v)); }
    static void Put(nint a, in Guid key, in Guid v) { fixed (Guid* g = &key, q = &v) Must(((delegate* unmanaged<nint, Guid*, Guid*, int>)At(a, 24))(a, g, q)); }
    static void Put(nint a, in Guid key, nint v) { fixed (Guid* g = &key) Must(((delegate* unmanaged<nint, Guid*, nint, int>)At(a, 27))(a, g, v)); }

    /// <summary>A file that is being read, in one of the forms that a picture can have.</summary>
    sealed class Reader : IDisposable
    {
        nint _reader;
        public int W, H, Turn, Stride;
        public bool Wide, Full, Converted; // the colours of HD, and all 256 steps of light
        public double Rate;

        /// <param name="device">Windows' manager of the graphics card, or 0 to do without.</param>
        public Reader(string file, nint device, bool converts, params ReadOnlySpan<Guid> forms)
        {
            Must(MFCreateAttributes(out nint a, 4));
            try
            {
                if (device != 0) { Put(a, Manager, device); Put(a, Hardware, 1u); }
                if (converts) Put(a, device != 0 ? ConvertsWell : Converts, 1u);
                Must(MFCreateSourceReaderFromURL(file, a, out _reader));
            }
            finally { Free(ref a); }
            try
            {
                Select(Every, false);
                Select(Video, true);
                nint kind = 0;
                Must(((delegate* unmanaged<nint, uint, uint, nint*, int>)At(_reader, 5))(_reader, Video, 0, &kind));
                ulong size = Long(kind, FrameSize), rate = Long(kind, FrameRate);
                Turn = Number(kind, Turned, 0) / 90 & 3;
                (W, H) = ((int)(size >> 32), (int)size);
                Rate = (uint)rate == 0 ? 0 : (double)(rate >> 32) / (uint)rate;
                int matrix = Number(kind, Matrix, 0);
                (Wide, Full) = (matrix == 1 || matrix == 0 && H >= 720, Number(kind, RangeOf, 0) == 1);
                Free(ref kind);
                if (W < 16 || H < 16) throw new COMException("No picture in it");
                int result = -1;
                foreach (var form in forms)
                {
                    Must(MFCreateMediaType(out nint want));
                    Put(want, Major, Pictures);
                    Put(want, Sub, form);
                    result = ((delegate* unmanaged<nint, uint, uint*, nint, int>)At(_reader, 7))(_reader, Video, null, want);
                    Free(ref want);
                    if (result >= 0) break;
                }
                Must(result);
                Must(((delegate* unmanaged<nint, uint, nint*, int>)At(_reader, 6))(_reader, Video, &kind));
                (Stride, Converted) = (Number(kind, Film.Stride, converts ? W * 4 : W), converts);
                // Whoever converts it may have made it stand upright already.
                size = Long(kind, FrameSize);
                if (converts && Turn % 2 == 1 && (int)(size >> 32) == H && (int)size == W) (W, H, Turn) = (H, W, 0);
                Free(ref kind);
            }
            catch { Dispose(); throw; }
        }

        void Select(uint which, bool on) => ((delegate* unmanaged<nint, uint, int, int>)At(_reader, 4))(_reader, which, on ? 1 : 0);

        /// <summary>The next frame and its time in seconds, or 0 at the end.</summary>
        public nint Next(out double time)
        {
            while (true)
            {
                uint index, flags;
                long at;
                nint sample = 0;
                Must(((delegate* unmanaged<nint, uint, uint, uint*, uint*, long*, nint*, int>)At(_reader, 9))(_reader, Video, 0, &index, &flags, &at, &sample));
                time = at / 1e7;
                if ((flags & 1) != 0) { Free(ref sample); throw new COMException("The video is broken"); }
                if (sample != 0) return sample;
                if ((flags & 2) != 0) return 0;
            }
        }

        public void Start()
        {
            Guid none = default;
            var p = new PropVariant { Kind = 20 };
            Must(((delegate* unmanaged<nint, Guid*, PropVariant*, int>)At(_reader, 8))(_reader, &none, &p));
        }

        public void Dispose() => Free(ref _reader);
    }

    // ---- a still picture from it ----

    /// <summary>A picture from the beginning of a video, cut to fill this size. Null if Windows can't read it.</summary>
    public static SKImage? Still(string file, int w, int h)
    {
        bool begun = false;
        try
        {
            // Some editions of Windows come without this.
            Must(MFStartup(0x20070, 1));
            begun = true;
            using var r = new Reader(file, 0, true, Rgb32);
            SKBitmap? best = null;
            double light = -1;
            // Many begin in black, so the first one that shows something is taken.
            for (int i = 0; i < 90; i++)
            {
                nint sample = r.Next(out double time);
                if (sample == 0 || time > 3) { Free(ref sample); break; }
                if (i % 6 != 0) { Free(ref sample); continue; }
                try
                {
                    var one = Copy(sample, r);
                    double now = Light(one);
                    if (now > light + 8) { best?.Dispose(); (best, light) = (one, now); } else one.Dispose();
                }
                finally { Free(ref sample); }
                if (light > 24) break;
            }
            if (best == null) return null;
            using (best)
            {
                bool side = r.Turn % 2 == 1;
                float bw = side ? r.H : r.W, bh = side ? r.W : r.H, scale = Math.Max(w / bw, h / bh);
                using var s = SKSurface.Create(new SKImageInfo(w, h));
                s.Canvas.Translate(w / 2f, h / 2f);
                s.Canvas.Scale(scale);
                s.Canvas.RotateDegrees(r.Turn * 90);
                using var p = SKImage.FromBitmap(best);
                s.Canvas.DrawImage(p, -r.W / 2f, -r.H / 2f, scale < 1 ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKCubicResampler.CatmullRom));
                return s.Snapshot();
            }
        }
        catch (Exception e) when (e is ExternalException or DllNotFoundException or EntryPointNotFoundException) { return null; }
        finally { if (begun) MFShutdown(); }
    }

    static SKBitmap Copy(nint sample, Reader r)
    {
        nint buffer = 0;
        Must(((delegate* unmanaged<nint, nint*, int>)At(sample, 41))(sample, &buffer));
        try
        {
            byte* p;
            uint most, now;
            Must(((delegate* unmanaged<nint, byte**, uint*, uint*, int>)At(buffer, 3))(buffer, &p, &most, &now));
            try
            {
                int row = Math.Abs(r.Stride);
                if ((long)row * r.H > now || row < r.W * 4) throw new COMException("Less than a frame");
                var made = new SKBitmap(new SKImageInfo(r.W, r.H, SKColorType.Bgra8888, SKAlphaType.Opaque));
                for (int y = 0; y < r.H; y++) Buffer.MemoryCopy(p + (long)(r.Stride < 0 ? r.H - 1 - y : y) * row, (byte*)made.GetPixels() + (long)y * made.RowBytes, made.RowBytes, r.W * 4);
                return made;
            }
            finally { ((delegate* unmanaged<nint, int>)At(buffer, 4))(buffer); }
        }
        finally { Free(ref buffer); }
    }

    static double Light(SKBitmap b)
    {
        long sum = 0;
        int n = 0;
        for (int y = b.Height / 32; y < b.Height; y += Math.Max(1, b.Height / 16)) for (int x = b.Width / 48; x < b.Width; x += Math.Max(1, b.Width / 24)) { var c = b.GetPixel(x, y); (sum, n) = (sum + c.Red + c.Green * 2 + c.Blue, n + 1); }
        return sum / 4.0 / Math.Max(1, n);
    }

    // ---- playing it ----

    sealed class Screen { public nint Hwnd, Chain, View; public int W, H; }

    readonly string _file;
    readonly Screen[] _screens;
    readonly Action<nint> _shown;
    readonly Action<string> _failed;
    readonly Thread _thread;
    readonly AutoResetEvent _turn = new(false);
    readonly Queue<(nint Sample, double Time)> _ready = new();
    volatile bool _paused, _quit;
    nint _device, _context, _videoDevice, _videoContext, _manager, _all, _processor, _upload;
    Reader? _reader;
    double _offset, _latest, _frame = 1 / 30.0; // in seconds

    /// <param name="shown">Called once a window has its first frame.</param>
    /// <param name="failed">Called when it can't go on, with words for it.</param>
    public Film(string file, (nint Hwnd, int W, int H)[] on, Action<nint> shown, Action<string> failed)
    {
        (_file, _shown, _failed) = (file, shown, failed);
        _screens = [.. on.Select(o => new Screen { Hwnd = o.Hwnd, W = o.W, H = o.H })];
        _thread = new Thread(Run) { IsBackground = true, Name = "Film" };
        _thread.Start();
    }

    public void Pause(bool on) { if (_paused == on) return; _paused = on; _turn.Set(); }

    public void Dispose()
    {
        _quit = true;
        _turn.Set();
        // Its windows go right after this, and it mustn't paint on them any more.
        if (Thread.CurrentThread != _thread) _thread.Join(1500);
    }

    void Run()
    {
        string why = "";
        try
        {
            if (!File.Exists(_file)) { why = "Your video isn't there any more"; return; }
            Must(MFStartup(0x20070, 1));
            try
            {
                for (int tries = 0; !_quit; tries++)
                {
                    double begun = Environment.TickCount64;
                    try { Open(); Play(); }
                    catch (ExternalException) when (tries < 3 || Environment.TickCount64 - begun > 60_000)
                    {
                        // Another driver, or a card that was reset, takes everything along. A new start brings it back.
                        Close();
                        if (_turn.WaitOne(1000) && _quit) return;
                        continue;
                    }
                    finally { Close(); }
                }
            }
            finally { MFShutdown(); }
        }
        catch (Exception e) when (e is ExternalException or DllNotFoundException or EntryPointNotFoundException or IOException) { why = "Windows can't play that video"; }
        finally { if (why != "" && !_quit) _failed(why); }
    }

    void Open()
    {
        // For video, for colours in Windows' own order. Without a card that does it, Windows' own slow one still plays it.
        int result = D3D11CreateDevice(0, 1, 0, 0x820, 0, 0, 7, out _device, out _, out _context);
        if (result < 0) Must(D3D11CreateDevice(0, 5, 0, 0x20, 0, 0, 7, out _device, out _, out _context));
        nint threads = As(_context, Threads);
        if (threads == 0) threads = As(_device, Threads);
        if (threads != 0) { ((delegate* unmanaged<nint, int, int>)At(threads, 5))(threads, 1); Free(ref threads); }
        (_videoDevice, _videoContext) = (As(_device, VideoDevice), As(_context, VideoContext));
        if (_videoDevice == 0 || _videoContext == 0) throw new COMException("No video on this card");
        Must(MFCreateDXGIDeviceManager(out uint token, out _manager));
        Must(((delegate* unmanaged<nint, nint, uint, int>)At(_manager, 7))(_manager, _device, token));
        // As it comes from the decoder if possible. Otherwise Windows makes it fit first.
        try { _reader = new Reader(_file, _manager, false, Nv12, P010); }
        catch (COMException) { _reader = new Reader(_file, _manager, true, Rgb32); }
        _frame = _reader.Rate is > 1 and < 1000 ? 1 / _reader.Rate : 1 / 30.0;
        Setup();
    }

    void Setup()
    {
        var r = _reader!;
        var content = new ContentDesc { RateA = 30, RateB = 1, W = (uint)r.W, H = (uint)r.H, OutA = 30, OutB = 1, OutW = (uint)_screens.Max(s => s.W), OutH = (uint)_screens.Max(s => s.H), Usage = 1 };
        nint made = 0;
        Must(((delegate* unmanaged<nint, ContentDesc*, nint*, int>)At(_videoDevice, 10))(_videoDevice, &content, &made)); _all = made;
        Must(((delegate* unmanaged<nint, nint, uint, nint*, int>)At(_videoDevice, 4))(_videoDevice, _all, 0, &made)); _processor = made;
        ((delegate* unmanaged<nint, nint, uint, uint, void>)At(_videoContext, 27))(_videoContext, _processor, 0, 0);
        // No sharpening and the like from the driver.
        ((delegate* unmanaged<nint, nint, uint, int, void>)At(_videoContext, 37))(_videoContext, _processor, 0, 0);
        uint colours = r.Converted ? 0 : (r.Wide ? 4u : 0) | (r.Full ? 2u : 1u) << 4, plain = 0;
        ((delegate* unmanaged<nint, nint, uint, uint*, void>)At(_videoContext, 28))(_videoContext, _processor, 0, &colours);
        ((delegate* unmanaged<nint, nint, uint*, void>)At(_videoContext, 15))(_videoContext, _processor, &plain);
        if (r.Turn != 0) ((delegate* unmanaged<nint, nint, uint, int, uint, void>)At(_videoContext, 63))(_videoContext, _processor, 0, 1, (uint)r.Turn);
        Must(CreateDXGIFactory1(Factory2, out nint factory));
        try
        {
            foreach (var s in _screens)
            {
                var d = new SwapDesc { W = (uint)s.W, H = (uint)s.H, Format = 87, Count = 1, Usage = 0x20, Buffers = 2, Scaling = 0, Effect = 4, Alpha = 3 };
                nint chain = 0;
                int result = ((delegate* unmanaged<nint, nint, nint, SwapDesc*, void*, nint, nint*, int>)At(factory, 15))(factory, _device, s.Hwnd, &d, null, 0, &chain);
                if (result < 0)
                {
                    // The older way, for windows that can't take the new one.
                    (d.Effect, d.Buffers, d.Alpha) = (0, 1, 0);
                    Must(((delegate* unmanaged<nint, nint, nint, SwapDesc*, void*, nint, nint*, int>)At(factory, 15))(factory, _device, s.Hwnd, &d, null, 0, &chain));
                }
                s.Chain = chain;
                ((delegate* unmanaged<nint, nint, uint, int>)At(factory, 8))(factory, s.Hwnd, 3);
            }
        }
        finally { Free(ref factory); }
    }

    void Play()
    {
        nint timer = CreateWaitableTimerExW(0, 0, 2, 0x1F0003);
        if (timer == 0) timer = CreateWaitableTimerExW(0, 0, 0, 0x1F0003);
        nint* both = stackalloc nint[2];
        (both[0], both[1]) = (_turn.SafeWaitHandle.DangerousGetHandle(), timer);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        double start = double.NaN, last = -1;
        (_offset, _latest) = (0, 0);
        try
        {
            while (!_quit)
            {
                if (_paused)
                {
                    double stopped = clock.Elapsed.TotalSeconds;
                    _turn.WaitOne();
                    if (!double.IsNaN(start)) start += clock.Elapsed.TotalSeconds - stopped;
                    continue;
                }
                while (_ready.Count < 3) Fetch();
                var (sample, time) = _ready.Peek();
                if (double.IsNaN(start)) start = clock.Elapsed.TotalSeconds - time;
                double wait = time - (clock.Elapsed.TotalSeconds - start);
                // After a hiccup it goes on from here, instead of hurrying after.
                if (wait < -0.25) { start = clock.Elapsed.TotalSeconds - time; wait = 0; }
                if (wait > 0.001)
                {
                    SetWaitableTimer(timer, -(long)(Math.Min(wait, 1) * 1e7), 0, 0, 0, false);
                    WaitForMultipleObjects(2, both, false, 1100);
                    continue;
                }
                _ready.Dequeue();
                try { if (last < 0 || time - last > 1.0 / 30 - 0.004) { Show(sample); last = time; } }
                finally { Free(ref sample); }
            }
        }
        finally { CloseHandle(timer); }
    }

    void Fetch()
    {
        for (int again = 0; again < 2; again++)
        {
            nint sample = _reader!.Next(out double time);
            if (sample != 0) { _latest = time; _ready.Enqueue((sample, _offset + time)); return; }
            // From the start again. The first frame comes one frame's time after the last one.
            _offset += _latest + _frame;
            _latest = 0;
            _reader.Start();
        }
        throw new COMException("There is nothing in it");
    }

    void Show(nint sample)
    {
        var r = _reader!;
        nint buffer = 0, texture = 0, input = 0;
        try
        {
            Must(((delegate* unmanaged<nint, uint, nint*, int>)At(sample, 40))(sample, 0, &buffer));
            uint slice = 0;
            nint dxgi = As(buffer, DxgiBuffer);
            if (dxgi != 0)
            {
                fixed (Guid* g = &Texture) Must(((delegate* unmanaged<nint, Guid*, nint*, int>)At(dxgi, 3))(dxgi, g, &texture));
                ((delegate* unmanaged<nint, uint*, int>)At(dxgi, 4))(dxgi, &slice);
                Free(ref dxgi);
            }
            else texture = Upload(sample);
            var from = new InputDesc { Dimension = 1, Slice = slice };
            Must(((delegate* unmanaged<nint, nint, nint, InputDesc*, nint*, int>)At(_videoDevice, 8))(_videoDevice, texture, _all, &from, &input));
            foreach (var s in _screens)
            {
                nint back = 0, view = 0;
                fixed (Guid* g = &Texture) Must(((delegate* unmanaged<nint, uint, Guid*, nint*, int>)At(s.Chain, 9))(s.Chain, 0, g, &back));
                try
                {
                    var to = new OutputDesc { Dimension = 1 };
                    Must(((delegate* unmanaged<nint, nint, nint, OutputDesc*, nint*, int>)At(_videoDevice, 9))(_videoDevice, back, _all, &to, &view));
                    // Cut to fill the screen. What is cut is measured on the picture as it lies in the file.
                    bool side = r.Turn % 2 == 1;
                    double sw = side ? s.H : s.W, sh = side ? s.W : s.H, scale = Math.Max(sw / r.W, sh / r.H), cw = sw / scale, ch = sh / scale;
                    var cut = new Native.Rc { Left = (int)Math.Round((r.W - cw) / 2), Top = (int)Math.Round((r.H - ch) / 2) };
                    (cut.Right, cut.Bottom) = (r.W - cut.Left, r.H - cut.Top);
                    var all = new Native.Rc { Right = s.W, Bottom = s.H };
                    ((delegate* unmanaged<nint, nint, uint, int, Native.Rc*, void>)At(_videoContext, 30))(_videoContext, _processor, 0, 1, &cut);
                    ((delegate* unmanaged<nint, nint, uint, int, Native.Rc*, void>)At(_videoContext, 31))(_videoContext, _processor, 0, 1, &all);
                    ((delegate* unmanaged<nint, nint, int, Native.Rc*, void>)At(_videoContext, 13))(_videoContext, _processor, 1, &all);
                    var stream = new Stream { Enable = 1, Input = input };
                    Must(((delegate* unmanaged<nint, nint, nint, uint, uint, Stream*, int>)At(_videoContext, 53))(_videoContext, _processor, view, 0, 1, &stream));
                }
                finally { Free(ref view); Free(ref back); }
                Must(((delegate* unmanaged<nint, uint, uint, int>)At(s.Chain, 8))(s.Chain, 0, 0));
                if (s.View == 0) { s.View = 1; _shown(s.Hwnd); }
            }
        }
        finally { Free(ref input); Free(ref texture); Free(ref buffer); }
    }

    /// <summary>A frame that the processor decoded goes to the card here.</summary>
    nint Upload(nint sample)
    {
        var r = _reader!;
        if (_upload == 0)
        {
            var d = new TextureDesc { W = (uint)r.W, H = (uint)r.H, Mips = 1, Array = 1, Format = r.Converted ? 87u : 103u, Count = 1, Bind = 0x20 };
            nint made = 0;
            Must(((delegate* unmanaged<nint, TextureDesc*, void*, nint*, int>)At(_device, 5))(_device, &d, null, &made));
            _upload = made;
        }
        nint buffer = 0;
        Must(((delegate* unmanaged<nint, nint*, int>)At(sample, 41))(sample, &buffer));
        try
        {
            byte* p;
            uint most, now;
            Must(((delegate* unmanaged<nint, byte**, uint*, uint*, int>)At(buffer, 3))(buffer, &p, &most, &now));
            try
            {
                int row = r.Converted ? Math.Abs(r.Stride) : r.Stride;
                if (row <= 0 || row * (long)r.H * (r.Converted ? 2 : 3) / 2 > now) throw new COMException("Less than a frame");
                // Upside down is only ever said of RGB, and then the first row is the last one.
                if (r.Converted && r.Stride < 0) { Turn(p, row, r.H); }
                ((delegate* unmanaged<nint, nint, uint, void*, void*, uint, uint, void>)At(_context, 48))(_context, _upload, 0, null, p, (uint)row, 0);
            }
            finally { ((delegate* unmanaged<nint, int>)At(buffer, 4))(buffer); }
        }
        finally { Free(ref buffer); }
        ((delegate* unmanaged<nint, uint>)At(_upload, 1))(_upload);
        return _upload;

        static void Turn(byte* p, int row, int h)
        {
            var one = new byte[row];
            fixed (byte* t = one) for (int y = 0; y < h / 2; y++)
            {
                byte* a = p + (long)y * row, b = p + (long)(h - 1 - y) * row;
                Buffer.MemoryCopy(a, t, row, row); Buffer.MemoryCopy(b, a, row, row); Buffer.MemoryCopy(t, b, row, row);
            }
        }
    }

    void Close()
    {
        while (_ready.TryDequeue(out var f)) Free(ref f.Sample);
        _reader?.Dispose();
        _reader = null;
        foreach (var s in _screens) Free(ref s.Chain);
        Free(ref _upload); Free(ref _processor); Free(ref _all); Free(ref _manager); Free(ref _videoContext); Free(ref _videoDevice);
        // The windows can only be given to another card once this one has let go of them.
        if (_context != 0) { ((delegate* unmanaged<nint, void>)At(_context, 110))(_context); ((delegate* unmanaged<nint, void>)At(_context, 111))(_context); }
        Free(ref _context); Free(ref _device);
    }
}
