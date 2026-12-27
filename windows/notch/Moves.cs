using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The small movements that everything shares: what a press does, the pill that glides, digits that roll, signs that turn
/// into each other, and pages that come from the side they lie on. All of them are springs, so a change halfway goes on
/// from where they are, with the speed they have. Nothing here moves once it has arrived.
/// </summary>
public sealed partial class NotchView
{
    // ---- springs that belong to a name ----

    /// <summary>How stiff and how damped. A press, back from it, a pill, digits, signs and pages.</summary>
    internal static readonly (double K, double C) Down = (3600, 120), Back = (484, 33), Pilled = (576, 43.2), Rolling = (784, 56), Signs = (1024, 64), Paging = (900, 60);
    /// <summary>How long a press shows at least, so that a quick click can be seen as well.</summary>
    internal const double LeastPress = 0.08;
    /// <summary>With reduced motion, everything is a fade this long.</summary>
    public const double CalmFade = 0.12;

    readonly Moves _moves = new();
    /// <summary>The moves at this moment of the notch.</summary>
    Moves Now_ { get { (_moves.Time, _moves.Frame, _moves.Calm) = (_moved, _frame, Calm); return _moves; } }
    void After() { if (_moves.Jumped) _still.Jump(); _fading |= _moves.Moving || _moves.Jumped; (_moves.Moving, _moves.Jumped) = (false, false); }
    Spring Spring(string key, double to, (double K, double C) how, double near = 0.002) { var s = Now_.Spring(key, to, how, near); After(); return s; }
    void Roll(SKCanvas g, string which, string text, float x, float baseline, float size, SKColor colour, double alpha, SKFontStyleWeight weight, int family = -1, int way = 0, bool direct = false) { Now_.Roll(g, which, text, x, baseline, size, colour, alpha, weight, family, way, direct); After(); }
    void Morph(SKCanvas g, string which, string icon, float cx, float cy, float size, SKColor colour, double alpha) { Now_.Morph(g, which, icon, cx, cy, size, colour, alpha); After(); }

    // ---- a press ----

    /// <summary>How large a button is: a little more under the pointer, 96% while it's held, and 98% for a tile, which has more to show for it.</summary>
    static float Given(double hover, double press, bool tile = false) => Lerp(1 + hover, tile ? 0.98 : 0.96, press);
    static bool IsTile(SKRect at) => at.Width > 160 || at.Height > 80;

    // ---- the pill that shows what is chosen ----

    /// <summary>How much longer it is on its way. A step from one place to the next reaches about nine places a second.</summary>
    static float Longer(double speed) => 0.12f * (float)Math.Min(1, Math.Abs(speed) / 9);
    /// <summary>A pill, longer by how fast it goes. It never leaves the rail it glides in.</summary>
    static SKRect Longer(SKRect pill, double speed, float from, float to)
    {
        float more = pill.Width * Longer(speed) / 2;
        return new(Math.Max(Math.Min(from, pill.Left), pill.Left - more), pill.Top, Math.Min(Math.Max(to, pill.Right), pill.Right + more), pill.Bottom);
    }
    /// <summary>How much of the pill is on a place.</summary>
    static double Upon(double at, double place) => Math.Clamp(1 - Math.Abs(at - place), 0, 1);

    // ---- digits ----

    static string Bones(string text) => string.Concat(text.Where(c => !char.IsAsciiDigit(c)));

    /// <summary>A line that can change. When only its digits do, those roll. Anything else changes like Turn does.</summary>
    /// <param name="x">Where it begins, for a text.</param>
    void Word(SKCanvas g, string which, string text, double alpha, SKRect area, Func<string, float> x, float baseline, float size, SKColor colour, double dim = 1, SKFontStyleWeight weight = SKFontStyleWeight.Normal, float room = 0)
    {
        if (_turns.TryGetValue(which, out var t) && t.In >= 1 && t.Now != text && Bones(t.Now) == Bones(text)) t.Now = text;
        if (t != null && t.In >= 1 && t.Now == text && text.Any(char.IsAsciiDigit) && (room <= 0 || Text.Width(text, size, weight) <= room)) Roll(g, which, text, x(text), baseline, size, colour, alpha * dim, weight);
        else Turn(g, which, text, alpha, area, (words, k) => Text.Draw(g, words, x(words), baseline, size, colour, k * dim, weight, room));
    }

    // ---- signs that turn into each other ----

