using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>A window of an app in the dock.</summary>
/// <param name="Live">Windows shows the real window through a hole in its card. Without that the app's icon is there instead.</param>
/// <param name="Aspect">How wide the window is for its height.</param>
public sealed record DockWindow(nint Id, string Title, bool Minimised = false, bool Live = false, double Aspect = 1.6, SKImage? Picture = null);

/// <summary>Something in the dock: an app, or one of ours, which start with a colon.</summary>
/// <param name="Id">Its name for Windows, its program, or its shortcut.</param>
/// <param name="Wants">It asks for attention.</param>
public sealed record DockApp(string Id, string Name, SKImage? Icon, bool Pinned, IReadOnlyList<DockWindow> Windows, bool Active = false, bool Wants = false)
{
    public const string Start = ":start", Search = ":search", Bin = ":bin";
}

public enum DockDo { None, App, Song, Play, System, Time, Own, Window, CloseWindow, Order, Remove, Bell, Previous, Next, MusicPage }

/// <summary>What the pointer is on, or what was done with it.</summary>
public readonly record struct DockHit(DockDo What, string Id = "", nint Window = 0);

public sealed partial class NotchView
{
    /// <summary>
    /// The dock. Like the notch it knows nothing about Windows. Places are points from the upper left corner of its screen.
    /// Inside, everything is measured along the edge of the screen it's on (u), and away from that edge (v), so all three
    /// sides are the same dock.
    /// </summary>
    public sealed partial class DockView
    {
        const float CardW = 220, CardH = 150, Between = 10, SongMost = 140, NameMost = 132;
        /// <summary>Its shape. Another one comes in once this one is out of sight.</summary>
        DockShape _shape = DockShape.All[0];
        float Edge => _shape.Edge;
        float Large => _shape.Large;
        float Pad => _shape.Pad;
        float Under => _shape.Under;
        float Near => _shape.Near;
        /// <summary>As on a Mac, where the one under the pointer gets far larger. Beside names they grow less, as these need the room.</summary>
        float Most => !Settings.DockGrows ? 0 : _shape.Named ? 0.3f : 0.75f;
        float CardAt => _shape.Edge + _shape.Tall(Large) + (_shape.Whole ? 10 : 24);
        const double HoverWait = 0.35, LeaveWait = 0.25, HideWait = 0.6;
        // Next to the pointer 1.44, the one beside it 1.16, and nothing from the second one on.
        static readonly double Reach = Math.PI / Math.Acos(2 * 0.16 / 0.44 - 1);

        static DockView()
        {
            Icons.TryAdd("bin", ("M4.5 7 L19.5 7 M9.5 7 L9.5 4.5 L14.5 4.5 L14.5 7 M6.5 7 L7.3 19.5 L16.7 19.5 L17.5 7 M10.3 10.8 L10.5 16 M13.7 10.8 L13.5 16", false));
            Icons.TryAdd("dock bell", ("M6.2 16.2 L7.6 14 L7.6 10.4 A4.4 4.4 0 0 1 16.4 10.4 L16.4 14 L17.8 16.2 Z M10.2 18.8 A2 2 0 0 0 13.8 18.8", false));
            Icons.TryAdd("own", ("M6.5 14.5 L12 9 L17.5 14.5", false));
        }

        // ---- what to show ----

        public Settings Settings { get; set { field = value; _dirty = true; } } = new();
        /// <summary>The size of its screen in points, with the size of the dock already counted in.</summary>
        public SKSize Screen { get; set { if (field != value) { field = value; _dirty = true; } } }
        public IReadOnlyList<DockApp> Apps { get; set { field = value; Sync(); } } = [];
        public Track? Track { get; set { if (!ReferenceEquals(field, value)) { field = value; _dirty = true; } } }
        public Power Power { get; set { if (field != value) { field = value; _dirty = true; } } }
        /// <summary>"wifi", "ethernet", or nothing when it isn't known.</summary>
        public string Net { get; set { if (field != value) { field = value; _dirty = true; } } } = "wifi";
        public bool Online { get; set { if (field != value) { field = value; _dirty = true; } } } = true;
        public (double Level, bool Muted) Volume { get; set { if (field != value) { field = value; _dirty = true; } } } = (0.5, false);
        public DateTime Clock { get; set { bool other = field.Minute != value.Minute || field.Hour != value.Hour || field.Day != value.Day; field = value; _dirty |= other; } }
        public bool BinFull { get; set { if (field != value) { field = value; _dirty = true; } } }
        /// <summary>Windows' own bar is hidden, so there is a button that shows it.</summary>
        public bool HasOwn { get; set { if (field != value) { field = value; _dirty = true; } } }
        public bool Calm { get; set; }
        /// <summary>Something fills the screen, or Windows' own bar is there for a moment.</summary>
        public bool Gone { get; set; }
        /// <summary>A window lies over its place, so it stays away until the pointer comes to the edge.</summary>
        public bool Yields { get; set { if (field != value) { field = value; _dirty = true; } } }
        bool Hides => !Stays && (Settings.DockHides || Yields);
        /// <summary>What is behind it, and the two colours, for Surfaces.</summary>
        public object? Behind { get; set { field = value; _dirty = true; } }
        /// <summary>Where the upper left corner of that is on this screen, in points.</summary>
        public SKPoint BehindAt { get; set { if (field != value) { field = value; _dirty = true; } } }
        public (SKColor First, SKColor Second) Lights { get; set { if (field != value) { field = value; _dirty = true; } } }
        /// <summary>A file is held over it.</summary>
        public bool Dropping { get; set { if (field != value) { field = value; _dirty = true; } } }

        // ---- how it is now ----

        sealed class Slot(DockApp app)
        {
            public DockApp App = app;
            public Spring Held;
            public double HeldFor = 1;
            public double In, Off, OffV, Press, Out = 1, Open, Active, Glow, Over, Long, HopAt = -100;
            public int Hops;
            public bool Leaves;
            /// <summary>Set for what isn't an app, with how long it is in icons.</summary>
            public DockItem? Extra;
            public double Units = 1;
            /// <summary>Where it is without the pointer, and where and how large with it.</summary>
            public float Rest, At, Size;
        }
        sealed class Card { public double In, At, Mix = 1, Over, Cross; public DockWindow? Now, Was; public DockApp? App, WasApp; }

        readonly List<Slot> _slots = [];
        readonly List<Card> _cards = [];
        (float U, float V)? _pointer;
        float _lastU;
        double _time, _near, _away, _label, _panel, _panelU, _idle, _hoverSince = -1, _panelLeft = -1, _songIn, _wordsIn, _systemOver, _timeOver, _ownOver, _bellOver, _coverOver, _songOver, _outLabel;
        double _s = 50, _song, _words, _nameMost;
        bool _dirty = true, _placed;
        string _hover = "", _panelFor = "", _labelWords = "";
        float _labelU, _labelV;
        DockHit _down;
        (float U, float V) _downAt;
        Slot? _dragged;
        bool _out;
        float _from, _to; // the ends of all of it
        readonly List<(float From, float To)> _plates = [];
        float _songAt, _systemAt; // where the cover starts, and the signs

        public bool Moving { get; private set; } = true;
        public bool Visible => _away < 1;
        public bool Dragging => _dragged != null;
        /// <summary>The app whose windows are shown.</summary>
        public string PanelFor => _panel > 0.01 ? _panelFor : "";
        int Side => _shape.SideOf(Settings.DockSide);
        bool Upright => Side != 0;
        float Room => Upright ? Screen.Height : Screen.Width;
        float Tall => _shape.Tall((float)_s);
        float Below => _s >= 0.68 * Large && _shape.Tall((float)_s) <= _s + 2 * Under + 0.01 ? Under : (Tall - (float)_s) / 2;

        SKRect Box(float u0, float u1, float v0, float v1)
        {
            float d = Calm ? 0 : (float)(_away * _away * (3 - 2 * _away)) * (Tall + Edge + 34);
            (v0, v1) = (v0 - d, v1 - d);
            return Side switch { 1 => new(v0, u0, v1, u1), 2 => new(Screen.Width - v1, u0, Screen.Width - v0, u1), _ => new(u0, Screen.Height - v1, u1, Screen.Height - v0) };
        }
        (float U, float V) Turned(double x, double y) => Side switch { 1 => ((float)y, (float)x), 2 => ((float)y, Screen.Width - (float)x), _ => ((float)x, Screen.Height - (float)y) };

        void Sync()
        {
            _dirty = true;
            var was = _slots.ToDictionary(s => s.App.Id);
            foreach (var s in _slots) s.Leaves = true;
            var order = new List<Slot>();
            _extras = Signature(Settings.DockItems);
            foreach (var app in Merged())
            {
                var extra = ItemOf(app.Id);
                if (!was.TryGetValue(app.Id, out var s)) s = new(app) { In = _placed && !Calm ? 0 : 1, Units = extra != null ? DockExtras.Units(extra, Upright) : 1 };
                s.Extra = extra;
                if (app.Wants && !s.App.Wants) (s.HopAt, s.Hops) = (FromNow, 4);
                (s.App, s.Leaves) = (app, false);
                order.Add(s);
            }
            // While one is being moved the order is that of the hand.
            if (_ghost != null) _ghost.Leaves = false;
            if (_dragged != null || _ghost != null) { foreach (var s in order) if (!_slots.Contains(s)) _slots.Add(s); return; }
            for (int i = 0; i < _slots.Count; i++) if (_slots[i].Leaves) order.Insert(Math.Min(i, order.Count), _slots[i]);
            Ordered(order);
        }

