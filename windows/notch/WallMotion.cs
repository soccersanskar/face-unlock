using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using System.Runtime.Intrinsics.X86;
using System.Text.Json;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>One thing that moves on a wallpaper, as walls.json has it. WALL-MOTION.md says what the numbers mean.</summary>
public sealed record Move(string Kind)
{
    public double Amount { get; init; }
    public double Speed { get; init; }
    public double Strength { get; init; }
    public double Period { get; init; } = 10;
    public double Horizon { get; init; }
    public double Wind { get; init; }
    public double Shade { get; init; }
    public string Shape { get; init; } = "";
    public int Seed { get; init; }
    public double[] Size { get; init; } = [0.01, 0.01];
    public double[] Way { get; init; } = [1, 0];
    public double[] Area { get; init; } = [0, 0, 1, 1];
    public SKColor[] Colors { get; init; } = [SKColors.White];
    /// <summary>Places: x, y, size, which colour.</summary>
    public double[][] At { get; init; } = [];
    public SKPoint[][] Clip { get; init; } = [];

    public static Move[] Read(JsonElement picture)
    {
        if (!picture.TryGetProperty("moves", out var all)) return [];
        return [.. all.EnumerateArray().Select(One)];

        static Move One(JsonElement e)
        {
            double N(string name, double without = 0) => e.TryGetProperty(name, out var v) ? v.GetDouble() : without;
            double[] Row(string name, double[] without) => e.TryGetProperty(name, out var v) ? Numbers(v) : without;
            static double[] Numbers(JsonElement v) => [.. v.EnumerateArray().Select(x => x.GetDouble())];
            return new Move(e.GetProperty("kind").GetString() ?? "")
            {
                Amount = N("amount"), Speed = N("speed"), Strength = N("strength"), Period = Math.Max(0.1, N("period", 10)), Horizon = N("horizon"), Wind = N("wind"), Shade = N("shade"),
                Shape = e.TryGetProperty("shape", out var s) ? s.GetString() ?? "" : "", Seed = (int)N("seed"),
                Size = Row("size", [0.01, 0.01]), Way = Row("way", [1, 0]), Area = Row("area", [0, 0, 1, 1]),
                Colors = e.TryGetProperty("colors", out var c) ? [.. c.EnumerateArray().Select(x => SKColor.TryParse(x.GetString(), out var k) ? k : SKColors.White)] : [SKColors.White],
                At = e.TryGetProperty("at", out var at) ? [.. at.EnumerateArray().Select(Numbers).Where(p => p.Length > 3)] : [],
                Clip = e.TryGetProperty("clip", out var clip) ? [.. clip.EnumerateArray().Select(p => p.EnumerateArray().Select(q => new SKPoint((float)q[0].GetDouble(), (float)q[1].GetDouble())).ToArray())] : []
            };
        }
    }
}

/// <summary>
/// A still picture that moves a little. It works out where everything is at a moment, says which parts of the picture that
/// changes, and paints those. There is no state from frame to frame besides that, so any moment can be painted, nothing piles up,
/// and it never comes to an end where it would have to jump. No graphics card: it's cheap enough without waking one.
/// </summary>
public sealed unsafe class WallMotion : IDisposable
{
    /// <summary>All pictures are 16 to 10, and are cut to fill the screen.</summary>
    const double Aspect = 1.6;
    const int Span = 8;

    readonly int _w, _h;
    readonly double _u, _ox, _oy; // the height of the whole picture in pixels, and where it begins
    readonly SKBitmap _still;
    readonly SKBitmap _under;     // the picture with what flows in it, below everything that flies
    readonly List<Layer> _layers = [];
    readonly Flow? _flow;
    readonly List<Tone> _tones = [];
    readonly List<SKRectI> _changed = [];
    readonly List<Patch> _flowing = [];
    readonly byte[] _light = new byte[40 * 25];
    long _tick = -1;
    bool _all = true;

    /// <summary>How much of it there is, from 0 (the still picture) to 1.</summary>
    public double Amount { get; set; } = 1;
    /// <summary>What has to be painted again since the last <see cref="Step"/>.</summary>
    public IReadOnlyList<SKRectI> Changed => _changed;
    /// <summary>How many frames of thirty pass between two that change anything.</summary>
    public int Beat { get; }
    public const int Rate = 30;

    /// <param name="still">The picture at exactly the size of the screen. It belongs to this from now on.</param>
    /// <param name="map">Where it flows, or null.</param>
    /// <param name="bold">Makes what flies larger, for a small preview.</param>
    /// <param name="ground">Where the picture below everything that flies is kept, if whoever shows it wants to take it from there.</param>
    public WallMotion(SKBitmap still, Move[] moves, SKBitmap? map, double bold = 1, SKBitmap? ground = null)
    {
        (_still, _w, _h) = (still, still.Width, still.Height);
        double s = Math.Max(_w / Aspect, _h);
        (_u, _ox, _oy) = (s, (_w - s * Aspect) / 2, (_h - s) / 2);
        Measure();
        var flow = moves.FirstOrDefault(m => m.Kind is "flow" or "sway");
        var water = moves.FirstOrDefault(m => m.Kind == "water");
        if (map != null && (flow != null || water != null)) _flow = new Flow(this, flow, water, map);
        foreach (var m in moves)
        {
            if (m.Kind is "mist" or "gleam") _tones.Add(new Tone(this, m, 0));
            else if (m.Kind == "glow") for (int i = 0; i < m.At.Length; i++) _tones.Add(new Tone(this, m, i));
            else if (Layer.Make(this, m, bold) is { } layer) _layers.Add(layer);
        }
        bool deep = _flow != null || _tones.Count > 0;
        _under = ground ?? (deep ? _still.Copy() : _still);
        if (ground != null) Buffer.MemoryCopy((void*)_still.GetPixels(), (void*)ground.GetPixels(), ground.ByteCount, _still.ByteCount);
        if (_flow != null)
        {
            // Where mist or light lies over it, everything keeps the same step, or one would see an edge in them.
            foreach (var (r, slow) in _flow.Room) _flowing.Add(new(r, _tones.Any(t => t.Room.IntersectsWith(r)) ? 1 : slow, null));
            foreach (var t in _tones) if (t.Room.Width > 0 && t.Room.Height > 0 && !_flowing.Any(p => p.Room.Contains(t.Room))) _flowing.Add(new(t.Room, 1, null));
        }
        else FindBands();
        int beat = _flow?.Beat ?? (_tones.Count > 0 ? _tones.Min(t => t.Beat) : 1);
        if (!deep) beat = 0;
        DeepBeat = Math.Max(1, beat);
        foreach (var l in _layers) beat = beat == 0 ? l.Beat : Common(beat, l.Beat);
        Beat = Math.Max(1, beat);
        static int Common(int a, int b) { while (b != 0) (a, b) = (b, a % b); return a; }
    }
    int DeepBeat { get; }

    /// <summary>A part of the ground, painted on every beat or only on each second or fourth. With what the mist and light in it were when it was painted last.</summary>
    sealed record Patch(SKRectI Room, int Slow, float[]?[]? Was);

    /// <summary>Mist and light by themselves: flat pieces, only as wide as there is any of it to be seen, so that each is painted when it needs it.</summary>
    void FindBands()
    {
        const int tall = 96, cell = 64;
        for (int top = 0; top < _h; top += tall)
        {
            int from = -1, till = -1, cells = (_w + cell - 1) / cell;
            for (int i = 0; i <= cells; i++)
            {
                bool on = i < cells && _tones.Any(t => t.Any(new(i * cell, top, Math.Min(_w, (i + 1) * cell), Math.Min(_h, top + tall))));
                if (on) { if (from < 0) from = i; till = i + 1; }
                else if (from >= 0 && (i == cells || i - till > 2)) { _flowing.Add(new(new(from * cell, top, Math.Min(_w, till * cell), Math.Min(_h, top + tall)), 1, new float[_tones.Count][])); from = -1; }
            }
        }
    }

    /// <summary>Has any of them changed there by as much as could be seen?</summary>
    bool Differs(Patch p)
    {
        bool any = false;
        for (int i = 0; i < _tones.Count && !any; i++) any = _tones[i].Differs(p.Room, p.Was![i]);
        if (any) for (int i = 0; i < _tones.Count; i++) _tones[i].Keep(p.Room, ref p.Was![i]);
        return any;
    }

    /// <summary>Anything to do at all?</summary>
    public bool Any => _layers.Count > 0 || _flow != null || _tones.Count > 0;

    double X(double x) => _ox + x * Aspect * _u;
    double Y(double y) => _oy + y * _u;

    /// <summary>The same for the same numbers, everywhere, and as good as random.</summary>
    public static double Chance(int seed, int i, int k)
    {
        double x = Math.Sin(i * 12.9898 + k * 78.233 + seed * 37.719) * 43758.5453;
        return x - Math.Floor(x);
    }
    static double Frac(double x) => x - Math.Floor(x);
    static double Smooth(double x) { x = Math.Clamp(x, 0, 1); return x * x * (3 - 2 * x); }
    static double Mix(double a, double b, double t) => a + (b - a) * t;

    /// <summary>1 inside an area, and softly down to 0 at those of its edges that lie in the picture.</summary>
    static double Window(double[] area, double x, double y, double soft)
    {
        double a = 1;
        if (area[0] > 0) a *= Smooth((x - area[0]) / soft);
        if (area[1] > 0) a *= Smooth((y - area[1]) / soft);
        if (area[2] < 1) a *= Smooth((area[2] - x) / soft);
        if (area[3] < 1) a *= Smooth((area[3] - y) / soft);
        return a;
    }