    /// <summary>Signs made of the same strokes. Any other two cross-fade.</summary>
    static readonly string[][] Alike = [["speaker", "muted"], ["mic", "micoff"], ["headphones", "deaf"], ["lock", "unlock"], ["plus", "x"], ["repeat", "repeat1"], ["back", "on", "fold"]];
    /// <summary>The same sign cut where the other one has its gaps, so every stroke has one to turn into.</summary>
    static readonly Dictionary<string, string> Cut = new()
    {
        ["mic"] = "M9.2 9 L9.2 6.3 A2.8 2.8 0 0 1 14.8 6.3 L14.8 10.6 M9.2 9 L9.2 11 A2.8 2.8 0 0 0 14.8 11 L14.8 10.6 M6 11 A6 6 0 0 0 15.4 15.9 M15.4 15.9 A6 6 0 0 0 18 11 M12 17 L12 20.5",
        ["headphones"] = "M4.5 15 L4.5 12.5 A7.5 7.5 0 0 1 7 6.9 M7 6.9 A7.5 7.5 0 0 1 19.5 12.5 L19.5 15 M4.5 14 L7.5 14 L7.5 20 L4.5 20 Z M16.5 16.5 L16.5 20 L19.5 20 L19.5 14 L16.5 14 L16.5 16.5",
    };
    static readonly Dictionary<string, (int From, string Name)> Kin = Alike.SelectMany((all, i) => all.Select(name => (name, i))).ToDictionary(x => x.name, x => (x.i, Alike[x.i][0]));
    static string FamilyOf(string icon) => Kin.TryGetValue(icon, out var k) ? k.Name : icon;

    const int Beads = 40;
    static readonly Dictionary<string, SKPoint[][]> Strings = [];
    /// <summary>The strokes of a sign, each as the same number of points.</summary>
    static SKPoint[][] Strung(string icon)
    {
        if (Strings.TryGetValue(icon, out var made)) return made;
        var own = Pieces(icon);
        if (Kin.TryGetValue(icon, out var kin))
        {
            // A stroke that only another one has starts from a point of it.
            foreach (var other in Alike[kin.From].Where(o => o != icon).Select(Pieces))
                for (int i = own.Count; i < other.Count; i++) own.Add([.. Enumerable.Repeat(other[i][0], Beads)]);
        }
        return Strings[icon] = [.. own];

        static List<SKPoint[]> Pieces(string icon)
        {
            var all = new List<SKPoint[]>();
            using var path = SKPath.ParseSvgPathData(Cut.GetValueOrDefault(icon) ?? (Icons.TryGetValue(icon, out var known) ? known.Data : Glyphs[icon]))!;
            using var along = new SKPathMeasure(path);
            do
            {
                if (along.Length < 0.01f) continue;
                all.Add([.. Enumerable.Range(0, Beads).Select(i => along.GetPosition(along.Length * i / (Beads - 1)))]);
            }
            while (along.NextContour());
            return all;
        }
    }

    static void Drawn_(SKCanvas g, string name, float cx, float cy, float size, SKColor colour, double alpha)
    {
        if (Icons.ContainsKey(name)) Icon(g, name, cx, cy, size, colour, alpha); else Glyph(g, name, cx, cy, size, colour, alpha);
    }

    /// <summary>The triangle opens into two bars, and closes again.</summary>
    /// <param name="playing">0 is the triangle, 1 the bars. The middle is at (0, 0) and it's 24 points high.</param>
    internal static void PlayOrPause(SKCanvas g, double playing, SKColor colour, double alpha)
    {
        float k = (float)Math.Clamp(playing, 0, 1);
        using var both = new SKPath();
        void Half(ReadOnlySpan<SKPoint> play, ReadOnlySpan<SKPoint> pause)
        {
            Span<SKPoint> at = stackalloc SKPoint[4];
            for (int i = 0; i < 4; i++) at[i] = new(play[i].X + (pause[i].X - play[i].X) * k, play[i].Y + (pause[i].Y - play[i].Y) * k);
            both.AddPoly(at.ToArray(), true);
        }
        Half([new(-6.4f, -10), new(1.6f, -5), new(1.6f, 5), new(-6.4f, 10)], [new(-8.8f, -10.8f), new(-3.8f, -10.8f), new(-3.8f, 10.8f), new(-8.8f, 10.8f)]);
        Half([new(1.6f, -5), new(9.6f, 0), new(9.6f, 0), new(1.6f, 5)], [new(3.8f, -10.8f), new(8.8f, -10.8f), new(8.8f, 10.8f), new(3.8f, 10.8f)]);
        using var ink = Line(colour, alpha, 2.4);
        ink.Style = SKPaintStyle.StrokeAndFill;
        g.DrawPath(both, ink);
    }

    /// <summary>Whether something plays, for the sign above. Every place that shows it goes at the same speed.</summary>
    double Plays(string which, bool playing) => Spring("plays " + which, playing ? 1 : 0, Signs).X;

    /// <summary>
    /// What moves by its name: springs, digits and signs. Whoever draws has one of these and tells it the time. What wasn't drawn just before
    /// is where it should be at once.
    /// </summary>
    internal sealed class Moves
    {
        /// <summary>How long things have been moving altogether, and which picture this is.</summary>
        public double Time;
        public int Frame;
        public bool Calm;
        /// <summary>Whether something isn't there yet, and whether something changed at once, with reduced motion.</summary>
        public bool Moving, Jumped;

        sealed class Sprung { public Spring S; public double At; public int Frame = -9; }
        readonly Dictionary<string, Sprung> _sprung = [];