        /// <summary>Another order: each starts from where it was.</summary>
        void Ordered(List<Slot> order)
        {
            if (order.SequenceEqual(_slots)) return;
            var before = _slots.ToDictionary(s => s, s => s.Rest);
            _slots.Clear();
            _slots.AddRange(order);
            Lay();
            if (!_placed || Calm) return;
            foreach (var s in _slots) if (before.TryGetValue(s, out float at) && at != 0) s.Off += at - s.Rest;
        }

        // ---- where everything is ----

        static readonly Dictionary<(string, float, SKFontStyleWeight, int), float> Widths = [];
        /// <summary>Measured once, as it's asked for in every frame.</summary>
        static float Wide(string words, float size, SKFontStyleWeight weight)
        {
            if (Widths.TryGetValue((words, size, weight, Text.Family), out float w)) return w;
            if (Widths.Count > 200) Widths.Clear();
            return Widths[(words, size, weight, Text.Family)] = Text.Width(words, size, weight);
        }

        bool Playing => Track != null;
        float SystemLong => Upright ? 3 * 18 + 2 * 10 : (HasPower ? 3 : 2) * 18 + (HasPower ? 2 : 1) * 12;
        bool HasPower => Power.Percent != null;
        float OwnLong => HasOwn ? 18 + (Upright ? 8 : 10) : 0;
        string Time => Times.Digits(Clock);
        /// <summary>The day and the month, in the order of this country, without the year.</summary>
        public static string Day(DateTime at, CultureInfo c)
        {
            var parts = c.DateTimeFormat.ShortDatePattern.Split(['/', '.', '-', ' '], StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim('\'')).ToArray();
            bool monthFirst = Array.FindIndex(parts, p => p.StartsWith('M')) < Array.FindIndex(parts, p => p.StartsWith('d'));
            var sep = c.DateTimeFormat.ShortDatePattern.FirstOrDefault(x => x is '/' or '.' or '-');
            if (sep == default) sep = '/';
            return monthFirst ? $"{at.Month}{sep}{at.Day}" : $"{at.Day}{sep}{at.Month}" + (sep == '.' ? "." : "");
        }
        float TimeLong => Upright ? 34 : MathF.Ceiling(Math.Max(Wide(Time, 13, Semi), Wide(Day(Clock, CultureInfo.CurrentCulture), 11.5f, SKFontStyleWeight.Normal)));
        float RightLong => 29 + SystemLong + 14 + OwnLong + TimeLong + BellLong;
        const float BellLong = 14 + 18;
        const float SongLong = 29 + 40;
        float WordsLong => Track is { } t ? 10 + Math.Min(SongMost, MathF.Ceiling(Math.Max(Wide(t.Title == "" ? "Playing" : t.Title, 13, Semi), Wide(t.Artist, 11.5f, SKFontStyleWeight.Normal)))) : 0;

        /// <summary>How large the icons can be, and whether there's still room for the song. It never grows past the screen, also not with its icons at their largest.</summary>
        (float Size, bool Song, bool Words) Fit()
        {
            int n = Math.Max(1, _slots.Count(s => !s.Leaves));
            double units = Math.Max(1, _slots.Where(s => !s.Leaves).Sum(UnitsOf));
            float grows = 0.95f * Most / 0.44f, ends = _shape.Whole ? 2 * Pad + 20 : _shape.Split ? 2 * Edge + 6 * Pad + 2 * Apart : 2 * 10 + 2 * Pad, end = !_shape.Status ? 0 : _shape.Apart ? RightLong - 29 : RightLong;
            float Size(float right) => (float)((Room - ends - right) / (units + (n - 1) * Near / Large + grows));
            if (!_shape.Status) return (Math.Clamp(Size(0), 8, Large), false, false);
            float words = Upright || !Playing ? 0 : WordsLong, all = Size(end + (Playing ? SongLong + words : 0));
            if (words > 0 && all >= 0.76f * Large) return (Math.Min(Large, all), true, true);
            if (Playing && Size(end + SongLong) is var some && some >= 0.68f * Large) return (Math.Min(Large, some), true, false);
            return (Math.Clamp(Size(end), 8, Large), false, false);
        }
        const float Apart = 10; // between two islands
        static bool First(Slot s) => s.App.Id is DockApp.Start or DockApp.Search;
        /// <summary>How high it is: an icon's size, also for an item that is longer.</summary>
        float High(Slot s) => s.Extra == null ? s.Size : (float)_s;
        double UnitsOf(Slot s) => s.Extra != null ? DockExtras.Units(s.Extra, Upright) : 1;

        double Grown(double steps) => Math.Abs(steps) >= Reach ? 0 : Most / 2 * (1 + Math.Cos(Math.PI * steps / Reach));

        void Lay()
        {
            float song = (float)(_song * SongLong + _words);
            _plates.Clear();
            if (!_shape.Apart)
            {
                float right = _shape.Status ? RightLong + song : 0, total = 2 * Pad + right + Long(_slots);
                float start = (Room - total) / 2;
                var (shift, end) = Row(_slots, start + Pad, 6 + Pad, Room - 6 - Pad - right);
                (_from, _to) = (start - shift, end + right + Pad);
                _songAt = end + 29;
                _systemAt = end + song + 29;
                if (!_shape.Bare) _plates.Add((_from, _to));
                return;
            }
            float side = (_shape.Split ? Edge : 0) + Pad, lo = side, hi = Room - side - (RightLong - 29);
            _systemAt = hi;
            List<Slot> apps = _slots;
            if (_shape.Split)
            {
                // The start button has an island of its own, with the song beside it.
                var first = _slots.Where(First).ToList();
                apps = _slots.Where(s => !First(s)).ToList();
                lo = Row(first, lo, lo, Room, false).End;
            }
            // A song is at the other end of the bar, or beside the time where the apps start there.
            if (_shape.Named || _shape.Left) { hi -= song; _songAt = hi; }
            else
            {
                float gap = lo > side ? 14 * (float)_song : 0;
                _songAt = lo + gap;
                lo += gap + Math.Max(0, song - 29 * (float)_song);
            }
            if (_shape.Split)
            {
                if (lo > side + 1) _plates.Add((side - Pad, lo + Pad));
                (lo, hi) = (lo + 2 * Pad + Apart, hi - 2 * Pad - Apart);
            }
            else (lo, hi) = (lo > side + 1 ? lo + 20 : lo, hi - ((_shape.Named || _shape.Left) && _song > 0 ? 29 : 20));
            float all = Long(apps), at = _shape.Named && !Upright || _shape.Left ? lo : Math.Max(lo, Math.Min((Room - all) / 2, hi - all));
            var (moved, to) = Row(apps, at, lo, hi);
            if (_shape.Split)
            {
                if (apps.Count > 0) _plates.Add((at - moved - Pad, to + Pad));
                _plates.Add((_systemAt - Pad, Room - side + Pad));
                (_from, _to) = (_plates[0].From, _plates[^1].To);
            }
            else { (_from, _to) = (0, Room); _plates.Add((0, Room)); }
        }

        float Long(List<Slot> row)
        {
            float s = (float)_s, gap = Near * s / Large, all = 0;
            for (int i = 0; i < row.Count; i++) all += (float)(row[i].In * row[i].Out) * (s * (float)row[i].Units + (float)row[i].Long + (i > 0 ? gap : 0));
            return all;
        }

        /// <summary>Puts icons beside each other, and those near the pointer larger. Nothing goes past the two ends.</summary>
        /// <returns>How far its start went to the left, and where it ends.</returns>
        (float Shift, float End) Row(List<Slot> row, float from, float least, float most, bool grows = true)
        {
            float s = (float)_s, gap = Near * s / Large, at = from;
            // First as it lies without the pointer.
            for (int i = 0; i < row.Count; i++)
            {
                var one = row[i];
                float here = (float)(one.In * one.Out), w = here * s * (float)one.Units, g = i > 0 ? here * gap : 0;
                one.Rest = at + g + w / 2;
                at += g + w + here * (float)one.Long;
            }
            // Then every icon at its size, and moved so that what is under the pointer stays under it.
            float p = _lastU, grown = from, shift = p < from ? 0 : float.NaN;
            at = from;
            for (int i = 0; i < row.Count; i++)
            {
                var one = row[i];
                float here = (float)(one.In * one.Out), w = here * s * (float)one.Units, g = i > 0 ? here * gap : 0, name = here * (float)one.Long;
                if (float.IsNaN(shift) && p < at + g) shift = grown + (p - at) - p;
                one.Size = w * (float)(1 + (_dragged != null || _ghost != null || !grows || one.Extra != null ? 0 : _near * Grown((p - one.Rest) / (s + gap))));
                if (float.IsNaN(shift) && p < at + g + w) shift = grown + g + (w > 0 ? (p - at - g) / w : 0) * one.Size - p;
                one.At = grown + g + one.Size / 2;
                at += g + w + name;
                grown += g + one.Size + name;
            }
            if (float.IsNaN(shift)) shift = grown - at;
            shift = Math.Max(Math.Min(shift, from - least), grown - most);
            foreach (var one in row) one.At -= shift;
            return (shift, grown - shift);
        }

