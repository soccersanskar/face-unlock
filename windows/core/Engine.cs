using OpenCvSharp;
using OpenCvSharp.Dnn;

namespace FaceUnlock;

/// <summary>One detected face. Landmarks are in the order YuNet gives them:
/// two eyes, nose tip, two mouth corners.</summary>
public sealed record Face(Rect2f Box, Point2f[] Landmarks, float Score)
{
    /// <summary>
    /// How far the nose tip sits from the middle of the eyes, measured along the line
    /// between the eyes and divided by the distance between them. The nose sticks out, so
    /// this moves a lot when a real head turns. Tilting a flat photo barely moves it.
    /// </summary>
    public double Yaw
    {
        get
        {
            var (a, b, n) = (Landmarks[0], Landmarks[1], Landmarks[2]);
            double dx = b.X - a.X, dy = b.Y - a.Y, d2 = dx * dx + dy * dy;
            if (d2 < 1) return 0;
            return ((n.X - (a.X + b.X) / 2) * dx + (n.Y - (a.Y + b.Y) / 2) * dy) / d2;
        }
    }

    /// <summary>
    /// Eye distance compared with the height from eyes to mouth. A flat picture has to be tilted
    /// a long way before its nose seems to move, and that makes it look much narrower.
    /// </summary>
    public double Width
    {
        get
        {
            var l = Landmarks;
            var eyes = new Point2f((l[0].X + l[1].X) / 2, (l[0].Y + l[1].Y) / 2);
            var mouth = new Point2f((l[3].X + l[4].X) / 2, (l[3].Y + l[4].Y) / 2);
            return l[0].DistanceTo(l[1]) / Math.Max(eyes.DistanceTo(mouth), 1);
        }
    }

    /// <summary>
    /// Where the nose tip sits between the eyes (0) and the mouth (1). It gets smaller when the
    /// head tips back and larger when it tips forward.
    /// </summary>
    public double Pitch
    {
        get
        {
            var l = Landmarks;
            double ex = (l[0].X + l[1].X) / 2, ey = (l[0].Y + l[1].Y) / 2;
            double dx = (l[3].X + l[4].X) / 2 - ex, dy = (l[3].Y + l[4].Y) / 2 - ey, d2 = dx * dx + dy * dy;
            return d2 < 1 ? 0.5 : ((l[2].X - ex) * dx + (l[2].Y - ey) * dy) / d2;
        }
    }

    public Point2f Centre => new(Box.X + Box.Width / 2, Box.Y + Box.Height / 2);
}

/// <summary>Face detection (YuNet), recognition (SFace) and telling real faces from pictures
/// (three MiniFASNet models), all run locally on the CPU.</summary>
public sealed class FaceEngine : IDisposable
{
    const int WorkWidth = 640;
    readonly string _detectorPath;
    FaceDetectorYN? _detector;
    readonly Net _recogniser, _near, _far, _skin;
    Size _size = new(0, 0);

    // The five reference points SFace was trained on, for a 112x112 crop.
    static readonly Point2f[] Reference =
    [
        new(38.2946f, 51.6963f), new(73.5318f, 51.5014f), new(56.0252f, 71.7366f),
        new(41.5493f, 92.3655f), new(70.7299f, 92.2041f)
    ];

    public FaceEngine(string modelDir)
    {
        _detectorPath = Path.Combine(modelDir, "yunet.onnx");
        _recogniser = CvDnn.ReadNetFromOnnx(Path.Combine(modelDir, "sface.onnx"))
                      ?? throw new InvalidOperationException("Could not load the face recognition model.");
        _near = CvDnn.ReadNetFromOnnx(Path.Combine(modelDir, "minifasnet.onnx")) ?? throw new InvalidOperationException("Could not load the photo check.");
        _far = CvDnn.ReadNetFromOnnx(Path.Combine(modelDir, "minifasnet-se.onnx")) ?? throw new InvalidOperationException("Could not load the photo check.");
        _skin = CvDnn.ReadNetFromOnnx(Path.Combine(modelDir, "minifas-se.onnx")) ?? throw new InvalidOperationException("Could not load the photo check.");
    }

    /// <summary>The first run of each model is several times slower, so it's done before there's anyone to see.</summary>
    public void WarmUp()
    {
        using var blank = new Mat(480, 640, MatType.CV_8UC3, new Scalar(90, 90, 90));
        Detect(blank);
        var face = new Face(new(240, 140, 160, 200), [new(280, 220), new(360, 220), new(320, 260), new(290, 300), new(350, 300)], 1);
        Embed(blank, face);
        Live(blank, face);
    }