        /// <summary>Like Ease, but with a spring, so it keeps its speed. One that wasn't drawn just before is there at once.</summary>
        public Spring Spring(string key, double to, (double K, double C) how, double near = 0.002)
        {
            if (!_sprung.TryGetValue(key, out var s))
            {
                if (_sprung.Count > 200) foreach (var old in _sprung.Where(p => p.Value.Frame < Frame - 1).Select(p => p.Key).ToArray()) _sprung.Remove(old);
                _sprung[key] = s = new();
            }
            if (s.Frame < Frame - 1) s.S = new(to);
            else if (!s.S.Still(to))
            {
                if (Calm) { s.S = new(to); Jumped = true; }
                else { s.S.Step(to, Math.Max(0, Time - s.At), how.K, how.C, near); Moving |= !s.S.Still(to); }
            }
            (s.At, s.Frame) = (Time, Frame);
            return s.S;
        }

        /// <summary>One place of a number: a strip with the digits it showed, and where it is on it.</summary>
        sealed class Reel
        {
            public readonly Dictionary<int, char> Strip = [];
            public int To;
            public Spring S, Beside;
            public double Wait;
            public float X;
            public char Now => Strip[To];
            public bool Still => S.Still(To) && Beside.Still(0);
            /// <summary>Goes to the next digit. What can be seen of the strip right now stays as it is.</summary>
            public void Turn(char to, int way, double wait)
            {
                int at = To + way;
                while (Math.Abs(S.X - at) < 1 && Strip.TryGetValue(at, out char there) && there != to) at += way;
                if (S.Still(To)) Wait = wait;
                Strip[To = at] = to;
            }
        }
        sealed class Rolled { public string Now = ""; public readonly List<Reel> Reels = []; public double At; public int Frame = -9; public bool Still = true; }
        readonly Dictionary<string, Rolled> _rolls = [];

        /// <summary>What a number is worth, for whether it grew. "9:59" comes before "10:00", and "-3°" before "2°".</summary>
        static double Worth(string text)
        {
            double all = 0;
            foreach (char c in text) if (char.IsAsciiDigit(c)) all = all * 10 + (c - '0');
            return text.StartsWith('-') || text.StartsWith('\u2212') ? -all : all;
        }

        /// <summary>
        /// A number of which some digits change. Each of those rolls one line, upwards when it grew and downwards when it shrank, one just
        /// after the other from the right. The others stay as they are.
        /// </summary>
        /// <param name="way">1 for what can only grow, such as the time, also when it starts again at 0.</param>
        /// <param name="direct">It's being dragged, so it follows at once.</param>
        public void Roll(SKCanvas g, string which, string text, float x, float baseline, float size, SKColor colour, double alpha, SKFontStyleWeight weight, int family = -1, int way = 0, bool direct = false)
        {
            if (!_rolls.TryGetValue(which, out var r))
            {
                if (_rolls.Count > 80) foreach (var old in _rolls.Where(p => p.Value.Frame < Frame - 1).Select(p => p.Key).ToArray()) _rolls.Remove(old);
                _rolls[which] = r = new();
            }
            bool fresh = r.Frame < Frame - 1 || Calm || direct || alpha < 0.05;
            double dt = Math.Max(0, Time - r.At);
            (r.At, r.Frame) = (Time, Frame);
            if (fresh && (r.Now != text || !r.Still)) { r.Now = text; r.Reels.Clear(); r.Still = true; }
            if (r.Now == text && r.Still) { Text.Draw(g, text, x, baseline, size, colour, alpha, weight, family: family); return; }

            var letters = Text.Letters(text, size, weight, family);
            if (r.Now != text)
            {
                int up = way != 0 ? way : Worth(text) >= Worth(r.Now) ? 1 : -1, late = 0;
                // Places are counted from the right, where the ones are.
                if (r.Reels.Count == 0) foreach (var l in Text.Letters(r.Now, size, weight, family)) r.Reels.Insert(0, Fresh(r.Now[l.Of], l.X));
                for (int i = 0; i < Math.Max(text.Length, r.Reels.Count); i++)
                {
                    char to = i < text.Length ? text[^(i + 1)] : ' ';
                    if (i >= r.Reels.Count) r.Reels.Add(Fresh(' ', float.NaN));
                    var w = r.Reels[i];
                    if (w.Now != to) w.Turn(to, up, 0.015 * late++);
                }
                r.Now = text;
            }
            r.Still = true;
            float line = size * 0.92f;
            for (int i = 0; i < r.Reels.Count; i++)
            {
                var w = r.Reels[i];
                var here = letters.Find(l => l.Of == text.Length - 1 - i);
                if (i < text.Length && here.Face != null)
                {
                    // With another digit in front the whole number needs another place. It glides there.
                    if (!float.IsNaN(w.X) && Math.Abs(w.X - here.X) > 0.05f) w.Beside.X += w.X - here.X;
                    w.X = here.X;
                }
                if (float.IsNaN(w.X)) w.X = 0;
                w.Beside.Step(0, dt, Rolling.K, Rolling.C, 0.05);
                double left = Math.Max(0, dt - w.Wait);
                w.Wait = Math.Max(0, w.Wait - dt);
                w.S.Step(w.To, left, Rolling.K, Rolling.C, 0.02);
                r.Still &= w.Still;
                for (int s = (int)Math.Floor(w.S.X); s <= (int)Math.Floor(w.S.X) + 1; s++)
                {
                    double off = s - w.S.X, seen = 1 - Math.Abs(off);
                    if (seen < 0.01 || !w.Strip.TryGetValue(s, out char c) || c == ' ') continue;
                    var l = c == text.ElementAtOrDefault(text.Length - 1 - i) && here.Face != null ? here : Text.Letters(c.ToString(), size, weight, family).FirstOrDefault();
                    if (l.Face != null) Text.Draw(g, l with { X = 0 }, x + w.X + (float)w.Beside.X, baseline + line * (float)off, colour, alpha * Math.Min(1, seen * 1.15));
                }
            }
            if (r.Still) { while (r.Reels.Count > text.Length) r.Reels.RemoveAt(r.Reels.Count - 1); r.Reels.Clear(); }
            Moving = true;

            static Reel Fresh(char c, float at) { var w = new Reel { X = at, S = new(0), Beside = new(0) }; w.Strip[0] = c; return w; }
        }