    /// <summary>How light the picture is, very coarsely, so that a petal in the dark is dark too.</summary>
    void Measure()
    {
        for (int j = 0; j < 25; j++) for (int i = 0; i < 40; i++)
        {
            int cx = (int)Math.Clamp(X((i + 0.5) / 40), 0, _w - 1), cy = (int)Math.Clamp(Y((j + 0.5) / 25), 0, _h - 1), step = Math.Max(1, (int)(_u / 25 / 6)), sum = 0, n = 0;
            for (int b = -3; b <= 3; b++) for (int a = -3; a <= 3; a++)
            {
                int x = cx + a * step, y = cy + b * step;
                if ((uint)x >= (uint)_w || (uint)y >= (uint)_h) continue;
                var p = (byte*)_still.GetPixels() + y * _still.RowBytes + x * 4;
                (sum, n) = (sum + (p[0] * 29 + p[1] * 150 + p[2] * 77 >> 8), n + 1);
            }
            _light[j * 40 + i] = (byte)(sum / Math.Max(1, n));
        }
    }
    double Light(double x, double y)
    {
        double fx = Math.Clamp(x * 40 - 0.5, 0, 38.999), fy = Math.Clamp(y * 25 - 0.5, 0, 23.999);
        int i = (int)fx, j = (int)fy;
        double a = Mix(_light[j * 40 + i], _light[j * 40 + i + 1], fx - i), b = Mix(_light[j * 40 + 40 + i], _light[j * 40 + 41 + i], fx - i);
        return Math.Sqrt(Mix(a, b, fy - j) / 255);
    }

    /// <summary>Everything has to be painted again, because the window lost it.</summary>
    public void Refresh() => _all = true;

    /// <summary>Goes to a moment, in seconds. False if nothing changes by that.</summary>
    public bool Step(double t)
    {
        long tick = (long)Math.Round(t * Rate);
        bool first = _tick < 0 || _all;
        _changed.Clear();
        if ((_flow != null || _tones.Count > 0) && (first || tick / DeepBeat != _tick / DeepBeat))
        {
            double at = tick / DeepBeat * DeepBeat / (double)Rate;
            bool any = first || _flow != null;
            foreach (var tone in _tones) any |= tone.Set(at);
            if (any)
            {
                _flow?.Set(at);
                foreach (var p in _flowing)
                {
                    if (!first && p.Slow > 1 && tick / (DeepBeat * p.Slow) == _tick / (DeepBeat * p.Slow)) continue;
                    if (p.Was != null && !Differs(p) && !first) continue;
                    Deep(p.Room);
                    _changed.Add(p.Room);
                }
            }
        }
        int deep = _changed.Count;
        foreach (var l in _layers)
        {
            if (!first && tick / l.Beat == _tick / l.Beat) continue;
            l.Move(tick / l.Beat * l.Beat / (double)Rate);
            foreach (var r in l.Changed())
            {
                bool there = false;
                for (int i = 0; i < deep && !there; i++) there = _changed[i].Contains(r);
                if (!there) _changed.Add(r);
            }
        }
        if (first) { _changed.Clear(); _changed.Add(new SKRectI(0, 0, _w, _h)); }
        (_tick, _all) = (tick, false);
        return _changed.Count > 0;
    }

    /// <summary>Nothing flies there, so the ground is all there is to see.</summary>
    public bool Bare(SKRectI part)
    {
        foreach (var l in _layers) if (l.Touches(part)) return false;
        return true;
    }

    /// <summary>Paints a part of the moment. The first pixel of that part goes to <paramref name="to"/>.</summary>
    public void Paint(nint to, int stride, SKRectI part)
    {
        int bytes = part.Width * 4;
        byte* from = (byte*)_under.GetPixels() + part.Top * _under.RowBytes + part.Left * 4, put = (byte*)to;
        for (int y = 0; y < part.Height; y++) Unsafe.CopyBlockUnaligned(put + y * stride, from + (long)y * _under.RowBytes, (uint)bytes);
        SKSurface? s = null;
        foreach (var l in _layers) if (l.Touches(part)) l.Draw(ref s, put, stride, part);
        s?.Dispose();
    }

    public void Dispose()
    {
        foreach (var l in _layers) l.Dispose();
        if (_under != _still) _under.Dispose();
        _still.Dispose();
    }

    // ---- what flows in the picture itself ----

    /// <summary>Writes a part of the picture with everything that flows in it.</summary>
    void Deep(SKRectI r)
    {
        if (_flow != null) _flow.Write(r);
        else
        {
            byte* a = (byte*)_still.GetPixels(), b = (byte*)_under.GetPixels();
            int row = _still.RowBytes;
            for (int y = r.Top; y < r.Bottom; y++) Unsafe.CopyBlockUnaligned(b + (long)y * row + r.Left * 4, a + (long)y * row + r.Left * 4, (uint)r.Width * 4);
        }
        foreach (var t in _tones) t.Write(r);
    }

    /// <summary>
    /// Clouds, smoke, light and water: the picture is moved a little along the map. For something that flows on and on it's read
    /// twice, half a round apart, each fading in as it sets out and out before it jumps back. Of something with sharp outlines, such as
    /// drawn clouds, one would see two. Those sway instead: slowly there and back, every place at its own time.
    /// </summary>
    sealed class Flow
    {
        readonly WallMotion _m;
        readonly Move? _way, _water;
        readonly int _across, _down;
        readonly bool _sways;
        readonly float[] _vx, _vy, _wet, _late;
        readonly float[] _deep, _near;
        static readonly float[] Sines = [.. Enumerable.Range(0, 1025).Select(i => (float)Math.Sin(i * Math.PI / 512))];
        double _t;
        /// <summary>Where it flows, and how many beats may pass there between two frames.</summary>
        public readonly List<(SKRectI At, int Slow)> Room = [];
        /// <summary>What moves by less than half a pixel needn't be painted more often.</summary>
        public int Beat { get; }

        public Flow(WallMotion m, Move? flow, Move? water, SKBitmap map)
        {
            (_m, _way, _water) = (m, flow, water);
            (_across, _down) = (m._w / Span + 2, m._h / Span + 2);
            _sways = flow?.Kind == "sway";
            double flows = (_sways ? flow!.Strength * 6.28 / flow.Period : (flow?.Speed ?? 0) * 0.9) * m._u / Rate, waves = (water?.Strength ?? 0) * (water?.Speed ?? 0) * 1.1 * m._u / Rate;
            Beat = Math.Clamp((int)(0.95 / Math.Max(0.01, Math.Max(flows, waves))), 3, 6);
            int n = _across * _down;
            (_vx, _vy, _wet, _late) = (new float[n], new float[n], new float[n], new float[n]);
            for (int j = 0; j < _down; j++) for (int i = 0; i < _across; i++)
            {
                double x = (i * Span - m._ox) / (m._u * Aspect), y = (j * Span - m._oy) / m._u;
                int at = j * _across + i;
                var (r, g, b) = At(map, x, y);
                // Every place sets out at another time, or the whole sky would breathe.
                _late[at] = (float)(0.25 * (Math.Sin(7.3 * x + 4.1 * y) + Math.Sin(11.9 * y - 5.7 * x + 1.3)));
                if (flow != null) (_vx[at], _vy[at]) = (Still(r * 255 - 128), Still(g * 255 - 128));
                if (water != null) _wet[at] = (float)b;
            }
            static float Still(double v) => Math.Abs(v) < 1 ? 0 : (float)(v / 127);
            (_deep, _near) = (new float[m._h], new float[m._h]);
            if (water != null) for (int y = 0; y < m._h; y++)
            {
                double u = Math.Max(0.012, (y - m._oy) / m._u - water.Horizon);
                (_deep[y], _near[y]) = ((float)Math.Log(u), (float)Math.Min(1, u / 0.3));
            }
            FindRoom(flows, waves);
        }

        static (double R, double G, double B) At(SKBitmap map, double x, double y)
        {
            double fx = Math.Clamp(x * map.Width - 0.5, 0, map.Width - 1.001), fy = Math.Clamp(y * map.Height - 0.5, 0, map.Height - 1.001);
            int i = (int)fx, j = (int)fy;
            var p = (byte*)map.GetPixels() + j * map.RowBytes + i * 4;
            var q = p + map.RowBytes;
            double One(int c) => Mix(Mix(p[c], p[c + 4], fx - i), Mix(q[c], q[c + 4], fx - i), fy - j) / 255;
            return (One(2), One(1), One(0));
        }

        /// <summary>The rectangles in which anything flows, and little besides. Those where it goes slowly by themselves, as they need fewer frames for steps of the same size.</summary>
        void FindRoom(double flows, double waves)
        {
            const int cell = 8; // spans, so 64 pixels
            var open = new List<(SKRectI At, int Slow)>();
            int cells = (_m._w + cell * Span - 1) / (cell * Span);
            for (int j = 0; j * cell * Span < _m._h; j++)
            {
                var slow = new int[cells + 1]; // 0 where nothing moves
                for (int i = 0; i < cells; i++) slow[i] = Slow(i, j);
                // Very short pieces aren't worth it. They go along with what is beside them.
                for (int i = 0, k; i < cells; i = k)
                {
                    for (k = i; k < cells && slow[k] == slow[i]; k++) { }
                    int left = i > 0 ? slow[i - 1] : 0, right = slow[k];
                    int beside = left == 0 ? right : right == 0 ? left : Math.Min(left, right);
                    if (k - i < 4 && slow[i] != 0 && beside != 0 && beside < slow[i]) for (int q = i; q < k; q++) slow[q] = beside;
                }
                for (int i = 0, k; i < cells; i = k)
                {
                    for (k = i + 1; k < cells && slow[k] == slow[i]; k++) { }
                    if (slow[i] == 0) continue;
                    SKRectI r = new(i * cell * Span, j * cell * Span, Math.Min(_m._w, k * cell * Span), Math.Min(_m._h, (j + 1) * cell * Span));
                    int same = open.FindIndex(o => o.At.Left == r.Left && o.At.Right == r.Right && o.At.Bottom == r.Top && o.Slow == slow[i]);
                    if (same >= 0) open[same] = (new(r.Left, open[same].At.Top, r.Right, r.Bottom), slow[i]); else open.Add((r, slow[i]));
                }
            }
            Room.AddRange(open);
            int Slow(int ci, int cj)
            {
                double fast = 0;
                bool any = false;
                for (int j = cj * cell; j <= Math.Min(_down - 1, (cj + 1) * cell); j++) for (int i = ci * cell; i <= Math.Min(_across - 1, (ci + 1) * cell); i++)
                {
                    int at = j * _across + i;
                    if (_wet[at] > 0.004f) (any, fast) = (true, Math.Max(fast, waves * _wet[at] * _near[Math.Min(_m._h - 1, j * Span)]));
                    if (_vx[at] != 0 || _vy[at] != 0) (any, fast) = (true, Math.Max(fast, flows * Math.Sqrt(_vx[at] * _vx[at] + _vy[at] * _vy[at])));
                }
                if (!any) return 0;
                double room = 0.95 / Math.Max(1e-6, fast * Beat);
                return room >= 4 && Beat <= 3 ? 4 : room >= 2 ? 2 : 1;
            }
        }

