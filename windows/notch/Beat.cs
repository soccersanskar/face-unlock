using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

/// <summary>
/// How strong the low to high notes are in what the PC plays right now, for bars that move with the music.
/// It hears only what goes to the speakers, never a microphone. The sound is never stored or sent anywhere: each moment
/// is boiled down to five numbers, and overwritten by the next one.
/// Stop it while no bars are shown, because Windows keeps the speakers' part of the sound system open for it.
/// </summary>
sealed class Beat
{
    public const int Bands = 5;

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudio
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
    internal interface ICapture
    {
        [PreserveSig] int GetBuffer(out nint data, out uint frames, out uint flags, nint position, nint time);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    const uint Loopback = 0x20000, Silent = 2;

    readonly object _gate = new();
    readonly float[] _now = new float[Bands];
    ManualResetEvent? _stop; // belongs to the thread that counts now

    public void Start()
    {
        lock (_gate)
        {
            if (_stop != null) return;
            var stop = new ManualResetEvent(false);
            try
            {
                var t = new Thread(() => Work(stop)) { IsBackground = true, Name = "Beat" };
                t.TrySetApartmentState(ApartmentState.MTA);
                t.Start();
                _stop = stop;
            }
            catch (Exception) { stop.Dispose(); } // the bars just stay down
        }
    }

    /// <summary>The bands are 0 at once. The thread ends by itself a moment later, also when a new one runs already.</summary>
    public void Stop()
    {
        lock (_gate)
        {
            if (_stop is not { } stop) return;
            _stop = null;
            Array.Clear(_now);
            stop.Set();
        }
    }

    /// <summary>Fills in the bands, low to high, from 0 to 1.</summary>
    public void Read(Span<float> bands)
    {
        bands.Clear();
        lock (_gate) _now.AsSpan(0, Math.Min(bands.Length, Bands)).CopyTo(bands);
    }

    void Tell(ManualResetEvent me, ReadOnlySpan<float> bands)
    {
        lock (_gate) if (_stop == me) bands.CopyTo(_now);
    }

    void Work(ManualResetEvent stop)
    {
        Span<float> none = stackalloc float[Bands];
        none.Clear();
        try
        {
            using (stop)
                while (!stop.WaitOne(0))
                {
                    bool worked = false;
                    try { worked = Listen(stop); } catch (Exception) { }
                    Tell(stop, none);
                    // Other speakers follow quickly. With none at all, or while a program has them for itself, it asks less often.
                    if (stop.WaitOne(worked ? 200 : 2000)) return;
                }
        }
        catch (Exception) { }
    }

    /// <summary>Listens to the speakers in use, until it is told to stop or they change. False if it couldn't.</summary>
    unsafe bool Listen(ManualResetEvent stop)
    {
        object? all = null, client = null, service = null;
        Sound.IDevice? device = null;
        nint format = 0;
        bool started = false;
        try
        {
            all = new Sound.Enumerator();
            var devices = (Sound.IEnumerator)all;
            if (devices.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device.GetId(out var id) != 0) return false;
            if (device.Activate(typeof(IAudio).GUID, 23, 0, out client) != 0) return false;
            var audio = (IAudio)client;
            if (audio.GetMixFormat(out format) != 0 || format == 0) return false;
            // The part that's always there is 18 bytes. Its last two say how much follows.
            int more = *(ushort*)(format + 16);
            if (Shape.From(new((void*)format, more >= 22 ? 40 : 18)) is not { } shape) return false;
            // A fifth of a second of room, in units of 100 ns, so that a short hold-up loses nothing.
            if (audio.Initialize(0, Loopback, 2_000_000, 0, format, 0) != 0 || audio.GetService(typeof(ICapture).GUID, out service) != 0 || service == null) return false;
            var capture = (ICapture)service;
            if (audio.Start() != 0) return false;
            started = true;

            var spectrum = new Spectrum(shape.Rate);
            Span<float> bands = stackalloc float[Bands];
            var clock = Stopwatch.StartNew();
            double last = 0, heard = 0, looked = 0;
            while (!stop.WaitOne(15))
            {
                double now = clock.Elapsed.TotalSeconds;
                // A limit, so that it always gets back to looking whether it should stop.
                for (int i = 0; i < 100; i++)
                {
                    int got = capture.GetNextPacketSize(out uint next);
                    if (got < 0) return true; // the device went away, or its format changed
                    if (next == 0) break;
                    got = capture.GetBuffer(out nint data, out uint frames, out uint flags, 0, 0);
                    if (got < 0) return true;
                    if (got != 0 || frames == 0) break;
                    try
                    {
                        if ((flags & Silent) != 0 || data == 0) spectrum.Silence((int)Math.Min(frames, int.MaxValue));
                        else shape.Feed(new((void*)data, checked((int)frames * shape.Frame)), spectrum);
                    }
                    finally { got = capture.ReleaseBuffer(frames); }
                    if (got < 0) return true;
                    heard = now;
                }
                // Nothing arrives at all while nothing plays.
                if (now - heard > 0.06) spectrum.Silence(int.MaxValue);
                spectrum.Update(now - last, bands);
                last = now;
                Tell(stop, bands);

                if (now - looked < 1) continue;
                looked = now;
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
            Marshal.FreeCoTaskMem(format);
            Release(service);
            Release(client);
            Release(device);
            Release(all);
        }
    }

    static void Release(object? o) { try { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); } catch (Exception) { } }