        sealed class Sign_ { public string Icon = ""; public Spring In; public SKPoint[][]? At; public SKPoint[][]? Speed; }
        sealed class Signed { public string Now = ""; public readonly Dictionary<string, Sign_> All = []; public double At; public int Frame = -9; }
        readonly Dictionary<string, Signed> _signed = [];

        /// <summary>A sign that can change. Where the strokes fit they move over, and otherwise the old one shrinks away while the new one grows.</summary>
        public void Morph(SKCanvas g, string which, string icon, float cx, float cy, float size, SKColor colour, double alpha)
        {
            if (!_signed.TryGetValue(which, out var s)) _signed[which] = s = new();
            double dt = Math.Max(0, Time - s.At);
            bool there = s.Frame >= Frame - 1 && alpha > 0.05;
            (s.At, s.Frame) = (Time, Frame);
            var family = FamilyOf(icon);
            if (s.Now != icon)
            {
                if (!there || Calm || s.Now == "") { if (there && Calm && s.Now != "") Jumped = true; s.All.Clear(); s.All[family] = new() { Icon = icon, In = new(1) }; }
                else
                {
                    if (!s.All.TryGetValue(family, out var one)) s.All[family] = one = new() { Icon = icon };
                    if (one.Icon != icon)
                    {
                        one.At ??= [.. Strung(one.Icon).Select(p => p.ToArray())];
                        one.Speed ??= [.. one.At.Select(p => new SKPoint[p.Length])];
                        one.Icon = icon;
                    }
                }
                s.Now = icon;
            }
            if (s.All.Count == 1 && s.All.TryGetValue(family, out var only) && only.At == null && only.In.Still(1)) { Drawn_(g, icon, cx, cy, size, colour, alpha); return; }
            foreach (var (name, one) in s.All.ToArray())
            {
                double to = name == family ? 1 : 0;
                one.In.Step(to, dt, Signs.K, Signs.C, 0.01);
                if (to == 0 && one.In.Still(0)) { s.All.Remove(name); continue; }
                float seen = (float)Math.Clamp(one.In.X, 0, 1), large = size * Lerp(0.8, 1, seen);
                if (one.At == null) { Drawn_(g, one.Icon, cx, cy, large, colour, alpha * seen); continue; }
                var goal = Strung(one.Icon);
                bool rests = true;
                g.Save();
                g.Translate(cx, cy); g.Scale(large / 24); g.Translate(-12, -12);
                using var ink = Line(colour, alpha * seen, Icons.ContainsKey(one.Icon) ? 1.75 : 2.4);
                using var path = new SKPath();
                for (int i = 0; i < goal.Length; i++)
                {
                    for (double left = dt; left > 0; left -= 0.004)
                    {
                        float h = (float)Math.Min(left, 0.004);
                        for (int k = 0; k < Beads; k++)
                        {
                            var (p, v) = (one.At[i][k], one.Speed![i][k]);
                            v = new(v.X + ((goal[i][k].X - p.X) * (float)Signs.K - v.X * (float)Signs.C) * h, v.Y + ((goal[i][k].Y - p.Y) * (float)Signs.K - v.Y * (float)Signs.C) * h);
                            (one.At[i][k], one.Speed[i][k]) = (new(p.X + v.X * h, p.Y + v.Y * h), v);
                        }
                    }
                    float most = 0;
                    for (int k = 0; k < Beads; k++) rests &= SKPoint.Distance(one.At[i][k], goal[i][k]) < 0.08f && one.Speed![i][k].Length < 2;
                    for (int k = 1; k < Beads; k++) most = Math.Max(most, SKPoint.Distance(one.At[i][k], one.At[i][0]));
                    // A stroke that is still a point would be a dot.
                    if (most > 0.4f) path.AddPoly(one.At[i], false);
                }
                g.DrawPath(path, ink);
                g.Restore();
                if (rests) (one.At, one.Speed) = (null, null);
            }
            Moving = true;
        }
    }

    // ---- pages ----

    const float FromSide = 24, ToSide = 12;
    const double PageComes = 0.2, PageLeaves = 0.12;