        public void Set(double t) => _t = t;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static float Sin(float turns) { turns -= MathF.Floor(turns); return Sines[(int)(turns * 1024)]; }

        public void Write(SKRectI r)
        {
            int w = _m._w, h = _m._h, row = _m._still.RowBytes;
            byte* from = (byte*)_m._still.GetPixels(), to = (byte*)_m._under.GetPixels();
            const float tau = MathF.Tau;
            bool fast = Avx2.IsSupported;
            int full = fast ? 128 : 256;
            double period = _way?.Period ?? 1;
            float turn = (float)Frac(_t / period), reach = (float)((_sways ? _way!.Strength : (_way?.Speed ?? 0) * period) * _m._u * _m.Amount), s = (float)(_t * (_water?.Speed ?? 0) / tau), high = (float)((_water?.Strength ?? 0) * _m._u * _m.Amount);
            float s1 = Frac1(s * 1.3), s2 = Frac1(s * 1.9), s3 = Frac1(s * 0.9);
            static float Frac1(double x) => (float)(x - Math.Floor(x));
            for (int top = r.Top; top < r.Bottom; top += Span) for (int x = r.Left; x < r.Right; x += Span)
            {
                int at = top / Span * _across + x / Span, next = at + _across, wide = Math.Min(Span, w - x), end = Math.Min(top + Span, r.Bottom);
                float vx0 = _vx[at], vy0 = _vy[at], wet0 = _wet[at], vx1 = _vx[next], vy1 = _vy[next], wet1 = _wet[next];
                if (vx0 == 0 && vy0 == 0 && vx1 == 0 && vy1 == 0 && wet0 < 0.004f && wet1 < 0.004f || wide < Span)
                {
                    for (int y = top; y < end; y++) Unsafe.CopyBlockUnaligned(to + (long)y * row + x * 4, from + (long)y * row + x * 4, (uint)wide * 4);
                    continue;
                }
                // Waves are narrow, so they're worked out for every second row. The rest changes little within eight, as it does across.
                int steps = wet0 >= 0.004f || wet1 >= 0.004f ? 2 : 8;
                for (int y = top; y < end; y += steps)
                {
                    int tall = Math.Min(steps, end - y);
                    float fy = (y - top + steps * 0.5f) / Span;
                    float vx = vx0 + (vx1 - vx0) * fy, vy = vy0 + (vy1 - vy0) * fy, wet = wet0 + (wet1 - wet0) * fy;
                    byte* p = to + (long)y * row + x * 4;
                    if (vx == 0 && vy == 0 && wet < 0.004f)
                    {
                        for (int k = 0; k < tall; k++) Unsafe.CopyBlockUnaligned(p + (long)k * row, from + (long)(y + k) * row + x * 4, (uint)wide * 4);
                        continue;
                    }
                    if (wet >= 0.004f)
                    {
                        float deep = _deep[y] / tau, a = high * _near[y] * wet, across = (float)((x - _m._ox) / _m._u) / tau;
                        float dy = a * (0.6f * Sin(40 * deep + 3 * across + s1) + 0.4f * Sin(63 * deep - 5 * across - s2 + 0.27f)), dx = a * 0.8f * Sin(23 * deep + 4 * across + s3 + 0.1f);
                        Shift(p, x + dx, y + dy, tall);
                        continue;
                    }
                    if (_sways)
                    {
                        float now = turn + _late[at], along = reach * (Sin(now) + 0.25f * Sin(2 * now + 0.2f)), beside = reach * 0.35f * Sin(now + 0.25f);
                        Shift(p, x - vx * along + vy * beside, y - vy * along - vx * beside, tall);
                        continue;
                    }
                    float phase = turn + _late[at];
                    phase -= MathF.Floor(phase);
                    float other = phase < 0.5f ? phase + 0.5f : phase - 0.5f;
                    int much = (int)((1 - MathF.Abs(2 * phase - 1)) * full + 0.5f);
                    float d0 = (0.5f - phase) * reach, d1 = (0.5f - other) * reach;
                    Taps first = Place(from, row, w, h, x + vx * d0, y + vy * d0, much), second = Place(from, row, w, h, x + vx * d1, y + vy * d1, full - much);
                    if (fast) { FastTwo(p, first, second, tall, row); continue; }
                    for (int k = 0; k < tall; k++) Two(p + (long)k * row, first, second, (long)k * row, row);
                }
            }
            void Shift(byte* p, float x, float y, int tall)
            {
                Taps one = Place(from, row, w, h, x, y, full);
                if (fast) { FastOne(p, one, tall, row); return; }
                for (int k = 0; k < tall; k++) One(p + (long)k * row, one, (long)k * row, row);
            }
        }