    // From here on there's nothing of Windows, so it can be tried out anywhere.

    /// <summary>How the samples are laid out. Bytes is the size of one, and Frame of one for every channel.</summary>
    internal readonly record struct Shape(int Rate, int Channels, int Frame, int Bytes, bool Float)
    {
        static readonly Guid Pcm = new("00000001-0000-0010-8000-00AA00389B71"), Ieee = new("00000003-0000-0010-8000-00AA00389B71");

        /// <summary>Reads a WAVEFORMATEX, or the longer WAVEFORMATEXTENSIBLE. Null if it's a kind that this can't hear.</summary>
        public static Shape? From(ReadOnlySpan<byte> f)
        {
            if (f.Length < 18) return null;
            int U16(ReadOnlySpan<byte> f, int at) => BinaryPrimitives.ReadUInt16LittleEndian(f[at..]);
            int tag = U16(f, 0), channels = U16(f, 2), rate = BinaryPrimitives.ReadInt32LittleEndian(f[4..]), frame = U16(f, 12), bits = U16(f, 14);
            if (tag == 0xFFFE)
            {
                if (f.Length < 40) return null;
                var kind = new Guid(f.Slice(24, 16));
                tag = kind == Pcm ? 1 : kind == Ieee ? 3 : 0;
            }
            // Fewer valid bits than the container has are at its top, so the container alone says how to read them.
            bool ok = tag == 1 && bits is 16 or 24 or 32 || tag == 3 && bits == 32;
            if (!ok || channels is < 1 or > 64 || rate is < 8000 or > 1_000_000 || frame != channels * bits / 8) return null;
            return new(rate, channels, frame, bits / 8, tag == 3);
        }

        /// <summary>All channels together, as one.</summary>
        public void Feed(ReadOnlySpan<byte> data, Spectrum to)
        {
            for (; data.Length >= Frame; data = data[Frame..])
            {
                float sum = 0;
                for (int c = 0; c < Channels; c++)
                {
                    var s = data[(c * Bytes)..];
                    sum += Float ? BinaryPrimitives.ReadSingleLittleEndian(s) : Bytes switch
                    {
                        2 => BinaryPrimitives.ReadInt16LittleEndian(s) / 32768f,
                        3 => (s[0] << 8 | s[1] << 16 | s[2] << 24) / 2147483648f,
                        _ => BinaryPrimitives.ReadInt32LittleEndian(s) / 2147483648f,
                    };
                }
                to.Add(sum / Channels);
            }
        }
    }

    /// <summary>Turns samples into five bands from about 60 Hz to 8 kHz. Allocates only when made.</summary>
    internal sealed class Spectrum
    {
        public const int Size = 1024;
        // The bars are empty this many decibels below the loudest of late. Anything under the floor counts as silence.
        const double Range = 30, Floor = -66;
        // Music has less and less in its high notes, so they get a little more.
        static readonly double[] Lift = [0, 2, 4, 6.5, 9];