    readonly Spring[] _pageX = new Spring[Count];
    Page _turnedFrom = Page.Home;
    /// <summary>The new page comes from the side of its tab, and the old one gives way to the other side.</summary>
    void StepTurning(bool settled, double dt)
    {
        int Lies(Page p) => Array.IndexOf(Order, p);
        for (int i = 0; i < _page.Length; i++)
        {
            bool on = (int)Page == i;
            if (settled || Calm)
            {
                if (_page[i] != (on ? 1 : 0)) { _page[i] = on ? 1 : 0; if (!settled) _still.Jump(); }
                _pageX[i] = new(0);
                continue;
            }
            int way = Math.Sign(on ? Lies(Page) - Lies(_turnedFrom) : Lies(Page) - Lies((Page)i));
            if (on && _page[i] == 0) _pageX[i] = new(FromSide * way);
            double to = on || _page[i] == 0 ? 0 : -ToSide * way;
            _pageX[i].Step(to, dt, Paging.K, Paging.C, 0.1);
            _page[i] = on ? Math.Min(1, _page[i] + dt / PageComes) : Math.Max(0, _page[i] - dt / PageLeaves);
            _fading |= on ? _page[i] < 1 || !_pageX[i].Still(0) : _page[i] > 0;
        }
        _turnedFrom = Page;
    }

    /// <summary>How far each part of a page is on screen, where it is, and where the pill in the switch above them is.</summary>
    sealed class Parted(int count)
    {
        public readonly double[] In = [1, .. new double[count - 1]];
        public readonly Spring[] X = new Spring[count];
        public Spring Pill;
        /// <summary>Returns whether anything still moves.</summary>
        public bool Step(int now, bool atOnce, double dt)
        {
            if (atOnce)
            {
                for (int i = 0; i < In.Length; i++) (In[i], X[i]) = (i == now ? 1 : 0, new(0));
                Pill = new(now);
                return false;
            }
            bool moves = false;
            int was = (int)Math.Round(Pill.X);
            for (int i = 0; i < In.Length; i++)
            {
                bool on = i == now;
                if (on && In[i] == 0) X[i] = new(FromSide * Math.Sign(now - was));
                X[i].Step(on || In[i] == 0 ? 0 : ToSide * Math.Sign(i - now), dt, Paging.K, Paging.C, 0.1);
                In[i] = on ? Math.Min(1, In[i] + dt / PageComes) : Math.Max(0, In[i] - dt / PageLeaves);
                moves |= on ? In[i] < 1 || !X[i].Still(0) : In[i] > 0;
            }
            Pill.Step(now, dt, Pilled.K, Pilled.C, 0.002);
            return moves || !Pill.Still(now);
        }
    }
    void StepParted(Parted p, int now, bool unseen, double dt)
    {
        if (Calm && !unseen && p.In[now] < 1) _still.Jump();
        _fading |= p.Step(now, unseen || Calm, dt);
    }

    /// <summary>
    /// Something with an order, such as months or parts of a page: the new one comes from the side it lies on, and the old one gives way to the
    /// other side. Turning back halfway goes on from there.
    /// </summary>
    sealed class Slides
    {
        public sealed class One { public object Thing = ""; public Spring X; public double In; }
        public readonly List<One> All = [];
        public double At;
        public int Frame = -9, Way;
    }
    readonly Dictionary<string, Slides> _slides = [];

    /// <param name="order">Where it lies. A larger one comes from the right, or from below.</param>
    void Slide<T>(SKCanvas g, string which, T now, Func<T, T, int> order, double alpha, Action<SKCanvas, T, double> draw, bool upright = false) where T : notnull
    {
        if (!_slides.TryGetValue(which, out var s)) _slides[which] = s = new();
        double dt = Math.Max(0, _moved - s.At);
        if (s.Frame < _frame - 1 || alpha < 0.05) s.All.Clear();
        (s.At, s.Frame) = (_moved, _frame);
        if (s.All.Count == 0) s.All.Add(new() { Thing = now, In = 1 });
        var last = s.All[^1];
        if (!last.Thing.Equals(now))
        {
            s.Way = Math.Sign(order((T)last.Thing, now));
            if (Calm) { s.All.Clear(); s.All.Add(new() { Thing = now, In = 1 }); _still.Jump(); }
            else if (s.All.Find(o => o.Thing.Equals(now)) is { } back) { s.All.Remove(back); s.All.Add(back); }
            else s.All.Add(new() { Thing = now, X = new(FromSide * s.Way) });
            while (s.All.Count > 3) s.All.RemoveAt(0);
        }
        foreach (var one in s.All.ToArray())
        {
            bool here = one == s.All[^1];
            one.In = here ? Math.Min(1, one.In + dt / PageComes) : Math.Max(0, one.In - dt / PageLeaves);
            one.X.Step(here ? 0 : -ToSide * s.Way, dt, Paging.K, Paging.C, 0.1);
            if (!here && one.In <= 0) { s.All.Remove(one); continue; }
            _fading |= one.In < 1 || !one.X.Still(0);
            int from = _hot.Count;
            float at = (float)one.X.X;
            g.Save();
            g.Translate(upright ? 0 : at, upright ? at : 0);
            double seen = Smooth(one.In);
            draw(g, (T)one.Thing, alpha * seen);
            g.Restore();
            if (!here) _hot.RemoveRange(from, _hot.Count - from);
        }
    }

    // ---- light and dark ----