        // ---- time ----

        double Toward(double now, double to, double dt, double speed)
        {
            if (now == to) return to;
            // Nothing moves then. The last picture fades into the new one.
            if (Calm) { if (Math.Abs(now - to) > 0.3) { _still.Jump(); Moving = true; } return to; }
            double x = to + (now - to) * Math.Exp(-dt * speed);
            if (Math.Abs(x - to) < 0.003) return to;
            Moving = true;
            return x;
        }
        double Straight(double now, double to, double step)
        {
            double x = now < to ? Math.Min(to, now + step) : Math.Max(to, now - step);
            if (x != to) Moving = true;
            return x;
        }

        /// <summary>Seconds until something happens by itself: the windows of an app show, or it hides.</summary>
        public double Until { get; private set; } = double.MaxValue;

        /// <param name="dt">How far everything moves on.</param>
        /// <param name="passed">How long it really was since the last time, which can be much longer after a rest.</param>
        public void Step(double dt, double passed = -1)
        {
            if (passed < 0) passed = dt;
            _time += passed;
            _hand.Time += dt;
            _still.Step(dt);
            foreach (var s in _slots) if (s.HopAt == FromNow) s.HopAt = _time;
            Moving = _dirty || _still.Moving;
            _dirty = false;
            Until = double.MaxValue;
            // Another shape: this one goes, and the other one comes in its place.
            var wanted = DockShape.Of(Settings.DockStyle);
            bool other = false;
            if (_shape != wanted && (!_placed || _away >= 1 || !Visible))
            {
                (_shape, _woken, _shown, _near, other) = (wanted, true, false, 0, _placed);
                Widened();
            }
            bool swaps = _shape != wanted;
            if (_extras != Signature(Settings.DockItems)) Sync();
            var fit = Fit();
            if (!_placed || other) (_s, _song, _words) = (fit.Size, fit.Song ? 1 : 0, fit.Words ? WordsLong : 0);
            _s = Toward(_s, fit.Size, dt, 16);
            if (Track != null) _lastTrack = Track;
            (_song, _words) = (Toward(_song, fit.Song ? 1 : 0, dt, 13), Toward(_words, fit.Words ? WordsLong : 0, dt, 13));
            if (Math.Abs(_words - (fit.Words ? WordsLong : 0)) < 0.2) _words = fit.Words ? WordsLong : 0;
            (_songIn, _wordsIn) = (Toward(_songIn, fit.Song ? 1 : 0, dt, 14), Toward(_wordsIn, fit.Words ? 1 : 0, dt, 14));
            _nameMost = NameRoom(fit);
            for (int i = _slots.Count - 1; i >= 0; i--)
            {
                var s = _slots[i];
                s.In = Toward(s.In, s.Leaves ? 0 : 1, dt, 14);
                s.Out = Toward(s.Out, s == _dragged && _out ? 0 : 1, dt, 16);
                if (s.Leaves && s.In < 0.01 && s != _dragged && s != _ghost) { _slots.RemoveAt(i); continue; }
                (s.Off, s.OffV) = (Toward(s.Off, 0, dt, 15), Toward(s.OffV, 0, dt, 15));
                if (Math.Abs(s.Off) < 0.2) s.Off = 0;
                if (Math.Abs(s.OffV) < 0.2) s.OffV = 0;
                bool held_ = _down is { What: DockDo.App } d && d.Id == s.App.Id && _dragged == null;
                s.HeldFor = held_ && s.Held.Still(0) ? 0 : s.HeldFor + dt;
                double down = held_ || s.HeldFor < LeastPress && !Calm && _dragged == null ? 1 : 0;
                if (Calm) s.Held = new(Toward(s.Held.X, down, dt, 0)); else if (!s.Held.Still(down)) { var how = down > 0 ? Down : Back; s.Held.Step(down, dt, how.K, how.C, 0.004); Moving = true; }
                s.Press = s.Held.X;
                s.Open = Toward(s.Open, s.App.Windows.Count > 0 ? 1 : 0, dt, 12);
                s.Active = Toward(s.Active, s.App.Active ? 1 : 0, dt, 14);
                s.Over = Toward(s.Over, _shape.Whole && _hover == s.App.Id ? 1 : 0, dt, 18);
                s.Units = other || !_placed ? UnitsOf(s) : Toward(s.Units, UnitsOf(s), dt, 14);
                double name = LongOf(s);
                s.Long = other || !_placed ? name : Toward(s.Long, name, dt, 14);
                if (Math.Abs(s.Long - name) < 0.2) s.Long = name;
                s.Glow = Toward(s.Glow, s.App.Wants ? 1 : 0, dt, 8);
                if (!Calm && _time - s.HopAt < s.Hops * HopFor) Moving = true;
            }

            SongCard(dt);
            bool inside = _pointer is { } p && Over(p.U, p.V);
            _near = Toward(_near, inside && !Dragging ? 1 : 0, dt, inside ? 22 : 14);
            Lay();
            if (!Dragging) Windows(dt, inside); else { _panel = Toward(_panel, 0, dt, 30); _hover = ""; }
            Labels(dt);

            // Out of the way.
            bool held = _pointer != null || Dragging || _ghost != null || Dropping || _panel > 0.5 || _tuneShown || _slots.Any(s => _time - s.HopAt < s.Hops * HopFor + 0.4 && s.App.Wants);
            _idle = held || _woken ? 0 : _idle + passed;
            _woken = false;
            bool hides = Gone || swaps || Hides && _idle > HideWait;
            if (Hides && !hides && !held) Until = Math.Min(Until, HideWait - _idle + 0.01);
            _away = !_placed ? hides || Hides ? 1 : 0 : Straight(_away, hides ? 1 : 0, dt / (Calm ? CalmFade : swaps ? 0.16 : 0.24));
            if (!_placed && Hides) _idle = 10;

            var on = _down.What == DockDo.None ? inside ? At(_pointer!.Value) : default : _down;
            (_systemOver, _timeOver, _ownOver) = (Toward(_systemOver, on.What == DockDo.System ? 1 : 0, dt, 18), Toward(_timeOver, on.What == DockDo.Time ? 1 : 0, dt, 18), Toward(_ownOver, on.What == DockDo.Own ? 1 : 0, dt, 18));
            _bellOver = Toward(_bellOver, on.What == DockDo.Bell ? 1 : 0, dt, 18);
            (_coverOver, _songOver) = (Toward(_coverOver, on.What == DockDo.Play ? 1 : 0, dt, 18), Toward(_songOver, on.What == DockDo.Song ? 1 : 0, dt, 18));
            _placed = true;
        }
        void Widened() { foreach (var s in _slots) (s.Off, s.OffV, s.Over, s.Units) = (0, 0, 0, UnitsOf(s)); _cards.Clear(); _panel = _label = _tune = 0; _tuneShown = false; }

        /// <summary>How long a name can be, so that all of them fit. When it's too little for any, only the icons stay.</summary>
        double NameRoom((float Size, bool Song, bool Words) fit)
        {
            int n = _slots.Count(s => !s.Leaves), open = _slots.Count(Speaks);
            if (!_shape.Named || Upright || open == 0) return 0;
            float free = Room - 2 * Pad - 40 - RightLong - (fit.Song ? SongLong + (fit.Words ? WordsLong : 0) : 0) - (float)_slots.Where(s => !s.Leaves).Sum(UnitsOf) * fit.Size - (n - 1) * Near * fit.Size / Large;
            return free / open < 48 ? 0 : Math.Min(NameMost, free / open);
        }
        bool Speaks(Slot s) => !s.Leaves && s.App.Windows.Count > 0 && !s.App.Id.StartsWith(':');
        double LongOf(Slot s) => _nameMost > 0 && Speaks(s) ? Math.Min(_nameMost, MathF.Ceiling(Wide(s.App.Name, 12.5f, SKFontStyleWeight.Medium)) + 18) : 0;

        Track? _lastTrack;
        const double HopFor = 0.5;

        /// <summary>It was hidden, and the pointer came to the edge of the screen.</summary>
        public void Wake() { if (!Gone) _woken = _dirty = true; }
        bool _woken;
        const double FromNow = double.MaxValue;

        /// <summary>Something it reads from the settings is different, or its window is new.</summary>
        public void Again() => _dirty = true;

        /// <summary>Something was started, so it hops once until its window comes.</summary>
        public void Started(string id) { if (_slots.Find(s => s.App.Id == id) is { } s) { (s.HopAt, s.Hops) = (FromNow, 2); _dirty = true; } }

        float Hopped(Slot s)
        {
            double t = (_time - s.HopAt) / HopFor;
            if (Calm || t < 0 || t >= s.Hops) return 0;
            return (float)(Math.Sin(Math.PI * (t % 1)) * 18 * Math.Pow(0.72, Math.Floor(t)));
        }

        // ---- the windows of an app ----

