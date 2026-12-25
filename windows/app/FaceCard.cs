using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace FaceUnlock;

/// <summary>Lock shows a small lock screen being opened by a face, over and over.</summary>
public enum CardMode { Idle, Waiting, Camera, Success, Lock }

/// <summary>
/// The character of the app, drawn behind everything else in the window. At rest it's a face with two eyes and
/// a smile. With the camera on it's a portrait that starts in the dark, with a thin ring around it: turning your
/// head sweeps light across it and fills the ring, and once that's closed, white runs inwards and it folds up
/// into a tick. While it checks a face, a light runs round the ring. White is progress, red means it did not work.
/// One shape becomes the next. Every value is a spring, so an uneven camera still looks smooth.
/// </summary>
public sealed class FaceCard : Control
{
    static readonly Color White = Colors.White, Red = Color.FromRgb(255, 105, 97), Silver = Color.FromRgb(196, 199, 207);
    static readonly Typeface Digits = new(new FontFamily("Segoe UI Variable Display, Segoe UI, Inter, fonts:Inter#Inter"), FontStyle.Normal, FontWeight.SemiBold);

    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last, _changedAt, _successAt = -10, _lockAt;
    readonly Spring _appear = new(0, 0.7, 0.78), _show = new(0, 0.4, 1, fade: true);
    readonly Spring _y = new(232, 0.55), _size = new(1, 0.55, 0.8);
    readonly Spring _w = new(232, 0.5, 0.74), _h = new(290, 0.5, 0.74), _corner = new(58, 0.5, 0.9), _white = new(0, 0.26, 1, fade: true);
    readonly Spring _camera = new(0, 0.5, 1, fade: true), _wait = new(0, 0.4, 1, fade: true), _face = new(1, 0.35, 1, fade: true), _lock = new(0, 0.4, 1, fade: true);
    readonly Spring _left = new(0, 0.38, 1, fade: true), _right = new(0, 0.38, 1, fade: true);
    readonly Spring _lean = new(0, 0.4, 0.8), _red = new(0, 0.3, 1, fade: true), _shake = new(0, 0.15, 0.2);
    readonly Spring _ring = new(0, 0.4, 1, fade: true), _arc = new(0, 0.25, 1, fade: true), _gap = new(0, 0.4, 0.8), _near = new(1, 0.3, 0.85);
    readonly Spring _open = new(1, 0.28, 0.8), _smile = new(1, 0.45, 0.65), _lookX = new(0, 0.4, 0.85), _lookY = new(0, 0.4, 0.85);
    double _redUntil = -10, _turned;
    CardMode _mode = CardMode.Idle;

    /// <summary>The camera picture, already mirrored and in greys.</summary>
    public Bitmap? Picture { get; set; }
    /// <summary>How far the light has reached from the middle to each side of the screen, 0 to 1.</summary>
    public double LeftFill { get; set; }
    public double RightFill { get; set; }
    /// <summary>Lights the middle strip, 0 to 1, while the first look is being learned.</summary>
    public double Centre { get; set; }
    /// <summary>Where the head points: negative is the left of the screen.</summary>
    public double Turn { get; set; }

    /// <summary>The camera is on to check a face, not to learn one: the whole portrait is lit and a light runs round it.</summary>
    public bool Checking { get; set; }

    /// <summary>1 is awake, 0 has its eyes closed.</summary>
    public double Open { get; set; } = 1;
    /// <summary>1 smiles, 0 is neutral, below that it's sad.</summary>
    public double Smile { get; set; } = 1;
    /// <summary>Where the eyes look, from -1 to 1 each way.</summary>
    public Avalonia.Vector Look { get; set; }
    /// <summary>The window is in the background, so it saves power once everything has settled.</summary>
    public bool Resting { get; set; }

