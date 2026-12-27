using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Foundation.Metadata;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;
using WinRT;
using Guid = System.Guid;
using GuidAttribute = System.Runtime.InteropServices.GuidAttribute;

namespace FaceUnlock.Notch;

/// <summary>
/// Records one screen, and what the PC plays if wanted, to an .mp4. Never a microphone. Nothing is sent anywhere.
/// <para>ended is called once for every Start, on another thread. The sentence is null if all went well. With a sentence
/// there may still be a file: the part up to where it went wrong is kept if it can be played. The file can have another
/// name than was asked for, if there was one with that name already. If it doesn't exist, nothing was kept.</para>
/// </summary>
sealed class Recorder(Action<string, string?> ended)
{
    const int Rate = 48000;
    const string CantRecord = "Windows can't record this screen", Changed = "The screen changed", Full = "The disk is full", Short = "The recording was too short",
        Slept = "The PC went to sleep", Lost = "The graphics card stopped", CantWrite = "Windows can't save to that folder", NoCodec = "Windows can't make videos on this PC",
        Large = "The file can't get any bigger on this disk", Broken = "The recording stopped by itself", Already = "Another recording is still running";

    readonly object _gate = new();
    readonly List<Take> _all = []; // also those that are still finishing their file
    Take? _now;

    static readonly Lazy<bool> _able = new(() =>
    {
        try
        {
            // Version 1903 is the first that can be handed a screen without asking the person to pick it.
            return Environment.OSVersion.Version.Build >= 18362
                && ApiInformation.IsMethodPresent("Windows.Graphics.Capture.Direct3D11CaptureFramePool", "CreateFreeThreaded")
                && GraphicsCaptureSession.IsSupported();
        }
        catch (Exception) { return false; }
    });
    /// <summary>Whether this Windows can do it at all.</summary>
    public static bool Able => _able.Value;

    /// <summary>The first picture is in the file, so a clock can start. Called on another thread, once for a recording at most.</summary>
    public event Action? Started;

    /// <summary>How long the recording is by now. 0 while it starts, and once it's stopped.</summary>
    public TimeSpan Length { get { lock (_gate) return _now?.Length ?? default; } }

    public void Start(nint monitor, string file, bool sound)
    {
        string? wrong = null;
        lock (_gate)
        {
            if (_now != null) wrong = Already;
            else
            {
                var take = new Take(this, monitor, file, sound);
                try
                {
                    var t = new Thread(take.Work) { IsBackground = true, Name = "Recorder", Priority = ThreadPriority.AboveNormal };
                    t.TrySetApartmentState(ApartmentState.MTA);
                    (_now, take.Thread) = (take, t);
                    _all.Add(take);
                    t.Start();
                }
                catch (Exception) { _now = null; _all.Remove(take); wrong = CantRecord; }
            }
        }
        if (wrong != null) ThreadPool.QueueUserWorkItem(_ => { try { ended(file, wrong); } catch (Exception) { } });
    }

    /// <summary>Finishes the file, which takes a moment. ended is called then.</summary>
    public void Stop()
    {
        lock (_gate) { _now?.Stop(); _now = null; }
    }

    /// <summary>For when the app closes: stops, and waits until the file is complete. False if that took too long. ended must not wait for the thread that calls this.</summary>
    public bool Finish(TimeSpan most)
    {
        Stop();
        Thread[] left;
        lock (_gate) left = [.. _all.Select(t => t.Thread!)];
        var clock = Stopwatch.StartNew();
        foreach (var t in left)
            if (t != Thread.CurrentThread && !t.Join(TimeSpan.FromMilliseconds(Math.Max(0, (most - clock.Elapsed).TotalMilliseconds)))) return false;
        return true;
    }

    void Begun() { try { Started?.Invoke(); } catch (Exception) { } }

    void Over(Take t, string file, string? trouble)
    {
        lock (_gate) if (_now == t) _now = null; // before telling, so that Start works from within it
        try { ended(file, trouble); } catch (Exception) { }
        lock (_gate) _all.Remove(t);
    }

    /// <summary>One picture of our own on the graphics card. The encoder may still be reading it a while after it was handed over.</summary>
    sealed class Slot(nint texture, IDirect3DSurface surface)
    {
        public readonly nint Texture = texture;
        public readonly IDirect3DSurface Surface = surface;
        public int Held, Out; // by the queue here, and by the encoder
        public bool Gone;
    }

    /// <summary>One recording, from Start until its file is complete.</summary>
    sealed unsafe class Take(Recorder owner, nint monitor, string file, bool sound)
    {
        public Thread? Thread;

        // Wakes the one thread that does nearly everything. Windows' own threads only leave something here.
        readonly object _gate = new();
        bool _woken, _stop;
        string? _fault;

        // The newest picture from Windows. It stays borrowed until there's a newer one.
        readonly object _frames = new();
        Direct3D11CaptureFrame? _held;
        bool _fresh, _shut;

        // Our own pictures.
        const int Most = 24;
        readonly object _slots = new();
        readonly List<Slot> _all = [];
        readonly Stack<Slot> _free = [];
        int _forgotten;

        nint _device, _context;
        IDirect3DDevice? _direct;
        GraphicsCaptureItem? _item;
        Direct3D11CaptureFramePool? _pool;
        GraphicsCaptureSession? _session;
        SizeInt32 _size;
        int _wide, _high;
        bool _begun;
        long _zero; // the moment at which the file begins, in units of 100 ns

        static long Clock => Stopwatch.GetElapsedTime(0).Ticks;
        public TimeSpan Length => Volatile.Read(ref _zero) is not 0 and var z ? new(Math.Max(0, Clock - z)) : default;

        public void Stop() { lock (_gate) { _stop = true; Wake(); } }
        void Wake() { lock (_gate) { _woken = true; Monitor.PulseAll(_gate); } }
        void Fault(string what) { lock (_gate) { _fault ??= what; Wake(); } }
        bool Ending { get { lock (_gate) return _stop || _fault != null; } }