        bool Panelled(Slot? s) => s is { App.Windows.Count: > 0, Leaves: false };
        float CardLong => Upright ? CardH : CardW;
        /// <summary>How many of them fit beside each other.</summary>
        public int CardsFit => Math.Max(1, (int)((Room - 20 + Between) / (CardLong + Between)));

        void Windows(double dt, bool inside)
        {
            var at = _pointer is { } p ? At(p) : default;
            var over = inside && at.What == DockDo.App ? _slots.Find(s => s.App.Id == at.Id) : null;
            bool onPanel = _pointer is { } q && _panel > 0.3 && OverPanel(q.U, q.V);
            if (at.What is DockDo.Play or DockDo.Song or DockDo.Previous or DockDo.Next or DockDo.MusicPage) over = null;
            var name = over?.App.Id ?? "";
            if (name != _hover) (_hover, _hoverSince) = (name, _time);
            // Once they are out, the next app shows its own at once.
            if (Panelled(over) && !Dropping && _down.What == DockDo.None && !_shut)
            {
                if (_panel > 0.3 || _time - _hoverSince >= HoverWait) { _panelFor = name; _panelLeft = -1; _shown = true; }
                else Until = Math.Min(Until, HoverWait - (_time - _hoverSince) + 0.005);
            }
            else if (!onPanel && _shown)
            {
                if (_panelLeft < 0) _panelLeft = _time;
                double wait = over != null && over.App.Id != _panelFor ? 0.08 : LeaveWait;
                if (_time - _panelLeft >= wait || _shut) _shown = false; else Until = Math.Min(Until, wait - (_time - _panelLeft) + 0.005);
            }
            else if (onPanel) _panelLeft = -1;
            if (over == null && !onPanel) _shut = false;
            var of = _slots.Find(s => s.App.Id == _panelFor);
            if (!Panelled(of)) _shown = false;
            double was = _panel;
            _panel = Straight(_panel, _shown ? 1 : 0, dt / 0.12);
            if (_panel <= 0) { _cards.Clear(); return; }
            if (of == null) return;

            var windows = of.App.Windows.Take(CardsFit).ToArray();
            float room = windows.Length * (CardLong + Between) - Between, half = room / 2;
            float want = Math.Clamp(of.At, 10 + half, Room - 10 - half);
            _panelU = was <= 0 ? want : Toward(_panelU, want, dt, 20);
            if (Math.Abs(_panelU - want) < 0.2) _panelU = want;
            for (int i = 0; i < Math.Max(windows.Length, _cards.Count); i++)
            {
                double place = i * (CardLong + Between) - half + CardLong / 2;
                if (i >= _cards.Count) _cards.Add(new() { In = was <= 0 ? 1 : 0, At = place });
                var c = _cards[i];
                var now = i < windows.Length ? windows[i] : null;
                if (now != null && (c.Now?.Id != now.Id))
                {
                    (c.Was, c.WasApp, c.Mix) = (c.Now, c.App, c.Now == null || Calm ? 1 : 0);
                    c.Over = c.Cross = 0;
                }
                if (now != null) (c.Now, c.App) = (now, of.App);
                c.In = Toward(c.In, now != null ? 1 : 0, dt, 20);
                c.At = i < windows.Length ? Toward(c.At, place, dt, 20) : c.At;
                c.Mix = Straight(c.Mix, 1, dt / 0.16);
                if (c.Mix >= 1) (c.Was, c.WasApp) = (null, null);
                bool here = now != null && at.Window == now.Id;
                (c.Over, c.Cross) = (Toward(c.Over, here ? 1 : 0, dt, 18), Toward(c.Cross, here && at.What == DockDo.CloseWindow ? 1 : 0, dt, 18));
            }
            for (int i = _cards.Count - 1; i >= windows.Length; i--) if (_cards[i].In <= 0.01) _cards.RemoveAt(i);
        }
        bool _shown, _shut;

        /// <summary>Shows them right away, after a click on an app that has several.</summary>
        public void ShowWindows(string id) { (_panelFor, _shown, _shut, _panelLeft, _dirty) = (id, true, false, -1, true); }

        /// <summary>Puts the cards away, after a click.</summary>
        public void Shut() { _shown = false; _shut = true; _dirty = true; }

        SKRect CardBox(Card c)
        {
            float u = (float)(_panelU + c.At), rise = Calm ? 0 : 8 * (float)(1 - Risen);
            return Upright ? Box(u - CardH / 2, u + CardH / 2, CardAt - rise, CardAt - rise + CardW) : Box(u - CardW / 2, u + CardW / 2, CardAt - rise, CardAt - rise + CardH);
        }
        double Risen => 1 - Math.Pow(1 - _panel, 3);
        static SKRect PictureBox(SKRect card) => new(card.Left + 8, card.Top + 34, card.Right - 8, card.Bottom - 8);
        static SKRect Fitted(SKRect room, double aspect)
        {
            if (aspect <= 0) aspect = 1.6;
            float w = room.Width, h = (float)(w / aspect);
            if (h > room.Height) (w, h) = ((float)(room.Height * aspect), room.Height);
            return SKRect.Create(room.MidX - w / 2, room.MidY - h / 2, w, h);
        }

        /// <summary>Where Windows has to put the real windows, behind the holes in the cards.</summary>
        public IEnumerable<(nint Window, SKRect At, double Alpha)> Previews()
        {
            if (_panel <= 0) yield break;
            foreach (var c in _cards)
                if (c.Now is { Live: true } w) yield return (w.Id, Fitted(PictureBox(CardBox(c)), w.Aspect), Risen * c.In * c.Mix);
        }
        /// <summary>The windows that are shown now, so that only those are followed.</summary>
        public IEnumerable<nint> Showing => _cards.Where(c => c.Now != null).Select(c => c.Now!.Id);

        // ---- the song ----

        const float TuneWide = 264, TuneHigh = 112;
        double _tune, _tuneLeft = -1;
        bool _tuneShown;
        /// <summary>The card with the song and its buttons is out.</summary>
        public bool SongOut => _tuneShown;
        public void ShutSong() { _tuneShown = false; _dirty = true; }

        /// <summary>Where the card is: from and to along the edge, and how far out it ends. It begins at CardAt.</summary>
        (float U0, float U1, float V1) TuneAt()
        {
            float along = Upright ? TuneHigh : TuneWide, out_ = Upright ? TuneWide : TuneHigh;
            float u0 = Math.Clamp(_songAt - 6, 8, Math.Max(8, Room - along - 8));
            return (u0, u0 + along, CardAt + out_);
        }
        SKRect TuneBox()
        {
            var (u0, u1, v1) = TuneAt();
            float rise = Calm ? 0 : 8 * (float)Math.Pow(1 - _tune, 3);
            return Box(u0, u1, CardAt - rise, v1 - rise);
        }
        bool OverTune(float u, float v)
        {
            var (u0, u1, v1) = TuneAt();
            // With the way up to it.
            return u > u0 - 6 && u < u1 + 6 && v > Edge + Tall - 2 && v < v1 + 8;
        }
        DockHit InTune(float u, float v)
        {
            var box = TuneBox();
            var (x, y) = Side switch { 1 => (v, u), 2 => (Screen.Width - v, u), _ => (u, Screen.Height - v) };
            if (!box.Contains(x, y)) return default;
            if (y < box.Top + 62) return new(DockDo.MusicPage);
            float from = x - box.MidX;
            return new(from < -30 ? DockDo.Previous : from > 30 ? DockDo.Next : DockDo.Play);
        }

        void SongCard(double dt)
        {
            if (Track == null || Gone) _tuneShown = false;
            if (_tuneShown)
            {
                var on = _pointer is { } p && (OverTune(p.U, p.V) || At(p).What is DockDo.Play or DockDo.Song);
                if (on) _tuneLeft = -1;
                else
                {
                    if (_tuneLeft < 0) _tuneLeft = _time;
                    if (_time - _tuneLeft >= 0.6) _tuneShown = false; else Until = Math.Min(Until, 0.6 - (_time - _tuneLeft) + 0.005);
                }
            }
            _tune = Straight(_tune, _tuneShown ? 1 : 0, dt / 0.14);
        }

