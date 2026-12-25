using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace FaceUnlock;

/// <summary>Demo is a lock screen that a face opens, over and over. Lock is one that waits. Key is the portrait beside the password.</summary>
public enum SceneMode { Small, Demo, Lock, Waiting, Camera, Done, Key }

/// <summary>
/// The picture that fills the window, behind the words and buttons. A landscape lies in the night while the PC is
/// locked, and the sun comes up over it when a face opens it. The small face that watches on the real lock screen
/// sits in it too. When the camera starts, that face opens up until the whole window is a mirror. A row of fine marks
/// curves under the chin: they lengthen where the head points, and stay lit where it has been. When it worked, the
/// mirror closes again to a small portrait. Every value is a spring, so an uneven camera still looks smooth.
/// </summary>
public sealed class Scene : Control
{
    static readonly Color White = Colors.White, Red = Color.FromRgb(255, 105, 97), Night = Color.FromRgb(8, 9, 12);
    static readonly FontFamily Letters = new("Segoe UI Variable Display, Segoe UI, Inter, fonts:Inter#Inter");
    static readonly Lazy<Bitmap> NightPicture = new(() => Load("night.jpg")), DawnPicture = new(() => Load("dawn.jpg"));
    // The same, scaled once to the pixels of this screen. Scaling them for every frame would be far too slow without a graphics card.
    Bitmap? _nightHere, _dawnHere;
    double _scaledFor;
    static Bitmap Load(string name) => new(typeof(Scene).Assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("Missing " + name));

    /// <summary>Where the face is held in the mirror, how far the marks are from it, and how far they reach to each side.</summary>
    const double FaceAt = 262, Reach = 226, Spread = 0.98;
    const int Marks = 57;

    readonly Stopwatch _clock = Stopwatch.StartNew();
    double _last, _changedAt, _doneAt = -10, _demoAt, _redUntil = -10, _ran;
    // The door: the shape that is the small face, the mirror and the portrait in turn.
    readonly Spring _x = new(230, 0.55, 0.9), _y = new(74, 0.55, 0.9), _w = new(54, 0.55, 0.9), _h = new(54, 0.55, 0.9), _round = new(1, 0.5, 1, fade: true);
    readonly Spring _appear = new(0, 0.8, 1, fade: true), _sun = new(0, 1.7, 1, fade: true), _shade = new(0.4, 0.6, 1, fade: true), _floor = new(520, 0.6, 1);
    readonly Spring _picture = new(0, 0.4, 1, fade: true), _face = new(1, 0.3, 1, fade: true), _marks = new(0, 0.4, 1, fade: true), _check = new(0, 0.3, 1, fade: true), _time = new(0, 0.5, 1, fade: true), _ring = new(0, 0.3, 1, fade: true), _minuteIn = new(1, 0.45, 1, fade: true);
    readonly Spring _left = new(0, 0.3, 1, fade: true), _right = new(0, 0.3, 1, fade: true), _turn = new(0, 0.28, 0.8), _middle = new(0, 0.4, 1, fade: true);
    readonly Spring _panX = new(0.5, 0.9, 1), _panY = new(0.5, 0.9, 1), _zoom = new(1, 1.1, 1);
    readonly Spring _open = new(1, 0.28, 0.8), _smile = new(0.5, 0.45, 0.65), _lookX = new(0, 0.4, 0.85), _lookY = new(0, 0.4, 0.85), _driftX = new(0, 0.9, 1), _driftY = new(0, 0.9, 1);
    readonly Spring _red = new(0, 0.3, 1, fade: true), _shake = new(0, 0.15, 0.2), _hop = new(1, 0.4, 0.5);
    SceneMode _mode = SceneMode.Demo;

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
    /// <summary>1 is awake, 0 has its eyes closed.</summary>
    public double Open { get; set; } = 1;
    /// <summary>1 smiles, 0 is neutral, below that it's sad.</summary>
    public double Smile { get; set; } = 0.5;
    /// <summary>Where the pointer is, from -1 to 1 each way.</summary>
    public Avalonia.Vector Look { get; set; }
    /// <summary>The height at which the words start. The landscape gets darker there, so that they can be read.</summary>
    public double Floor { get; set; } = 520;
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