        /// <summary>Four pixels to mix, with weights that add up to exactly what they should, so that an even sky stays even.</summary>
        struct Taps { public byte* P; public ushort A, B, C, D; }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        Taps Place(byte* from, int row, int w, int h, float x, float y, int much)
        {
            x = Math.Clamp(x, 0, w - Span - 1.004f);
            y = Math.Clamp(y, 0, h - 9.004f);
            int ix = (int)x, iy = (int)y, fx = (int)((x - ix) * 256), fy = (int)((y - iy) * 256);
            int d = much * fx * fy >> 16, b = (much * fx >> 8) - d, c = (much * fy >> 8) - d;
            return new Taps { P = from + (long)iy * row + ix * 4, A = (ushort)(much - b - c - d), B = (ushort)b, C = (ushort)c, D = (ushort)d };
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Add(byte* p, ushort much, ref Vector256<ushort> low, ref Vector256<ushort> high)
        {
            var (a, b) = Vector256.Widen(Vector256.Load(p));
            low += a * much;
            high += b * much;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void One(byte* to, in Taps t, long down, int row)
        {
            var low = Vector256.Create((ushort)127);
            var high = low;
            byte* p = t.P + down;
            Add(p, t.A, ref low, ref high); Add(p + 4, t.B, ref low, ref high); Add(p + row, t.C, ref low, ref high); Add(p + row + 4, t.D, ref low, ref high);
            Vector256.Narrow(low >>> 8, high >>> 8).Store(to);
        }

        /// <summary>A row of pixels, each next to its right neighbour, ready to be weighed.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Beside(byte* p, out Vector256<byte> low, out Vector256<byte> high)
        {
            Vector256<byte> a = Vector256.Load(p), b = Vector256.Load(p + 4);
            (low, high) = (Avx2.UnpackLow(a, b), Avx2.UnpackHigh(a, b));
        }

        /// <summary>The same with weights of 7 bits, which takes a processor from after 2013 half as long. The lower row of one is the upper row of the next, so it's read once.</summary>
        static void FastTwo(byte* to, in Taps t, in Taps o, int tall, int row)
        {
            Pairs(t, out var a, out var b);
            Pairs(o, out var c, out var d);
            byte* p = t.P, q = o.P;
            var half = Vector256.Create((short)63);
            Beside(p, out var pl, out var ph);
            Beside(q, out var ql, out var qh);
            for (int k = 0; k < tall; k++, to += row)
            {
                var low = half + Avx2.MultiplyAddAdjacent(pl, a) + Avx2.MultiplyAddAdjacent(ql, c);
                var high = half + Avx2.MultiplyAddAdjacent(ph, a) + Avx2.MultiplyAddAdjacent(qh, c);
                Beside(p += row, out pl, out ph);
                Beside(q += row, out ql, out qh);
                low += Avx2.MultiplyAddAdjacent(pl, b) + Avx2.MultiplyAddAdjacent(ql, d);
                high += Avx2.MultiplyAddAdjacent(ph, b) + Avx2.MultiplyAddAdjacent(qh, d);
                Avx2.PackUnsignedSaturate(low >>> 7, high >>> 7).Store(to);
            }
        }

        static void FastOne(byte* to, in Taps t, int tall, int row)
        {
            Pairs(t, out var a, out var b);
            byte* p = t.P;
            var half = Vector256.Create((short)63);
            Beside(p, out var pl, out var ph);
            for (int k = 0; k < tall; k++, to += row)
            {
                var low = half + Avx2.MultiplyAddAdjacent(pl, a);
                var high = half + Avx2.MultiplyAddAdjacent(ph, a);
                Beside(p += row, out pl, out ph);
                Avx2.PackUnsignedSaturate((low + Avx2.MultiplyAddAdjacent(pl, b)) >>> 7, (high + Avx2.MultiplyAddAdjacent(ph, b)) >>> 7).Store(to);
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Pairs(in Taps t, out Vector256<sbyte> upper, out Vector256<sbyte> lower)
        {
            // 128 is one more than fits.
            int a = t.A, b = t.B;
            if (a == 128) (a, b) = (127, 1);
            upper = Vector256.Create((short)(a | b << 8)).AsSByte();
            lower = Vector256.Create((short)(t.C | t.D << 8)).AsSByte();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Two(byte* to, in Taps t, in Taps o, long down, int row)
        {
            var low = Vector256.Create((ushort)127);
            var high = low;
            byte* p = t.P + down, q = o.P + down;
            Add(p, t.A, ref low, ref high); Add(p + 4, t.B, ref low, ref high); Add(p + row, t.C, ref low, ref high); Add(p + row + 4, t.D, ref low, ref high);
            Add(q, o.A, ref low, ref high); Add(q + 4, o.B, ref low, ref high); Add(q + row, o.C, ref low, ref high); Add(q + row + 4, o.D, ref low, ref high);
            Vector256.Narrow(low >>> 8, high >>> 8).Store(to);
        }
    }

    /// <summary>Mist that drifts through, or a soft light that passes over: worked out coarsely, and laid over the picture evenly.</summary>
    sealed class Tone
    {
        const int Cell = 16;
        readonly WallMotion _m;
        readonly Move _move;
        readonly bool _gleam, _glow;
        readonly int _which;
        readonly SKColor _colour;
        readonly int _across, _down;
        readonly float[] _much, _window;
        readonly float[] _chance = new float[64 * 64];
        bool _was;
        public readonly SKRectI Room;
        public int Beat => _gleam ? 2 : 4;

        public Tone(WallMotion m, Move move, int which)
        {
            (_gleam, _glow, _colour) = (move.Kind == "gleam", move.Kind == "glow", move.Colors[0]);
            if (_glow)
            {
                var at = move.At[which];
                _colour = move.Colors[Math.Clamp((int)at[3], 0, move.Colors.Length - 1)];
                move = move with { Area = [at[0] - at[2] / Aspect, at[1] - at[2], at[0] + at[2] / Aspect, at[1] + at[2]] };
            }
            (_m, _move, _which) = (m, move, which);
            Room = new((int)Math.Clamp(m.X(move.Area[0]), 0, m._w) / Cell * Cell, (int)Math.Clamp(m.Y(move.Area[1]), 0, m._h) / Cell * Cell, (int)Math.Clamp(m.X(move.Area[2]) + 1, 0, m._w), (int)Math.Clamp(m.Y(move.Area[3]) + 1, 0, m._h));
            (_across, _down) = (Room.Width / Cell + 2, Room.Height / Cell + 2);
            (_much, _window) = (new float[_across * _down], new float[_across * _down]);
            (_first, _second) = (new (int, float)[_across], new (int, float)[_across]);
            for (int j = 0; j < 64; j++) for (int i = 0; i < 64; i++) _chance[j * 64 + i] = (float)Chance(move.Seed, i, j);
            for (int j = 0; j < _down; j++) for (int i = 0; i < _across; i++) _window[j * _across + i] = (float)(_glow ? Halo(PlaceX(i), PlaceY(j)) : Window(move.Area, PlaceX(i), PlaceY(j), _gleam ? 0.12 : 0.2));
            double Halo(double x, double y)
            {
                var at = move.At[which];
                double dx = (x - at[0]) * Aspect, dy = y - at[1], d = Math.Sqrt(dx * dx + dy * dy) / at[2];
                return d >= 1 ? 0 : Math.Pow(1 - Smooth(d), 1.8);
            }
        }
        double PlaceX(int i) => (Room.Left + i * Cell - _m._ox) / (_m._u * Aspect);
        double PlaceY(int j) => (Room.Top + j * Cell - _m._oy) / _m._u;

        /// <summary>A place in the noise along one side: which whole number it's after, and how far.</summary>
        static (int At, float Part) Spot(double x) { double i = Math.Floor(x); return ((int)i, (float)Smooth(x - i)); }
        readonly (int At, float Part)[] _first, _second;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        float Noise((int At, float Part) x, (int At, float Part) y)
        {
            int i = x.At & 63, k = x.At + 1 & 63, j = (y.At & 63) * 64, l = (y.At + 1 & 63) * 64;
            float top = _chance[j + i] + (_chance[j + k] - _chance[j + i]) * x.Part, low = _chance[l + i] + (_chance[l + k] - _chance[l + i]) * x.Part;
            return top + (low - top) * y.Part;
        }

        // The points of the net that a part of the screen depends on.
        (int Left, int Top, int Right, int Bottom) Net(SKRectI part)
        {
            var r = SKRectI.Intersect(part, Room);
            return r.Width <= 0 || r.Height <= 0 ? default : ((r.Left - Room.Left) / Cell, (r.Top - Room.Top) / Cell, Math.Min(_across, (r.Right - 1 - Room.Left) / Cell + 2), Math.Min(_down, (r.Bottom - 1 - Room.Top) / Cell + 2));
        }

        /// <summary>Is it ever strong enough there to change a pixel?</summary>
        public bool Any(SKRectI part)
        {
            var n = Net(part);
            for (int j = n.Top; j < n.Bottom; j++) for (int i = n.Left; i < n.Right; i++) if (_window[j * _across + i] * _move.Amount * 256 >= 0.5) return true;
            return false;
        }

        /// <summary>Less than a step of a colour can't be seen, so it's left until there is more.</summary>
        public bool Differs(SKRectI part, float[]? was)
        {
            if (was == null) return true;
            var n = Net(part);
            int k = 0;
            for (int j = n.Top; j < n.Bottom; j++) for (int i = n.Left; i < n.Right; i++) if (Math.Abs(_much[j * _across + i] - was[k++]) > 0.75f) return true;
            return false;
        }

        public void Keep(SKRectI part, ref float[]? was)
        {
            var n = Net(part);
            was ??= new float[(n.Right - n.Left) * (n.Bottom - n.Top)];
            int k = 0;
            for (int j = n.Top; j < n.Bottom; j++) for (int i = n.Left; i < n.Right; i++) was[k++] = _much[j * _across + i];
        }

        /// <summary>False if it's no more to be seen than a moment ago.</summary>
        public bool Set(double t)
        {
            bool any = false;
            double much = _move.Amount * _m.Amount;
            if (_glow)
            {
                // A lamp that isn't quite steady.
                double s = t * _move.Speed, lit = 0.5 + 0.5 * (0.6 * Math.Sin(s * (1.1 + 0.6 * Chance(_move.Seed, _which, 0)) + 6.28 * Chance(_move.Seed, _which, 1)) + 0.4 * Math.Sin(s * (2.3 + 0.9 * Chance(_move.Seed, _which, 2)) + 6.28 * Chance(_move.Seed, _which, 3)));
                for (int i = 0; i < _much.Length; i++) _much[i] = (float)(256 * much * lit * _window[i]);
                any = true;
            }
            else if (_gleam)
            {
                // It passes in the first part of each round, and then nothing happens for a while.
                double pass = Frac(t / _move.Period) / 0.5, len = Math.Sqrt(_move.Way[0] * _move.Way[0] + _move.Way[1] * _move.Way[1]), wx = _move.Way[0] / len, wy = _move.Way[1] / len;
                double a = _move.Area[0] * Aspect * wx + _move.Area[1] * wy, b = _move.Area[2] * Aspect * wx + _move.Area[3] * wy, wide = _move.Size[0];
                double mid = Mix(Math.Min(a, b) - wide, Math.Max(a, b) + wide, pass);
                for (int j = 0; j < _down; j++) for (int i = 0; i < _across; i++)
                {
                    float v = 0;
                    if (pass < 1)
                    {
                        double d = (PlaceX(i) * Aspect * wx + PlaceY(j) * wy - mid) / wide;
                        if (Math.Abs(d) < 1) { double bell = 1 - d * d; v = (float)(much * bell * bell * bell * _window[j * _across + i]); }
                    }
                    any |= v > 0.002;
                    _much[j * _across + i] = v * 256;
                }
            }
            else
            {
                // Where a column lies in the noise is the same for every row, so it's worked out once.
                double go = t * _move.Speed, wx = _move.Size[0], wy = _move.Size[1];
                for (int i = 0; i < _across; i++)
                {
                    double x = PlaceX(i) * Aspect;
                    (_first[i], _second[i]) = (Spot((x - go) / wx), Spot((x - go * 1.9) / wx * 2.3 + 17));
                }
                for (int j = 0; j < _down; j++)
                {
                    double y = PlaceY(j);
                    var (a, b) = (Spot((y + go * 0.12) / wy), Spot((y - go * 0.2) / wy * 2.1 + 9));
                    for (int i = 0; i < _across; i++)
                    {
                        float open = _window[j * _across + i];
                        if (open <= 0) { _much[j * _across + i] = 0; continue; }
                        float n = (0.62f * Noise(_first[i], a) + 0.38f * Noise(_second[i], b) - 0.3f) / 0.45f;
                        n = Math.Clamp(n, 0, 1);
                        _much[j * _across + i] = (float)(256 * much) * n * n * (3 - 2 * n) * open;
                    }
                }
                any = true;
            }
            bool now = any || _was;
            _was = any;
            return now;
        }

        static readonly ushort[] Grain = [0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5];

        public void Write(SKRectI part)
        {
            if (!_was) return;
            var r = SKRectI.Intersect(part, Room);
            if (r.Width <= 0 || r.Height <= 0) return;
            byte* to = (byte*)_m._under.GetPixels();
            int row = _m._under.RowBytes;
            var c = _colour;
            var two = Vector128.Create(c.Blue, c.Green, c.Red, (ushort)255, c.Blue, c.Green, c.Red, (ushort)255);
            Vector256<ushort> colour = Vector256.Create(two, two), full = Vector256.Create((ushort)255);
            for (int y = r.Top; y < r.Bottom; y++)
            {
                int j = (y - Room.Top) / Cell;
                float fy = (y - Room.Top) % Cell / (float)Cell;
                // Four by four pixels are rounded each in another way. Without it, dark mist would have steps.
                ushort g0 = (ushort)(Grain[(y & 3) * 4] * 16), g1 = (ushort)(Grain[(y & 3) * 4 + 1] * 16), g2 = (ushort)(Grain[(y & 3) * 4 + 2] * 16), g3 = (ushort)(Grain[(y & 3) * 4 + 3] * 16);
                var grain = Vector256.Create(g0, g0, g0, g0, g1, g1, g1, g1, g2, g2, g2, g2, g3, g3, g3, g3);
                byte* line = to + (long)y * row;
                for (int x = r.Left; x < r.Right; x += Cell)
                {
                    int at = j * _across + (x - Room.Left) / Cell;
                    float a = _much[at] + (_much[at + _across] - _much[at]) * fy, b = _much[at + 1] + (_much[at + 1 + _across] - _much[at + 1]) * fy;
                    if (a < 0.5f && b < 0.5f) continue;
                    int end = Math.Min(x + Cell, r.Right);
                    float step = (b - a) / 4, now = a + step * 0.5f;
                    for (int q = x; q + 4 <= end; q += 4, now += step)
                    {
                        ushort k = (ushort)(now + 0.5f);
                        var under = Vector128.Load(line + q * 4);
                        var four = Avx2.IsSupported ? Avx2.ConvertToVector256Int16(under).AsUInt16() : Vector256.Create(Vector128.WidenLower(under), Vector128.WidenUpper(under));
                        // The colour is 255 at most and there is at most as much of it, so it fits.
                        four = _gleam || _glow ? Vector256.Min(four + (((_glow ? colour : four) * k + grain) >>> 8), full) : (four * (ushort)(256 - k) + colour * k + grain) >>> 8;
                        Vector128.Narrow(four.GetLower(), four.GetUpper()).Store(line + q * 4);
                    }
                }
            }
        }
    }

    // ---- what flies in front of it ----

    /// <summary>A thing in the air at a moment.</summary>
    struct Bit
    {
        public SKImage? Picture;
        public float X, Y, Turn, Wide, High;
        public double Alpha;
        public bool Adds, Plain;
        public SKRectI Box, Before;
    }

    abstract class Layer(WallMotion m, Move move, int count) : IDisposable
    {
        protected readonly WallMotion M = m;
        protected readonly Move How = move;
        protected readonly Bit[] Bits = new Bit[count];
        readonly Dictionary<object, SKImage> _pictures = [];
        readonly SKPaint _paint = new();
        readonly List<SKRectI> _changed = [];
        SKPath? _clip;
        readonly List<SKRectI> _panes = [];
        /// <summary>It moves on every one of thirty frames a second, or on every second or third.</summary>
        public virtual int Beat => 1;

        public static Layer? Make(WallMotion m, Move move, double bold)
        {
            if (bold != 1) move = move with { Size = [.. move.Size.Select(s => s * bold)], At = [.. move.At.Select(p => new[] { p[0], p[1], p[2] * (move.Kind == "stars" ? bold : 1), p[3] })] };
            Layer? made = move.Kind switch
            {
                "petals" or "leaves" => new Falling(m, move), "snow" => new Snow(m, move), "rain" => new Rain(m, move), "ripples" => new Ripples(m, move), "fireflies" => new Fireflies(m, move),
                "dust" => new Dust(m, move), "stars" => new Stars(m, move), "lanterns" => new Lanterns(m, move), "meteor" => new Meteor(m, move), _ => null
            };
            if (made == null || move.Clip.Length == 0) return made;
            made._clip = new SKPath();
            foreach (var p in move.Clip)
            {
                using var pane = new SKPath();
                pane.AddPoly([.. p.Select(q => new SKPoint((float)m.X(q.X), (float)m.Y(q.Y)))]);
                made._clip.AddPath(pane);
                made._panes.Add(SKRectI.Ceiling(pane.Bounds));
            }
            return made;
        }

        protected double Any(int i, int k) => Chance(How.Seed, i, k);
        protected SKColor Colour(int which) => How.Colors[Math.Clamp(which, 0, How.Colors.Length - 1)];
        protected SKColor OneOf(int i, int k) => Colour((int)(Any(i, k) * How.Colors.Length));
        /// <summary>Each picture is drawn once. A sixth of a step in size is not to be seen, so those share one.</summary>
        protected SKImage Once(object key, Func<SKImage> draw) => _pictures.TryGetValue(key, out var p) ? p : _pictures[key] = draw();

        protected static SKImage Drawn(double w, double h, Action<SKCanvas> draw)
        {
            int iw = Math.Max(3, (int)Math.Ceiling(w) + 2), ih = Math.Max(3, (int)Math.Ceiling(h) + 2);
            using var s = SKSurface.Create(new SKImageInfo(iw, ih, SKColorType.Bgra8888, SKAlphaType.Premul));
            s.Canvas.Clear(SKColors.Transparent);
            s.Canvas.Translate(iw / 2f, ih / 2f);
            draw(s.Canvas);
            return s.Snapshot();
        }

        /// <summary>A round spot that gets fainter outwards. At 0 it's soft all the way, at 1 it has an edge.</summary>
        protected SKImage Spot(SKColor c, double r, double edge)
        {
            r = Math.Max(0.8, Math.Pow(1.12, Math.Round(Math.Log(r) / Math.Log(1.12))));
            edge = Math.Round(edge * 8) / 8;
            return Once((c, r, edge), () => Drawn(r * 2, r * 2, g =>
            {
                const int n = 9;
                var colours = new SKColor[n];
                var at = new float[n];
                for (int i = 0; i < n; i++)
                {
                    double d = (double)i / (n - 1), a = d < edge ? 1 : Math.Pow(1 - Smooth((d - edge) / (1.0001 - edge)), edge < 0.05 ? 1.8 : 1);
                    (at[i], colours[i]) = ((float)d, c.WithAlpha((byte)Math.Round(255 * a)));
                }
                using var p = new SKPaint { IsAntialias = true, Shader = SKShader.CreateRadialGradient(default, (float)r, colours, at, SKShaderTileMode.Clamp) };
                g.DrawCircle(0, 0, (float)r, p);
            }));
        }

        protected void Put(int i, SKImage? picture, double x, double y, double alpha, double turn = 0, double wide = 1, double high = 1, bool adds = false)
        {
            ref var b = ref Bits[i];
            b.Before = b.Box;
            alpha *= M.Amount;
            if (picture == null || alpha < 0.004) { (b.Alpha, b.Box) = (0, default); return; }
            float px = (float)M.X(x), py = (float)M.Y(y);
            (b.Picture, b.X, b.Y, b.Turn, b.Wide, b.High, b.Alpha, b.Adds, b.Plain) = (picture, px, py, (float)turn, (float)wide, (float)high, Math.Min(1, alpha), adds, turn == 0 && wide == 1 && high == 1);
            double c = Math.Abs(Math.Cos(turn)), s = Math.Abs(Math.Sin(turn)), pw = picture.Width / 2.0 * Math.Abs(wide), ph = picture.Height / 2.0 * Math.Abs(high), rx = pw * c + ph * s + 1, ry = pw * s + ph * c + 1;
            var box = SKRectI.Intersect(new((int)Math.Floor(px - rx), (int)Math.Floor(py - ry), (int)Math.Ceiling(px + rx), (int)Math.Ceiling(py + ry)), new(0, 0, M._w, M._h));
            b.Box = box.Width > 0 && box.Height > 0 ? box : default;
            // Behind the wall, where nobody sees it.
            if (_clip == null || b.Box.IsEmpty) return;
            foreach (var pane in _panes) if (Meet(pane, b.Box)) return;
            (b.Alpha, b.Box) = (0, default);
        }

        public abstract void Move(double t);

        /// <summary>Where each was and where it is now. In one piece if those overlap.</summary>
        public List<SKRectI> Changed()
        {
            _changed.Clear();
            foreach (ref var b in Bits.AsSpan())
            {
                if (b.Box.IsEmpty && b.Before.IsEmpty) continue;
                if (b.Box.IsEmpty || b.Before.IsEmpty) { _changed.Add(b.Box.IsEmpty ? b.Before : b.Box); continue; }
                var both = SKRectI.Union(b.Box, b.Before);
                if ((long)both.Width * both.Height <= 1.3 * ((long)b.Box.Width * b.Box.Height + (long)b.Before.Width * b.Before.Height)) _changed.Add(both);
                else { _changed.Add(b.Before); _changed.Add(b.Box); }
            }
            return _changed;
        }

        static bool Meet(in SKRectI a, in SKRectI b) => a.Left < b.Right && b.Left < a.Right && a.Top < b.Bottom && b.Top < a.Bottom;

        public bool Touches(SKRectI part)
        {
            foreach (ref var b in Bits.AsSpan()) if (b.Alpha > 0 && Meet(b.Box, part)) return true;
            return false;
        }

        public void Draw(ref SKSurface? s, byte* to, int stride, SKRectI part)
        {
            bool cut = false;
            SKCanvas? g = null;
            foreach (ref var b in Bits.AsSpan())
            {
                if (b.Alpha <= 0 || !Meet(b.Box, part)) continue;
                if (_clip == null) { if (b.Plain) Lay(to, stride, part, b); else Turned(to, stride, part, b); continue; }
                s ??= SKSurface.Create(new SKImageInfo(part.Width, part.Height, SKColorType.Bgra8888, SKAlphaType.Premul), (nint)to, stride);
                g ??= s.Canvas;
                if (_clip != null && !cut) { cut = true; g.Save(); g.Translate(-part.Left, -part.Top); g.ClipPath(_clip, SKClipOperation.Intersect, true); }
                float c = MathF.Cos(b.Turn), q = MathF.Sin(b.Turn);
                g.SetMatrix(new SKMatrix(c * b.Wide, -q * b.High, b.X - part.Left, q * b.Wide, c * b.High, b.Y - part.Top, 0, 0, 1));
                _paint.Color = SKColors.White.WithAlpha((byte)Math.Round(255 * b.Alpha));
                _paint.BlendMode = b.Adds ? SKBlendMode.Plus : SKBlendMode.SrcOver;
                var p = b.Picture!;
                g.DrawImage(p, -p.Width / 2f, -p.Height / 2f, new SKSamplingOptions(SKFilterMode.Linear), _paint);
            }
            if (cut) g!.Restore();
            g?.ResetMatrix();
        }

        /// <summary>One that is turned or stretched: each pixel looks up where it is in the picture.</summary>
        static void Turned(byte* to, int stride, SKRectI part, in Bit b)
        {
            using var pixels = b.Picture!.PeekPixels();
            if (pixels == null) return;
            int w = pixels.Width, h = pixels.Height, row = pixels.RowBytes, much = (int)(b.Alpha * 256);
            byte* from = (byte*)pixels.GetPixels();
            float c = MathF.Cos(b.Turn), q = MathF.Sin(b.Turn), ux = c / b.Wide, uy = q / b.Wide, vx = -q / b.High, vy = c / b.High;
            int left = Math.Max(b.Box.Left, part.Left), right = Math.Min(b.Box.Right, part.Right), top = Math.Max(b.Box.Top, part.Top), bottom = Math.Min(b.Box.Bottom, part.Bottom);
            Vector128<ushort> alpha = Vector128.Create((ushort)much), full = Vector128.Create((ushort)255), half = Vector128.Create((ushort)128), whole = Vector128.Create((ushort)256);
            for (int y = top; y < bottom; y++)
            {
                float dy = y + 0.5f - b.Y, u0 = uy * dy + w / 2f - 0.5f, v0 = vy * dy + h / 2f - 0.5f;
                // Only the part of the row that lies in the picture.
                float a = left + 0.5f - b.X, z = right - 0.5f - b.X;
                Within(ux, u0, w - 1.01f, ref a, ref z);
                Within(vx, v0, h - 1.01f, ref a, ref z);
                int x0 = Math.Max(left, (int)MathF.Ceiling(a + b.X - 0.5f)), x1 = Math.Min(right, (int)MathF.Floor(z + b.X - 0.5f) + 1);
                if (x0 >= x1) continue;
                float at = x0 + 0.5f - b.X;
                int u = (int)((u0 + ux * at) * 65536), v = (int)((v0 + vx * at) * 65536), du = (int)(ux * 65536), dv = (int)(vx * 65536);
                byte* put = to + (long)(y - part.Top) * stride + (x0 - part.Left) * 4;
                for (int x = x0; x < x1; x++, u += du, v += dv, put += 4)
                {
                    int iu = u >> 16, iv = v >> 16;
                    if ((uint)iu >= (uint)(w - 1) || (uint)iv >= (uint)(h - 1)) continue;
                    byte* p = from + (long)iv * row + iu * 4;
                    ulong first = *(ulong*)p, second = *(ulong*)(p + row);
                    if ((first | second) == 0) continue;
                    var down = Vector128.Create((ushort)((v >> 8) & 255));
                    var two = (Vector128.WidenLower(Vector128.CreateScalarUnsafe(first).AsByte()) * (whole - down) + Vector128.WidenLower(Vector128.CreateScalarUnsafe(second).AsByte()) * down + half) >>> 8;
                    var over = Vector128.Create((ushort)((u >> 8) & 255));
                    var one = (two * (whole - over) + Vector128.Shuffle(two, Vector128.Create((ushort)4, 5, 6, 7, 4, 5, 6, 7)) * over + half) >>> 8;
                    var s = (one * alpha + half) >>> 8;
                    var under = Vector128.WidenLower(Vector128.CreateScalarUnsafe(*(uint*)put).AsByte());
                    var rest = b.Adds ? full : full - Vector128.Shuffle(s, Vector128.Create((ushort)3, 3, 3, 3, 3, 3, 3, 3));
                    var t = under * rest + half;
                    var sum = Vector128.Min(((t + (t >>> 8)) >>> 8) + s, full);
                    *(uint*)put = Vector128.Narrow(sum, sum).AsUInt32().ToScalar();
                }
            }

            static void Within(float step, float start, float most, ref float a, ref float z)
            {
                if (MathF.Abs(step) < 1e-6f) { if (start < 0 || start > most) z = a - 9; return; }
                float p = -start / step, q = (most - start) / step;
                a = Math.Max(a, Math.Min(p, q));
                z = Math.Min(z, Math.Max(p, q));
            }
        }

        /// <summary>Most of them are neither turned nor enlarged, and only lie between the pixels. That is done here, many times as fast.</summary>
        static void Lay(byte* to, int stride, SKRectI part, in Bit b)
        {
            using var pixels = b.Picture!.PeekPixels();
            if (pixels == null) return;
            int w = pixels.Width, h = pixels.Height, row = pixels.RowBytes;
            float x = b.X - w / 2f, y = b.Y - h / 2f;
            int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y), much = (int)(b.Alpha * 256), fx = (int)((x - ix) * 256), fy = (int)((y - iy) * 256);
            // Moved to the right by a part of a pixel, each takes some of its left neighbour. The outermost pixels are empty.
            int d = much * fx * fy >> 16, l = (much * fx >> 8) - d, u = (much * fy >> 8) - d, all = much - l - u - d;
            Vector128<ushort> A = Vector128.Create((ushort)all), B = Vector128.Create((ushort)l), C = Vector128.Create((ushort)u), D = Vector128.Create((ushort)d), full = Vector128.Create((ushort)255), round = Vector128.Create((ushort)127);
            int left = Math.Max(ix + 1, Math.Max(part.Left, 0)), right = Math.Min(ix + w, part.Right), top = Math.Max(iy + 1, part.Top), bottom = Math.Min(iy + h, part.Bottom);
            byte* from = (byte*)pixels.GetPixels();
            for (int py = top; py < bottom; py++)
            {
                byte* p = from + (long)(py - iy) * row + (left - ix) * 4, q = to + (long)(py - part.Top) * stride + (left - part.Left) * 4;
                int px = left;
                for (; px + 2 <= right; px += 2, p += 8, q += 8)
                {
                    ulong here = *(ulong*)p, before = *(ulong*)(p - 4), above = *(ulong*)(p - row), both = *(ulong*)(p - row - 4);
                    if ((here | before | above | both) == 0) continue;
                    *(ulong*)q = Two(here, before, above, both, *(ulong*)q, b.Adds);
                }
                if (px < right)
                {
                    uint now = *(uint*)q;
                    *(uint*)q = (uint)Two(*(uint*)p, *(uint*)(p - 4), *(uint*)(p - row), *(uint*)(p - row - 4), now, b.Adds);
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            ulong Two(ulong here, ulong before, ulong above, ulong both, ulong now, bool adds)
            {
                static Vector128<ushort> Wide(ulong v) => Vector128.WidenLower(Vector128.CreateScalarUnsafe(v).AsByte());
                var s = (Wide(here) * A + Wide(before) * B + Wide(above) * C + Wide(both) * D + round) >>> 8;
                var under = Wide(now);
                Vector128<ushort> sum;
                if (adds) sum = under + s;
                else
                {
                    var a = Vector128.Shuffle(s, Vector128.Create((ushort)3, 3, 3, 3, 7, 7, 7, 7));
                    var rest = full - a;
                    var v = under * rest + Vector128.Create((ushort)128);
                    sum = ((v + (v >>> 8)) >>> 8) + s;
                }
                sum = Vector128.Min(sum, full);
                return Vector128.Narrow(sum, sum).AsUInt64().ToScalar();
            }
        }

        public void Dispose()
        {
            foreach (var p in _pictures.Values) p.Dispose();
            _paint.Dispose();
            _clip?.Dispose();
        }
    }

    /// <summary>The wind for all of them: it comes and goes, and has no pattern one would notice.</summary>
    static double Gust(double t) => 1.4 * Math.Sin(0.21 * t) + 1.9 * Math.Sin(0.083 * t + 1) + 0.5 * Math.Sin(0.47 * t + 2);

    /// <summary>Petals and leaves. Most are small and far, a few large, close and out of focus. They turn over as they fall.</summary>
    sealed class Falling(WallMotion m, Move move) : Layer(m, move, (int)move.Amount)
    {
        public override void Move(double t)
        {
            for (int i = 0; i < Bits.Length; i++)
            {
                double z = Math.Pow((i + Any(i, 0)) / Bits.Length, 1.25), size = Mix(How.Size[0], How.Size[1], Math.Pow(z, 2.2)), blur = Math.Pow(Math.Abs(z - 0.45) / 0.55, 1.6), edge = 0.08;
                double fast = How.Speed * (0.55 + 1.1 * z) * (0.8 + 0.4 * Any(i, 1)), room = 1 + 2 * edge, wide = 1 + 2 * edge;
                double y = Frac(Any(i, 2) + t * fast / room) * room - edge;
                double sway = 0.012 * (1 + z) * Math.Sin(t * (0.5 + 0.5 * Any(i, 3)) + 6.28 * Any(i, 4)) + 0.006 * Math.Sin(t * (1.1 + Any(i, 5)) + 6.28 * Any(i, 6));
                double x = Frac(Any(i, 7) + (How.Wind * fast * t + 0.02 * (0.4 + z) * How.Wind * Gust(t)) / Aspect / wide + sway / wide) * wide - edge;
                double turn = 6.28 * Any(i, 8) + t * (0.25 + 0.5 * Any(i, 9)) * (Any(i, 10) < 0.5 ? -1 : 1) + 0.5 * Math.Sin(t * 0.7 + 6.28 * Any(i, 11));
                // Turning over: it gets narrow, and is a little darker from the side.
                double over = Math.Sin(t * (0.6 + 0.9 * Any(i, 12)) + 6.28 * Any(i, 13)), flat = 0.3 + 0.7 * Math.Abs(over);
                int k = i;
                double px = size * M._u;
                var picture = Once(i, () => Shape(How.Kind == "petals" ? "petal" : How.Shape, OneOf(k, 14), px, blur * px * 0.2));
                double alpha = (0.95 - 0.45 * blur) * (0.8 + 0.2 * Math.Abs(over));
                if (How.Shade > 0) alpha *= Mix(1, Math.Min(1, M.Light(x, y) * 1.4), How.Shade);
                Put(i, picture, x, y, alpha * Window(How.Area, x, y, 0.1), turn, flat);
            }
        }

        static SKImage Shape(string which, SKColor c, double size, double blur)
        {
            double room = size * 1.06 + blur * 5.4;
            return Drawn(room, room, g =>
            {
                float s = (float)Math.Max(1.6, size);
                using var path = new SKPath();
                SKColor light = Toward(c, SKColors.White, 0.35), dark = Toward(c, SKColors.Black, 0.22);
                switch (which)
                {
                    case "maple":
                        // Five points around the stalk, with a notch between each two.
                        double[] far = [0.34, 0.5, 0.56, 0.5, 0.34], way = [-2.15, -1.12, 0, 1.12, 2.15];
                        path.MoveTo(0, s * 0.2f);
                        for (int k = 0; k < 5; k++)
                        {
                            SKPoint At(double r, double a) => new((float)(Math.Sin(a) * r * s), (float)(-Math.Cos(a) * r * s));
                            double side = 0.27;
                            path.LineTo(At(far[k] * 0.62, way[k] - side));
                            path.LineTo(At(far[k], way[k]));
                            path.LineTo(At(far[k] * 0.62, way[k] + side));
                            if (k < 4) path.LineTo(At(0.17, (way[k] + way[k + 1]) / 2));
                        }
                        path.Close();
                        path.MoveTo(-s * 0.012f, s * 0.12f); path.LineTo(-s * 0.02f, s * 0.5f); path.LineTo(s * 0.02f, s * 0.5f); path.LineTo(s * 0.012f, s * 0.12f); path.Close();
                        break;
                    case "bamboo":
                        path.MoveTo(0, -s * 0.5f);
                        path.CubicTo(s * 0.13f, -s * 0.2f, s * 0.1f, s * 0.25f, 0, s * 0.5f);
                        path.CubicTo(-s * 0.09f, s * 0.25f, -s * 0.08f, -s * 0.2f, 0, -s * 0.5f);
                        break;
                    default:
                        // A petal of a cherry: round, with a small cut at the tip.
                        path.MoveTo(0, s * 0.5f);
                        path.CubicTo(-s * 0.2f, s * 0.36f, -s * 0.44f, -s * 0.08f, -s * 0.27f, -s * 0.38f);
                        path.CubicTo(-s * 0.2f, -s * 0.49f, -s * 0.08f, -s * 0.5f, 0, -s * 0.37f);
                        path.CubicTo(s * 0.09f, -s * 0.52f, s * 0.24f, -s * 0.47f, s * 0.31f, -s * 0.34f);
                        path.CubicTo(s * 0.45f, -s * 0.02f, s * 0.18f, s * 0.38f, 0, s * 0.5f);
                        break;
                }
                using var p = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new(-s * 0.2f, -s * 0.5f), new(s * 0.15f, s * 0.5f), [light, c, dark], [0, 0.45f, 1], SKShaderTileMode.Clamp) };
                if (blur > 0.4) p.ImageFilter = SKImageFilter.CreateBlur((float)blur, (float)blur);
                g.DrawPath(path, p);
            });
        }
        static SKColor Toward(SKColor a, SKColor b, double t) => new((byte)Mix(a.Red, b.Red, t), (byte)Mix(a.Green, b.Green, t), (byte)Mix(a.Blue, b.Blue, t));
    }

    sealed class Snow(WallMotion m, Move move) : Layer(m, move, (int)move.Amount)
    {
        public override void Move(double t)
        {
            for (int i = 0; i < Bits.Length; i++)
            {
                double z = Math.Pow((i + Any(i, 0)) / Bits.Length, 1.4), size = Mix(How.Size[0], How.Size[1], Math.Pow(z, 2.6)), edge = 0.04, room = 1 + 2 * edge;
                double fast = How.Speed * (0.5 + 1.2 * z) * (0.8 + 0.4 * Any(i, 1));
                double y = Frac(Any(i, 2) + t * fast / room) * room - edge;
                double sway = 0.01 * (0.6 + z) * Math.Sin(t * (0.35 + 0.45 * Any(i, 3)) + 6.28 * Any(i, 4)) + 0.004 * Math.Sin(t * (0.9 + 0.7 * Any(i, 5)) + 6.28 * Any(i, 6));
                double x = Frac(Any(i, 7) + (How.Wind * fast * t + 0.02 * (0.4 + z) * How.Wind * Gust(t)) / Aspect / room + sway / room) * room - edge;
                // Close by it is out of focus: larger, softer and fainter.
                double near = Smooth((z - 0.45) / 0.55);
                Put(i, Spot(Colour(0), size * M._u * 0.5 * (1.15 + 0.35 * near), 0.42 * (1 - near)), x, y, Mix(0.62 + 0.3 * Any(i, 8), 0.34, near) * Window(How.Area, x, y, 0.1));
            }
        }
    }

    sealed class Rain(WallMotion m, Move move) : Layer(m, move, (int)move.Amount)
    {
        public override void Move(double t)
        {
            for (int i = 0; i < Bits.Length; i++)
            {
                double z = (i + Any(i, 0)) / Bits.Length, fast = How.Speed * (0.65 + 0.6 * z), size = Mix(How.Size[0], How.Size[1], z * z), length = fast * 0.045, room = 1 + 2 * length, round = room / fast;
                double all = t / round + Any(i, 1);
                int k = (int)(Math.Floor(all) % 9973);
                double y = Frac(all) * room - length, x = Chance(How.Seed + 100, i, k) * 1.1 - 0.05 + How.Wind * y / Aspect;
                double w = Math.Max(1, size * M._u), h = length * M._u;
                int bucket = (int)(z * 6);
                var picture = Once(bucket, () => Drawn(w + 2 + h * Math.Abs(How.Wind), h, g =>
                {
                    g.RotateRadians((float)-Math.Atan(How.Wind));
                    var c = Colour(0);
                    using var p = new SKPaint { IsAntialias = true, StrokeWidth = (float)w, StrokeCap = SKStrokeCap.Round, Style = SKPaintStyle.Stroke, Shader = SKShader.CreateLinearGradient(new(0, (float)(-h / 2)), new(0, (float)(h / 2)), [c.WithAlpha(0), c.WithAlpha(150), c, c.WithAlpha(0)], [0, 0.55f, 0.92f, 1], SKShaderTileMode.Clamp) };
                    if (z > 0.6) p.ImageFilter = SKImageFilter.CreateBlur((float)(w * 0.3), 0);
                    g.DrawLine(0, (float)(-h / 2 + w), 0, (float)(h / 2 - w), p);
                }));
                Put(i, picture, x, y, How.Strength * (0.5 + 0.5 * Any(i, 2)) * (1 - 0.35 * z) * Window(How.Area, x, y, 0.1));
            }
        }
    }

    /// <summary>Where drops fall on something wet: rings that widen and are gone.</summary>
    sealed class Ripples(WallMotion m, Move move) : Layer(m, move, (int)move.Amount)
    {
        public override int Beat => 2;
        public override void Move(double t)
        {
            for (int i = 0; i < Bits.Length; i++)
            {
                double all = t / (How.Period * (0.8 + 0.5 * Any(i, 0))) + Any(i, 1), p = Frac(all);
                int k = (int)(Math.Floor(all) % 9973);
                double x = Mix(How.Area[0], How.Area[2], Chance(How.Seed + 100, i, k)), y = Mix(How.Area[1], How.Area[3], Math.Sqrt(Chance(How.Seed + 200, i, k)));
                double near = Math.Clamp((y - How.Horizon) / (1 - How.Horizon), 0.05, 1), size = Mix(How.Size[0], How.Size[1], near), r = size * M._u;
                int bucket = (int)(near * 5);
                double wide = Math.Pow(p, 0.55);
                // The line stays about as thin while the ring grows, so there are a few pictures of it.
                int step = (int)(wide * 5);
                double full = Mix(How.Size[0], How.Size[1], (bucket + 1) / 6.0) * M._u, drawn = full * (step + 1) / 5.0;
                var ring = Once((bucket, step), () => Drawn(drawn * 2 + 4, drawn * 0.68 + 4, g =>
                {
                    float line = (float)Math.Max(0.8, full * 0.05);
                    using var ink = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = line, Color = Colour(0) };
                    g.DrawOval(0, 0, (float)drawn, (float)(drawn * 0.34), ink);
                    ink.Color = Colour(0).WithAlpha(90);
                    g.DrawOval(0, 0, (float)(drawn * 0.6), (float)(drawn * 0.2), ink);
                }));
                double scale = r * wide / drawn;
                Put(i, ring, x, y, 0.5 * Math.Pow(1 - p, 1.6) * Smooth(p / 0.08), 0, scale, scale);
            }
        }
    }

    /// <summary>Each glows up, drifts a little, goes out, and appears again somewhere else.</summary>
    sealed class Fireflies(WallMotion m, Move move) : Layer(m, move, (int)move.Amount * 2)
    {
        public override int Beat => 2;
        public override void Move(double t)
        {
            for (int i = 0; i < Bits.Length / 2; i++)
            {
                double z = (i + Any(i, 0)) / (Bits.Length / 2), size = Mix(How.Size[0], How.Size[1], z * z), all = t / (5 + 4 * Any(i, 1)) + Any(i, 2), p = Frac(all);
                int k = (int)(Math.Floor(all) % 9973);
                double x = Mix(How.Area[0], How.Area[2], Chance(How.Seed + 100, i, k)), y = Mix(How.Area[1], How.Area[3], Chance(How.Seed + 200, i, k)), way = 6.28 * Chance(How.Seed + 300, i, k);
                double far = How.Speed * (0.6 + z) * (p - 0.5) * 6;
                x += (Math.Cos(way) * far + 0.012 * Math.Sin(t * (0.7 + 0.5 * Any(i, 3)) + 6.28 * Any(i, 4))) / Aspect;
                y += Math.Sin(way) * far * 0.5 + 0.012 * Math.Sin(t * (0.9 + 0.5 * Any(i, 5)) + 6.28 * Any(i, 6));
                double lit = Math.Pow(Math.Sin(Math.PI * p), 2) * (0.82 + 0.18 * Math.Sin(t * 2.3 + 6.28 * Any(i, 7))), r = size * M._u * 0.5;
                var c = OneOf(i, 8);
                Put(i * 2, Spot(c, r * 4.2, 0), x, y, lit * 0.5, adds: true);
                Put(i * 2 + 1, Spot(new((byte)(c.Red / 2 + 127), (byte)(c.Green / 2 + 127), (byte)(c.Blue / 2 + 127)), r, 0.25), x, y, lit * 0.95);
            }
        }
    }

    /// <summary>Dust in the light, or far stars that drift by: small, soft, and only just moving.</summary>
    sealed class Dust(WallMotion m, Move move) : Layer(m, move, (int)move.Amount)
    {
        public override int Beat => 2;
        public override void Move(double t)
        {
            double wide = How.Area[2] - How.Area[0], high = How.Area[3] - How.Area[1];
            for (int i = 0; i < Bits.Length; i++)
            {
                double z = (i + Any(i, 0)) / Bits.Length, size = Mix(How.Size[0], How.Size[1], z * z), way = 6.28 * Any(i, 1), fast = How.Speed * (0.5 + z);
                double x = How.Area[0] + Frac(Any(i, 2) + (Math.Cos(way) * fast * t + 0.01 * Math.Sin(t * 0.23 + 6.28 * Any(i, 3))) / Aspect / wide) * wide;
                double y = How.Area[1] + Frac(Any(i, 4) + (Math.Sin(way) * fast * 0.6 * t + 0.008 * Math.Sin(t * 0.31 + 6.28 * Any(i, 5))) / high) * high;
                double turning = 0.55 + 0.45 * Math.Sin(t * (0.4 + 0.8 * Any(i, 6)) + 6.28 * Any(i, 7)), blur = Smooth((z - 0.5) / 0.5);
                // Also at the edges of the picture it comes and goes softly.
                double fx = (x - How.Area[0]) / wide, fy = (y - How.Area[1]) / high, seen = Smooth(Math.Min(fx, 1 - fx) / 0.18) * Smooth(Math.Min(fy, 1 - fy) / 0.18);
                Put(i, Spot(OneOf(i, 8), size * M._u * 0.5 * (1.3 + 0.6 * blur), 0.3 * (1 - blur)), x, y, Mix(0.75, 0.3, blur) * turning * seen, adds: true);
            }
        }
    }

    /// <summary>The stars that are in the picture already twinkle: each now a little lighter, now a little darker.</summary>
    sealed class Stars(WallMotion m, Move move) : Layer(m, move, move.At.Length)
    {
        public override int Beat => 3;
        public override void Move(double t)
        {
            for (int i = 0; i < Bits.Length; i++)
            {
                var at = How.At[i];
                double now = Math.Sin(t * (0.5 + 0.9 * Any(i, 0)) + 6.28 * Any(i, 1)) * Math.Sin(t * (0.9 + 1.1 * Any(i, 2)) + 6.28 * Any(i, 3)), r = at[2] * M._u;
                if (now > 0) Put(i, Spot(Colour((int)at[3]), r * 1.5, 0), at[0], at[1], How.Amount * Math.Pow(now, 1.4), adds: true);
                else Put(i, Spot(SKColors.Black, r * 0.8, 0), at[0], at[1], How.Amount * 0.6 * -now);
            }
        }
    }

    /// <summary>Paper lanterns that rise into the sky.</summary>
    sealed class Lanterns(WallMotion m, Move move) : Layer(m, move, (int)move.Amount)
    {
        public override int Beat => 2;
        public override void Move(double t)
        {
            double wide = How.Area[2] - How.Area[0], high = How.Area[3] - How.Area[1];
            for (int i = 0; i < Bits.Length; i++)
            {
                double z = (i + Any(i, 0)) / Bits.Length, size = Mix(How.Size[0], How.Size[1], z * z), fast = How.Speed * (0.6 + 0.8 * z);
                double all = Any(i, 1) + t * fast / high;
                int k = (int)(Math.Floor(all) % 9973);
                double y = How.Area[3] - Frac(all) * high, x = How.Area[0] + (0.06 + 0.88 * Chance(How.Seed + 100, i, k)) * wide;
                x += (How.Wind * (Frac(all) - 0.5) * high * 0.5 + 0.007 * (1 + z) * Math.Sin(t * (0.22 + 0.15 * Any(i, 3)) + 6.28 * Any(i, 4))) / Aspect;
                double flicker = 0.88 + 0.08 * Math.Sin(t * 2.1 + 6.28 * Any(i, 5)) + 0.04 * Math.Sin(t * 5.3 + 6.28 * Any(i, 6)), px = size * M._u;
                int which = i;
                Put(i, Once(i, () => Lantern(OneOf(which, 9), px)), x, y, flicker * (0.7 + 0.3 * z) * Smooth((y - How.Area[1]) / 0.16) * Smooth((How.Area[3] - y) / 0.12));
            }
        }

        static SKImage Lantern(SKColor c, double size) => Drawn(size * 4.4, size * 4.4, g =>
        {
            float s = (float)Math.Max(3, size), w = s * 0.4f, h = s * 0.5f;
            using (var halo = new SKPaint { Shader = SKShader.CreateRadialGradient(new(0, h * 0.25f), s * 2.1f, [c.WithAlpha(105), c.WithAlpha(38), c.WithAlpha(0)], [0, 0.4f, 1], SKShaderTileMode.Clamp) }) g.DrawCircle(0, h * 0.25f, s * 2.1f, halo);
            using var body = new SKPath();
            body.MoveTo(-w * 0.72f, h);
            body.CubicTo(-w * 0.9f, h * 0.3f, -w * 1.1f, -h * 0.4f, -w * 0.86f, -h * 0.78f);
            body.CubicTo(-w * 0.6f, -h * 1.04f, w * 0.6f, -h * 1.04f, w * 0.86f, -h * 0.78f);
            body.CubicTo(w * 1.1f, -h * 0.4f, w * 0.9f, h * 0.3f, w * 0.72f, h);
            body.Close();
            SKColor deep = new((byte)(c.Red * 0.9), (byte)(c.Green * 0.62), (byte)(c.Blue * 0.5)), hot = new(255, 243, 208);
            using var paper = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new(0, -h), new(0, h), [deep, c, hot], [0, 0.5f, 0.95f], SKShaderTileMode.Clamp) };
            g.DrawPath(body, paper);
            using var rim = new SKPaint { IsAntialias = true, Color = new((byte)(c.Red * 0.55), (byte)(c.Green * 0.35), (byte)(c.Blue * 0.3), 170), StrokeWidth = Math.Max(0.7f, s * 0.035f) };
            g.DrawLine(-w * 0.72f, h, w * 0.72f, h, rim);
        });
    }