        void Tune(SKCanvas g)
        {
            if (_lastTrack is not { } t) return;
            double a = 1 - Math.Pow(1 - _tune, 3);
            var at = TuneBox();
            Plate(g, at, 18, a);
            using (var lit = Ink(White, a * 0.05)) g.DrawRoundRect(at, 18, 18, lit);
            var cover = SKRect.Create(at.Left + 12, at.Top + 12, 42, 42);
            using (var back = Ink(White, a * 0.14)) g.DrawRoundRect(cover, 9, 9, back);
            if (t.Art is { } art)
            {
                using var round = new SKRoundRect(cover, 9);
                using var ink = Ink(White, a);
                float side = Math.Min(art.Width, art.Height);
                g.Save();
                g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                g.DrawImage(art, SKRect.Create((art.Width - side) / 2, (art.Height - side) / 2, side, side), cover, Smoothly, ink);
                g.Restore();
            }
            else Icon(g, "speaker", cover.MidX, cover.MidY, 20, White, 0.8 * a);
            Text.Draw(g, t.Title == "" ? "Playing" : t.Title, at.Left + 64, at.Top + 30, 13, White, a, Semi, at.Width - 76);
            Text.Draw(g, t.Artist, at.Left + 64, at.Top + 47, 11.5f, White, a * Second, room: at.Width - 76);
            float mid = at.Top + 86;
            var p = _pointer is { } q && OverTune(q.U, q.V) ? InTune(q.U, q.V).What : DockDo.None;
            foreach (var (what, dx, can) in new[] { (DockDo.Previous, -62f, t.CanPrevious), (DockDo.Play, 0f, true), (DockDo.Next, 62f, t.CanNext) })
            {
                float x = at.MidX + dx;
                if (p == what && can) using (var lit = Ink(White, 0.14 * a)) g.DrawCircle(x, mid, 18, lit);
                if (what == DockDo.Play)
                {
                    g.Save();
                    g.Translate(x, mid);
                    g.Scale(0.72f);
                    PlayOrPause(g, _hand.Spring("plays card", t.Playing ? 1 : 0, Signs).X, White, a);
                    g.Restore();
                    continue;
                }
                // Two triangles and a bar, pointing where it goes.
                using var ink = Ink(White, a * (can ? 1 : 0.35));
                float way = what == DockDo.Next ? 1 : -1;
                using var sign = new SKPath();
                foreach (float from in new[] { -9f, 0f })
                {
                    sign.MoveTo(x + way * from, mid - 6);
                    sign.LineTo(x + way * (from + 8), mid);
                    sign.LineTo(x + way * from, mid + 6);
                    sign.Close();
                }
                g.DrawPath(sign, ink);
                g.DrawRoundRect(SKRect.Create(x + way * 9 - 1.2f, mid - 6, 2.4f, 12), 1, 1, ink);
            }
        }

        // ---- the name ----

        void Labels(double dt)
        {
            var over = _hover == "" ? null : _slots.Find(s => s.App.Id == _hover);
            bool windows = _panel > 0 && _shown;
            bool named = over != null && !windows && !Dragging && !_shut && (over.Long < 6 || Dropping); // else its name is there already
            if (over != null && named)
            {
                _labelWords = over.Extra is { } x ? DockExtras.Told(x.Kind, Readings) : Dropping ? over.App.Id == DockApp.Bin ? "Move to Recycle Bin" : over.App.Id.StartsWith(':') ? over.App.Name : "Open with " + over.App.Name : over.App.Name;
                (_labelU, _labelV) = (over.At, Edge + Math.Max(Tall + 10, Below + High(over) + 14) + (Swell > 0 ? 5 : 0));
            }
            _label = Toward(_label, named ? 1 : 0, dt, named ? 24 : 20);
            _outLabel = Toward(_outLabel, _dragged != null && _out ? 1 : 0, dt, 20);
        }

        // ---- the pointer ----

        /// <summary>Whether that belongs to the dock: the plate, and the icons that stand out above it.</summary>
        bool Over(float u, float v)
        {
            if (_away >= 0.9 || v <= -2 || v >= Edge + (_near > 0.2 ? Math.Max(Tall, Below + (float)_s * (1 + Most) + 4) : Tall)) return false;
            if (_shape.Bare) return u > _from - 2 && u < _to + 2;
            foreach (var (from, to) in _plates) if (u > from - 2 && u < to + 2) return true;
            return false;
        }
        bool OverPanel(float u, float v)
        {
            if (_cards.Count == 0) return false;
            float half = (float)_cards.Max(c => Math.Abs(c.At)) + CardLong / 2 + 6;
            return Math.Abs(u - _panelU) < half && v > Edge + Tall - 2 && v < CardAt + (Upright ? CardW : CardH) + 8;
        }
        /// <summary>Anything of ours is there, so a click must not go to what is behind.</summary>
        public bool Contains(double x, double y) => Visible && Turned(x, y) is var (u, v) && (Over(u, v) || _panel > 0.3 && OverPanel(u, v) || _tuneShown && OverTune(u, v));

        public DockHit HitTest(double x, double y) => At(Turned(x, y));

        DockHit At((float U, float V) p)
        {
            var (u, v) = p;
            if (_tuneShown && _tune > 0.5 && OverTune(u, v) && InTune(u, v) is { What: not DockDo.None } in_) return in_;
            if (_panel > 0.3 && _shown)
                foreach (var c in _cards)
                {
                    if (c.Now is not { } w || c.In < 0.5) continue;
                    var box = CardBox(c);
                    var (x, y) = Side switch { 1 => (v, u), 2 => (Screen.Width - v, u), _ => (u, Screen.Height - v) };
                    if (!box.Contains(x, y)) continue;
                    return new(x > box.Right - 34 && y < box.Top + 32 ? DockDo.CloseWindow : DockDo.Window, c.App!.Id, w.Id);
                }
            if (!Over(u, v)) return default;
            float half = Near * (float)_s / Large / 2;
            foreach (var s in _slots) if (!s.Leaves && u >= s.At - s.Size / 2 - half && u <= s.At + s.Size / 2 + half + (float)s.Long) return v > Edge + Tall && v > Edge + Below + High(s) + 4 ? default : new(DockDo.App, s.App.Id);
            if (v > Edge + Tall) return default;
            if (!_shape.Status) return default;
            float at = _songAt;
            if (_song > 0.5)
            {
                if (u > at - 7 && u < at + 44) return new(DockDo.Play);
                if (_words > 1 && u >= at + 44 && u < at + 40 + _words + 6) return new(DockDo.Song);
            }
            at = _systemAt;
            if (HasOwn) { if (u > at - 8 && u < at + 22) return new(DockDo.Own); at += OwnLong; }
            if (u >= at - 6 && u < at + SystemLong + 6) return new(DockDo.System);
            at += SystemLong + 14;
            if (u >= at + TimeLong + 6) return new(DockDo.Bell);
            if (u >= at - 7) return new(DockDo.Time);
            return default;
        }

        public void Point(double x, double y)
        {
            var p = Turned(x, y);
            bool near = Over(p.U, p.V);
            _pointer = p;
            if (near || Dragging) _lastU = p.U;
            _dirty = true;
            if (_down.What == DockDo.App && _dragged == null && Math.Abs(p.U - _downAt.U) + Math.Abs(p.V - _downAt.V) > 6 && _slots.Find(s => s.App.Id == _down.Id) is { } held)
            {
                _dragged = held;
                _shown = false;
                (_dragU, _dragV) = p;
            }
            if (_dragged != null) DragOn(p);
        }

        public void Leave() { if (Dragging) return; _pointer = null; _dirty = true; if (_down.What != DockDo.None) _down = default; }

        float _dragU, _dragV;
        void DragOn((float U, float V) p)
        {
            (_dragU, _dragV) = p;
            _out = p.V > Edge + Tall + 56 && _dragged!.App.Pinned;
            var order = _slots.Where(s => s != _dragged).ToList();
            order.Insert(Index(order, _dragged!, p.U), _dragged!);
            Ordered(order);
        }

        /// <summary>A mouse button went down.</summary>
        public DockHit Press(double x, double y)
        {
            Point(x, y);
            _down = HitTest(x, y);
            _downAt = _pointer!.Value;
            return _down;
        }

        /// <summary>It went up again. What was done is returned.</summary>
        public DockHit Release(double x, double y)
        {
            var (down, dragged) = (_down, _dragged);
            Point(x, y);
            (_down, _dragged, _dirty) = (default, null, true);
            if (dragged != null)
            {
                bool gone = _out;
                _out = false;
                (dragged.Off, dragged.OffV) = (Calm ? 0 : _dragU - dragged.Rest, Calm ? 0 : _dragV - (Edge + Below + _s / 2));
                return new(gone ? DockDo.Remove : DockDo.Order, dragged.App.Id);
            }
            if (HitTest(x, y) != down) return default;
            if (down.What == DockDo.Song || down.What == DockDo.Play && _words <= 1 && !_tuneShown) { _tuneShown = !_tuneShown; _tuneLeft = -1; Shut(); return default; }
            return down;
        }
        public void Cancel() { if (_dragged is { } d) { (d.Off, d.OffV) = (_dragU - d.Rest, _dragV - (Edge + Below + _s / 2)); _dragged = null; _out = false; Sync(); } _down = default; _dirty = true; }

        /// <summary>What stays in it, in its order. One that was put between those is among them from then on.</summary>
        public List<string> Order(string moved = "", bool removed = false)
        {
            var ids = _slots.Where(s => !s.Leaves && s.Extra == null).ToList();
            int last = ids.FindLastIndex(s => s.App.Pinned && s.App.Id != moved && s.App.Id != DockApp.Bin), at = ids.FindIndex(s => s.App.Id == moved);
            return [.. ids.Where((s, i) => s.App.Id == moved ? !removed && (s.App.Pinned || at <= last) : s.App.Pinned).Select(s => s.App.Id)];
        }

        // ---- drawing ----

        /// <summary>Where glass can be, without the icons that grow: the bar, its names, and the cards when they're out.</summary>
        public SKRect Resting(bool cards)
        {
            // Where it will be, also while it slides in.
            double away = _away;
            _away = 0;
            var at = Box(_from, _to, 0, cards ? CardAt + (Upright ? CardW : CardH) + 12 : Edge + Tall + 44);
            _away = away;
            return at;
        }