    static readonly (double K, double C) Wiping = (169, 26);
    internal const float WipeSoft = 40;
    /// <summary>How far the circle is, from 0 to 1, and 0 when there is none.</summary>
    public double WipePart => _wiping ? Math.Clamp(_wipe.X, 0.001, 1) : 0;
    Spring _wipe;
    bool _wiping, _wipeBack;
    bool? _wasDark;
    SKPicture? _wipeOld;
    SKPoint _wipeFrom;

    /// <summary>What is new spreads in a circle from the button. Pressed again on the way, the circle goes back to where it came from.</summary>
    void StepDark(double dt)
    {
        if (_wasDark is { } was && was != Dark)
        {
            if (Calm) _still.Jump();
            else if (_open > 0.5 && Visible)
            {
                if (_wiping) _wipeBack = !_wipeBack;
                else
                {
                    (_wipe, _wipeBack, _wiping) = (new(0), false, true);
                    var button = _hot.Find(h => h.Hot.What == Do.Dark).Area;
                    _wipeFrom = button.IsEmpty ? new(0, (float)_h.X / 2) : new(button.MidX, button.MidY);
                }
                _wipeOld?.Dispose();
                (_wipeOld, _shown) = (_shown, null);
            }
        }
        _wasDark = Dark;
        if (!_wiping) return;
        double to = _wipeBack ? 0 : 1;
        _wipe.Step(to, dt, Wiping.K, Wiping.C, 0.01);
        _fading = true;
        if (!_wipe.Still(to) && _open > 0.02 && !Calm) return;
        _wiping = false;
        _wipeOld?.Dispose();
        _wipeOld = null;
    }

    /// <summary>What was there outside the circle, and what comes inside, with a soft edge between them.</summary>
    void Wiped(SKCanvas g, SKPicture now, SKRect area)
    {
        float edge = Reach(_wipeFrom, area) * (float)_wipe.X;
        if (_wipeOld is { } old)
        {
            var (inside, outside) = _wipeBack ? (old, now) : (now, old);
            void Part(SKPicture what, SKBlendMode cut)
            {
                using var added = new SKPaint { BlendMode = SKBlendMode.Plus };
                g.SaveLayer(area, added);
                g.DrawPicture(what);
                using var mask = SKShader.CreateRadialGradient(_wipeFrom, Math.Max(1, edge), [SKColors.Black, SKColors.Black, SKColors.Black.WithAlpha(0)], [0, Math.Max(0, 1 - WipeSoft / Math.Max(1, edge)), 1], SKShaderTileMode.Clamp);
                using var ink = new SKPaint { Shader = mask, BlendMode = cut };
                g.DrawRect(area, ink);
                g.Restore();
            }
            g.SaveLayer(area, null);
            Part(outside, SKBlendMode.DstOut);
            Part(inside, SKBlendMode.DstIn);
            g.Restore();
        }
        else g.DrawPicture(now);
        WipeEdge(g, _wipeFrom, edge, _wipe.X, area);
    }

    /// <summary>How far it has to go until all of it is new.</summary>
    static float Reach(SKPoint from, SKRect area) => WipeSoft + MathF.Sqrt(MathF.Pow(Math.Max(Math.Abs(area.Left - from.X), Math.Abs(area.Right - from.X)), 2) + MathF.Pow(Math.Max(Math.Abs(area.Top - from.Y), Math.Abs(area.Bottom - from.Y)), 2));

    /// <summary>A faint light on the edge of the circle, or it couldn't be seen where both look the same.</summary>
    internal static void WipeEdge(SKCanvas g, SKPoint from, float edge, double part, SKRect area, SKBlendMode how = SKBlendMode.SrcOver)
    {
        double seen = 0.12 * Ramp(part, 0, 0.08) * (1 - Ramp(part, 0.7, 1));
        if (seen < 0.004 || edge < 2) return;
        float inner = Math.Max(0, 1 - 2 * WipeSoft / edge);
        using var ring = SKShader.CreateRadialGradient(from, edge, [White.WithAlpha(0), White.WithAlpha((byte)(255 * seen)), White.WithAlpha(0)], [inner, (1 + inner) / 2, 1], SKShaderTileMode.Clamp);
        using var ink = new SKPaint { Shader = ring, BlendMode = how };
        g.DrawRect(area, ink);
    }

    // ---- out of focus ----

    /// <summary>
    /// Draws something out of focus. Nobody can tell how fine it was, so it's made with fewer dots the softer it gets, which takes a
    /// third of the time.
    /// </summary>
    static void Blurred(SKCanvas g, SKRect area, float blur, Action<SKCanvas> draw)
    {
        area.Inflate(2 * blur, 2 * blur);
        var seen = SKRect.Intersect(area, g.LocalClipBounds);
        if (seen.Width < 1 || seen.Height < 1) { g.Save(); g.ClipRect(SKRect.Empty); draw(g); g.Restore(); return; }
        float full = Math.Max(0.1f, Surfaces.Large(g.TotalMatrix) * Surfaces.Recorded), dots = Math.Min(full, Math.Max(full * 0.4f, 1.1f / Math.Max(0.05f, blur)));
        using var small = SKSurface.Create(new SKImageInfo((int)MathF.Ceiling(seen.Width * dots) + 1, (int)MathF.Ceiling(seen.Height * dots) + 1, SKColorType.Bgra8888, SKAlphaType.Premul));
        if (small == null) { draw(g); return; }
        var c = small.Canvas;
        c.Scale(dots);
        c.Translate(-seen.Left, -seen.Top);
        float recorded = Surfaces.Recorded;
        Surfaces.Recorded = 1;
        var lamp = _lit_;
        _lit_ = default; // it would be somewhere else on this canvas
        try { draw(c); } finally { (Surfaces.Recorded, _lit_) = (recorded, lamp); }
        using var made = small.Snapshot();
        using var soft = SKImageFilter.CreateBlur(blur, blur);
        using var paint = new SKPaint { ImageFilter = soft };
        g.DrawImage(made, SKRect.Create(seen.Left, seen.Top, made.Width / dots, made.Height / dots), new SKSamplingOptions(SKFilterMode.Linear), paint);
    }

