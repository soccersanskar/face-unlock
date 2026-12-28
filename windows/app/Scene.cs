using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace FaceUnlock;

/// <summary>Demo is a lock screen that a face opens, over and over. Lock is one that waits. Key is the portrait beside the password.</summary>
public enum SceneMode { Small, Demo, Lock, Waiting, Camera, Done, Key }

/// <summary>
/// The window's background: one black panel that drops from the top of the screen like the notch, with what the screen
/// is about above its words. The sign for face unlock turns there (see Sign). With the camera on it is a round live
/// picture with a ring of small marks around it: they fill on the side the head turns to. When it worked, the marks
/// join into one ring and a check mark draws itself. Every value is a spring, so an uneven camera still looks smooth.
/// </summary>
public sealed class Scene : Control
{
    static readonly Color White = Colors.White, Red = Color.FromRgb(255, 105, 97);
    /// <summary>The two small curves beside the panel where it meets the top of the screen, and the room below for its shadow.</summary>
    public const double Ear = 10, Under = 16;
    /// <summary>The panel's size before it has grown: that of the closed notch.</summary>
    const double NotchWide = 190, NotchHigh = 34;
    const int Marks = 72;
    /// <summary>The picture alone, without the marks of a scan, where there is a list in front of it.</summary>
    public bool Plain { get; set; }
    /// <summary>0 is the closed notch, 1 the whole panel.</summary>
    public double Grown { get; set; } = 1;

    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last, _changedAt, _doneAt = -10, _demoAt, _redUntil = -10, _ran;
    readonly Spring _y = new(70, 0.45, 0.9), _d = new(70, 0.45, 0.85);
    readonly Spring _picture = new(0, 0.3, 1, fade: true), _lock = new(1, 0.3, 1, fade: true), _marks = new(0, 0.4, 1, fade: true), _check = new(0, 0.3, 1, fade: true), _ring = new(0, 0.35, 1, fade: true), _dim = new(0, 0.3, 1, fade: true);
    readonly Spring _left = new(0, 0.3, 1, fade: true), _right = new(0, 0.3, 1, fade: true), _turn = new(0, 0.28, 0.8), _middle = new(0, 0.4, 1, fade: true);
    readonly Spring _panX = new(0.5, 0.9, 1), _panY = new(0.5, 0.9, 1), _zoom = new(1, 1.1, 1);
    readonly Sign _sign = new() { Fit = 0.8 };
    readonly Spring _red = new(0, 0.3, 1, fade: true), _shake = new(0, 0.15, 0.2), _hop = new(1, 0.4, 0.5);
    SceneMode _mode = SceneMode.Demo;

    /// <summary>How much room a screen wants above its words.</summary>
    public double Head => _mode switch { SceneMode.Camera or SceneMode.Waiting or SceneMode.Done => 318, SceneMode.Demo or SceneMode.Lock => 168, SceneMode.Key => 138, _ => 112 };

    /// <summary>The camera picture, already mirrored.</summary>
    public Bitmap? Picture
    {
        get => _shown;
        set { if (value == null && _shown != null) _leaving = _shown; else if (value != null) _leaving = null; _shown = value; }
    }
    Bitmap? _shown;
    /// <summary>Where the face is in that picture, in its own pixels. The mirror follows it, so nobody has to sit just right.</summary>
    public Rect? Seen { get; set; }
    /// <summary>How far to each side of the screen has been learned, 0 to 1.</summary>
    public double LeftFill { get; set; }
    public double RightFill { get; set; }
    /// <summary>Lights the marks in the middle, 0 to 1, while the first look is being learned.</summary>
    public double Centre { get; set; }
    /// <summary>Where the head points: negative is the left of the screen.</summary>
    public double Turn { get; set; }
    /// <summary>The camera is on to check a face, not to learn one: a light runs along the marks.</summary>
    public bool Checking { get; set; }
    /// <summary>0 is night, 1 is day.</summary>
    public double Sun { get; set; }
    /// <summary>Keeps a screen without a list as light as it can be.</summary>
    public bool Bright { get; set; }
    /// <summary>The lock is bright. Otherwise it's dimmed, because nothing watches.</summary>
    public bool Awake { get; set; } = true;
    /// <summary>Where the pointer is, from -1 to 1 each way.</summary>
    public Avalonia.Vector Look { get; set; }
    /// <summary>The height at which the words start. What is shown sits in the middle of the room above them.</summary>
    public double Floor { get; set; } = 318;
    /// <summary>The window is in the background, so it saves power once everything has settled.</summary>
    public bool Resting { get; set; }