        readonly float[] _ring = new float[Size], _window = new float[Size], _re = new float[Size], _im = new float[Size], _cos = new float[Size / 2], _sin = new float[Size / 2];
        readonly int[] _edge = new int[Bands + 1];
        readonly double[] _level = new double[Bands], _db = new double[Bands];
        readonly int _every; // very high rates are thinned out, or a window would be too short for the bass
        int _at, _left, _count;
        float _sum;
        double _loud = double.NaN;

        public Spectrum(int rate)
        {
            _every = Math.Max(1, (int)Math.Round(rate / 48000.0));
            double real = (double)rate / _every, top = Math.Min(8000, real * 0.45), bin = real / Size;
            for (int i = 0; i <= Bands; i++) _edge[i] = i == 0 ? 1 : Math.Max(_edge[i - 1] + 1, (int)Math.Ceiling(60 * Math.Pow(top / 60, (double)i / Bands) / bin));
            for (int i = 0; i < Size; i++) _window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Size));
            for (int i = 0; i < Size / 2; i++) (_sin[i], _cos[i]) = ((float)-Math.Sin(2 * Math.PI * i / Size), (float)Math.Cos(2 * Math.PI * i / Size));
        }

        public void Add(float sample)
        {
            _sum += float.IsFinite(sample) ? Math.Clamp(sample, -8, 8) : 0;
            if (++_count < _every) return;
            float s = _sum / _count;
            (_sum, _count) = (0, 0);
            _ring[_at] = s;
            _at = (_at + 1) % Size;
            // How much longer the ring has something in it.
            if (s != 0) _left = Size; else if (_left > 0) _left--;
        }

        public void Silence(int samples) { while (samples-- > 0 && _left > 0) Add(0); }

        /// <summary>Works out the bands from the newest samples, the given number of seconds after the last time.</summary>
        public void Update(double seconds, Span<float> bands)
        {
            seconds = Math.Clamp(seconds, 0, 1);
            double loudest = Floor;
            if (_left > 0)
            {
                for (int i = 0; i < Size; i++) { _re[i] = _ring[(_at + i) % Size] * _window[i]; _im[i] = 0; }
                Fft();
                // A tone of full volume comes out as 0 dB: its peak is a quarter of the size, and Hann spreads its power by half as much again.
                const double full = Size / 4.0 * (Size / 4.0) * 1.5;
                for (int b = 0; b < Bands; b++)
                {
                    double power = 0;
                    for (int i = _edge[b]; i < _edge[b + 1]; i++) power += (double)_re[i] * _re[i] + (double)_im[i] * _im[i];
                    _db[b] = 10 * Math.Log10(power / full + 1e-12) + Lift[b];
                    loudest = Math.Max(loudest, _db[b]);
                }
            }
            bool sound = loudest > Floor;
            // What counts as loud follows the music: up in a third of a second, and down slowly. In silence it stays.
            if (sound) _loud = double.IsNaN(_loud) ? loudest : loudest > _loud ? _loud + (loudest - _loud) * (1 - Math.Exp(-seconds / 0.3)) : Math.Max(loudest, _loud - 5 * seconds);
            for (int b = 0; b < Bands; b++)
            {
                double to = sound && _db[b] > Floor ? Math.Clamp(1 + (_db[b] - _loud) / Range, 0, 1) : 0;
                _level[b] += (to - _level[b]) * (1 - Math.Exp(-seconds / (to > _level[b] ? 0.025 : 0.16)));
                if (_level[b] < 0.002) _level[b] = 0;
                bands[b] = (float)_level[b];
            }
        }

        void Fft()
        {
            for (int i = 1, j = 0; i < Size; i++)
            {
                int bit = Size >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j) (_re[i], _re[j]) = (_re[j], _re[i]); // the other half is all 0 still
            }
            for (int half = 1, step = Size / 2; half < Size; half *= 2, step /= 2)
                for (int start = 0; start < Size; start += half * 2)
                    for (int k = 0; k < half; k++)
                    {
                        int a = start + k, b = a + half;
                        float c = _cos[k * step], s = _sin[k * step], re = _re[b] * c - _im[b] * s, im = _re[b] * s + _im[b] * c;
                        (_re[b], _im[b]) = (_re[a] - re, _im[a] - im);
                        _re[a] += re;
                        _im[a] += im;
                    }
        }
    }
}