        public void Work()
        {
            string? trouble = null;
            string result = file, temp = "";
            bool fine = false;
            Ears? ears = null;
            try
            {
                fine = timeBeginPeriod(1) == 0; // or waiting for a 30th of a second would take up to a half longer
                result = file = Path.GetFullPath(file);
                string folder = Path.GetDirectoryName(file)!;
                try { Directory.CreateDirectory(folder); } catch (Exception e) { trouble = Reason(e.HResult) ?? CantWrite; }
                if (trouble == null && Room(folder) < Enough) trouble = Full;
                if (trouble == null && Open())
                {
                    if (sound)
                    {
                        ears = new();
                        if (!ears.Works) { ears.Dispose(); ears = null; }
                    }
                    temp = file + ".recording";
                    // Not every encoder can do every size, and some fail only once they get to work.
                    (int Long, int Short, bool Hardware, bool Sound)[] ways = [(3840, 2160, true, true), (1920, 1080, true, true), (1920, 1080, false, true), (1920, 1080, false, false)];
                    string? wrong = null;
                    foreach (var way in ways)
                    {
                        if (!way.Sound && ears == null) break; // the same as the one before
                        bool again = Encode(way.Long, way.Short, way.Hardware, way.Sound ? ears?.Tape : null, folder, temp, out var now);
                        wrong ??= now;
                        if (now == null) wrong = null;
                        if (!again || Ending) break;
                    }
                    lock (_gate) trouble = _fault ?? wrong;
                }
                else trouble ??= _fault ?? (_stop ? Short : CantRecord);
            }
            catch (Exception e) { trouble ??= Reason(e.HResult) ?? CantRecord; }
            Volatile.Write(ref _zero, 0);
            try { ears?.Dispose(); } catch (Exception) { }
            try { Close(); } catch (Exception) { }
            if (fine) timeEndPeriod(1);

            if (temp != "")
                try
                {
                    bool good;
                    using (var s = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) good = Playable(s);
                    if (good) result = Name(temp, file);
                    else { File.Delete(temp); trouble ??= Broken; }
                }
                catch (Exception) { trouble ??= CantWrite; try { File.Delete(temp); } catch (Exception) { } }
            owner.Over(this, result, trouble);
            // The last of Windows' objects are let go when their wrappers are collected. This app would otherwise do that much later.
            GC.Collect();
        }

        /// <summary>Gives the finished file its name, or one like it if that's taken.</summary>
        static string Name(string temp, string file)
        {
            string start = Path.Combine(Path.GetDirectoryName(file)!, Path.GetFileNameWithoutExtension(file)), end = Path.GetExtension(file);
            for (int i = 1, tries = 0; ; )
            {
                string to = i == 1 ? file : $"{start} ({i}){end}";
                if (File.Exists(to) && i < 1000) { i++; continue; }
                try { File.Move(temp, to); return to; }
                catch (Exception) when (tries < 20) { tries++; Thread.Sleep(150); } // a virus scanner often looks at new files first
                catch (Exception)
                {
                    // It's complete, so it's better kept under any name than lost.
                    return temp;
                }
            }
        }

        // ---- the picture ----

        /// <summary>Opens the graphics card and the screen, and waits for the first picture. False if there is none.</summary>
        bool Open()
        {
            // Hardware first. Without any, Windows can do it all by itself.
            if (D3D11CreateDevice(0, 1, 0, 0x20, 0, 0, 7, out _device, 0, out _context) < 0)
                Check(D3D11CreateDevice(0, 5, 0, 0x20, 0, 0, 7, out _device, 0, out _context));
            nint multi = Query(_device, new("9B7E4E00-342C-4106-A19F-4F2704F689F0")); // ID3D11Multithread
            ((delegate* unmanaged[Stdcall]<nint, int, int>)Slots(multi)[5])(multi, 1); // SetMultithreadProtected
            Marshal.Release(multi);
            nint dxgi = Query(_device, new("54EC77FA-1377-44E6-8C32-88FD5F44C84C")), made = 0; // IDXGIDevice
            try { Check(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out made)); _direct = MarshalInterface<IDirect3DDevice>.FromAbi(Direct(made, out nint d)); Marshal.Release(d); }
            finally { Marshal.Release(dxgi); if (made != 0) Marshal.Release(made); }

            _item = Screen(monitor);
            _item.Closed += Unplugged;
            _size = _item.Size;
            if (_size.Width < 2 || _size.Height < 2) return false;
            // One is borrowed all the time, which leaves two for Windows to draw to.
            _pool = Direct3D11CaptureFramePool.CreateFreeThreaded(_direct, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, _size);
            _pool.FrameArrived += Arrived;
            _session = _pool.CreateCaptureSession(_item);
            try { NoBorder(_session); } catch (Exception) { } // then with it
            _session.StartCapture();

            long until = Environment.TickCount64 + 5000;
            while (!Ending)
            {
                SizeInt32? seen = null;
                lock (_frames) if (_held != null) seen = _held.ContentSize;
                if (seen is { } s)
                {
                    if (s.Width == _size.Width && s.Height == _size.Height) { (_wide, _high) = (s.Width & ~1, s.Height & ~1); return true; }
                    if (s.Width < 2 || s.Height < 2) return false;
                    // It changed in between. Nothing is recorded yet, so it simply begins again.
                    lock (_frames) { _held?.Dispose(); _held = null; _size = s; }
                    _pool.Recreate(_direct, DirectXPixelFormat.B8G8R8A8UIntNormalized, 3, s);
                }
                long left = until - Environment.TickCount64;
                if (left <= 0) return false;
                Rest((int)left);
            }
            return false;
        }

        /// <summary>Waits until something happens, or the time is over.</summary>
        void Rest(int ms)
        {
            lock (_gate)
            {
                if (!_woken && ms > 0) Monitor.Wait(_gate, ms);
                _woken = false;
            }
        }

        void Unplugged(GraphicsCaptureItem i, object o) => Fault(Changed);

        void Arrived(Direct3D11CaptureFramePool pool, object o)
        {
            try
            {
                bool first = false;
                lock (_frames)
                {
                    if (_shut) return;
                    while (pool.TryGetNextFrame() is { } f)
                    {
                        first |= _held == null;
                        _held?.Dispose();
                        (_held, _fresh) = (f, true);
                    }
                }
                if (first) Wake();
            }
            catch (Exception) { } // it's just being closed
        }