    public Scene() => RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.LowQuality);

    public void Shake() { _shake.Kick(420); _redUntil = Now + 1.1; _changedAt = Now; }
    public void Hop() { _hop.Kick(2.4); _changedAt = Now; }
    public void Reset() { LeftFill = RightFill = Turn = Centre = 0; Checking = Bright = false; Open = 1; Smile = 0.5; Seen = null; _changedAt = Now; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _appear.Target = 1;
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

    // One round of the demo: it sees you, checks, opens, stays open for a while, and gets dark again.
    const double Round = 8.2, SeesAt = 1.5, ChecksAt = 2.1, YesAt = 3.0, ShutAt = 7.0;
    double DemoTime => (Now - _demoAt) % Round;

    bool _moving = true;
    string _minute = "", _minuteOld = "";
    /// <summary>The tick of the demo. It fades when the demo is left in the middle of it.</summary>
    double _yes;
    /// <summary>The last camera picture, only until it has faded out.</summary>
    Bitmap? _leaving;

    void Advance()
    {
        double now = Now, dt = Math.Min(now - _last, 0.1), since = now - _doneAt, demo = DemoTime;
        _last = now;
        _moving = _mode is not (SceneMode.Small or SceneMode.Lock or SceneMode.Key) || now - _changedAt < 1 || Motion.Blink(now) > 0;
        var time = DateTime.Now.ToString("H:mm", CultureInfo.InvariantCulture);
        if (time != _minute) { (_minuteOld, _minute) = (_minute, time); _minuteIn.Snap(_minuteOld == "" ? 1 : 0); _minuteIn.Target = 1; _moving = true; }
        void To(Spring s, double target) { s.Target = target; _moving |= s.Moving; s.Step(dt); }

        bool live = _mode == SceneMode.Camera && Picture != null, done = _mode == SceneMode.Done, red = !done && now < _redUntil;
        bool opened = _mode == SceneMode.Demo && (demo is > YesAt + 0.35 and < ShutAt), key = _mode == SceneMode.Key && Picture != null;
        var (x, y, w, h, round) = _mode switch
        {
            SceneMode.Demo or SceneMode.Lock or SceneMode.Waiting => (230.0, 74.0, 54.0, 54.0, 1.0),
            SceneMode.Camera when live => (Bounds.Width / 2, Bounds.Height / 2, Bounds.Width + 2, Bounds.Height + 2, 0),
            SceneMode.Camera => (230, 74, 54, 54, 1),
            SceneMode.Done when since < 0.22 => (Bounds.Width / 2, Bounds.Height / 2, Bounds.Width + 2, Bounds.Height + 2, 0),
            SceneMode.Done => (230, FaceAt, 188, 188, 1),
            SceneMode.Key when key => (36 + 38, Floor - 66, 76, 76, 1),
            _ => (36 + 27, Floor - 52, 54, 54, 1)
        };
        To(_x, x); To(_y, y); To(_w, w); To(_h, h); To(_round, round);
        foreach (var s in new[] { _appear, _shake, _hop }) s.Step(dt);
        // It gets light a little faster than it gets dark.
        _sun.Response = opened || Sun > _sun.Value ? 1.5 : 2.2;
        To(_sun, _mode == SceneMode.Demo ? opened ? 1 : 0 : Sun);
        To(_floor, _mode is SceneMode.Demo or SceneMode.Lock or SceneMode.Waiting or SceneMode.Camera or SceneMode.Done ? Floor : Floor - 66);
        To(_shade, _mode is SceneMode.Small && !Bright || _mode == SceneMode.Key ? 1 : 0);
        To(_time, _mode == SceneMode.Lock || _mode == SceneMode.Demo && !(demo is > YesAt + 0.25 and < ShutAt + 0.5) ? 1 : 0);
        To(_picture, live || done || key ? 1 : 0);
        To(_ring, done ? 1 : 0);
        To(_minuteIn, 1);
        if (_picture.Part < 0.01) _leaving = null;
        _yes = _mode == SceneMode.Demo ? Motion.Between(demo, YesAt, YesAt + 0.28) * (1 - Motion.Between(demo, ShutAt - 0.4, ShutAt)) : Math.Max(0, _yes - dt / 0.25);
        _moving |= _yes > 0;
        To(_face, live || done || key ? 0 : 1);
        To(_marks, live || done && since < 0.12 ? 1 : 0);
        To(_check, live && Checking && !red || _mode == SceneMode.Waiting || _mode == SceneMode.Demo && demo is > ChecksAt and < YesAt ? 1 : 0);
        if (!Motion.Reduced) _ran += dt / Motion.Lap;
        To(_left, done ? 1 : live && !Checking ? LeftFill : 0);
        To(_right, done ? 1 : live && !Checking ? RightFill : 0);
        To(_middle, live && !Checking ? Centre : 0);
        To(_turn, live ? Math.Clamp(Turn, -1, 1) : 0);
        To(_red, red ? 1 : 0);
        To(_open, _mode == SceneMode.Demo && demo is < SeesAt or > ShutAt ? 0 : Open);
        To(_smile, red ? -0.6 : _mode == SceneMode.Demo && demo > YesAt ? 1 : Smile);
        bool calm = _mode is SceneMode.Demo or SceneMode.Waiting;
        To(_lookX, calm || Look == default ? 0.5 * Motion.Glance(now) : Look.X); To(_lookY, calm ? 0 : Look.Y);
        To(_driftX, Look.X); To(_driftY, Look.Y);

        if (Picture is { } pic && Bounds.Width > 0 && (live || done && since < 0.2))
        {
            // Holds the face in the middle, at about the same size, whether someone sits near or far.
            double cover = Math.Max(Bounds.Width / pic.Size.Width, Bounds.Height / pic.Size.Height);
            if (Seen is { Width: > 0 } f)
            {
                _zoom.Target = Math.Clamp(164 / (f.Width * cover), 1, 1.7);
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
    static LinearGradientBrush Gradient(bool down, params (Color Colour, double At)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = RelativePoint.TopLeft, EndPoint = new RelativePoint(down ? 0 : 1, down ? 1 : 0, RelativeUnit.Relative) };
        foreach (var (colour, at) in stops) b.GradientStops.Add(new(colour, at));
        return b;
    }

    public override void Render(DrawingContext g)
    {
        double now = Now;
        var all = new Rect(Bounds.Size);
        g.DrawRectangle(Fill(Night, 1), null, all);
        using var _ = g.PushOpacity(_appear.Part);

        double w = Math.Max(8, _w.Value * _hop.Value), h = Math.Max(8, _h.Value * _hop.Value), opened = _picture.Part * (1 - _round.Part);
        var door = new Rect(_x.Value + _shake.Value - w / 2, _y.Value - h / 2, w, h);
        bool covered = opened > 0.995 && door.Contains(all);
        if (!covered)
        {
            Landscape(g, all);
            Clock(g);
        }

        double round = Math.Min(w, h) / 2 * _round.Part;
        var shape = new RoundedRect(door, round);
        if (_round.Part > 0.01) g.DrawRectangle(Fill(Colors.Black, 1), null, shape, new BoxShadows(new BoxShadow { Blur = 26, OffsetY = 8, Color = Color.FromArgb(110, 0, 0, 0) }));
        else g.DrawRectangle(Brushes.Black, null, shape);
        if ((Picture ?? _leaving) is { } pic && _picture.Part > 0.01)
            using (g.PushClip(shape))
            using (g.PushOpacity(_picture.Part)) Mirror(g, pic, door);
        if (_face.Part > 0.01) Watcher(g, door, now);
        if (_marks.Part > 0.01) Dial(g, now);
        if (_ring.Part > 0.01) using (g.PushOpacity(_mode == SceneMode.Done ? 1 : _ring.Part)) Portrait(g, door, now - _doneAt);
        if (_red.Part > 0.01 && _round.Part > 0.5) g.DrawEllipse(null, Line(Red, _red.Part * (2 * _round.Part - 1), 2), door.Center, w / 2 - 4, h / 2 - 4);
    }

    /// <summary>The same dunes by night and at sunrise. The light comes in from the left and runs over them.</summary>
    void Landscape(DrawingContext g, Rect all)
    {
        var night = NightPicture.Value;
        double screen = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        // A little larger than the window, so that it can shift with the pointer.
        double wide = Math.Max(all.Width * 1.05, all.Height * 1.03 * night.Size.Width / night.Size.Height), high = wide * night.Size.Height / night.Size.Width;
        var to = new Rect((all.Width - wide) / 2 - _driftX.Value * 7, -_driftY.Value * 5 - 5, wide, high);
        if (_nightHere == null || _scaledFor != screen)
        {
            _scaledFor = screen;
            var size = new PixelSize((int)Math.Round(wide * screen), (int)Math.Round(high * screen));
            _nightHere?.Dispose(); _dawnHere?.Dispose();
            (_nightHere, _dawnHere) = (night.CreateScaledBitmap(size, BitmapInterpolationMode.HighQuality), DawnPicture.Value.CreateScaledBitmap(size, BitmapInterpolationMode.HighQuality));
        }
        double sun = _sun.Part;
        if (sun < 0.995) g.DrawImage(_nightHere, to);
        if (sun > 0.004)
        {
            if (sun > 0.995 || Motion.Reduced) using (g.PushOpacity(sun)) g.DrawImage(_dawnHere!, to);
            else
            {
                double front = sun * 1.9;
                double Lit(double x) => Motion.Between(front - x, 0, 0.9);
                using (g.PushOpacityMask(Gradient(false, (Fade(White, Lit(0)), 0), (Fade(White, Lit(0.25)), 0.25), (Fade(White, Lit(0.5)), 0.5), (Fade(White, Lit(0.75)), 0.75), (Fade(White, Lit(1)), 1)), all))
                    g.DrawImage(_dawnHere!, to);
            }
        }
        // Dark behind the words, and everywhere a little on the screens that are mostly lists.
        double floor = _floor.Value, deep = 0.10 * sun;
        g.DrawRectangle(Fill(Night, 0.14 * _shade.Part), null, all);
        double Share(double y) => Math.Clamp(y / all.Height, 0, 1);
        g.DrawRectangle(Gradient(true, (Fade(Night, 0), Share(floor - 130)), (Fade(Night, 0.42 + deep), Share(floor - 20)), (Fade(Night, 0.70 + deep), Share(floor + 60)), (Fade(Night, 0.90), 1)), null, all);
    }

    void Clock(DrawingContext g)
    {
        double show = _time.Part;
        if (show < 0.01) return;
        double up = -34 * (1 - show);
        var time = DateTime.Now;
        double fresh = _minuteIn.Part;
        void Write(string text, double size, double y, double alpha, FontWeight weight)
        {
            var words = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(Letters, FontStyle.Normal, weight), size, Fill(White, alpha * show));
            g.DrawText(words, new Point(230 - words.Width / 2 - _driftX.Value * 3, y - words.Height / 2 + up));
        }
        double rise = Motion.Reduced ? 0 : 10;
        if (fresh < 0.99) Write(_minuteOld, 92, 172 - rise * fresh, 0.96 * (1 - fresh), FontWeight.SemiBold);
        Write(_minute, 92, 172 + rise * (1 - fresh), 0.96 * fresh, FontWeight.SemiBold);
        Write(time.ToString("dddd, MMMM d", CultureInfo.InvariantCulture), 17, 236, 0.82, FontWeight.Medium);
    }

    void Mirror(DrawingContext g, Bitmap pic, Rect door)
    {
        // The picture stays where it is while the door closes over it, and the small portrait keeps just the face.
        double small = _round.Part, cover = Math.Max(Bounds.Width / pic.Size.Width, Bounds.Height / pic.Size.Height) * _zoom.Value;
        double scale = Lerp(cover, cover * door.Width / 330, small), fx = _panX.Value * pic.Size.Width, fy = _panY.Value * pic.Size.Height;
        var at = new Point(Lerp(Bounds.Width / 2, door.Center.X, small), Lerp(FaceAt, door.Center.Y, small));
        double x = at.X - fx * scale, y = at.Y - fy * scale, w = pic.Size.Width * scale, h = pic.Size.Height * scale;
        // Never past the edge of the picture.
        x = Math.Clamp(x, Math.Min(door.Right - w, door.X), door.X);
        y = Math.Clamp(y, Math.Min(door.Bottom - h, door.Y), door.Y);
        g.DrawImage(pic, new Rect(x, y, w, h));
        double dark = 1 - small;
        if (dark < 0.01) return;
        // Light on the face, less of it on the room, and a dark floor for the words.
        g.DrawRectangle(new RadialGradientBrush
        {
            Center = new RelativePoint(0.5, FaceAt / Bounds.Height, RelativeUnit.Relative), GradientOrigin = new RelativePoint(0.5, FaceAt / Bounds.Height, RelativeUnit.Relative),
            RadiusX = new RelativeScalar(300, RelativeUnit.Absolute), RadiusY = new RelativeScalar(300, RelativeUnit.Absolute),
            GradientStops = { new(Fade(Night, 0), 0.42), new(Fade(Night, 0.46 * dark), 0.74), new(Fade(Night, 0.66 * dark), 1) }
        }, null, door);
        g.DrawRectangle(Gradient(true, (Fade(Night, 0), 0.60), (Fade(Night, 0.80 * dark), 0.78), (Fade(Night, 0.95 * dark), 1)), null, door);
    }

    /// <summary>The row of marks. It bends round the chin like a scale round a dial, and answers to every movement.</summary>
    void Dial(DrawingContext g, double now)
    {
        double show = _marks.Part, red = _red.Part, check = _check.Part * (1 - red), grow = Motion.Reduced ? 1 : Lerp(0.9, 1, show);
        double left = Math.Max(_left.Part, 0.13 * _middle.Part), right = Math.Max(_right.Part, 0.13 * _middle.Part);
        var c = new Point(Bounds.Width / 2 + _shake.Value, FaceAt);
        var light = Mix(White, Red, red);
        // While it checks, one light swings from end to end.
        double swing = Math.Sin(_ran * Math.PI);
        for (int i = 0; i < Marks; i++)
        {
            double s = 2.0 * i / (Marks - 1) - 1, a = s * Spread, gone = s < 0 ? left : right;
            double lit = gone < 0.002 ? 0 : Motion.Between(gone - Math.Abs(s), -0.035, 0.02);
            double near = Math.Exp(-Math.Pow((s - _turn.Value) / 0.10, 2)) * (1 - check) * (1 - _left.Part * _right.Part), run = Motion.Reduced ? 0.5 * check : check * Math.Exp(-Math.Pow((s - swing) / 0.16, 2));
            double most = Math.Max(near, run), edge = 1 - 0.65 * Math.Pow(Math.Abs(s), 6);
            double length = 8 + 6 * lit + 13 * most, alpha = Math.Max(Lerp(0.34, 1, Math.Max(lit, most)), red) * edge * show;
            var way = new Avalonia.Vector(Math.Sin(a), Math.Cos(a));
            g.DrawLine(Line(light, alpha, Lerp(2, 2.8, Math.Max(lit, most))), c + way * (Reach * grow), c + way * (Reach * grow + length));
        }
    }

    /// <summary>The face that watches on the lock screen, at its real size: asleep, awake, checking, and the tick.</summary>
    void Watcher(DrawingContext g, Rect door, double now)
    {
        double show = _face.Part, k = Math.Min(door.Width, 90) / 54, yes = _yes;
        var c = door.Center;
        var ink = Mix(White, Red, _red.Part);
        double r = door.Width / 2 - 5 * k;
        g.DrawEllipse(null, Line(White, 0.16 * show, 1), c, door.Width / 2, door.Height / 2);
        if (_check.Part > 0.01)
        {
            g.DrawEllipse(null, Line(White, 0.18 * show * _check.Part, 1.8 * k), c, r, r);
            for (int i = 0; i < 22 && !Motion.Reduced; i++)
            {
                double a = 2 * Math.PI * (_ran - 0.32 * (1 - i / 22.0)), b = a + 2 * Math.PI * 0.32 / 21;
                Point On(double at) => new(c.X + r * Math.Sin(at), c.Y - r * Math.Cos(at));
                g.DrawLine(Line(White, show * _check.Part * Math.Pow((i + 1) / 22.0, 1.6), 2.2 * k), On(a), On(b));
            }
        }
        if (yes > 0.01) g.DrawEllipse(Fill(White, show * yes), null, c, (r + 2 * k) * Lerp(0.6, 1, yes), (r + 2 * k) * Lerp(0.6, 1, yes));
        double seen = show * (1 - Math.Min(1, yes * 2));
        if (seen > 0.01)
        {
            double open = Math.Clamp(_open.Value, 0, 1.1) * (1 - 0.94 * (_open.Value > 0.5 ? Motion.Blink(now) : 0)), ex = c.X + _lookX.Value * 5 * k, ey = c.Y - 4.5 * k + _lookY.Value * 3 * k;
            foreach (int s in new[] { -1, 1 })
            {
                double x = ex + s * 7.5 * k, high = 4.6 * open * k;
                if (open < 0.15) g.DrawLine(Line(ink, 0.6 * seen, 2.4 * k), new Point(x - 2.6 * k, ey + k), new Point(x + 2.6 * k, ey + k));
                else g.DrawLine(Line(ink, 0.95 * seen, 4.4 * k), new Point(x, ey - high), new Point(x, ey + high));
            }
            double bend = 6 * _smile.Value * k, mx = c.X + _lookX.Value * 3.5 * k, my = c.Y + 9.5 * k + _lookY.Value * 2 * k;
            var mouth = new StreamGeometry();
            using (var to = mouth.Open())
            {
                to.BeginFigure(new Point(mx - 5.5 * k, my - bend * 0.35), false);
                to.QuadraticBezierTo(new Point(mx, my + bend), new Point(mx + 5.5 * k, my - bend * 0.35));
                to.EndFigure(false);
            }
            g.DrawGeometry(null, Line(ink, Lerp(0.5, 0.8, _open.Part) * seen, 2.5 * k), mouth);
        }
        double tick = _mode != SceneMode.Demo || Motion.Reduced ? yes : Motion.Between(DemoTime, YesAt + 0.16, YesAt + 0.42);
        if (tick > 0 && yes > 0.02) Tick(g, c, 0.36 * k, tick, Fade(Colors.Black, show * yes));
    }

    /// <summary>It worked: a ring closes round the portrait, and the tick lands on its edge.</summary>
    void Portrait(DrawingContext g, Rect door, double since)
    {
        double close = Motion.Reduced ? 1 : Motion.Between(since, 0.42, 0.95), r = door.Width / 2 + 9;
        if (close > 0)
        {
            var c = door.Center;
            g.DrawEllipse(null, Line(White, 0.22 * close, 3), c, r, r);
            var arc = new StreamGeometry();
            using (var to = arc.Open())
            {
                to.BeginFigure(new Point(c.X + r * Math.Sin(-close * Math.PI), c.Y + r * Math.Cos(-close * Math.PI)), false);
                for (int i = 1; i <= 90; i++) { double a = -close * Math.PI + 2 * close * Math.PI * i / 90; to.LineTo(new Point(c.X + r * Math.Sin(a), c.Y + r * Math.Cos(a))); }
                to.EndFigure(false);
            }
            g.DrawGeometry(null, Line(White, 1, 3), arc);
        }
        double land = Motion.Reduced ? 1 : Motion.Between(since, 0.80, 1.05), over = 1 + (Motion.Reduced ? 0 : 0.16 * Math.Sin(Math.PI * Motion.Between(since, 0.88, 1.25)));
        if (land < 0.01) return;
        var at = door.Center + new Avalonia.Vector(r * 0.707, r * 0.707);
        g.DrawEllipse(Fill(Night, land), null, at, 27 * land * over, 27 * land * over);
        g.DrawEllipse(Fill(White, land), null, at, 22 * land * over, 22 * land * over);
        Tick(g, at, 0.38, Motion.Reduced ? 1 : Motion.Between(since, 0.98, 1.25), Colors.Black);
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
