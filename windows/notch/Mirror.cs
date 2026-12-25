using System.Runtime.InteropServices;
using SkiaSharp;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Media.MediaProperties;

namespace FaceUnlock.Notch;

/// <summary>
/// The webcam as a mirror, for a quick look before a call. The pictures only go to whoever made this: nothing is
/// stored, and nothing is sent anywhere.
/// <para>frame gets a new picture up to about 30 times a second, already flipped left to right, on a thread of
/// Windows' own. The next one waits for it to return, and those in between are dropped. The picture then belongs to
/// the receiver and is never disposed here. The receiver should dispose it once it's no longer drawn, as each one
/// holds up to about 4 MB.</para>
/// <para>trouble gets one short sentence, also on another thread. The mirror has then stopped by itself, and Start
/// tries again. The one exception is a camera that sends nothing at first: that is said once, and it goes on waiting.</para>
/// </summary>
sealed class Mirror(Action<SKImage?> frame, Action<string> trouble)
{
    const int Longest = 960, Patience = 10_000;
    const string NoCamera = "No camera found", Busy = "Another app is using the camera", Denied = "Windows doesn't let apps use the camera",
        Broken = "The camera didn't start", Silent = "The camera isn't sending a picture", Unplugged = "The camera was disconnected";

    /// <summary>One time of looking in the mirror, from Start to Stop.</summary>
    sealed class Look
    {
        public readonly ManualResetEventSlim End = new();
        public readonly object Door = new(); // held while something is handed over
        public volatile bool Over, Seen;
        public volatile string? Fault;
        public int Working;
        public long Last;
    }

    readonly object _gate = new();
    readonly AutoResetEvent _wake = new(false);
    Thread? _worker;
    Look? _now;

    /// <summary>Turns the camera on. Does nothing if it's on already.</summary>
    public void Start()
    {
        try
        {
            lock (_gate)
            {
                if (_now != null) return;
                if (_worker == null)
                {
                    // Microsoft asks for the camera to be opened on an STA thread. This one stays around, because
                    // what is left of the camera's objects may still have to be let go on it.
                    var t = new Thread(Work) { IsBackground = true, Name = "Mirror" };
                    t.SetApartmentState(ApartmentState.STA);
                    t.Start();
                    _worker = t;
                }
                _now = new();
            }
            _wake.Set();
        }
        catch (Exception) { }
    }

    /// <summary>Turns the camera off. No picture is handed over after this.</summary>
    public void Stop()
    {
        try
        {
            Look? s;
            lock (_gate) { s = _now; _now = null; }
            if (s == null) return;
            s.Over = true;
            s.End.Set();
            // Lets a picture that is just being handed over arrive first. Not for long, as the receiver may itself be waiting for this thread.
            if (Monitor.TryEnter(s.Door, 100)) Monitor.Exit(s.Door);
        }
        catch (Exception) { }
    }

    /// <summary>Everything that opens or closes the camera happens here, one after the other.</summary>
    void Work()
    {
        while (true)
        {
            try
            {
                _wake.WaitOne();
                Look? s;
                lock (_gate) s = _now;
                if (s == null || s.Over) continue;
                string? wrong;
                try { wrong = Run(s); }
                catch (Exception e) { wrong = Reason(e.HResult); }
                if (wrong != null) Say(s, wrong, true);
            }
            catch (Exception) { }
        }
    }

    void Say(Look s, string what, bool last)
    {
        lock (s.Door)
        {
            if (s.Over) return;
            if (last)
            {
                s.Over = true;
                lock (_gate) if (_now == s) _now = null; // before telling, so that Start works from within it
            }
            try { trouble(what); } catch (Exception) { }
        }
    }

    /// <summary>Shows the camera until the end. Returns what went wrong, if anything did.</summary>
    string? Run(Look s)
    {
        var groups = Wait(MediaFrameSourceGroup.FindAllAsync().AsTask()).Where(g => g.SourceInfos.Any(IsColour)).OrderBy(Rank).ToList();
        if (groups.Count == 0) return IsDenied() ? Denied : NoCamera;
        string? wrong = null;
        foreach (var group in groups)
        {
            // Shared first, so that other apps can go on using the camera. Not every camera can do that.
            foreach (var mode in new[] { MediaCaptureSharingMode.SharedReadOnly, MediaCaptureSharingMode.ExclusiveControl })
            {
                if (s.Over) return null;
                string? now;
                try { if (Show(s, group, mode, out now)) return now; }
                catch (TimeoutException) { return Broken; }
                catch (Exception e) { now = Reason(e.HResult); }
                if (now == Denied) return now;
                // Being in use says more than whatever else went wrong.
                if (wrong == null || now == Busy) wrong = now;
            }
            if (wrong == Busy) break; // rather say so than show another camera
        }
        return wrong == Broken && IsDenied() ? Denied : wrong;
    }