        /// <summary>Ends the capture, and with it the coloured border around the screen. What's already copied stays.</summary>
        void Shut()
        {
            lock (_frames)
            {
                if (_shut) return;
                _shut = true;
                try { _held?.Dispose(); } catch (Exception) { }
                _held = null;
            }
            // Not while holding the lock, because a picture that is just arriving waits for it.
            try { if (_item != null) _item.Closed -= Unplugged; } catch (Exception) { }
            try { if (_pool != null) _pool.FrameArrived -= Arrived; } catch (Exception) { }
            try { _session?.Dispose(); } catch (Exception) { }
            try { _pool?.Dispose(); } catch (Exception) { }
            (_session, _pool, _item) = (null, null, null);
        }

        void Close()
        {
            Shut();
            lock (_slots)
            {
                foreach (var s in _all) Free(s);
                _all.Clear();
                _free.Clear();
            }
            try { _direct?.Dispose(); } catch (Exception) { }
            _direct = null;
            if (_context != 0) Marshal.Release(_context);
            if (_device != 0) Marshal.Release(_device);
            _context = _device = 0;
        }

        static void Free(Slot s)
        {
            if (s.Gone) return;
            s.Gone = true;
            // Only our own hold on it. Whatever still reads it has its own.
            try { s.Surface.Dispose(); } catch (Exception) { }
            Marshal.Release(s.Texture);
        }

        void Drop(Slot s, bool fromEncoder)
        {
            lock (_slots)
            {
                if (fromEncoder) s.Out--; else s.Held--;
                if (!s.Gone && s.Held == 0 && s.Out == 0) _free.Push(s);
            }
        }