    /// <summary>Once in a while, a shooting star.</summary>
    sealed class Meteor(WallMotion m, Move move) : Layer(m, move, 1)
    {
        public override void Move(double t)
        {
            double all = t / How.Period + 0.55, since = Frac(all) * How.Period - How.Period * 0.75;
            const double lasts = 1.1;
            if (since is < 0 or > lasts) { Put(0, null, 0, 0, 0); return; }
            int k = (int)(Math.Floor(all) % 9973);
            double p = since / lasts, len = Math.Sqrt(How.Way[0] * How.Way[0] + How.Way[1] * How.Way[1]), wx = How.Way[0] / len, wy = How.Way[1] / len, far = Mix(How.Size[0], How.Size[1], Any(k, 1));
            double go = far * 1.6 * (1 - Math.Pow(1 - p, 1.6));
            double x = Mix(How.Area[0], How.Area[2], Any(k, 2)) + wx * go / Aspect, y = Mix(How.Area[1], How.Area[3], Any(k, 3)) + wy * go, tail = How.Size[1] * M._u, thick = Math.Max(1.2, 0.0022 * M._u);
            var picture = Once("tail", () => Drawn(tail, thick * 8, g =>
            {
                var c = Colour(0);
                float to = (float)(tail / 2 - thick * 3), half = (float)thick * 0.5f;
                using var path = new SKPath();
                path.MoveTo((float)(-tail / 2), 0); path.LineTo(to, -half); path.ArcTo(new SKRect(to - half, -half, to + half, half), -90, 180, false); path.Close();
                using var p2 = new SKPaint { IsAntialias = true, Shader = SKShader.CreateLinearGradient(new((float)(-tail / 2), 0), new(to, 0), [c.WithAlpha(0), c.WithAlpha(70), c], [0, 0.6f, 1], SKShaderTileMode.Clamp) };
                g.DrawPath(path, p2);
                using var head = new SKPaint { Shader = SKShader.CreateRadialGradient(new(to, 0), (float)thick * 2.6f, [c.WithAlpha(150), c.WithAlpha(0)], null, SKShaderTileMode.Clamp) };
                g.DrawCircle(to, 0, (float)thick * 2.6f, head);
            }));
            double grown = Math.Min(1, 0.25 + p * 1.6);
            // The head is where it is. The tail is behind it.
            double back = How.Size[1] * grown / 2;
            Put(0, picture, x - wx * back / Aspect, y - wy * back, 0.85 * Smooth(p / 0.2) * Smooth((1 - p) / 0.55), Math.Atan2(wy, wx), grown);
        }
    }
}