    /// <summary>False if this camera couldn't be started this way. Otherwise it returns when the mirror is closed or the camera fails.</summary>
    bool Show(Look s, MediaFrameSourceGroup group, MediaCaptureSharingMode mode, out string? wrong)
    {
        wrong = null;
        // A failure of the try before doesn't count for this one. Stop does, also if it comes right now.
        s.Fault = null;
        s.End.Reset();
        if (s.Over) return true;
        var capture = new MediaCapture();
        MediaFrameReader? reader = null;
        bool opening = false;
        TypedEventHandler<MediaFrameReader, MediaFrameArrivedEventArgs> arrived = (r, _) => Arrived(s, r);
        MediaCaptureFailedEventHandler failed = (_, e) =>
        {
            try { s.Fault = Reason(unchecked((int)e.Code)); } catch (Exception) { s.Fault = Broken; }
            s.End.Set();
        };
        try
        {
            var open = capture.InitializeAsync(new MediaCaptureInitializationSettings
            {
                SourceGroup = group,
                SharingMode = mode,
                MemoryPreference = MediaCaptureMemoryPreference.Cpu, // or the pictures come as something only the graphics card can read
                StreamingCaptureMode = StreamingCaptureMode.Video, // no microphone
            }).AsTask();
            opening = true;
            if (Task.WaitAny([open], Patience) < 0)
            {
                // It's closed whenever Windows is done with it after all.
                _ = open.ContinueWith(_ => { try { capture.Dispose(); } catch (Exception) { } }, TaskScheduler.Default);
                wrong = Broken;
                return true; // more tries would only take as long again
            }
            opening = false;
            open.GetAwaiter().GetResult();
            if (s.Over) return true;
            capture.Failed += failed;

            var source = capture.FrameSources.Values.Where(f => IsColour(f.Info)).OrderBy(f => Far(f.CurrentFormat)).FirstOrDefault();
            if (source == null) { wrong = NoCamera; return false; }
            if (mode == MediaCaptureSharingMode.ExclusiveControl)
                try
                {
                    // Only an app that has the camera to itself may choose the size.
                    if (source.SupportedFormats.Where(f => f.VideoFormat != null).MinBy(Far) is { } best && Far(best) < Far(source.CurrentFormat))
                        Wait(source.SetFormatAsync(best).AsTask());
                }
                catch (Exception) { } // then in the size it has

            // Windows converts to the format that is asked for. Where it can't, Read does.
            foreach (var format in new[] { MediaEncodingSubtypes.Bgra8, MediaEncodingSubtypes.Nv12, null })
            {
                if (s.Over) return true;
                try
                {
                    reader = Wait((format == null ? capture.CreateFrameReaderAsync(source) : capture.CreateFrameReaderAsync(source, format)).AsTask());
                    reader.AcquisitionMode = MediaFrameReaderAcquisitionMode.Realtime; // drops what comes too fast
                    reader.FrameArrived += arrived;
                    if (s.Over) return true;
                    var status = Wait(reader.StartAsync().AsTask());
                    if (status == MediaFrameReaderStartStatus.Success) { wrong = null; break; }
                    wrong = status switch
                    {
                        MediaFrameReaderStartStatus.ExclusiveControlNotAvailable => Busy,
                        MediaFrameReaderStartStatus.DeviceNotAvailable => s.Fault ?? Broken,
                        _ => Broken,
                    };
                }
                catch (Exception e) when (e is not TimeoutException) { wrong = Reason(e.HResult); }
                Close(ref reader, arrived);
                if (wrong is Busy or Denied) break;
            }
            if (reader == null) return false;

            if (!s.End.Wait(Patience) && !s.Seen) Say(s, Silent, false);
            s.End.Wait();
            wrong = s.Fault;
            return s.Seen || wrong is null or Unplugged; // if there never was a picture, another way may still work
        }
        finally
        {
            Close(ref reader, arrived);
            if (!opening)
            {
                try { capture.Failed -= failed; } catch (Exception) { }
                try { capture.Dispose(); } catch (Exception) { } // this is what turns the light off for certain
            }
        }
    }