        /// <summary>The part of the screen it needs now.</summary>
        public SKRect Area
        {
            get
            {
                if (!Visible) return SKRect.Empty;
                float top = Edge + Tall + (_near > 0 || _label > 0 ? 80 : 32), from = _from - 40, to = _to + 40;
                if (_slots.Any(s => _time - s.HopAt < s.Hops * HopFor)) top += 12;
                foreach (var s in _slots) if (s.Off != 0 || s.OffV != 0) top = Math.Max(top, Edge + Below + (float)(_s + s.OffV + 20));
                if (_tune > 0) { var (u0, u1, v1) = TuneAt(); from = Math.Min(from, u0 - 40); to = Math.Max(to, u1 + 40); top = Math.Max(top, v1 + 34); }
                if (_panel > 0) foreach (var c in _cards) { from = Math.Min(from, (float)(_panelU + c.At) - CardLong / 2 - 40); to = Math.Max(to, (float)(_panelU + c.At) + CardLong / 2 + 40); top = CardAt + (Upright ? CardW : CardH) + 34; }
                if (_label > 0.01 || _outLabel > 0.01) { float half = Upright ? 20 : 150; from = Math.Min(from, _labelU - half); to = Math.Max(to, _labelU + half); if (Upright) top = Math.Max(top, Edge + Tall + 330); }
                if (_dragged != null || _outLabel > 0.01) (from, to, top) = (Math.Min(from, _dragU - 60), Math.Max(to, _dragU + 60), Math.Max(top, _dragV + 80));
                // In steps, so that its window isn't another size in every frame.
                (from, to, top) = (MathF.Floor(from / 32) * 32, MathF.Ceiling(to / 32) * 32, MathF.Ceiling(top / 32) * 32);
                (from, to) = (Math.Max(0, from), Math.Min(Room, to));
                top = Math.Min(top, Upright ? Screen.Width : Screen.Height);
                return Side switch { 1 => new(0, from, top, to), 2 => new(Screen.Width - top, from, Screen.Width, to), _ => new(from, Screen.Height - top, to, Screen.Height) };
            }
        }

        double Second => Surfaces.SecondLine(Surfaces.Real(Settings.Surface, Behind), Settings.Gradient);

        void Plate(SKCanvas g, SKRect at, float round, double a, bool shade = true, (float From, float To)? of = null)
        {
            using var shape = of is { } bar && !_shape.Whole ? Outline(bar.From, bar.To, round) : new SKPath();
            if (shape.IsEmpty) shape.AddRoundRect(at, round, round);
            if (shade) Surfaces.Shade(g, shape, Surfaces.Real(Settings.Surface, Behind), a);
            // At rest it's painted once and kept. While icons grow its size is another one in every frame, and fewer dots are enough.
            bool moves = Surfaces.IsGlass(Settings.Surface) && (from_ != _from || to_ != _to || _panel is > 0 and < 1 || _away > 0);
            _dirty |= moves; // and once more when it has come to rest
            var box = at;
            box.Offset(-BehindAt.X, -BehindAt.Y);
            Surfaces.Fill(g, shape, new(Settings.Surface, Settings, box, round, round, false, a, Behind, Lights.First, Lights.Second, moves));
        }

        const float Flare = 12; // the curve where it grows out of the edge
        /// <summary>How far its top rises where the pointer is, so that the icon that grows there still lies in it.</summary>
        float Swell => Most <= 0 || Calm || _shape.Whole || _shape.Bare || Surfaces.IsGlass(Surfaces.Real(Settings.Surface, Behind)) ? 0 : (float)_near * Math.Max(11, Below + (float)_s * (1 + Most) + 6 - Tall);

        /// <summary>A bar with its top risen a little where the pointer is, and with feet where it grows out of the edge.</summary>
        SKPath Outline(float from, float to, float round)
        {
            const float K = 0.5523f;
            var p = new SKPath();
            SKPoint At(float u, float v) { var b = Box(u, u, v, v); return new(b.Left, b.Top); }
            void Curve(float u1, float v1, float u2, float v2, float u, float v) => p.CubicTo(At(u1, v1), At(u2, v2), At(u, v));
            // A bar with hardly anything in it, as when its first app is only coming, is narrower than its corners.
            float low = Edge, top = Edge + Tall, r = Math.Max(0, Math.Min(round, (to - from) / 2)), k = r * (1 - K), inner = Math.Max(from + r, to - r);
            if (_shape.Fused)
            {
                float f = Surfaces.IsGlass(Surfaces.Real(Settings.Surface, Behind)) ? 0 : Flare, m = f * (1 - K);
                p.MoveTo(At(from - f, low - 1));
                p.LineTo(At(from - f, low));
                Curve(from - m, low, from, low + m, from, low + f);
            }
            else { p.MoveTo(At(from + r, low)); Curve(from + k, low, from, low + k, from, low + r); }
            // Three icons wide. Near an end the corner there rises with it, so the top never gets a kink.
            float step = (float)_s * (1 + Near / Large), half = 1.7f * step, c = Math.Clamp(_lastU, from + r, inner), rise = 0;
            var near = _slots.Where(s => !s.Leaves && s.At > from && s.At < to).ToList();
            if (Swell is > 0.05f and var most && near.Count > 0)
            {
                c = Math.Clamp(c, near[0].At, Math.Max(near[0].At, near[^1].At));
                rise = most * (float)(1 - Ramp(Math.Abs(_lastU - c), step * 0.4, step * 1.3));
            }
            float Lift(float room) => rise * (float)(1 - Ramp(room, half * 0.55f, half));
            float first = Lift(c - from - r), last = Lift(to - r - c);
            p.LineTo(At(from, top + first - r));
            Curve(from, top + first - k, from + k, top + first, from + r, top + first);
            if (rise > 0.05f)
            {
                float left = Math.Max(from + r, c - half), right = Math.Min(inner, c + half);
                p.LineTo(At(left, top + first));
                Curve(Lerp(left, c, 0.45), top + first, Lerp(left, c, 0.5), top + rise, c, top + rise);
                Curve(Lerp(right, c, 0.5), top + rise, Lerp(right, c, 0.45), top + last, right, top + last);
            }
            p.LineTo(At(to - r, top + last));
            Curve(to - k, top + last, to, top + last - k, to, top + last - r);
            if (_shape.Fused)
            {
                float f = Surfaces.IsGlass(Surfaces.Real(Settings.Surface, Behind)) ? 0 : Flare, m = f * (1 - K);
                p.LineTo(At(to, low + f));
                Curve(to, low + m, to + m, low, to + f, low);
                p.LineTo(At(to + f, low - 1));
            }
            else { p.LineTo(At(to, low + r)); Curve(to, low + k, to - k, low, to - r, low); }
            p.Close();
            return p;
        }

        /// <summary>The canvas is in points of the screen.</summary>
        public void Draw(SKCanvas g)
        {
            if (!Visible) { _still.Forget(); return; }
            // With reduced motion it fades instead of sliding away.
            bool faint = Calm && _away > 0;
            if (faint) { using var part = Ink(White, 1 - _away); g.SaveLayer(part); }
            _still.Draw(g, Area, Calm, All);
            if (faint) g.Restore();
        }
        readonly Fades _still = new();
        /// <summary>Digits and signs that move.</summary>
        readonly Moves _hand = new();

        void All(SKCanvas g)
        {
            _hand.Frame++;
            (_hand.Moving, _hand.Calm) = (false, Calm);
            double shade = Text.Shade;
            Text.Shade = Surfaces.TextShade(Surfaces.Real(Settings.Surface, Behind), Settings.Gradient);
            foreach (var (from, to) in _plates) Plate(g, Box(from, to, Edge, Edge + Tall), Math.Min(_shape.Round, Tall / 2), 1, of: (from, to));
            (from_, to_) = (_from, _to);
            if (_shape.Status) Right(g);
            foreach (var s in _slots) if (s != _dragged) Item(g, s);
            if (_panel > 0) foreach (var c in _cards) DrawCard(g, c);
            if (_tune > 0.01) Tune(g);
            if (_label > 0.01) Label(g, _labelWords, _labelU, _labelV, _label);
            if (_dragged != null)
            {
                if (_dragged.Extra != null) Extra(g, _dragged, _dragU, _dragV, (float)(_s * _dragged.Units), Lerp(1, 0.6, _outLabel));
                else Face(g, _dragged.App, Middle(_dragU, _dragV, (float)_s * 1.1f), Lerp(1, 0.6, _outLabel));
            }
            if (_outLabel > 0.01) Label(g, "Remove", _dragU, _dragV + (float)_s / 2 + 14, _outLabel);
            Text.Shade = shade;
            _dirty |= _hand.Moving;
            if (_hand.Jumped) { _still.Jump(); _hand.Jumped = false; }
        }
        float from_, to_; // as they were in the last picture

        (SKImage? Of, int Dots, SKImage? Small) _cover;

        SKRect Middle(float u, float v, float size) => Box(u - size / 2, u + size / 2, v - size / 2, v + size / 2);