    public SceneMode Mode
    {
        get => _mode;
        set
        {
            _changedAt = Now;
            if (_mode == value) return;
            _mode = value;
            if (value == SceneMode.Done) _doneAt = Now;
            if (value == SceneMode.Demo) _demoAt = Now;
        }
    }

    double Now => _clock.Elapsed.TotalSeconds;

    public Scene() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.MediumQuality);

    public void Shake() { _shake.Kick(420); _redUntil = Now + 1.1; _changedAt = Now; }
    public void Hop() { _hop.Kick(2.4); _changedAt = Now; }
    public void Reset() { LeftFill = RightFill = Turn = Centre = 0; Checking = Bright = false; Awake = true; Seen = null; _changedAt = Now; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Next();
    }

    void Next() => TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ =>
    {
        if (!Resting || _mode is SceneMode.Waiting or SceneMode.Camera or SceneMode.Done || Now - _changedAt < 3)
        {
            Advance();
            if (_moving) InvalidateVisual();
        }
        Next();
    });

    // One round of the demo: it sees you, checks, opens, stays open for a while, and rests.
    const double Round = 7.2, SeesAt = 1.0, ChecksAt = 2.2, YesAt = 3.2, ShutAt = 6.4;
    double DemoTime => (Now - _demoAt) % Round;

    bool _moving = true;
    /// <summary>The last camera picture, only until it has faded out.</summary>
    Bitmap? _leaving;

    void Advance()
    {
        double now = Now, dt = Math.Min(now - _last, 0.1), since = now - _doneAt, demo = DemoTime;
        _last = now;
        _moving = _mode is not (SceneMode.Small or SceneMode.Lock or SceneMode.Key) || now - _changedAt < 1;
        void To(Spring s, double target) { s.Target = target; _moving |= s.Moving; s.Step(dt); }

        bool live = _mode == SceneMode.Camera && Picture != null, done = _mode == SceneMode.Done, red = !done && now < _redUntil;
        bool key = _mode == SceneMode.Key && Picture != null;
        double room = Math.Max(90, Floor);
        double d = live || done || _mode is SceneMode.Camera or SceneMode.Waiting ? Math.Min(216, room - 76) : _mode is SceneMode.Demo or SceneMode.Lock ? 84 : key ? 80 : 58;
        To(_d, d);
        To(_y, room / 2 + 6);
        foreach (var s in new[] { _shake, _hop }) { _moving |= s.Moving; s.Step(dt); }
        To(_picture, live || done || key ? 1 : 0);
        if (_picture.Part < 0.01) _leaving = null;
        To(_lock, live || done || key ? 0 : 1);
        To(_marks, live || done ? 1 : 0);
        To(_ring, done && since > 0.18 ? 1 : 0);
        To(_dim, done && since > 0.3 ? 1 : 0);
        To(_check, live && Checking && !red ? 1 : 0);
        if (!Motion.Reduced) _ran += dt / Motion.Lap;
        To(_left, done ? 1 : live && !Checking ? LeftFill : 0);
        To(_right, done ? 1 : live && !Checking ? RightFill : 0);
        To(_middle, live && !Checking ? Centre : 0);
        To(_turn, live ? Math.Clamp(Turn, -1, 1) : 0);
        To(_red, red ? 1 : 0);
        _sign.State = red ? SignState.No
            : _mode == SceneMode.Demo ? demo switch { < SeesAt or > ShutAt => SignState.Asleep, < ChecksAt => SignState.Looking, < YesAt => SignState.Checking, _ => SignState.Yes }
            : _mode == SceneMode.Waiting ? SignState.Checking : Awake ? SignState.Awake : SignState.Asleep;
        _moving |= _sign.Step(dt);

        if (Picture is { } pic && (live || done && since < 0.2) && _d.Value > 1)
        {
            // Holds the face in the middle, at about the same size, whether someone sits near or far.
            double cover = Math.Max(_d.Value / pic.Size.Width, _d.Value / pic.Size.Height);
            if (Seen is { Width: > 0 } f)
            {
                _zoom.Target = Math.Clamp(0.58 * _d.Value / (f.Width * cover), 1, 2.4);
                (_panX.Target, _panY.Target) = (f.Center.X / pic.Size.Width, f.Center.Y / pic.Size.Height);
            }
            if (_picture.Value < 0.05) foreach (var s in new[] { _zoom, _panX, _panY }) s.Snap(s.Target);
            foreach (var s in new[] { _zoom, _panX, _panY }) s.Step(dt);
        }
    }

    static double Lerp(double a, double b, double t) => a + (b - a) * t;
    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)Lerp(a.R, b.R, t), (byte)Lerp(a.G, b.G, t), (byte)Lerp(a.B, b.B, t));
    static Color Fade(Color c, double alpha) => Color.FromArgb((byte)(255 * Math.Clamp(alpha, 0, 1)), c.R, c.G, c.B);
    static SolidColorBrush Fill(Color c, double alpha) => new(Fade(c, alpha));
    static Pen Line(Color c, double alpha, double w) => new(Fill(c, alpha), w, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);

    /// <summary>The panel as it is now: from the closed notch to the whole window.</summary>
    Geometry Panel()
    {
        double t = Grown, full = Bounds.Width - 2 * Ear;
        double w = Math.Min(full, Lerp(NotchWide, full, t)), h = Math.Max(NotchHigh, Lerp(NotchHigh, Bounds.Height - Under, t));
        double x = (Bounds.Width - w) / 2, r = Lerp(14, 40, Math.Clamp(t, 0, 1));
        var path = new StreamGeometry();
        using (var to = path.Open())
        {
            to.BeginFigure(new Point(x - Ear, 0), true);
            to.ArcTo(new Point(x, Ear), new Size(Ear, Ear), 0, false, SweepDirection.Clockwise);
            to.LineTo(new Point(x, h - r));
            to.ArcTo(new Point(x + r, h), new Size(r, r), 0, false, SweepDirection.CounterClockwise);
            to.LineTo(new Point(x + w - r, h));
            to.ArcTo(new Point(x + w, h - r), new Size(r, r), 0, false, SweepDirection.CounterClockwise);
            to.LineTo(new Point(x + w, Ear));
            to.ArcTo(new Point(x + w + Ear, 0), new Size(Ear, Ear), 0, false, SweepDirection.Clockwise);
            to.EndFigure(true);
        }
        return path;
    }

    public override void Render(DrawingContext g)
    {
        var panel = Panel();
        g.DrawGeometry(Brushes.Black, null, panel);
        using var _ = g.PushGeometryClip(panel);
        using var __ = g.PushOpacity(Math.Clamp((Grown - 0.55) / 0.45, 0, 1));

        double d = Math.Max(8, _d.Value * _hop.Value), r = d / 2;
        var c = new Point(Bounds.Width / 2 + _shake.Value, _y.Value);
        var circle = new Rect(c.X - r, c.Y - r, d, d);
        if ((Picture ?? _leaving) is { } pic && _picture.Part > 0.01)
            using (g.PushGeometryClip(new EllipseGeometry(circle)))
            using (g.PushOpacity(_picture.Part))
            {
                Mirror(g, pic, circle);
                if (_dim.Part > 0.01) g.DrawEllipse(Fill(Colors.Black, 0.74 * _dim.Part), null, c, r + 1, r + 1);
            }
        if (_lock.Part > 0.01)
            using (g.PushOpacity(_lock.Part)) _sign.Draw(new Ink(g), c.X, c.Y, Math.Min(d, 110) / 66, 1);
        if (_marks.Part > 0.01 && !Plain) Ring(g, c, r);
        if (_mode == SceneMode.Done) Tick(g, c, d / 180, Motion.Reduced ? 1 : Motion.Between(Now - _doneAt, 0.42, 0.78), White);
    }

    void Mirror(DrawingContext g, Bitmap pic, Rect circle)
    {
        double scale = Math.Max(circle.Width / pic.Size.Width, circle.Height / pic.Size.Height) * _zoom.Value;
        double w = pic.Size.Width * scale, h = pic.Size.Height * scale;
        // The face in the middle, and never past the edge of the picture.
        double x = Math.Max(circle.Right - w, Math.Min(circle.Center.X - _panX.Value * w, circle.X));
        double y = Math.Max(circle.Bottom - h, Math.Min(circle.Center.Y - _panY.Value * h, circle.Y));
        g.DrawImage(pic, new Rect(x, y, w, h));
    }

    /// <summary>
    /// The marks around the picture. Each side fills from its middle outwards as the head turns there, and the mark
    /// being pointed at reaches out. When it worked they join into one ring.
    /// </summary>
    void Ring(DrawingContext g, Point c, double radius)
    {
        double show = _marks.Part, red = _red.Part, joined = _ring.Part, check = _check.Part * (1 - red);
        double left = Math.Max(_left.Part, 0.13 * _middle.Part), right = Math.Max(_right.Part, 0.13 * _middle.Part);
        var light = Mix(White, Red, red);
        double inner = radius + 9, turn = _turn.Value;
        if (joined < 0.99)
            for (int i = 0; i < Marks; i++)
            {
                double a = 2 * Math.PI * (i + 0.5) / Marks; // clockwise from the top
                bool leftSide = a > Math.PI;
                double from = Math.Abs(a - (leftSide ? 1.5 : 0.5) * Math.PI) / (Math.PI / 2), gone = leftSide ? left : right;
                double lit = gone < 0.002 ? 0 : Motion.Between(gone - from, -0.05, 0.03);
                double near = (leftSide == turn < 0 ? Math.Min(1, Math.Abs(turn) * 1.6) : 0) * Math.Exp(-Math.Pow(from / 0.3, 2)) * (1 - _left.Part * _right.Part);
                // While it checks, one light goes round.
                double run = check * Math.Exp(-Math.Pow(Math.IEEERemainder(a - _ran * Math.PI, 2 * Math.PI) / 0.5, 2));
                double most = Math.Max(near, run), length = 7 + 7 * lit + 8 * most, alpha = Math.Max(Lerp(0.28, 1, Math.Max(lit, most)), red) * show * (1 - joined);
                var way = new Avalonia.Vector(Math.Sin(a), -Math.Cos(a));
                g.DrawLine(Line(light, alpha, Lerp(2, 2.6, Math.Max(lit, most))), c + way * inner, c + way * (inner + Lerp(length, 0, joined)));
            }
        if (joined > 0.01) g.DrawEllipse(null, Line(light, joined * show, 3.2), c, inner + 2, inner + 2);
    }

    /// <summary>The sign, drawn with what this window draws with.</summary>
    internal sealed class Ink(DrawingContext g) : IInk
    {
        public void Line((double X, double Y)[] points, double width, double bright, double red)
        {
            var path = new StreamGeometry();
            using (var to = path.Open())
            {
                to.BeginFigure(new Point(points[0].X, points[0].Y), false);
                foreach (var (x, y) in points.Skip(1)) to.LineTo(new Point(x, y));
                to.EndFigure(false);
            }
            g.DrawGeometry(null, Scene.Line(Tone(bright, red), 1, width), path);
        }

        public void Block(double x, double y, double w, double h, double corner, double hole, double bright, double red, double shade, double sheen, double deep)
        {
            var box = new Rect(x, y, w, h);
            Geometry shape = new RectangleGeometry(box, corner, corner);
            if (hole > 0.2) shape = new CombinedGeometry(GeometryCombineMode.Exclude, shape, new EllipseGeometry(new Rect(box.Center.X - hole, box.Center.Y - hole, 2 * hole, 2 * hole)));
            g.DrawGeometry(Down(y, y + h, (0, Tone(bright, red)), (1, Tone(bright * (1 - 0.12 * shade * (1 - red)), red))), null, shape);
            if (deep < 0.01) return;
            double at = y + (sheen * 1.7 - 0.35) * h;
            Color dark = Color.FromArgb((byte)(255 * deep), 20, 24, 40), none = Color.FromArgb(0, 20, 24, 40);
            g.DrawGeometry(Down(at - 0.4 * h, at + 0.4 * h, (0, none), (0.5, dark), (1, none)), null, shape);
        }

        static Color Tone(double bright, double red) => Mix(Colors.Black, Mix(White, Red, red), bright);
        static LinearGradientBrush Down(double from, double to, params (double At, Color Colour)[] stops)
        {
            var b = new LinearGradientBrush { StartPoint = new(0, from, RelativeUnit.Absolute), EndPoint = new(0, to, RelativeUnit.Absolute) };
            foreach (var (at, colour) in stops) b.GradientStops.Add(new(colour, at));
            return b;
        }
    }

    static void Tick(DrawingContext g, Point c, double unit, double t, Color colour)
    {
        if (t <= 0) return;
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