    static void Close(ref MediaFrameReader? reader, TypedEventHandler<MediaFrameReader, MediaFrameArrivedEventArgs> arrived)
    {
        if (reader is not { } r) return;
        reader = null;
        try { r.FrameArrived -= arrived; } catch (Exception) { }
        try { Task.WaitAny([r.StopAsync().AsTask()], 2000); } catch (Exception) { }
        try { r.Dispose(); } catch (Exception) { }
    }

    void Arrived(Look s, MediaFrameReader reader)
    {
        if (s.Over || Interlocked.Exchange(ref s.Working, 1) != 0) return; // still busy with the one before
        try
        {
            // A little under a 30th of a second, because cameras aren't that exact.
            long now = Environment.TickCount64;
            if (now - s.Last < 28) return;
            SKImage? picture;
            using (var got = reader.TryAcquireLatestFrame())
            {
                // The bitmap has to be let go by itself: Windows only has a few, and stops when they're all taken.
                using var bitmap = got?.VideoMediaFrame?.SoftwareBitmap;
                if (bitmap == null) return;
                picture = Read(bitmap);
            }
            if (picture == null) return;
            s.Last = now;
            s.Seen = true;
            lock (s.Door)
            {
                if (s.Over) picture.Dispose();
                else frame(picture);
            }
        }
        catch (Exception) { } // one picture less, or the camera is just being closed
        finally { Volatile.Write(ref s.Working, 0); }
    }