        void Item(SKCanvas g, Slot s)
        {
            float here = (float)(s.In * s.Out), size = s.Size * (Calm ? 1 : Given(0, s.Press)), u = s.At + (float)s.Off, v = Edge + Below + High(s) / 2 + (float)s.OffV + Hopped(s);
            if (here < 0.02) return;
            if (s.Extra != null) { Extra(g, s, u, v, s.Size, here); return; }
            var at = Middle(u, v, size);
            if (_shape.Whole)
            {
                // The one that is used lies on a plate, and the one that is pointed at too.
                double lit = here * (0.13 * s.Active + 0.08 * s.Over);
                float half = (float)_s / 2 + 4;
                if (lit > 0.003) using (var back = Ink(White, lit)) g.DrawRoundRect(Box(u - half, u + half + (float)s.Long, Edge + Tall / 2 - 20, Edge + Tall / 2 + 20), 9, 9, back);
                if (s.Long > 6)
                {
                    var box = Box(u + size / 2, u + size / 2 + (float)s.Long, Edge, Edge + Tall);
                    Text.Draw(g, s.App.Name, box.Left + 9, Base(box.MidY - 8, 16, 12.5f), 12.5f, White, here * Ramp(s.Long / Math.Max(1, LongOf(s)), 0.4, 1) * Lerp(0.82, 1, s.Active), SKFontStyleWeight.Medium, (float)s.Long - 13);
                }
            }
            if (_shape.Bare)
            {
                // Without a bar behind it, it stands on a shadow of its own.
                using var under = new SKPaint { Shader = SKShader.CreateRadialGradient(new(0, 0), 1, [SKColors.Black.WithAlpha((byte)(120 * here)), SKColors.Black.WithAlpha(0)], SKShaderTileMode.Clamp) };
                g.Save();
                g.Translate(at.MidX, at.MidY + size * 0.12f);
                g.Scale(size * 0.72f);
                g.DrawCircle(0, 0, 1, under);
                g.Restore();
            }
            if (Calm && !_shape.Whole && _hover == s.App.Id) using (var plate = Ink(White, 0.14)) g.DrawRoundRect(SKRect.Inflate(at, 4, 4), 15, 15, plate);
            if (s.Glow > 0.01)
            {
                using var glow = Ink(Orange, 0.75 * s.Glow);
                glow.Shader = SKShader.CreateRadialGradient(new(at.MidX, at.MidY), size * 0.78f, [Orange.WithAlpha((byte)(210 * s.Glow)), Orange.WithAlpha(0)], [0.45f, 1], SKShaderTileMode.Clamp);
                g.DrawCircle(at.MidX, at.MidY, size * 0.78f, glow);
            }
            Face(g, s.App, at, here);
            if (s.Press > 0.01)
            {
                // It darkens where it is, and not in the square around it.
                using var dark = new SKPaint { ColorFilter = SKColorFilter.CreateBlendMode(SKColors.Black, SKBlendMode.SrcIn), Color = White.WithAlpha((byte)(70 * s.Press)) };
                Face(g, s.App, at, 1, dark);
            }
            if (s.Open > 0.01)
            {
                // A short dash while it's open, longer for the one that is being used.
                float wide = Lerp(3.5, 8, s.Active);
                float low = _shape.Bare ? Edge - 4 : _shape.Whole ? 2.5f : Edge + Math.Max(2.5f, Below / 2 - 2), high = 3;
                var dot = Box(u - wide, u + wide, low, low + high);
                using var ink = Ink(Mix(White, Orange, s.Glow), s.Open * here * Lerp(0.8, 1, s.Active));
                g.DrawRoundRect(dot, 2, 2, ink);
            }
        }

        static readonly SKSamplingOptions Smoothly = new(SKFilterMode.Linear, SKMipmapMode.Linear);

        static readonly Dictionary<(object, int), SKImage> Baked = [];

        /// <summary>An icon in the size it is needed on this screen. Making a large one small well takes too long to do it in every frame.</summary>
        SKImage Bake(DockApp app, int side)
        {
            var key = (app.Icon ?? (object)(app.Id + (app.Id == DockApp.Bin && BinFull ? "+" : "")), side);
            if (Baked.TryGetValue(key, out var made)) return made;
            if (Baked.Count > 160) { foreach (var old in Baked.Values) old.Dispose(); Baked.Clear(); }
            using var paper = SKSurface.Create(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul));
            paper.Canvas.Clear(SKColors.Black.WithAlpha(0));
            if (app.Icon is { } picture) paper.Canvas.DrawImage(picture, SKRect.Create(side, side), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            else Ours(paper.Canvas, app.Id, SKRect.Create(side, side));
            return Baked[key] = paper.Snapshot();
        }

        void Face(SKCanvas g, DockApp app, SKRect at, double a, SKPaint? how = null)
        {
            float k = Math.Max(0.2f, g.TotalMatrix.ScaleX), dots = at.Width * k;
            using var ink = how == null ? new SKPaint { Color = White.WithAlpha((byte)(255 * a)) } : null;
            // At rest dot for dot. While it moves or grows, from the largest it can be.
            if (_near <= 0 && !Dragging || at.Width < 24)
            {
                int side = Math.Max(1, (int)Math.Round(dots));
                var m = g.TotalMatrix;
                float x = (MathF.Round(at.Left * k + m.TransX) - m.TransX) / k, y = (MathF.Round(at.Top * k + m.TransY) - m.TransY) / k;
                g.DrawImage(Bake(app, side), SKRect.Create(x, y, side / k, side / k), new SKSamplingOptions(SKFilterMode.Linear), how ?? ink);
                return;
            }
            g.DrawImage(Bake(app, (int)Math.Ceiling(_s * (1 + Most) * k / 8) * 8), at, new SKSamplingOptions(SKFilterMode.Linear), how ?? ink);
        }

        /// <summary>The start button, the search and the bin.</summary>
        void Ours(SKCanvas g, string id, SKRect at)
        {
            var (icon, top, low) = id switch
            {
                DockApp.Start => ("app", new SKColor(0x6F, 0x7C, 0xFF), new SKColor(0x3C, 0x46, 0xD8)),
                DockApp.Search => ("find", new SKColor(0x8F, 0xB4, 0xFF), new SKColor(0x3A, 0x62, 0xEA)),
                DockApp.Bin => ("bin", new SKColor(0xA9, 0xAE, 0xBA), new SKColor(0x63, 0x68, 0x75)),
                _ => ("app", new SKColor(0x55, 0x56, 0x5F), new SKColor(0x1E, 0x1F, 0x25))
            };
            float r = at.Width * 0.26f, thin = at.Width * 0.018f;
            using (var fill = Ink(White, 1)) { fill.Shader = Strand.Along(new(0, at.Top), new(0, at.Bottom), [top, low]); g.DrawRoundRect(at, r, r, fill); }
            using (var light = Line(White, 1, thin)) { light.Shader = Strand.Along(new(0, at.Top), new(0, at.Top + r), [White.WithAlpha(120), White.WithAlpha(0)]); g.DrawRoundRect(SKRect.Inflate(at, -thin / 2, -thin / 2), r, r, light); }
            if (id == DockApp.Start)
            {
                // Four solid panes: the thin outlines looked broken at this size.
                float pane = at.Width * 0.23f, gap = at.Width * 0.055f;
                using var ink = Ink(White, 1);
                foreach (int x in new[] { -1, 1 })
                    foreach (int y in new[] { -1, 1 })
                        g.DrawRoundRect(SKRect.Create(at.MidX + (x < 0 ? -pane - gap / 2 : gap / 2), at.MidY + (y < 0 ? -pane - gap / 2 : gap / 2), pane, pane), pane * 0.18f, pane * 0.18f, ink);
            }
            else Icon(g, icon, at.MidX, at.MidY, at.Width * 0.54f, White, 1);
            if (id == DockApp.Bin && BinFull) using (var full = Ink(White, 0.55)) g.DrawRect(new SKRect(at.MidX - at.Width * 0.09f, at.MidY - at.Width * 0.01f, at.MidX + at.Width * 0.09f, at.MidY + at.Width * 0.145f), full);
        }

        void Label(SKCanvas g, string words, float u, float v, double a)
        {
            float w = Math.Min(Wide(words, 12, Semi), 230) + 22;
            SKRect at;
            if (Upright) { var c = Box(u - 13, u + 13, v, v + w); at = c; }
            else { u = Math.Clamp(u, w / 2 + 8, Room - w / 2 - 8); at = Box(u - w / 2, u + w / 2, v, v + 26); }
            Plate(g, at, 12, a, false);
            Text.Draw(g, words, at.Left + 11, at.MidY + 4.4f, 12, White, a, Semi, 231);
        }

        void Rule(SKCanvas g, float u, double a)
        {
            using var line = Ink(White, 0.22 * a);
            g.DrawRect(Box(u + 14, u + 15, Edge + Tall / 2 - 20, Edge + Tall / 2 + 20), line);
        }