    public CardMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            _changedAt = Now;
            if (value == CardMode.Success) _successAt = Now;
            if (value == CardMode.Lock) _lockAt = Now;
        }
    }

    double Now => _clock.Elapsed.TotalSeconds;

    /// <summary>Moves the character to its place on the next screen.</summary>
    public void Go(double y, double size) { (_y.Target, _size.Target) = (y, size); _changedAt = Now; }
    public void Shake() { _shake.Kick(560); _redUntil = Now + 1.1; _changedAt = Now; }
    public void Hop() { _size.Kick(1.6); _smile.Kick(5); _changedAt = Now; }
    public void Reset() { LeftFill = RightFill = Turn = Centre = 0; Checking = false; Open = 1; Smile = 1; Look = default; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _appear.Target = _show.Target = 1;
        Next();
    }

    void Next() => TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ =>
    {
        if (!Resting || _mode is not (CardMode.Idle or CardMode.Lock) || Now - _changedAt < 2)
        {
            Advance();
            InvalidateVisual();
        }
        Next();
    });

    void Advance()
    {
        double now = Now, dt = Math.Min(now - _last, 0.1), since = now - _successAt;
        _last = now;
        bool success = _mode == CardMode.Success, live = _mode == CardMode.Camera, folded = success && since > 0.36;
        void To(Spring s, double target) { s.Target = target; s.Step(dt); }

        foreach (var s in new[] { _appear, _show, _y, _size, _shake }) s.Step(dt);
        var (w, h, corner) = folded ? (132, 132, 66) : _mode == CardMode.Lock ? (320, 204, 24) : (232, 290, 58);
        To(_w, w); To(_h, h); To(_corner, corner);
        bool red = !success && now < _redUntil, check = live && Checking || _mode == CardMode.Waiting;
        // First the ring closes, then white runs inwards from it, and the shape folds while everything is white.
        To(_white, success && since > 0.14 ? 1 : 0);
        To(_ring, live || _mode == CardMode.Waiting || success && since < 0.3 ? 1 : 0);
        To(_arc, check && !red ? 1 : 0);
        To(_gap, red ? 1 : 0);
        To(_near, success && since > 0.12 ? 0 : 1);
        if (!Motion.Reduced) _turned += dt / Motion.Lap;
        To(_camera, Picture != null && (live || success && since < 0.4) ? 1 : 0);
        To(_wait, _mode == CardMode.Waiting ? 1 : 0);
        To(_face, _mode == CardMode.Idle ? 1 : 0);
        To(_lock, _mode == CardMode.Lock ? 1 : 0);
        To(_left, success || live && Checking ? 1 : live ? Math.Max(LeftFill, 0.18 * Centre) : 0);
        To(_right, success || live && Checking ? 1 : live ? Math.Max(RightFill, 0.18 * Centre) : 0);
        To(_lean, live ? Math.Clamp(Turn, -1, 1) : 0);
        To(_red, red ? 1 : 0);
        To(_open, Open); To(_smile, now < _redUntil ? -0.5 : Smile);
        To(_lookX, Look == default && _mode == CardMode.Idle && _open.Value > 0.5 ? 0.5 * Motion.Glance(now) : Look.X); To(_lookY, Look.Y);
    }

    static double Lerp(double a, double b, double t) => a + (b - a) * t;
    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)Lerp(a.R, b.R, t), (byte)Lerp(a.G, b.G, t), (byte)Lerp(a.B, b.B, t));
    static Color Fade(Color c, double alpha) => Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), c.R, c.G, c.B);
    static SolidColorBrush Fill(Color c, double alpha) => new(Fade(c, alpha));
    static Pen Line(Color c, double alpha, double w) => new(Fill(c, alpha), w, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
    static LinearGradientBrush Gradient(bool down, params (Color Colour, double At)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(down ? 0 : 1, down ? 1 : 0, RelativeUnit.Relative) };
        foreach (var (colour, at) in stops) b.GradientStops.Add(new(colour, at));
        return b;
    }

    public override void Render(DrawingContext g)
    {
        double now = Now, unit = Math.Max(0.05, _size.Value) * Lerp(0.86, 1, _appear.Value);
        double w = Math.Max(8, _w.Value) * unit, h = Math.Max(8, _h.Value) * unit;
        var c = new Point(Bounds.Width / 2 + _shake.Value * unit + _lean.Value * 10 * unit, _y.Value);
        var card = new Rect(c.X - w / 2, c.Y - h / 2, w, h);
        var shape = new RoundedRect(card, Math.Clamp(_corner.Value * unit, 0, Math.Min(w, h) / 2));
        var light = Mix(White, Red, _red.Part);
        double left = _left.Part, right = _right.Part, white = _white.Part, camera = _camera.Part;

        using var _ = g.PushOpacity(_show.Part);

        // Light spilling out behind the card, on the sides that are lit.
        double burst = Math.Max(0, 1 - (now - _successAt) / 0.9), spill = 0.07 + 0.07 * (left + right) + 0.10 * _red.Part + 0.28 * burst * burst;
        double glow = Math.Max(w, h) * (0.95 + 0.25 * burst);
        g.DrawEllipse(new RadialGradientBrush { GradientStops = { new(Fade(light, spill), 0.2), new(Fade(light, spill * 0.35), 0.55), new(Fade(light, 0), 1) } },
            null, new Point(c.X + (right - left) * 40 * unit, c.Y), glow, glow);
        // A ring runs outwards when it worked.
        double ring = (now - _successAt - 0.42) / 0.8;
        if (ring is > 0 and < 1 && !Motion.Reduced)
            g.DrawEllipse(null, Line(White, 0.35 * Math.Pow(1 - ring, 2), 2 * unit), c, (66 + 74 * (1 - Math.Pow(1 - ring, 3))) * unit, (66 + 74 * (1 - Math.Pow(1 - ring, 3))) * unit);

        // The card turns with the head, as if it were held up to it.
        double turn = _lean.Value * 0.20 * (1 - white);
        var tilt = Matrix.CreateTranslation(-c.X, -c.Y) * new Matrix(Math.Cos(turn), 0, turn * 0.0011, 0, 1, 0, 0, 0, 1) * Matrix.CreateTranslation(c.X, c.Y);
        using var __ = g.PushTransform(tilt);

        g.DrawRectangle(Gradient(true, (Color.FromRgb(46, 47, 53), 0), (Color.FromRgb(24, 24, 28), 0.45), (Color.FromRgb(8, 8, 10), 1)), null, shape);
        using (g.PushClip(shape))
        {
            // Light from above, resting on the glass.
            g.DrawEllipse(new RadialGradientBrush { GradientStops = { new(Fade(White, 0.13), 0), new(Fade(White, 0.05), 0.5), new(Fade(White, 0), 1) } },
                null, new Point(c.X, card.Y), w * 0.72, h * 0.42);
            if (Picture is { } pic && camera > 0.01) Portrait(g, pic, card, left, right, camera, unit);
            double from = c.X - left * w / 2, to = c.X + right * w / 2;
            if (camera > 0.01 && white < 0.9)
            {
                Beam(g, light, from, card, camera * Edge(left), unit, -1);
                Beam(g, light, to, card, camera * Edge(right), unit, 1);
            }
            if (_face.Part > 0.01)
            {
                // Now and then a light passes over the glass.
                double pass = (now + 2.2) % 5.6, beam = pass < 1.9 ? -0.75 + 1.5 * Motion.Between(pass, 0, 1.9) : 2;
                if (!Motion.Reduced && pass < 1.9) Beam(g, White, c.X + beam * w, card, 0.45 * _face.Part * _open.Part * (1 - white), unit, 0);
                Face(g, new Point(c.X, c.Y), unit, light, _face.Part, now, beam * w);
            }
            if (_lock.Part > 0.01) LockScreen(g, card, unit, _lock.Part);
            if (white > 0.01)
            {
                // Inwards from all sides at once, with a soft front.
                double deep = Math.Min(w, h) / 2 * white, round = Math.Max(0, shape.RadiiTopLeft.X - deep);
                var whole = card.Inflate(2);
                if (white > 0.97 || Motion.Reduced) g.DrawRectangle(Fill(White, white), null, whole);
                else
                    for (int k = 0; k < 4; k++)
                    {
                        double at = Math.Max(0, deep - k * 5 * unit);
                        var hole = new RectangleGeometry(card.Deflate(at), Math.Max(0, round + deep - at), Math.Max(0, round + deep - at));
                        g.DrawGeometry(Fill(White, k == 3 ? 1 : 0.34), null, new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(whole), hole));
                    }
            }
        }
        // A thin rim that catches the light from above, brighter where the portrait is lit.
        if (white < 0.95)
        {
            double rim = (1 - white) * (0.75 + 0.25 * (left + right)), thick = (1.3 + 1.2 * _red.Part) * unit;
            var edge = Mix(Silver, light, Math.Max(_red.Part, (left + right) / 2));
            var pen = new Pen(Gradient(true, (Fade(edge, rim), 0), (Fade(edge, rim * Lerp(0.42, 0.95, _red.Part)), 0.35), (Fade(edge, rim * Lerp(0.26, 0.8, _red.Part)), 1)), thick);
            g.DrawRectangle(null, pen, shape);
        }
        if (_ring.Part > 0.01) Ring(g, card, shape.RadiiTopLeft.X, unit, light, now);
        double tick = Motion.Reduced ? 1 : Motion.Between(now, _successAt + 0.54, _successAt + 0.80);
        if (_mode == CardMode.Success && tick > 0) Tick(g, c, unit, tick, Colors.Black);
    }

    /// <summary>The ring around the portrait. It follows the shape of the card, fills down both sides while a face is
    /// learned, carries a running light while one is checked, and opens at the top when it's someone else.</summary>
    void Ring(DrawingContext g, Rect card, double corner, double unit, Color light, double now)
    {
        double away = 11 * _near.Value * unit, show = _ring.Part * _show.Part, thick = 3 * unit;
        var r = card.Inflate(away);
        double round = Math.Min(corner + away, Math.Min(r.Width, r.Height) / 2);
        double half = r.Width - 2 * round + r.Height - 2 * round + Math.PI * round, open = 0.09 * Math.Max(0, _gap.Value);
        Point At(double s) => Around(r, round, s);
        // s runs from 0 at the top in the middle, clockwise, to 1 at the same place.
        void Part(double from, double to, Color colour, double alpha, double wide, PenLineCap cap = PenLineCap.Round)
        {
            if (to - from < 0.0005 || alpha < 0.01) return;
            int n = Math.Max(1, (int)((to - from) * 2 * half / (5 * unit)));
            var path = new StreamGeometry();
            using (var p = path.Open())
            {
                p.BeginFigure(At(from), false);
                for (int i = 1; i <= n; i++) p.LineTo(At(from + (to - from) * i / n));
                p.EndFigure(false);
            }
            g.DrawGeometry(null, new Pen(Fill(colour, alpha), wide, lineCap: cap, lineJoin: PenLineJoin.Round), path);
        }
        void Head(double s, double alpha)
        {
            var at = At(s);
            g.DrawEllipse(new RadialGradientBrush { GradientStops = { new(Fade(light, 0.55 * alpha), 0), new(Fade(light, 0.16 * alpha), 0.4), new(Fade(light, 0), 1) } }, null, at, 15 * unit, 15 * unit);
        }
        double breath = Motion.Reduced ? 0.18 : 0.16 + 0.04 * Math.Sin(now * 1.9);
        Part(open, 1 - open, light, show * Math.Max(Math.Max(breath, 0.95 * _red.Part), Motion.Reduced ? 0.7 * _arc.Part : 0), 2 * unit);

        // What's learned so far. The person's own movement fills it, so it never runs ahead of them.
        double fill = Checking && _mode == CardMode.Camera ? 0 : show * _camera.Part * (1 - _red.Part);
        if (_mode == CardMode.Success) fill = show;
        double closing = Checking ? Motion.Between(now, _successAt, _successAt + Motion.Closed) : 1;
        double left = 0.5 * _left.Part * closing, right = 0.5 * _right.Part * closing;
        if (fill > 0.01 && left + right > 0.004)
        {
            Part(-left, right, light, fill, thick);
            if (_mode != CardMode.Success) { if (left < 0.49) Head(-left, fill * Edge(left * 2)); if (right < 0.49) Head(right, fill * Edge(right * 2)); }
        }

        if (_arc.Part < 0.01 || Motion.Reduced) return;
        const int Steps = 40;
        for (int i = 0; i < Steps; i++)
        {
            double a = _turned - 0.3 * (1 - i / (double)Steps), b = a + 0.3 / Steps;
            Part(a, b, light, show * _arc.Part * Math.Pow((i + 1.0) / Steps, 1.7), thick, i == Steps - 1 ? PenLineCap.Round : PenLineCap.Flat);
        }
        Head(_turned, show * _arc.Part);
    }

    /// <summary>A point on the outline of a rounded rectangle, by the share of the way round from the top middle.</summary>
    static Point Around(Rect r, double round, double s)
    {
        double w = r.Width - 2 * round, h = r.Height - 2 * round, q = Math.PI * round / 2, d = (s - Math.Floor(s)) * (2 * w + 2 * h + 4 * q);
        Point Bend(double x, double y, double from, double along) => new(x + round * Math.Sin(from + along / round), y - round * Math.Cos(from + along / round));
        if (d < w / 2) return new(r.Center.X + d, r.Y);
        if ((d -= w / 2) < q) return Bend(r.Right - round, r.Y + round, 0, d);
        if ((d -= q) < h) return new(r.Right, r.Y + round + d);
        if ((d -= h) < q) return Bend(r.Right - round, r.Bottom - round, Math.PI / 2, d);
        if ((d -= q) < w) return new(r.Right - round - d, r.Bottom);
        if ((d -= w) < q) return Bend(r.X + round, r.Bottom - round, Math.PI, d);
        if ((d -= q) < h) return new(r.X, r.Bottom - round - d);
        if ((d -= h) < q) return Bend(r.X + round, r.Y + round, Math.PI * 1.5, d);
        return new(r.X + round + (d - q), r.Y);
    }

    static double Edge(double fill) => Math.Min(Motion.Between(fill, 0, 0.05), 1 - Motion.Between(fill, 0.94, 1));

    void Portrait(DrawingContext g, Bitmap pic, Rect card, double left, double right, double show, double unit)
    {
        double aspect = card.Width / card.Height, ph = pic.Size.Height / Lerp(1.10, 1, show), pw = Math.Min(ph * aspect, pic.Size.Width);
        ph = pw / aspect;
        var from = new Rect((pic.Size.Width - pw) / 2, (pic.Size.Height - ph) / 2, pw, ph);
        using (g.PushOpacity(0.24 * show)) g.DrawImage(pic, from, card);
        if (left + right < 0.01) return;
        // The lit part ends in a soft edge until it reaches the side.
        double soft = 0.07, a = 0.5 - left / 2, b = 0.5 + right / 2, sa = soft * Edge(left), sb = soft * Edge(right);
        var mask = Gradient(false, (Fade(White, 0), Math.Max(0, a - sa) - 0.0001), (White, a + 0.0001), (White, b), (Fade(White, 0), Math.Min(1, b + sb) + 0.0001));
        using (g.PushOpacity(show))
        using (g.PushOpacityMask(mask, card)) g.DrawImage(pic, from, card);
        // A little shade at the bottom, so the picture sits in the card.
        g.DrawRectangle(Gradient(true, (Fade(Colors.Black, 0), 0.6), (Fade(Colors.Black, 0.45 * show), 1)), null, card);
    }

    /// <summary>A line of light that fades out at its ends, with a soft glow on the side it's moving to.</summary>
    static void Beam(DrawingContext g, Color colour, double x, Rect card, double show, double unit, int side)
    {
        if (show < 0.01) return;
        foreach (int s in new[] { -1, 1 })
        {
            double reach = (side == 0 || s == side ? 54 : 18) * unit;
            var area = s < 0 ? new Rect(x - reach, card.Y, reach, card.Height) : new Rect(x, card.Y, reach, card.Height);
            var (near, far) = (Fade(colour, 0.30 * show), Fade(colour, 0));
            g.DrawRectangle(s < 0 ? Gradient(false, (far, 0), (Fade(colour, 0.08 * show), 0.5), (near, 1)) : Gradient(false, (near, 0), (Fade(colour, 0.08 * show), 0.5), (far, 1)), null, area);
        }
        double wide = 2.6 * unit;
        g.DrawRectangle(Gradient(true, (Fade(colour, 0), 0.02), (Fade(colour, show), 0.3), (Fade(colour, show), 0.7), (Fade(colour, 0), 0.98)), null,
            new Rect(x - wide / 2, card.Y, wide, card.Height));
    }

    /// <summary>Two eyes and a smile. The eyes blink, follow the pointer, and shine as the light passes.</summary>
    void Face(DrawingContext g, Point c, double unit, Color colour, double show, double now, double? beam)
    {
        double open = Math.Clamp(_open.Value, 0, 1.1) * (1 - 0.94 * (_open.Value > 0.5 ? Motion.Blink(now) : 0));
        double ex = c.X + _lookX.Value * 11 * unit, ey = c.Y - 24 * unit + _lookY.Value * 9 * unit, awake = Lerp(0.45, 0.8, _open.Part);
        foreach (int s in new[] { -1, 1 })
        {
            double x = ex + s * 33 * unit, near = beam is { } b ? Math.Exp(-Math.Pow((b + c.X - x) / (52 * unit), 2)) : 0, high = 15 * open * unit;
            var pen = Line(colour, show * Math.Min(1, awake + 0.2 * near), 12 * unit);
            // Closed eyes are short curves, like someone asleep.
            if (_open.Value < 0.25)
            {
                double k = 1 - Math.Max(0, _open.Value) / 0.25;
                g.DrawGeometry(null, Line(colour, show * awake, Lerp(12, 7, k) * unit), Curve(new Point(x - 10 * k * unit, ey), new Point(x, ey + 11 * k * unit), new Point(x + 10 * k * unit, ey)));
            }
            else g.DrawLine(pen, new Point(x, ey - high), new Point(x, ey + high));
        }
        double my = c.Y + 40 * unit + _lookY.Value * 5 * unit, mx = c.X + _lookX.Value * 7 * unit, wide = Lerp(17, 26, Math.Abs(_smile.Value)) * unit, bend = 24 * _smile.Value * unit;
        g.DrawGeometry(null, Line(colour, show * awake, 8 * unit), Curve(new Point(mx - wide, my - bend * 0.35), new Point(mx, my + bend), new Point(mx + wide, my - bend * 0.35)));
    }

    static StreamGeometry Curve(Point a, Point control, Point b)
    {
        var path = new StreamGeometry();
        using var to = path.Open();
        to.BeginFigure(a, false);
        to.QuadraticBezierTo(control, b);
        to.EndFigure(false);
        return path;
    }

    /// <summary>What will happen on the lock screen: it sees you, the clock lifts, and the desktop is there.</summary>
    void LockScreen(DrawingContext g, Rect card, double unit, double show)
    {
        double t = (Now - _lockAt) % 5.2;
        double look = Motion.Between(t, 0.9, 1.3), yes = Motion.Between(t, 1.9, 2.15), lift = Motion.Between(t, 2.35, 3.0), back = Motion.Between(t, 4.7, 5.15);
        if (Motion.Reduced) (look, yes, lift, back) = (1, 1, 0, 0);
        double open = lift * (1 - back), shut = show * (1 - open);
        var c = card.Center;

        // The desktop underneath: two windows and a taskbar, coming a little closer.
        if (open > 0.01)
        {
            double s = Lerp(0.92, 1, lift) * unit, a = show * open;
            g.DrawRectangle(Gradient(true, (Fade(Color.FromRgb(92, 92, 98), a), 0), (Fade(Color.FromRgb(38, 38, 42), a), 1)), null, card);
            void Box(double x, double y, double bw, double bh, double alpha) =>
                g.DrawRectangle(Fill(White, a * alpha), null, new RoundedRect(new Rect(c.X + x * s, c.Y + y * s, bw * s, bh * s), 7 * s));
            Box(-118, -66, 132, 92, 0.16); Box(-118, -66, 132, 16, 0.12);
            Box(-14, -38, 128, 88, 0.26); Box(-14, -38, 128, 16, 0.16);
            Box(-62, 74, 124, 20, 0.22);
            for (int i = 0; i < 5; i++) g.DrawEllipse(Fill(White, a * 0.75), null, new Point(c.X + (i - 2) * 20 * s, c.Y + 84 * s), 4.5 * s, 4.5 * s);
        }
        if (shut < 0.01) return;

        double up = -46 * lift * (1 - back) * unit;
        var time = DateTime.Now;
        void Write(string text, double size, double y, double alpha)
        {
            var words = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Digits, size * unit, Fill(White, alpha * shut));
            g.DrawText(words, new Point(c.X - words.Width / 2, c.Y + y * unit - words.Height / 2 + up));
        }
        Write(time.ToString("H:mm", CultureInfo.InvariantCulture), 52, 6, 0.95);
        Write(time.ToString("dddd, MMMM d", CultureInfo.InvariantCulture), 12.5, 44, 0.6);

        // The same small face that watches from the top of the real sign-in screen.
        double pw = Lerp(46, 42, look) * unit, ph = Lerp(20, 42, look) * unit, top = card.Y + 14 * unit + up * 0.4;
        var pill = new Rect(c.X - pw / 2, top, pw, ph);
        g.DrawRectangle(Fill(Colors.Black, shut), Line(White, 0.18 * shut, unit), new RoundedRect(pill, ph / 2));
        double small = ph / 2 - 4 * unit;
        if (look > 0.5)
        {
            g.DrawEllipse(null, Line(White, 0.25 * shut * look, 1.4 * unit), pill.Center, small, small);
            double run = Motion.Between(t, 1.2, 1.35) * shut, sweep = Lerp(0.3, 1, Motion.Between(t, 1.75, 1.92));
            for (int i = 0; i < 16 && run > 0.01 && yes < 1; i++)
            {
                double a = 2 * Math.PI * ((t - 1.2) / Motion.Lap - sweep * (1 - i / 16.0)), b = a + 2 * Math.PI * sweep / 15;
                Point On(double at) => new(pill.Center.X + small * Math.Sin(at), pill.Center.Y - small * Math.Cos(at));
                g.DrawLine(Line(White, run * Math.Max((i + 1) / 16.0, sweep * 1.4 - 0.4), 1.8 * unit), On(a), On(b));
            }
            if (yes > 0.01) g.DrawEllipse(null, new Pen(Fill(White, shut), small * yes), pill.Center, small * (1 - yes / 2), small * (1 - yes / 2));
        }
        if (yes < 0.6)
            foreach (int s in new[] { -1, 1 })
            {
                double high = Lerp(2.4, 4.6, look) * (1 - 0.9 * Math.Max(0, 1 - Math.Abs(t - 1.5) / 0.09)) * unit, x = c.X + s * 8 * unit;
                g.DrawLine(Line(White, shut * (1 - yes / 0.6), 4.4 * unit), new Point(x, pill.Center.Y - high), new Point(x, pill.Center.Y + high));
            }
        double tick = Motion.Reduced ? 1 : Motion.Between(t, 2.1, 2.35);
        if (tick > 0) Tick(g, pill.Center, unit * 0.34, tick, Fade(Colors.Black, shut));
    }

    static void Tick(DrawingContext g, Point c, double unit, double t, Color colour)
    {
        Point a = c + new Avalonia.Vector(-26, 2) * unit, b = c + new Avalonia.Vector(-8, 20) * unit, d = c + new Avalonia.Vector(28, -19) * unit;
        double first = 0.34, two = Math.Clamp((t - first) / (1 - first), 0, 1);
        var path = new StreamGeometry();
        using (var to = path.Open())
        {
            to.BeginFigure(a, false);
            to.LineTo(a + (b - a) * Math.Min(t / first, 1));
            if (two > 0) to.LineTo(b + (d - b) * two);
            to.EndFigure(false);
        }
        g.DrawGeometry(null, new Pen(new SolidColorBrush(colour), 9.5 * unit, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), path);
    }
}