        /// <summary>Copies the newest picture into one of our own. Null if there's no newer one than last time, or the screen has another size now.</summary>
        Slot? Copy()
        {
            lock (_frames)
            {
                if (!_fresh || _held == null) return null;
                _fresh = false;
                var size = _held.ContentSize;
                if (size.Width != _size.Width || size.Height != _size.Height) { Fault(Changed); return null; }
                nint surface = MarshalInterface<IDirect3DSurface>.FromManaged(_held.Surface), access = 0, from = 0;
                try
                {
                    access = Query(surface, new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1")); // IDirect3DDxgiInterfaceAccess
                    Guid texture = Texture2D;
                    Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slots(access)[3])(access, &texture, &from)); // GetInterface
                    var to = Empty();
                    var box = stackalloc uint[] { 0, 0, 0, (uint)_wide, (uint)_high, 1 }; // left, top, front, right, bottom, back
                    ((delegate* unmanaged[Stdcall]<nint, nint, uint, uint, uint, uint, nint, uint, uint*, void>)Slots(_context)[46])(_context, to.Texture, 0, 0, 0, 0, from, 0, box); // CopySubresourceRegion
                    return to;
                }
                finally
                {
                    if (from != 0) Marshal.Release(from);
                    if (access != 0) Marshal.Release(access);
                    if (surface != 0) Marshal.Release(surface);
                }
            }
        }

        /// <summary>A picture that nobody reads any more, or a new one. It's held once.</summary>
        Slot Empty()
        {
            lock (_slots)
            {
                if (_free.TryPop(out var s)) { s.Held = 1; return s; }
                // Windows says when it's done with one. Should it ever not, they are left to it instead of piling up here.
                if (_all.Count >= Most && _all.FindIndex(a => a.Held == 0) is >= 0 and var i)
                {
                    Free(_all[i]);
                    _all.RemoveAt(i);
                    if (++_forgotten % Most == 0) GC.Collect(); // their last hold is a wrapper that waits for this
                }
                // Width, height, mips, array, BGRA with 8 bits, samples and quality, default use, readable by shaders and drawable, no CPU access, not shared.
                var form = stackalloc uint[] { (uint)_wide, (uint)_high, 1, 1, 87, 1, 0, 0, 0x8 | 0x20, 0, 0 };
                nint texture = 0, dxgi = 0, made = 0, abi = 0;
                try
                {
                    Check(((delegate* unmanaged[Stdcall]<nint, uint*, nint, nint*, int>)Slots(_device)[5])(_device, form, 0, &texture)); // CreateTexture2D
                    dxgi = Query(texture, new("CAFCB56C-6AC3-4889-BF47-9E23BBD260EC")); // IDXGISurface
                    Check(CreateDirect3D11SurfaceFromDXGISurface(dxgi, out made));
                    abi = Query(made, typeof(IDirect3DSurface).GUID);
                    s = new(texture, MarshalInterface<IDirect3DSurface>.FromAbi(abi)) { Held = 1 };
                    texture = 0; // now the slot's
                    _all.Add(s);
                    return s;
                }
                finally
                {
                    if (abi != 0) Marshal.Release(abi);
                    if (made != 0) Marshal.Release(made);
                    if (dxgi != 0) Marshal.Release(dxgi);
                    if (texture != 0) Marshal.Release(texture);
                }
            }
        }

        // ---- the file ----

        /// <summary>One try at making the file. While it lasts, the encoder asks for pictures and sound, and gets each when its time has come.</summary>
        sealed class Asked
        {
            public readonly Queue<(MediaStreamSourceSampleRequest Request, MediaStreamSourceSampleRequestDeferral Deferral)> Pictures = new(), Sounds = new();
            public bool Over;
        }

        static void Give((MediaStreamSourceSampleRequest Request, MediaStreamSourceSampleRequestDeferral Deferral) to, MediaStreamSample? sample)
        {
            try { to.Request.Sample = sample; } // none says that this was all
            finally { to.Deferral.Complete(); }
        }

        /// <summary>Records until told to stop, or something goes wrong. True if it failed right away, so that another way is worth a try.</summary>
        bool Encode(int longest, int shortest, bool hardware, Tape? tape, string folder, string temp, out string? wrong)
        {
            wrong = null;
            IRandomAccessStream? stream = null;
            MediaStreamSource? source = null;
            var asked = new Asked();
            var queue = new Queue<(long Number, Slot Picture)>();
            Slot? now = null;
            var cancel = new CancellationTokenSource(); // never disposed, as a transcode that hangs may still look at it
            Task? work = null;
            long given = 0, shown = 0; // how many pictures the encoder has, and up to which time

            void OnAsked(MediaStreamSource _, MediaStreamSourceSampleRequestedEventArgs e)
            {
                try
                {
                    var request = e.Request;
                    bool isSound = tape != null && (request.StreamDescriptor is AudioStreamDescriptor || request.StreamDescriptor.Name == "sound");
                    var one = (request, request.GetDeferral());
                    lock (_gate)
                        if (!asked.Over)
                        {
                            (isSound ? asked.Sounds : asked.Pictures).Enqueue(one);
                            Wake();
                            return;
                        }
                    Give(one, null);
                }
                catch (Exception) { }
            }
            // Windows takes back all it asked for before this, but still wants to be told that each is done with.
            void OnStarting(MediaStreamSource _, MediaStreamSourceStartingEventArgs e)
            {
                try
                {
                    List<(MediaStreamSourceSampleRequest, MediaStreamSourceSampleRequestDeferral Deferral)> old;
                    lock (_gate) { old = [.. asked.Pictures, .. asked.Sounds]; asked.Pictures.Clear(); asked.Sounds.Clear(); }
                    foreach (var o in old) try { o.Deferral.Complete(); } catch (Exception) { }
                    e.Request.SetActualStartPosition(TimeSpan.Zero);
                }
                catch (Exception) { }
            }

            try
            {
                try { stream = Wait(FileRandomAccessStream.OpenAsync(temp, FileAccessMode.ReadWrite, StorageOpenOptions.AllowOnlyReaders, FileOpenDisposition.CreateAlways).AsTask(), 20_000); }
                catch (Exception e) { wrong = Reason(e.HResult) ?? CantWrite; return false; }

                var (width, height) = Fit(_wide, _high, longest, shortest);
                var raw = VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8, (uint)_wide, (uint)_high);
                (raw.FrameRate.Numerator, raw.FrameRate.Denominator) = (Pace.Second, 1);
                (raw.PixelAspectRatio.Numerator, raw.PixelAspectRatio.Denominator) = (1, 1);
                var picture = new VideoStreamDescriptor(raw) { Name = "picture" };
                source = tape == null ? new(picture) : new(picture, new AudioStreamDescriptor(AudioEncodingProperties.CreatePcm(Rate, 2, 16)) { Name = "sound" });
                source.BufferTime = TimeSpan.Zero;
                source.Starting += OnStarting;
                source.SampleRequested += OnAsked;

                var profile = new MediaEncodingProfile();
                profile.Container.Subtype = "MPEG4";
                var video = profile.Video;
                (video.Subtype, video.Width, video.Height, video.Bitrate) = ("H264", (uint)width, (uint)height, (uint)Bits(width, height));
                (video.FrameRate.Numerator, video.FrameRate.Denominator) = (Pace.Second, 1);
                (video.PixelAspectRatio.Numerator, video.PixelAspectRatio.Denominator) = (1, 1);
                if (tape != null) profile.Audio = AudioEncodingProperties.CreateAac(Rate, 2, 192_000);

                var coder = new MediaTranscoder { HardwareAccelerationEnabled = hardware };
                var ready = Wait(coder.PrepareMediaStreamSourceTranscodeAsync(source, stream, profile).AsTask(), 20_000);
                if (!ready.CanTranscode) { wrong = NoCodec; return true; }
                work = ready.TranscodeAsync().AsTask(cancel.Token);
                _ = work.ContinueWith(_ => Wake(), TaskScheduler.Default);

                bool small = Small(folder);
                long zero = 0, tick = 0, end = -1, heard = 0, looked = 0, tidied = 0, asleep = Asleep(), before = Clock, last = before;
                var some = new short[SoundPart * 2];
                var bytes = new byte[some.Length * 2];

                // Whatever ends it, both streams end together, on a whole picture.
                void End(long at)
                {
                    end = Math.Max(1, at);
                    Shut();
                }

                while (!work.IsCompleted)
                {
                    long time = Clock, gap = time - before;
                    before = time;
                    bool pictureAsked, soundAsked;
                    lock (_gate) (pictureAsked, soundAsked) = (asked.Pictures.Count > 0, asked.Sounds.Count > 0);
                    if (pictureAsked) last = time;
                    // An encoder that asks for nothing hangs. At the end it may need long for a slow disk.
                    if (time - last > (end < 0 ? 15 : 120) * Second) { cancel.Cancel(); wrong = Broken; break; }

                    if (zero == 0)
                    {
                        if (pictureAsked)
                        {
                            // The file begins now, and the sound with it.
                            zero = time;
                            tape?.Begin(zero);
                            Volatile.Write(ref _zero, zero);
                        }
                        else { Rest(100); continue; }
                    }

                    long past = time - zero, due = Pace.At(past);
                    if (end < 0)
                    {
                        // The clock goes on while the PC sleeps, and nobody wants hours of a still picture.
                        long slept = Asleep();
                        if (slept - asleep > 2 * Second || gap > 10 * Second) { Fault(Slept); End(Pace.At(past - gap) + 1); }
                        asleep = slept;
                    }
                    if (end < 0 && Removed()) { Fault(Lost); while (queue.TryDequeue(out var q)) Drop(q.Picture, false); End(shown); tick = end; }
                    if (end < 0 && time - looked > Second)
                    {
                        looked = time;
                        if (Room(folder) < Enough) Fault(Full);
                        else if (small && Size(stream) > 4_000_000_000) Fault(Large);
                    }
                    if (end < 0)
                    {
                        // Only so many different pictures wait at once. An encoder that's slower than that gets some of them twice.
                        try
                        {
                            if (due >= tick && (now == null || Different(queue) < Waiting) && Copy() is { } newer)
                            {
                                if (now != null) Drop(now, false);
                                now = newer;
                            }
                        }
                        catch (Exception) { Fault(Lost); } // what's there so far is still finished
                        if (Ending) End(due + 1);
                    }
                    // A still screen sends nothing new, so the last picture goes in again.
                    for (long to = end < 0 ? due + 1 : end; tick < to; tick++)
                        if (now != null && queue.Count < 60)
                        {
                            lock (_slots) now.Held++;
                            queue.Enqueue((tick, now));
                        }

                    while (Next(asked.Pictures, queue.Count > 0 || end >= 0 && tick >= end) is { } one)
                    {
                        if (!queue.TryDequeue(out var q)) { Give(one, null); continue; }
                        MediaStreamSample? sample = null;
                        lock (_slots) q.Picture.Out++;
                        Drop(q.Picture, false);
                        try
                        {
                            sample = MediaStreamSample.CreateFromDirect3D11Surface(q.Picture.Surface, new(Pace.Time(q.Number)));
                            sample.Duration = new(Pace.Time(q.Number + 1) - Pace.Time(q.Number));
                            sample.KeyFrame = true;
                            var its = q.Picture;
                            int once = 0;
                            sample.Processed += (_, _) => { if (Interlocked.Exchange(ref once, 1) == 0) Drop(its, true); };
                        }
                        catch (Exception)
                        {
                            // The encoder got none of it. The graphics card is most likely gone, which ends it cleanly here.
                            Fault(Lost);
                            sample = null;
                        }
                        if (sample == null)
                        {
                            Drop(q.Picture, true);
                            while (queue.TryDequeue(out var r)) Drop(r.Picture, false);
                            End(shown);
                            tick = end;
                        }
                        else if (++given == 2 && !_begun) { _begun = true; owner.Begun(); } // it asks again, so it took the first
                        if (sample != null) shown = q.Number + 1;
                        Give(one, sample);
                    }

                    if (tape != null)
                        while (true)
                        {
                            long all = end < 0 ? long.MaxValue : end * (Rate / Pace.Second);
                            int part = (int)Math.Min(SoundPart, Math.Max(0, all - heard));
                            // Windows hands sound over a little late, so it's only passed on when it must be there.
                            if (Next(asked.Sounds, part == 0 || past >= Samples.Time(heard + part) + SoundLate) is not { } one) break;
                            MediaStreamSample? sample = null;
                            if (part > 0)
                                try
                                {
                                    var piece = some.AsSpan(0, part * 2);
                                    tape.Read(heard, piece);
                                    MemoryMarshal.AsBytes(piece).CopyTo(bytes);
                                    var buffer = new Windows.Storage.Streams.Buffer((uint)part * 4);
                                    WindowsRuntimeBufferExtensions.CopyTo(bytes, 0, buffer, 0, part * 4);
                                    buffer.Length = (uint)part * 4;
                                    sample = MediaStreamSample.CreateFromBuffer(buffer, new(Samples.Time(heard)));
                                    sample.Duration = new(Samples.Time(heard + part) - Samples.Time(heard));
                                    sample.KeyFrame = true;
                                    heard += part;
                                }
                                catch (Exception) { sample = null; Fault(Broken); }
                            Give(one, sample);
                        }

                    if (time - tidied > 10 * Second)
                    {
                        // Each sample leaves a small wrapper that holds memory which .NET doesn't see.
                        tidied = time;
                        GC.Collect(0);
                    }

                    long next = end < 0 ? Pace.Time(tick) : past + Second / 10;
                    if (tape != null && soundAsked) next = Math.Min(next, Samples.Time(heard + SoundPart) + SoundLate);
                    Rest((int)Math.Clamp((zero + next - Clock) / 10_000, 1, 100));
                }

                // Its own failure, or that it was cancelled. A hanging one is left behind.
                if (Task.WaitAny([work], 10_000) != 0) { wrong ??= Broken; return false; }
                if (work.Exception?.InnerException is { } failed) wrong = Reason(failed.HResult) ?? (given < Pace.Second ? CantRecord : Broken);
                else if (work.IsCanceled) wrong ??= Broken;
                else { Wait(stream.FlushAsync().AsTask(), 60_000); if (end < 0) wrong = Broken; }
            }
            catch (Exception e)
            {
                wrong ??= Reason(e.HResult) ?? (given < Pace.Second ? CantRecord : Broken);
                cancel.Cancel();
            }
            finally
            {
                List<(MediaStreamSourceSampleRequest, MediaStreamSourceSampleRequestDeferral)> left;
                lock (_gate) { asked.Over = true; left = [.. asked.Pictures, .. asked.Sounds]; asked.Pictures.Clear(); asked.Sounds.Clear(); }
                foreach (var one in left) try { Give(one, null); } catch (Exception) { }
                try { if (work != null) Task.WaitAny([work], 10_000); } catch (Exception) { }
                if (source != null) try { source.SampleRequested -= OnAsked; source.Starting -= OnStarting; } catch (Exception) { }
                foreach (var (_, p) in queue) Drop(p, false);
                if (now != null) Drop(now, false);
                lock (_frames) _fresh = _held != null; // another try begins with the same picture
                Volatile.Write(ref _zero, 0);
                try { stream?.Dispose(); } catch (Exception) { }
            }
            return wrong is CantRecord or NoCodec or Broken && given < Pace.Second;
        }

        (MediaStreamSourceSampleRequest, MediaStreamSourceSampleRequestDeferral)? Next(Queue<(MediaStreamSourceSampleRequest, MediaStreamSourceSampleRequestDeferral)> from, bool ready)
        {
            lock (_gate) return ready && from.TryDequeue(out var one) ? one : null;
        }

        static int Different(Queue<(long, Slot Picture)> queue)
        {
            int n = 0;
            Slot? last = null;
            foreach (var (_, p) in queue) if (p != last) { n++; last = p; }
            return n;
        }

        bool Removed() => ((delegate* unmanaged[Stdcall]<nint, int>)Slots(_device)[39])(_device) != 0; // GetDeviceRemovedReason
    }

    const long Second = 10_000_000, SoundLate = Second * 3 / 20, Enough = 200_000_000;
    const int SoundPart = 960, Waiting = 8;

    static T Wait<T>(Task<T> t, int ms) => Task.WaitAny([t], ms) == 0 ? t.GetAwaiter().GetResult() : throw new TimeoutException();

    /// <summary>How many bytes are free in a folder. Unknown counts as plenty.</summary>
    static long Room(string folder) => GetDiskFreeSpaceExW(folder, out long free, 0, 0) ? free : long.MaxValue;

    static ulong Size(IRandomAccessStream s) { try { return s.Size; } catch (Exception) { return 0; } }

    /// <summary>Whether the disk is of the old kind that can't hold files over 4 GB.</summary>
    static bool Small(string folder) { try { return new DriveInfo(Path.GetPathRoot(folder)!).DriveFormat is "FAT32" or "FAT"; } catch (Exception) { return false; } }

    /// <summary>How long the PC has been asleep altogether since it was turned on, in units of 100 ns.</summary>
    static long Asleep() => QueryUnbiasedInterruptTime(out long awake) ? Stopwatch.GetElapsedTime(0).Ticks - awake : 0;

    // ---- Windows' interfaces that aren't in the .NET ones for version 2004, called by hand ----

    internal static readonly Guid Texture2D = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");

    [DllImport("d3d11.dll", ExactSpelling = true)] internal static extern int D3D11CreateDevice(nint adapter, int kind, nint software, uint flags, nint levels, uint count, uint sdk, out nint device, nint level, out nint context);
    [DllImport("d3d11.dll", ExactSpelling = true)] internal static extern int CreateDirect3D11DeviceFromDXGIDevice(nint dxgi, out nint device);
    [DllImport("d3d11.dll", ExactSpelling = true)] static extern int CreateDirect3D11SurfaceFromDXGISurface(nint dxgi, out nint surface);
    [DllImport("combase.dll", ExactSpelling = true)] static extern int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [DllImport("combase.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string text, int length, out nint made);
    [DllImport("combase.dll", ExactSpelling = true)] static extern int WindowsDeleteString(nint text);
    [DllImport("winmm.dll", ExactSpelling = true)] static extern int timeBeginPeriod(uint ms);
    [DllImport("winmm.dll", ExactSpelling = true)] static extern int timeEndPeriod(uint ms);
    [DllImport("kernel32.dll", ExactSpelling = true)] static extern bool QueryUnbiasedInterruptTime(out long time);
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)] static extern bool GetDiskFreeSpaceExW(string folder, out long free, nint total, nint all);

    internal static unsafe nint* Slots(nint o) => *(nint**)o;
    internal static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr, -1); }
    internal static nint Query(nint o, Guid iid) { Check(Marshal.QueryInterface(o, in iid, out nint made)); return made; }
    internal static nint Direct(nint o, out nint made) => made = Query(o, typeof(IDirect3DDevice).GUID);

    internal static nint Factory(string name, Guid iid)
    {
        Check(WindowsCreateString(name, name.Length, out nint text));
        try { Check(RoGetActivationFactory(text, in iid, out nint made)); return made; }
        finally { WindowsDeleteString(text); }
    }

    static unsafe GraphicsCaptureItem Screen(nint monitor)
    {
        nint factory = Factory("Windows.Graphics.Capture.GraphicsCaptureItem", new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")), made = 0; // IGraphicsCaptureItemInterop
        try
        {
            Guid iid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760"); // IGraphicsCaptureItem
            Check(((delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)Slots(factory)[4])(factory, monitor, &iid, &made)); // CreateForMonitor
            return GraphicsCaptureItem.FromAbi(made);
        }
        finally { if (made != 0) Marshal.Release(made); Marshal.Release(factory); }
    }

    /// <summary>Windows 11 can leave out the yellow border. It wants to be asked first, and may say no.</summary>
    /// <returns>Whether there will be none.</returns>
    internal static unsafe bool NoBorder(GraphicsCaptureSession session)
    {
        if (!ApiInformation.IsPropertyPresent("Windows.Graphics.Capture.GraphicsCaptureSession", "IsBorderRequired")) return false;
        nint factory = Factory("Windows.Graphics.Capture.GraphicsCaptureAccess", new("743ED370-06EC-5040-A58A-901F0F757095")), asking = 0, info = 0; // IGraphicsCaptureAccessStatics
        bool allowed;
        try
        {
            Check(((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)Slots(factory)[6])(factory, 0, &asking)); // RequestAccessAsync(Borderless)
            info = Query(asking, new("00000036-0000-0000-C000-000000000046")); // IAsyncInfo
            int status = 0;
            for (int i = 0; i < 200; i++)
            {
                Check(((delegate* unmanaged[Stdcall]<nint, int*, int>)Slots(info)[7])(info, &status)); // Status
                if (status != 0) break;
                Thread.Sleep(10);
            }
            allowed = status == 1 && ((delegate* unmanaged[Stdcall]<nint, int*, int>)Slots(asking)[8])(asking, &status) >= 0 && status == 4; // GetResults, and Allowed
        }
        finally { if (info != 0) Marshal.Release(info); if (asking != 0) Marshal.Release(asking); Marshal.Release(factory); }
        nint own = MarshalInspectable<object>.FromManaged(session), third = 0;
        try
        {
            third = Query(own, new("F2CDD966-22AE-5EA1-9596-3A289344C3BE")); // IGraphicsCaptureSession3
            return ((delegate* unmanaged[Stdcall]<nint, byte, int>)Slots(third)[7])(third, 0) >= 0 && allowed; // IsBorderRequired = false
        }
        finally { if (third != 0) Marshal.Release(third); if (own != 0) Marshal.Release(own); }
    }

    // ---- the sound ----

    /// <summary>Listens to what goes to the speakers and puts it on a tape. It moves along when other speakers are chosen.</summary>
    sealed class Ears : IDisposable
    {
        [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudio
        {
            [PreserveSig] int Initialize(int share, uint flags, long buffer, long period, nint format, nint session);
            [PreserveSig] int GetBufferSize(out uint frames);
            [PreserveSig] int GetStreamLatency(out long latency);
            [PreserveSig] int GetCurrentPadding(out uint frames);
            [PreserveSig] int IsFormatSupported(int share, nint format, out nint closest);
            [PreserveSig] int GetMixFormat(out nint format);
            [PreserveSig] int GetDevicePeriod(out long normal, out long least);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(nint handle);
            [PreserveSig] int GetService(in Guid iid, [MarshalAs(UnmanagedType.Interface)] out object? service);
        }
        [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ICapture
        {
            [PreserveSig] int GetBuffer(out nint data, out uint frames, out uint flags, out long position, out long time);
            [PreserveSig] int ReleaseBuffer(uint frames);
            [PreserveSig] int GetNextPacketSize(out uint frames);
        }

        const uint Loopback = 0x20000, Convert = 0x80000000, Quality = 0x08000000, Silent = 2, NoTime = 4;

        public readonly Tape Tape = new();
        readonly ManualResetEvent _stop = new(false);
        readonly ManualResetEventSlim _known = new();
        readonly Thread _thread;
        volatile bool _works;

        public Ears()
        {
            _thread = new(Work) { IsBackground = true, Name = "Recorder sound", Priority = ThreadPriority.AboveNormal };
            _thread.TrySetApartmentState(ApartmentState.MTA);
            _thread.Start();
        }

        /// <summary>Whether the speakers could be opened. Waits a moment for them.</summary>
        public bool Works => _known.Wait(3000) && _works;

        public void Dispose() { _stop.Set(); _thread.Join(2000); }

        void Work()
        {
            while (!_stop.WaitOne(0))
            {
                bool worked = false;
                try { worked = Listen(true) || Listen(false); } catch (Exception) { }
                _known.Set();
                if (_stop.WaitOne(worked ? 100 : 1000)) return;
            }
        }

        /// <summary>Listens until it's told to stop or the speakers change. Windows does the converting if it can, and otherwise this does. False if it couldn't start.</summary>
        unsafe bool Listen(bool convert)
        {
            object? all = null, client = null, service = null;
            Sound.IDevice? device = null;
            nint mix = 0;
            bool started = false;
            try
            {
                all = new Sound.Enumerator();
                var devices = (Sound.IEnumerator)all;
                if (devices.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device.GetId(out var id) != 0) return false;
                if (device.Activate(typeof(IAudio).GUID, 23, 0, out client) != 0) return false;
                var audio = (IAudio)client;
                Samples? samples = null;
                // A second of room, so that a hold-up loses nothing.
                if (convert)
                {
                    var plain = stackalloc byte[18]; // WAVEFORMATEX: PCM, 2 channels, 48000 a second, 16 bits
                    new Span<byte>(plain, 18).Clear();
                    (*(ushort*)plain, *(ushort*)(plain + 2), *(int*)(plain + 4), *(int*)(plain + 8), *(ushort*)(plain + 12), *(ushort*)(plain + 14)) = (1, 2, Rate, Rate * 4, 4, 16);
                    if (audio.Initialize(0, Loopback | Convert | Quality, Second, 0, (nint)plain, 0) != 0) return false;
                }
                else
                {
                    if (audio.GetMixFormat(out mix) != 0 || mix == 0) return false;
                    if (Beat.Shape.From(new((void*)mix, *(ushort*)(mix + 16) >= 22 ? 40 : 18)) is not { } shape) return false;
                    if (audio.Initialize(0, Loopback, Second, 0, mix, 0) != 0) return false;
                    samples = new(shape);
                }
                if (audio.GetService(typeof(ICapture).GUID, out service) != 0 || service == null) return false;
                var capture = (ICapture)service;
                if (audio.Start() != 0) return false;
                started = _works = true;
                _known.Set();

                long looked = Environment.TickCount64;
                while (!_stop.WaitOne(10))
                {
                    for (int i = 0; i < 200; i++)
                    {
                        if (capture.GetNextPacketSize(out uint next) < 0) return true; // the speakers went away, or their format changed
                        if (next == 0) break;
                        int got = capture.GetBuffer(out nint data, out uint frames, out uint flags, out _, out long time);
                        if (got < 0) return true;
                        if (got != 0 || frames == 0) break;
                        try
                        {
                            // Some drivers have no idea of the time. Then it has just ended.
                            long now = Stopwatch.GetElapsedTime(0).Ticks, rate = samples?.Shape.Rate ?? Rate;
                            if ((flags & NoTime) != 0 || time > now + Second / 10 || time < now - 2 * Second) time = now - frames * Second / rate;
                            if ((flags & Silent) == 0 && data != 0)
                                Tape.Write(time, samples == null ? new((void*)data, checked((int)frames * 2)) : samples.Convert(new((void*)data, checked((int)frames * samples.Shape.Frame))));
                        }
                        finally { got = capture.ReleaseBuffer(frames); }
                        if (got < 0) return true;
                    }
                    if (Environment.TickCount64 - looked < 1000) continue;
                    looked = Environment.TickCount64;
                    if (devices.GetDefaultAudioEndpoint(0, 1, out var other) != 0) return true;
                    bool same = other.GetId(out var otherId) == 0 && otherId == id;
                    Release(other);
                    if (!same) return true;
                }
                return true;
            }
            finally
            {
                if (started) try { ((IAudio)client!).Stop(); } catch (Exception) { }
                Marshal.FreeCoTaskMem(mix);
                Release(service);
                Release(client);
                Release(device);
                Release(all);
            }
        }

        static void Release(object? o) { try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch (Exception) { } }
    }

    // From here on there's nothing of Windows, so it can be tried out anywhere. Times are in units of 100 ns.

    /// <summary>The even pace of the pictures.</summary>
    internal static class Pace
    {
        public const int Second = 30;
        /// <summary>When a picture is shown, and which one that is at a time.</summary>
        public static long Time(long number) => (number * Recorder.Second + Second - 1) / Second;
        public static long At(long time) => time <= 0 ? 0 : time * Second / Recorder.Second;
    }

    /// <summary>The size in the file: even, and scaled down to fit a wide or a tall screen of the given size.</summary>
    internal static (int Width, int Height) Fit(int width, int height, int longest, int shortest)
    {
        double by = Math.Min(1, Math.Min((double)longest / Math.Max(width, height), (double)shortest / Math.Min(width, height)));
        int Even(int v) => Math.Max(2, (int)Math.Round(v * by / 2) * 2);
        return (Even(width), Even(height));
    }

    /// <summary>Bits per second: 10 million for 1920 x 1080. Larger ones need less for each pixel.</summary>
    internal static int Bits(int width, int height) => (int)Math.Clamp(10e6 * Math.Pow(width * (double)height / (1920 * 1080), 0.75), 2.5e6, 40e6);

    /// <summary>What to say about an error of Windows. Null if it says nothing to a person.</summary>
    internal static string? Reason(int hr) => (uint)hr switch
    {
        0x80070070 or 0x80070027 => Full, // ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL
        0x80070005 or 0x80070003 or 0x80070013 or 0x80070020 => CantWrite, // access denied, path not found, write protected, in use
        0x887A0005 or 0x887A0007 or 0x887A0006 or 0x887A0020 => Lost, // DXGI: device removed, reset, hung, driver error
        0x80040154 or 0xC00D5212 => NoCodec, // class not registered, as on Windows N; MF_E_TOPO_CODEC_NOT_FOUND
        _ => null,
    };

    /// <summary>Whether an .mp4 was finished: its index, which comes last, is there, and so is something for it to point at.</summary>
    internal static bool Playable(Stream s)
    {
        bool index = false, data = false;
        Span<byte> head = stackalloc byte[16];
        long at = 0, length = s.Length;
        while (at + 8 <= length)
        {
            s.Position = at;
            s.ReadExactly(head[..8]);
            long size = BinaryPrimitives.ReadUInt32BigEndian(head);
            int own = 8;
            if (size == 1)
            {
                if (at + 16 > length) return false;
                s.ReadExactly(head.Slice(8, 8));
                (size, own) = (BinaryPrimitives.ReadInt64BigEndian(head[8..]), 16);
            }
            else if (size == 0) size = length - at; // up to the end
            if (size < own || size > length - at) return false;
            if (head.Slice(4, 4).SequenceEqual("moov"u8)) index = size > own;
            if (head.Slice(4, 4).SequenceEqual("mdat"u8)) data |= size > own;
            at += size;
        }
        return index && data;
    }

    /// <summary>
    /// The last ten seconds of sound, each sample at its own moment. Where nothing was written there's silence.
    /// The clock of the speakers runs a little faster or slower than the PC's, so now and then a sample is left out or doubled.
    /// </summary>
    internal sealed class Tape
    {
        public const int Room = Rate * 10;
        const int Jump = Rate / 20, Loose = Rate / 200;

        readonly object _gate = new();
        readonly short[] _ring = new short[Room * 2];
        long _zero = long.MinValue, _read, _next;
        double _off;

        /// <summary>From here on it counts. What came before is dropped.</summary>
        public void Begin(long time)
        {
            lock (_gate)
            {
                Array.Clear(_ring);
                (_zero, _read, _next, _off) = (time, 0, long.MinValue / 2, 0);
            }
        }

        /// <summary>Puts down samples, left and right by turns, of which the first was heard at that time.</summary>
        public void Write(long time, ReadOnlySpan<short> sound)
        {
            lock (_gate)
            {
                if (_zero == long.MinValue) return;
                long at = Samples.Number(time - _zero), off = at - _next;
                if (Math.Abs(off) > Jump)
                {
                    // After silence, or a hold-up. What was already put down stays.
                    if (off < 0)
                    {
                        long skip = Math.Min(-off, sound.Length / 2);
                        sound = sound[((int)skip * 2)..];
                    }
                    else _next = at;
                    _off = 0;
                }
                else
                {
                    _off += (off - _off) * 0.05;
                    if (_off > Loose && sound.Length > 0) { Put(sound[..2]); _off--; }
                    else if (_off < -Loose && sound.Length > 0) { sound = sound[2..]; _off++; }
                }
                Put(sound);
            }
        }

        void Put(ReadOnlySpan<short> sound)
        {
            for (int i = 0; i + 1 < sound.Length; i += 2, _next++)
            {
                if (_next < _read || _next >= _read + Room) continue; // too late, or too far ahead of a slow encoder
                int to = (int)(_next % Room) * 2;
                (_ring[to], _ring[to + 1]) = (sound[i], sound[i + 1]);
            }
        }

        /// <summary>Takes the samples from that one on, and everything before them is gone.</summary>
        public void Read(long from, Span<short> sound)
        {
            lock (_gate)
            {
                for (; _read < from; _read++) Clear(_read);
                for (int i = 0; i + 1 < sound.Length; i += 2, _read++)
                {
                    int at = (int)(_read % Room) * 2;
                    (sound[i], sound[i + 1]) = (_ring[at], _ring[at + 1]);
                    Clear(_read);
                }
            }
        }
        void Clear(long number) { int at = (int)(number % Room) * 2; _ring[at] = _ring[at + 1] = 0; }
    }

    /// <summary>Turns the speakers' own kind of samples into two channels of 16 bits at 48000 a second.</summary>
    internal sealed class Samples(Beat.Shape shape)
    {
        public readonly Beat.Shape Shape = shape;
        readonly double _step = (double)shape.Rate / Rate;
        double _at = 1; // the first sample comes out as it is
        float _left, _right;
        short[] _out = [];

        /// <summary>When a sample is heard, and which one that is at a time.</summary>
        public static long Time(long number) => number * Second / Rate;
        public static long Number(long time) => (long)Math.Floor((time * (double)Rate / Second) + 0.5);

        /// <summary>What comes back is only good until the next time.</summary>
        public ReadOnlySpan<short> Convert(ReadOnlySpan<byte> data)
        {
            int most = ((int)(data.Length / Shape.Frame / _step) + 2) * 2, n = 0;
            if (_out.Length < most) _out = new short[most];
            for (; data.Length >= Shape.Frame; data = data[Shape.Frame..])
            {
                float left = One(data, 0), right = Shape.Channels > 1 ? One(data, 1) : left;
                if (Shape.Channels > 2)
                {
                    // Front left and right, centre, bass, and then pairs of left and right.
                    float mid = One(data, 2) * 0.7f;
                    (left, right) = (left + mid, right + mid);
                    for (int c = 4; c + 1 < Shape.Channels; c += 2) (left, right) = (left + One(data, c) * 0.7f, right + One(data, c + 1) * 0.7f);
                }
                // On a straight line between the last sample and this one.
                for (; _at <= 1; _at += _step)
                {
                    _out[n++] = Short(_left + (left - _left) * (float)_at);
                    _out[n++] = Short(_right + (right - _right) * (float)_at);
                }
                _at--;
                (_left, _right) = (left, right);
            }
            return _out.AsSpan(0, n);
        }

        static short Short(float v) => float.IsFinite(v) ? (short)Math.Clamp(MathF.Round(v * 32767), -32768, 32767) : (short)0;

        float One(ReadOnlySpan<byte> frame, int channel)
        {
            var s = frame[(channel * Shape.Bytes)..];
            return Shape.Float ? BinaryPrimitives.ReadSingleLittleEndian(s) : Shape.Bytes switch
            {
                2 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                3 => (s[0] << 8 | s[1] << 16 | s[2] << 24) / 2147483648f,
                _ => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
            };
        }
    }
}