        void Right(SKCanvas g)
        {
            float at = _songAt, mid = Edge + Tall / 2; // the middle of the icons at rest
            if (_song > 0.01 && _lastTrack is { } t)
            {
                if (!_shape.Apart) Rule(g, at - 29, _songIn);
                var cover = Middle(at + 20, mid, Math.Min(40, Tall - 14) * Lerp(0.9, 1, _songIn));
                using (var round = new SKRoundRect(cover, 10))
                {
                    g.Save();
                    g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                    if (t.Art is { } art)
                    {
                        int dots = Math.Max(1, (int)MathF.Round(40 * g.TotalMatrix.ScaleX));
                        if (_cover.Of != art || _cover.Dots != dots)
                        {
                            float side = Math.Min(art.Width, art.Height);
                            using var paper = SKSurface.Create(new SKImageInfo(dots, dots, SKColorType.Bgra8888, SKAlphaType.Premul));
                            paper.Canvas.DrawImage(art, SKRect.Create((art.Width - side) / 2, (art.Height - side) / 2, side, side), SKRect.Create(dots, dots), Smoothly);
                            _cover.Small?.Dispose();
                            _cover = (art, dots, paper.Snapshot());
                        }
                        using var ink = Ink(White, _songIn);
                        g.DrawImage(_cover.Small!, cover, new SKSamplingOptions(SKFilterMode.Linear), ink);
                    }
                    else { using var none = Ink(White, 0.14 * _songIn); g.DrawRect(cover, none); Icon(g, "speaker", cover.MidX, cover.MidY, 20, White, 0.8 * _songIn * (1 - _coverOver)); }
                    if (_coverOver > 0.01)
                    {
                        using (var dark = Ink(SKColors.Black, 0.5 * _coverOver)) g.DrawRect(cover, dark);
                        g.Translate(cover.MidX, cover.MidY);
                        g.Scale(0.6f);
                        PlayOrPause(g, _hand.Spring("plays", t.Playing ? 1 : 0, Signs).X, White, _coverOver * _songIn);
                    }
                    g.Restore();
                }
                at += 40;
                if (_words > 1)
                {
                    float room = (float)_words - 10;
                    var box = Box(at, at + (float)_words, Edge, Edge + Tall);
                    Lit(g, at + 3, at + (float)_words + 7, _songOver);
                    Text.Draw(g, t.Title == "" ? "Playing" : t.Title, box.Left + 10, Row(mid, 17, 13, -1), 13, White, _wordsIn, Semi, room + 1);
                    Text.Draw(g, t.Artist, box.Left + 10, Row(mid, 15, 11.5f, 1), 11.5f, White, _wordsIn * Second, room: room + 1);
                    at += (float)_words;
                }
            }
            at = _systemAt;
            if (!_shape.Apart) Rule(g, at - 29, 1); else if (_shape.Named || _shape.Left) Rule(g, at - 29, _songIn);
            if (HasOwn)
            {
                Lit(g, at - 6, at + 24, _ownOver);
                var c = Middle(at + 9, mid, 18);
                g.Save();
                g.RotateDegrees(Side switch { 1 => 90, 2 => -90, _ => 0 }, c.MidX, c.MidY);
                Icon(g, "own", c.MidX, c.MidY, 18, White, 1);
                g.Restore();
                at += OwnLong;
            }
            Lit(g, at - 7, at + SystemLong + 7, _systemOver);
            float step = Upright ? 28 : 30, u = at + 9;
            void One(Action<SKRect> draw) { draw(Middle(u, mid, 18)); u += step; }
            One(r => Icon(g, Net == "" ? "wifi" : Net, r.MidX, r.MidY, 18, White, Online ? 1 : 0.4));
            One(r => _hand.Morph(g, "volume", Volume.Muted || Volume.Level < 0.005 ? "muted" : "speaker", r.MidX, r.MidY, 18, White, 1));
            if (HasPower) One(r => Battery(g, r));
            at += SystemLong + 14;
            Lit(g, at - 7, at + TimeLong + 7, _timeOver);
            var day = Day(Clock, CultureInfo.CurrentCulture);
            var where = Box(at, at + TimeLong, Edge, Edge + Tall);
            float x1 = Upright ? where.MidX - Wide(Time, 13, Semi) / 2 : where.Right - Wide(Time, 13, Semi), x2 = Upright ? where.MidX - Wide(day, 11.5f, SKFontStyleWeight.Normal) / 2 : where.Right - Wide(day, 11.5f, SKFontStyleWeight.Normal);
            float y1 = Upright ? where.Top + 14 : Row(mid, 17, 13, -1), y2 = Upright ? where.Top + 30 : Row(mid, 15, 11.5f, 1);
            _hand.Roll(g, "clock", Time, x1, y1, 13, White, 1, Semi, way: 1);
            Text.Draw(g, day, x2, y2, 11.5f, White, Second);
            at += TimeLong + 14;
            Lit(g, at - 7, at + 25, _bellOver);
            var bell = Middle(at + 9, mid, 18);
            Icon(g, "dock bell", bell.MidX, bell.MidY, 18, White, 1);
        }

        /// <summary>The baseline of the first or the second of two lines that are in the middle together.</summary>
        float Row(float mid, float line, float size, int which)
        {
            float y = Box(0, 1, mid, mid).Top - 16;
            return Base(which < 0 ? y : y + 17, line, size);
        }

        void Lit(SKCanvas g, float u0, float u1, double a)
        {
            if (a < 0.01) return;
            using var back = Ink(White, 0.1 * a);
            { float half = Math.Min(22, Tall / 2 - 4); g.DrawRoundRect(Box(u0, u1, Edge + Tall / 2 - half, Edge + Tall / 2 + half), 13, 13, back); }
        }

        void Battery(SKCanvas g, SKRect r)
        {
            if (Power.Percent is not { } p) return;
            var body = SKRect.Create(r.Left - 1, r.MidY - 5, 17, 10);
            bool low = p <= 20 && !Power.PluggedIn;
            using (var line = Line(White, 0.9, 1.3)) { g.DrawRoundRect(body, 3, 3, line); g.DrawLine(body.Right + 2.2f, r.MidY - 1.6f, body.Right + 2.2f, r.MidY + 1.6f, line); }
            using var fill = Ink(low ? Red : Power.PluggedIn ? new SKColor(0x46, 0xE0, 0x7A) : White, 1);
            g.DrawRoundRect(SKRect.Create(body.Left + 2.2f, body.Top + 2.2f, Math.Max(1.5f, 12.6f * Math.Clamp(p, 0, 100) / 100), 5.6f), 1.4f, 1.4f, fill);
        }

        void DrawCard(SKCanvas g, Card c)
        {
            double a = Risen * c.In;
            if (a < 0.01 || c.Now is not { } now) return;
            var at = CardBox(c);
            Plate(g, at, 18, a);
            using (var lit = Ink(White, a * (0.05 + 0.07 * c.Over))) g.DrawRoundRect(at, 18, 18, lit);
            if (c.Was is { } was) Content(g, at, was, c.WasApp!, a * (1 - Ramp(c.Mix, 0, 0.5)), c, false);
            Content(g, at, now, c.App!, a * (c.Was == null ? 1 : Ramp(c.Mix, 0.3, 1)), c, true);
        }

        void Content(SKCanvas g, SKRect at, DockWindow w, DockApp app, double a, Card c, bool current)
        {
            if (a < 0.01) return;
            Face(g, app, SKRect.Create(at.Left + 11, at.Top + 9, 17, 17), a);
            Text.Draw(g, w.Title == "" ? app.Name : w.Title, at.Left + 35, at.Top + 22, 12, White, a, Semi, at.Width - 35 - Lerp(12, 34, c.Over));
            if (current && c.Over > 0.01)
            {
                using (var back = Ink(White, a * c.Over * (0.1 + 0.14 * c.Cross))) g.DrawCircle(at.Right - 19, at.Top + 17.5f, 10, back);
                Icon(g, "x", at.Right - 19, at.Top + 17.5f, 13, White, a * c.Over);
            }
            var room = PictureBox(at);
            if (w.Live || w.Picture != null)
            {
                using var round = new SKRoundRect(Fitted(room, w.Aspect), 8);
                if (w.Picture is { } picture)
                {
                    g.Save();
                    g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                    using var ink = Ink(White, a);
                    g.DrawImage(picture, round.Rect, Smoothly, ink);
                    g.Restore();
                }
                // Hardly anything stays, so that Windows shows the window through it and clicks still arrive here.
                else { using var hole = new SKPaint { BlendMode = SKBlendMode.DstOut, Color = SKColors.Black.WithAlpha((byte)(254 * a)), IsAntialias = true }; g.DrawRoundRect(round, hole); }
                return;
            }
            using (var back = Ink(White, a * 0.07)) g.DrawRoundRect(room, 10, 10, back);
            Face(g, app, SKRect.Create(room.MidX - 22, room.MidY - 22, 44, 44), a * 0.9);
        }

        // ---- for the tests ----

        public IEnumerable<(string Id, float At, float Size)> Places => _slots.Where(s => !s.Leaves).Select(s => (s.App.Id, s.At, s.Size));
        public (float From, float To) Ends => (_from, _to);
        public float IconSize => (float)_s;
        /// <summary>The middle of an icon on the screen.</summary>
        public SKPoint Where(string id) { var s = _slots.First(x => x.App.Id == id); var b = Middle(s.At, Edge + Below + High(s) / 2, High(s)); return new(b.MidX, b.MidY); }
        public SKRect? CardOf(nint window) => _cards.Find(c => c.Now?.Id == window) is { } c ? CardBox(c) : null;
    }
}