    // ---- reduced motion ----

    readonly Fades _still = new();

    // ---- the light under the pointer ----

    /// <summary>On liquid glass a faint light follows the pointer over the tiles. It's 120 points wide, and nothing else has it.</summary>
    const float LightWide = 120;
    const double LightStrong = 0.08;
    static readonly Lazy<SKImage> Lamp = new(() =>
    {
        const int side = 64;
        using var s = SKSurface.Create(new SKImageInfo(side, side, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var glow = SKShader.CreateRadialGradient(new(side / 2f, side / 2f), side / 2f, [SKColors.White, SKColors.White.WithAlpha(115), SKColors.White.WithAlpha(0)], [0, 0.5f, 1], SKShaderTileMode.Clamp);
        using var ink = new SKPaint { Shader = glow };
        s.Canvas.DrawRect(0, 0, side, side, ink);
        return s.Snapshot();
    });

    internal static void Glint(SKCanvas g, SKPoint at, SKPath tile, double seen)
    {
        if (seen < 0.01) return;
        g.Save();
        g.ClipPath(tile, SKClipOperation.Intersect, true);
        using var ink = new SKPaint { Color = White.WithAlpha((byte)Math.Round(255 * LightStrong * Math.Min(1, seen))) };
        g.DrawImage(Lamp.Value, SKRect.Create(at.X - LightWide / 2, at.Y - LightWide / 2, LightWide, LightWide), new SKSamplingOptions(SKFilterMode.Linear), ink);
        g.Restore();
    }

    double _lamp;
    SKPoint _lampAt;
    /// <summary>Where the light is while the notch is being drawn. A tile knows nothing about who draws it.</summary>
    [ThreadStatic] static (SKPoint At, double Seen) _lit_;

    void StepLamp(double dt)
    {
        bool on = Open && _open > 0.9 && Pointer != null && Surfaces.Flows(_skin.Surface);
        if (Pointer is { } p) _lampAt = new((float)p.X, (float)p.Y);
        if (on || _lamp > 0) _lamp = Fade(_lamp, on ? 1 : 0, dt, 14);
    }

    /// <summary>The light on one tile, if any of it falls there.</summary>
    static void Glinted(SKCanvas g, SKRect tile, float round, double alpha)
    {
        if (_lit_.Seen * alpha < 0.01 || !g.TotalMatrix.TryInvert(out var back)) return;
        var at = back.MapPoint(_lit_.At);
        if (!SKRect.Inflate(tile, LightWide / 2, LightWide / 2).Contains(at)) return;
        using var shape = new SKPath();
        shape.AddRoundRect(tile, round, round);
        Glint(g, at, shape, _lit_.Seen * alpha);
    }
}

/// <summary>Reduced motion: nothing moves, and what was there fades into what comes. Whoever sees something change at once says so with Jump.</summary>
public sealed class Fades : IDisposable
{
    SKPicture? _now;
    SKImage? _was;
    SKRect _wasAt;
    double _part = 1, _dt;
    bool _jumped;

    /// <summary>One step of something that lights up. With reduced motion it takes 0.12 seconds, always.</summary>
    public static double Near(double now, double to, double dt, double speed, bool calm)
    {
        if (calm) return now < to ? Math.Min(to, now + dt / NotchView.CalmFade) : Math.Max(to, now - dt / NotchView.CalmFade);
        double x = to + (now - to) * Math.Exp(-dt * speed);
        return Math.Abs(x - to) < 0.01 ? to : x;
    }

    public bool Moving => _part < 1 || _jumped;
    public void Jump() => _jumped = true;
    double _asked;
    public void Step(double dt)
    {
        // Nobody drew it, so there is nothing to fade.
        _asked = _jumped ? _asked + dt : 0;
        if (_asked > NotchView.CalmFade) Forget();
        _dt = dt;
        if (_part < 1) _part = Math.Min(1, _part + dt / NotchView.CalmFade); 
        if (_part >= 1) { _was?.Dispose(); _was = null; }
    }
    public void Forget() { _now?.Dispose(); _was?.Dispose(); (_now, _was, _part, _jumped) = (null, null, 1, false); }
    public void Dispose() => Forget();

    /// <summary>Draws it, or the way from the last picture to it.</summary>
    /// <param name="area">Everything that can be drawn on, in points.</param>
    public void Draw(SKCanvas g, SKRect area, bool calm, Action<SKCanvas> draw)
    {
        if (!calm) { if (_now != null || _jumped) Forget(); draw(g); return; }
        float dots = Surfaces.Large(g.TotalMatrix) * Surfaces.Recorded, recorded = Surfaces.Recorded;
        using var recorder = new SKPictureRecorder();
        var to = recorder.BeginRecording(area);
        Surfaces.Recorded = dots;
        draw(to);
        Surfaces.Recorded = recorded;
        var made = recorder.EndRecording();
        if (_jumped && _now != null)
        {
            // Where it is right now is where the new fade starts.
            using var s = SKSurface.Create(new SKImageInfo((int)Math.Ceiling(area.Width * dots), (int)Math.Ceiling(area.Height * dots), SKColorType.Bgra8888, SKAlphaType.Premul));
            s.Canvas.Scale(dots);
            s.Canvas.Translate(-area.Left, -area.Top);
            Both(s.Canvas, area, _now);
            _was?.Dispose();
            (_was, _wasAt, _part) = (s.Snapshot(), SKRect.Create(area.Left, area.Top, s.Canvas.DeviceClipBounds.Width / dots, s.Canvas.DeviceClipBounds.Height / dots), Math.Min(1, _dt / NotchView.CalmFade));
        }
        _jumped = false;
        _now?.Dispose();
        _now = made;
        Both(g, area, made);
    }

    void Both(SKCanvas g, SKRect area, SKPicture now)
    {
        if (_was == null || _part >= 1) { g.DrawPicture(now); return; }
        g.SaveLayer(SKRect.Union(area, _wasAt), null);
        using (var comes = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * _part)) }) g.DrawPicture(now, comes);
        // Added together, what is the same in both doesn't dim halfway.
        using (var goes = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 - (byte)(255 * _part))), BlendMode = SKBlendMode.Plus }) g.DrawImage(_was, _wasAt, new SKSamplingOptions(SKFilterMode.Linear), goes);
        g.Restore();
    }
}