    /// <summary>Copies a picture out of Windows' memory, flipped and no larger than needed.</summary>
    static SKImage? Read(SoftwareBitmap from)
    {
        // Pictures that are Bgra8 already are taken as they are. Some cameras leave their alpha at 0, and
        // premultiplying that would turn them black. Flip makes every pixel solid.
        if (from.BitmapPixelFormat == BitmapPixelFormat.Bgra8) return Flip(from);
        using var easy = SoftwareBitmap.Convert(from, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        return Flip(easy);
    }

    static unsafe SKImage? Flip(SoftwareBitmap from)
    {
        int fullW = from.PixelWidth, fullH = from.PixelHeight;
        if (fullW <= 0 || fullH <= 0) return null;
        // Large pictures are made smaller by a whole number on the way, which is much faster than doing it all afterwards.
        int k = Math.Max(1, Math.Max(fullW, fullH) / Longest), half = k / 2, w = Math.Max(1, fullW / k), h = Math.Max(1, fullH / k);
        if (w * k > fullW || h * k > fullH) return null; // thinner than any camera's picture
        using var flipped = new SKBitmap();
        if (!flipped.TryAllocPixels(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Opaque))) return null;
        using (var buffer = from.LockBuffer(BitmapBufferAccessMode.Read))
        using (var reference = buffer.CreateReference())
        {
            var plane = buffer.GetPlaneDescription(0);
            // Asked for by hand, because a plain C# cast to this interface doesn't work on Windows' newer objects.
            nint unknown = WinRT.MarshalInspectable<object>.FromManaged(reference), access = 0;
            try
            {
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(unknown, in ByteAccess, out access));
                byte* data;
                uint size;
                // IMemoryBufferByteAccess has one method of its own, GetBuffer, after the three of IUnknown.
                Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<nint, byte**, uint*, int>)(*(void***)access)[3])(access, &data, &size));
                // A row can be longer than the picture is wide, and the first one needn't be at the very start.
                long first = plane.StartIndex, step = plane.Stride, end = first + step * (fullH - 1);
                if (data == null || Math.Min(first, end) < 0 || Math.Max(first, end) + fullW * 4L > size) return null;
                byte* to = (byte*)flipped.GetPixels();
                for (int y = 0; y < h; y++)
                {
                    uint* a = (uint*)(data + first + step * y * k), b = (uint*)(to + (long)flipped.RowBytes * y) + w - 1;
                    if (k == 1) { for (int x = 0; x < w; x++) *b-- = *a++ | 0xFF000000; continue; }
                    // The average of two pixels, all four colours at once.
                    uint* other = (uint*)(data + first + step * (y * k + half)) + half;
                    for (int x = 0; x < w; x++, a += k, other += k) *b-- = ((*a & *other) + (((*a ^ *other) & 0xFEFEFEFE) >> 1)) | 0xFF000000;
                }
            }
            finally
            {
                if (access != 0) Marshal.Release(access);
                if (unknown != 0) Marshal.Release(unknown);
            }
        }
        double scale = (double)Longest / Math.Max(w, h);
        if (scale >= 1) { flipped.SetImmutable(); return SKImage.FromBitmap(flipped); }
        using var small = flipped.Resize(new SKImageInfo(Math.Max(1, (int)Math.Round(w * scale)), Math.Max(1, (int)Math.Round(h * scale)), SKColorType.Bgra8888, SKAlphaType.Opaque),
            new SKSamplingOptions(SKFilterMode.Linear));
        if (small == null) return null;
        small.SetImmutable(); // so that the image takes its pixels over instead of copying them
        return SKImage.FromBitmap(small);
    }
    static readonly Guid ByteAccess = new("5B0D3235-4DBA-4D44-865E-8F1D0E4FD04D");

    /// <summary>A colour picture that moves. Infrared cameras, such as the one for Windows Hello, are another kind.</summary>
    static bool IsColour(MediaFrameSourceInfo i) => i.SourceKind == MediaFrameSourceKind.Color && i.MediaStreamType is MediaStreamType.VideoPreview or MediaStreamType.VideoRecord;

    /// <summary>The camera above the screen comes first, then those that don't say where they are, such as on USB, and software ones last.</summary>
    static int Rank(MediaFrameSourceGroup g)
    {
        try
        {
            var d = g.SourceInfos.First(IsColour).DeviceInformation;
            int rank = d?.EnclosureLocation?.Panel switch { Windows.Devices.Enumeration.Panel.Front => 0, null or Windows.Devices.Enumeration.Panel.Unknown => 2, _ => 4 };
            if (d?.Id.Contains("vcamdevapi", StringComparison.OrdinalIgnoreCase) == true) rank += 5;
            // Of two ways to the same camera, the one that doesn't bring infrared along.
            return rank * 2 + (g.SourceInfos.Any(i => i.SourceKind != MediaFrameSourceKind.Color) ? 1 : 0);
        }
        catch (Exception) { return 100; }
    }

    /// <summary>How far a format is from 1280 x 720 at 30 pictures a second.</summary>
    static double Far(MediaFrameFormat? f)
    {
        try
        {
            if (f?.VideoFormat is not { Width: > 0, Height: > 0 } v) return 1000;
            double rate = f.FrameRate is { Denominator: > 0 } r ? (double)r.Numerator / r.Denominator : 30;
            return Math.Abs(Math.Log2(v.Width / 1280.0)) + Math.Abs(Math.Log2(v.Height / 720.0)) + (rate < 24 ? (24 - rate) / 4 : rate > 31 ? 0.2 : 0);
        }
        catch (Exception) { return 1000; }
    }

    static bool IsDenied()
    {
        try { return DeviceAccessInformation.CreateFromDeviceClass(DeviceClass.VideoCapture).CurrentStatus is DeviceAccessStatus.DeniedByUser or DeviceAccessStatus.DeniedBySystem; }
        catch (Exception) { return false; }
    }

    static string Reason(int code) => unchecked((uint)code) switch
    {
        0x80070005 => Denied, // access denied
        0x80070020 or 0x800700AA or 0x800705AA or 0xC00D3704 or 0xC00D3EA3 => Busy, // sharing violation, busy, no resources left, streaming couldn't start, taken over
        0xC00D3EA2 or 0x8007048F => Unplugged,
        0xC00DABE0 => NoCamera,
        0x80040154 => "Windows' Media Feature Pack is missing", // the N editions come without it
        _ => Broken,
    };

    /// <summary>Waits here instead of with await, to stay on this thread. A camera that never answers doesn't hold it up for good.</summary>
    static T Wait<T>(Task<T> t) { Wait((Task)t); return t.Result; }
    static void Wait(Task t)
    {
        if (Task.WaitAny([t], Patience) < 0) throw new TimeoutException();
        t.GetAwaiter().GetResult();
    }
}