    /// <summary>Finds faces, largest first, in the coordinates of the given frame.</summary>
    public List<Face> Detect(Mat frame)
    {
        double scale = frame.Width > WorkWidth ? (double)WorkWidth / frame.Width : 1;
        using var small = new Mat();
        if (scale < 1) Cv2.Resize(frame, small, new Size(), scale, scale, InterpolationFlags.Area);
        else frame.CopyTo(small);
        // The detector is built for one picture size, which only changes with the camera.
        if (_detector == null || small.Size() != _size)
        {
            _detector?.Dispose();
            _size = small.Size();
            _detector = FaceDetectorYN.Create(_detectorPath, "", _size, 0.8f, 0.3f, 50);
        }

        using var found = new Mat();
        _detector.Detect(small, found);
        // Nobody there, or too dark to tell? A second look at a brighter picture finds most of the faces the first one missed.
        if (found.Rows == 0 && Brightness(small) is < Dim and var brightness)
        {
            using var clear = Clear(small, brightness);
            _detector.Detect(clear, found);
        }
        var faces = new List<Face>();
        int rows = found.Rows;
        for (int i = 0; i < rows; i++)
        {
            float V(int c) => (float)(found.At<float>(i, c) / scale);
            var pts = new Point2f[5];
            for (int p = 0; p < 5; p++) pts[p] = new(V(4 + 2 * p), V(5 + 2 * p));
            faces.Add(new Face(new Rect2f(V(0), V(1), V(2), V(3)), pts, found.At<float>(i, 14)));
        }
        return [.. faces.OrderByDescending(f => f.Box.Width * f.Box.Height)];
    }

    /// <summary>Turns a face into a 128-number unit vector.</summary>
    public float[] Embed(Mat frame, Face face)
    {
        using var transform = SimilarityTo(face.Landmarks);
        using var crop = new Mat();
        using var clear = Clear(frame, face);
        frame = clear ?? frame;
        Cv2.WarpAffine(frame, crop, transform, new Size(112, 112));
        using var blob = CvDnn.BlobFromImage(crop, 1, new Size(112, 112), new Scalar(), true, false);
        _recogniser.SetInput(blob);
        using var output = _recogniser.Forward();
        var v = new float[output.Total()];
        System.Runtime.InteropServices.Marshal.Copy(output.Data, v, 0, v.Length);
        return Templates.Normalise(v);
    }

    /// <summary>
    /// How much a face looks like a real one and not a photo or a screen. About 9 is sure, 0 is undecided and
    /// below that it looks fake. One model sees the face with a little around it, one sees much more of the room,
    /// where the edge of a phone or a print shows, and one sees only the skin up close. They make different
    /// mistakes, so together they do better.
    /// </summary>
    public double Live(Mat frame, Face face)
    {
        using var clear = Clear(frame, face);
        var m = clear ?? frame;
        float[] skin = Run(_skin, CloseCrop(m, face), 128, swap: true, 1 / 255.0);
        double real = 0.4 * Real(_near, 2.7) + 0.65 * Real(_far, 4) + 0.45 * Math.Clamp(skin[0] - skin[1], -6, 6);
        // A dark picture shows less of what makes a face look real.
        return FaceBrightness(frame, face) < Dim ? Math.Min(real + 0.7, 9) : real;

        // Three classes, of which the middle one is "real".
        double Real(Net net, double around)
        {
            var v = Run(net, Around(m, face, around), 80, swap: false, 1);
            return Math.Clamp(v[1] - Math.Log(Math.Exp(v[0]) + Math.Exp(v[2])), -6, 6);
        }
    }

    /// <summary>
    /// In a dim room, or with a camera that turns its gain up for one, noise hides the face from every model here.
    /// Smoothing it a little and turning up the light brings most of it back. Null when the picture is fine as it is.
    /// </summary>
    static Mat? Clear(Mat frame, Face face)
    {
        double brightness = FaceBrightness(frame, face);
        return brightness < Dim || Noise(frame, face) > Noisy ? Clear(frame, brightness) : null;
    }

    static Mat Clear(Mat frame, double brightness)
    {
        var o = new Mat();
        Cv2.GaussianBlur(frame, o, new Size(), 1);
        if (brightness < Dim) o.ConvertTo(o, -1, Math.Min(6, 110 / Math.Max(1, brightness)));
        return o;
    }

    const double Dim = 85, Noisy = 5;

    static Rect Area(Mat frame, Face face) =>
        new Rect(0, 0, frame.Width, frame.Height) & new Rect((int)face.Box.X, (int)face.Box.Y, (int)face.Box.Width + 1, (int)face.Box.Height + 1);

    static double FaceBrightness(Mat frame, Face face)
    {
        var area = Area(frame, face);
        if (area.Width < 1 || area.Height < 1) return Dim;
        using var part = new Mat(frame, area);
        return Brightness(part);
    }