/// <summary>What the pointer does to one widget and the buttons on it, each from 0 to 1, and what moves on it.</summary>
public sealed class WidgetTouch
{
    public readonly Dictionary<Hot, double> Over = [], Held = [];
    readonly Dictionary<Hot, (Spring S, double For)> _held = [];
    internal readonly NotchView.Moves Hand = new();
    double _dt;
    /// <summary>Where the pointer is on it, in its points, and how strong the light there is. Only liquid glass shows it.</summary>
    public SKPoint At;
    public double Light;

    /// <summary>Moves everything on, and says whether it has to be drawn again.</summary>
    public bool Step(Hot over, Hot held, double dt, bool calm)
    {
        (_dt, Hand.Calm) = (dt, calm);
        bool moves = Hand.Moving;
        if (over != default) Over.TryAdd(over, 0);
        foreach (var key in Over.Keys.ToArray())
        {
            double was = Over[key], to = key == over ? 1 : 0;
            if (was == to) { if (to == 0) Over.Remove(key); continue; }
            moves = true;
            Over[key] = Fades.Near(was, to, dt, 16, calm);
        }
        if (held != default && _held.TryAdd(held, (new(0), 0))) { }
        foreach (var key in _held.Keys.ToArray())
        {
            var (s, since) = _held[key];
            double to = key == held || since < NotchView.LeastPress && !calm ? 1 : 0;
            if (s.Still(to)) { if (to == 0) { _held.Remove(key); Held.Remove(key); } continue; }
            moves = true;
            if (calm) s = new(Fades.Near(s.X, to, dt, 0, true)); else { var how = to > 0 ? NotchView.Down : NotchView.Back; s.Step(to, dt, how.K, how.C, 0.004); }
            (_held[key], Held[key]) = ((s, since + dt), s.X);
        }
        return moves;
    }

    SKPoint _shoneAt;
    /// <summary>The light under the pointer comes and goes softly, and follows at once.</summary>
    public bool Shine(bool on, double dt, bool calm)
    {
        double was = Light;
        if (Light != (on ? 1 : 0)) Light = Fades.Near(Light, on ? 1 : 0, dt, 14, calm);
        bool changes = Light != was || Light > 0 && At != _shoneAt;
        _shoneAt = At;
        return changes;
    }

    Spring _whole;
    double _wholeFor;
    /// <summary>How far the widget itself is pressed.</summary>
    public double Whole(bool held, double dt, bool calm)
    {
        if (held && _whole.Still(0)) _wholeFor = 0;
        double to = held || _wholeFor < NotchView.LeastPress && !calm && !_whole.Still(0) ? 1 : 0;
        _wholeFor += dt;
        if (_whole.Still(to)) return _whole.X;
        if (calm) _whole = new(Fades.Near(_whole.X, to, dt, 0, true)); else { var how = to > 0 ? NotchView.Down : NotchView.Back; _whole.Step(to, dt, how.K, how.C, 0.004); }
        return _whole.X;
    }

    /// <summary>To be called right before it's drawn.</summary>
    internal void Draws() { Hand.Frame++; Hand.Time += _dt; Hand.Moving = Hand.Jumped = false; }
}