    /// <summary>How much neighbouring points differ in a way that no edge or skin explains, in steps of brightness.
    /// A good webcam in daylight stays below 1.</summary>
    static double Noise(Mat frame, Face face)
    {
        var area = Area(frame, face);
        if (area.Width < 8 || area.Height < 8) return 0;
        using var part = new Mat(frame, area);
        using var grey = new Mat();
        using var rough = new Mat();
        Cv2.CvtColor(part, grey, ColorConversionCodes.BGR2GRAY);
        using var kernel = Mat.FromPixelData(3, 3, MatType.CV_32F, new float[] { 1, -2, 1, -2, 4, -2, 1, -2, 1 });
        Cv2.Filter2D(grey, rough, MatType.CV_16S, kernel);
        // The middle value of all the differences, so that edges, eyes and hair don't count.
        var count = new int[2048];
        for (int y = 0; y < rough.Rows; y += 2)
            for (int x = 0; x < rough.Cols; x++) count[Math.Min(2047, Math.Abs((int)rough.At<short>(y, x)))]++;
        int half = (rough.Rows + 1) / 2 * rough.Cols / 2, middle = 0;
        for (int seen = count[0]; seen <= half && middle < 2047; seen += count[++middle]) { }
        return middle / (6 * 0.6745);
    }

    static float[] Run(Net net, Mat crop, int size, bool swap, double scale)
    {
        using (crop)
        using (var blob = CvDnn.BlobFromImage(crop, scale, new Size(size, size), new Scalar(), swap, false))
        {
            net.SetInput(blob);
            using var output = net.Forward();
            var v = new float[output.Total()];
            System.Runtime.InteropServices.Marshal.Copy(output.Data, v, 0, v.Length);
            return v;
        }
    }

    // A cut so many times the size of the face, moved inside the picture where it sticks out.
    static Mat Around(Mat m, Face f, double times)
    {
        var b = f.Box;
        double s = Math.Min(times, Math.Min((m.Height - 1) / b.Height, (m.Width - 1) / b.Width)), w = b.Width * s, h = b.Height * s;
        double x = Math.Max(0, Math.Min(f.Centre.X - w / 2, m.Width - 1 - w)), y = Math.Max(0, Math.Min(f.Centre.Y - h / 2, m.Height - 1 - h));
        using var part = new Mat(m, new Rect((int)x, (int)y, Math.Min((int)w + 1, m.Width - (int)x), Math.Min((int)h + 1, m.Height - (int)y)));
        var o = new Mat();
        Cv2.Resize(part, o, new Size(80, 80));
        return o;
    }

    // A square 1.5 times the face, mirrored at the edges where it sticks out.
    static Mat CloseCrop(Mat m, Face f)
    {
        int side = Math.Max(2, (int)(Math.Max(f.Box.Width, f.Box.Height) * 1.5));
        int x = (int)(f.Centre.X - side / 2.0), y = (int)(f.Centre.Y - side / 2.0);
        int l = Math.Max(0, x), t = Math.Max(0, y), r = Math.Min(m.Width, x + side), d = Math.Min(m.Height, y + side);
        using var part = new Mat(m, new Rect(l, t, Math.Max(1, r - l), Math.Max(1, d - t)));
        using var square = new Mat();
        Cv2.CopyMakeBorder(part, square, t - y, Math.Max(0, y + side - d), l - x, Math.Max(0, x + side - r), BorderTypes.Reflect101);
        var o = new Mat();
        Cv2.Resize(square, o, new Size(128, 128), 0, 0, side < 128 ? InterpolationFlags.Lanczos4 : InterpolationFlags.Area);
        return o;
    }

    // Least-squares rotation, scale and shift from the landmarks to the reference points.
    static Mat SimilarityTo(Point2f[] p)
    {
        double mx = p.Average(q => q.X), my = p.Average(q => q.Y);
        double rx = Reference.Average(q => q.X), ry = Reference.Average(q => q.Y);
        double a = 0, b = 0, s = 0;
        for (int i = 0; i < 5; i++)
        {
            double x = p[i].X - mx, y = p[i].Y - my, u = Reference[i].X - rx, v = Reference[i].Y - ry;
            a += x * u + y * v; b += x * v - y * u; s += x * x + y * y;
        }
        a /= Math.Max(s, 1e-6); b /= Math.Max(s, 1e-6);
        var m = new Mat(2, 3, MatType.CV_64F);
        m.Set(0, 0, a); m.Set(0, 1, -b); m.Set(0, 2, rx - a * mx + b * my);
        m.Set(1, 0, b); m.Set(1, 1, a); m.Set(1, 2, ry - b * mx - a * my);
        return m;
    }

    public static double Brightness(Mat frame)
    {
        var m = Cv2.Mean(frame);
        return 0.114 * m.Val0 + 0.587 * m.Val1 + 0.299 * m.Val2;
    }

    public void Dispose() { _detector?.Dispose(); _recogniser.Dispose(); _near.Dispose(); _far.Dispose(); _skin.Dispose(); }
}
